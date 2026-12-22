using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>Searchable list of the file types supported by vimage</summary>
    public sealed partial class FileAssociations : UserControl
    {
        private List<FileTypeInfo>? Types;
        private readonly List<FileTypeRow> Rows = [];
        private ICollectionView? View;

        private bool LoadStarted = false;
        private bool RefreshingDefaults = false;
        private bool RefreshAgain = false;
        private Window? OwnerWindow;

        public FileAssociations()
        {
            InitializeComponent();
            IsVisibleChanged += OnIsVisibleChanged;
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (OwnerWindow is not null)
                return;
            OwnerWindow = Window.GetWindow(this);
            // Refresh on refocus (user came back from windows settings?)
            OwnerWindow?.Activated += (_, _) =>
            {
                if (IsVisible && Types is not null)
                    _ = RefreshDefaults();
            };
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible)
                return;
            if (!LoadStarted)
            {
                LoadStarted = true;
                _ = Load();
            }
            else if (Types is not null)
                _ = RefreshDefaults();
        }

        private async Task Load()
        {
            UpdateRegistration();
            if (!FileAssociationRegistry.VimageExists)
            {
                ShowWarning(
                    "vimage.exe wasn't found next to the settings app, so file types can't be listed or registered."
                );
                return;
            }

            LoadingPanel.Visibility = Visibility.Visible;
            Types = await FileAssociationRegistry.LoadFileTypes();
            LoadingPanel.Visibility = Visibility.Collapsed;
            if (Types is null)
            {
                ShowWarning("Couldn't get the list of supported file types from vimage.exe.");
                UpdateRegistration();
                return;
            }

            var byExtension = Types.ToDictionary(t => t.Extension);
            foreach (var extension in FileTypes.Common)
            {
                if (byExtension.Remove(extension, out var type))
                    Rows.Add(new FileTypeRow(type.Extension, type.Description, isCommon: true));
            }
            foreach (
                var type in byExtension.Values.OrderBy(t => t.Extension, StringComparer.Ordinal)
            )
                Rows.Add(new FileTypeRow(type.Extension, type.Description, isCommon: false));

            View = CollectionViewSource.GetDefaultView(Rows);
            View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FileTypeRow.Group)));
            View.Filter = FilterRow;
            TypeList.ItemsSource = View;

            // Update registration if vimage folder was moved
            var registeredPath = FileAssociationRegistry.RegisteredPath;
            if (
                FileAssociationRegistry.IsRegistered
                && !FileAssociationRegistry.IsRegisteredHere
                && (registeredPath is null || !File.Exists(registeredPath))
            )
                _ = TryRun(() => FileAssociationRegistry.Register(Types));

            UpdateRegistration();
            await RefreshDefaults();
        }

        private void UpdateRegistration()
        {
            var exists = FileAssociationRegistry.VimageExists;
            var registered = FileAssociationRegistry.IsRegistered;
            var registeredHere = FileAssociationRegistry.IsRegisteredHere;

            string description =
                "Tell Windows that this app can be used to open these file types, so it can be set as their default.";
            string buttonText = "Register";
            if (!exists)
            {
                description = "vimage.exe wasn't found in this folder.";
            }
            else if (registeredHere)
            {
                description =
                    "vimage has been registered with Windows for these file types. Click Set defaults to pick it as their default.";
                buttonText = "Unregister";
            }
            else if (registered)
            {
                description =
                    $"Registered to another copy of vimage ({FileAssociationRegistry.RegisteredPath}).";
                buttonText = "Register this copy";
            }

            RegisterCard.Description = description;
            RegisterButton.Content = buttonText;
            RegisterButton.IsEnabled = registeredHere || (exists && Types is not null);

            // The accent goes to the next step: Register, then Set defaults
            SetAccent(RegisterButton, !registeredHere);
            SetAccent(SetDefaultsButton, registeredHere);
            SetDefaultsButton.IsEnabled = registered;
        }

        /// <summary>Updates which app each file type currently opens with.</summary>
        private async Task RefreshDefaults()
        {
            if (RefreshingDefaults)
            {
                RefreshAgain = true;
                return;
            }
            RefreshingDefaults = true;
            try
            {
                do
                {
                    RefreshAgain = false;
                    var rows = Rows.ToList();
                    var defaults = await Task.Run(() =>
                        rows.Select(r => FileAssociationRegistry.GetCurrentDefault(r.Extension))
                            .ToList()
                    );
                    for (int i = 0; i < rows.Count; i++)
                        rows[i].SetCurrentDefault(defaults[i].AppName, defaults[i].IsVimage);
                } while (RefreshAgain);
            }
            finally
            {
                RefreshingDefaults = false;
            }
        }

        private void Register_Click(object sender, RoutedEventArgs e)
        {
            var succeeded = FileAssociationRegistry.IsRegisteredHere
                ? TryRun(FileAssociationRegistry.Unregister)
                : Types is not null && TryRun(() => FileAssociationRegistry.Register(Types));
            if (!succeeded)
                return;
            UpdateRegistration();
            _ = RefreshDefaults();
        }

        // Windows only lets default apps be changed in Settings (the list updates when this window is focused again)
        private void SetDefaults_Click(object sender, RoutedEventArgs e) =>
            TryRun(FileAssociationRegistry.OpenDefaultAppsSettings);

        private static void SetAccent(Button button, bool accent)
        {
            if (accent)
                button.SetResourceReference(StyleProperty, "AccentButtonStyle");
            else
                button.ClearValue(StyleProperty);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var empty = SearchBox.Text.Length == 0;
            SearchPlaceholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            ClearSearchButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

            if (View is null)
                return;
            View.Refresh();
            NoResultsText.Visibility = View.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearSearch_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Clear();
            _ = SearchBox.Focus();
        }

        private bool FilterRow(object item)
        {
            var search = SearchBox.Text.Trim();
            if (search.Length == 0 || item is not FileTypeRow row)
                return true;
            return row.Extension.Contains(search, StringComparison.OrdinalIgnoreCase)
                || row.Description.Contains(search, StringComparison.OrdinalIgnoreCase);
        }

        private void ShowWarning(string message)
        {
            InfoText.Text = message;
            InfoGlyph.Text = "\uE7BA";
            InfoGlyph.SetResourceReference(
                TextBlock.ForegroundProperty,
                "SystemFillColorCautionBrush"
            );
            InfoBar.SetResourceReference(
                Border.BackgroundProperty,
                "InfoBarWarningSeverityBackgroundBrush"
            );
        }

        private static bool TryRun(System.Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "vimage - Error");
                return false;
            }
        }
    }
}
