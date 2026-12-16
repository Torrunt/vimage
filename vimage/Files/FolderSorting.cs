using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using vimage.Common;

namespace vimage.Files
{
    /// <summary>Sorts the files in a folder for navigation and gets the sorting used by Windows Explorer.</summary>
    internal static partial class FolderSorting
    {
        [System.Security.SuppressUnmanagedCodeSecurity]
        private static partial class SafeNativeMethods
        {
            [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
            public static partial int StrCmpLogicalW(string psz1, string psz2);
        }

        private sealed class NaturalStringComparer : IComparer<string>
        {
            public int Compare(string? a, string? b)
            {
                return SafeNativeMethods.StrCmpLogicalW(a ?? "", b ?? "");
            }
        }

        /// <summary>
        /// Gets the sorting to use for the file's folder.
        /// If sorting by Folder; gets it from the folder's Explorer window (sorts by name if it isn't open).
        /// </summary>
        public static (SortBy, SortDirection, List<string>? FolderOrder) GetSorting(
            SortBy sortBy,
            SortDirection sortDir,
            string file
        )
        {
            if (sortBy != SortBy.Folder)
            {
                return (
                    sortBy,
                    sortDir == SortDirection.Folder ? SortDirection.Ascending : sortDir,
                    null
                );
            }

            // Get sort column info from window with corresponding name
            var (sort, order) = WindowsShell.GetWindowsSortOrder(file);
            if (sort is null)
            {
                // Default sorting if folder was closed
                return (SortBy.Name, SortDirection.Ascending, null);
            }

            // Direction
            if (sort[0] == '-')
            {
                sort = sort[1..];
                sortDir = SortDirection.Descending;
            }
            else
                sortDir = SortDirection.Ascending;

            // By
            sortBy = sort switch
            {
                "System.ItemDate" => SortBy.Date,
                "System.DateModified" => SortBy.DateModified,
                "System.DateCreated" => SortBy.DateCreated,
                "System.Size" => SortBy.Size,
                _ => SortBy.Name,
            };

            return (sortBy, sortDir, order);
        }

        /// <summary>Gets the paths of the files in sorted order.</summary>
        /// <param name="directory">The folder all the files are in.</param>
        public static List<string> Sort(
            (string Path, FileInfo Info)[] files,
            SortBy sortBy,
            SortDirection direction,
            string directory
        )
        {
            switch (sortBy)
            {
                case SortBy.Name:
                {
                    List<string> paths = [.. files.Select(f => f.Path)];
                    paths.Sort(new NaturalStringComparer());
                    if (direction == SortDirection.Descending)
                        paths.Reverse();
                    return paths;
                }
                case SortBy.Date:
                {
                    // Get the same "Date" Windows Explorer uses for images - date taken or the earliest of date created/modified
                    var datesTaken = WindowsShell.GetDatesTaken(directory);
                    return SortByKey(info =>
                    {
                        if (datesTaken.TryGetValue(info.Name, out var taken))
                            return taken;
                        var created = info.CreationTimeUtc;
                        var modified = info.LastWriteTimeUtc;
                        return created < modified ? created : modified;
                    });
                }
                case SortBy.DateModified:
                    return SortByKey(info => info.LastWriteTime);
                case SortBy.DateCreated:
                    return SortByKey(info => info.CreationTime);
                case SortBy.Size:
                    return SortByKey(info => info.Length);
                default:
                    return [];
            }

            List<string> SortByKey<TKey>(Func<FileInfo, TKey> key) =>
                [
                    .. (
                        direction == SortDirection.Ascending
                            ? files.OrderBy(f => key(f.Info))
                            : files.OrderByDescending(f => key(f.Info))
                    ).Select(f => f.Path),
                ];
        }
    }
}
