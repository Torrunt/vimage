using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SFML.System;
using vimage.Common;
using vimage.Display;
using Action = vimage.Common.Action;

namespace vimage.UI
{
    public enum ContextMenuType
    {
        Default,
        AnimatedImage,
    }

    internal sealed partial class ContextMenu : ContextMenuStrip
    {
        private readonly ImageViewer ImageViewer;
        private ContextMenuType Type = ContextMenuType.Default;
        private readonly List<string> Items_General = [];
        private readonly List<string> Items_Animation = [];
        private readonly Dictionary<string, ActionFunc> FuncByName = [];

        public int FileNameItem = -1;
        public string FileNameCurrent = ".";

        private ToolTip? ToolTip;
        private ToolStripItem? ToolTipItem;

        private readonly Win11MenuRenderer? MenuRenderer;

        [LibraryImport("dwmapi.dll")]
        private static partial int DwmSetWindowAttribute(
            IntPtr hwnd,
            int attr,
            ref int value,
            int size
        );

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_ROUNDSMALL = 3;

        public ContextMenu(ImageViewer ImageViewer)
            : base()
        {
            this.ImageViewer = ImageViewer;

            SetupToolTip();

            // Keep the system rendering in high contrast mode
            if (!SystemInformation.HighContrast)
            {
                MenuRenderer = new Win11MenuRenderer(IsSystemDarkMode());
                Renderer = MenuRenderer;
                StyleDropDown(this);
                ApplyTheme();
            }
        }

        public void Open(Vector2i position)
        {
            if (MenuRenderer is not null)
            {
                bool dark = IsSystemDarkMode();
                if (dark != MenuRenderer.Dark)
                {
                    MenuRenderer.Dark = dark;
                    ApplyTheme();
                }
            }

            RefreshItems();
            Show(position.X, position.Y);
            Capture = true;
        }

