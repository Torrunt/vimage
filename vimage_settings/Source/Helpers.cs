using System.Text.RegularExpressions;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage_settings
{
    public static partial class Helpers
    {
        /// <summary>The name of an action in the current language (eg: "Rotate Clockwise").</summary>
        public static string ActionName(Action action) =>
            Translations.TryGet($"Action.{action}", out var name)
                ? name
                : action.ToString().SplitCamelCase();

        public static string SplitCamelCase(this string str)
        {
            return SplitCamelCaseRegexFind()
                .Replace(SplitCamelCaseRegexReplace().Replace(str, "$1 $2"), "$1 $2");
        }

        [GeneratedRegex(@"(\p{Ll})(\P{Ll})")]
        private static partial Regex SplitCamelCaseRegexFind();

        [GeneratedRegex(@"(\P{Ll})(\P{Ll}\p{Ll})")]
        private static partial Regex SplitCamelCaseRegexReplace();
    }
}
