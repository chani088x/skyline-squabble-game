using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Story 123 ("내가 머에 맞았고 이런게 좀 덜 명확한 느낌"): when this screen's player is hurt, a wedge round the
    /// middle of the screen points at where the blow came from, and the screen's border comes up red for a moment,
    /// heavier for a heavier blow. Both take the colour of the number of a blow taken (violet with the colour
    /// assist). A patrol tank's shell gets the comic word and the number other blows have, and what the sea takes
    /// comes up as a number each time the rules tell of it. With reduced motion the wedge does not pop and the border
    /// comes up fainter. The arithmetic is <see cref="HitSigns"/>'s.
    /// </summary>
    public sealed partial class GameUI
    {
        const int HitSignCapacity = 4;
        const float HitSignWidth = 120f;
        const float HitSignPopSeconds = 0.12f;
        const float HitSignPopScale = 1.5f;

        // Round a point a little under the middle of the screen, inside the clock above and the dash gauge below.
        static readonly Vector2 HitSignMiddle = new Vector2(0f, -30f);
        static readonly Vector2 HitSignReach = new Vector2(700f, 290f);

        // A broad chevron pointing up, in units from -1 to 1 across its picture; its line is drawn round it.
        static readonly Vector2[] HitWedge =
        {
            new Vector2(0f, 0.62f), new Vector2(0.78f, -0.12f), new Vector2(0.56f, -0.5f),
            new Vector2(0f, 0.02f), new Vector2(-0.56f, -0.5f), new Vector2(-0.78f, -0.12f)
        };

        const float HitWedgeRound = 0.06f;
        const float HitWedgeLine = 0.1f;

        // How far in from the screen's edge the border reaches, of half the screen, and how round its clear middle is.
        const float HitBorderDepth = 0.34f;
        const float HitBorderRound = 0.6f;

        sealed class HitSign
        {
            public RectTransform Root;
            public Image Line;
            public Image Face;

            /// <summary>Where on the ground the blow came from.</summary>
            public Vector2 From;
            public float Age;
            public float Size;
            public float Bearing;
            public float Drawn;
        }

        readonly HitSign[] _hitSigns = new HitSign[HitSignCapacity];
        int _nextHitSign;
        HitSign _lastHitSign;
        Image _hitBorder;
        float _hitBorderPeak;
        float _hitBorderAge;
        static Sprite _hitWedgeLine;
        static Sprite _hitWedgeFace;
        static Sprite _hitBorderSprite;

        /// <summary>How many direction marks have come up since the game started. For tests.</summary>
        public int HitSignsShown { get; private set; }

        /// <summary>How many times the red border has come up since the game started. For tests.</summary>
        public int HitBordersShown { get; private set; }

        /// <summary>How many direction marks are on screen. For tests.</summary>
        public int VisibleHitSigns
        {
            get
            {
                int count = 0;
                foreach (HitSign sign in _hitSigns)
                {
                    count += sign.Root.gameObject.activeSelf ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>The newest mark's bearing as it is drawn now: 0 ahead, 90 to the right, 180 behind. For tests.</summary>
        public float LastHitSignBearing => _lastHitSign != null ? _lastHitSign.Bearing : 0f;

        /// <summary>Where the newest mark is drawn from the middle of its ring. For tests.</summary>
        public Vector2 LastHitSignPlace => _lastHitSign != null ? _lastHitSign.Root.anchoredPosition - HitSignMiddle : Vector2.zero;

        /// <summary>How far from the middle a mark sits, to the side and up or down. For tests.</summary>
        public static Vector2 HitSignReachForTesting => HitSignReach;

        /// <summary>The size the newest mark settles to. For tests.</summary>
        public float LastHitSignSize => _lastHitSign != null ? _lastHitSign.Size : 0f;

        /// <summary>The size the newest mark is drawn at now: larger than it settles to while it pops. For tests.</summary>
        public float LastHitSignDrawn => _lastHitSign != null ? _lastHitSign.Drawn : 0f;

        /// <summary>The newest mark's colour. For tests.</summary>
        public Color LastHitSignColour => _lastHitSign != null ? _lastHitSign.Face.color : Color.clear;

        /// <summary>How opaque the red border was when it last came up. For tests.</summary>
        public float LastHitBorderPeak { get; private set; }

        /// <summary>How opaque the red border is now. For tests.</summary>
        public float HitBorderAlpha => _hitBorder.gameObject.activeSelf ? _hitBorder.color.a : 0f;

        /// <summary>The border's colour. For tests.</summary>
        public Color HitBorderColour => _hitBorder.color;

        static Sprite HitWedgeSprite(bool line)
        {
            if (line)
            {
                if (_hitWedgeLine == null)
                {
                    _hitWedgeLine = BakeUnit(128, 4, point => Polygon(point, HitWedge) - HitWedgeRound - HitWedgeLine <= 0f ? UiWhite : Clear(UiWhite));
                }

                return _hitWedgeLine;
            }

            if (_hitWedgeFace == null)
            {
                _hitWedgeFace = BakeUnit(128, 4, point => Polygon(point, HitWedge) - HitWedgeRound <= 0f ? UiWhite : Clear(UiWhite));
            }

            return _hitWedgeFace;
        }

        /// <summary>Clear across the middle, filling in toward the edges and most in the corners. White, to be tinted.</summary>
        static Sprite HitBorderSprite()
        {
            if (_hitBorderSprite == null)
            {
                _hitBorderSprite = BakeUnit(64, 2, point =>
                {
                    float edge = RoundBox(point, Vector2.zero, Vector2.one, HitBorderRound);
                    float share = Mathf.Clamp01(1f + (edge / HitBorderDepth));
                    return new Color(1f, 1f, 1f, share * share);
                });
            }

            return _hitBorderSprite;
        }

        void BuildHitSigns()
        {
            // Under every screen: it tints the city, not the plates of the HUD.
            _hitBorder = CreateIcon(_root, "HitBorder", HitBorderSprite(), Center, Vector2.zero, Vector2.zero, Color.clear);
            RectTransform border = _hitBorder.rectTransform;
            border.anchorMin = Vector2.zero;
            border.anchorMax = Vector2.one;
            border.offsetMin = Vector2.zero;
            border.offsetMax = Vector2.zero;
            border.SetAsFirstSibling();
            _hitBorder.gameObject.SetActive(false);

            var size = new Vector2(HitSignWidth, HitSignWidth);
            for (int i = 0; i < _hitSigns.Length; i++)
            {
                var root = new GameObject("HitSign" + i, typeof(RectTransform));
                root.transform.SetParent(_root, false);
                var rect = root.GetComponent<RectTransform>();
                rect.anchorMin = Center;
                rect.anchorMax = Center;
                rect.sizeDelta = Vector2.zero;
                _hitSigns[i] = new HitSign
                {
                    Root = rect,
                    Line = CreateIcon(rect, "Line", HitWedgeSprite(true), Center, Vector2.zero, size, StickerInk),
                    Face = CreateIcon(rect, "Face", HitWedgeSprite(false), Center, Vector2.zero, size, HitNumbers.TakenColour)
                };
                root.SetActive(false);
            }
        }

        /// <summary>
        /// This screen's player was hurt: the border comes up, and a mark too when the blow came from somewhere
        /// (<paramref name="from"/>; none for what the sea takes).
        /// </summary>
        void ShowHitTaken(Vector2? from, float weight)
        {
            Color colour = HitNumbers.ColourOf(HitNumberTone.Taken, Flow.Settings.ColorAssist);

            // A lighter blow while a heavier one's border fades does not make it fainter.
            float peak = Mathf.Max(HitSigns.BorderPeak(weight, SignMotion.Reduced), HitSigns.BorderAlpha(_hitBorderPeak, _hitBorderAge));
            _hitBorderPeak = peak;
            _hitBorderAge = 0f;
            LastHitBorderPeak = peak;
            HitBordersShown++;
            colour.a = peak;
            _hitBorder.color = colour;
            _hitBorder.gameObject.SetActive(true);

            if (!from.HasValue || !HitSigns.TryBearing(View.LocalMonsterPosition, from.Value, ViewForward(), out float _))
            {
                return;
            }

            HitSign sign = _hitSigns[_nextHitSign];
            _nextHitSign = (_nextHitSign + 1) % _hitSigns.Length;
            sign.From = from.Value;
            sign.Age = 0f;
            sign.Size = HitSigns.SizeOf(weight);
            colour.a = 1f;
            sign.Face.color = colour;
            sign.Root.gameObject.SetActive(true);
            _lastHitSign = sign;
            HitSignsShown++;
            PlaceHitSign(sign);
        }

        /// <summary>The way the view looks, flat on the ground.</summary>
        Vector2 ViewForward()
        {
            Vector3 forward = View.MainCamera.transform.forward;
            return new Vector2(forward.x, forward.z);
        }

        void UpdateHitSigns()
        {
            bool resultShown = _result.activeSelf || (_trainingDone != null && _trainingDone.activeSelf) || !_hud.activeSelf;
            foreach (HitSign sign in _hitSigns)
            {
                if (!sign.Root.gameObject.activeSelf)
                {
                    continue;
                }

                sign.Age += Time.deltaTime;
                if (resultShown || sign.Age >= HitSigns.Seconds || !PlaceHitSign(sign))
                {
                    sign.Root.gameObject.SetActive(false);
                }
            }

            if (!_hitBorder.gameObject.activeSelf)
            {
                return;
            }

            _hitBorderAge += Time.deltaTime;
            float alpha = resultShown ? 0f : HitSigns.BorderAlpha(_hitBorderPeak, _hitBorderAge);
            Color colour = _hitBorder.color;
            colour.a = alpha;
            _hitBorder.color = colour;
            if (alpha <= 0f)
            {
                _hitBorderPeak = 0f;
                _hitBorder.gameObject.SetActive(false);
            }
        }

        /// <summary>Puts the mark where its blow came from as the view looks now; false when that is where the player stands.</summary>
        bool PlaceHitSign(HitSign sign)
        {
            if (!HitSigns.TryBearing(View.LocalMonsterPosition, sign.From, ViewForward(), out float bearing))
            {
                return false;
            }

            sign.Bearing = bearing;
            sign.Root.anchoredPosition = HitSignMiddle + HitSigns.PlaceOf(bearing, HitSignReach);
            sign.Root.localRotation = Quaternion.Euler(0f, 0f, -bearing);

            // A pop: drawn large, then settling to its size; it fades over its last third.
            float pop = SignMotion.Reduced ? 1f : Mathf.Lerp(HitSignPopScale, 1f, Mathf.Clamp01(sign.Age / HitSignPopSeconds));
            sign.Drawn = sign.Size * pop;
            sign.Root.localScale = new Vector3(sign.Drawn, sign.Drawn, 1f);
            float fade = HitSigns.FadeOf(sign.Age);
            Color face = sign.Face.color;
            face.a = fade;
            sign.Face.color = face;
            Color line = sign.Line.color;
            line.a = fade;
            sign.Line.color = line;
            return true;
        }
    }
}
