using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using SFML.System;
using vimage.Common;
using vimage.Core;
using vimage.Display;
using Action = vimage.Common.Action;

namespace vimage.UI
{
    public enum ContextMenuType
    {
        Default,
        AnimatedImage,
    }

    internal sealed record MenuListFunc(MenuListEntry Entry) : ActionFunc;

    internal sealed class ContextMenu : ContextMenuStrip
    {
        private readonly ViewerContext Context;
        private ContextMenuType Type = ContextMenuType.Default;
        private readonly List<string> Items_General = [];
        private readonly List<string> Items_Animation = [];
        private readonly Dictionary<string, ActionFunc> FuncByName = [];

        public int FileNameItem = -1;
        public string FileNameCurrent = ".";

        private ToolTip? ToolTip;
        private ToolStripItem? ToolTipItem;

        private readonly Win11MenuRenderer? MenuRenderer;

        public ContextMenu(ViewerContext context)
            : base()
        {
            Context = context;

            SetupToolTip();

            // Keep the system rendering in high contrast mode
            if (!SystemInformation.HighContrast)
            {
                MenuRenderer = new Win11MenuRenderer(WindowsTheme.IsSystemDarkMode());
                Renderer = MenuRenderer;
                StyleDropDown(this);
                ApplyTheme();
            }
        }

        public void Open(Vector2i position)
        {
            if (MenuRenderer is not null)
            {
                bool dark = WindowsTheme.IsSystemDarkMode();
                if (dark != MenuRenderer.Dark)
                {
                    MenuRenderer.Dark = dark;
                    ApplyTheme();
                }
            }

            Setup();
            RefreshItems();
            Show(position.X, position.Y);
            Capture = true;
        }

        /// <summary>Loads the items from the config.</summary>
        public void Reload()
        {
            var config = Context.Config;
            LoadItems(
                config.ContextMenu,
                config.ContextMenu_Animation,
                config.ContextMenu_Animation_InsertAtIndex
            );
            Setup(true);
        }

        private void LoadItems(
            List<ContextMenuItem> General,
            List<ContextMenuItem> Animation,
            int AnimationInsertAtIndex
        )
        {
            FuncByName.Clear();
            Items_General.Clear();
            Items_Animation.Clear();

            // General
            LoadItemsInto(Items_General, General);

            // Animation
            Items_Animation.InsertRange(0, Items_General);
            List<string> list = [];

            // inserting into submenu?
            int depth = 0;
            if (Items_Animation[AnimationInsertAtIndex].StartsWith(':'))
                depth = Items_Animation[AnimationInsertAtIndex].Split(':').Length - 1;

            LoadItemsInto(list, Animation, depth);
            Items_Animation.InsertRange(AnimationInsertAtIndex, list);
        }

        private void LoadItemsInto(List<string> list, List<ContextMenuItem> items, int depth = 0)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (IsHidden(item))
                {
                    // Also hide the separator after a submenu (if there is one)
                    if (IsSubmenu(item) && i + 1 < items.Count && items[i + 1].Name == "-")
                        i++;
                    continue;
                }

                if (
                    item.Func is ActionEnum { Value: var listAction }
                    && Context.Actions.Lists.TryGetValue(listAction, out var menuList)
                )
                {
                    // Replaced by a list of items (ie: the slideshow transitions)
                    LoadListInto(list, menuList, depth);
                    continue;
                }

