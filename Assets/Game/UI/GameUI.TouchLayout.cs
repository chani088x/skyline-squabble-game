using SkylineSquabble.App;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Moving the on-screen controller's parts about (story-036-touch-fixes-and-outline.md). Opened
    /// from the settings, it shows a copy of every part where it now stands; each is dragged to where
    /// the thumb wants it. Closing keeps the places for this phone and puts the real parts there.
    /// </summary>
    public sealed partial class GameUI
    {
        static readonly Color TouchLayoutScrim = new Color(0.14f, 0.15f, 0.18f, 0.5f);
        static readonly Vector2 TopMiddle = new Vector2(0.5f, 1f);

        readonly RectTransform[] _touchParts = new RectTransform[TouchLayout.PartCount];
        readonly RectTransform[] _touchCopies = new RectTransform[TouchLayout.PartCount];
        GameObject _touchLayout;
        RectTransform _touchLayoutArea;
        TouchLayout _touchPlaces;
        Vector2 _touchPlacedFor;

        /// <summary>True while the player is moving the controller's parts.</summary>
        public bool TouchLayoutOpen => _touchLayout != null && _touchLayout.activeSelf;

        /// <summary>Where the controller's parts stand; null when there is no on-screen controller.</summary>
        public TouchLayout TouchPlaces => _touchPlaces;

        /// <summary>How many times the parts have been put in their places: once at the start, and again whenever the screen changes shape. For tests.</summary>
        public int TouchPlacementCount { get; private set; }

        void BuildTouchLayout()
        {
            _touchPlaces = TouchLayout.Load(Flow.Settings.TouchLayout);
            _touchLayout = CreateScreen("TouchLayout", TouchLayoutScrim);

            var areaObject = new GameObject("Area", typeof(RectTransform));
            areaObject.transform.SetParent(_touchLayout.transform, false);
            _touchLayoutArea = (RectTransform)areaObject.transform;
            _touchLayoutArea.anchorMin = Vector2.zero;
            _touchLayoutArea.anchorMax = Vector2.one;
            _touchLayoutArea.offsetMin = Vector2.zero;
            _touchLayoutArea.offsetMax = Vector2.zero;

            // The stick is drawn as it is in play: a rimmed base with the knob at rest in its middle.
            float stickSize = TouchLayout.DiameterOf(TouchPart.Stick);
            Image stick = CreateIcon(_touchLayoutArea, "Layout_Stick", _circle, BottomLeft, TouchLayout.DefaultOf(TouchPart.Stick), new Vector2(stickSize, stickSize), StickerInk);
            stick.raycastTarget = true;
            CreateIcon(stick.transform, "Rim", TouchRimSprite(), Center, Vector2.zero, new Vector2(stickSize, stickSize), UiWhite);
            CreateIcon(stick.transform, "Knob", _circle, Center, Vector2.zero, new Vector2(130f, 130f), UiWhite);
            AddTouchHandle(stick, TouchPart.Stick);

            CreateTouchCopy("Layout_Action", TouchPart.Action, Strings.TouchGrab, UiPink);
            CreateTouchCopy("Layout_Jump", TouchPart.Jump, Strings.KeyJump, StickerCream);
            CreateTouchCopy("Layout_Dash", TouchPart.Dash, Strings.KeyDash, StickerCream);
            CreateTouchCopy("Layout_Drop", TouchPart.Drop, Strings.TouchDrop, StickerCream);
            CreateTouchCopy("Layout_Snack", TouchPart.Snack, Strings.TouchSnack, StickerCream);
            CreateTouchCopy("Layout_Slap", TouchPart.Slap, Strings.TouchSlap, StickerCream);

            CreateButton(_touchLayoutArea, "Btn_TouchLayoutReset", Strings.TouchLayoutReset, Tone.Secondary, TopMiddle, new Vector2(-170f, -70f), new Vector2(300f, 76f), OnTouchLayoutReset);
            CreateButton(_touchLayoutArea, "Btn_TouchLayoutDone", Strings.TouchLayoutDone, Tone.Primary, TopMiddle, new Vector2(170f, -70f), new Vector2(300f, 76f), CloseTouchLayout);
            _touchLayout.SetActive(false);
        }

        void CreateTouchCopy(string objectName, TouchPart part, string label, Color face)
        {
            Image copy = CreateTouchFace(_touchLayoutArea, objectName, label, BottomRight, TouchLayout.DefaultOf(part), TouchLayout.DiameterOf(part), face, TouchIconOf(part));
            AddTouchHandle(copy, part);
        }

        void AddTouchHandle(Image copy, TouchPart part)
        {
            TouchLayoutHandle handle = copy.gameObject.AddComponent<TouchLayoutHandle>();
            handle.Part = part;
            handle.Area = _touchLayoutArea;
            handle.Moved = OnTouchPartMoved;
            _touchCopies[(int)part] = copy.rectTransform;
        }

        /// <summary>How much of the canvas the controller may use: all of it but a notch and rounded corners.</summary>
        Vector2 TouchAreaSize()
        {
            Vector2 canvas = _root.rect.size;
            Rect safe = Screen.safeArea;
            return new Vector2(canvas.x * safe.width / Screen.width, canvas.y * safe.height / Screen.height);
        }

        /// <summary>
        /// Puts every part, and its copy in the moving window, where the layout says, moved in from
        /// any edge it would hang over on this screen. The layout itself keeps what the player chose.
        /// </summary>
        void PlaceTouchParts()
        {
            Vector2 area = TouchAreaSize();
            _touchPlacedFor = area;
            TouchPlacementCount++;
            for (int i = 0; i < TouchLayout.PartCount; i++)
            {
                var part = (TouchPart)i;
                Vector2 place = TouchLayout.Clamp(part, _touchPlaces.PlaceOf(part), area);
                _touchCopies[i].anchoredPosition = place;
                if (part == TouchPart.Stick)
                {
                    PlaceTouchStick(place, area);
                }
                else if (_touchParts[i] != null)
                {
                    _touchParts[i].anchoredPosition = place;
                }
            }
        }

        /// <summary>
        /// The stick rests at its place; the zone that catches the thumb goes with it, as far as it
        /// can without leaving the screen, and the stick rests off the zone's middle for the rest.
        /// </summary>
        void PlaceTouchStick(Vector2 place, Vector2 area)
        {
            float half = TouchStickZone * 0.5f;
            Vector2 wanted = place - TouchStickRest;
            var middle = new Vector2(
                Mathf.Clamp(wanted.x, half, Mathf.Max(half, area.x - half)),
                Mathf.Clamp(wanted.y, half, Mathf.Max(half, area.y - half)));
            _touchStickZone.anchoredPosition = middle;
            _touchStick.SetHome(place - middle);
        }

        void OpenTouchLayout()
        {
            PlaceTouchParts();
            _settings.SetActive(false);
            _touchRoot.gameObject.SetActive(false);
            _touchLayout.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        /// <summary>Keeps the places, puts the real parts there and goes back to the settings.</summary>
        void CloseTouchLayout()
        {
            Flow.Settings.TouchLayout = _touchPlaces.Save();
            Flow.Settings.Save();
            PlaceTouchParts();
            _touchLayout.SetActive(false);
            _touchRoot.gameObject.SetActive(true);
            _settings.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiClose);
        }

        void OnTouchLayoutReset()
        {
            _touchPlaces.Reset();
            PlaceTouchParts();
        }

        void OnTouchPartMoved(TouchPart part, Vector2 place)
        {
            _touchPlaces.SetPlace(part, place);
        }
    }
}
