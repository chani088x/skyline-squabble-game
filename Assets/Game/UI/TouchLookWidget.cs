using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The part of the screen no button covers. A finger dragged across it turns the view; the drag
    /// is reported to <see cref="TouchPadState"/> as a fraction of the screen's height, so the same
    /// sweep of the thumb turns the view as far on a small phone as on a large one.
    /// </summary>
    public sealed class TouchLookWidget : MonoBehaviour, IDragHandler, IInitializePotentialDragHandler
    {
        /// <summary>Where the drag is reported.</summary>
        public TouchPadState Pad;

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Screen.height > 0)
            {
                Pad.AddLook(eventData.delta / Screen.height);
            }
        }
    }
}
