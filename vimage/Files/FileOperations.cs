using System.Diagnostics;
using System.IO;
using System.Threading;
using vimage.Core;
using vimage.Loading;
using Action = vimage.Common.Action;

namespace vimage.Files
{
    /// <summary>Actions on the current file (copying, deleting, etc).</summary>
    internal sealed class FileOperations(
        ViewerContext context,
        ImageLoader loader,
        FolderNavigator folder
    ) : Module(context)
    {
        private readonly ImageLoader Loader = loader;
        private readonly FolderNavigator Folder = folder;

        public override void Setup()
        {
            AddAction(Action.OpenAtLocation, OpenFileAtLocation);
            AddAction(Action.Delete, DeleteFile, needsFile: true);
            AddAction(Action.Copy, CopyFile);
            AddAction(Action.CopyAsImage, CopyAsImage);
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
                    using var image = MagickUtils.GetMagickImage(Context.File);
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
    }
}
