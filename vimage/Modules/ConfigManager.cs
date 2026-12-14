using System;
using System.IO;
using System.Threading;
using SFML.Graphics;
using vimage.Common;
using vimage.Utils;

namespace vimage.Modules
{
    /// <summary>Manages the config file (loading, reloading and watching for changes).</summary>
    internal sealed class ConfigManager
    {
        private readonly ImageViewer viewer;

        public Config Config;
        private readonly FileSystemWatcher? ConfigFileWatcher;
        public bool ReloadConfigNextTick = false;

        public ConfigManager(ImageViewer viewer)
        {
            this.viewer = viewer;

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

        public void ReloadConfig()
        {
            Config = Config.Load(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")
            );
            viewer.Input.Controls.Update(Config);

            // Update ContextMenu
            var contextMenu = viewer.ContextMenu;
            if (contextMenu is not null)
            {
                contextMenu.FileNameCurrent = "";
                contextMenu.LoadItems(
                    Config.ContextMenu,
                    Config.ContextMenu_Animation,
                    Config.ContextMenu_Animation_InsertAtIndex
                );
                contextMenu.Setup(true);
            }

            // Update Background Colour?
            var appearance = viewer.Appearance;
            var backColour = System.Drawing.ColorTranslator.FromHtml(Config.BackgroundColour);
            var newBackColour = new Color(backColour.R, backColour.G, backColour.B, backColour.A);
            if (appearance.BackgroundColour != newBackColour)
            {
                appearance.BackgroundColour = newBackColour;
                if (appearance.BackgroundsForImagesWithTransparency)
                    viewer.Update();
            }

            if (viewer.WindowManager.ShowTitleBar != Config.ShowTitleBar)
                _ = viewer.WindowManager.ToggleTitleBar();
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
