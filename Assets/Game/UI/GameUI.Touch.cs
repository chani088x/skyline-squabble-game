using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The on-screen controller for a device with no keys: a stick under the left thumb, the actions
    /// in an arc under the right, and the rest of the screen to drag the view with. It is drawn part
    /// see-through so the city shows behind it. It only writes what the thumbs do to the player's
    /// input; what a press means is decided there, exactly as for a key.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>How solid the controller is drawn: 1 would hide the city behind it.</summary>
        public const float TouchOpacity = 0.7f;

        /// <summary>The launch argument that turns the controller on where there is a keyboard too.</summary>
        public const string TouchArgument = "--touch";

        const float TouchStickRadius = 120f;
        const float TouchStickZone = HudBottomRow.StickZone;

        static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        static readonly Vector2 BottomRight = new Vector2(1f, 0f);
        static readonly Vector2 TopRight = new Vector2(1f, 1f);
        static readonly Vector2 TopLeft = new Vector2(0f, 1f);

        // Where the stick and the action buttons stand is the player's to change: see TouchLayout.
        static readonly Vector2 TouchStickRest = new Vector2(-24f, -24f);
        static readonly Vector2 TouchPauseAt = new Vector2(-88f, -80f);
        static readonly Vector2 TouchRespawnAt = new Vector2(-88f, -215f);

        static readonly Vector2 TouchInventoryAt = new Vector2(0f, 110f);

        RectTransform _touchRoot;
        RectTransform _touchStickZone;
        TouchStickWidget _touchStick;
        Rect _touchSafeArea;
        Text _touchActionLabel;
        GameObject _touchCancel;
        GameObject _touchSnack;
        GameObject _touchSlap;
        Image _touchDashRing;

        bool? _touchActive;
        static bool? _touchDevice;

        /// <summary>
        /// True where the game is played by touch: on a phone, or wherever it is started with
        /// <see cref="TouchArgument"/>. For what outlives the scenes and has no UI to ask, such as the cursor
        /// (story 129).
        /// </summary>
        public static bool TouchDevice => _touchDevice ??= Application.isMobilePlatform || HasLaunchArgument(TouchArgument);

        /// <summary>
        /// True when the game is played on the on-screen controller: on a phone, or wherever it is
        /// started with <see cref="TouchArgument"/>. Decided the first time it is asked, so the screens
        /// built before the controller itself can ask too.
        /// </summary>
        public bool TouchActive => _touchActive ??= TouchDevice;

        static bool HasLaunchArgument(string name)
        {
            foreach (string argument in System.Environment.GetCommandLineArgs())
            {
                if (argument == name)
                {
                    return true;
                }
            }

            return false;
        }

        void BuildTouch()
        {
            Flow.LocalInput.TouchMode = TouchActive;
            if (!TouchActive)
            {
                return;
            }

            TouchPadState pad = Flow.LocalInput.Touch;
            var rootObject = new GameObject("Touch", typeof(RectTransform), typeof(CanvasGroup));
            rootObject.transform.SetParent(_hud.transform, false);
            _touchRoot = (RectTransform)rootObject.transform;
            _touchRoot.anchorMin = Vector2.zero;
            _touchRoot.anchorMax = Vector2.one;
            _touchRoot.offsetMin = Vector2.zero;
            _touchRoot.offsetMax = Vector2.zero;
            rootObject.GetComponent<CanvasGroup>().alpha = TouchOpacity;

            // Under everything else: whatever no button covers turns the view.
            Image look = CreateTouchZone("Touch_Look", Center, Vector2.zero, Vector2.zero);
            look.rectTransform.anchorMin = Vector2.zero;
            look.rectTransform.anchorMax = Vector2.one;
            look.rectTransform.offsetMin = Vector2.zero;
            look.rectTransform.offsetMax = Vector2.zero;
            look.gameObject.AddComponent<TouchLookWidget>().Pad = pad;

            Image zone = CreateTouchZone("Touch_StickZone", BottomLeft, new Vector2(TouchStickZone * 0.5f, TouchStickZone * 0.5f), new Vector2(TouchStickZone, TouchStickZone));
            float baseSize = TouchLayout.DiameterOf(TouchPart.Stick);
            Vector2 home = TouchStickRest;
            Image stickBase = CreateIcon(zone.transform, "Touch_StickBase", _circle, Center, home, new Vector2(baseSize, baseSize), new Color(StickerCream.r, StickerCream.g, StickerCream.b, 0.45f));
            CreateIcon(stickBase.transform, "Rim", TouchRimSprite(), Center, Vector2.zero, new Vector2(baseSize, baseSize), StickerInk);
            Image knob = CreateIcon(zone.transform, "Touch_StickKnob", _circle, Center, home, new Vector2(130f, 130f), StickerCream);
            CreateIcon(knob.transform, "Ring", TouchRimSprite(), Center, Vector2.zero, new Vector2(130f, 130f), StickerInk);
            AddDrop(knob);
            TouchStickWidget stick = zone.gameObject.AddComponent<TouchStickWidget>();
            stick.Pad = pad;
            stick.Base = stickBase.rectTransform;
            stick.Knob = knob.rectTransform;
            stick.Radius = TouchStickRadius;
            _touchStickZone = zone.rectTransform;
            _touchStick = stick;

            Image action = CreateTouchButton("Touch_Action", TouchButton.Action, TouchPart.Action, Strings.TouchGrab, UiPink, pad);
            _touchActionLabel = action.GetComponentInChildren<Text>();
            CreateTouchButton("Touch_Jump", TouchButton.Jump, TouchPart.Jump, Strings.KeyJump, StickerCream, pad);
            Image dash = CreateTouchButton("Touch_Dash", TouchButton.Dash, TouchPart.Dash, Strings.KeyDash, StickerCream, pad);

            // The dash plate of the keyboard HUD would lie under the stick; here the button's own rim shows the charge.
            _touchDashRing = dash.transform.Find("Rim").GetComponent<Image>();
            _touchDashRing.type = Image.Type.Filled;
            _touchDashRing.fillMethod = Image.FillMethod.Radial360;
            _touchDashRing.fillOrigin = (int)Image.Origin360.Top;
            _touchDashRing.fillClockwise = true;
            _dashPlate.gameObject.SetActive(false);
            _dashLabel.gameObject.SetActive(false);
            _dashFill.transform.parent.parent.gameObject.SetActive(false);

            _touchCancel = CreateTouchButton("Touch_Cancel", TouchButton.CancelGrab, TouchPart.Drop, Strings.TouchDrop, StickerCream, pad).gameObject;
            _touchCancel.SetActive(false);

            // The slap has its own button (story 097).
            _touchSlap = CreateTouchButton("Touch_Slap", TouchButton.Slap, TouchPart.Slap, Strings.TouchSlap, StickerCream, pad).gameObject;

            // There is no Esc key to stop the game with.
            CreateDiscButton(_touchRoot, "Touch_Pause", "icon-pause", TopRight, TouchPauseAt, 105f, OpenSettings, out Image _);

            // Eating is offered in a match too (story 075), while the pouch holds a snack.
            _touchSnack = CreateTouchButton("Touch_Snack", TouchButton.UseItem, TouchPart.Snack, Strings.TouchSnack, StickerCream, pad).gameObject;
            if (Training != null)
            {
                Image respawn = CreateTouchFace(_touchRoot, "Touch_Respawn", Strings.TouchRespawn, TopRight, TouchRespawnAt, 112f, StickerCream, "icon-home");
                _touchRespawn = respawn.gameObject;
                AddTouchPress(respawn, TouchButton.Respawn, pad);

                // What is carried moves out from under the action buttons to the middle of the bottom edge.
                var inventory = (RectTransform)_inventory.transform;
                Place(inventory, new Vector2(0.5f, 0f), TouchInventoryAt, inventory.sizeDelta);
            }

            BuildTouchLayout();
        }

        /// <summary>An unseen area that takes touches.</summary>
        Image CreateTouchZone(string objectName, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image zone = CreateBlock(_touchRoot, objectName, anchor, position, size, Color.clear);
            zone.raycastTarget = true;
            return zone;
        }

        /// <summary>One of the buttons the player can move: it stands where the layout puts it. Returns its face.</summary>
        Image CreateTouchButton(string objectName, TouchButton button, TouchPart part, string label, Color face, TouchPadState pad)
        {
            Image image = CreateTouchFace(_touchRoot, objectName, label, BottomRight, TouchLayout.DefaultOf(part), TouchLayout.DiameterOf(part), face, TouchIconOf(part), part == TouchPart.Dash);
            AddTouchPress(image, button, pad);
            _touchParts[(int)part] = image.rectTransform;
            return image;
        }

        /// <summary>The kit's picture on a part of the controller.</summary>
        static string TouchIconOf(TouchPart part)
        {
            switch (part)
            {
                case TouchPart.Action: return "icon-grab";
                case TouchPart.Jump: return "icon-jump";
                case TouchPart.Dash: return "icon-dash";
                case TouchPart.Drop: return "icon-close";
                case TouchPart.Snack: return "icon-snack";
                case TouchPart.Slap: return "icon-wave";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// A round pad of the face colour given (pink for the one main action, cream for the rest), in the
        /// navy ring, with a thin shadow, the kit's picture and a small sticker word.
        /// With <paramref name="charge"/> a yellow ring round it shows a cooldown. It does nothing until something is put on it.
        /// </summary>
        Image CreateTouchFace(Transform parent, string objectName, string label, Vector2 anchor, Vector2 position, float diameter, Color face, string icon = "", bool charge = false)
        {
            Image image = CreateIcon(parent, objectName, _circle, anchor, position, new Vector2(diameter, diameter), face);
            image.raycastTarget = true;
            AddDrop(image);
            CreateIcon(image.transform, "Ring", TouchRimSprite(), Center, Vector2.zero, new Vector2(diameter, diameter), StickerInk);
            if (charge)
            {
                float outer = diameter * TouchLayout.ChargeRimScale;
                CreateIcon(image.transform, "Track", TouchRimSprite(), Center, Vector2.zero, new Vector2(outer, outer), new Color(StickerInk.r, StickerInk.g, StickerInk.b, 0.35f));
                CreateIcon(image.transform, "Rim", TouchRimSprite(), Center, Vector2.zero, new Vector2(outer, outer), CharacterTheme.RingYellow);
            }

            bool picture = icon.Length > 0;
            if (picture)
            {
                float iconSize = diameter * 0.45f;
                CreateIcon(image.transform, "Icon", UiArt.Get(icon), Center, new Vector2(0f, diameter * 0.11f), new Vector2(iconSize, iconSize), Color.white);
            }

            int size = diameter >= 200f ? 42 : diameter >= 140f ? 33 : 27;
            Text text = CreateStickerText(image.transform, label, size, Center, new Vector2(0f, picture ? -diameter * 0.25f : 0f), new Vector2(diameter * 0.84f, size * 1.5f));
            FitToBox(text, 16);
            return image;
        }

        static void AddTouchPress(Image face, TouchButton button, TouchPadState pad)
        {
            TouchButtonWidget widget = face.gameObject.AddComponent<TouchButtonWidget>();
            widget.Pad = pad;
            widget.Button = button;
        }

        Sprite _touchRim;

        /// <summary>The thin ring round every part of the controller.</summary>
        Sprite TouchRimSprite()
        {
            if (_touchRim == null)
            {
                _touchRim = CreateDiscSprite(256, 0.9f);
            }

            return _touchRim;
        }

        void UpdateTouch(in Snapshot snapshot)
        {
            if (!TouchActive)
            {
                return;
            }

            // Watching another monster (story 114), only the arrows and the view's own drag are left.
            SetActive(_touchStickZone.gameObject, !_watching);
            SetActive(_touchParts[(int)TouchPart.Action].gameObject, !_watching);
            SetActive(_touchParts[(int)TouchPart.Jump].gameObject, !_watching);
            SetActive(_touchParts[(int)TouchPart.Dash].gameObject, !_watching);
            if (_watching)
            {
                SetActive(_touchSnack, false);
                SetActive(_touchCancel, false);
                SetActive(_touchSlap, false);
                return;
            }

            MonsterSnapshot me = snapshot.Monster(View.LocalSlot);
            if (_touchSnack != null)
            {
                SetActive(_touchSnack, Training != null || me.Pouch != MonsterState.NoItem);
            }

            // Letting go is offered only while there is something in hand: a building, a tank or a weapon.
            bool inHand = me.Held != MonsterState.NoBuilding || me.Grabbing != MonsterState.NoBuilding
                || me.HeldTank != MonsterState.NoTank || me.Weapon != MonsterState.NoItem;
            SetActive(_touchCancel, inHand);

            // The slap button only while the hand is free, when a slap can be had (story 097).
            SetActive(_touchSlap, !inHand && me.GrabTank == MonsterState.NoTank);
            _touchActionLabel.text = BoardOffered ? Strings.TouchBoard
                : Offered == OfferedAction.Throw ? Strings.TouchThrow
                : Offered == OfferedAction.Shoot ? Strings.TouchShoot
                : Offered == OfferedAction.Swing ? Strings.TouchSwing
                : Strings.TouchGrab;

            GameConfig config = Flow.Config;
            float dashReady = config.DashCooldownSeconds > 0f ? 1f - Mathf.Clamp01(me.DashCooldown / config.DashCooldownSeconds) : 1f;
            _touchDashRing.fillAmount = dashReady;
            _touchDashRing.color = CharacterTheme.RingYellow;
        }

        /// <summary>
        /// Keeps the controller clear of a camera notch and rounded corners, and its parts wholly on
        /// the screen it now has. Every frame, on the menu too: the window for moving the parts can
        /// be opened from there.
        /// </summary>
        void UpdateTouchFit()
        {
            if (!TouchActive || Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            Rect safe = Screen.safeArea;
            if (safe != _touchSafeArea)
            {
                _touchSafeArea = safe;
                var low = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
                var high = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
                _touchRoot.anchorMin = low;
                _touchRoot.anchorMax = high;
                _touchLayoutArea.anchorMin = low;
                _touchLayoutArea.anchorMax = high;
            }

            if (TouchAreaSize() != _touchPlacedFor)
            {
                PlaceTouchParts();
            }
        }
    }
}
