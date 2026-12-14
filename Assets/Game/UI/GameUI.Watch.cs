using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Story 114: down in a game of three or four, the view follows a monster still standing. The controls of the
    /// local monster are put away and two arrows step through the others; the name of the one followed shows for a
    /// moment in its player's colour each time the view goes to it. No words beyond the name.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>How long the name of the monster followed stays up after the view goes to it, in seconds.</summary>
        const float WatchNameSeconds = 2.5f;

        const float WatchArrowSize = 150f;
        const float WatchArrowInset = 120f;
        const float WatchNameY = -320f;

        GameObject _watchArrows;
        Text _watchName;
        int _watchNameChanges = -1;
        float _watchNameUntil;

        /// <summary>True while the view follows another monster, as last drawn. For the HUD's own checks.</summary>
        bool _watching;

        /// <summary>
        /// The arrows and the name. Built after the on-screen controller: there the arrows lie in it, over the area that
        /// turns the view, and see-through like the rest of it.
        /// </summary>
        void BuildWatchHud()
        {
            Transform parent = TouchActive && _touchRoot != null ? _touchRoot : _hud.transform;
            var arrowsObject = new GameObject("Hud_Watch", typeof(RectTransform));
            arrowsObject.transform.SetParent(parent, false);
            var arrows = (RectTransform)arrowsObject.transform;
            arrows.anchorMin = Vector2.zero;
            arrows.anchorMax = Vector2.one;
            arrows.offsetMin = Vector2.zero;
            arrows.offsetMax = Vector2.zero;
            _watchArrows = arrowsObject;

            Sprite arrow = CreateArrowSprite(128);
            CreateWatchArrow(arrows, "Hud_WatchPrevious", new Vector2(0f, 0.5f), new Vector2(WatchArrowInset, 0f), 90f, arrow, TouchButton.WatchPrevious);
            CreateWatchArrow(arrows, "Hud_WatchNext", new Vector2(1f, 0.5f), new Vector2(-WatchArrowInset, 0f), -90f, arrow, TouchButton.WatchNext);
            _watchArrows.SetActive(false);

            _watchName = CreateStickerText(_hud.transform, string.Empty, 64, new Vector2(0.5f, 1f), new Vector2(0f, WatchNameY), new Vector2(900f, 96f));
            _watchName.name = "Hud_WatchName";
            FitToBox(_watchName, 32);
            _watchName.gameObject.SetActive(false);
        }

        /// <summary>A cream pad in the navy ring with an arrow on it, which steps the view when pressed.</summary>
        void CreateWatchArrow(Transform parent, string objectName, Vector2 anchor, Vector2 position, float turn, Sprite arrow, TouchButton button)
        {
            Image face = CreateIcon(parent, objectName, _circle, anchor, position, new Vector2(WatchArrowSize, WatchArrowSize), StickerCream);
            face.raycastTarget = true;
            AddDrop(face);
            CreateIcon(face.transform, "Ring", TouchRimSprite(), Center, Vector2.zero, new Vector2(WatchArrowSize, WatchArrowSize), StickerInk);
            Image icon = CreateIcon(face.transform, "Arrow", arrow, Center, Vector2.zero, new Vector2(WatchArrowSize * 0.5f, WatchArrowSize * 0.5f), Color.white);
            icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
            AddTouchPress(face, button, Flow.LocalInput.Touch);
        }

        /// <summary>Shows the arrows while the view follows another monster, and its name for a moment each time it changes.</summary>
        void UpdateWatchHud()
        {
            Spectating watch = View.Spectate;
            _watching = watch.Active;
            SetActive(_watchArrows, _watching);
            if (!_watching)
            {
                _watchNameUntil = 0f;
                _watchNameChanges = watch.Changes;
                SetActive(_watchName.gameObject, false);
                return;
            }

            if (watch.Changes != _watchNameChanges)
            {
                _watchNameChanges = watch.Changes;
                _watchNameUntil = Time.unscaledTime + WatchNameSeconds;
                _watchName.text = Flow.DisplayName(watch.Watched);
                _watchName.color = PlayerColor(watch.Watched);
            }

            SetActive(_watchName.gameObject, Time.unscaledTime < _watchNameUntil);
        }

        /// <summary>True while the view-stepping arrows are up. For tests.</summary>
        public bool WatchArrowsShown => _watchArrows != null && _watchArrows.activeInHierarchy;

        /// <summary>The name shown for the monster followed, or empty while none shows. For tests.</summary>
        public string WatchNameShown => _watchName != null && _watchName.gameObject.activeInHierarchy ? _watchName.text : string.Empty;

        /// <summary>The colour of the name shown. For tests.</summary>
        public Color WatchNameColour => _watchName != null ? _watchName.color : Color.clear;

        /// <summary>True while the crosshair is drawn. For tests.</summary>
        public bool CrosshairShown => _crosshair != null && _crosshair.gameObject.activeInHierarchy;
    }
}
