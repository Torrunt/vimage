using System;
using System.Windows.Markup;
using vimage.Common;

namespace vimage_settings
{
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class Tr(string key) : MarkupExtension
    {
        public string Key { get; set; } = key;

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            Translations.Get(Key);
    }
}
