using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// One button of the on-screen controller. It reports down and up to <see cref="TouchPadState"/>
    /// and shrinks a little while held, so the thumb sees it has landed.
    /// </summary>
    public sealed class TouchButtonWidget : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        const float HeldScale = 0.92f;

        /// <summary>Where the press is reported.</summary>
        public TouchPadState Pad;

        /// <summary>Which button this is.</summary>
        public TouchButton Button;

        public void OnPointerDown(PointerEventData eventData)
        {
            Pad.SetButton(Button, true);
            transform.localScale = new Vector3(HeldScale, HeldScale, 1f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        void OnDisable()
        {
            // Hidden with a thumb still on it: the button is let go.
            if (Pad != null)
            {
                Release();
            }
        }

        void Release()
        {
            Pad.SetButton(Button, false);
            transform.localScale = Vector3.one;
        }
    }
}
