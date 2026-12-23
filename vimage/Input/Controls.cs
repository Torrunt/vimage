using System.Collections.Generic;
using System.Linq;
using SFML.Window;
using vimage.Common;
using vimage.Core;

namespace vimage.Input
{
    public enum MouseWheel
    {
        ScrollUp,
        ScrollDown,
    }

    public abstract record ControlInput;

    public sealed record KeyInput(Keyboard.Key Key) : ControlInput;

    public sealed record MouseInput(Mouse.Button Button) : ControlInput;

    public sealed record MouseWheelInput(MouseWheel Wheel) : ControlInput;

    public sealed class ControlBinding : List<(ActionFunc Action, List<ControlInput> ComboKeys)>;

    internal sealed class Controls(Config config, ActionDispatcher actions)
    {
        private Dictionary<ControlInput, ControlBinding> Bindings = ParseBindings(config);

        /// <summary>
        /// Updates the controls by parsing the control bindings from the config.
        /// </summary>
        public void Update(Config config) => Bindings = ParseBindings(config);

        /// <summary>
        /// Returns the action that should happen based on control input
        /// </summary>
        /// <param name="value"></param>
        /// <param name="controlDown">If true; will only return bindings that can occur while a key/button is down.</param>
        public (ActionFunc?, bool isKeyCombo) GetActionFromInput(
            ControlInput input,
            bool controlDown = false
        )
        {
            if (!Bindings.TryGetValue(input, out var binding))
                return (null, false);
            ActionFunc? action = null;
            int comboLength = 0;
            foreach (var b in binding)
            {
                // Skip if action is not a hold-down action (if controlDown is true)
                if (controlDown && (b.Action is not ActionEnum a || !IsHoldDownAction(a.Value)))
                    continue;
                // Skip if action is a modifier action
                else if (b.Action is ActionEnum m && actions.Modifiers.ContainsKey(m.Value))
                    continue;

                // Skip if we already have an action unless this one is a longer combo
                if (action != null && comboLength >= b.ComboKeys?.Count)
                    continue;

                if (b.ComboKeys == null || b.ComboKeys.Count <= 0)
                {
                    action = b.Action;
                    continue;
                }

                var comboKeysActive = true;
                foreach (var comboKey in b.ComboKeys)
                {
                    if (comboKey is not KeyInput keyInput)
                        continue;
                    if (Keyboard.IsKeyPressed(keyInput.Key))
                        continue;
                    comboKeysActive = false;
                    break;
                }
                if (!comboKeysActive)
                    continue;

                action = b.Action;
                comboLength = b.ComboKeys.Count;
            }
            return (action, comboLength > 0);
        }

        /// <summary>
        /// Returns the handlers of the modifier actions that should happen based on control input
        /// </summary>
        /// <param name="value"></param>
        public List<ModifierHandler> GetModifiersFromInput(ControlInput input)
        {
            if (!Bindings.TryGetValue(input, out var binding))
                return [];
            List<ModifierHandler> modifiers = [];
            foreach (var b in binding)
            {
                if (
                    b.Action is ActionEnum a
                    && actions.Modifiers.TryGetValue(a.Value, out var modifier)
                )
                    modifiers.Add(modifier);
            }
            return modifiers;
        }

        /// <summary>Whether the action occurs while a key/button is down.</summary>
        private bool IsHoldDownAction(Action action) =>
            actions.Registered.TryGetValue(action, out var handler) && handler.WhileHeld;

        private static Dictionary<ControlInput, ControlBinding> ParseBindings(Config config)
        {
            var bindings = new Dictionary<ControlInput, ControlBinding>();
            foreach (var c in config.Controls)
                ParseBinding(new ActionEnum(c.Key), c.Value, bindings);
            foreach (var c in config.CustomActionBindings)
                ParseBinding(new CustomAction(c.Key), c.Value, bindings);
            return bindings;
        }

        private static void ParseBinding(
            ActionFunc action,
            List<string> values,
            Dictionary<ControlInput, ControlBinding> bindings
        )
        {
            foreach (var value in values)
            {
                ControlInput? key;
                List<ControlInput> keys = [];
                if (value.Contains('+'))
                {
                    // Combo
                    var v = value.Split('+');
                    foreach (var str in v)
                    {
                        var b = ParseControlInput(str);
                        if (b != null)
                            keys.Add(b);
                    }
                    if (keys.Count <= 0)
                        continue;

                    key = keys.Last();
                    keys.RemoveAt(keys.Count - 1);
                }
                else
                {
                    key = ParseControlInput(value);
                }
                if (key == null)
                    continue;

                if (!bindings.TryAdd(key, [(action, keys)]))
                    bindings[key].Add((action, keys));
            }
        }

