using System;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.Input
{
    /// <summary>The functions a player can assign to a key.</summary>
    public enum RebindSlot
    {
        Forward = 0,
        Back = 1,
        Left = 2,
        Right = 3,
        Action = 4,
        Dash = 5,
        CancelGrab = 6,
        Jump = 7,

        /// <summary>Eat the snack in the pouch (story 075; the training ground's snacks too).</summary>
        Eat = 8,

        /// <summary>Slap, on its own key (story 097).</summary>
        Slap = 9
    }

    /// <summary>
    /// Reads this machine's devices for third-person play: mouse orbit, view-relative movement, an aim
    /// point found by a ray through the crosshair, zoom, a gentle aim assist on touch and the gamepad
    /// (story 072, which took lock-on away), and player-defined key bindings.
    /// </summary>
    public sealed class LocalPlayerInput : MonoBehaviour
    {
        public const float MinPitch = -38f;
        public const float MaxPitch = 22f;
        public const int SlotCount = 10;

        /// <summary>The functions saved before story 075's format, which had no mark: the ninth then was lock-on's.</summary>
        const int UnmarkedSlotCount = 8;

        /// <summary>Marks a saved text of story 075's format, whose ninth path is eating's.</summary>
        const string SavedFormatMark = "v2";

        const float LockSettleSeconds = 0.12f;
        const string SavedPathSeparator = "|";

        public float MouseSensitivity = 0.14f;
        public float StickDegreesPerSecond = 170f;

        [Tooltip("How long the view still counts as turning after the mouse, a finger or the stick last turned it: a mouse reports nothing between two of its reports (story 125, the tutorial's card).")]
        public float TurnShownSeconds = 0.2f;

        /// <summary>A turn smaller than this, in degrees squared, is no turn.</summary>
        const float TurnSeen = 0.0001f;

        /// <summary>The on-screen stick and the gamepad's count as pushed past this, squared.</summary>
        const float TouchMoveSeen = 0.0001f;
        const float StickMoveSeen = 0.04f;

        /// <summary>How strongly the view helps the aim on touch and the gamepad (story 072); none when unset.</summary>
        public AimAssistSettings Assist;

        /// <summary>The opponents the aim assist may help with this frame, written by the view before it samples.</summary>
        public readonly List<AimTarget> AimTargets = new List<AimTarget>(4);

        /// <summary>Zoom steps per second while a gamepad zoom button is held.</summary>
        public float PadZoomStepsPerSecond = 5f;

        InputActionMap _map;
        InputAction _move;
        InputAction _action;
        InputAction _slap;
        InputAction _dash;
        InputAction _cancel;
        InputAction _jump;
        InputAction _zoom;
        InputAction _zoomPad;
        InputAction _useItem;
        InputAction _board;
        InputAction _respawn;
        bool _respawnPressed;
        InputAction _look;
        InputAction _lookStick;
        InputAction _watchPrevious;
        InputAction _watchNext;
        int _watchStep;
        InputActionRebindingExtensions.RebindingOperation _rebind;
        float _ignoreMouseUntil;
        float _lastTurnAt = float.NegativeInfinity;

        // The keys that stand behind a function, kept until its key or the devices change (story 125).
        readonly List<InputControl>[] _heldControls = new List<InputControl>[SlotCount];
        readonly string[] _heldPaths = new string[SlotCount];
        readonly int[] _heldDevices = new int[SlotCount];
        int _deviceChanges = 1;
        float _zoomSteps;
        int _followSlot = -1;
        float _followBearing;

        /// <summary>View heading in degrees; 0 faces world +Z.</summary>
        public float Yaw { get; private set; }

        /// <summary>View elevation in degrees; positive looks up.</summary>
        public float Pitch { get; private set; }

        /// <summary>Where the crosshair currently points on the ground plane.</summary>
        public Vector2 LastAim { get; private set; }

        /// <summary>How high the last aim point was, in metres (story 112; 0 on the ground).</summary>
        public float LastAimHeight { get; private set; }

        /// <summary>When true the player cannot act or look, for example while settings are open.</summary>
        public bool Suspended
        {
            get => _suspended;
            set
            {
                _suspended = value;

                // Whatever the thumbs were doing when play stopped or started again is not carried across.
                Touch.Clear();
            }
        }

        bool _suspended;

        /// <summary>When true, moving the mouse up looks down.</summary>
        public bool InvertLook { get; set; }

        /// <summary>True when the player's last input came from a gamepad, so prompts name its buttons.</summary>
        public bool UsingGamepad { get; private set; }

        /// <summary>The on-screen controller. Its widgets write here; it is read with the keys and the pad.</summary>
        public TouchPadState Touch { get; } = new TouchPadState();

        /// <summary>
        /// True when the game is played on the on-screen controller. The pointer then presses buttons
        /// on the screen, so it neither turns the view nor acts by itself.
        /// </summary>
        public bool TouchMode { get; set; }

        /// <summary>How far a drag the height of the screen turns the view, at the default sensitivity.</summary>
        public float TouchDegreesPerScreenHeight = 150f;

        static readonly List<RaycastResult> PointerHits = new List<RaycastResult>();
        bool _orbitDragging;

        /// <summary>
        /// How far the player turns the winner view this frame, in degrees: x turns it right, y up, the
        /// way the view turns during play. A drag on the picture turns it (one that starts on a button
        /// presses the button instead), and so does the right stick. Call every frame the winner is
        /// shown; pass false otherwise, so a press from play never carries over into a drag.
        /// </summary>
        public Vector2 ReadOrbit(bool shown)
        {
            if (!shown || Suspended || _rebind != null)
            {
                _orbitDragging = false;
                return Vector2.zero;
            }

            Vector2 turn = Vector2.zero;
            Pointer pointer = Pointer.current;
            if (pointer != null)
            {
                if (pointer.press.wasPressedThisFrame)
                {
                    _orbitDragging = !PressesControl(pointer.position.ReadValue());
                }
                else if (!pointer.press.isPressed)
                {
                    _orbitDragging = false;
                }

                if (_orbitDragging && Screen.height > 0)
                {
                    turn = OrbitTurn(pointer.delta.ReadValue(), Screen.height, TouchDegreesPerScreenHeight * MouseSensitivity / GameSettings.DefaultSensitivity, InvertLook);
                }
            }

            Vector2 stick = _lookStick.ReadValue<Vector2>();
            if (stick.sqrMagnitude >= 0.04f)
            {
                turn += stick * (StickDegreesPerSecond * Time.unscaledDeltaTime);
            }

            return turn;
        }

        /// <summary>The turn, in degrees, for a drag of so many pixels: a drag the height of the screen turns it by degreesPerScreenHeight.</summary>
        public static Vector2 OrbitTurn(Vector2 dragPixels, float screenHeight, float degreesPerScreenHeight, bool invert)
        {
            if (screenHeight <= 0f)
            {
                return Vector2.zero;
            }

            Vector2 turn = dragPixels * (degreesPerScreenHeight / screenHeight);
            turn.y *= invert ? -1f : 1f;
            return turn;
        }

        /// <summary>True when a press at this point lands on something to press or slide, such as a button.</summary>
        static bool PressesControl(Vector2 screenPoint)
        {
            EventSystem events = EventSystem.current;
            if (events == null)
            {
                return false;
            }

            PointerHits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = screenPoint }, PointerHits);
            foreach (RaycastResult hit in PointerHits)
            {
                Selectable control = hit.gameObject.GetComponentInParent<Selectable>();
                if (control != null && control.IsInteractable())
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The control to show in an on-screen prompt: the gamepad's when one is in use, else the key.</summary>
        public string PromptLabel(RebindSlot slot)
        {
            if (TouchMode)
            {
                switch (slot)
                {
                    case RebindSlot.Action: return Strings.TouchGrab;
                    case RebindSlot.Slap: return Strings.TouchSlap;
                    case RebindSlot.Jump: return Strings.KeyJump;
                    case RebindSlot.Dash: return Strings.KeyDash;
                    case RebindSlot.CancelGrab: return Strings.TouchDrop;
                    case RebindSlot.Eat: return Strings.TouchSnack;
                    default: return Strings.PadMove;
                }
            }

            if (!UsingGamepad)
            {
                return KeyLabel(slot);
            }

            switch (slot)
            {
                case RebindSlot.Action: return Strings.PadAction;
                case RebindSlot.Slap: return Strings.PadSlap;
                case RebindSlot.Jump: return Strings.PadJump;
                case RebindSlot.Dash: return Strings.PadDash;
                case RebindSlot.CancelGrab: return Strings.PadCancel;
                case RebindSlot.Eat: return Strings.PadUseItem;
                default: return Strings.PadMove;
            }
        }

        /// <summary>The control that eats a snack, and the one that returns to the checkpoint.</summary>
        public string UseItemLabel => TouchMode ? Strings.TouchSnack : UsingGamepad ? Strings.PadUseItem : "E";
        public string RespawnLabel => TouchMode ? Strings.TouchRespawn : UsingGamepad ? Strings.PadRespawn : "R";

        void Update()
        {
            Gamepad pad = Gamepad.current;
            if (pad != null && pad.wasUpdatedThisFrame && PadInUse(pad))
            {
                UsingGamepad = true;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool keys = keyboard != null && keyboard.anyKey.wasPressedThisFrame;
            bool pointer = mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 9f);
            if (keys || pointer)
            {
                UsingGamepad = false;
            }
        }

        static bool PadInUse(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.16f || pad.rightStick.ReadValue().sqrMagnitude > 0.16f || pad.dpad.ReadValue().sqrMagnitude > 0.16f)
            {
                return true;
            }

            return pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed
                || pad.rightTrigger.isPressed || pad.leftTrigger.isPressed || pad.startButton.isPressed || pad.selectButton.isPressed
                || pad.leftShoulder.isPressed || pad.rightShoulder.isPressed;
        }

        /// <summary>True on a frame the crosshair was within the aim assist's zone round an opponent.</summary>
        public bool AimAssisted { get; private set; }

        /// <summary>What turned the view last: the mouse, a finger or the gamepad, for the aim assist's strength.</summary>
        public LookDevice LookDevice => TouchMode ? LookDevice.Touch : UsingGamepad ? LookDevice.Pad : LookDevice.Mouse;

        /// <summary>True while waiting for the player to press a new key.</summary>
        public bool IsRebinding => _rebind != null;

        /// <summary>True while the player turns the view, and for a moment after (story 125: the tutorial's card lights the look control).</summary>
        public bool Turning => !Suspended && Time.unscaledTime - _lastTurnAt <= TurnShownSeconds;

        /// <summary>True while the move stick is pushed: the one on the screen, or the gamepad's while the gamepad is in use (story 125).</summary>
        public bool StickPushed => !Suspended
            && (TouchMode ? Touch.Move.sqrMagnitude > TouchMoveSeen : UsingGamepad && _move.ReadValue<Vector2>().sqrMagnitude > StickMoveSeen);

        /// <summary>
        /// True while the control for a function is held, on the device the player is using (story 125: the tutorial's
        /// card lights a key while it is down). On the keyboard each key is read by itself, so of the four move keys
        /// only the ones held are lit; on the screen and the gamepad the four are the one stick.
        /// </summary>
        public bool Holding(RebindSlot slot)
        {
            if (Suspended || _rebind != null)
            {
                return false;
            }

            bool moves = slot <= RebindSlot.Right;
            if (TouchMode)
            {
                return moves ? StickPushed : Touch.IsHeld(TouchButtonOf(slot));
            }

            if (UsingGamepad)
            {
                return moves ? StickPushed : Resolve(slot).Action.IsPressed();
            }

            return KeyHeld(slot);
        }

        void Awake()
        {
            _map = new InputActionMap("Player");
            _move = _map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddBinding("<Gamepad>/leftStick");

            _action = _map.AddAction("Action", InputActionType.Button, "<Mouse>/leftButton", expectedControlLayout: "Button");
            _action.AddBinding("<Gamepad>/rightTrigger");

            // The slap has its own key (story 097): the right mouse button, the pad's right shoulder.
            _slap = _map.AddAction("Slap", InputActionType.Button, "<Mouse>/rightButton", expectedControlLayout: "Button");
            _slap.AddBinding("<Gamepad>/rightShoulder");

            _dash = _map.AddAction("Dash", InputActionType.Button, "<Keyboard>/leftShift", expectedControlLayout: "Button");
            _dash.AddBinding("<Gamepad>/buttonWest");

            _jump = _map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space", expectedControlLayout: "Button");
            _jump.AddBinding("<Gamepad>/buttonSouth");

            _zoom = _map.AddAction("Zoom", InputActionType.PassThrough, "<Mouse>/scroll/y", expectedControlLayout: "Axis");
            _zoomPad = _map.AddAction("ZoomPad", InputActionType.Value, "<Gamepad>/dpad/y", expectedControlLayout: "Axis");

            // Eat a snack (from the pouch in a match, story 075); go back to the last checkpoint (training ground).
            _useItem = _map.AddAction("UseItem", InputActionType.Button, "<Keyboard>/e", expectedControlLayout: "Button");
            _useItem.AddBinding("<Gamepad>/dpad/left");
            // Get on the Ferris wheel with a ticket (story 089): F, the pad's top face button. Not reassignable yet.
            _board = _map.AddAction("Board", InputActionType.Button, "<Keyboard>/f", expectedControlLayout: "Button");
            _board.AddBinding("<Gamepad>/buttonNorth");
            _respawn = _map.AddAction("Respawn", InputActionType.Button, "<Keyboard>/r", expectedControlLayout: "Button");
            _respawn.AddBinding("<Gamepad>/select");

            _cancel = _map.AddAction("CancelGrab", InputActionType.Button, "<Keyboard>/q", expectedControlLayout: "Button");
            _cancel.AddBinding("<Gamepad>/buttonEast");

            // Down in a game of three or four, the view steps through the monsters still standing (story 114): the mouse's
            // left and right buttons, the pad's shoulders. Fixed, like the board key.
            _watchPrevious = _map.AddAction("WatchPrevious", InputActionType.Button, "<Mouse>/leftButton", expectedControlLayout: "Button");
            _watchPrevious.AddBinding("<Gamepad>/leftShoulder");
            _watchNext = _map.AddAction("WatchNext", InputActionType.Button, "<Mouse>/rightButton", expectedControlLayout: "Button");
            _watchNext.AddBinding("<Gamepad>/rightShoulder");

            _look = _map.AddAction("Look", InputActionType.PassThrough, "<Mouse>/delta", expectedControlLayout: "Vector2");
            _lookStick = _map.AddAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", expectedControlLayout: "Vector2");
        }

        void OnEnable()
        {
            _map.Enable();
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        void OnDisable()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            _map.Disable();
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            // The keys kept for Holding are found again: a keyboard may have come or gone.
            _deviceChanges++;
        }

        void OnDestroy()
        {
            _rebind?.Dispose();
            _map.Dispose();
        }

        /// <summary>Points the view in a new direction, level with the horizon.</summary>
        public void ResetLook(float yaw)
        {
            ResetLook(yaw, 0f);
        }

        /// <summary>Points the view, looking up (positive) or down (negative) by the pitch given.</summary>
        public void ResetLook(float yaw, float pitch)
        {
            Yaw = yaw;
            Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            _followSlot = -1;
        }

        /// <summary>True once for each press of the return-to-checkpoint key.</summary>
        public bool ConsumeRespawn()
        {
            bool pressed = _respawnPressed;
            _respawnPressed = false;
            return pressed;
        }

        /// <summary>
        /// True while the local monster is down and the view follows another (story 114): the presses then step the view
        /// on, and the monster is sent no presses.
        /// </summary>
        public bool Spectating { get; set; }

        /// <summary>The steps through the standing monsters asked for since the last call: positive on, negative back.</summary>
        public int ConsumeWatchStep()
        {
            int step = _watchStep;
            _watchStep = 0;
            return step;
        }

        /// <summary>Zoom requested since the last call, in steps; positive zooms in.</summary>
        public float ConsumeZoom()
        {
            float steps = _zoomSteps;
            _zoomSteps = 0f;
            return steps;
        }

        /// <summary>Ignores the mouse briefly, because locking the cursor moves it and reports that as motion.</summary>
        public void IgnoreMouseWhileCursorLocks()
        {
            _ignoreMouseUntil = Time.unscaledTime + LockSettleSeconds;
        }

        /// <summary>True while the mouse does not turn the view because the cursor has just been locked.</summary>
        public bool IgnoringMouse => Time.unscaledTime < _ignoreMouseUntil;

        /// <summary>The input path currently assigned to a function.</summary>
        public string PathOf(RebindSlot slot)
        {
            (InputAction action, int index) = Resolve(slot);
            return action.bindings[index].effectivePath;
        }

        /// <summary>
        /// A short name for the key assigned to a function. The prompts ask every frame and naming a key makes a
        /// new string, so a name is kept until the key (its path) or the language changes.
        /// </summary>
        public string KeyLabel(RebindSlot slot)
        {
            int index = (int)slot;
            string path = PathOf(slot);
            if (_keyLabelLanguage != Strings.Language)
            {
                _keyLabelLanguage = Strings.Language;
                Array.Clear(_keyLabelPaths, 0, _keyLabelPaths.Length);
            }

            if (_keyLabelPaths[index] == null || path != _keyLabelPaths[index])
            {
                _keyLabelPaths[index] = path;
                _keyLabels[index] = NameKey(path);
            }

            return _keyLabels[index];
        }

        readonly string[] _keyLabelPaths = new string[SlotCount];
        readonly string[] _keyLabels = new string[SlotCount];
        GameLanguage _keyLabelLanguage;

        static string NameKey(string path)
        {
            if (path.EndsWith("/leftButton", StringComparison.OrdinalIgnoreCase))
            {
                return Strings.MouseLeft;
            }

            if (path.EndsWith("/rightButton", StringComparison.OrdinalIgnoreCase))
            {
                return Strings.MouseRight;
            }

            if (path.EndsWith("/middleButton", StringComparison.OrdinalIgnoreCase))
            {
                return Strings.MouseMiddle;
            }

            return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }

        /// <summary>Waits for the player to press a key for a function. Escape cancels.</summary>
        public void StartRebind(RebindSlot slot, Action finished)
        {
            if (_rebind != null)
            {
                return;
            }

            (InputAction action, int index) = Resolve(slot);
            string previous = action.bindings[index].effectivePath;
            _map.Disable();
            _rebind = action.PerformInteractiveRebinding(index)
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Pointer>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Gamepad>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.05f)
                .OnComplete(_ =>
                {
                    EndRebind();
                    SwapConflicts(slot, previous);
                    finished();
                })
                .OnCancel(_ =>
                {
                    EndRebind();
                    finished();
                })
                .Start();
        }

        /// <summary>Restores every default key.</summary>
        public void ResetBindings()
        {
            _map.RemoveAllBindingOverrides();
        }

        /// <summary>The player's key assignments, as text for saving: one path per function.</summary>
        public string SaveBindings()
        {
            var paths = new string[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                (InputAction action, int index) = Resolve((RebindSlot)i);
                paths[i] = action.bindings[index].overridePath ?? string.Empty;
            }

            return FormatSaved(paths);
        }

        /// <summary>The saved text for one path per function: marked with its format, then the paths.</summary>
        public static string FormatSaved(string[] paths)
        {
            return SavedFormatMark + SavedPathSeparator + string.Join(SavedPathSeparator, paths);
        }

        /// <summary>Restores saved key assignments.</summary>
        public void LoadBindings(string saved)
        {
            string[] paths = SavedPaths(saved);
            for (int i = 0; i < SlotCount; i++)
            {
                if (paths[i].Length > 0)
                {
                    (InputAction action, int index) = Resolve((RebindSlot)i);
                    action.ApplyBindingOverride(index, paths[i]);
                }
            }

            var effective = new string[SlotCount];
            var defaults = new string[SlotCount];
            for (int i = 0; i < SlotCount; i++)
            {
                (InputAction action, int index) = Resolve((RebindSlot)i);
                effective[i] = action.bindings[index].effectivePath;
                defaults[i] = action.bindings[index].path;
            }

            string slap = SlapPathAfterOldSave(paths, effective, defaults);
            if (slap != null)
            {
                (InputAction action, int index) = Resolve(RebindSlot.Slap);
                action.ApplyBindingOverride(index, slap);
            }
        }

        /// <summary>
        /// Story 097: a save from before the slap key may have put another function on the slap's default button. The
        /// slap then takes that function's own default button, as a rebind onto a taken key swaps the two. Returns the
        /// slap's new path, or null when its default is free or it was saved itself.
        /// </summary>
        public static string SlapPathAfterOldSave(string[] saved, string[] effective, string[] defaults)
        {
            int slap = (int)RebindSlot.Slap;
            if (saved[slap].Length > 0)
            {
                return null;
            }

            for (int i = 0; i < effective.Length; i++)
            {
                if (i != slap && string.Equals(effective[i], effective[slap], StringComparison.OrdinalIgnoreCase))
                {
                    return defaults[i];
                }
            }

            return null;
        }

        /// <summary>
        /// The saved key assignments, one path per function and empty where the default stands. Text saved
        /// before story 072 has a ninth path, lock-on's; it is left out. Text saved before story 097 has no slap
        /// key: it keeps its default.
        /// </summary>
        public static string[] SavedPaths(string saved)
        {
            var paths = new string[SlotCount];
            string[] read = string.IsNullOrEmpty(saved) ? Array.Empty<string>() : saved.Split(SavedPathSeparator[0]);

            // A marked text has every function's path after the mark; an older one only the first eight that
            // still exist (story 075: its ninth was lock-on's, and must not become eating's).
            bool marked = read.Length > 0 && read[0] == SavedFormatMark;
            int first = marked ? 1 : 0;
            int usable = marked ? SlotCount : UnmarkedSlotCount;
            for (int i = 0; i < SlotCount; i++)
            {
                paths[i] = i < usable && first + i < read.Length ? read[first + i] : string.Empty;
            }

            return paths;
        }

        /// <summary>Samples this frame's intent. Call once per frame.</summary>
        public MonsterInput Sample(Vector3 cameraPosition, float rayStart, Vector2 self, float maxAimDistance)
        {
            if (Suspended || _rebind != null)
            {
                // A button touched just before the pause must not fire when play resumes.
                Touch.Clear();
                return new MonsterInput { Aim = LastAim, AimHeight = LastAimHeight };
            }

            _respawnPressed |= _respawn.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.Respawn);

            // One wheel notch is one step whatever the device reports per notch.
            float wheel = _zoom.ReadValue<float>();
            if (Mathf.Abs(wheel) > 0.01f)
            {
                _zoomSteps += Mathf.Sign(wheel);
            }

            _zoomSteps += _zoomPad.ReadValue<float>() * PadZoomStepsPerSecond * Time.unscaledDeltaTime;

            // On the on-screen controller the pointer is a finger on a button, not a hand on a mouse.
            bool mouseLooks = !TouchMode && Time.unscaledTime >= _ignoreMouseUntil;
            Vector2 mouse = mouseLooks ? _look.ReadValue<Vector2>() * MouseSensitivity : Vector2.zero;
            Vector2 finger = Touch.ConsumeLook() * (TouchDegreesPerScreenHeight * MouseSensitivity / GameSettings.DefaultSensitivity);
            Vector2 stick = _lookStick.ReadValue<Vector2>();
            if (stick.sqrMagnitude < 0.04f)
            {
                stick = Vector2.zero;
            }

            stick *= StickDegreesPerSecond * Time.deltaTime;
            if (mouse.sqrMagnitude > TurnSeen || finger.sqrMagnitude > TurnSeen || stick.sqrMagnitude > 0f)
            {
                _lastTurnAt = Time.unscaledTime;
            }

            // The aim assist (story 072): near an opponent a finger or the stick turns the view slower, the
            // mouse as fast as ever. It is judged on the view as it stood before this frame's turn.
            Vector3 sight = Quaternion.Euler(-Pitch, Yaw, 0f) * Vector3.forward;
            int helped = Assist != null ? AimAssist.Pick(AimTargets, cameraPosition, sight, self, Assist) : -1;
            bool inZone = helped >= 0;
            float fingerScale = inZone ? AimAssist.TurnScale(LookDevice.Touch, true, Assist) : 1f;
            float stickScale = inZone ? AimAssist.TurnScale(LookDevice.Pad, true, Assist) : 1f;
            float vertical = (mouse.y + (finger.y * fingerScale)) * (InvertLook ? -1f : 1f);
            Yaw = Mathf.Repeat(Yaw + mouse.x + (finger.x * fingerScale) + (stick.x * stickScale), 360f);
            Pitch = Mathf.Clamp(Pitch + vertical + (stick.y * stickScale), MinPitch, MaxPitch);

            // And while the same opponent stays in the zone, the view follows part of its movement across it.
            if (inZone)
            {
                AimTarget target = AimTargets[helped];
                float bearing = AimAssist.Bearing(self, target.Center);
                if (target.Slot == _followSlot)
                {
                    Yaw = Mathf.Repeat(Yaw + AimAssist.FollowTurn(_followBearing, bearing, AimAssist.FollowShare(LookDevice, Assist)), 360f);
                }

                _followSlot = target.Slot;
                _followBearing = bearing;
            }
            else
            {
                _followSlot = -1;
            }

            AimAssisted = inZone;

            float radians = Yaw * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            var right = new Vector2(forward.y, -forward.x);
            Vector2 raw = Vector2.ClampMagnitude(_move.ReadValue<Vector2>() + Touch.Move, 1f);

            Vector3 direction = Quaternion.Euler(-Pitch, Yaw, 0f) * Vector3.forward;
            Vector3 rayOrigin = cameraPosition + (direction * rayStart);
            if (AimStraight)
            {
                Vector3 point = FindStreamPoint(rayOrigin, direction, maxAimDistance);
                LastAim = new Vector2(point.x, point.z);
                LastAimHeight = point.y;
            }
            else
            {
                LastAim = AimPastBuildings
                    ? FindThrowPoint(rayOrigin, direction, self, forward, maxAimDistance)
                    : FindAimPoint(rayOrigin, direction, self, forward, maxAimDistance);
                LastAimHeight = 0f;
            }

            AimLeeway = LookDevice != LookDevice.Mouse;
            if (Spectating)
            {
                _watchStep += WatchPress(_watchNext, TouchButton.WatchNext) - WatchPress(_watchPrevious, TouchButton.WatchPrevious);

                // The pad's buttons on the controller are put away; whatever they held does not carry over.
                return new MonsterInput { Aim = LastAim, AimHeight = LastAimHeight };
            }

            // A pointer press on the on-screen controller lands on one of its buttons; only that button acts.
            bool pointerPress = TouchMode && _action.activeControl != null && _action.activeControl.device is Pointer;
            bool useItem = _useItem.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.UseItem);

            // On the on-screen controller the action button gets on the Ferris wheel while that is offered (story 089).
            bool touchAction = Touch.ConsumePress(TouchButton.Action);
            bool touchBoard = TouchMode && BoardOffered && touchAction;
            return new MonsterInput
            {
                Move = RideHeading != Vector2.zero ? WheelState.MoveOnWheel(raw, RideHeading) : (right * raw.x) + (forward * raw.y),
                Aim = LastAim,
                AimHeight = LastAimHeight,
                Action = (_action.WasPressedThisFrame() && !pointerPress) | (touchAction && !touchBoard),
                Board = _board.WasPressedThisFrame() | touchBoard,
                Slap = _slap.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.Slap),
                Dash = _dash.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.Dash),
                CancelGrab = _cancel.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.CancelGrab),
                Jump = _jump.WasPressedThisFrame() | Touch.ConsumePress(TouchButton.Jump),
                JumpHeld = _jump.IsPressed() || Touch.IsHeld(TouchButton.Jump),

                // Held down, a tower comes up (story 084); a pointer on the on-screen controller holds only its button.
                ActionHeld = (_action.IsPressed() && !(TouchMode && _action.activeControl != null && _action.activeControl.device is Pointer))
                    || Touch.IsHeld(TouchButton.Action),
                AimLeeway = AimLeeway,
                UseItem = useItem ? (byte)((int)ItemKind.Snack + 1) : (byte)0
            };
        }

        /// <summary>
        /// 1 when a step of the view was pressed this frame: its arrow on the controller, the pad's shoulder, or (not on
        /// the controller, whose pointer is a finger on its buttons) the mouse button.
        /// </summary>
        int WatchPress(InputAction action, TouchButton arrow)
        {
            bool pressed = Touch.ConsumePress(arrow);
            if (action.WasPressedThisFrame())
            {
                pressed |= !TouchMode || !(action.activeControl != null && action.activeControl.device is Pointer);
            }

            return pressed ? 1 : 0;
        }

        /// <summary>
        /// While true the aim passes the whole city to the ground, its standing buildings too (story 131), stopping
        /// only on the other monsters where they are seen (<see cref="ThrowAim"/>): the ground behind a building can
        /// be aimed at, and what is thrown still stops at the first building in its way (story 101). Without it, a
        /// lamp post or a wall's trim in front of the crosshair took the throw and it landed at the monster's feet.
        /// Set while the local monster holds a building or a tank; pointing at a building to pull it up stops on the
        /// building as it is drawn.
        /// </summary>
        public bool AimPastBuildings { get; set; }

        /// <summary>
        /// While true the aim is the point the crosshair rests on, high or low (story 112): the first other monster's
        /// body, standing building (<see cref="StandingBuildingRay"/>) or ground on its line, or the point that far
        /// along it in the air. Set while the local monster holds the water gun, whose stream flies straight to it.
        /// </summary>
        public bool AimStraight { get; set; }

        /// <summary>Where a ray meets the first standing building as the rules have them, within the distance.</summary>
        public delegate bool BuildingRaycast(Vector3 origin, Vector3 direction, float maxDistance, out float distance);

        /// <summary>
        /// The standing buildings as the rules have them: the water gun's aim stops on them (story 112), and a held
        /// thing's aim tells by them whether an opponent is hidden behind one (story 131). None when unset.
        /// </summary>
        public BuildingRaycast StandingBuildingRay { get; set; }

        /// <summary>
        /// True while the local monster could get on the Ferris wheel (story 089: a ticket, the wheel on its stand,
        /// beside it). The HUD sets it; on the on-screen controller the action button then gets on.
        /// </summary>
        public bool BoardOffered { get; set; }

        /// <summary>
        /// The way the Ferris wheel the local monster rides is rolling, or zero when it rides none. While it
        /// rides, the stick is read on the wheel's axes, like a car's: left and right steer it (story 078, 2026-12-01).
        /// </summary>
        public Vector2 RideHeading { get; set; }

        /// <summary>The other monsters' bodies, which a throw's aim still stops on.</summary>
        public readonly List<Collider> AimBodies = new List<Collider>(4);

        /// <summary>
        /// The defence tanks' bodies (story 096). With the hand free the crosshair counts as on a tank when it passes
        /// through the tank or the air above it, up to <see cref="TankAimColumnHeight"/>: the view looks down on the
        /// monster from above its head, and even at its lowest the crosshair passes over a tank within reach.
        /// </summary>
        public readonly List<BoxCollider> AimTanks = new List<BoxCollider>(8);

        /// <summary>
        /// How high above a tank's floor the crosshair still counts as on it, in metres (story 096). As high as the
        /// view's pivot over the monster's feet, so a tank within reach can be aimed at by looking down towards it.
        /// </summary>
        public float TankAimColumnHeight = 10f;

        /// <summary>True while the local monster's hand is free, so the crosshair may rest on a tank (story 096).</summary>
        public bool AimAtTanks { get; set; } = true;

        /// <summary>
        /// True when the view was last turned with a finger or a stick (story 096): the rules then count the crosshair
        /// as on a building or tank a little further off it.
        /// </summary>
        public bool AimLeeway { get; private set; }

        Vector2 FindAimPoint(Vector3 origin, Vector3 direction, Vector2 self, Vector2 forward, float maxAimDistance)
        {
            float nearest = maxAimDistance;
            bool hitSomething = false;
            Vector3 point = Vector3.zero;
            if (Physics.Raycast(origin, direction, out RaycastHit hit, maxAimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                nearest = hit.distance;
                point = hit.point;
                hitSomething = true;
            }

            foreach (BoxCollider tank in AimTanks)
            {
                if (AimAtTanks && tank != null && tank.enabled && tank.gameObject.activeInHierarchy
                    && ThroughTankColumn(tank, origin, direction, TankAimColumnHeight, out float enter, out float leave) && enter < nearest)
                {
                    // The middle of the ray's way through the column: over the tank's floor, not on its edge.
                    nearest = enter;
                    point = origin + (direction * ((enter + Mathf.Min(leave, maxAimDistance)) * 0.5f));
                    hitSomething = true;
                }
            }

            return hitSomething ? new Vector2(point.x, point.z) : GroundPoint(origin, direction, self, forward, maxAimDistance);
        }

        /// <summary>
        /// Where a ray goes into and out of the column over a tank: the tank's box from its floor up to
        /// <paramref name="height"/> (story 096). False when it misses it or the column is behind the ray.
        /// </summary>
        public static bool ThroughTankColumn(BoxCollider tank, Vector3 origin, Vector3 direction, float height, out float enter, out float leave)
        {
            Transform frame = tank.transform;
            Vector3 localOrigin = frame.InverseTransformPoint(origin);
            // The same distance along the ray in the tank's own frame: a point at t is origin + t * direction in both.
            Vector3 localDirection = frame.InverseTransformVector(direction);
            enter = 0f;
            leave = 0f;
            if (localDirection.sqrMagnitude < 0.00000001f)
            {
                return false;
            }

            float floor = tank.center.y - (tank.size.y * 0.5f);
            Vector3 min = new Vector3(tank.center.x - (tank.size.x * 0.5f), floor, tank.center.z - (tank.size.z * 0.5f));
            Vector3 max = new Vector3(tank.center.x + (tank.size.x * 0.5f), floor + (height / Mathf.Max(0.0001f, frame.lossyScale.y)), tank.center.z + (tank.size.z * 0.5f));
            float near = float.NegativeInfinity;
            float far = float.PositiveInfinity;
            for (int axis = 0; axis < 3; axis++)
            {
                float start = localOrigin[axis];
                float step = localDirection[axis];
                if (Mathf.Abs(step) < 0.000001f)
                {
                    if (start < min[axis] || start > max[axis])
                    {
                        return false;
                    }

                    continue;
                }

                float first = (min[axis] - start) / step;
                float second = (max[axis] - start) / step;
                near = Mathf.Max(near, Mathf.Min(first, second));
                far = Mathf.Min(far, Mathf.Max(first, second));
            }

            if (far < Mathf.Max(near, 0f))
            {
                return false;
            }

            enter = Mathf.Max(near, 0f);
            leave = far;
            return true;
        }

        /// <summary>
        /// Where the crosshair meets an opponent's body that is seen or, past everything else, the ground: the
        /// standing buildings are passed too (<see cref="ThrowAim"/>, story 131).
        /// </summary>
        Vector2 FindThrowPoint(Vector3 origin, Vector3 direction, Vector2 self, Vector2 forward, float maxAimDistance)
        {
            var ray = new Ray(origin, direction);
            float body = ThrowAim.None;
            foreach (Collider collider in AimBodies)
            {
                if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy
                    && collider.Raycast(ray, out RaycastHit hit, body >= 0f ? body : maxAimDistance))
                {
                    body = hit.distance;
                }
            }

            // A building is looked for only before a body, to tell whether the body is hidden behind it.
            float wall = body >= 0f && StandingBuildingRay != null && StandingBuildingRay(origin, direction, body, out float met) ? met : ThrowAim.None;
            float ground = direction.y < -0.0001f ? origin.y / -direction.y : ThrowAim.None;
            float rest = ThrowAim.RestDistance(body, wall, ground);
            if (rest < 0f)
            {
                return GroundPoint(origin, direction, self, forward, maxAimDistance);
            }

            Vector3 point = origin + (direction * rest);
            return new Vector2(point.x, point.z);
        }

        /// <summary>
        /// The point the crosshair rests on for a water stream (story 112): the first opponent's body, standing building
        /// or the ground on the ray, or the point <paramref name="maxAimDistance"/> along it.
        /// </summary>
        Vector3 FindStreamPoint(Vector3 origin, Vector3 direction, float maxAimDistance)
        {
            var ray = new Ray(origin, direction);
            float nearest = maxAimDistance;
            foreach (Collider body in AimBodies)
            {
                if (body != null && body.enabled && body.gameObject.activeInHierarchy && body.Raycast(ray, out RaycastHit hit, nearest))
                {
                    nearest = hit.distance;
                }
            }

            if (StandingBuildingRay != null && StandingBuildingRay(origin, direction, nearest, out float wall) && wall < nearest)
            {
                nearest = wall;
            }

            if (direction.y < -0.0001f)
            {
                nearest = Mathf.Min(nearest, origin.y / -direction.y);
            }

            return origin + (direction * nearest);
        }

        static Vector2 GroundPoint(Vector3 origin, Vector3 direction, Vector2 self, Vector2 forward, float maxAimDistance)
        {
            if (direction.y < -0.0001f)
            {
                float distance = origin.y / -direction.y;
                if (distance <= maxAimDistance)
                {
                    Vector3 ground = origin + (direction * distance);
                    return new Vector2(ground.x, ground.z);
                }
            }

            return self + (forward * maxAimDistance);
        }

        /// <summary>The button on the screen that does what a function's key does.</summary>
        static TouchButton TouchButtonOf(RebindSlot slot)
        {
            switch (slot)
            {
                case RebindSlot.Jump: return TouchButton.Jump;
                case RebindSlot.Dash: return TouchButton.Dash;
                case RebindSlot.CancelGrab: return TouchButton.CancelGrab;
                case RebindSlot.Eat: return TouchButton.UseItem;
                case RebindSlot.Slap: return TouchButton.Slap;
                default: return TouchButton.Action;
            }
        }

        /// <summary>
        /// True while the key (or mouse button) assigned to a function is down. The action itself cannot say: the four
        /// move keys are one action. The keys are looked up once and kept until the assignment or the devices change.
        /// </summary>
        bool KeyHeld(RebindSlot slot)
        {
            int index = (int)slot;
            string path = PathOf(slot);
            List<InputControl> keys = _heldControls[index];
            if (keys == null)
            {
                keys = _heldControls[index] = new List<InputControl>(2);
            }

            if (path != _heldPaths[index] || _heldDevices[index] != _deviceChanges)
            {
                _heldPaths[index] = path;
                _heldDevices[index] = _deviceChanges;
                keys.Clear();
                var all = Resolve(slot).Action.controls;
                for (int i = 0; i < all.Count; i++)
                {
                    if (InputControlPath.Matches(path, all[i]))
                    {
                        keys.Add(all[i]);
                    }
                }
            }

            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i].IsPressed())
                {
                    return true;
                }
            }

            return false;
        }

        (InputAction Action, int Index) Resolve(RebindSlot slot)
        {
            switch (slot)
            {
                case RebindSlot.Forward: return (_move, 1);
                case RebindSlot.Back: return (_move, 2);
                case RebindSlot.Left: return (_move, 3);
                case RebindSlot.Right: return (_move, 4);
                case RebindSlot.Action: return (_action, 0);
                case RebindSlot.Dash: return (_dash, 0);
                case RebindSlot.Jump: return (_jump, 0);
                case RebindSlot.Eat: return (_useItem, 0);
                case RebindSlot.Slap: return (_slap, 0);
                default: return (_cancel, 0);
            }
        }

        void EndRebind()
        {
            _rebind.Dispose();
            _rebind = null;
            _map.Enable();
        }

        /// <summary>When a key is already used elsewhere, gives that function the key just replaced.</summary>
        void SwapConflicts(RebindSlot changed, string previous)
        {
            string assigned = PathOf(changed);
            for (int i = 0; i < SlotCount; i++)
            {
                var other = (RebindSlot)i;
                if (other != changed && string.Equals(PathOf(other), assigned, StringComparison.OrdinalIgnoreCase))
                {
                    (InputAction action, int index) = Resolve(other);
                    action.ApplyBindingOverride(index, previous);
                }
            }
        }
    }
}
