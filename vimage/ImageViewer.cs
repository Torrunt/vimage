using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SFML.Graphics;
using SFML.Window;
using vimage.Core;
using vimage.Display;
using vimage.Files;
using vimage.Input;
using vimage.Loading;
using vimage.UI;
using vimage.Window;
using Action = vimage.Common.Action;
using Module = vimage.Core.Module;

namespace vimage
{
    /// <summary>
    /// The image viewer window.
    /// Creates the window and the modules and runs the main loop.
    /// </summary>
    internal sealed class ImageViewer
    {
        public static string VERSION_NO = Assembly
            .GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion?.Split('+')[0]
            ?? "#";

        private readonly RenderWindow Window;
        private readonly ViewerContext Context;

        private readonly Module[] Modules;
        private readonly WindowManager WindowManager;
        private readonly ImageTransform Transform;
        private readonly ImageAppearance Appearance;
        private readonly ImageTransitions Transitions;
        private ContextMenu? ContextMenu;

        public ImageViewer(string file, string[] args, Task<FileCheck> fileCheck)
        {
            // Create Window
            Window = new RenderWindow(new VideoMode((0, 0)), "vimage", Styles.None, State.Windowed);

            // Get Mouse Position -> will open image at this position
            // (read after creating window so it's not affected by DPI scaling)
            var mousePos = Mouse.GetPosition();
            Window.Position = mousePos;

            // Make Window Transparent (can only tell if image being viewed has transparency)
            Win32Window.EnableTransparency(Window.NativeHandle);

            Context = new ViewerContext(Window) { Redraw = Redraw, Update = Update };

            // Modules
            var config = new ConfigManager(Context);
            var input = new InputHandler(Context);
            var loader = new ImageLoader(Context);
            var folder = new FolderNavigator(Context, loader);
            WindowManager = new WindowManager(Context, input);
            Transform = new ImageTransform(Context, input, WindowManager, loader);
            Appearance = new ImageAppearance(Context, Transform, WindowManager);
            var slideshow = new Slideshow(Context, WindowManager, folder, Transform, Appearance);

            Transitions = new ImageTransitions(
                Context,
                WindowManager,
                folder,
                slideshow,
                Transform,
                Appearance
            );

            // Order they are updated and have their events called in
            Modules =
            [
                config,
                input,
                Transform,
                WindowManager,
                Appearance,
                loader,
                folder,
                slideshow,
                Transitions,
                new CropTool(Context, input, Transform, WindowManager),
                new AnimationController(Context),
                new SVGRenderer(Context, Transform, Appearance),
                new FileOperations(Context, loader, folder),
                new AppOperations(Context, WindowManager, GetStateArguments),
            ];
            foreach (var module in Modules)
                module.Setup();

            config.Reloaded += OnConfigReloaded;
            loader.ImageChanged += OnChangeImage;
            Context.Actions.Register(Action.ResetImage, new ActionHandler(ResetImage));
            Context.Actions.Register(
                Action.OpenContextMenu,
                new ActionHandler(
                    () => GetContextMenu().Open(Mouse.GetPosition()),
                    WhenLocked: true
                )
            );
            Context.Arguments.Register("-reset", ResetImage);

            // Wait for the file to be checked
            var checkedFile = fileCheck.GetAwaiter().GetResult();
            if (checkedFile.Error is FileError error)
            {
                Window.Close();
                error.Show();
                return;
            }

            // Get Image
            loader.ChangeImage(file, checkedFile.Info);

            if (Context.Image == null)
            {
                Window.Close();
                return;
            }

            WindowManager.NextWindowPos = WindowManager.GetInitialPosition(
                mousePos,
                Transform.ZoomedSize(),
                Transform.FitToMonitorHeightForced
            );

            // Arguments?
            if (args.Length > 1)
                Context.Arguments.ApplyArguments(args, true);

            // Open the window (skip open transition for duplicate windows)
            WindowManager.Open(args.Length <= 1 ? Transitions.StartOpening() : null);

            Redraw();
            Context.Updated = false;
            Window.SetActive();

            // Get/Set Folder Sorting
            folder.DetectSorting(file);

            // Interaction
            Window.Closed += OnWindowClosed;
        }

