using System.Collections.Generic;
using SkylineSquabble.UI;
using UnityEditor;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Imports the shipped UI font as a dynamic font that carries its own data, and names the fonts
    /// to draw a glyph from when it has none (a rare Hangul syllable in a player's name, say).
    /// </summary>
    public sealed class FontImportSetup : AssetPostprocessor
    {
        const string FontFamily = "Do Hyeon";

        void OnPreprocessAsset()
        {
            if (!(assetImporter is TrueTypeFontImporter importer) || !assetPath.EndsWith(UiFont.ResourcePath + ".ttf"))
            {
                return;
            }

            var names = new List<string> { FontFamily };
            names.AddRange(UiFont.FallbackNames);
            importer.fontNames = names.ToArray();
            importer.fontTextureCase = FontTextureCase.Dynamic;
            importer.includeFontData = true;
        }
    }
}
