using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// What every screen is built from (story 052): flat rounded panels and pills drawn in code, one
    /// colour to each role, one deep-navy line round every one of them and a thin shadow straight
    /// under it. The road-sign kit the screens were first built from (hazard strips, warning
    /// triangles, lamps in sockets, poles, bolts, lane dashes, white-bordered plates) is gone.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>What a panel or a button is for, which is its colour (story 052).</summary>
        enum Tone
        {
            /// <summary>The one main action of a screen: pink, white lettering.</summary>
            Primary,

            /// <summary>Every other choice, and the plates things are written on: cream, navy lettering.</summary>
            Secondary,

            /// <summary>The UI's own frame (titles, tags, the gems, the read-outs of a fight): navy, white lettering.</summary>
            Chrome,

            /// <summary>Done or ready: green, navy lettering.</summary>
            Done,

            /// <summary>Leaving, losing, an alert: red, white lettering.</summary>
            Danger,

            /// <summary>Something the player has to look at now: yellow, navy lettering.</summary>
            Attention
        }

        const int PanelTexture = 64;
        const float PanelRadius = 20f;
        const float PanelSliceBorder = 24f;
        const float BoardCorner = 0.7f;
        const float SmallPanelHeight = 64f;
        const float SmallPanelRound = 1.6f;
        const float BoardHeader = 108f;

        /// <summary>The width of the line a pointed-at button is marked with, laid over its own line.</summary>
        const float FocusLineWidth = 7f;

        /// <summary>White: to be tinted, and the lettering on a deep face.</summary>
        static readonly Color UiWhite = new Color32(0xFF, 0xFF, 0xFF, 0xFF);

        // Faces of the roles that are not the UI's own (story 052): done, danger, attention.
        static readonly Color StickerGoFace = new Color32(0x8D, 0xC6, 0x3F, 0xFF);
        static readonly Color StickerStopFace = new Color32(0xE8, 0x38, 0x4A, 0xFF);
        static readonly Color StickerYellowFace = new Color32(0xF9, 0xD8, 0x4A, 0xFF);

        // The same three roles brighter, for marks drawn straight over the city: a foe on the map, the
        // arrow to a falling building, a bar that is charging or ready.
        static readonly Color BrightGreen = new Color32(0x62, 0xE3, 0x8F, 0xFF);
        static readonly Color BrightRed = new Color32(0xFF, 0x6A, 0x55, 0xFF);
        static readonly Color BrightYellow = new Color32(0xFF, 0xD0, 0x45, 0xFF);

        // Story 050 (draft 1): a board is shown over the city as it is, only paled a little, never darkened.
        static readonly Color Scrim = new Color(0.86f, 0.92f, 1f, 0.38f);
        static readonly Color ResultScrim = new Color(0.86f, 0.92f, 1f, 0.16f);

        static Sprite _faceSprite;
        static Sprite _arrowSprite;
        static Sprite _alertSprite;
        static Sprite _tickSprite;

        delegate Color Painter(Vector2 point);

        /// <summary>The face of each tone (story 052).</summary>
        static Color FaceOf(Tone tone)
        {
            switch (tone)
            {
                case Tone.Primary: return UiPink;
                case Tone.Secondary: return StickerCream;
                case Tone.Done: return StickerGoFace;
                case Tone.Danger: return StickerStopFace;
                case Tone.Attention: return StickerYellowFace;
                default: return UiNavy;
            }
        }

        /// <summary>A pale face takes navy lettering; the deep ones (pink, red, navy) take white.</summary>
        static bool IsPale(Tone tone)
        {
            return tone == Tone.Secondary || tone == Tone.Attention || tone == Tone.Done;
        }

        static Color InkOf(Tone tone)
        {
            return IsPale(tone) ? StickerInk : UiWhite;
        }

        /// <summary>A panel: a rounded face in the tone's colour, with the one line round it and a thin shadow.</summary>
        Image CreatePanel(Transform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size, Tone tone)
        {
            Image face = CreatePlate(parent, objectName, anchor, position, size, FaceOf(tone));
            face.pixelsPerUnitMultiplier = PanelRound(size.y);
            AddInkFrame(face);
            AddDrop(face, size.y <= SmallPanelHeight ? 0.6f : 1f);
            return face;
        }

        /// <summary>
        /// The corner scale of a panel this high. A small panel gets tighter corners: at the size of a
        /// name tag full corners would take half of it and leave the words no room.
        /// </summary>
        static float PanelRound(float height)
        {
            return height <= SmallPanelHeight ? SmallPanelRound : 1f;
        }

        /// <summary>
        /// A board: the large panel a whole window is laid out on. Cream, so long lists read easily,
        /// with the window's title on a navy pill standing on its top edge. Returns the board;
        /// children are placed from its middle.
        /// </summary>
        Transform CreateBoard(GameObject screen, string objectName, Vector2 size, string title, out Text titleText, bool dialog = false)
        {
            // Story 050 (draft 1): the board keeps its old box, so what is laid out on it stays put: the
            // plate is the box less the strip its title band used to fill. 2026-11-29 (the user: "ui 위치
            // 어색한부분 통일화해라"): a window's board hangs from the page title's row, so every window's
            // title stands in the same place and every board starts on the same line, whatever its height.
            // A small dialog (a question over the screen) stays in the middle.
            Image face = dialog
                ? CreatePlate(screen.transform, objectName, Center, Vector2.zero, size, Color.clear)
                : CreatePlate(screen.transform, objectName, new Vector2(0.5f, 1f), new Vector2(0f, PageTitleY - BoardTitleY - (size.y * 0.5f)), size, Color.clear);
            _boards.Add(face.transform);

            Image plate = CreatePlate(face.transform, "Plate", Center, Vector2.zero, size, StickerCream);
            RectTransform plateRect = plate.rectTransform;
            plateRect.anchorMin = Vector2.zero;
            plateRect.anchorMax = Vector2.one;
            plateRect.offsetMin = Vector2.zero;
            plateRect.offsetMax = new Vector2(0f, -BoardHeader + RibbonTuck);
            plate.pixelsPerUnitMultiplier = BoardCorner;
            AddDrop(plate, 1.4f);
            AddInkFrame(plate);

            // Story 052: the title is on a flat navy pill standing on the plate's top edge.
            titleText = CreateTitlePlate(face.transform, "Header", title, new Vector2(0.5f, 1f), new Vector2(0f, BoardTitleY), BoardTitleWidth, UiNavy);
            return face.transform;
        }

        /// <summary>The ribbon a board's title rode (story 050). Titles with no board still take their place from it.</summary>
        static readonly Vector2 RibbonSize = new Vector2(660f, 240f);

        /// <summary>How much of the strip under the board's top edge the plate still covers.</summary>
        const float RibbonTuck = 12f;

        /// <summary>
        /// The row every page's title stands on, down from the top of the screen (2026-11-29): level with the
        /// back arrow, where the mode page's title already stood. Every window's board hangs from it.
        /// </summary>
        const float PageTitleY = -107f;

        /// <summary>How wide every window's board is (2026-11-29): one width for all, the shop's, whose cards need it.</summary>
        const float WindowWidth = 1440f;

        /// <summary>Where a board's title plate stands, down from the board's box (story 052): on the plate's top edge.</summary>
        const float BoardTitleY = -50f;

        /// <summary>The widest a board's title plate grows.</summary>
        const float BoardTitleWidth = 760f;

        /// <summary>
        /// A notice card: one line and a way out, for while something is in progress, has gone wrong
        /// or needs an answer. A cream panel like every other window. Returns the card.
        /// </summary>
        Transform CreateNoticeCard(GameObject screen, string objectName, Vector2 size, out Text line)
        {
            Image card = CreatePanel(screen.transform, objectName, Center, Vector2.zero, size, Tone.Secondary);
            SetRound(card, BoardCorner);
            Shadow drop = card.GetComponent<Shadow>();
            drop.effectDistance = StickerDrop * 1.4f;
            line = CreateText(card.transform, string.Empty, 54, StickerInk, Center, new Vector2(0f, 44f), new Vector2(size.x - 120f, 100f), false);
            FitToBox(line, 34);
            return card.transform;
        }

        /// <summary>A plain rectangle of one colour.</summary>
        Image CreateBlock(Transform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var blockObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            blockObject.transform.SetParent(parent, false);
            Place(blockObject.GetComponent<RectTransform>(), anchor, position, size);
            var block = blockObject.GetComponent<Image>();
            block.color = color;
            block.raycastTarget = false;
            return block;
        }

        /// <summary>A picture drawn from one of the code-made sprites, tinted.</summary>
        Image CreateIcon(Transform parent, string objectName, Sprite sprite, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            Image icon = CreateBlock(parent, objectName, anchor, position, size, color);
            icon.sprite = sprite;
            return icon;
        }

        /// <summary>An arrow, turned clockwise from pointing up.</summary>
        Image CreateArrow(Transform parent, Vector2 anchor, Vector2 position, float size, float clockwiseDegrees, Color color)
        {
            Image arrow = CreateIcon(parent, "Arrow", ArrowSprite(), anchor, position, new Vector2(size, size), color);
            arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -clockwiseDegrees);
            return arrow;
        }

        /// <summary>The round "!" that marks an alert: a red disc in the one line, a cream mark on it. Painted in its own colours.</summary>
        Image CreateAlertMark(Transform parent, string objectName, Vector2 anchor, Vector2 position, float size)
        {
            return CreateIcon(parent, objectName, AlertSprite(), anchor, position, new Vector2(size, size), Color.white);
        }

        /// <summary>
        /// A check circle beside a task: a cream disc in the one line, turned green with a tick when
        /// the task is done (<see cref="SetCheck"/>). Returns the disc's face.
        /// </summary>
        Image CreateCheck(Transform parent, Vector2 anchor, Vector2 position, float size)
        {
            Image rim = CreateIcon(parent, "Check", _circle, anchor, position, new Vector2(size, size), StickerInk);
            float inner = size - (LineWidth * 1.5f);
            Image face = CreateIcon(rim.transform, "Face", _circle, Center, Vector2.zero, new Vector2(inner, inner), StickerCream);
            CreateIcon(face.transform, "Tick", TickSprite(), Center, Vector2.zero, new Vector2(inner * 0.8f, inner * 0.8f), StickerInk).enabled = false;
            return face;
        }

        /// <summary>Shows a check made by <see cref="CreateCheck"/> done or not.</summary>
        static void SetCheck(Image face, bool done)
        {
            face.color = done ? StickerGoFace : StickerCream;
            face.transform.Find("Tick").GetComponent<Image>().enabled = done;
        }

        /// <summary>True when a check made by <see cref="CreateCheck"/> shows done.</summary>
        static bool IsChecked(Image face)
        {
            return face != null && face.gameObject.activeInHierarchy && face.color == StickerGoFace;
        }

        // ----------------------------------------------------------------- for the loading screen

        /// <summary>The rounded face every panel is cut from. For the loading screen, which is built outside this class.</summary>
        public static Sprite PanelFace => FaceSprite();

        /// <summary>The UI's navy frame colour (story 052). For the loading screen.</summary>
        public static Color FrameNavy => UiNavy;

        /// <summary>The cream face of a panel. For the loading screen.</summary>
        public static Color PanelCream => StickerCream;

        /// <summary>The one line, and dark lettering. For the loading screen.</summary>
        public static Color LineInk => StickerInk;

        /// <summary>
        /// Draws an image as a pill: the rounded face, ends nearly round for its height, the one line
        /// round it and the thin shadow under it. For the loading screen.
        /// </summary>
        public static void DrawAsPill(Image image)
        {
            image.sprite = FaceSprite();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = PillRound(image.rectTransform.sizeDelta.y);
            AddInkFrame(image);
            AddDrop(image);
        }

        /// <summary>
        /// Draws an image as a bare pill, with no line or shadow: for the fill inside a bar.
        /// <paramref name="height"/> is the height it is shown at.
        /// </summary>
        public static void DrawAsBarePill(Image image, float height)
        {
            image.sprite = FaceSprite();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = PillRound(height);
        }

        // ----------------------------------------------------------------- sprites

        static Sprite FaceSprite()
        {
            if (_faceSprite == null)
            {
                Vector2 middle = new Vector2(PanelTexture, PanelTexture) * 0.5f;
                _faceSprite = Bake(PanelTexture, PanelTexture, 4, PanelSliceBorder, point =>
                    RoundBox(point, middle, middle, PanelRadius) <= 0f ? UiWhite : Clear(UiWhite));
            }

            return _faceSprite;
        }

        static readonly System.Collections.Generic.Dictionary<int, Sprite> _lineFrames = new System.Collections.Generic.Dictionary<int, Sprite>();

        /// <summary>
        /// How many times finer than the face a panel's line is baked: a very round panel stretches its
        /// corners a long way, and a line baked at the face's size would come out blurred.
        /// </summary>
        static int LineFrameDetail(float multiplier)
        {
            return Mathf.Clamp(Mathf.CeilToInt(1f / Mathf.Max(0.05f, multiplier)), 1, 3);
        }

        /// <summary>
        /// The line round a panel whose corners are scaled by <paramref name="multiplier"/> (smaller is
        /// rounder), baked so it is <paramref name="width"/> wide on screen whatever the corners (story
        /// 052). One sliced picture would thicken the line as it rounded the corners. White, to be
        /// tinted; shown with the multiplier times <see cref="LineFrameDetail"/>.
        /// </summary>
        static Sprite LineFrameSprite(float multiplier, float width = LineWidth)
        {
            int round = Mathf.RoundToInt(Mathf.Max(0.05f, multiplier) * 20f);
            int key = (round * 100) + Mathf.RoundToInt(width * 4f);
            if (_lineFrames.TryGetValue(key, out Sprite sprite) && sprite != null)
            {
                return sprite;
            }

            float scale = round / 20f;
            int detail = LineFrameDetail(scale);
            int size = PanelTexture * detail;
            float radius = PanelRadius * detail;
            float line = Mathf.Max(0.75f, width * scale * detail);
            Vector2 middle = new Vector2(size, size) * 0.5f;
            sprite = Bake(size, size, 4, PanelSliceBorder * detail, point =>
            {
                float edge = RoundBox(point, middle, middle, radius);
                return edge <= 0f && edge > -line ? UiWhite : Clear(UiWhite);
            });
            _lineFrames[key] = sprite;
            return sprite;
        }

        /// <summary>An arrow pointing up: a broad head on a short shaft. White, to be tinted.</summary>
        static Sprite ArrowSprite()
        {
            if (_arrowSprite == null)
            {
                Vector2[] outline =
                {
                    new Vector2(0f, 0.9f), new Vector2(0.64f, 0.2f), new Vector2(0.22f, 0.2f), new Vector2(0.22f, -0.86f),
                    new Vector2(-0.22f, -0.86f), new Vector2(-0.22f, 0.2f), new Vector2(-0.64f, 0.2f)
                };
                _arrowSprite = BakeUnit(128, 4, point => Polygon(point, outline) - 0.04f <= 0f ? UiWhite : Clear(UiWhite));
            }

            return _arrowSprite;
        }

        /// <summary>The round alert mark: a red disc in a navy line with a cream "!" on it. Painted in its own colours.</summary>
        static Sprite AlertSprite()
        {
            if (_alertSprite == null)
            {
                _alertSprite = BakeUnit(256, 3, point =>
                {
                    float edge = point.magnitude - 0.97f;
                    if (edge > 0f)
                    {
                        return Clear(StickerInk);
                    }

                    if (edge > -0.11f)
                    {
                        return StickerInk;
                    }

                    // The stroke of the "!", rounded at both ends, and its dot.
                    float stroke = Segment(point, new Vector2(0f, 0.44f), new Vector2(0f, -0.06f)) - 0.13f;
                    float dot = (point - new Vector2(0f, -0.42f)).magnitude - 0.14f;
                    return Mathf.Min(stroke, dot) <= 0f ? StickerCream : StickerStopFace;
                });
            }

            return _alertSprite;
        }

        /// <summary>A tick, as drawn in a check circle. White, to be tinted.</summary>
        static Sprite TickSprite()
        {
            if (_tickSprite == null)
            {
                var start = new Vector2(-0.5f, 0.02f);
                var corner = new Vector2(-0.14f, -0.36f);
                var end = new Vector2(0.52f, 0.4f);
                _tickSprite = BakeUnit(128, 4, point =>
                    Mathf.Min(Segment(point, start, corner), Segment(point, corner, end)) <= 0.15f ? UiWhite : Clear(UiWhite));
            }

            return _tickSprite;
        }

        static Color Clear(Color color)
        {
            return new Color(color.r, color.g, color.b, 0f);
        }

        /// <summary>Distance from a point to a line segment.</summary>
        static float Segment(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 along = to - from;
            float t = Mathf.Clamp01(Vector2.Dot(point - from, along) / along.sqrMagnitude);
            return (point - (from + (along * t))).magnitude;
        }

        /// <summary>Distance to the edge of a rounded box: negative inside.</summary>
        static float RoundBox(Vector2 point, Vector2 middle, Vector2 half, float radius)
        {
            float qx = Mathf.Abs(point.x - middle.x) - (half.x - radius);
            float qy = Mathf.Abs(point.y - middle.y) - (half.y - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        /// <summary>Distance to the edge of a polygon: negative inside.</summary>
        static float Polygon(Vector2 point, Vector2[] corners)
        {
            float nearest = (point - corners[0]).sqrMagnitude;
            float sign = 1f;
            for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i, i++)
            {
                Vector2 side = corners[j] - corners[i];
                Vector2 toPoint = point - corners[i];
                Vector2 away = toPoint - (side * Mathf.Clamp01(Vector2.Dot(toPoint, side) / side.sqrMagnitude));
                nearest = Mathf.Min(nearest, away.sqrMagnitude);
                bool above = point.y >= corners[i].y;
                bool below = point.y < corners[j].y;
                bool left = (side.x * toPoint.y) > (side.y * toPoint.x);
                if ((above && below && left) || (!above && !below && !left))
                {
                    sign = -sign;
                }
            }

            return sign * Mathf.Sqrt(nearest);
        }

        /// <summary>Bakes a square picture whose painter works in units from -1 to 1 across it.</summary>
        static Sprite BakeUnit(int size, int samples, Painter paint)
        {
            float half = size * 0.5f;
            return Bake(size, size, samples, 0f, point => paint(new Vector2((point.x - half) / half, (point.y - half) / half)));
        }

        /// <summary>
        /// Draws a sprite by asking a painter for the colour at each point, several points to a pixel
        /// so edges come out smooth. A clear point still names a colour: the one its edge fades in.
        /// With a border the sprite is cut into nine so it can be stretched without its corners changing.
        /// </summary>
        static Sprite Bake(int width, int height, int samples, float border, Painter paint)
        {
            var pixels = new Color32[width * height];
            float each = 1f / (samples * samples);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector3 solid = Vector3.zero;
                    Vector3 any = Vector3.zero;
                    float alpha = 0f;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        for (int sx = 0; sx < samples; sx++)
                        {
                            Color color = paint(new Vector2(x + ((sx + 0.5f) / samples), y + ((sy + 0.5f) / samples)));
                            solid += new Vector3(color.r, color.g, color.b) * color.a;
                            any += new Vector3(color.r, color.g, color.b);
                            alpha += color.a;
                        }
                    }

                    Vector3 shown = alpha > 0f ? solid / alpha : any * each;
                    pixels[(y * width) + x] = new Color(shown.x, shown.y, shown.z, alpha * each);
                }
            }

            bool sliced = border > 0f;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, !sliced)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = sliced ? FilterMode.Bilinear : FilterMode.Trilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(!sliced, true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }
    }
}
