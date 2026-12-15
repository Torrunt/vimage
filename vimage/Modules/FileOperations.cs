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
    internal sealed class FileOperations(ImageViewer viewer) : Module(viewer)
    {
        public override void Setup()
        {
            AddAction(Action.Close, () => Viewer.CloseNextTick = true);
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
            if (Viewer.File == "")
                return;

            var fileName = Viewer.File;
            var folder = Viewer.Folder;

            folder.GetFolderContents();
            if (folder.FolderContents.Count == 1)
            {
                Viewer.Image?.Dispose();
                Viewer.Image = null;
                Viewer.CloseNextTick = true;
            }
            else
            {
                folder.NextImage();
                Graphics.RemoveFileFromMemory(fileName);
                folder.FolderContents.Remove(fileName);
            }

            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                fileName,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin
            );
        }

        public void CopyFile()
        {
            if (Viewer.File == "")
            {
                // No file (viewing clipboard image?) - copy as image instead
                CopyAsImage();
                return;
            }

            var thread = new Thread(() =>
            {
                System.Windows.Forms.Clipboard.SetFileDropList([Viewer.File]);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public void CopyAsImage()
        {
            var thread = new Thread(() =>
            {
                if (Viewer.File == "")
                {
                    // No File (viewing clipboard image?)
                    var clipboardBitmap = Viewer.Loader.ClipboardBitmap;
                    if (clipboardBitmap == null)
                        return;
                    System.Windows.Forms.Clipboard.SetImage(clipboardBitmap);
                }
                else
                {
                    using var image = Graphics.GetMagickImage(Viewer.File);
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
            if (Viewer.File == "")
                return;
            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{Viewer.File}\"",
                    UseShellExecute = true,
                }
            );
        }

        /// <param name="full">Whether to keep the current state (size, position, zoom, etc) in the new window.</param>
        public void OpenDuplicateWindow(bool full = false)
        {
            List<string> arguments = [$"\"{Viewer.File}\""];
            if (full)
                arguments.AddRange(Viewer.GetStateArguments());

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
