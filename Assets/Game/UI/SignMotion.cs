using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// How a button answers the hand: under the pointer or the pad's highlight it swells (and may
    /// lean a little), and pressed it is pushed back in. It can also mark itself with a line and
    /// change its face and lettering while it is the one pointed at. Purely a picture of the
    /// control's state: it reads the pointer and never decides anything. (The name is from the
    /// road-sign UI it was first written for.)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SignMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        const float PressScale = 0.95f;
        const float EaseRate = 26f;

        /// <summary>With this on, signs change state at once instead of easing between states.</summary>
        public static bool Reduced;

        /// <summary>How large the sign is drawn while the pointer is on it.</summary>
        public float HoverScale = 1.03f;

        /// <summary>How large the sign is drawn while the pad's highlight is on it.</summary>
        public float FocusScale = 1.06f;

        /// <summary>
        /// How far, in degrees, the sign leans while pointed at. At rest it stands as it was placed, which
        /// for a sticker is level (the user, 2026-11-30: "수평으로 똑바로 하고 마우스 올릴 때만 기울게").
        /// </summary>
        public float Lean = 1.2f;

        /// <summary>
        /// False for a sign whose size something else sets (a carousel's card: its size is its place):
        /// it only leans, and its scale is left alone.
        /// </summary>
        public bool Swells = true;

        /// <summary>A face that is filled in only while the sign is pointed at, or null.</summary>
        public Image SwapFace;

        /// <summary>Lettering and pictures that change colour with <see cref="SwapFace"/>.</summary>
        public Graphic[] SwapLegends;

        /// <summary>A border drawn only while the sign is pointed at, or null.</summary>
        public Graphic SwapFrame;

        public Color FaceRest = Color.clear;
        public Color FaceLit = Color.white;
        public Color LegendRest = Color.white;
        public Color LegendLit = Color.black;

        Selectable _control;
        Quaternion _restRotation;
        bool _hover;
        bool _pressed;
        bool _focused;
        bool _lit;
        float _scale = 1f;
        float _lean;

        /// <summary>True while the pointer or the pad's highlight is on this sign (and it can be pressed): the only time it leans.</summary>
        public bool PointedAt => Usable && (_hover || _focused);

        /// <summary>How far the sign leans from where it was placed, in degrees, as now drawn. For tests.</summary>
        public float ShownLean => _lean;

        /// <summary>True while the pad's highlight is on this sign.</summary>
        public bool Focused
        {
            get => _focused;
            set
            {
                _focused = value;

                // The highlight moves in steps, so its size is not eased: it is there the moment it lands.
                _scale = Target();
                Apply();
            }
        }

        void Awake()
        {
            _control = GetComponent<Selectable>();
            _restRotation = transform.localRotation;
        }

        /// <summary>
        /// Sets what the sign looks like at rest and pointed at, and shows whichever applies now.
        /// A sign pointed at is drawn inverted: its lettering colour becomes its face.
        /// </summary>
        public void SetColours(Color faceRest, Color faceLit, Color legendRest, Color legendLit)
        {
            FaceRest = faceRest;
            FaceLit = faceLit;
            LegendRest = legendRest;
            LegendLit = legendLit;
            Paint();
        }

        /// <summary>Adds a picture that changes colour with the lettering.</summary>
        public void AddLegend(Graphic legend)
        {
            var legends = new Graphic[(SwapLegends != null ? SwapLegends.Length : 0) + 1];
            if (SwapLegends != null)
            {
                SwapLegends.CopyTo(legends, 0);
            }

            legends[legends.Length - 1] = legend;
            SwapLegends = legends;
            Paint();
        }

        void OnDisable()
        {
            _hover = false;
            _pressed = false;
            _scale = Target();
            _lean = 0f;
            Apply();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hover = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hover = false;
            _pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
        }

        bool Usable => _control == null || _control.IsInteractable();

        float Target()
        {
            if (!Usable)
            {
                return 1f;
            }

            return _pressed ? PressScale : _focused ? FocusScale : _hover ? HoverScale : 1f;
        }

        void Update()
        {
            float target = Target();
            float lean = LeanFor(PointedAt, _pressed, Lean);
            if (Reduced)
            {
                _scale = target;
                _lean = lean;
            }
            else
            {
                float step = 1f - Mathf.Exp(-EaseRate * Time.unscaledDeltaTime);
                _scale = Mathf.Lerp(_scale, target, step);
                _lean = Mathf.Lerp(_lean, lean, step);
            }

            Apply();
        }

        /// <summary>
        /// How far a sign leans: <paramref name="lean"/> while pointed at and not held down, none at rest
        /// or while pressed (a pressed sign is pushed straight back in).
        /// </summary>
        public static float LeanFor(bool pointedAt, bool pressed, float lean)
        {
            return pointedAt && !pressed ? lean : 0f;
        }

        void Apply()
        {
            if (Swells)
            {
                transform.localScale = new Vector3(_scale, _scale, 1f);
            }

            transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, _lean);
            bool lit = Usable && (_hover || _focused);
            if ((SwapFace == null && SwapFrame == null) || lit == _lit)
            {
                return;
            }

            _lit = lit;
            Paint();
        }

        /// <summary>
        /// Lights or puts out the border ring, and repaints the face and lettering when there is a face
        /// to swap. A sticker (story 049) keeps its own colour, which the menus set, and only has its ring lit.
        /// </summary>
        void Paint()
        {
            if (SwapFrame != null)
            {
                SwapFrame.enabled = _lit;
            }

            if (SwapFace == null)
            {
                return;
            }

            SwapFace.color = _lit ? FaceLit : FaceRest;

            if (SwapLegends != null)
            {
                foreach (Graphic legend in SwapLegends)
                {
                    if (legend != null)
                    {
                        legend.color = _lit ? LegendLit : LegendRest;
                    }
                }
            }
        }
    }
}
