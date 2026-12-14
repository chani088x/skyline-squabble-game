using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The one typeface every screen is set in: Do Hyeon, a face drawn after ruled signboard
    /// lettering, shipped with the game (OFL, see THIRD-PARTY-NOTICES). It has a single weight, so
    /// texts are never asked for bold. A glyph it lacks is drawn from the fonts named in its import
    /// settings; a build without the file falls back to the PC's own fonts.
    /// </summary>
    public static class UiFont
    {
        /// <summary>Where the font sits under a Resources folder, without its extension.</summary>
        public const string ResourcePath = "Fonts/DoHyeon-Regular";

        /// <summary>Fonts tried, in order, for a glyph the shipped font does not have.</summary>
        public static readonly string[] FallbackNames = { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Apple SD Gothic Neo", "Arial" };

        static Font _font;

        /// <summary>True when the shipped font was found, false when the PC's fonts stand in for it.</summary>
        public static bool IsBundled { get; private set; }

        /// <summary>The font, loaded the first time it is asked for.</summary>
        public static Font Get()
        {
            if (_font != null)
            {
                return _font;
            }

            _font = Resources.Load<Font>(ResourcePath);
            IsBundled = _font != null;
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(FallbackNames, 48);
            }

            return _font;
        }
    }
}
