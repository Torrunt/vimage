using SFML.Graphics;
using SFML.System;

namespace vimage.Modules
{
    internal sealed class ViewState(
        View view,
        Vector2u size,
        Vector2i position,
        float zoom,
        int rotation,
        bool flippedX
    )
    {
        public View View = new(view);
        public Vector2u Size = size;
        public Vector2i Position = position;
        public float Zoom = zoom;
        public int Rotation = rotation;
        public bool FlippedX = flippedX;
    }
}
