using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;

namespace vimage_settings
{
    public sealed class ContextMenuEditorCanvas : Canvas
    {
        public ContextMenuRow? MovingItem;
        public ContextMenuRow GhostItem = new();
        public Rectangle SelectionRect = new()
        {
            Height = 3,
            Fill = System.Windows.Media.Brushes.DodgerBlue,
            RadiusX = 1.5,
            RadiusY = 1.5,
        };
        public int InsertAtIndex = -1;

        public ContextMenuEditorCanvas()
            : base() { }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);

            MovingItem?.Dragging = false;
        }

        public void SetupGhost(ContextMenuRow item)
        {
            if (TryFindResource("AccentFillColorDefaultBrush") is System.Windows.Media.Brush accent)
                SelectionRect.Fill = accent;

            if (GhostItem.Parent != null)
                return;

            GhostItem.UpdateCustomActions();
            GhostItem.ItemName.Text = item.ItemName.Text;
            GhostItem.ItemFunction.Text = item.ItemFunction.Text;
            GhostItem.Indent = item.Indent;
            GhostItem.IsEnabled = false;
        }
    }
}
