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

        /// <summary>Sorted list of supported files in a folder with their position.</summary>
        private sealed record FolderListing(
            string File,
            SortBy SortBy,
            SortDirection SortDir,
            List<string> Contents,
            int Position
        );

        private Task<FolderListing?>? BackgroundListing;
        private volatile bool ListingFolder = false;

        /// <summary>Direction of the image to start preloading (0=none, 1=next, -1=prev).</summary>
        private int PreloadDirection = 0;

        private string[]? PreloadFiles;
        private readonly ImagePreloader Preloader = new();

        /// <summary>Called before changing to another image, while the current one is still loaded.</summary>
        public event Action<int>? ImageChanging;

        /// <summary>Called if no other image could be loaded (before going back to the original one).</summary>
        public event System.Action? ImageChangeFailed;

        /// <summary>The max amount of images to attempt to preload (when skipping images that fail to load).</summary>
        private const int MaxPreloadAttempts = 10;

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

        private bool CanPreload =>
            Config.PreloadNextImage && Graphics.MaxTextures >= 3 && Graphics.MaxAnimations >= 2;

        public override bool NeedsTick => PreloadDirection != 0 || PreloadFiles != null;

        public override void LateUpdate()
        {
            // (done after the new image has been drawn)
            if (PreloadDirection != 0)
                PreloadNextImage();
            if (PreloadFiles is string[] files)
            {
                PreloadFiles = null;
                Preloader.Preload(files);
            }
        }

        /// <summary>Preloads the first valid image in the list (skips files that fail be load).</summary>
        public void Preload(string[] files)
        {
            if (!CanPreload || files.Length == 0)
                return;
            PreloadDirection = 0;
            PreloadFiles = files;
        }

        /// <summary>
        /// Gets/Sets the folder sorting.
        /// (threaded to avoid potential hang with large folders or when having to check Windows for current folder sorting)
        /// </summary>
        public void DetectSorting(string file)
        {
            BackgroundListing = Task.Run(() =>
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
                        return null;
                    SortImagesBy = sortBy;
                    SortImagesByDir = sortDir;
                    ExplorerFolderOrder = folderOrder;
                }

                ListingFolder = true;
                try
                {
                    return ListFolder(file, sortBy, sortDir, folderOrder);
                }
                catch (Exception)
                {
                    return null;
                }
            });
        }

        private void PreloadNextImage()
        {
            int dir = PreloadDirection;
            PreloadDirection = 0;
            int count = FolderContents.Count;
            if (count <= 1)
                return;

            // Get short list of the images to preload (just in-case some fail to load and need to be skipped)
            var files = new string[Math.Min(count - 1, MaxPreloadAttempts)];
            int pos = FolderPosition;
            for (int i = 0; i < files.Length; i++)
            {
                pos = dir == 1 ? (pos + 1) % count : (pos - 1 + count) % count;
                files[i] = FolderContents[pos];
            }
            Preloader.Preload(files);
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

            ImageChanging?.Invoke(1);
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

        /// <summary>If true; next/prev loops even if it's turned off in the config (used by Slideshow).</summary>
        public bool AlwaysLoop { get; set; }

        /// <summary>Whether there are any other images in the folder.</summary>
        public bool HasOtherImages()
        {
            GetFolderContents();
            return FolderContents.Count > 1;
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
                    if (!AlwaysLoop && !Config.LoopImageNavigation)
                        break;
                    i = dir > 0 ? 0 : FolderContents.Count - 1;
                }

                var file = FolderContents[i];
                if (!tried)
                    ImageChanging?.Invoke(dir);
                tried = true;
                if (Loader.ChangeImage(file))
                {
                    FolderPosition = i;
                    Context.Update();

                    // Preload next image?
                    if (CanPreload)
                        PreloadDirection = dir;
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

        /// <summary>
        /// Changes to the first of these images (in the folder) that loads.
        /// Returns false if none of them could be loaded.
        /// </summary>
        public bool ChangeToFirstLoadable(IEnumerable<string> files)
        {
            GetFolderContents();
            var currentFile = Context.File;
            var tried = false;
            foreach (var file in files)
            {
                var index = IndexOfFile(FolderContents, file);
                if (index < 0 || index == FolderPosition)
                    continue;

                tried = true;
                if (Loader.ChangeImage(file))
                {
                    FolderPosition = index;
                    Context.Update();
                    return true;
                }
                if (!File.Exists(file))
                {
                    FolderContents.RemoveAt(index);
                    if (index < FolderPosition)
                        FolderPosition--;
                }
            }
            if (tried)
                RestoreImage(currentFile);
            return false;
        }

        /// <summary>Go back to the original image if failed to change to another one.</summary>
        private void RestoreImage(string currentFile)
        {
            ImageChangeFailed?.Invoke();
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

            BackgroundListing = null;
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

            BackgroundListing = null;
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

            // Use the list calculated in the background
            var background = BackgroundListing;
            BackgroundListing = null;
            var listing =
                background is not null && (ListingFolder || background.IsCompleted)
                    ? background.GetAwaiter().GetResult()
                    : null;
            if (
                listing is null
                || !string.Equals(listing.File, file, StringComparison.OrdinalIgnoreCase)
                || listing.SortBy != SortImagesBy
                || listing.SortDir != SortImagesByDir
            )
                listing = ListFolder(file, SortImagesBy, SortImagesByDir, ExplorerFolderOrder);

            if (listing is null)
                return;
            FolderContents = listing.Contents;
            FolderPosition = listing.Position;
        }

        /// <summary>Gets a list of supported files in the file's folder (thread safe).</summary>
        private static FolderListing? ListFolder(
            string file,
            SortBy sortBy,
            SortDirection sortDir,
            List<string>? explorerOrder
        )
        {
            var directory = Path.GetDirectoryName(file);
            if (directory is null || !Directory.Exists(directory))
                return null;

            if (explorerOrder is not null)
            {
                var ordered = GetExplorerOrderContents(directory, explorerOrder);
                var position = IndexOfFile(ordered, file);
                // (unless the file isn't in the window, ie: hidden file or the explorer window was closed)
                if (position >= 0)
                    return new FolderListing(file, sortBy, sortDir, ordered, position);
            }

            (string Path, FileInfo Info)[] files =
            [
                .. new DirectoryInfo(directory)
                    .EnumerateFiles("*.*", SearchOption.TopDirectoryOnly)
                    .Select(f => (Path: f.FullName, Info: f))
                    .Where(f => MagickUtils.IsSupportedFileType(f.Path)),
            ];

            var contents = FolderSorting.Sort(files, sortBy, sortDir, directory);
            return new FolderListing(file, sortBy, sortDir, contents, IndexOfFile(contents, file));
        }

        /// <summary>Get files in the same order as the folder's Explorer window.</summary>
        private static List<string> GetExplorerOrderContents(
            string directory,
            List<string> order
        ) =>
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

        private static int IndexOfFile(List<string> files, string file) =>
            files.FindIndex(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase));
    }
}
