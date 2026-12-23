using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage.Core
{
    /// <summary>Manages the config file (loading, reloading, watching for changes and opening it).</summary>
    internal sealed class ConfigManager : Module
    {
        private const string ConfigFileName = "config.json";
        private static readonly string ConfigPath = Path.Combine(
            AppContext.BaseDirectory,
            ConfigFileName
        );

        /// <summary>Called after the config file has been changed and reloaded.</summary>
        public event System.Action? Reloaded;

        private readonly FileSystemWatcher? ConfigFileWatcher;
        private bool ReloadConfigNextTick = false;

        private static Task<Config>? Loading;

        /// <summary>Starts loading the config file in the background.</summary>
        public static void StartLoading() => Loading ??= Task.Run(LoadConfig);

        private static Config LoadConfig()
        {
            var config = Config.Load(ConfigPath);
            Translations.SetLanguage(config.Language);
            return config;
        }

        public ConfigManager(ViewerContext context)
            : base(context)
        {
            // Load Config File
            try
            {
                var loading = Loading;
                Loading = null;
                Context.Config = loading?.GetAwaiter().GetResult() ?? LoadConfig();
            }
            catch (UnauthorizedAccessException)
            {
                System.Windows.Forms.MessageBox.Show(
                    Translations.Get("Error.NoWritePermission"),
                    Translations.Get("Error.Title")
                );
                Context.Config = new Config();
            }

            if (Config.ListenForConfigChanges)
            {
                ConfigFileWatcher = new FileSystemWatcher(AppContext.BaseDirectory, ConfigFileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite,
                };
                ConfigFileWatcher.Changed += new FileSystemEventHandler(OnConfigChanged);
                ConfigFileWatcher.EnableRaisingEvents = true;
            }
        }

        public override void Setup() => AddAction(Action.OpenSettings, OpenConfig);

        public override bool NeedsTick => ReloadConfigNextTick;

        public override bool Update(float deltaTime)
        {
            if (ReloadConfigNextTick)
            {
                ReloadConfig();
                ReloadConfigNextTick = false;
            }
            return false;
        }

        private void ReloadConfig()
        {
            Context.Config = LoadConfig();
            Reloaded?.Invoke();
        }

        /// <summary>Opens the settings app (or the config file if it's not available).</summary>
        public void OpenConfig()
        {
            if (Config.OpenSettingsEXE)
            {
                string vimage_settings = Path.Combine(
                    AppContext.BaseDirectory,
                    "vimage_settings.exe"
                );
                if (File.Exists(vimage_settings))
                {
                    _ = Process.Start(vimage_settings);
                    return;
                }
            }

            _ = Process.Start(
                new ProcessStartInfo { FileName = ConfigPath, UseShellExecute = true }
            );
        }

        private void OnConfigChanged(object source, FileSystemEventArgs e)
        {
            // Wait a bit for the config file to be unlocked
            Thread.Sleep(500);
            ReloadConfigNextTick = true;
            MessageWait.Wake();
        }
    }
}