        /// <summary>Runs the main loop until the window is closed.</summary>
        public void Run()
        {
            var clock = new Stopwatch();
            clock.Start();

            bool doRedraw;

            while (Window.IsOpen)
            {
                if (NeedsTick())
                {
                    // Update once per monitor refresh (to not thrash the CPU)
                    FramePacer.WaitForNextFrame(Window.NativeHandle);
                }
                else if (ContextMenu is null)
                {
                    // Setup context menu (while not busy, ie: open animation is playing)
                    GetContextMenu();
                    continue;
                }
                else if (TimeUntilNextTick() is float timeout)
                {
                    // Wait for input or next tick (the next frame of an animated image)
                    // minus the time since the modules updated
                    MessageWait.Wait(
                        Math.Clamp(
                            timeout - clock.Elapsed.TotalMilliseconds,
                            MinWaitTimeout,
                            IdleWaitTimeout
                        )
                    );
                }
                else
                {
                    // Nothing to update - wait for input
                    MessageWait.Wait(IdleWaitTimeout);
                    clock.Restart();
                }

                if (Context.CloseNextTick)
                {
                    Close();
                    break;
                }

                // Process events
                Window.DispatchEvents();
                WindowManager.Overlay?.DispatchEvents();

                doRedraw = false;

                // Update Modules
                var deltaTime = (float)clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                foreach (var module in Modules)
                    doRedraw |= module.Update(deltaTime);

                // Update Window
                if (Context.Updated)
                {
                    Context.Updated = false;
                    WindowManager.ApplyNext();
                    doRedraw = true;
                }

                // Redraw
                if (doRedraw)
                    Redraw();

                foreach (var module in Modules)
                    module.LateUpdate();
            }
        }

        private const uint IdleWaitTimeout = 1000;
        private const double MinWaitTimeout = 0.5;

        /// <summary>Whether the main loop needs to update this frame.</summary>
        private bool NeedsTick() =>
            Context.CloseNextTick
            || Context.Updated
            || Array.Exists(Modules, module => module.NeedsTick);

        /// <summary>Milliseconds until a module needs to update.</summary>
        private float? TimeUntilNextTick()
        {
            float? soonest = null;
            foreach (var module in Modules)
            {
                if (module.TimeUntilNextTick is float time && (soonest is null || time < soonest))
                    soonest = time;
            }
            return soonest;
        }

        private void Redraw()
        {
            // Image is being shown on the overlay window instead
            if (WindowManager.Overlay?.Active == true)
            {
                WindowManager.Overlay.Draw(
                    Context.Image as IDrawable,
                    Transform.View,
                    Appearance.ClearColour,
                    DrawModules
                );
                return;
            }

            Window.Clear(Appearance.ClearColour);
            // Draw Image
            if (Context.Image is IDrawable drawable)
                Window.Draw(drawable);
            // Draw Other
            DrawModules(Window);
            // Update the window
            Window.Display();
        }

        /// <summary>Draws anything the modules draw on top of the image.</summary>
        private void DrawModules(IRenderTarget target)
        {
            foreach (var module in Modules)
                module.Draw(target);
        }

        private ContextMenu GetContextMenu()
        {
            if (ContextMenu is null)
            {
                ContextMenu = new ContextMenu(Context);
                ContextMenu.Reload();
            }
            return ContextMenu;
        }

        private void OnConfigReloaded()
        {
            foreach (var module in Modules)
                module.OnConfigReloaded();
            ContextMenu?.Reload();
        }

        private void OnChangeImage()
        {
            foreach (var module in Modules)
                module.OnChangeImage();
        }

        /// <summary>Resets the image to how it was when first opened.</summary>
        private void ResetImage()
        {
            foreach (var module in Modules)
                module.OnResetImage();
        }

        /// <summary>Command line arguments that recreate the current state of all modules.</summary>
        private IEnumerable<string> GetStateArguments() =>
            Modules.SelectMany(module => module.GetStateArguments());

        private void OnWindowClosed(object? sender, EventArgs e) => Close();

        private bool Closing = false;

        /// <summary>Closes vimage (after playing the close transition if there is one).</summary>
        private void Close()
        {
            if (Closing)
                return;
            Closing = true;

            if (Context.Image != null)
                Transitions.AwaitClosing();
            Window.Close();
        }

        /// <summary>Updates the window to the next size/position and redraws (clearing it first).</summary>
        private void Update()
        {
            Window.Clear(new Color(0, 0, 0, 0));
            Window.Display();
            WindowManager.ApplyNext();
            Redraw();
        }
    }
}
