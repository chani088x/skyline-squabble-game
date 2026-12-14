using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The game's cursor (story 129): a chubby sticker arrow, cream with one navy line, drawn on a canvas of its
    /// own over every screen, the loading screen too, in place of the system's cursor. It follows the mouse with
    /// its tip, swells on something to press, is the pressed picture while the button is held, and springs back
    /// when the button is let go (<see cref="CursorLook"/> has the rules). It is a picture only: it takes no
    /// presses and decides nothing. In play it is gone with the locked cursor, as the system's was; with the
    /// on-screen controller there is none.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameCursor : MonoBehaviour
    {
        /// <summary>Above the loading screen and the developer's card (500 and 1000).</summary>
        public const int SortingOrder = 30000;

        /// <summary>The pictures under Resources/UI: at rest, and held down (no shadow, sunk to where the shadow was).</summary>
        public const string RestPicture = "cursor";
        public const string PressedPicture = "cursor-pressed";

        // The canvas the UI is laid out on (GameUI and the loading screen have the same).
        const float ReferenceWidth = 1920f;
        const float ReferenceHeight = 1080f;

        static readonly List<RaycastResult> Hits = new List<RaycastResult>();

        Canvas _canvas;
        Image _image;
        Sprite _rest;
        Sprite _pressed;
        float _scale = 1f;
        float _sinceRelease = float.MaxValue;
        bool _wasPressed;
        bool _mouseHeard;
        PointerEventData _probe;
        EventSystem _probeSystem;

        /// <summary>The one cursor, or null before the session has made it.</summary>
        public static GameCursor Current { get; private set; }

        /// <summary>True while the picture is drawn.</summary>
        public bool Shown => _image != null && _image.enabled;

        /// <summary>True while the picture drawn is the pressed one.</summary>
        public bool PressedShown => Shown && _image.sprite == _pressed;

        /// <summary>How large the picture is drawn, as a part of its size at rest.</summary>
        public float ShownScale => _image.rectTransform.localScale.x;

        /// <summary>Where the arrow's tip is on the screen, in pixels.</summary>
        public Vector2 TipOnScreen => RectTransformUtility.WorldToScreenPoint(null, _image.rectTransform.position);

        /// <summary>The picture's side at rest on this screen, in pixels.</summary>
        public float SizeOnScreen => CursorLook.Size * _canvas.scaleFactor;

        /// <summary>True while the pointer is on something to press.</summary>
        public bool OverControl { get; private set; }

        /// <summary>The canvas the picture is on. For tests.</summary>
        public Canvas Canvas => _canvas;

        /// <summary>Makes the cursor under this object, which outlives the scenes.</summary>
        public static GameCursor Create(Transform parent)
        {
            var canvasObject = new GameObject("CursorCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(parent, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var imageObject = new GameObject("Cursor", typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(canvasObject.transform, false);
            var image = imageObject.GetComponent<Image>();

            // Never in the way of a press: no raycaster on the canvas, and the picture is not a target.
            image.raycastTarget = false;
            image.enabled = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = CursorLook.Pivot;
            rect.sizeDelta = new Vector2(CursorLook.Size, CursorLook.Size);

            var cursor = canvasObject.AddComponent<GameCursor>();
            cursor._canvas = canvas;
            cursor._image = image;
            cursor._rest = UiArt.Get(RestPicture);
            cursor._pressed = UiArt.Get(PressedPicture);
            image.sprite = cursor._rest;
            Current = cursor;
            return cursor;
        }

        void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        void LateUpdate()
        {
            // The mouse is followed once it has said where it is: until then the system's cursor is left as it is,
            // rather than a picture drawn in a corner with nothing where the pointer really is.
            Mouse mouse = Mouse.current;
            _mouseHeard = mouse != null && (_mouseHeard || mouse.wasUpdatedThisFrame);
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool hasMouse = _mouseHeard && _rest != null && _pressed != null;
            bool replaces = CursorLook.ReplacesSystemCursor(locked, GameUI.TouchDevice, hasMouse, Application.isFocused, GameUI.CursorFollowsFocus);

            // The system's cursor shows only where the picture does not stand in for it, and never while locked.
            bool systemShown = !locked && !replaces;
            if (Cursor.visible != systemShown)
            {
                Cursor.visible = systemShown;
            }

            Vector2 pointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            bool shown = CursorLook.Shown(replaces, pointer, Screen.width, Screen.height);
            if (_image.enabled != shown)
            {
                _image.enabled = shown;
            }

            if (!shown)
            {
                _scale = 1f;
                _sinceRelease = float.MaxValue;
                _wasPressed = false;
                OverControl = false;
                return;
            }

            bool pressed = mouse.leftButton.isPressed;
            bool reduced = SignMotion.Reduced;
            float delta = Time.unscaledDeltaTime;
            if (pressed)
            {
                _sinceRelease = float.MaxValue;
            }
            else if (_wasPressed)
            {
                _sinceRelease = 0f;
            }
            else if (_sinceRelease < CursorLook.BounceSeconds)
            {
                _sinceRelease += delta;
            }

            _wasPressed = pressed;
            OverControl = IsOnSomethingToPress(pointer);
            _scale = CursorLook.Ease(_scale, CursorLook.RestScale(OverControl, pressed, reduced), delta, reduced);
            float drawn = _scale + CursorLook.Bounce(_sinceRelease, reduced);

            RectTransform rect = _image.rectTransform;
            rect.anchoredPosition = CursorLook.CanvasPoint(pointer, _canvas.scaleFactor);
            rect.localScale = new Vector3(drawn, drawn, 1f);
            Sprite picture = pressed ? _pressed : _rest;
            if (_image.sprite != picture)
            {
                _image.sprite = picture;
            }
        }

        /// <summary>True when what a press at this point would land on is a control that can be used: a button, a slider, a toggle.</summary>
        bool IsOnSomethingToPress(Vector2 screenPoint)
        {
            EventSystem events = EventSystem.current;
            if (events == null)
            {
                return false;
            }

            // Each scene has its own event system; the probe is kept between frames so that none is made every frame.
            if (_probe == null || _probeSystem != events)
            {
                _probe = new PointerEventData(events);
                _probeSystem = events;
            }

            _probe.position = screenPoint;
            Hits.Clear();
            events.RaycastAll(_probe, Hits);
            foreach (RaycastResult hit in Hits)
            {
                if (hit.gameObject == null)
                {
                    continue;
                }

                // The first thing met is what a press lands on; what lies under it is covered.
                Selectable control = hit.gameObject.GetComponentInParent<Selectable>();
                return control != null && control.IsInteractable();
            }

            return false;
        }
    }
}
