using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Registers vimage with Windows (for the current user) to make it easier to set it as the default app for file types it supports.
    /// </summary>
    internal static class FileAssociationRegistry
    {
        private const string AppName = "vimage";
        private const string AppDescription = "A simplistic image viewer";
        private const string ProgIdPrefix = "vimage.";
        private const string ClassesKey = @"Software\Classes";
        private const string ApplicationKey = @"Software\Classes\Applications\vimage.exe";
        private const string CapabilitiesKey = @"Software\vimage\Capabilities";
        private const string RegisteredApplicationsKey = @"Software\RegisteredApplications";

        public static readonly string VimagePath = Path.Combine(
            AppContext.BaseDirectory,
            "vimage.exe"
        );

        public static bool VimageExists => File.Exists(VimagePath);

        private static string OpenCommand => $"\"{VimagePath}\" \"%1\"";

        /// <summary>Get list of supported file types (from vimage.exe).</summary>
        public static async Task<List<FileTypeInfo>?> LoadFileTypes()
        {
            if (!VimageExists)
                return null;

            var output = Path.Combine(
                Path.GetTempPath(),
                $"vimage_filetypes_{Guid.NewGuid():N}.json"
            );
            try
            {
                var startInfo = new ProcessStartInfo(VimagePath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                startInfo.ArgumentList.Add(FileTypes.ListArgument);
                startInfo.ArgumentList.Add(output);

                using var process = Process.Start(startInfo);
                if (process is null)
                    return null;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill();
                    return null;
                }

                return File.Exists(output) ? FileTypes.Load(output) : null;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                try
                {
                    File.Delete(output);
                }
                catch (Exception)
                {
                    // Ignore error (since it's a temp file)
                }
            }
        }

        public static bool IsRegistered
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegisteredApplicationsKey);
                return key?.GetValue(AppName) is string;
            }
        }

        /// <summary>The vimage.exe that's registered with Windows (null if not registered).</summary>
        public static string? RegisteredPath
        {
            get
            {
                // Get path from a file type entry
                // This is also created when a user manually picks vimage as their default app for a file type
                using var associations = Registry.CurrentUser.OpenSubKey(
                    CapabilitiesKey + @"\FileAssociations"
                );
                var name = associations?.GetValueNames().FirstOrDefault();
                if (name is null || associations?.GetValue(name) is not string progId)
                    return null;
                using var key = Registry.CurrentUser.OpenSubKey(
                    $@"{ClassesKey}\{progId}\shell\open\command"
                );
                return key?.GetValue(null) is string command ? GetCommandPath(command) : null;
            }
        }

        public static bool IsRegisteredHere =>
            IsRegistered && IsSamePath(RegisteredPath, VimagePath);

        /// <summary>Registers vimage as an app that can open (replaces any previous registration).</summary>
        public static void Register(IEnumerable<FileTypeInfo> types)
        {
            RemoveEntries();

            var user = Registry.CurrentUser;
            var icon = $"\"{VimagePath}\",0";
            using var classes = user.CreateSubKey(ClassesKey);

            // Add vimage to "Open with" context menu for each supported file type
            using (var app = user.CreateSubKey(ApplicationKey))
            {
                app.SetValue("FriendlyAppName", AppName);
                using (var command = app.CreateSubKey(@"shell\open\command"))
                    command.SetValue(null, OpenCommand);
                using var supported = app.CreateSubKey("SupportedTypes");
                foreach (var type in types)
                    supported.SetValue(type.Extension, "");
            }

            // Add to Windows Settings > Apps > Default apps
            using var capabilities = user.CreateSubKey(CapabilitiesKey);
            capabilities.SetValue("ApplicationName", AppName);
            capabilities.SetValue("ApplicationDescription", AppDescription);
            capabilities.SetValue("ApplicationIcon", icon);
            using var associations = capabilities.CreateSubKey("FileAssociations");

            foreach (var type in types)
            {
                var progId = ProgIdPrefix + type.Extension.TrimStart('.');
                using (var progIdKey = classes.CreateSubKey(progId))
                {
                    progIdKey.SetValue(null, type.Description);
                    progIdKey.SetValue("FriendlyTypeName", type.Description);
                    using (var defaultIcon = progIdKey.CreateSubKey("DefaultIcon"))
                        defaultIcon.SetValue(null, icon);
                    using var command = progIdKey.CreateSubKey(@"shell\open\command");
                    command.SetValue(null, OpenCommand);
                }

                using (var openWith = classes.CreateSubKey(type.Extension + @"\OpenWithProgids"))
                    openWith.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);

                associations.SetValue(type.Extension, progId);
            }

            using (var registered = user.CreateSubKey(RegisteredApplicationsKey))
                registered.SetValue(AppName, CapabilitiesKey);

            NotifyAssociationsChanged();
        }

        /// <summary>Undos registration of vimage.</summary>
        public static void Unregister()
        {
            RemoveEntries();
            NotifyAssociationsChanged();
        }

        private static void RemoveEntries()
        {
            var user = Registry.CurrentUser;

            // Get list of extensions that were registered
            List<string> extensions = [];
            using (var associations = user.OpenSubKey(CapabilitiesKey + @"\FileAssociations"))
            {
                if (associations is not null)
                    extensions.AddRange(associations.GetValueNames());
            }

            using (var classes = user.OpenSubKey(ClassesKey, writable: true))
            {
                if (classes is not null)
                {
                    foreach (var extension in extensions)
                    {
                        var progId = ProgIdPrefix + extension.TrimStart('.');
                        classes.DeleteSubKeyTree(progId, throwOnMissingSubKey: false);
                        using var openWith = classes.OpenSubKey(
                            extension + @"\OpenWithProgids",
                            writable: true
                        );
                        openWith?.DeleteValue(progId, throwOnMissingValue: false);
                    }
                }
            }

            // Only remove what was added to Applications\vimage.exe
            using (var app = user.OpenSubKey(ApplicationKey, writable: true))
            {
                app?.DeleteSubKeyTree("SupportedTypes", throwOnMissingSubKey: false);
                app?.DeleteValue("FriendlyAppName", throwOnMissingValue: false);
            }
            user.DeleteSubKeyTree(CapabilitiesKey, throwOnMissingSubKey: false);
            using (var vimageKey = user.OpenSubKey(@"Software\vimage"))
            {
                if (
                    vimageKey is not null
                    && vimageKey.SubKeyCount == 0
                    && vimageKey.ValueCount == 0
                )
                    user.DeleteSubKey(@"Software\vimage", throwOnMissingSubKey: false);
            }
            using var registered = user.OpenSubKey(RegisteredApplicationsKey, writable: true);
            registered?.DeleteValue(AppName, throwOnMissingValue: false);
        }

        public static (string? AppName, bool IsVimage) GetCurrentDefault(string extension)
        {
            var name = QueryAssociation(AssocStr.FriendlyAppName, extension);
            var executable = QueryAssociation(AssocStr.Executable, extension);
            return (name, IsSamePath(executable, VimagePath));
        }

        /// <summary>Opens vimage's page in Windows Settings > Apps > Default apps</summary>
        public static void OpenDefaultAppsSettings()
        {
            var uri = IsRegistered
                ? $"ms-settings:defaultapps?registeredAppUser={Uri.EscapeDataString(AppName)}"
                : "ms-settings:defaultapps";
            _ = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        private static string? GetCommandPath(string command)
        {
            command = command.Trim();
            if (command.StartsWith('"'))
            {
                var end = command.IndexOf('"', 1);
                return end > 1 ? command[1..end] : null;
            }
            var space = command.IndexOf(' ');
            return space > 0 ? command[..space] : command;
        }

        private static bool IsSamePath(string? a, string? b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return false;
            try
            {
                return string.Equals(
                    Path.GetFullPath(a),
                    Path.GetFullPath(b),
                    StringComparison.OrdinalIgnoreCase
                );
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string? QueryAssociation(AssocStr str, string extension)
        {
            uint length = 0;
            const AssocF flags = AssocF.NoTruncate | AssocF.InitIgnoreUnknown;
            if (AssocQueryString(flags, str, extension, null, null, ref length) != S_FALSE)
                return null;
            var buffer = new StringBuilder((int)length);
            if (AssocQueryString(flags, str, extension, null, buffer, ref length) != S_OK)
                return null;
            var value = buffer.ToString();
            return value.Length == 0 ? null : value;
        }

        private static void NotifyAssociationsChanged() =>
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

        private const int S_OK = 0;
        private const int S_FALSE = 1;
        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST = 0x0000;

        [Flags]
        private enum AssocF : uint
        {
            NoTruncate = 0x20,
            InitIgnoreUnknown = 0x400,
        }

        private enum AssocStr
        {
            Executable = 2,
            FriendlyAppName = 4,
        }

#pragma warning disable SYSLIB1054
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(
            AssocF flags,
            AssocStr str,
            string pszAssoc,
            string? pszExtra,
            StringBuilder? pszOut,
            ref uint pcchOut
        );

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(
            int wEventId,
            uint uFlags,
            IntPtr dwItem1,
            IntPtr dwItem2
        );
#pragma warning restore SYSLIB1054
    }
}
