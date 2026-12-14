using System;
using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// A part of the on-screen controller while the player is moving it about: it follows the finger
    /// that holds it, never further than wholly on screen, and says where it has been put. It presses
    /// nothing; the part that plays is a different object.
    /// </summary>
    public sealed class TouchLayoutHandle : MonoBehaviour, IPointerDownHandler, IDragHandler, IInitializePotentialDragHandler
    {
        /// <summary>Which part this stands for.</summary>
        public TouchPart Part;

        /// <summary>The part of the screen the controller may use; places are measured from its bottom corners.</summary>
        public RectTransform Area;

        /// <summary>Called with the part's new place each time it moves.</summary>
        public Action<TouchPart, Vector2> Moved;

        Vector2 _grip;

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // The part is held where the finger landed on it, so it does not jump to the fingertip.
            _grip = TryPlace(eventData, out Vector2 place) ? ((RectTransform)transform).anchoredPosition - place : Vector2.zero;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!TryPlace(eventData, out Vector2 place))
            {
                return;
            }

            Vector2 put = TouchLayout.Clamp(Part, place + _grip, Area.rect.size);
            ((RectTransform)transform).anchoredPosition = put;
            Moved?.Invoke(Part, put);
        }

        /// <summary>The finger's position, measured from the part's own bottom corner of the area.</summary>
        bool TryPlace(PointerEventData eventData, out Vector2 place)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                place = Vector2.zero;
                return false;
            }

            Rect area = Area.rect;
            place = local - new Vector2(TouchLayout.FromRight(Part) ? area.xMax : area.xMin, area.yMin);
            return true;
        }
    }
}
