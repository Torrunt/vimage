using System.ComponentModel;
using System.Runtime.CompilerServices;
using vimage.Common;

namespace vimage_settings
{
    public sealed class FileTypeRow(string extension, string description, bool isCommon)
        : INotifyPropertyChanged
    {
        public string Extension { get; } = extension;
        public string Description { get; } = description;
        public string Group { get; } =
            Translations.Get(isCommon ? "FileAssoc.Group.Common" : "FileAssoc.Group.All");

        public string? CurrentApp
        {
            get;
            private set
            {
                field = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentAppText));
            }
        }

        public bool IsVimageDefault
        {
            get;
            private set
            {
                field = value;
                OnPropertyChanged();
            }
        }

        public bool Checked { get; private set; }

        public string CurrentAppText =>
            !Checked ? "" : CurrentApp ?? Translations.Get("FileAssoc.NoDefaultApp");

        public void SetCurrentDefault(string? app, bool isVimage)
        {
            Checked = true;
            CurrentApp = app;
            IsVimageDefault = isVimage;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