        private static ControlInput? ParseControlInput(string value)
        {
            ControlInput? parsed = value switch
            {
                "MOUSELEFT" or "MOUSE1" => new MouseInput(Mouse.Button.Left),
                "MOUSERIGHT" or "MOUSE2" => new MouseInput(Mouse.Button.Right),
                "MOUSEMIDDLE" or "MOUSE3" => new MouseInput(Mouse.Button.Middle),
                "MOUSEX1" or "MOUSEXBUTTON1" or "MOUSE4" => new MouseInput(Mouse.Button.Extra1),
                "MOUSEX2" or "MOUSEXBUTTON2" or "MOUSE5" => new MouseInput(Mouse.Button.Extra2),
                "SCROLLUP" => new MouseWheelInput(MouseWheel.ScrollUp),
                "SCROLLDOWN" => new MouseWheelInput(MouseWheel.ScrollDown),

                "0" or "NUM0" => new KeyInput(Keyboard.Key.Num0),
                "1" or "NUM1" => new KeyInput(Keyboard.Key.Num1),
                "2" or "NUM2" => new KeyInput(Keyboard.Key.Num2),
                "3" or "NUM3" => new KeyInput(Keyboard.Key.Num3),
                "4" or "NUM4" => new KeyInput(Keyboard.Key.Num4),
                "5" or "NUM5" => new KeyInput(Keyboard.Key.Num5),
                "6" or "NUM6" => new KeyInput(Keyboard.Key.Num6),
                "7" or "NUM7" => new KeyInput(Keyboard.Key.Num7),
                "8" or "NUM8" => new KeyInput(Keyboard.Key.Num8),
                "9" or "NUM9" => new KeyInput(Keyboard.Key.Num9),
                "ESCAPE" or "ESC" => new KeyInput(Keyboard.Key.Escape),
                "CTRL" or "CONTROL" or "LCTRL" or "LEFTCTRL" or "LCONTROL" or "LEFTCONTROL" =>
                    new KeyInput(Keyboard.Key.LControl),
                "SHIFT" or "LSHIFT" or "LEFTSHIFT" => new KeyInput(Keyboard.Key.LShift),
                "ALT" or "LALT" or "LEFTALT" => new KeyInput(Keyboard.Key.LAlt),
                "LSYSTEM" or "LEFTSYSTEM" => new KeyInput(Keyboard.Key.LSystem),
                "RCTRL" or "RIGHTCTRL" or "RCONTROL" or "RIGHTCONTROL" => new KeyInput(
                    Keyboard.Key.RControl
                ),
                "RSHIFT" or "RIGHTSHIFT" => new KeyInput(Keyboard.Key.RShift),
                "RALT" or "RIGHTALT" => new KeyInput(Keyboard.Key.RAlt),
                "RSYSTEM" or "RIGHTSYSTEM" => new KeyInput(Keyboard.Key.RSystem),
                "LBRACKET" or "[" or "{" => new KeyInput(Keyboard.Key.LBracket),
                "RBRACKET" or "]" or "}" => new KeyInput(Keyboard.Key.RBracket),
                "SEMICOLON" or ";" or ":" => new KeyInput(Keyboard.Key.Semicolon),
                "COMMA" or "<" => new KeyInput(Keyboard.Key.Comma),
                "PERIOD" or ">" or "." => new KeyInput(Keyboard.Key.Period),
                "QUOTE" or "APOSTROPHE" or "\"" or "'" => new KeyInput(Keyboard.Key.Apostrophe),
                "SLASH" or "?" or "/" or "QUESTION" => new KeyInput(Keyboard.Key.Slash),
                "BACKSLASH" or "|" or "\\" => new KeyInput(Keyboard.Key.Backslash),
                "TILDE" or "GRAVE" or "~" or "`" => new KeyInput(Keyboard.Key.Grave),
                "EQUAL" or "PLUS" or "=" => new KeyInput(Keyboard.Key.Equal),
                "DASH" or "MINUS" or "_" or "-" => new KeyInput(Keyboard.Key.Hyphen),
                "RETURN" or "ENTER" => new KeyInput(Keyboard.Key.Enter),
                "BACK" or "BACKSPACE" => new KeyInput(Keyboard.Key.Backspace),
                "PAGEUP" or "PGUP" => new KeyInput(Keyboard.Key.PageUp),
                "PAGEDOWN" or "PGDOWN" or "NEXT" => new KeyInput(Keyboard.Key.PageDown),
                "INSERT" or "INS" => new KeyInput(Keyboard.Key.Insert),
                "DELETE" or "DEL" or "DECIMAL" => new KeyInput(Keyboard.Key.Delete),
                _ => null,
            };
            if (parsed != null)
                return parsed;

            // Fallback to parsed keyboard key enum name
            if (System.Enum.TryParse<Keyboard.Key>(value, true, out var key))
                return new KeyInput(key);

            return null;
        }
    }
}
