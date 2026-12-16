using SFML.Graphics;

namespace vimage.Display
{
    internal static class ColourUtils
    {
        /// <summary>Parses an hex colour string (ie: "#RRGGBB" or "#AARRGGBB").</summary>
        public static Color ParseHexColour(string html)
        {
            var colour = System.Drawing.ColorTranslator.FromHtml(html);
            return new Color(colour.R, colour.G, colour.B, colour.A);
        }
    }
}
