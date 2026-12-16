using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

// ComImport is used instead of GeneratedComInterface as the Explorer window comes from Shell.Application (which uses built-in COM)
#pragma warning disable SYSLIB1096

namespace vimage.Files
{
    /// <summary>Gets info from Windows Explorer / the Windows Shell (for matching how a folder is sorted).</summary>
    internal static partial class WindowsShell
    {
        private const uint SVGIO_ALLVIEW = 0x2;
        private const uint SVGIO_FLAG_VIEWORDER = 0x80000000;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        private static readonly Guid SID_STopLevelBrowser = new(
            "4C96BE40-915C-11CF-99D3-00AA004AE837"
        );
        private static readonly Guid BHID_EnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");
        private static PropertyKey PKEY_Photo_DateTaken = new(
            new Guid("14B81DA1-0135-4D31-96D9-6CBFC9671A99"),
            36867
        );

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
                    order = GetViewOrder(window);
                }
                catch (Exception)
                {
                    // Ignore errors - fallback to default sorting if we can't get the order from the window
                }

                return (firstProp, order);
            }
            return (null, null);
        }

        /// <summary>
        /// Gets the files in the order they're being shown in an Explorer window.
        /// Returns null if it can't be read.
        /// </summary>
        public static List<string>? GetViewOrder(object explorerWindow)
        {
            if (explorerWindow is not IServiceProvider serviceProvider)
                return null;

            IShellBrowser? browser = null;
            object? viewObj = null;
            IShellItemArray? items = null;
            try
            {
                var sid = SID_STopLevelBrowser;
                var iid = typeof(IShellBrowser).GUID;
                if (serviceProvider.QueryService(ref sid, ref iid, out var browserPtr) != 0)
                    return null;
                browser = (IShellBrowser)GetObjectAndRelease(browserPtr);

                if (browser.QueryActiveShellView(out var viewPtr) != 0)
                    return null;
                viewObj = GetObjectAndRelease(viewPtr);
                if (viewObj is not IFolderView view)
                    return null;

                var iidArray = typeof(IShellItemArray).GUID;
                if (
                    view.Items(SVGIO_ALLVIEW | SVGIO_FLAG_VIEWORDER, ref iidArray, out var arrayPtr)
                    != 0
                )
                    return null;
                items = (IShellItemArray)GetObjectAndRelease(arrayPtr);

                if (items.GetCount(out var count) != 0)
                    return null;
                var paths = new List<string>((int)count);
                for (uint i = 0; i < count; i++)
                {
                    if (items.GetItemAt(i, out var item) != 0)
                        continue;
                    try
                    {
                        var path = GetFileSystemPath(item); // null for things that aren't files (ie: in a zip)
                        if (path is not null)
                            paths.Add(path);
                    }
                    finally
                    {
                        Release(item);
                    }
                }
                return paths;
            }
            finally
            {
                Release(items);
                Release(viewObj);
                Release(browser);
            }
        }

        /// <summary>
        /// Gets the "Date taken" of every file in the folder that has one (as UTC, keyed by file name).
        /// This matches the "Date" column used in Windows Explorer.
        /// </summary>
        public static Dictionary<string, DateTime> GetDatesTaken(string directory)
        {
            var dates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            IShellItem? folder = null;
            IEnumShellItems? items = null;
            try
            {
                // Going through the folder's items is a lot faster than getting each file by its path
                var iid = typeof(IShellItem).GUID;
                if (
                    SHCreateItemFromParsingName(directory, IntPtr.Zero, ref iid, out var folderPtr)
                    != 0
                )
                    return dates;
                folder = (IShellItem)GetObjectAndRelease(folderPtr);

                var bhid = BHID_EnumItems;
                var iidEnum = typeof(IEnumShellItems).GUID;
                if (folder.BindToHandler(IntPtr.Zero, ref bhid, ref iidEnum, out var enumPtr) != 0)
                    return dates;
                items = (IEnumShellItems)GetObjectAndRelease(enumPtr);

                while (items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
                {
                    try
                    {
                        if (item.GetFileTime(ref PKEY_Photo_DateTaken, out var fileTime) != 0)
                            continue;
                        var path = GetFileSystemPath((IShellItem)item);
                        if (path is null)
                            continue;
                        long ticks =
                            ((long)fileTime.dwHighDateTime << 32) | (uint)fileTime.dwLowDateTime;
                        dates[Path.GetFileName(path)] = DateTime.FromFileTimeUtc(ticks);
                    }
                    finally
                    {
                        Release(item);
                    }
                }
            }
            catch (Exception)
            {
                // Ignore errors - files without a date will just use the date modified
            }
            finally
            {
                Release(items);
                Release(folder);
            }
            return dates;
        }

        private static string? GetFileSystemPath(IShellItem item)
        {
            if (item.GetDisplayName(SIGDN_FILESYSPATH, out var namePtr) != 0)
                return null;
            var path = Marshal.PtrToStringUni(namePtr);
            Marshal.FreeCoTaskMem(namePtr);
            return path;
        }

        private static object GetObjectAndRelease(IntPtr pointer)
        {
            var obj = Marshal.GetObjectForIUnknown(pointer);
            _ = Marshal.Release(pointer);
            return obj;
        }

        private static void Release(object? obj)
        {
            if (obj is not null && Marshal.IsComObject(obj))
                _ = Marshal.ReleaseComObject(obj);
        }

        [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int SHCreateItemFromParsingName(
            string pszPath,
            IntPtr pbc,
            ref Guid riid,
            out IntPtr ppv
        );

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey(Guid fmtid, uint pid)
        {
            public Guid FormatId = fmtid;
            public uint PropertyId = pid;
        }

        // COM interfaces - methods have to be in the same order as the real interface (unused ones are placeholders)

        [ComImport]
        [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
        }

        [ComImport]
        [Guid("000214E2-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            void GetWindow(); // IOleWindow
            void ContextSensitiveHelp(); // IOleWindow
            void InsertMenusSB();
            void SetMenuSB();
            void RemoveMenusSB();
            void SetStatusTextSB();
            void EnableModelessSB();
            void TranslateAcceleratorSB();
            void BrowseObject();
            void GetViewStateStream();
            void GetControlWindow();
            void SendControlMsg();

            [PreserveSig]
            int QueryActiveShellView(out IntPtr ppshv);
        }

        [ComImport]
        [Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView
        {
            void GetCurrentViewMode();
            void SetCurrentViewMode();
            void GetFolder();
            void Item();
            void ItemCount();

            [PreserveSig]
            int Items(uint uFlags, ref Guid riid, out IntPtr ppv);
        }

        [ComImport]
        [Guid("B63EA76D-1F85-456F-A19C-48159EFA858B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemArray
        {
            void BindToHandler();
            void GetPropertyStore();
            void GetPropertyDescriptionList();
            void GetAttributes();

            [PreserveSig]
            int GetCount(out uint pdwNumItems);

            [PreserveSig]
            int GetItemAt(uint dwIndex, out IShellItem ppsi);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig]
            int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent();

            [PreserveSig]
            int GetDisplayName(uint sigdnName, out IntPtr ppszName);
        }

        [ComImport]
        [Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem2
        {
            void BindToHandler();
            void GetParent();
            void GetDisplayName();
            void GetAttributes();
            void Compare();
            void GetPropertyStore();
            void GetPropertyStoreWithCreateObject();
            void GetPropertyStoreForKeys();
            void GetPropertyDescriptionList();
            void Update();
            void GetProperty();
            void GetCLSID();

            [PreserveSig]
            int GetFileTime(ref PropertyKey key, out FILETIME pft);
        }

        [ComImport]
        [Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumShellItems
        {
            [PreserveSig]
            int Next(uint celt, out IShellItem2 rgelt, out uint pceltFetched);
        }
    }
}
