using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for CommandsList.xaml
    /// </summary>
    public sealed partial class CommandsList : Window
    {
        /// <summary>Command and the language key of its description. A null command is a gap; an empty command is a note spanning the row.</summary>
        private static readonly (string? Command, string DescriptionKey)[] Commands =
        [
            ("-x 0", "Commands.X"),
            ("-y 0", ""),
            ("-zoom 0.0", "Commands.Zoom"),
            ("-rotation 0", "Commands.Rotation"),
            ("-sizeX 0", "Commands.SizeX"),
            ("-sizeY 0", ""),
            ("-centerX 0.0", "Commands.CenterX"),
            ("-centerY 0.0", ""),
            ("-colour #FFFFFFFF", "Commands.Colour"),
            ("-alpha 0", "Commands.Alpha"),
            ("-speed 0.0", "Commands.Speed"),
            (null, ""),
            ("-frame 0", "Commands.Frame"),
            ("-next", "Commands.Next"),
            ("-prev", "Commands.Prev"),
            ("-random", "Commands.Random"),
            ("-reset", "Commands.Reset"),
            ("-clearMemory", "Commands.ClearMemory"),
            ("-rerenderSVG", "Commands.RerenderSVG"),
            (null, ""),
            ("-slideshowTransitions fade,zoom", "Commands.SlideshowTransitions"),
            ("-slideshowInterval 5000", "Commands.SlideshowInterval"),
            (null, ""),
            ("-fitToMonitorHeight", "Commands.FitToMonitorHeight"),
            ("-fitToMonitorWidth", "Commands.FitToMonitorWidth"),
            ("-fitToMonitorAuto", "Commands.FitToMonitorAuto"),
            (null, ""),
            ("-toggleSync", "Commands.ToggleSync"),
            (null, ""),
            ("", "Commands.ToggleNote"),
            ("-flip", "Commands.Flip"),
            ("-smoothing", "Commands.Smoothing"),
            ("-background", "Commands.Background"),
            ("-lock", "Commands.Lock"),
            ("-alwaysOnTop", "Commands.AlwaysOnTop"),
            ("-clickThrough", "Commands.ClickThrough"),
            ("-titleBar", "Commands.TitleBar"),
            ("-fullscreen", "Commands.Fullscreen"),
            ("-slideshow", "Commands.Slideshow"),
            ("-slideshowShuffle", "Commands.SlideshowShuffle"),
            ("-taskbarIcon", "Commands.TaskbarIcon"),
            ("-animation", "Commands.Animation"),
            ("-defaultTransparency", "Commands.DefaultTransparency"),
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
            foreach (var (command, descriptionKey) in Commands)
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
                    Text = descriptionKey.Length > 0 ? Translations.Get(descriptionKey) : "",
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
