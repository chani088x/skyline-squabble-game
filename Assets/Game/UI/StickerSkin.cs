using System;
using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The sticker kit the UI is dressed in (the user's call, 2026-11-29: "모든 ui를 이 스타일로", "조각 그림으로
    /// 교체"): pieces cut from the sheets lifted off the home screen the user picked, under Resources/UI/Sticker,
    /// made by <c>tools/build_sticker_skin.py</c>. Each piece's navy outline stands in from its edges by its
    /// inset (outside lie the white sticker border and the lilac shadow); a pill is cut for stretching in its
    /// middle only, a panel at its corners, a disc not at all.
    /// </summary>
    public static class StickerSkin
    {
        /// <summary>Where the pieces are, under Resources.</summary>
        public const string Folder = "UI/Sticker/";

        /// <summary>How a piece stretches.</summary>
        public enum Kind
        {
            /// <summary>Its round ends stay round: it stretches only between them.</summary>
            Pill,

            /// <summary>Its corners stay as drawn: it stretches between them both ways.</summary>
            Panel,

            /// <summary>It does not stretch: it is drawn whole, kept round.</summary>
            Disc
        }

        /// <summary>One piece of the kit.</summary>
        public readonly struct Piece
        {
            public Piece(Sprite sprite, Kind kind, Vector4 inset)
            {
                Sprite = sprite;
                Kind = kind;
                Inset = inset;
            }

            public Sprite Sprite { get; }

            public Kind Kind { get; }

            /// <summary>How far in from each edge the navy outline stands, in the piece's pixels: left, top, right, bottom.</summary>
            public Vector4 Inset { get; }

            /// <summary>The piece's size in its pixels.</summary>
            public Vector2 Size => Sprite.rect.size;

            /// <summary>The size of the part inside its outline, in its pixels.</summary>
            public Vector2 Inner => new Vector2(Size.x - Inset.x - Inset.z, Size.y - Inset.y - Inset.w);
        }

        [Serializable]
        sealed class PieceInfo
        {
            public string name = string.Empty;
            public string kind = string.Empty;
            public int[] inset = new int[4];
        }

        [Serializable]
        sealed class SkinFile
        {
            public PieceInfo[] pieces = new PieceInfo[0];
        }

        static Dictionary<string, Piece> _pieces;
        static readonly List<(Color Colour, string Family)> Palette = new List<(Color, string)>();

        /// <summary>The colours of the UI's roles (story 052) and the name of the pieces each is drawn with.</summary>
        public static void SetPalette(IEnumerable<(Color Colour, string Family)> palette)
        {
            Palette.Clear();
            Palette.AddRange(palette);
        }

        /// <summary>The family of pieces a face of this colour is drawn with, or null when the kit has none for it.</summary>
        public static string FamilyOf(Color colour)
        {
            if (colour.a < 0.5f)
            {
                return null;
            }

            string best = null;
            float nearest = 0.06f;
            foreach ((Color known, string family) in Palette)
            {
                float gap = Mathf.Abs(known.r - colour.r) + Mathf.Abs(known.g - colour.g) + Mathf.Abs(known.b - colour.b);
                if (gap < nearest)
                {
                    nearest = gap;
                    best = family;
                }
            }

            return best;
        }

        /// <summary>The piece of that name, if the kit has it.</summary>
        public static bool TryGet(string name, out Piece piece)
        {
            Load();
            return _pieces.TryGetValue(name, out piece);
        }

        static void Load()
        {
            if (_pieces != null)
            {
                return;
            }

            _pieces = new Dictionary<string, Piece>();
            var file = Resources.Load<TextAsset>(Folder + "skin");
            if (file == null)
            {
                Debug.LogWarning("The sticker kit's skin.json is missing: the UI keeps its drawn plates.");
                return;
            }

            foreach (PieceInfo info in JsonUtility.FromJson<SkinFile>(file.text).pieces)
            {
                var sprite = Resources.Load<Sprite>(Folder + info.name);
                if (sprite == null || info.inset == null || info.inset.Length != 4)
                {
                    continue;
                }

                Kind kind = info.kind == "panel" ? Kind.Panel : info.kind == "disc" ? Kind.Disc : Kind.Pill;
                _pieces[info.name] = new Piece(sprite, kind, new Vector4(info.inset[0], info.inset[1], info.inset[2], info.inset[3]));
            }
        }
    }
}
