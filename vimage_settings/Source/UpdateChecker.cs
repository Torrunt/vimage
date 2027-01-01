using System;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace vimage_settings
{
    internal enum UpdateState
    {
        NotChecked,
        Checking,
        UpToDate,
        Available,
        Failed,
    }

    /// <summary>Checks GitHub for new releases.</summary>
    internal static class UpdateChecker
    {
        public const string ReleasePage = "https://github.com/Torrunt/vimage/releases/latest";

        private const string LatestReleaseApi =
            "https://api.github.com/repos/Torrunt/vimage/releases/latest";

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        public static string CurrentVersion { get; } =
            Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion.Split('+')[0]
            ?? "#";

        public static UpdateState State { get; private set; } = UpdateState.NotChecked;

        /// <summary>The latest version on GitHub.</summary>
        public static string LatestVersion { get; private set; } = "";

        public static event Action? Changed;

        /// <summary>Check for a new release.</summary>
        public static async Task CheckAsync()
        {
            if (State == UpdateState.Checking)
                return;

            SetState(UpdateState.Checking);
            try
            {
                // Setting up the first request can be slow (proxy detection, etc), so keep it off the UI thread
                var latest = (await Task.Run(GetLatestTag)).TrimStart('v', 'V');
                if (ParseVersion(latest) is not { } latestVersion)
                {
                    SetState(UpdateState.Failed);
                    return;
                }

                LatestVersion = latest;
                SetState(
                    ParseVersion(CurrentVersion) is { } current && latestVersion > current
                        ? UpdateState.Available
                        : UpdateState.UpToDate
                );
            }
            catch (Exception ex)
                when (ex
                        is HttpRequestException
                            or OperationCanceledException
                            or JsonException
                            or InvalidOperationException
                )
            {
                SetState(UpdateState.Failed);
            }
        }

        private static async Task<string> GetLatestTag()
        {
            using var client = new HttpClient { Timeout = Timeout };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("vimage");
            using var json = JsonDocument.Parse(await client.GetStringAsync(LatestReleaseApi));
            return json.RootElement.TryGetProperty("tag_name", out var tag)
                ? tag.GetString() ?? ""
                : "";
        }

        private static Version? ParseVersion(string text)
        {
            if (!Version.TryParse(text.Contains('.') ? text : text + ".0", out var version))
                return null;
            return new Version(
                version.Major,
                version.Minor,
                Math.Max(version.Build, 0),
                Math.Max(version.Revision, 0)
            );
        }

        private static void SetState(UpdateState state)
        {
            State = state;
            Changed?.Invoke();
        }
    }
}
