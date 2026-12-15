using System;
using System.IO;
using System.Threading;
using vimage.Common;
using vimage.Utils;

namespace vimage.Modules
{
    /// <summary>Manages the config file (loading, reloading and watching for changes).</summary>
    internal sealed class ConfigManager : Module
    {
        public new Config Config;
        private readonly FileSystemWatcher? ConfigFileWatcher;
        private bool ReloadConfigNextTick = false;

        public ConfigManager(ImageViewer viewer)
            : base(viewer)
        {
            // Load Config File
            try
            {
                Config = Config.Load(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")
                );
            }
            catch (UnauthorizedAccessException)
            {
                System.Windows.Forms.MessageBox.Show(
                    "vimage does not have write permissions for the folder it's located in.\nPlease place it somewhere else (or set it to run as admin).",
                    "vimage - Error"
                );
                Config = new Config();
            }

            if (Config.ListenForConfigChanges)
            {
                ConfigFileWatcher = new FileSystemWatcher(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "config.json"
                )
                {
                    NotifyFilter = NotifyFilters.LastWrite,
                };
                ConfigFileWatcher.Changed += new FileSystemEventHandler(OnConfigChanged);
                ConfigFileWatcher.EnableRaisingEvents = true;
            }
        }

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
            Config = Config.Load(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")
            );
            Viewer.OnConfigReloaded();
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
