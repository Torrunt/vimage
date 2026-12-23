using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for CustomActionRow.xaml
    /// </summary>
    public sealed partial class CustomActionRow : UserControl
    {
        private readonly StackPanel ParentPanel;
        public int Index;
        private string ActionName;

        public CustomActionRow(int index, StackPanel parentPanel)
        {
            InitializeComponent();

            Index = index;
            ParentPanel = parentPanel;

            ActionName = App.Config?.CustomActions[Index].Name ?? "";
            ItemName.Text = ActionName;
            ItemAction.Text = App.Config?.CustomActions[Index].Func;

            ItemName.TextChanged += ItemName_TextChanged;
            ItemAction.TextChanged += ItemAction_TextChanged;
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (App.Config is not null)
            {
                App.Config.CustomActions.RemoveAt(Index);
                App.Config.CustomActionBindings.Remove(ActionName);
            }

            ParentPanel?.Children.Remove(this);

            if (Application.Current.MainWindow is MainWindow mainWindow)
            {
                // update controls tab
                mainWindow.ControlBindings.RemoveCustomActionBinding(Index);

                // update item indices
                mainWindow.CustomActions.UpdateItemIndices();
                // update context menu function list
                mainWindow.ContextMenuEditor.UpdateCustomActions();
            }
        }

        private void ItemName_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (App.Config == null)
                return;

            // Highlight duplicate names in red and prevent them from being saved
            var isDuplicate = App
                .Config.CustomActions.Where((a, i) => i != Index && a.Name == ItemName.Text)
                .Any();
            ItemName.ToolTip = isDuplicate ? Translations.Get("CustomActions.DuplicateName") : null;
            if (isDuplicate)
            {
                ItemName.Foreground = TryFindResource("SystemFillColorCriticalBrush") as Brush;
                return;
            }
            ItemName.ClearValue(ForegroundProperty);

            var previousName = ActionName;
            if (!App.Config.CustomActionBindings.TryGetValue(previousName, out var binding))
                binding = [];

            App.Config.CustomActions[Index] = new CustomActionItem(ItemName.Text, ItemAction.Text);
            ActionName = ItemName.Text;

            // update control binding
            App.Config.CustomActionBindings.Remove(previousName);
            App.Config.CustomActionBindings[ActionName] = binding;

            if (Application.Current.MainWindow is MainWindow mainWindow)
            {
                // update controls tab
                mainWindow.ControlBindings.CustomActionBindings[Index].ControlName.Text =
                    ItemName.Text;
                // update context menu function list
                mainWindow.ContextMenuEditor.UpdateCustomActions();
            }
        }

        private void ItemAction_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (App.Config == null)
                return;
            App.Config.CustomActions[Index] = new CustomActionItem(ActionName, ItemAction.Text);
        }
    }
}