                if (IsSubmenu(item))
                {
                    // Submenu
                    list.Add(VariableAmountOfStrings(depth, ":") + item.Name + ":");
                    FuncByName.Add(item.Name, new ActionEnum(Action.None));
                    LoadItemsInto(list, item.Children!, depth + 1);
                }
                else
                {
                    // Separator
                    if (item.Name == "-")
                    {
                        list.Add(VariableAmountOfStrings(depth, ":") + "-");
                        continue;
                    }

                    // Item
                    if (FuncByName.ContainsKey(item.Name))
                        continue;

                    var itemName = item.Name;
                    if (itemName.StartsWith("[filename", StringComparison.Ordinal))
                        FileNameItem = list.Count;
                    if (itemName.Contains("[version]"))
                        itemName = itemName.Replace("[version]", ImageViewer.VERSION_NO);

                    list.Add(VariableAmountOfStrings(depth, ":") + itemName);
                    if (
                        item.Func != null
                        && !(item.Func is ActionEnum action && action.Value == Action.None)
                    )
                        FuncByName.Add(itemName, item.Func);
                }
            }
        }

        private void LoadListInto(List<string> list, MenuList menuList, int depth)
        {
            var prefix = VariableAmountOfStrings(depth, ":");
            var added = false;
            foreach (var entry in menuList.Entries())
            {
                if (entry.Label == "-" || FuncByName.ContainsKey(entry.Label))
                    continue;
                list.Add(prefix + entry.Label);
                FuncByName.Add(entry.Label, new MenuListFunc(entry));
                added = true;
            }

            // Remove the separator before it if there's nothing in the list
            if (!added && list.Count > 0 && list[^1] == prefix + "-")
                list.RemoveAt(list.Count - 1);
        }

        private static bool IsSubmenu(ContextMenuItem item) => item.Children is { Count: > 0 };

        /// <summary>
        /// Whether the item needs a file but there isn't one (viewing a clipboard image).
        /// Submenus are hidden if everything in them is.
        /// </summary>
        private bool IsHidden(ContextMenuItem item)
        {
            if (Context.File != "")
                return false;

            if (IsSubmenu(item))
                return item.Children!.Where(child => child.Name != "-").All(IsHidden);

            if (item.Func is not ActionEnum action)
                return false;
            if (Context.Actions.Lists.TryGetValue(action.Value, out var menuList))
                return menuList.NeedsFile;
            return Context.Actions.Registered.TryGetValue(action.Value, out var handler)
                && handler.NeedsFile;
        }

        private void Setup(bool force = false)
        {
            var targetType =
                Context.Image is AnimatedImage
                    ? ContextMenuType.AnimatedImage
                    : ContextMenuType.Default;

            if (!force && Type == targetType)
                return;

            // The new items have the raw [filename] text, so RefreshItems needs to fill it in again
            FileNameCurrent = ".";

            foreach (var i in Items)
            {
                if (i is not ToolStripItem item)
                    continue;
                item.Click -= ContexMenuItemClicked;
                item.MouseEnter -= ItemMouseEnter;
                item.MouseLeave -= ItemMouseLeave;
            }
            Items.Clear();
            ShowImageMargin = Context.Config.ContextMenuShowMargin;

            Type = targetType;
            var items = Type == ContextMenuType.AnimatedImage ? Items_Animation : Items_General;

            for (int i = 0; i < items.Count; i++)
            {
                ToolStripItem? item = null;
                var name = items[i];
                bool itemClickable = true;

                if (name.Length > 0 && name.LastIndexOf(':') == name.Length - 1)
                {
                    // non-clickable item?
                    name = name[..^1];
                    itemClickable = false;
                }

                if (name.StartsWith(':'))
                {
                    // sub item
                    if (Items[Items.Count - 1] is ToolStripDropDownItem dropDownItem)
                    {
                        if (dropDownItem.DropDown is ToolStripDropDownMenu dropDownMenu)
                        {
                            dropDownMenu.ShowImageMargin = Context.Config.ContextMenuShowMarginSub;
                        }
                        name = name[1..];
                        while (name.StartsWith(':'))
                        {
                            if (
                                dropDownItem.DropDownItems.Count > 0
                                && dropDownItem.DropDownItems[dropDownItem.DropDownItems.Count - 1]
                                    is ToolStripDropDownItem subDropDownitem
                            )
                                dropDownItem = subDropDownitem;
                            name = name[1..];
                        }

                        item = dropDownItem.DropDownItems.Add(name);
                    }
                }
                else
                {
                    // item
                    item = Items.Add(name);
                }
                if (name.Equals("-"))
                    continue;

                if (item is not null)
                {
                    if (itemClickable)
                        item.Click += ContexMenuItemClicked;
                    if (name.Contains("[filename"))
                    {
                        item.MouseEnter += ItemMouseEnter;
                        item.MouseLeave += ItemMouseLeave;
                    }
                    item.Name = name;
                }
            }

            GetItemByFunc(Action.VisitWebsite)?.BackColor = System.Drawing.Color.CornflowerBlue;
            HookDropDowns(Items);

            if (MenuRenderer is not null)
            {
                StyleItems(Items);
                ApplyTheme();
            }
        }

        /// <summary>Listens for submenus closing (so they can be kept open, see <see cref="KeepOpenItemClicked"/>).</summary>
        private void HookDropDowns(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item is not ToolStripMenuItem { HasDropDownItems: true } menuItem)
                    continue;
                menuItem.DropDown.Closing -= DropDownClosing;
                menuItem.DropDown.Closing += DropDownClosing;
                HookDropDowns(menuItem.DropDownItems);
            }
        }

        protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && KeepOpenItemClicked())
                e.Cancel = true;
            base.OnClosing(e);
        }

        private void DropDownClosing(object? sender, ToolStripDropDownClosingEventArgs e)
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && KeepOpenItemClicked())
                e.Cancel = true;
        }

        private bool KeepOpenItemClicked()
        {
            var mouse = Cursor.Position;
            foreach (var (name, func) in FuncByName)
            {
                if (func is not MenuListFunc { Entry.KeepOpen: true })
                    continue;
                foreach (var item in Items.Find(name, true))
                {
                    if (
                        item.Owner is { Visible: true } owner
                        && owner.RectangleToScreen(item.Bounds).Contains(mouse)
                    )
                        return true;
                }
            }
            return false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (MenuRenderer is not null)
                WindowsTheme.ApplyWindowStyle(Handle, MenuRenderer.Dark);
        }

        /// <summary>Applies Windows 11 sizing to items and their submenus.</summary>
        private void StyleItems(ToolStripItemCollection items)
        {
            int padding = LogicalToDeviceUnits(4);
            foreach (ToolStripItem item in items)
            {
                if (item is ToolStripSeparator)
                    continue;
                item.Padding = new Padding(item.Padding.Left, padding, item.Padding.Right, padding);

                if (item is ToolStripMenuItem menuItem && menuItem.HasDropDownItems)
                {
                    if (menuItem.DropDown is ToolStripDropDownMenu dropDown)
                    {
                        dropDown.Renderer = MenuRenderer;
                        StyleDropDown(dropDown);
                    }
                    StyleItems(menuItem.DropDownItems);
                }
            }
        }

        private void StyleDropDown(ToolStripDropDownMenu dropDown)
        {
            int padding = LogicalToDeviceUnits(4);
            dropDown.Padding = new Padding(
                dropDown.Padding.Left,
                padding,
                dropDown.Padding.Right,
                padding
            );
            if (dropDown != this)
                dropDown.HandleCreated += DropDownHandleCreated;
        }

        private void DropDownHandleCreated(object? sender, EventArgs e)
        {
            if (sender is Control control && MenuRenderer is not null)
                WindowsTheme.ApplyWindowStyle(control.Handle, MenuRenderer.Dark);
        }

        /// <summary>Applies the current light/dark colours to the menu, submenus and tooltip.</summary>
        private void ApplyTheme()
        {
            if (MenuRenderer is null)
                return;

            BackColor = MenuRenderer.Back;
            ForeColor = MenuRenderer.Fore;
            ApplyThemeToDropDowns(Items);
            if (IsHandleCreated)
                WindowsTheme.ApplyWindowStyle(Handle, MenuRenderer.Dark);

            ToolTip?.BackColor = MenuRenderer.Hover;
            ToolTip?.ForeColor = MenuRenderer.Fore;
        }

        private void ApplyThemeToDropDowns(ToolStripItemCollection items)
        {
            if (MenuRenderer is null)
                return;
            foreach (ToolStripItem item in items)
            {
                if (item is not ToolStripMenuItem menuItem || !menuItem.HasDropDownItems)
                    continue;
                menuItem.DropDown.BackColor = MenuRenderer.Back;
                menuItem.DropDown.ForeColor = MenuRenderer.Fore;
                if (menuItem.DropDown.IsHandleCreated)
                    WindowsTheme.ApplyWindowStyle(menuItem.DropDown.Handle, MenuRenderer.Dark);
                ApplyThemeToDropDowns(menuItem.DropDownItems);
            }
        }

        public void RefreshItems()
        {
            if (FileNameItem != -1 && FileNameCurrent != Context.File)
            {
                FileNameCurrent = Context.File;
                var item = Items_General[FileNameItem];
                if (item.Contains("[filename]"))
                {
                    // File Name
                    var fileNameItem = Items[item];
                    fileNameItem?.Text = item.Replace(
                        "[filename]",
                        Context.File == ""
                            ? Translations.Get("ContextMenu.ClipboardImage")
                            : Context.File[(Context.File.LastIndexOf('\\') + 1)..]
                    );
                }
                else if (item.Contains("[filename"))
                {
                    // File Name (trimmed)
                    int a = item.IndexOf("[filename.", StringComparison.Ordinal) + 10;
                    int b = item.IndexOf(']');
                    if (int.TryParse(item[a..b], out int nameLength))
                    {
                        var fileName =
                            Context.File == ""
                                ? Translations.Get("ContextMenu.ClipboardImage")
                                : Context.File[(Context.File.LastIndexOf('\\') + 1)..];
                        var extension =
                            Context.File == "" ? "" : fileName[fileName.LastIndexOf('.')..];
                        if (
                            nameLength >= fileName.Length - 6
                            || fileName.LastIndexOf('.') <= nameLength
                        )
                            nameLength = fileName.Length;

                        var fileNameItem = Items[item];
                        if (fileNameItem is not null)
                        {
                            fileNameItem.Text =
                                (a > 10 ? item[..(a - 10)] : "")
                                + (
                                    fileName.Length > nameLength
                                        ? fileName[..nameLength] + ".." + extension
                                        : fileName
                                )
                                + (b < item.Length - 1 ? item[(b + 1)..] : "");
                            fileNameItem.ToolTipText = fileName.Length > nameLength ? fileName : "";
                        }
                    }
                }
            }

            if (!Context.Config.ContextMenuShowMargin && !Context.Config.ContextMenuShowMarginSub)
                return;

            foreach (var (action, handler) in Context.Actions.Registered)
            {
                if (handler.IsChecked is not null)
                    GetItemByFunc(action)?.Checked = handler.IsChecked();
            }
            foreach (var (name, func) in FuncByName)
            {
                if (func is not MenuListFunc listFunc)
                    continue;
                foreach (var item in Items.Find(name, true))
                {
                    if (item is ToolStripMenuItem menuItem)
                        menuItem.Checked = listFunc.Entry.IsChecked();
                }
            }
        }

        private void ContexMenuItemClicked(object? sender, EventArgs e)
        {
            if (sender is not ToolStripItem item)
                return;

            var func = FuncByName[item.Name ?? ""];
            if (
                item is ToolStripDropDownItem toolStripDropDownItem
                && !toolStripDropDownItem.HasDropDownItems
                && func is not MenuListFunc { Entry.KeepOpen: true }
            )
                Close();

            if (func is CustomAction customAction)
                Context.Actions.DoCustomAction(customAction.Value);
            else if (func is MenuListFunc listFunc)
            {
                listFunc.Entry.Run();
                if (listFunc.Entry.KeepOpen)
                    RefreshItems();
            }
            else if (func is ActionEnum { Value: Action.Close })
                Context.CloseNextTick = true;
            else if (func is ActionEnum action)
                Context.Actions.DoAction(action.Value);
        }

        /// <summary>returns the ToolStripMenuItem based on the name of the function.</summary>
        public ToolStripMenuItem? GetItemByFunc(Action func)
        {
            return GetItemByFuncFrom(func, Items);
        }

        private ToolStripMenuItem? GetItemByFuncFrom(
            Action func,
            ToolStripItemCollection collection
        )
        {
            for (int i = 0; i < collection.Count; i++)
            {
                var name = collection[i].Name;
                if (name is null || name == "")
                    continue;
                FuncByName.TryGetValue(name, out var currentFunc);
                if (currentFunc is ActionEnum action && action.Value == func)
                    return collection[i] as ToolStripMenuItem;

                if (
                    collection[i] is ToolStripDropDownItem toolStripDropDownItem
                    && toolStripDropDownItem.DropDownItems.Count > 0
                )
                {
                    var item = GetItemByFuncFrom(func, toolStripDropDownItem.DropDownItems);
                    if (item != null)
                        return item;
                }
            }
            return null;
        }

        private static string VariableAmountOfStrings(int amount, string s)
        {
            if (amount == 0)
                return "";

            string str = "";
            for (int i = 0; i < amount; i++)
                str += s;
            return str;
        }

        private void SetupToolTip()
        {
            ShowItemToolTips = false;
            ToolTip = new ToolTip { UseAnimation = true, UseFading = true };
            if (SystemInformation.HighContrast)
            {
                ToolTip.BackColor = System.Drawing.Color.FromArgb(26, 255, 255);
                ToolTip.ForeColor = System.Drawing.Color.Black;
            }
            else
                ToolTip.BackColor = System.Drawing.Color.FromArgb(196, 225, 255);
            ToolTip.OwnerDraw = true;
            ToolTip.Draw += new DrawToolTipEventHandler(ToolTipDraw);
            ToolTip.Popup += ToolTipPopup;
        }

        private void ToolTipPopup(object? sender, PopupEventArgs e)
        {
            if (ToolTipItem is null)
                return;
            // Match the height of the item it covers (Draw trims 1px off the bottom)
            e.ToolTipSize = new System.Drawing.Size(e.ToolTipSize.Width, ToolTipItem.Height - 1);
        }

        private void ToolTipDraw(object? sender, DrawToolTipEventArgs e)
        {
            if (ToolTip is null)
                return;
            var bounds = e.Bounds;
            bounds.Height -= 1;
            var newArgs = new DrawToolTipEventArgs(
                e.Graphics,
                e.AssociatedWindow,
                e.AssociatedControl,
                bounds,
                e.ToolTipText,
                ToolTip.BackColor,
                ToolTip.ForeColor,
                e.Font
            );
            newArgs.DrawBackground();
            newArgs.DrawText(TextFormatFlags.VerticalCenter);
        }

        private void ItemMouseEnter(object? sender, EventArgs e)
        {
            if (sender is not ToolStripMenuItem item || item.Owner is null)
                return;
            ToolTipItem = item;
            ToolTip?.Show(
                item.ToolTipText,
                item.Owner,
                item.Bounds.Location.X + 8,
                item.Bounds.Location.Y + 1
            );
        }

        private void ItemMouseLeave(object? sender, EventArgs e)
        {
            if (sender is not ToolStripMenuItem item || item.Owner is null)
                return;
            ToolTip?.Hide(item.Owner);
            ToolTipItem = null;
        }
    }
}
