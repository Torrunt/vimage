using SFML.Graphics;
using vimage.Display;

namespace vimage.Loading
{
    public abstract record TextureType
    {
        /// <summary>Rotation from the image's EXIF orientation (0, 90, 180 or 270).</summary>
        public int DefaultRotation { get; init; }
    }

    public sealed record SingleTexture(Texture Texture) : TextureType
    {
        /// <summary>Whether mipmaps have been generated for this texture.</summary>
        public bool HasMipmap { get; private set; }

        /// <summary>Generates mipmaps for the texture if it doesn't have them yet.</summary>
        public void EnsureMipmap()
        {
            if (!HasMipmap)
                HasMipmap = Texture.GenerateMipmap();
        }
    }

    public sealed record SplitTexture(DisplayObject DisplayObject) : TextureType;

    public readonly record struct LoadedImage(SFML.ObjectBase Image, int DefaultRotation);
}
