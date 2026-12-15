using SFML.Graphics;
using vimage.Common;

namespace vimage.Modules
{
    /// <summary>State that is shared between the image viewer and all of its modules.</summary>
    internal sealed class ViewerContext
    {
        public readonly RenderWindow Window;
        public readonly ActionDispatcher Actions;
        public readonly CommandLineArgs Arguments = new();

        /// <summary>Loaded (and reloaded) by the ConfigManager.</summary>
        public Config Config = new();

        /// <summary>The current image (null if it couldn't be loaded).</summary>
        public SFML.ObjectBase? Image;

        /// <summary>Path of the current image (empty if viewing a clipboard image).</summary>
        public string File = "";

        /// <summary>If true; will update the window to the next size/position and redraw on the next tick.</summary>
        public bool Updated = false;
        public bool CloseNextTick = false;

        /// <summary>Redraws the image immediately.</summary>
        public required System.Action Redraw { get; init; }

        /// <summary>Updates the window to the next size/position and redraws immediately.</summary>
        public required System.Action Update { get; init; }

        public ViewerContext(RenderWindow window)
        {
            Window = window;
            Actions = new ActionDispatcher(this);
        }
    }
}
