using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The on-screen stick. It sits on a zone larger than the stick drawn in it: wherever in the zone
    /// the thumb comes down becomes the stick's middle, so the thumb need not find it by eye. It only
    /// reports the push to <see cref="TouchPadState"/>; it moves nothing itself.
    /// </summary>
    public sealed class TouchStickWidget : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IInitializePotentialDragHandler
    {
        /// <summary>Where the push is reported.</summary>
        public TouchPadState Pad;

        /// <summary>The ring drawn under the thumb.</summary>
        public RectTransform Base;

        /// <summary>The disc that follows the thumb.</summary>
        public RectTransform Knob;

        /// <summary>How far the thumb travels for a full push, in canvas units.</summary>
        public float Radius = 120f;

        /// <summary>Fraction of the radius that counts as no push.</summary>
        public float DeadZone = 0.12f;

        Vector2 _home;
        Vector2 _origin;
        bool _homeKnown;

        void Remember()
        {
            if (!_homeKnown)
            {
                _homeKnown = true;
                _home = Base.localPosition;
            }
        }

        /// <summary>True while a thumb is on the stick.</summary>
        public bool Held { get; private set; }

        /// <summary>
        /// Moves where the stick rests inside its zone, when the player has put it somewhere else or
        /// the screen has changed shape. A thumb already on the stick keeps its push: the stick goes
        /// to its new rest when the thumb lifts.
        /// </summary>
        public void SetHome(Vector2 home)
        {
            _home = home;
            _homeKnown = true;
            if (!Held)
            {
                Base.localPosition = home;
                Knob.localPosition = home;
            }
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            // The first few pixels of a push count too.
            eventData.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            Remember();
            Held = true;
            if (!TryLocalPoint(eventData, out _origin))
            {
                _origin = _home;
            }

            // The whole stick stays inside its zone, so it never slides under the edge of the screen.
            Rect zone = ((RectTransform)transform).rect;
            _origin.x = Mathf.Clamp(_origin.x, zone.xMin + Radius, zone.xMax - Radius);
            _origin.y = Mathf.Clamp(_origin.y, zone.yMin + Radius, zone.yMax - Radius);
            Base.localPosition = _origin;
            Knob.localPosition = _origin;
            Pad.SetMove(Vector2.zero);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!TryLocalPoint(eventData, out Vector2 point))
            {
                return;
            }

            Vector2 offset = point - _origin;
            Knob.localPosition = _origin + Vector2.ClampMagnitude(offset, Radius);
            Pad.SetMove(TouchPadState.StickValue(offset, Radius, DeadZone));
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        void OnDisable()
        {
            // Hidden with a thumb still on it (the round ended): the push ends too.
            if (_homeKnown)
            {
                Release();
            }
        }

        void Release()
        {
            Held = false;
            Base.localPosition = _home;
            Knob.localPosition = _home;
            Pad.SetMove(Vector2.zero);
        }

        bool TryLocalPoint(PointerEventData eventData, out Vector2 point)
        {
            return RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, eventData.position, eventData.pressEventCamera, out point);
        }
    }
}