        public void LoadItems(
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
                if (ImageViewer.File == "")
                {
                    // Remove certain items if there is no file (looking at clipboard image)
                    if (
                        item.Name.StartsWith("sort", StringComparison.InvariantCultureIgnoreCase)
                        && item.Children != null
                        && item.Children.Count > 0
                    )
                    {
                        // remove Sort By submenu (and separator if there is one after it)
                        if (i + 1 < items.Count && items[i + 1].Name == "-")
                            i++;
                        continue;
                    }
                    if (item.Func is ActionEnum action)
                    {
                        // remove navigation and delete
                        switch (action.Value)
                        {
                            case Action.NextImage:
                            case Action.PrevImage:
                            case Action.Delete:
                                continue;
                        }
                    }
                }

                if (item.Children != null && item.Children.Count > 0)
                {
                    // Submenu
                    list.Add(VariableAmountOfStrings(depth, ":") + item.Name + ":");
                    FuncByName.Add(item.Name, new ActionEnum(Action.None));
                    LoadItemsInto(list, item.Children, depth + 1);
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

        public void Setup(bool force = false)
        {
            var targetType =
                ImageViewer.Image is AnimatedImage
                    ? ContextMenuType.AnimatedImage
                    : ContextMenuType.Default;

            if (!force && Type == targetType)
                return;

            foreach (var i in Items)
            {
                if (i is not ToolStripItem item)
                    continue;
                item.Click -= ContexMenuItemClicked;
                item.MouseEnter -= ItemMouseEnter;
                item.MouseLeave -= ItemMouseLeave;
            }
            Items.Clear();
            ShowImageMargin = ImageViewer.Config.ContextMenuShowMargin;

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
                            dropDownMenu.ShowImageMargin = ImageViewer
                                .Config
                                .ContextMenuShowMarginSub;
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

            if (MenuRenderer is not null)
            {
                StyleItems(Items);
                ApplyTheme();
            }

            RefreshItems();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (MenuRenderer is not null)
                ApplyWindowStyle(Handle, MenuRenderer.Dark);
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
                ApplyWindowStyle(control.Handle, MenuRenderer.Dark);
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
                ApplyWindowStyle(Handle, MenuRenderer.Dark);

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
                    ApplyWindowStyle(menuItem.DropDown.Handle, MenuRenderer.Dark);
                ApplyThemeToDropDowns(menuItem.DropDownItems);
            }
        }

        /// <summary>Rounds the popup's corners and sets its border colour (Windows 11 only, ignored elsewhere).</summary>
        private static void ApplyWindowStyle(IntPtr hwnd, bool dark)
        {
            int corner = DWMWCP_ROUNDSMALL;
            _ = DwmSetWindowAttribute(
                hwnd,
                DWMWA_WINDOW_CORNER_PREFERENCE,
                ref corner,
                sizeof(int)
            );
            int border = dark ? 0x00404040 : 0x00E5E5E5; // 0x00BBGGRR
            _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        }

        private static bool IsSystemDarkMode()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
                );
                return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
            }
            catch
            {
                return false;
            }
        }

        public void RefreshItems()
        {
            if (FileNameItem != -1 && FileNameCurrent != ImageViewer.File)
            {
                FileNameCurrent = ImageViewer.File;
                var item = Items_General[FileNameItem];
                if (item.Contains("[filename]"))
                {
                    // File Name
                    var fileNameItem = Items[item];
                    fileNameItem?.Text = item.Replace(
                        "[filename]",
                        ImageViewer.File == ""
                            ? "Clipboard Image"
                            : ImageViewer.File[(ImageViewer.File.LastIndexOf('\\') + 1)..]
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
                            ImageViewer.File == ""
                                ? "Clipboard Image"
                                : ImageViewer.File[(ImageViewer.File.LastIndexOf('\\') + 1)..];
                        var extension =
                            ImageViewer.File == "" ? "" : fileName[fileName.LastIndexOf('.')..];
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

            if (
                !ImageViewer.Config.ContextMenuShowMargin
                && !ImageViewer.Config.ContextMenuShowMarginSub
            )
                return;

            GetItemByFunc(Action.Flip)?.Checked = ImageViewer.Transform.FlippedX;
            GetItemByFunc(Action.FitToMonitorHeight)?.Checked = ImageViewer
                .Transform
                .FitToMonitorHeight;
            GetItemByFunc(Action.FitToMonitorWidth)?.Checked = ImageViewer
                .Transform
                .FitToMonitorWidth;
            GetItemByFunc(Action.ToggleSmoothing)?.Checked = ImageViewer.Appearance.Smoothing();
            GetItemByFunc(Action.ToggleBackground)?.Checked = ImageViewer
                .Appearance
                .BackgroundsForImagesWithTransparency;
            GetItemByFunc(Action.ToggleLock)?.Checked = ImageViewer.WindowManager.Locked;
            GetItemByFunc(Action.ToggleAlwaysOnTop)?.Checked = ImageViewer
                .WindowManager
                .AlwaysOnTop;
            GetItemByFunc(Action.ToggleTitleBar)?.Checked = ImageViewer.Config.ShowTitleBar;
            GetItemByFunc(Action.SortName)?.Checked =
                ImageViewer.Folder.SortImagesBy == SortBy.Name;
            GetItemByFunc(Action.SortDate)?.Checked =
                ImageViewer.Folder.SortImagesBy == SortBy.Date;
            GetItemByFunc(Action.SortDateModified)?.Checked =
                ImageViewer.Folder.SortImagesBy == SortBy.DateModified;
            GetItemByFunc(Action.SortDateCreated)?.Checked =
                ImageViewer.Folder.SortImagesBy == SortBy.DateCreated;
            GetItemByFunc(Action.SortSize)?.Checked =
                ImageViewer.Folder.SortImagesBy == SortBy.Size;
            GetItemByFunc(Action.SortAscending)?.Checked =
                ImageViewer.Folder.SortImagesByDir == SortDirection.Ascending;
            GetItemByFunc(Action.SortDescending)?.Checked =
                ImageViewer.Folder.SortImagesByDir == SortDirection.Descending;
        }

        private void ContexMenuItemClicked(object? sender, EventArgs e)
        {
            if (sender is not ToolStripItem item)
                return;

            if (
                item is ToolStripDropDownItem toolStripDropDownItem
                && !toolStripDropDownItem.HasDropDownItems
            )
                Close();

            var func = FuncByName[item.Name ?? ""];
            if (func is CustomAction customAction)
                ImageViewer.Actions.DoCustomAction(customAction.Value);
            else if (func is ActionEnum action)
                ImageViewer.Actions.DoAction(action.Value);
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
