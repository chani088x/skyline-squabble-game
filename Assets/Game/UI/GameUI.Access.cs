using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// What makes the screens easier to read (story 033): larger words, player colours that stay apart
    /// for colour-blind players, the set score during a round, and pictures for the things carried.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>
        /// How much larger than it was built every text is drawn where there is room. It was an option
        /// (story 033); the user's call (2026-11-29): "글자 크기 크게를 기본 옵션으로 하고 선택 옵션에서 지워라".
        /// </summary>
        public const float LargeTextFactor = 1.15f;

        /// <summary>The most rounds won that are shown as stars by a name.</summary>
        public const int MaxSetPips = 5;

        /// <summary>A box must be this many times its text size in height before the text may be fitted to it.</summary>
        const float FitHeightFactor = 1.4f;

        struct TextBase
        {
            public int Size;
            public HorizontalWrapMode Horizontal;
            public VerticalWrapMode Vertical;
            public bool FitsItself;
        }

        readonly Dictionary<Text, TextBase> _textBases = new Dictionary<Text, TextBase>();

        /// <summary>The size a text was built at, before the large text option. For tests.</summary>
        public bool TryBuiltSize(Text text, out int size)
        {
            bool known = _textBases.TryGetValue(text, out TextBase built);
            size = built.Size;
            return known;
        }

        /// <summary>
        /// The colour that stands for a player on the HUD and the result screen: the one their monster
        /// is painted in (PlayerColors), from the colour-blind set when that option is on.
        /// </summary>
        Color PlayerColor(int slot)
        {
            return PlayerColors.Of(View.ColourOf(slot), Flow.Settings.ColorAssist);
        }

        /// <summary>Puts the players' colours where they are used. Called when the option changes.</summary>
        void ApplyPlayerColors()
        {
            // The HUD's bars take their colour every frame (UpdateHudRows).
            for (int slot = 0; slot < _statChips.Length; slot++)
            {
                if (_statChips[slot] != null)
                {
                    _statChips[slot].color = PlayerColor(slot);
                }
            }
        }

        /// <summary>
        /// Remembers every text as it was built, so the large text option can be switched on and off
        /// without building the screens again. Called once, after all screens exist.
        /// </summary>
        void RegisterTexts()
        {
            foreach (Text text in _root.GetComponentsInChildren<Text>(true))
            {
                _textBases[text] = new TextBase
                {
                    Size = text.fontSize,
                    Horizontal = text.horizontalOverflow,
                    Vertical = text.verticalOverflow,
                    FitsItself = text.resizeTextForBestFit
                };
            }
        }

        /// <summary>
        /// Draws every text larger than it was built (<see cref="LargeTextFactor"/>), fitted to its box:
        /// it grows where there is room and stays as it was where there is none, so no screen needs a
        /// second layout.
        /// </summary>
        void ApplyTextSize()
        {
            foreach (KeyValuePair<Text, TextBase> pair in _textBases)
            {
                Text text = pair.Key;
                if (text == null)
                {
                    continue;
                }

                TextBase built = pair.Value;
                int size = Mathf.RoundToInt(built.Size * LargeTextFactor);
                if (built.FitsItself)
                {
                    // Already shrinks to its box; only its ceiling moves.
                    text.resizeTextMaxSize = size;
                    continue;
                }

                // A box barely taller than its line cannot be fitted to: a line that does not fit is not drawn.
                bool roomToFit = text.rectTransform.rect.height >= built.Size * FitHeightFactor;
                bool fitted = roomToFit;
                text.fontSize = fitted ? size : built.Size;
                text.resizeTextForBestFit = fitted;
                if (fitted)
                {
                    text.resizeTextMinSize = built.Size;
                    text.resizeTextMaxSize = size;
                    text.horizontalOverflow = HorizontalWrapMode.Wrap;
                    text.verticalOverflow = VerticalWrapMode.Truncate;
                }
                else
                {
                    text.horizontalOverflow = built.Horizontal;
                    text.verticalOverflow = built.Vertical;
                }
            }
        }

        /// <summary>A picture for something carried, drawn in code like the rest of the art: white, to be tinted.</summary>
        static Sprite CreateItemSprite(ItemKind kind)
        {
            const int size = 96;
            const int samples = 4;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        for (int sx = 0; sx < samples; sx++)
                        {
                            var point = new Vector2(((x + ((sx + 0.5f) / samples)) / size * 2f) - 1f, ((y + ((sy + 0.5f) / samples)) / size * 2f) - 1f);
                            hits += IsInsideItem(kind, point) ? 1 : 0;
                        }
                    }

                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)(hits * 255 / (samples * samples)));
                }
            }

            return BuildSprite(size, pixels);
        }

        static bool IsInsideItem(ItemKind kind, Vector2 point)
        {
            switch (kind)
            {
                case ItemKind.Key: return IsInsideKey(point);
                case ItemKind.Snack: return IsInsideSnack(point);
                default: return IsInsideTrophy(point);
            }
        }

        /// <summary>A ring for the bow, a shaft, and two teeth.</summary>
        static bool IsInsideKey(Vector2 point)
        {
            float fromBow = (point - new Vector2(-0.48f, 0.1f)).magnitude;
            bool bow = fromBow <= 0.42f && fromBow >= 0.2f;
            bool shaft = InBox(point, -0.1f, 0.9f, 0f, 0.2f);
            bool teeth = InBox(point, 0.42f, 0.56f, -0.34f, 0.02f) || InBox(point, 0.7f, 0.86f, -0.26f, 0.02f);
            return bow || shaft || teeth;
        }

        /// <summary>A wrapped sweet: a round middle with a twist of paper on each side.</summary>
        static bool IsInsideSnack(Vector2 point)
        {
            bool middle = point.magnitude <= 0.46f;
            float along = Mathf.Abs(point.x);
            bool twist = along >= 0.4f && along <= 0.94f && Mathf.Abs(point.y) <= (along - 0.34f) * 0.75f;
            return middle || twist;
        }

        /// <summary>A cup that narrows downwards, two handles, a stem and a foot.</summary>
        static bool IsInsideTrophy(Vector2 point)
        {
            bool cup = point.y >= 0f && point.y <= 0.82f && Mathf.Abs(point.x) <= Mathf.Lerp(0.3f, 0.52f, point.y / 0.82f);
            float fromHandle = (new Vector2(Mathf.Abs(point.x), point.y) - new Vector2(0.56f, 0.5f)).magnitude;
            bool handle = fromHandle <= 0.3f && fromHandle >= 0.17f && Mathf.Abs(point.x) >= 0.44f;
            bool stem = InBox(point, -0.1f, 0.1f, -0.46f, 0.02f);
            bool foot = InBox(point, -0.42f, 0.42f, -0.78f, -0.46f);
            return cup || handle || stem || foot;
        }

        static bool InBox(Vector2 point, float left, float right, float bottom, float top)
        {
            return point.x >= left && point.x <= right && point.y >= bottom && point.y <= top;
        }
    }
}
