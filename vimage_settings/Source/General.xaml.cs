using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for General.xaml
    /// </summary>
    public sealed partial class General : UserControl
    {
        public General()
        {
            InitializeComponent();

            // Folder sort direction is only used when sorting by Folder
            if (App.Config is not null)
            {
                if (App.Config.DefaultSortBy == SortBy.Folder)
                    App.Config.DefaultSortDir = SortDirection.Folder;
                else if (App.Config.DefaultSortDir == SortDirection.Folder)
                    App.Config.DefaultSortDir = SortDirection.Ascending;
            }

            DataContext = App.Config;
        }

        private void SortByComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SortDirComboBox is null || SortDirFolderItem is null)
                return;

            var isFolder = SortByComboBox.SelectedIndex == (int)SortBy.Folder;
            if (isFolder)
                SortDirComboBox.SelectedIndex = (int)SortDirection.Folder;
            else if (SortDirComboBox.SelectedIndex == (int)SortDirection.Folder)
                SortDirComboBox.SelectedIndex = (int)SortDirection.Ascending;

            SortDirFolderItem.Visibility = isFolder ? Visibility.Visible : Visibility.Collapsed;
            SortDirComboBox.IsEnabled = !isFolder;
        }
    }
}
