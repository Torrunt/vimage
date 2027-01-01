using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace vimage.Common
{
    [JsonConverter(typeof(JsonStringEnumConverter<SortBy>))]
    public enum SortBy
    {
        Folder,
        Name,
        Date,
        DateModified,
        DateCreated,
        Size,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<SortDirection>))]
    public enum SortDirection
    {
        Folder,
        Ascending,
        Descending,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<SizingOption>))]
    public enum SizingOption
    {
        FitWidth,
        FitHeight,
        FitAuto,
        KeepZoom,
        FullSize,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<LimitImagesToMonitorOption>))]
    public enum LimitImagesToMonitorOption
    {
        None,
        Height,
        Width,
        Auto,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<ZoomAnchorOption>))]
    public enum ZoomAnchorOption
    {
        TopLeft,
        Center,
        Cursor,
    }

    public sealed class ContextMenuItem(
        string name,
        ActionFunc? func = null,
        List<ContextMenuItem>? children = null
    )
    {
        public string Name = name;
        public ActionFunc? Func = func;
        public List<ContextMenuItem>? Children = children;
    }

    public sealed class CustomActionItem(string name, string func)
    {
        public string Name = name;
        public string Func = func;
    }

    public sealed class Config
    {
        public bool OpenAtMousePosition { get; set; } = true;
        public bool SmoothingDefault { get; set; } = true;
        public bool Mipmapping { get; set; } = true;
        public bool UseOverlay { get; set; } = true;
        public bool ZoomAnimation { get; set; } = true;
        public bool FitToMonitorAnimation { get; set; } = true;
        public bool RotateAnimation { get; set; } = false;
        public bool Fullscreen { get; set; } = false;
        public string FullscreenBackgroundColour { get; set; } = "#B4000000";
        public bool FullscreenBackgroundBlur { get; set; } = false;
        public bool FullscreenBackgroundFade { get; set; } = true;
        public bool BackgroundForImagesWithTransparencyDefault { get; set; } = false;
        public string BackgroundColour { get; set; } = "#4D000000";
        public string TransparencyToggleValue { get; set; } = "#BEFFFFFF";
        public SizingOption ImageSizing { get; set; } = SizingOption.FitWidth;
        public LimitImagesToMonitorOption LimitImagesToMonitor { get; set; } =
            LimitImagesToMonitorOption.Auto;

        public bool PositionLargeWideImagesInCorner { get; set; } = true;
        public bool LoopImageNavigation { get; set; } = true;
        public bool PreloadNextImage { get; set; } = true;
        public bool ClearMemoryOnResetImage { get; set; } = true;
        public bool ShowTitleBar { get; set; } = false;
        public bool OpenSettingsEXE { get; set; } = true;
        public bool ListenForConfigChanges { get; set; } = true;
        public int MinImageSize { get; set; } = 64;
        public int SmoothingMinImageSize { get; set; } = 65;
        public int ZoomSpeed { get; set; } = 4;
        public int ZoomSpeedFast { get; set; } = 10;
        public int ZoomAnimationDuration { get; set; } = 150;
        public int RotateAnimationDuration { get; set; } = 200;

        public string NextImageTransition { get; set; } = "";
        public int? NextImageTransitionDuration { get; set; }
        public string PrevImageTransition { get; set; } = "";
        public int? PrevImageTransitionDuration { get; set; }
        public string OpenTransition { get; set; } = "";
        public string CloseTransition { get; set; } = "";

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public int? OpenAnimationDuration { get; set; } = 250;

        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public int? CloseAnimationDuration { get; set; } = 100;

        public int FullscreenBackgroundFadeInDuration { get; set; } = 200;
        public int FullscreenBackgroundFadeOutDuration { get; set; } = 150;

        public int SlideshowInterval { get; set; } = 5000;
        public bool SlideshowShuffle { get; set; } = false;
        public List<string> SlideshowTransitions { get; set; } = [Transitions.DefaultTransition];
        public List<TransitionConfig>? CustomTransitions { get; set; }

        public bool ZoomRelativeToWindow { get; set; } = true;
        public ZoomAnchorOption ZoomAnchor { get; set; } = ZoomAnchorOption.Center;
        public ZoomAnchorOption ZoomAltAnchor { get; set; } = ZoomAnchorOption.TopLeft;
        public int MoveSpeed { get; set; } = 2;
        public int MoveSpeedFast { get; set; } = 10;
        public int AdjustPlaybackSpeedAmount { get; set; } = 10;
        public int MaxTextures { get; set; } = 80;
        public int MaxAnimations { get; set; } = 8;
        public int MaxTextureSize { get; set; } = 10000;

        /// <summary>Language code of the file in the languages folder to use. Will use the user's Windows setting if empty.</summary>
        public string Language { get; set; } = "";

        public bool CheckForUpdates { get; set; } = true;
        public int SettingsWindowWidth { get; set; } = 900;
        public int SettingsWindowHeight { get; set; } = 650;

        public SortBy DefaultSortBy { get; set; } = SortBy.Folder;
        public SortDirection DefaultSortDir { get; set; } = SortDirection.Folder;

        public string CropToolFillColour { get; set; } = "#78FFFFFF";
        public string CropToolOutlineColour { get; set; } = "#FF000000";
        public int CropToolOutlineThickness { get; set; } = 2;

        public Dictionary<Action, List<string>> Controls = new()
        {
            [Action.Drag] = ["MOUSELEFT"],
            [Action.Close] = ["ESC", "BACKSPACE"],
            [Action.OpenContextMenu] = ["MOUSERIGHT"],
            [Action.PrevImage] = ["LEFT", "PAGE UP", "MOUSE4"],
            [Action.NextImage] = ["RIGHT", "PAGE DOWN", "MOUSE5"],

            [Action.RotateClockwise] = ["UP"],
            [Action.RotateAntiClockwise] = ["DOWN"],
            [Action.Flip] = ["F"],
            [Action.FitToMonitorHeight] = ["CTRL+MOUSEMIDDLE"],
            [Action.FitToMonitorWidth] = ["SHIFT+MOUSEMIDDLE"],
            [Action.FitToMonitorAuto] = ["MOUSEMIDDLE"],
            [Action.FitToMonitorAlt] = ["RSHIFT", "LSHIFT"],
            [Action.ZoomIn] = ["SCROLLUP"],
            [Action.ZoomOut] = ["SCROLLDOWN"],
            [Action.ZoomFaster] = ["RSHIFT", "LSHIFT"],
            [Action.ZoomAlt] = ["RCTRL", "CTRL"],
            [Action.DragLimitToMonitorBounds] = ["ALT"],

            [Action.ToggleSmoothing] = ["S"],
            [Action.ToggleBackground] = ["B"],
            [Action.ToggleLock] = [],
            [Action.ToggleAlwaysOnTop] = ["L"],
            [Action.ToggleTitleBar] = [],
            [Action.ToggleFullscreen] = ["F11"],
            [Action.ToggleSlideshow] = ["F5"],
            [Action.ToggleSlideshowShuffle] = [],

            [Action.PauseAnimation] = ["SPACE"],
            [Action.PrevFrame] = ["<"],
            [Action.NextFrame] = [">"],
            [Action.PlaybackSpeedIncrease] = ["PLUS"],
            [Action.PlaybackSpeedDecrease] = ["MINUS"],
            [Action.PlaybackSpeedReset] = ["0"],

            [Action.OpenSettings] = [""],
            [Action.ResetImage] = ["R"],
            [Action.OpenAtLocation] = ["O"],
            [Action.Delete] = ["DELETE"],
            [Action.Copy] = ["CTRL+C"],
            [Action.CopyAsImage] = ["ALT+C"],
            [Action.OpenDuplicateImage] = ["C"],
            [Action.OpenFullDuplicateImage] = ["SHIFT+C"],
            [Action.RandomImage] = ["M"],

            [Action.MoveLeft] = ["CTRL+LEFT", "RCTRL+LEFT"],
            [Action.MoveRight] = ["CTRL+RIGHT", "RCTRL+RIGHT"],
            [Action.MoveUp] = ["CTRL+UP", "RCTRL+UP"],
            [Action.MoveDown] = ["CTRL+DOWN", "RCTRL+DOWN"],

            [Action.TransparencyToggle] = ["T"],
            [Action.TransparencyIncrease] = ["T+SCROLLDOWN"],
            [Action.TransparencyDecrease] = ["T+SCROLLUP"],
            [Action.Crop] = ["X"],
            [Action.UndoCrop] = ["CTRL+Z"],
            [Action.ExitAll] = ["SHIFT+ESC"],
            [Action.RerenderSVG] = ["SHIFT+R"],

            [Action.VisitWebsite] = [],

            [Action.SortName] = [],
            [Action.SortDate] = [],
            [Action.SortDateModified] = [],
            [Action.SortDateCreated] = [],
            [Action.SortSize] = [],
            [Action.SortAscending] = [],
            [Action.SortDescending] = [],
        };

        [ThreadStatic]
        private static bool SkipDefaultMenus;

        public List<ContextMenuItem> ContextMenu = SkipDefaultMenus ? null! : DefaultContextMenu();
        public List<ContextMenuItem> ContextMenu_Animation = SkipDefaultMenus
            ? null!
            : DefaultContextMenuAnimation();

        public int ContextMenu_Animation_InsertAtIndex { get; set; } = 2;
        public bool ContextMenuShowMargin { get; set; } = false;
        public bool ContextMenuShowMarginSub { get; set; } = true;

        public List<CustomActionItem> CustomActions =
        [
            new CustomActionItem("EDIT PAINT", @"mspaint.exe %f"),
            new CustomActionItem(
                "EDIT PAINTDOTNET",
                "\"C:\\Program Files\\Paint.NET\\PaintDotNet.exe\" %f"
            ),
            new CustomActionItem(
                "TOGGLE OVERLAY MODE",
                "-toggleSync -clickThrough -alwaysOnTop -defaultTransparency"
            ),
            new CustomActionItem("TOGGLE TASKBAR", "-taskbarIcon"),
        ];

        public Dictionary<string, List<string>> CustomActionBindings = new()
        {
            ["EDIT PAINT"] = [],
            ["EDIT PAINTDOTNET"] = [],
            ["TOGGLE OVERLAY MODE"] = ["SHIFT+L"],
            ["TOGGLE TASKBAR"] = ["SHIFT+G"],
        };

        public const string DefaultMenuKeyPrefix = "DefaultMenu.";

        private static ContextMenuItem MenuItem(
            string key,
            Action action,
            List<ContextMenuItem>? children = null
        ) => new(Translations.Get(DefaultMenuKeyPrefix + key), new ActionEnum(action), children);

        private static ContextMenuItem MenuSeparator() => new("-", new ActionEnum(Action.None));

        public static List<ContextMenuItem> DefaultContextMenu() =>
            [
                MenuItem("Close", Action.Close),
                MenuSeparator(),
                MenuItem("Next", Action.NextImage),
                MenuItem("Previous", Action.PrevImage),
                new ContextMenuItem(
                    Translations.Get(DefaultMenuKeyPrefix + "SortBy"),
                    children:
                    [
                        MenuItem("SortName", Action.SortName),
                        MenuItem("SortDate", Action.SortDate),
                        MenuItem("SortDateModified", Action.SortDateModified),
                        MenuItem("SortDateCreated", Action.SortDateCreated),
                        MenuItem("SortSize", Action.SortSize),
                        MenuSeparator(),
                        MenuItem("SortAscending", Action.SortAscending),
                        MenuItem("SortDescending", Action.SortDescending),
                    ]
                ),
                MenuSeparator(),
                MenuItem("RotateRight", Action.RotateClockwise),
                MenuItem("RotateLeft", Action.RotateAntiClockwise),
                MenuItem("Flip", Action.Flip),
                MenuItem("FitToHeight", Action.FitToMonitorHeight),
                MenuItem("FitToWidth", Action.FitToMonitorWidth),
                MenuItem("Smoothing", Action.ToggleSmoothing),
                MenuItem("AlwaysOnTop", Action.ToggleAlwaysOnTop),
                MenuItem("Fullscreen", Action.ToggleFullscreen),
                new ContextMenuItem(
                    Translations.Get(DefaultMenuKeyPrefix + "Slideshow"),
                    children:
                    [
                        MenuItem("SlideshowPlay", Action.ToggleSlideshow),
                        MenuItem("SlideshowShuffle", Action.ToggleSlideshowShuffle),
                        MenuSeparator(),
                        new ContextMenuItem(
                            "Transitions",
                            new ActionEnum(Action.SlideshowTransitions)
                        ),
                    ]
                ),
                MenuItem("Reset", Action.ResetImage),
                MenuSeparator(),
                new ContextMenuItem(
                    Translations.Get(DefaultMenuKeyPrefix + "Edit"),
                    new CustomAction("EDIT PAINT")
                ),
                MenuItem("Copy", Action.Copy),
                MenuItem("Delete", Action.Delete),
                MenuSeparator(),
                new ContextMenuItem("[filename.14]", new ActionEnum(Action.OpenAtLocation)),
                MenuSeparator(),
                MenuItem("Settings", Action.OpenSettings),
                new ContextMenuItem("vimage [version]", new ActionEnum(Action.VisitWebsite)),
            ];

        public static List<ContextMenuItem> DefaultContextMenuAnimation() =>
            [MenuItem("PausePlay", Action.PauseAnimation), MenuSeparator()];

        /// <summary>Updates context menu labels from one language to another, ignoring any that were changed by the user manually.</summary>
        public static void RelabelContextMenu(
            List<ContextMenuItem> items,
            IReadOnlyDictionary<string, string> from,
            IReadOnlyDictionary<string, string> to
        )
        {
            Dictionary<string, string> keyByLabel = [];
            AddDefaultLabels(keyByLabel, from);
            AddDefaultLabels(keyByLabel, Translations.LoadTable(Translations.DefaultLanguage));
            foreach (var language in Translations.Available())
            {
                if (language.Code != Translations.DefaultLanguage)
                    AddDefaultLabels(keyByLabel, Translations.LoadTable(language.Code));
            }
            Relabel(items, keyByLabel, to);
        }

        private static void AddDefaultLabels(
            Dictionary<string, string> keyByLabel,
            IReadOnlyDictionary<string, string> table
        )
        {
            foreach (var (key, label) in table)
            {
                if (key.StartsWith(DefaultMenuKeyPrefix, StringComparison.Ordinal))
                    keyByLabel.TryAdd(label, key);
            }
        }

        private static void Relabel(
            List<ContextMenuItem> items,
            Dictionary<string, string> keyByLabel,
            IReadOnlyDictionary<string, string> to
        )
        {
            foreach (var item in items)
            {
                if (
                    keyByLabel.TryGetValue(item.Name, out var key)
                    && to.TryGetValue(key, out var label)
                )
                    item.Name = label;
                if (item.Children is not null)
                    Relabel(item.Children, keyByLabel, to);
            }
        }

        private static readonly JsonTypeInfo<Config> JsonInfo = new JsonContext(
            new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                IncludeFields = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }
        ).Config;

        /// <summary>
        /// Serialize Config to JSON and save to file
        /// </summary>
        public void Save(string path)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(this, JsonInfo);
            File.WriteAllText(path, json);
        }

        /// <summary>
        /// Loads and parses a config JSON file. If it doesn't exist, a default one will be made.
        /// </summary>
        public static Config Load(string path)
        {
            if (!File.Exists(path))
            {
                Translations.SetLanguage(null);
                var cfg = new Config();
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(cfg, JsonInfo));
                return cfg;
            }

            Config config;
            SkipDefaultMenus = true;
            try
            {
                config = System.Text.Json.JsonSerializer.Deserialize<Config>(
                    File.ReadAllText(path),
                    JsonInfo
                ) ?? new Config();
            }
            finally
            {
                SkipDefaultMenus = false;
            }

            // Build any missing default menus in the configured language
            Translations.SetLanguage(config.Language);
            config.ContextMenu ??= DefaultContextMenu();
            config.ContextMenu_Animation ??= DefaultContextMenuAnimation();

            // Add any missing controls from the default config
            foreach (var (action, controls) in new Config().Controls)
                config.Controls.TryAdd(action, controls);

            return config;
        }
    }
}
