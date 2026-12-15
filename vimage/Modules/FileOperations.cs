using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using vimage.Display;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Actions on the current file or the app itself.</summary>
    /// <param name="getAllStateArguments">Gets the arguments that recreate the state of all modules (see Module.GetStateArguments).</param>
    internal sealed class FileOperations(
        ViewerContext context,
        ImageLoader loader,
        FolderNavigator folder,
        Func<IEnumerable<string>> getAllStateArguments
    ) : Module(context)
    {
        private readonly ImageLoader Loader = loader;
        private readonly FolderNavigator Folder = folder;
        private readonly Func<IEnumerable<string>> GetAllStateArguments = getAllStateArguments;

        public override void Setup()
        {
            AddAction(Action.Close, () => Context.CloseNextTick = true);
            AddAction(Action.ExitAll, ExitAllInstances);
            AddAction(Action.OpenSettings, OpenConfig);
            AddAction(Action.VisitWebsite, VisitWebsite);
            AddAction(Action.OpenAtLocation, OpenFileAtLocation);
            AddAction(Action.Delete, DeleteFile, needsFile: true);
            AddAction(Action.Copy, CopyFile);
            AddAction(Action.CopyAsImage, CopyAsImage);
            AddAction(Action.OpenDuplicateImage, () => OpenDuplicateWindow());
            AddAction(Action.OpenFullDuplicateImage, () => OpenDuplicateWindow(true));
        }

        public void DeleteFile()
        {
            if (Context.File == "")
                return;

            var fileName = Context.File;

            Folder.GetFolderContents();
            if (Folder.FolderContents.Count == 1)
            {
                Context.Image?.Dispose();
                Context.Image = null;
                Context.CloseNextTick = true;
            }
            else
            {
                Folder.NextImage();
                Graphics.RemoveFileFromMemory(fileName);
                Folder.FolderContents.Remove(fileName);
            }

            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                fileName,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin
            );
        }

        public void CopyFile()
        {
            if (Context.File == "")
            {
                // No file (viewing clipboard image?) - copy as image instead
                CopyAsImage();
                return;
            }

            var thread = new Thread(() =>
            {
                System.Windows.Forms.Clipboard.SetFileDropList([Context.File]);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public void CopyAsImage()
        {
            var thread = new Thread(() =>
            {
                if (Context.File == "")
                {
                    // No File (viewing clipboard image?)
                    var clipboardBitmap = Loader.ClipboardBitmap;
                    if (clipboardBitmap == null)
                        return;
                    System.Windows.Forms.Clipboard.SetImage(clipboardBitmap);
                }
                else
                {
                    using var image = Graphics.GetMagickImage(Context.File);
                    if (image == null)
                        return;
                    using var ms = new MemoryStream();
                    image.Write(ms, ImageMagick.MagickFormat.Png32);
                    ms.Position = 0;
                    var data = new System.Windows.Forms.DataObject();
                    data.SetData("PNG", false, ms);
                    System.Windows.Forms.Clipboard.SetDataObject(data, true);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public void OpenFileAtLocation()
        {
            if (Context.File == "")
                return;
            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{Context.File}\"",
                    UseShellExecute = true,
                }
            );
        }

        /// <param name="full">Whether to keep the current state (size, position, zoom, etc) in the new window.</param>
        public void OpenDuplicateWindow(bool full = false)
        {
            List<string> arguments = [$"\"{Context.File}\""];
            if (full)
                arguments.AddRange(GetAllStateArguments());

            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath,
                    Arguments = string.Join(' ', arguments),
                }
            );
        }

        public static void ExitAllInstances()
        {
            var current = Process.GetCurrentProcess();
            Process
                .GetProcessesByName(current.ProcessName)
                .Where(t => t.Id != current.Id)
                .ToList()
                .ForEach(t => t.Kill());

            current.Kill();
        }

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
                new ProcessStartInfo
                {
                    FileName = Path.Combine(AppContext.BaseDirectory, "config.json"),
                    UseShellExecute = true,
                }
            );
        }

        public static void VisitWebsite()
        {
            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "http://torrunt.net/vimage",
                    UseShellExecute = true,
                }
            );
        }
    }
}
