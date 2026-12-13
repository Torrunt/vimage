using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using vimage.Common;

namespace vimage.Utils
{
    internal sealed partial class WindowsFileSorting
    {
        [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
        public static partial int StrCmpLogicalW(string psz1, string psz2);

        [System.Security.SuppressUnmanagedCodeSecurity]
        internal static partial class SafeNativeMethods
        {
            [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
            public static partial int StrCmpLogicalW(string psz1, string psz2);
        }

        public sealed class NaturalStringComparer : IComparer<string>
        {
            public int Compare(string? a, string? b)
            {
                return SafeNativeMethods.StrCmpLogicalW(a ?? "", b ?? "");
            }
        }

        public sealed class NaturalFileInfoNameComparer : IComparer<FileInfo>
        {
            public int Compare(FileInfo? a, FileInfo? b)
            {
                return SafeNativeMethods.StrCmpLogicalW(a?.Name ?? "", b?.Name ?? "");
            }
        }

        /// <summary>
        /// Gets the sort column from an Explorer window that has the file's folder open.
        /// Also gets the files in the order the window is showing them.
        /// </summary>
        public static (string? Sort, List<string>? Order) GetWindowsSortOrder(string fileName)
        {
            if (fileName == "")
                return (null, null);
            var directory = Path.GetDirectoryName(fileName);
            if (directory is null)
                return (null, null);
            var parentFolder = Path.GetFileName(directory);
            if (parentFolder is null)
                return (null, null);

            var shellWindowsType = Type.GetTypeFromProgID("Shell.Application");
            if (shellWindowsType is null)
                return (null, null);
            dynamic? shell = Activator.CreateInstance(shellWindowsType);
            if (shell is null)
                return (null, null);
            foreach (var window in shell.Windows())
            {
                var view = window.Document;
                if (view is null)
                    continue;

                var folderPath = view.Folder?.Self?.Path;
                if (string.IsNullOrEmpty(folderPath))
                    continue;
                if (!string.Equals(folderPath, directory, StringComparison.OrdinalIgnoreCase))
                    continue;

                string sortColumns = view.SortColumns;

                // can be sorted by multiple columns (eg: date then name) - just return first one
                var firstSemi = sortColumns.IndexOf(';');
                var firstProp = sortColumns[5..firstSemi]; // strip off "prop:" prefix

                // Get actual file order from the explorer window (supports multiple column sorting)
                List<string>? order = null;
                try
                {
                    order = WindowsShell.GetViewOrder(window);
                }
                catch (Exception)
                {
                    // Ignore errors - fallback to default sorting if we can't get the order from the window
                }

                return (firstProp, order);
            }
            return (null, null);
        }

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
            var (sort, order) = GetWindowsSortOrder(file);
            if (sort is null)
            {
                // Default sorting if folder was closed
                return (
                    sortBy == SortBy.Folder ? SortBy.Name : sortBy,
                    sortDir == SortDirection.Folder ? SortDirection.Ascending : sortDir,
                    null
                );
            }

            // Direction
            if (sort[0] == '-')
            {
                sort = sort[1..];

                if (sortDir == SortDirection.Folder)
                    sortDir = SortDirection.Descending;
            }
            else if (sortDir == SortDirection.Folder)
                sortDir = SortDirection.Ascending;

            // By
            if (sortBy == SortBy.Folder)
            {
                sortBy = sort switch
                {
                    "System.ItemDate" => SortBy.Date,
                    "System.DateModified" => SortBy.DateModified,
                    "System.DateCreated" => SortBy.DateCreated,
                    "System.Size" => SortBy.Size,
                    _ => SortBy.Name,
                };
            }

            return (sortBy, sortDir, order);
        }
    }
}
