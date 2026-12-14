using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Dresses one of the UI's plates (a button, a panel, a chip, a disc) in the sticker kit (<see cref="StickerSkin"/>):
    /// a piece is laid just under the plate's contents, its navy outline on the plate's edge, its white border
    /// and lilac shadow outside it. Which piece follows the plate's own colour, kept as it was: the code and the
    /// tests still read and set it, and a button's press still tints it, so the piece takes the plate's tint
    /// too. The plate's own drawing (its face, its line, its shadow) is put away while it is dressed; a colour
    /// the kit has no piece for keeps that drawing.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class StickerFace : MonoBehaviour
    {
        /// <summary>A panel's corners in the kit are drawn this many units across for each of the piece's pixels, at most.</summary>
        const float PanelScale = 0.42f;

        static Sprite _clear;

        Image _face;
        Image _skin;
        Sprite _drawn;
        string _forced;
        bool _dressed;
        string _shownName;
        Vector2 _shownSize;
        float _shownMultiplier = -1f;
        Color _shownColour;
        GameObject[] _hidden = new GameObject[0];

        /// <summary>True while a kit piece is drawn for the plate. For tests.</summary>
        public bool Dressed => _dressed;

        /// <summary>The kit piece drawn for the plate, or null. For tests.</summary>
        public string PieceName => _dressed ? _shownName : null;

        /// <summary>
        /// Dresses a plate. With <paramref name="piece"/> it always takes that piece (a disc, a bar's track);
        /// otherwise the piece of its colour and shape. <paramref name="hidden"/> are parts of the plate's own
        /// drawing (a disc's cream face) put away while it is dressed.
        /// </summary>
        public static StickerFace Dress(Image face, string piece = null, params GameObject[] hidden)
        {
            StickerFace sticker = face.GetComponent<StickerFace>();
            if (sticker == null)
            {
                sticker = face.gameObject.AddComponent<StickerFace>();
            }

            sticker._face = face;
            sticker._forced = piece;
            if (hidden != null && hidden.Length > 0)
            {
                sticker._hidden = hidden;
            }

            sticker.Refresh(true);
            return sticker;
        }

        void LateUpdate()
        {
            Refresh(false);
        }

        void Refresh(bool force)
        {
            if (_face == null)
            {
                return;
            }

            if (_drawn == null && _face.sprite != Clear())
            {
                _drawn = _face.sprite;
            }

            Rect rect = _face.rectTransform.rect;
            Color colour = _face.color;
            if (!force && rect.size == _shownSize && Mathf.Approximately(_face.pixelsPerUnitMultiplier, _shownMultiplier) && colour == _shownColour)
            {
                FollowTint();
                return;
            }

            _shownSize = rect.size;
            _shownMultiplier = _face.pixelsPerUnitMultiplier;
            _shownColour = colour;
            string name = _forced ?? PieceFor(colour, rect.size);
            if (name == null || !StickerSkin.TryGet(name, out StickerSkin.Piece piece) || rect.height < 1f)
            {
                Undress();
                return;
            }

            _shownName = name;
            Wear(piece, rect.size);
            FollowTint();
        }

        /// <summary>
        /// A pill this much wider than high, or less, is worn as a disc: on a plate too narrow for both rounded
        /// ends the ends meet with no middle between them, and the hand-drawn ends do not line up (the user,
        /// 2026-11-29: the customise window's arrows, the mode page's dots). The pills themselves were turned
        /// level in story 059.
        /// </summary>
        public const float RoundUpTo = 1.12f;

        /// <summary>The piece for a plate of this colour and size: a pill when its corners make it one, a panel otherwise.</summary>
        string PieceFor(Color colour, Vector2 size)
        {
            string family = StickerSkin.FamilyOf(colour);
            if (family == null)
            {
                return null;
            }

            // The plates are drawn with a sprite whose corners are its border wide (24 of the canvas's units at
            // a multiplier of one): a plate whose corners reach half its height is a pill.
            float corner = (_drawn != null ? _drawn.border.x : 24f) / Mathf.Max(0.01f, _face.pixelsPerUnitMultiplier);
            bool pill = corner >= size.y * 0.42f;
            if (!pill)
            {
                // A panel lower than its corners need, at the kit's scale, with a little middle between them
                // is worn as a pill: its top and bottom corners would meet in a step (2026-11-29, a toast
                // and the training's tags).
                string panel = "panel-" + family;
                if (!StickerSkin.TryGet(panel, out StickerSkin.Piece kit) || size.y >= LowestPanel(kit))
                {
                    return panel;
                }
            }

            // A round plate (an arrow, a dot) takes the kit's disc of its colour; a colour with no disc keeps
            // the plate's own drawing rather than a broken pill.
            if (size.x < size.y * RoundUpTo)
            {
                string disc = "disc-" + family;
                return StickerSkin.TryGet(disc, out StickerSkin.Piece _) ? disc : null;
            }

            return "pill-" + family;
        }

        /// <summary>The lowest plate a panel piece is worn on: its top and bottom corners at the kit's scale, and a little more.</summary>
        static float LowestPanel(StickerSkin.Piece panel)
        {
            Vector4 border = panel.Sprite.border;
            return (border.y + border.w - panel.Inset.y - panel.Inset.w) * PanelScale * 1.15f;
        }

        /// <summary>
        /// True when a sliced piece is worn on a plate too small for its corners, so they meet with no middle
        /// between them and the kit's tilt shows as a step. For tests: it should never be true.
        /// </summary>
        public bool Seamed
        {
            get
            {
                if (!_dressed || _skin == null || _skin.type != Image.Type.Sliced || _skin.sprite == null)
                {
                    return false;
                }

                // A piece's corners on screen, as the image draws them; checked only along a side where the
                // piece has a middle of its own (a pill's two halves meet in its middle row by design).
                Sprite sprite = _skin.sprite;
                Vector4 border = sprite.border / Mathf.Max(0.0001f, _skin.pixelsPerUnit * _skin.pixelsPerUnitMultiplier);
                Rect worn = ((RectTransform)_skin.transform).rect;
                bool across = sprite.rect.width > sprite.border.x + sprite.border.z + 1f && worn.width < border.x + border.z + 1f;
                bool up = sprite.rect.height > sprite.border.y + sprite.border.w + 1f && worn.height < border.y + border.w + 1f;
                return across || up;
            }
        }

        void Wear(StickerSkin.Piece piece, Vector2 size)
        {
            if (_skin == null)
            {
                var skinObject = new GameObject("Sticker", typeof(RectTransform), typeof(Image));
                skinObject.transform.SetParent(transform, false);
                _skin = skinObject.GetComponent<Image>();
                _skin.raycastTarget = false;
                var area = (RectTransform)skinObject.transform;
                area.anchorMin = Vector2.zero;
                area.anchorMax = Vector2.one;
            }

            _skin.transform.SetAsFirstSibling();
            _skin.gameObject.SetActive(true);
            _skin.sprite = piece.Sprite;

            // Units of the canvas for each of the piece's pixels: a pill's or a disc's outline as high as the
            // plate; a panel's corners at the kit's scale, or smaller where the plate is too small for them.
            float scale;
            if (piece.Kind == StickerSkin.Kind.Panel)
            {
                Vector4 border = piece.Sprite.border;
                float across = border.x + border.z - piece.Inset.x - piece.Inset.z;
                float up = border.y + border.w - piece.Inset.y - piece.Inset.w;
                scale = Mathf.Min(PanelScale, size.x / Mathf.Max(1f, across), size.y / Mathf.Max(1f, up));
            }
            else
            {
                scale = size.y / Mathf.Max(1f, piece.Inner.y);
            }

            var rect = (RectTransform)_skin.transform;
            rect.offsetMin = new Vector2(-piece.Inset.x * scale, -piece.Inset.w * scale);
            rect.offsetMax = new Vector2(piece.Inset.z * scale, piece.Inset.y * scale);
            if (piece.Kind == StickerSkin.Kind.Disc)
            {
                _skin.type = Image.Type.Simple;
                _skin.preserveAspect = true;
            }
            else
            {
                _skin.type = Image.Type.Sliced;
                _skin.preserveAspect = false;
                _skin.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.0001f, scale);
            }

            if (!_dressed)
            {
                _dressed = true;
                _face.sprite = Clear();
                ShowDrawing(false);
            }
        }

        void Undress()
        {
            if (_skin != null)
            {
                _skin.gameObject.SetActive(false);
            }

            if (_dressed)
            {
                _dressed = false;
                _face.sprite = _drawn;
                ShowDrawing(true);
            }
        }

        /// <summary>The plate's own line, shadow and the parts named when it was dressed: shown only when it is not.</summary>
        void ShowDrawing(bool show)
        {
            Transform line = transform.Find("Frame");
            if (line != null)
            {
                line.gameObject.SetActive(show);
            }

            foreach (Shadow shadow in GetComponents<Shadow>())
            {
                shadow.enabled = show;
            }

            foreach (GameObject part in _hidden)
            {
                if (part != null)
                {
                    part.SetActive(show);
                }
            }
        }

        /// <summary>The piece takes the plate's see-through and the tint a button lays on it when pointed at, pressed or off.</summary>
        void FollowTint()
        {
            if (_dressed && _skin != null)
            {
                Color tint = _face.canvasRenderer.GetColor();
                tint.a *= _face.color.a;
                _skin.canvasRenderer.SetColor(tint);
            }
        }

        static Sprite Clear()
        {
            if (_clear == null)
            {
                var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "StickerClear" };
                texture.SetPixel(0, 0, new Color(1f, 1f, 1f, 0f));
                texture.Apply();
                _clear = Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 100f);
            }

            return _clear;
        }
    }
}
