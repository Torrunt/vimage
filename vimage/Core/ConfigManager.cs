using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

        private readonly FileSystemWatcher? FileWatcher;
        private bool ReloadConfigNextTick = false;

        private static Task<Config>? Loading;
        private static Task<(Config Config, List<Transition> Transitions)?>? LoadingTransitions;

        /// <summary>Starts loading the config file in the background.</summary>
        public static void StartLoading()
        {
            if (Loading != null)
                return;
            Loading = Task.Run(() => Config.Load(ConfigPath));

            // The open transition is needed before the window opens, so build the transitions in the background
            LoadingTransitions = Loading.ContinueWith(
                loading =>
                    loading.IsCompletedSuccessfully && loading.Result.OpenTransition != ""
                        ? (loading.Result, BuildTransitions(loading.Result))
                        : ((Config, List<Transition>)?)null,
                TaskScheduler.Default
            );
        }

        public static List<Transition> BuildTransitions(Config config) =>
            [.. Transitions.Get(config).Select(t => t.ToTransition())];

        public static List<Transition>? TakeLoadedTransitions(Config config)
        {
            var loading = LoadingTransitions;
            LoadingTransitions = null;
            try
            {
                return
                    loading?.GetAwaiter().GetResult() is { } loaded
                    && ReferenceEquals(loaded.Config, config)
                    ? loaded.Transitions
                    : null;
            }
            catch (Exception)
            {
                return null; // (built again on the main thread instead)
            }
        }

        public ConfigManager(ViewerContext context)
            : base(context)
        {
            // Load Config File
            try
            {
                var loading = Loading;
                Loading = null;
                Context.Config = loading?.GetAwaiter().GetResult() ?? Config.Load(ConfigPath);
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
                FileWatcher = new FileSystemWatcher(AppContext.BaseDirectory, ConfigFileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                };
                FileWatcher.Changed += OnConfigChanged;
                FileWatcher.Created += OnConfigChanged;
                FileWatcher.Deleted += OnConfigChanged;
                FileWatcher.Renamed += OnConfigChanged;
                FileWatcher.EnableRaisingEvents = true;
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
            Context.Config = Config.Load(ConfigPath);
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
            if (!File.Exists(ConfigPath))
                return;

            // Wait a bit for the config file to be unlocked
            Thread.Sleep(500);
            ReloadConfigNextTick = true;
            MessageWait.Wake();
        }
    }
}
