using System.Windows;
using System.Windows.Controls;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for CommandsList.xaml
    /// </summary>
    public sealed partial class CommandsList : Window
    {
        /// <summary>Command and description. A null command is a gap; an empty command is a note spanning the row.</summary>
        private static readonly (string? Command, string Description)[] Commands =
        [
            ("-x 0", "position of the window"),
            ("-y 0", ""),
            ("-zoom 0.0", "zoom level (1 = full size)"),
            ("-rotation 0", "rotation of the image (0, 90, 180, 270)"),
            ("-sizeX 0", "size of the window"),
            ("-sizeY 0", ""),
            ("-centerX 0.0", "position of the view center (use with sizeX/sizeY to crop view)"),
            ("-centerY 0.0", ""),
            ("-colour #FFFFFFFF", "image tint (white = no tint)"),
            ("-alpha 0", "transparency of the image (0-255)"),
            ("-speed 0.0", "playback speed of animated images (1 = 100%)"),
            (null, ""),
            ("-frame 0", "set the current frame of the animated gif"),
            ("-next", "go to the next image"),
            ("-prev", "go to the previous image"),
            ("-random", "go to a random image in the folder"),
            ("-reset", "reset all transformations (position, zoom, colour, rotation, etc)"),
            ("-clearMemory", "remove all current images/animations from vimage's memory"),
            ("-rerenderSVG", "Re-render image (if vector graphic) at the current zoom"),
            (null, ""),
            ("-fitToMonitorHeight", "Resizes image to the height of the current monitor"),
            ("-fitToMonitorWidth", "Resizes image to the width of the current monitor"),
            (
                "-fitToMonitorAuto",
                "Resizes image to the width or height of the current monitor based on its orientation"
            ),
            (null, ""),
            ("-toggleSync", "all following toggle commands will sync to the same value"),
            (null, ""),
            ("", "put 0/1 after a toggle command to set directly:"),
            ("-flip", "flips image left/right"),
            ("-smoothing", "toggles smoothing"),
            ("-background", "toggles background"),
            ("-lock", "toggles image lock"),
            ("-alwaysOnTop", "toggles Always On Top mode"),
            ("-clickThrough", "toggles Click-Through-Able mode"),
            ("-titleBar", "toggles window Title Bar"),
            ("-fullscreen", "toggles Fullscreen mode"),
            ("-taskbarIcon", "hides/shows window in the task bar"),
            ("-animation", "pauses/plays animation"),
            ("-defaultTransparency", "toggles default image transparency"),
        ];

        public CommandsList()
        {
            InitializeComponent();
            AddRows();
            SourceInitialized += (s, e) =>
            {
                MaxHeight = ActualHeight;
            };
        }

        private void AddRows()
        {
            foreach (var (command, description) in Commands)
            {
                int row = CommandsGrid.RowDefinitions.Count;
                CommandsGrid.RowDefinitions.Add(
                    new RowDefinition
                    {
                        Height = command is null ? new GridLength(12) : GridLength.Auto,
                    }
                );
                if (command is null)
                    continue;

                var descriptionText = new TextBlock
                {
                    Text = description,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2),
                };
                descriptionText.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "TextFillColorSecondaryBrush"
                );
                Grid.SetRow(descriptionText, row);
                Grid.SetColumn(descriptionText, command.Length == 0 ? 0 : 1);
                Grid.SetColumnSpan(descriptionText, command.Length == 0 ? 2 : 1);
                CommandsGrid.Children.Add(descriptionText);

                if (command.Length == 0)
                    continue;

                var commandText = new TextBlock
                {
                    Text = command,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    TextAlignment = TextAlignment.Right,
                    Margin = new Thickness(0, 3, 16, 1),
                };
                commandText.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    "AccentTextFillColorPrimaryBrush"
                );
                Grid.SetRow(commandText, row);
                CommandsGrid.Children.Add(commandText);
            }
        }
    }
}
