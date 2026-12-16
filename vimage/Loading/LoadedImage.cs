using SFML.Graphics;
using vimage.Display;

namespace vimage.Loading
{
    public abstract record TextureType
    {
        /// <summary>Rotation from the image's EXIF orientation (0, 90, 180 or 270).</summary>
        public int DefaultRotation { get; init; }
    }

    public record SingleTexture(Texture Texture) : TextureType;

    public record SplitTexture(DisplayObject DisplayObject) : TextureType;

    public readonly record struct LoadedImage(SFML.ObjectBase Image, int DefaultRotation);
}
