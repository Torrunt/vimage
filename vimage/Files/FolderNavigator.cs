using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using vimage.Common;
using vimage.Core;
using vimage.Loading;
using Action = vimage.Common.Action;

namespace vimage.Files
{
    /// <summary>Controls the navigation of images in the same folder.</summary>
    internal sealed class FolderNavigator(ViewerContext context, ImageLoader loader)
        : Module(context)
    {
        private readonly ImageLoader Loader = loader;

        public List<string> FolderContents = [];
        public int FolderPosition = 0;

        public SortBy SortImagesBy = SortBy.Name;
        public SortDirection SortImagesByDir = SortDirection.Ascending;

        /// <summary>Files in the same order as the folder's Explorer window (null if not being used).</summary>
        private List<string>? ExplorerFolderOrder = null;

        private readonly Lock SortingLock = new();
        private bool SortChangedByUser = false;

        /// <summary>0=false, 1=next, -1=prev.</summary>
        private int PreloadingNextImage = 0;
        private bool PreloadNextImageStart = false;
        private bool PreloadingImage = false;

        private static readonly Random rnd = new();

        public override void Setup()
        {
            AddAction(Action.NextImage, NextImage, needsFile: true);
            AddAction(Action.PrevImage, PrevImage, needsFile: true);
            AddAction(Action.RandomImage, RandomImage, needsFile: true);

            AddSortBy(Action.SortName, SortBy.Name);
            AddSortBy(Action.SortDate, SortBy.Date);
            AddSortBy(Action.SortDateModified, SortBy.DateModified);
            AddSortBy(Action.SortDateCreated, SortBy.DateCreated);
            AddSortBy(Action.SortSize, SortBy.Size);
            AddSortDirection(Action.SortAscending, SortDirection.Ascending);
            AddSortDirection(Action.SortDescending, SortDirection.Descending);

            AddArgument("-next", NextImage);
            AddArgument("-prev", PrevImage);
            AddArgument("-random", RandomImage);
        }

        private void AddSortBy(Action action, SortBy by) =>
            AddAction(
                action,
                () => ChangeSortBy(by),
                isChecked: () => SortImagesBy == by,
                needsFile: true
            );

        private void AddSortDirection(Action action, SortDirection dir) =>
            AddAction(
                action,
                () => ChangeSortByDirection(dir),
                isChecked: () => SortImagesByDir == dir,
                needsFile: true
            );

        public override bool NeedsTick => PreloadNextImageStart;

        public override void LateUpdate()
        {
            if (PreloadNextImageStart)
                PreloadNextImage();
        }

        /// <summary>
        /// Gets/Sets the folder sorting.
        /// (threaded to avoid potential hang when having to check Windows for current folder sorting)
        /// </summary>
        public void DetectSorting(string file)
        {
            Task.Run(() =>
            {
                var (sortBy, sortDir, folderOrder) = FolderSorting.GetSorting(
                    Config.DefaultSortBy,
                    Config.DefaultSortDir,
                    file
                );
                lock (SortingLock)
                {
                    // User already changed the sort, don't overwrite it
                    if (SortChangedByUser)
                        return;
                    SortImagesBy = sortBy;
                    SortImagesByDir = sortDir;
                    ExplorerFolderOrder = folderOrder;
                }
            });
        }

        private void PreloadNextImage()
        {
            if (PreloadingImage || PreloadingNextImage == 0 || FolderContents.Count <= 1)
                return;

            PreloadingImage = true;
            PreloadNextImageStart = false;
            int count = FolderContents.Count;
            int pos = FolderPosition;

            // Try each image once at most (stops before getting back to the current image)
            for (int i = 1; i < count; i++)
            {
                pos = PreloadingNextImage == 1 ? (pos + 1) % count : (pos - 1 + count) % count;
                if (Graphics.PreloadImage(FolderContents[pos]))
                    break;
            }

            PreloadingNextImage = 0;
            PreloadingImage = false;
        }

        public void NextImage() => ChangeImageInDirection(1);

        public void PrevImage() => ChangeImageInDirection(-1);

        public void RandomImage()
        {
            GetFolderContents();
            int count = FolderContents.Count;
            if (count <= 1)
                return;

            // A random image other than the current one
            var inFolder = FolderPosition >= 0;
            int i = rnd.Next(inFolder ? count - 1 : count);
            if (inFolder && i >= FolderPosition)
                i++;

            // If that image can't be loaded, keep jumping ahead by a random amount to try the others.
            int step;
            do step = rnd.Next(1, count);
            while (GreatestCommonDivisor(step, count) != 1);

            var currentFile = Context.File;
            List<string>? missing = null;
            for (int n = 0; n < count; n++, i = (i + step) % count)
            {
                if (i == FolderPosition)
                    continue;

                var file = FolderContents[i];
                if (Loader.ChangeImage(file))
                {
                    FolderPosition = i;
                    // (removed after stepping through, so the indices don't shift while stepping)
                    if (missing != null)
                    {
                        FolderContents.RemoveAll(missing.Contains);
                        FolderPosition = FolderContents.IndexOf(file);
                    }
                    return;
                }
                if (!File.Exists(file))
                    (missing ??= []).Add(file);
            }

            if (missing != null)
                FolderContents.RemoveAll(missing.Contains);
            RestoreImage(currentFile);
        }

        private static int GreatestCommonDivisor(int a, int b)
        {
            while (b != 0)
                (a, b) = (b, a % b);
            return a;
        }

        private void ChangeImageInDirection(int dir)
        {
            GetFolderContents();
            if (FolderContents.Count <= 1)
                return;

            var currentFile = Context.File;
            var inFolder = FolderPosition >= 0;
            int pos = inFolder ? FolderPosition : (dir > 0 ? -1 : FolderContents.Count);
            int remaining = inFolder ? FolderContents.Count - 1 : FolderContents.Count;
            var tried = false;

            for (; remaining > 0; remaining--)
            {
                int i = pos + dir;
                if (i < 0 || i >= FolderContents.Count)
                {
                    if (!Config.LoopImageNavigation)
                        break;
                    i = dir > 0 ? 0 : FolderContents.Count - 1;
                }

                var file = FolderContents[i];
                tried = true;
                if (Loader.ChangeImage(file))
                {
                    FolderPosition = i;
                    Context.Update();

                    // Preload next image?
                    if (Config.PreloadNextImage)
                    {
                        PreloadingNextImage = dir;
                        PreloadNextImageStart = true;
                    }
                    return;
                }

                pos = i;
                if (!File.Exists(file))
                {
                    FolderContents.RemoveAt(i);
                    if (dir > 0)
                        pos--;
                }
            }
            if (tried)
                RestoreImage(currentFile);
        }

        /// <summary>Go back to the original image if failed to change to another one.</summary>
        private void RestoreImage(string currentFile)
        {
            if (!Loader.ChangeImage(currentFile))
            {
                // Can't load that either (ie: it was deleted)
                Context.CloseNextTick = true;
                return;
            }
            FolderPosition = FolderContents.IndexOf(currentFile);
            Context.Update();
        }

        public void ChangeSortBy(SortBy by)
        {
            lock (SortingLock)
            {
                if (by == SortImagesBy)
                    return;
                SortChangedByUser = true;
                SortImagesBy = by;
                ExplorerFolderOrder = null;

                SortImagesByDir =
                    SortImagesBy == SortBy.Name
                        ? SortDirection.Ascending
                        : SortDirection.Descending;
            }

            FolderContents.Clear();
            GetFolderContents();
        }

        public void ChangeSortByDirection(SortDirection dir)
        {
            lock (SortingLock)
            {
                if (dir == SortImagesByDir)
                    return;
                SortChangedByUser = true;
                SortImagesByDir = dir;
                ExplorerFolderOrder = null;
            }

            FolderContents.Clear();
            GetFolderContents();
        }

        public void GetFolderContents()
        {
            if (FolderContents.Count > 0)
                return;

            var file = Context.File;
            if (file == "")
            {
                FolderContents = [];
                return;
            }

            var directory = Path.GetDirectoryName(file);
            if (directory is null || !Directory.Exists(directory))
                return;

            if (GetFolderContentsFromExplorerOrder(directory))
                return;

            (string Path, FileInfo Info)[] contents =
            [
                .. new DirectoryInfo(directory)
                    .EnumerateFiles("*.*", SearchOption.TopDirectoryOnly)
                    .Select(f => (Path: Path.Join(directory, f.Name), Info: f))
                    .Where(f => MagickUtils.IsSupportedFileType(f.Path)),
            ];

            FolderContents = FolderSorting.Sort(contents, SortImagesBy, SortImagesByDir, directory);
            FolderPosition = IndexOfFile(FolderContents, file);
        }

        /// <summary>Uses the same order as the folder's Explorer window (if sorting by Folder and it's open).</summary>
        private bool GetFolderContentsFromExplorerOrder(string directory)
        {
            var order = ExplorerFolderOrder;
            if (order is null)
                return false;

            List<string> contents =
            [
                .. order
                    .Where(p =>
                        string.Equals(
                            Path.GetDirectoryName(p),
                            directory,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    .Select(p => Path.Join(directory, Path.GetFileName(p)))
                    .Where(MagickUtils.IsSupportedFileType),
            ];

            // Current image isn't in the window (ie: hidden file or the explorer window was closed)
            var position = IndexOfFile(contents, Context.File);
            if (position < 0)
                return false;

            FolderContents = contents;
            FolderPosition = position;
            return true;
        }

        private static int IndexOfFile(List<string> files, string file) =>
            files.FindIndex(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase));
    }
}
