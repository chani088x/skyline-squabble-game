using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Lets every screen be worked without a mouse: the D-pad, the left stick or the arrow keys move a
    /// highlight between controls, A or Enter presses, B goes back and Start pauses. Moving the mouse
    /// puts the highlight away again, so mouse players never see it.
    /// </summary>
    public sealed partial class GameUI
    {
        const float SelectedScale = 1.06f;
        const float CrossPenalty = 2.5f;
        const float MinimumStep = 8f;
        const float OffLinePenalty = 100000f;
        const float RingPadding = 9f;
        const float RingMinimumHeight = 48f;
        const float RingThickness = 6f;
        const float TieBreakShare = 0.01f;

        static readonly Color SelectedTint = Color.white;

        GameObject _selected;
        bool _navigating;
        RectTransform _focusRing;
        readonly Vector3[] _ringCorners = new Vector3[4];

        /// <summary>The control the highlight is on, or null. For tests.</summary>
        public GameObject SelectedControl => _selected;

        /// <summary>True while the player is steering the highlight rather than the pointer.</summary>
        public bool Navigating => _navigating;

        /// <summary>The frame drawn round the highlighted control; hidden while nothing is highlighted.</summary>
        public RectTransform FocusRing => _focusRing;

        void BuildNavigation()
        {
            foreach (Selectable control in _root.GetComponentsInChildren<Selectable>(true))
            {
                // Neighbours are worked out for the highlighted control when it gets the highlight.
                control.navigation = new Navigation { mode = Navigation.Mode.Explicit };
                ColorBlock colors = control.colors;
                colors.selectedColor = SelectedTint;
                control.colors = colors;
                if (control is InputField field)
                {
                    // Passing over a text box with the pad must not start typing in it; A does that.
                    field.shouldActivateOnSelect = false;
                }
            }

            // The frame that marks the highlighted control. It is drawn last, over every screen.
            // One line in the highlight colour, like the border a pointed-at button lights.
            var ringObject = new GameObject("FocusRing", typeof(RectTransform), typeof(Image));
            ringObject.transform.SetParent(_root, false);
            _focusRing = ringObject.GetComponent<RectTransform>();
            _focusRing.anchorMin = _focusRing.anchorMax = _focusRing.pivot = new Vector2(0.5f, 0.5f);
            var ringImage = ringObject.GetComponent<Image>();
            ringImage.sprite = RingSprite();
            ringImage.type = Image.Type.Sliced;
            ringImage.color = BrightYellow;
            ringImage.raycastTarget = false;
            ringObject.SetActive(false);

            // Only the screen on top takes input, so the highlight cannot wander onto a screen underneath.
            // The screens are all built by now and never built again (a new language loads the scene again),
            // so the list and each screen's group are kept from here.
            _screens = new[] { _quitConfirm, _touchLayout, _settings, _customize, _soloSetup, _achievements, _credits, _trainingDone, _resultDetails, _result, _notice, _connecting, _waiting, _lobby, _rooms, _title, _menu };
            _screenGroups = new CanvasGroup[_screens.Length];
            for (int i = 0; i < _screens.Length; i++)
            {
                GameObject screen = _screens[i];
                if (screen == null)
                {
                    continue;
                }

                CanvasGroup group = screen.GetComponent<CanvasGroup>();
                _screenGroups[i] = group != null ? group : screen.AddComponent<CanvasGroup>();
            }
        }

        /// <summary>Screens that hold controls, the one drawn on top first; a screen this scene does not have is null.</summary>
        GameObject[] _screens;
        CanvasGroup[] _screenGroups;

        GameObject TopScreen()
        {
            foreach (GameObject screen in _screens)
            {
                if (screen != null && screen.activeInHierarchy)
                {
                    return screen;
                }
            }

            return null;
        }

        static string DefaultControl(GameObject screen)
        {
            switch (screen.name)
            {
                case "Menu": return "Btn_Play";
                case "Title": return "Btn_Start";
                case "Lobby": return "Btn_Ready";
                case "SoloSetup": return "Btn_SoloStart";
                case "QuitConfirm": return "Btn_QuitNo";
                case "TouchLayout": return "Btn_TouchLayoutDone";
                case "Settings": return "Btn_CloseSettings";
                case "Customize": return "Btn_CloseCustomize";
                case "Achievements": return "Btn_CloseAchievements";
                case "Profile": return "Btn_CloseProfile";
                case "Shop": return "Btn_CloseShop";
                case "BattlePass": return "Btn_CloseBattlePass";
                case "Credits": return "Btn_CloseCredits";
                case "TrainingDone": return "Btn_TrainingAgain";
                case "Result": return "Btn_ResultDetails";
                case "ResultDetails": return "Btn_Rematch";
                case "Notice": return "Btn_NoticeMenu";
                case "Connecting": return "Btn_CancelConnect";

                // The first room when there is one; with none listed the highlight falls to the cancel button.
                case "Rooms": return "Btn_Room0";
                default: return "Btn_CancelHost";
            }
        }

        void UpdateNavigation()
        {
            EventSystem events = EventSystem.current;
            if (events == null || Flow.LocalInput.IsRebinding)
            {
                return;
            }

            GameObject top = TopScreen();
            for (int i = 0; i < _screens.Length; i++)
            {
                if (_screens[i] != null)
                {
                    _screenGroups[i].interactable = _screens[i] == top;
                }
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            bool steering = (keyboard != null && (keyboard.upArrowKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame
                    || keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame || keyboard.tabKey.wasPressedThisFrame))
                || (pad != null && (pad.dpad.ReadValue().sqrMagnitude > 0.25f || pad.leftStick.ReadValue().sqrMagnitude > 0.36f || pad.buttonSouth.wasPressedThisFrame));
            bool pointing = mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.leftButton.wasPressedThisFrame);
            if (steering)
            {
                _navigating = true;
            }
            else if (pointing)
            {
                _navigating = false;
            }

            GameObject current = events.currentSelectedGameObject;
            bool typing = current != null && current.GetComponent<InputField>() != null && current.GetComponent<InputField>().isFocused;
            if (top == null || (!_navigating && !typing))
            {
                // With the pointer in use, nothing stays highlighted after a click.
                if (current != null && !typing)
                {
                    events.SetSelectedGameObject(null);
                }
            }
            else if (_navigating)
            {
                Selectable control = current != null ? current.GetComponent<Selectable>() : null;
                if (control == null || !control.IsInteractable() || !current.activeInHierarchy || !current.transform.IsChildOf(top.transform))
                {
                    events.SetSelectedGameObject(FindDefault(top));
                }
            }

            ShowSelection(events.currentSelectedGameObject);
            PlaceFocusRing();
            if (pad != null)
            {
                if (pad.startButton.wasPressedThisFrame && !RebindJustEnded && !Flow.CutscenePlaying)
                {
                    HandleEscape();
                }
                else if (pad.buttonEast.wasPressedThisFrame && top != null && (top != _menu || _menuPage != MenuPage.Home) && top != _title && top != _result && top != _trainingDone)
                {
                    HandleEscape();
                }
            }
        }

        /// <summary>Where the highlight starts when the screen's usual first control is not there to take it.</summary>
        static string SecondControl(GameObject screen)
        {
            // With no room listed, the way out.
            return screen.name == "Rooms" ? "Btn_CloseRooms" : null;
        }

        GameObject FindDefault(GameObject screen)
        {
            // While the next round of a set counts down, the result has no button (story 053); a pad press
            // meant for the fight must not land on anything.
            if (screen == _result && View.HasSnapshot && View.Latest.PhaseTimer > 0f && View.Latest.MatchPhase == MatchPhase.Finished)
            {
                return null;
            }

            Selectable fallback = null;
            Selectable second = null;
            string wanted = screen == _menu ? MenuDefaultControl() : DefaultControl(screen);
            string next = SecondControl(screen);
            foreach (Selectable control in screen.GetComponentsInChildren<Selectable>(false))
            {
                if (!control.IsInteractable())
                {
                    continue;
                }

                if (control.name == wanted)
                {
                    return control.gameObject;
                }

                if (control.name == next)
                {
                    second = control;
                }

                if (fallback == null && control is Button)
                {
                    fallback = control;
                }
            }

            if (second != null)
            {
                return second.gameObject;
            }

            return fallback != null ? fallback.gameObject : null;
        }

        /// <summary>The highlighted control is drawn a little larger, and moving the highlight makes the hover sound.</summary>
        void ShowSelection(GameObject selected)
        {
            if (selected == _selected)
            {
                return;
            }

            if (_selected != null)
            {
                SetFocused(_selected, false);
            }

            _selected = selected;
            if (_selected != null)
            {
                LinkNeighbours(_selected.GetComponent<Selectable>());
                SetFocused(_selected, true);
                Audio.Play(AudioDirector.Cue.UiHover, 0.5f);
            }
        }

        /// <summary>A sign leans out to meet the highlight; anything else is simply drawn larger.</summary>
        static void SetFocused(GameObject control, bool focused)
        {
            var motion = control.GetComponent<SignMotion>();
            if (motion != null)
            {
                motion.Focused = focused;
            }
            else
            {
                float scale = focused ? SelectedScale : 1f;
                control.transform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        /// <summary>Keeps the frame round the highlighted control, which may be moving or changing size.</summary>
        void PlaceFocusRing()
        {
            // A button that lights its own border is marked already; a second ring round it was the
            // extra lines the player saw.
            SignMotion motion = _selected != null ? _selected.GetComponent<SignMotion>() : null;
            bool shown = _selected != null && _selected.activeInHierarchy && (motion == null || motion.SwapFrame == null);
            if (_focusRing.gameObject.activeSelf != shown)
            {
                _focusRing.gameObject.SetActive(shown);
            }

            if (!shown)
            {
                return;
            }

            Vector3[] corners = _ringCorners;
            ((RectTransform)_selected.transform).GetWorldCorners(corners);
            Vector3 low = _root.InverseTransformPoint(corners[0]);
            Vector3 high = _root.InverseTransformPoint(corners[2]);
            _focusRing.SetAsLastSibling();
            _focusRing.localPosition = (low + high) * 0.5f;
            _focusRing.sizeDelta = new Vector2(
                high.x - low.x + (RingPadding * 2f),
                Mathf.Max(high.y - low.y + (RingPadding * 2f), RingMinimumHeight));
        }

        static Sprite _ringSprite;

        static Sprite RingSprite()
        {
            if (_ringSprite == null)
            {
                _ringSprite = CreateRingSprite();
            }

            return _ringSprite;
        }

        /// <summary>A hollow rounded frame, cut into nine so it can be stretched round any control.</summary>
        static Sprite CreateRingSprite()
        {
            const int size = 64;
            const float radius = 26f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Distance to the edge of the rounded box: negative inside, positive outside.
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float edge = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float alpha = Mathf.Clamp01(0.5f - edge) * Mathf.Clamp01(edge + RingThickness + 0.5f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            float border = radius + 2f;
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        /// <summary>
        /// Decides where the highlight goes from a control in each direction: to the nearest row or
        /// column first, and within it to the control most in line. Unity's automatic choice prefers a
        /// far control that is exactly in line over a near one that is slightly offset, which skips rows.
        /// </summary>
        void LinkNeighbours(Selectable control)
        {
            GameObject top = TopScreen();
            if (control == null || top == null)
            {
                return;
            }

            Selectable[] others = top.GetComponentsInChildren<Selectable>(false);
            bool slider = control is Slider;
            control.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = Neighbour(control, others, Vector2.up),
                selectOnDown = Neighbour(control, others, Vector2.down),
                // A slider keeps left and right for changing its value.
                selectOnLeft = slider ? null : Neighbour(control, others, Vector2.left),
                selectOnRight = slider ? null : Neighbour(control, others, Vector2.right)
            };
        }

        static Selectable Neighbour(Selectable from, Selectable[] others, Vector2 direction)
        {
            Rect own = WorldRect(from);
            Selectable best = null;
            float bestScore = float.MaxValue;
            foreach (Selectable other in others)
            {
                if (other == from || !other.IsInteractable())
                {
                    continue;
                }

                Rect rect = WorldRect(other);
                Vector2 offset = rect.center - own.center;
                float along = Vector2.Dot(offset, direction);
                if (along < MinimumStep)
                {
                    continue;
                }

                // Controls that overlap side by side count as being in line.
                bool vertical = Mathf.Abs(direction.y) > 0.5f;
                float gap = vertical
                    ? Mathf.Max(0f, Mathf.Max(rect.xMin - own.xMax, own.xMin - rect.xMax))
                    : Mathf.Max(0f, Mathf.Max(rect.yMin - own.yMax, own.yMin - rect.yMax));
                if (gap > along)
                {
                    // More to the side than ahead: that is a different direction.
                    continue;
                }

                // A control in the same row or column always beats one that is only nearby. Between two
                // the same distance ahead (a line of a sign and the plate at its end), the one more nearly
                // straight ahead wins; left to a tie, the float noise of a sign still settling from its
                // lean decided it, and the highlight went to either by turns.
                float across = Mathf.Abs(Vector2.Dot(offset, new Vector2(direction.y, -direction.x)));
                float score = along + (gap * CrossPenalty) + (gap > 0f ? OffLinePenalty : 0f) + (across * TieBreakShare);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = other;
                }
            }

            return best;
        }

        static Rect WorldRect(Selectable control)
        {
            var corners = new Vector3[4];
            ((RectTransform)control.transform).GetWorldCorners(corners);
            return new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        }
    }
}
