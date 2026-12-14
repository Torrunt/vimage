using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SFML.Graphics;
using vimage.Display;

namespace vimage.Modules
{
    /// <summary>Actions on the current file or the app itself.</summary>
    internal sealed class FileOperations(ImageViewer viewer)
    {
        public void DeleteFile()
        {
            if (viewer.File == "")
                return;

            var fileName = viewer.File;
            var folder = viewer.Folder;

            folder.GetFolderContents();
            if (folder.FolderContents.Count == 1)
            {
                viewer.Image?.Dispose();
                viewer.Image = null;
                viewer.CloseNextTick = true;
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
            if (viewer.File == "")
            {
                // No file (viewing clipboard image?) - copy as image instead
                CopyAsImage();
                return;
            }

            var thread = new Thread(() =>
            {
                System.Windows.Forms.Clipboard.SetFileDropList([viewer.File]);
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public void CopyAsImage()
        {
            var thread = new Thread(() =>
            {
                if (viewer.File == "")
                {
                    // No File (viewing clipboard image?)
                    var clipboardBitmap = viewer.Loader.ClipboardBitmap;
                    if (clipboardBitmap == null)
                        return;
                    System.Windows.Forms.Clipboard.SetImage(clipboardBitmap);
                }
                else
                {
                    using var image = Graphics.GetMagickImage(viewer.File);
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
            if (viewer.File == "")
                return;
            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{viewer.File}\"",
                    UseShellExecute = true,
                }
            );
        }

        public void OpenDuplicateWindow(bool full = false)
        {
            var transform = viewer.Transform;
            var imageColor = viewer.Appearance.ImageColor;

            var view = viewer.Window.GetView();
            var startInfo = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath,
                Arguments = $"\"{viewer.File}\"",
            };
            if (full)
            {
                startInfo.Arguments += $" -sizeX {transform.Size.X}";
                startInfo.Arguments += $" -sizeY {transform.Size.Y}";
                startInfo.Arguments += $" -centerX {view.Center.X}";
                startInfo.Arguments += $" -centerY {view.Center.Y}";
                if (transform.CurrentZoom != 1)
                    startInfo.Arguments += $" -zoom {transform.CurrentZoom}";
                if (transform.FlippedX)
                    startInfo.Arguments += " -flip";
                if (transform.Rotation != 0)
                    startInfo.Arguments += $" -rotation {transform.Rotation}";
                if (viewer.WindowManager.AlwaysOnTop)
                    startInfo.Arguments += " -alwaysOnTop";
                if (imageColor != Color.White)
                {
                    string colour =
                        "#"
                        + imageColor.A.ToString("X2", null)
                        + imageColor.R.ToString("X2", null)
                        + imageColor.G.ToString("X2", null)
                        + imageColor.B.ToString("X2", null);
                    startInfo.Arguments += $" -colour {colour}";
                }
                startInfo.Arguments += $" -x {viewer.Window.Position.X}";
                startInfo.Arguments += $" -y {viewer.Window.Position.Y}";
            }
            Console.WriteLine(startInfo.Arguments);
            _ = Process.Start(startInfo);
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
            if (viewer.Config.OpenSettingsEXE)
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
