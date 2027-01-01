using System;
using System.Windows;
using vimage.Common;

namespace vimage_settings
{
    public sealed partial class App : Application
    {
        private static Config? config;
        public static Config? Config
        {
            get => config;
            set => config = value;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            if (AppWindows.FocusExistingInstance())
                Environment.Exit(0);
            AppWindows.KeepAboveImages(this);
            base.OnStartup(e);

            try
            {
                config = Config.Load(
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")
                );
            }
            catch (UnauthorizedAccessException)
            {
                ShowNoWritePermissionError();
            }

            Translations.SetLanguage(config?.Language);
            UpdateSharedText();

            if (config?.CheckForUpdates == true)
                _ = UpdateChecker.CheckAsync();
        }

        public static void UpdateSharedText()
        {
            Current.Resources["ToggleSwitch.On"] = Translations.Get("ToggleSwitch.On");
            Current.Resources["ToggleSwitch.Off"] = Translations.Get("ToggleSwitch.Off");
        }

        public static void ShowNoWritePermissionError() =>
            MessageBox.Show(
                Translations.Get("Error.NoWritePermission"),
                Translations.Get("Error.Title")
            );
    }
}
