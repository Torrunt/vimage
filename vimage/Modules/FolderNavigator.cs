using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using vimage.Common;
using vimage.Display;
using vimage.Utils;
using Action = vimage.Common.Action;

namespace vimage.Modules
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
                var (sortBy, sortDir, folderOrder) = WindowsFileSorting.GetSorting(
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

        public void NextImage()
        {
            GetFolderContents();
            if (FolderContents.Count <= 1)
                return;

            if (!Config.LoopImageNavigation && FolderPosition == FolderContents.Count - 1)
                return;

            // Images after this one, then the ones before it (if looping)
            var files = FolderContents.Skip(FolderPosition + 1);
            if (Config.LoopImageNavigation)
                files = files.Concat(FolderContents.Take(FolderPosition));
            if (!ChangeToFirstLoadableImage([.. files]))
                return;

            Context.Update();

            // Preload next image?
            if (Config.PreloadNextImage)
            {
                PreloadingNextImage = 1;
                PreloadNextImageStart = true;
            }
        }

        public void PrevImage()
        {
            GetFolderContents();
            if (FolderContents.Count <= 1)
                return;

            if (!Config.LoopImageNavigation && FolderPosition == 0)
                return;

            // Images before this one, then the ones after it (if looping)
            var files = FolderContents.Take(Math.Max(FolderPosition, 0)).Reverse();
            if (Config.LoopImageNavigation || FolderPosition < 0)
                files = files.Concat(FolderContents.Skip(FolderPosition + 1).Reverse());
            if (!ChangeToFirstLoadableImage([.. files]))
                return;

            Context.Update();

            // Preload next image?
            if (Config.PreloadNextImage)
            {
                PreloadingNextImage = -1;
                PreloadNextImageStart = true;
            }
        }

        public void RandomImage()
        {
            GetFolderContents();
            if (FolderContents.Count <= 1)
                return;

            // The other images in a random order
            string[] files = [.. FolderContents.Where((_, i) => i != FolderPosition)];
            rnd.Shuffle(files);
            _ = ChangeToFirstLoadableImage(files);
        }

        /// <summary>
        /// Changes to the first image in the list that can be loaded.
        /// If none of them can be it goes back to the current image (closes vimage if that can't be loaded either).
        /// Returns false if it didn't change images.
        /// </summary>
        private bool ChangeToFirstLoadableImage(IReadOnlyList<string> files)
        {
            if (files.Count == 0)
                return false;

            var currentFile = Context.File;
            foreach (var file in files)
            {
                if (Loader.ChangeImage(file))
                {
                    FolderPosition = FolderContents.IndexOf(file);
                    return true;
                }
                if (!File.Exists(file))
                    FolderContents.Remove(file);
            }

            // None of them loaded - go back to the current image
            // (ChangeImage disposes the current image before trying to load the new one)
            if (!Loader.ChangeImage(currentFile))
            {
                // Can't load that either (ie: it was deleted)
                Context.CloseNextTick = true;
                return false;
            }
            FolderPosition = FolderContents.IndexOf(currentFile);
            Context.Update();
            return false;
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
                    .Where(f => ImageViewerUtils.IsSupportedFileType(f.Path)),
            ];

            switch (SortImagesBy)
            {
                case SortBy.Name:
                {
                    FolderContents = [.. contents.Select(f => f.Path)];
                    FolderContents.Sort(new WindowsFileSorting.NaturalStringComparer());
                    if (SortImagesByDir == SortDirection.Descending)
                        FolderContents.Reverse();
                    break;
                }
                case SortBy.Date:
                {
                    // Get the same "Date" Windows Explorer uses for images - date taken or the earliest of date created/modified
                    var datesTaken = WindowsShell.GetDatesTaken(directory);
                    DateTime date((string Path, FileInfo Info) f)
                    {
                        if (datesTaken.TryGetValue(f.Info.Name, out var taken))
                            return taken;
                        var created = f.Info.CreationTimeUtc;
                        var modified = f.Info.LastWriteTimeUtc;
                        return created < modified ? created : modified;
                    }
                    FolderContents.AddRange(
                        (
                            SortImagesByDir == SortDirection.Ascending
                                ? contents.OrderBy(date)
                                : contents.OrderByDescending(date)
                        ).Select(f => f.Path)
                    );
                    break;
                }
                case SortBy.DateModified:
                {
                    FolderContents.AddRange(
                        (
                            SortImagesByDir == SortDirection.Ascending
                                ? contents.OrderBy(f => f.Info.LastWriteTime)
                                : contents.OrderByDescending(f => f.Info.LastWriteTime)
                        ).Select(f => f.Path)
                    );
                    break;
                }
                case SortBy.DateCreated:
                {
                    FolderContents.AddRange(
                        (
                            SortImagesByDir == SortDirection.Ascending
                                ? contents.OrderBy(f => f.Info.CreationTime)
                                : contents.OrderByDescending(f => f.Info.CreationTime)
                        ).Select(f => f.Path)
                    );
                    break;
                }
                case SortBy.Size:
                {
                    FolderContents.AddRange(
                        (
                            SortImagesByDir == SortDirection.Ascending
                                ? contents.OrderBy(f => f.Info.Length)
                                : contents.OrderByDescending(f => f.Info.Length)
                        ).Select(f => f.Path)
                    );
                    break;
                }
            }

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
                    .Where(ImageViewerUtils.IsSupportedFileType),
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
