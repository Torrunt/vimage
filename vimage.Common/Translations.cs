using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace vimage.Common
{
    /// <summary>A language with a file in the languages folder.</summary>
    public sealed record LanguageInfo(string Code, string Name);

    /// <summary>Translations for the settings app and context menu defaults.</summary>
    public static class Translations
    {
        public const string DefaultLanguage = "en";

        public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "languages");

        private static readonly Lock LoadLock = new();
        private static Dictionary<string, string>? English;
        private static Dictionary<string, string>? Current;
        private static string language = DefaultLanguage;
        private static string? EnglishError;
        public static string? LoadError { get; private set; }

        /// <summary>Set the language. Empty/null uses the user's Windows setting.</summary>
        public static void SetLanguage(string? code)
        {
            lock (LoadLock)
            {
                English ??= ReadFile(DefaultLanguage, out EnglishError);
                var resolved = Resolve(code);
                if (Current is not null && resolved == language)
                    return;

                language = resolved;
                string? error = null;
                var table = resolved == DefaultLanguage ? English : ReadFile(resolved, out error);
                LoadError = error ?? EnglishError;
                Volatile.Write(ref Current, table);
            }
        }

        /// <summary>Get translated text for a key.</summary>
        public static string Get(string key)
        {
            if (TryGet(key, out var text))
                return text;
            return key;
        }

        /// <summary>Get translated text for a key.</summary>
        public static bool TryGet(string key, out string text)
        {
            EnsureLoaded();
            return Current!.TryGetValue(key, out text!) || English!.TryGetValue(key, out text!);
        }

        /// <summary>Get translated text for a key with parameter(s)</summary>
        public static string Format(string key, params object?[] args)
        {
            try
            {
                return string.Format(CultureInfo.CurrentCulture, Get(key), args);
            }
            catch (FormatException)
            {
                // Fallback to English
                EnsureLoaded();
                return English!.TryGetValue(key, out var text)
                    ? string.Format(CultureInfo.CurrentCulture, text, args)
                    : key;
            }
        }

        /// <summary>Get a list of all the translations in the languages folder.</summary>
        public static List<LanguageInfo> Available()
        {
            List<LanguageInfo> languages = [];
            try
            {
                foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
                {
                    var code = Path.GetFileNameWithoutExtension(file);
                    languages.Add(new LanguageInfo(code, GetDisplayName(code)));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            languages.Sort(
                (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture)
            );
            return languages;
        }

        /// <summary>Get a dictonary of all the translated text, with english filling in any blanks.</summary>
        public static Dictionary<string, string> LoadTable(string? code)
        {
            Dictionary<string, string> table;
            lock (LoadLock)
                table = new(English ??= ReadFile(DefaultLanguage, out EnglishError));

            var resolved = Resolve(code);
            if (resolved != DefaultLanguage)
            {
                foreach (var (key, text) in ReadFile(resolved, out _))
                    table[key] = text;
            }
            return table;
        }

        public static string GetDisplayName(string code)
        {
            try
            {
                var name = CultureInfo.GetCultureInfo(code).NativeName;
                return name.Length > 0
                    ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..]
                    : code;
            }
            catch (CultureNotFoundException)
            {
                return code;
            }
        }

        private static void EnsureLoaded()
        {
            if (Volatile.Read(ref Current) is null)
                SetLanguage(null);
        }

        /// <summary>
        /// Get the best file for a language code, falling back to English. (eg: if 'pt-BR' doesn't exist, try it's parent 'pt')
        /// </summary>
        private static string Resolve(string? code)
        {
            CultureInfo? culture;
            try
            {
                culture = string.IsNullOrWhiteSpace(code)
                    ? CultureInfo.CurrentUICulture
                    : CultureInfo.GetCultureInfo(code);
            }
            catch (CultureNotFoundException)
            {
                return code is not null && FileExists(code) ? code : DefaultLanguage;
            }

            if (code is not null && FileExists(code))
                return code;
            for (; !string.IsNullOrEmpty(culture.Name); culture = culture.Parent)
            {
                if (FileExists(culture.Name))
                    return culture.Name;
            }
            return DefaultLanguage;
        }

        private static bool FileExists(string code) =>
            IsValidCode(code) && File.Exists(Path.Combine(Folder, code + ".json"));

        private static bool IsValidCode(string code) =>
            code.Length > 0
            && code.IndexOfAny(Path.GetInvalidFileNameChars()) == -1
            && !code.Contains("..");

        private static Dictionary<string, string> ReadFile(string code, out string? error)
        {
            error = null;
            if (!IsValidCode(code))
                return [];
            try
            {
                var path = Path.Combine(Folder, code + ".json");
                if (!File.Exists(path))
                    return [];
                return JsonSerializer.Deserialize(
                    File.ReadAllText(path),
                    LanguageJsonContext.Default.DictionaryStringString
                ) ?? [];
            }
            catch (Exception ex)
                when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                error = $"{code}.json: {ex.Message}";
                Debug.WriteLine($"Translations: couldn't read {error}");
                return [];
            }
        }
    }
}
