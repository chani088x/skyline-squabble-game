using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Imports the UI pictures under Resources/UI (story 049: the sticker kit, the logo and the mode
    /// cards) as sprites drawn as they are: no mipmaps, no compression, transparent edges kept. They are
    /// shown at about their own size, and a compressed sticker loses the crisp ink outline it is made of.
    /// </summary>
    public sealed class UiSpriteImportSetup : AssetPostprocessor
    {
        /// <summary>Where the UI's pictures live, as an asset path.</summary>
        public const string Folder = "Assets/Resources/UI/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder, System.StringComparison.Ordinal))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;

            // The loading screen's illustrations (tools/blender/loading_art.py) are whole screens: four of
            // them uncompressed would hold 33 MB, and a picture of a street keeps its look compressed.
            if (assetPath.StartsWith(Folder + "Loading/", System.StringComparison.Ordinal))
            {
                importer.alphaIsTransparency = false;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
            }

            // The cursor (story 129, tools/draw_cursor.py) is drawn at a fifth of its picture's size and larger on
            // a larger screen: it has smaller copies to be drawn from, a little sharper than the nearest one, and
            // keeps them whatever the quality level does to the world's textures.
            if (System.IO.Path.GetFileName(assetPath).StartsWith(CursorPrefix, System.StringComparison.Ordinal))
            {
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.mipMapBias = CursorMipBias;
                importer.ignoreMipmapLimit = true;
            }

            // The sticker kit (StickerSkin): each piece cut where tools/build_sticker_skin.py says it stretches.
            if (assetPath.StartsWith(StickerFolder, System.StringComparison.Ordinal))
            {
                importer.spritePixelsPerUnit = 100f;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.spriteBorder = StickerBorder(System.IO.Path.GetFileNameWithoutExtension(assetPath));
            }
        }

        /// <summary>The cursor's pictures: cursor.png and cursor-pressed.png.</summary>
        const string CursorPrefix = "cursor";
        const float CursorMipBias = -0.5f;

        /// <summary>The sticker kit's pieces and the file that says where each is cut.</summary>
        const string StickerFolder = Folder + "Sticker/";

        [System.Serializable]
        sealed class PieceInfo
        {
            public string name = string.Empty;
            public int[] border = new int[4];
        }

        [System.Serializable]
        sealed class SkinFile
        {
            public PieceInfo[] pieces = new PieceInfo[0];
        }

        /// <summary>Where a piece is cut for stretching (left, bottom, right, top), from skin.json; none if it is not listed.</summary>
        static Vector4 StickerBorder(string name)
        {
            string path = StickerFolder + "skin.json";
            if (!System.IO.File.Exists(path))
            {
                return Vector4.zero;
            }

            foreach (PieceInfo piece in JsonUtility.FromJson<SkinFile>(System.IO.File.ReadAllText(path)).pieces)
            {
                if (piece.name == name && piece.border != null && piece.border.Length == 4)
                {
                    return new Vector4(piece.border[0], piece.border[1], piece.border[2], piece.border[3]);
                }
            }

            return Vector4.zero;
        }

        /// <summary>Raise when these settings change, so Unity imports the pictures again.</summary>
        public override uint GetVersion()
        {
            return 3;
        }
    }
}
