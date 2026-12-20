#if AUTOTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Plays the built game through virtual keyboard and mouse devices, so the whole input path from
    /// device to simulation runs. Compiled only into the test build (AUTOTEST define).
    /// Usage: Game.exe --autotest scenario --evidence C:/abs/dir [--join 127.0.0.1]
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed partial class AutoPlayDriver : MonoBehaviour
    {
        const string Tag = "[AUTOTEST] ";

        readonly HashSet<Key> _keys = new HashSet<Key>();
        Keyboard _keyboard;
        Mouse _mouse;
        Vector2 _mousePosition;
        bool _leftButton;
        bool _observeOnly;
        Vector2? _lookTarget;
        float _lookHeight;
        Key _forwardKey = Key.W;
        bool _actionOnRightButton;
        Vector2 _lookBurst;
        bool _rightButton;
        bool _middleButton;

        // Story 096: a building or tank comes up only while the button is held. A press that starts a pull keeps
        // its button down until the pull is over, as a player's would; Update lets go.
        const float PullStartSeconds = 0.5f;
        const float PullHoldLimitSeconds = 4f;
        bool _pullHeld;
        bool _pullOnRightButton;
        float _pullHeldSince;
        float _scrollBurst;
        int _failures;
        bool _tolerateTimeouts;
        string _evidenceDirectory;

        GameFlow _flow;

        /// <summary>True once the developer's card was seen on the first load (story 049).</summary>
        bool _splashSeen;

        /// <summary>The scene's flow object. Each scene has its own, so it is looked up again after a scene change.</summary>
        GameFlow Flow
        {
            get
            {
                if (_flow == null)
                {
                    _flow = FindAnyObjectByType<GameFlow>();
                }

                return _flow;
            }
        }
        GameView View => Flow.View;
        Snapshot Latest => View.Latest;
        MonsterSnapshot Me => Latest.Monster(View.LocalSlot);
        MonsterSnapshot Foe => Latest.Monster(1 - View.LocalSlot);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ForgetSavedPreferences()
        {
            if (Arg("--autotest") != null && Arg("--keep-prefs") == null)
            {
                GameSettings.ClearForTesting();
                SaveStore.DeleteAll();
                ErrorLogFile.DeleteAll();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Arg("--autotest") == null)
            {
                return;
            }

            // Most scenarios start from the menu; the opening that a launch plays first would sit over
            // it. Only a scenario run with "opening=on" sees the launch as a player does.
            if (Arg("--opening") != "on")
            {
                AppSession.Current.OpeningPlayed = true;
            }

            // Likewise the title screen, which stands before the menu once a run: "title=on" keeps it.
            if (Arg("--title") != "on")
            {
                AppSession.Current.TitleDismissed = true;
            }

            // A room's lobby waits for everyone to say ready. The scenarios from before there was a
            // lobby say it at once; "lobby=manual" leaves it to the scenario, as a player would.
            GameFlow.AutoReadyForTesting = Arg("--lobby") != "manual";

            var host = new GameObject(nameof(AutoPlayDriver));
            DontDestroyOnLoad(host);
            host.AddComponent<AutoPlayDriver>();
        }

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        /// <summary>
        /// A real device that turns up after the start (a mouse waking, a pad plugged in) is switched off as those
        /// there at the start are: the tests listen to the devices they made themselves, and a real one moving
        /// would be read in their place.
        /// </summary>
        void PutAwayRealDevice(InputDevice device, InputDeviceChange change)
        {
            bool turnedUp = change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected || change == InputDeviceChange.Enabled;
            if (turnedUp && device.native && device.enabled)
            {
                Log("a real input device turned up and is switched off: " + device.displayName);
                InputSystem.DisableDevice(device);
            }
        }

        void OnDestroy()
        {
            InputSystem.onDeviceChange -= PutAwayRealDevice;
        }

        void Awake()
        {
            _observeOnly = Arg("--autotest") == "real-observe";
            if (_observeOnly)
            {
                return;
            }

            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            SkylineSquabble.UI.GameUI.CursorFollowsFocus = false;
            _keyboard = InputSystem.AddDevice<Keyboard>("AutoKeyboard");
            _mouse = InputSystem.AddDevice<Mouse>("AutoMouse");
            foreach (InputDevice device in new List<InputDevice>(InputSystem.devices))
            {
                if (device != _keyboard && device != _mouse)
                {
                    InputSystem.DisableDevice(device);
                }
            }

            InputSystem.onDeviceChange += PutAwayRealDevice;

            _evidenceDirectory = Arg("--evidence");
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                Directory.CreateDirectory(_evidenceDirectory);
            }
        }

        void Update()
        {
            if (_observeOnly)
            {
                return;
            }

            Vector2 delta = _lookBurst;
            _lookBurst = Vector2.zero;
            if (_lookTarget.HasValue && Flow != null && View.InSession)
            {
                Vector3 to = new Vector3(_lookTarget.Value.x, _lookHeight, _lookTarget.Value.y) - View.MainCamera.transform.position;
                float fromCamera = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                float vertical = (pitch - Flow.LocalInput.Pitch) * (Flow.LocalInput.InvertLook ? -1f : 1f);

                // The turn the mouse holds is the one asked for in the frame before: the game takes it in this frame,
                // after this has run (the test is first in a frame's order), so it is counted as made already, and
                // the bearing turned to is one that does not move as the view comes round. Before 2026-12-08 the
                // steering went by the view as it stood and by the point's bearing from the camera where it stood:
                // each frame's turn was asked for on top of one not yet taken, at a bearing the camera's going round
                // the monster was about to change, and a turn of nearly half a circle could settle into swinging
                // from 150 degrees one side of the point to 150 the other, frame after frame, for good (the gamepad
                // scenario failed 2 runs in 9 there; view-turn shows it, and "steer=late" brings that steering back
                // to watch it fail).
                float held = SteersLate ? 0f : _mouse.delta.ReadValue().x * Flow.LocalInput.MouseSensitivity;
                float yaw = SteersLate ? BearingBehindTheMonster(_lookTarget.Value, fromCamera) : BearingForTheCrosshair(_lookTarget.Value, fromCamera);
                delta += new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw + held, yaw), vertical) * (0.45f / Flow.LocalInput.MouseSensitivity);
                NoteSteer(fromCamera, yaw);
            }

            ReleaseFinishedPull();
            MouseState mouseState = new MouseState { position = _mousePosition, delta = delta, scroll = new Vector2(0f, _scrollBurst) };
            _scrollBurst = 0f;
            mouseState = mouseState.WithButton(MouseButton.Left, _leftButton).WithButton(MouseButton.Right, _rightButton).WithButton(MouseButton.Middle, _middleButton);
            InputSystem.QueueStateEvent(_mouse, mouseState);

            var pressed = new Key[_keys.Count];
            _keys.CopyTo(pressed);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(pressed));
        }

        IEnumerator Start()
        {
            // The game starts in the Boot scene and loads the menu scene behind a loading screen.
            // The first load carries the developer's card (story 049); the title check photographs it.
            float bootDeadline = Time.realtimeSinceStartup + 40f;
            float splashSince = -1f;
            bool splashShot = false;
            while ((Flow == null || AppSession.Current == null || AppSession.Current.IsLoading) && Time.realtimeSinceStartup < bootDeadline)
            {
                if (AppSession.Current != null && AppSession.Current.SplashShowing)
                {
                    // Photographed once it has faded in fully.
                    splashSince = splashSince < 0f ? Time.realtimeSinceStartup : splashSince;
                    _splashSeen = true;
                    if (!splashShot && Time.realtimeSinceStartup - splashSince > 0.6f && Arg("--autotest") == "title")
                    {
                        splashShot = true;
                        yield return Screenshot("00-team2-splash");
                    }
                }

                yield return null;
            }

            string scenario = Arg("--autotest");
            Log("scenario " + scenario);

            // Every scenario starts from cleared preferences, so the first play would be the first-run
            // tutorial (story 079); only the tutorial's own scenarios meet it. Saved, since each scene reads
            // the settings again: unsaved, the first play after a scene change was the tutorial.
            if (scenario == null || !scenario.StartsWith("tutorial"))
            {
                Flow.Settings.TutorialSeen = true;
                Flow.Settings.Save();
            }
            // Most scenarios check one thing against a quiet world, often with an opponent that stands
            // still, which the defence force would shell. So the force is left out unless the scenario is
            // about it (hit-feel and monster-moves fire a tank in hand) or asks for the whole game with "defence=on".
            bool wantsDefence = Arg("--defence") == "on" || (scenario != null && (scenario.StartsWith("defence") || scenario == "hit-feel" || scenario == "monster-moves") && Arg("--defence") != "off");
            if (!wantsDefence && Flow.Defence != null)
            {
                Flow.Defence.EnabledForSession = false;
            }

            if (Arg("--ai") == "passive")
            {
                Flow.AiCreated += brain => brain.Passive = true;
            }

            // A match's first round begins with the map's introduction (story 126), some seconds before its count.
            // Scenarios time a round from the count, so they run without it; the introduction's own, and any run
            // with "intro=on", see a match begin as a player does.
            NetSession.MapIntroOffForTesting = Arg("--intro") != "on" && (scenario == null || !scenario.StartsWith("map-intro"));

            float started = Time.realtimeSinceStartup;
            IEnumerator routine = SelectScenario(scenario);
            if (routine == null)
            {
                Fail("unknown scenario " + scenario);
            }
            else
            {
                yield return routine;
            }

            // Whatever the scenario was about, an exception anywhere in the game while it ran fails it.
            ErrorLog errors = AppSession.Current.Errors;
            errors.Flush();
            if (errors.ExceptionCount != _expectedExceptions)
            {
                Fail("exceptions logged while the scenario ran: " + errors.ExceptionCount + " (expected " + _expectedExceptions + "): " + string.Join(" | ", errors.Recent));
            }

            Log("RESULT " + (_failures == 0 ? "PASS" : "FAIL (" + _failures + ")") + " after " + (Time.realtimeSinceStartup - started).ToString("F1") + "s");
            // Through the game's own quit, as a player's close: it leaves an online lobby first (story 090).
            if (Flow != null)
            {
                Flow.Quit(_failures == 0 ? 0 : 1);
            }
            else
            {
                Application.Quit(_failures == 0 ? 0 : 1);
            }
        }

        IEnumerator SelectScenario(string scenario)
        {
            switch (scenario)
            {
                case "move-single": return MoveSingle();
                case "move-host": return MoveNetworked(true);
                case "move-client": return MoveNetworked(false);
                default: return SelectExtraScenario(scenario);
            }
        }

        partial void SelectExtra(string scenario, ref IEnumerator routine);

        IEnumerator SelectExtraScenario(string scenario)
        {
            IEnumerator routine = null;
            SelectExtra(scenario, ref routine);
            return routine;
        }

        void Log(string message)
        {
            Debug.Log(Tag + message);
        }

        void Check(bool condition, string label)
        {
            if (condition)
            {
                Log("PASS: " + label);
            }
            else
            {
                Fail(label);
            }
        }

        void Fail(string label)
        {
            _failures++;
            Log("FAIL: " + label);
        }

        IEnumerator Screenshot(string name)
        {
            if (string.IsNullOrEmpty(_evidenceDirectory))
            {
                yield break;
            }

            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_evidenceDirectory, name + ".png").Replace('\\', '/');
            ScreenCapture.CaptureScreenshot(path);
            Log("screenshot " + path);
            yield return null;
            yield return null;
        }

        IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, string label)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    if (_tolerateTimeouts)
                    {
                        Log("gave up waiting for " + label);
                    }
                    else
                    {
                        Fail("timeout waiting for " + label);
                    }

                    yield break;
                }

                yield return null;
            }

            Log("reached " + label);
        }

        IEnumerator WaitSeconds(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        void HoldMove(Vector2 worldDirection)
        {
            Transform view = View.MainCamera.transform;
            Vector3 right = view.right;
            right.y = 0f;
            right.Normalize();
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Vector3 world = new Vector3(worldDirection.x, 0f, worldDirection.y);
            float x = Vector3.Dot(world, right);
            float y = Vector3.Dot(world, forward);
            SetKey(Key.D, x > 0.35f);
            SetKey(Key.A, x < -0.35f);
            SetKey(_forwardKey, y > 0.35f);
            SetKey(Key.S, y < -0.35f);
        }

        void StopMoving()
        {
            HoldMove(Vector2.zero);
        }

        void SetKey(Key key, bool held)
        {
            if (held)
            {
                _keys.Add(key);
            }
            else
            {
                _keys.Remove(key);
            }
        }

        void AimAt(Vector2 world)
        {
            _lookTarget = world;
        }

        /// <summary>"steer=camera". Read once: the steering runs every frame, and reading the command line allocates.</summary>
        static readonly bool SteersByCamera = Arg("--steer") == "camera";

        /// <summary>
        /// "steer=late". The steering as it was before 2026-12-08: by the view as it stands, without the turn the
        /// mouse still holds for the game to take, to the point's bearing from the camera where it stands. To watch
        /// view-turn fail.
        /// </summary>
        static readonly bool SteersLate = Arg("--steer") == "late";

        /// <summary>
        /// The bearing the view is turned to for a point. The camera's own, as the crosshair is the camera's; but a
        /// point close behind the monster lies between it and the camera, which then has the point ahead of it
        /// already and would never turn: there the bearing from the monster is taken, until the view has come round
        /// far enough for the two to agree. "steer=camera" keeps the camera's bearing throughout, to watch the
        /// check of a tank behind the monster (defence-grab-client) fail.
        /// </summary>
        float BearingBehindTheMonster(Vector2 point, float fromCamera)
        {
            MonsterView[] monsters = View.Monsters;
            int mine = View.LocalSlot;
            if (monsters == null || mine < 0 || mine >= monsters.Length || monsters[mine] == null || SteersByCamera)
            {
                return fromCamera;
            }

            Vector3 stands = monsters[mine].transform.position;
            Vector2 away = point - new Vector2(stands.x, stands.z);
            if (away.sqrMagnitude < 1f)
            {
                return fromCamera;
            }

            float fromMonster = Mathf.Atan2(away.x, away.y) * Mathf.Rad2Deg;
            return Mathf.Abs(Mathf.DeltaAngle(fromCamera, fromMonster)) > 90f ? fromMonster : fromCamera;
        }

        /// <summary>
        /// The bearing the view has when the crosshair lies on a point, in the game's back view: the point's bearing
        /// from the monster, less the angle the camera's place to one side of the monster puts between the two
        /// (carrying a building or holding the water gun, the camera stands some metres to one side). The camera
        /// goes round the monster with the view, so the point's bearing from the camera changes with every turn;
        /// this one does not, and a turn steered by it comes straight to the point. In any other view, with no
        /// monster, a point closer than a metre, or "steer=camera", the bearing is taken as before
        /// (<see cref="BearingBehindTheMonster"/>).
        /// </summary>
        float BearingForTheCrosshair(Vector2 point, float fromCamera)
        {
            MonsterView[] monsters = View.Monsters;
            int mine = View.LocalSlot;
            if (SteersByCamera || View.CameraRig.CurrentShot != GameCamera.Shot.ThirdPerson || monsters == null || mine < 0 || mine >= monsters.Length || monsters[mine] == null)
            {
                return BearingBehindTheMonster(point, fromCamera);
            }

            Vector3 stands = monsters[mine].transform.position;
            Vector2 away = point - new Vector2(stands.x, stands.z);
            float distance = away.magnitude;
            if (distance < 1f)
            {
                return BearingBehindTheMonster(point, fromCamera);
            }

            Vector3 right = Quaternion.Euler(0f, Flow.LocalInput.Yaw, 0f) * Vector3.right;
            float aside = Vector3.Dot(View.MainCamera.transform.position - stands, right);
            return (Mathf.Atan2(away.x, away.y) - Mathf.Asin(Mathf.Clamp(aside / distance, -1f, 1f))) * Mathf.Rad2Deg;
        }

        /// <summary>How close to a point the view counts as turned to it, in degrees.</summary>
        const float ViewTurnedDegrees = 3f;

        /// <summary>The longest a turn of the view is waited for, in seconds.</summary>
        const float ViewTurnLimitSeconds = 3f;

        /// <summary>
        /// Waits for the view the test is steering (<see cref="AimAt"/>) to have turned to a point, as seen from where
        /// the monster stands: at least <paramref name="atLeast"/> seconds, as the steps that wait a fixed time do,
        /// and no longer than a few. A turn that took longer or did not come is written down with what stood in its
        /// way (2026-12-07: once in 36 runs the view had not moved after 0.6 s of steering, and nothing told why).
        /// </summary>
        IEnumerator WaitForViewTurned(Vector2 target, Vector2 from, float atLeast = 0.6f)
        {
            Vector2 to = target - from;
            float wanted = Mathf.Repeat(Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg, 360f);
            float before = Flow.LocalInput.Yaw;
            float last = before;
            float started = Time.realtimeSinceStartup;
            int frames = 0;
            int stood = 0;
            int ignored = 0;
            int unfocused = 0;
            int settled = 0;
            _steerNoted = 0;
            _steerNoting = true;
            while (Time.realtimeSinceStartup - started < ViewTurnLimitSeconds && (settled < 5 || Time.realtimeSinceStartup - started < atLeast))
            {
                yield return null;
                frames++;
                float yaw = Flow.LocalInput.Yaw;
                bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, wanted)) <= ViewTurnedDegrees;
                settled = turned ? settled + 1 : 0;
                stood += !turned && Mathf.Abs(Mathf.DeltaAngle(yaw, last)) < 0.01f ? 1 : 0;
                ignored += Flow.LocalInput.IgnoringMouse ? 1 : 0;
                unfocused += Application.isFocused ? 0 : 1;
                last = yaw;
            }

            float took = Time.realtimeSinceStartup - started;
            _steerNoting = false;
            _viewTurned = settled >= 5;
            if (settled < 5 || took > atLeast + 0.3f)
            {
                Log("the view " + (settled >= 5 ? "took " + took.ToString("F2") + " s to turn" : "had not turned after " + took.ToString("F2") + " s") + ", from " + before.ToString("F0") + " to "
                    + wanted.ToString("F0") + " (it is at " + Flow.LocalInput.Yaw.ToString("F0") + "): " + frames + " frames, on " + stood + " of them it stood still short of the point, on " + ignored
                    + " the game was ignoring the mouse, on " + unfocused + " the window was without the focus; the cursor is " + Cursor.lockState + ", "
                    + InputSystem.devices.Count + " input devices");
                LogSteerNotes();
            }
        }

        IEnumerator PulseKey(Key key)
        {
            SetKey(key, true);
            yield return null;
            yield return null;
            SetKey(key, false);
            yield return null;
            yield return null;
        }

        IEnumerator PulseLeftMouse()
        {
            // A button still held through an earlier pull (one cancelled with Q, say) is let go first: held down,
            // the press below would not be a new one, and only a new press starts anything (story 096).
            if (_pullHeld)
            {
                _pullHeld = false;
                SetActionButton(false);
                yield return null;
                yield return null;
            }

            bool pull = PullOffered;
            SetActionButton(true);
            yield return null;
            yield return null;
            if (pull)
            {
                HoldThroughThePull(_actionOnRightButton);
                yield return null;
                yield return null;
                yield break;
            }

            SetActionButton(false);
            yield return null;
            yield return null;
        }

        /// <summary>Presses the slap key (story 097): the right mouse button, or the left once the action has taken the right.</summary>
        IEnumerator PulseSlap()
        {
            SetSlapButton(true);
            yield return null;
            yield return null;
            SetSlapButton(false);
            yield return null;
            yield return null;
        }

        void SetSlapButton(bool pressed)
        {
            if (_actionOnRightButton)
            {
                _leftButton = pressed;
            }
            else
            {
                _rightButton = pressed;
            }
        }

        /// <summary>True when the crosshair offers to pull something up: a press then holds through the pull (story 096).</summary>
        bool PullOffered => Flow != null && View != null && View.InSession && Ui != null && Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Grab;

        /// <summary>Keeps the pressed button down until the pull it started is over (story 096).</summary>
        void HoldThroughThePull(bool rightButton)
        {
            _pullHeld = true;
            _pullOnRightButton = rightButton;
            _pullHeldSince = Time.realtimeSinceStartup;
        }

        /// <summary>Lets go of a button held through a pull once the pull is over, or never began.</summary>
        void ReleaseFinishedPull()
        {
            if (!_pullHeld)
            {
                return;
            }

            float held = Time.realtimeSinceStartup - _pullHeldSince;
            bool pulling = Ui != null && Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Pulling;
            if ((!pulling && held > PullStartSeconds) || held > PullHoldLimitSeconds)
            {
                _pullHeld = false;
                if (_pullOnRightButton)
                {
                    _rightButton = false;
                }
                else
                {
                    _leftButton = false;
                }
            }
        }

        void SetActionButton(bool pressed)
        {
            if (_actionOnRightButton)
            {
                _rightButton = pressed;
            }
            else
            {
                _leftButton = pressed;
            }
        }

        Vector2 ViewForward
        {
            get
            {
                float radians = Flow.LocalInput.Yaw * Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            }
        }

        IEnumerator HoldKey(Key key, float seconds)
        {
            SetKey(key, true);
            yield return WaitSeconds(seconds);
            SetKey(key, false);
            yield return WaitSeconds(0.2f);
        }

        IEnumerator MoveSingle()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage, "the menu's home shows the monster's stage (story 050)");
            yield return Screenshot("01-home-stage");
            Flow.StartSingle();
            yield return WaitUntil(() => View.InSession && View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 25f, "countdown");
            yield return WaitSeconds(0.1f);
            CheckStartPlacement();
            Vector2 spawn = Me.Position;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 25f, "fighting");
            Check((Me.Position - spawn).magnitude < 0.01f, "monster did not move during countdown");

            yield return WaitSeconds(0.7f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson, "the match uses the back-view camera");
            Check(Cursor.lockState == CursorLockMode.Locked, "cursor is locked during the match");
            yield return Screenshot("02-back-view-street");

            // Every car, not the first one found: that one may have been kicked by a monster and be
            // lying still where it landed, which made this check fail now and then.
            var cars = new List<Transform>();
            foreach (Transform each in View.City.TrafficSystem.GetComponentsInChildren<Transform>())
            {
                if (each.name == "Car")
                {
                    cars.Add(each);
                }
            }

            var carsBefore = new List<Vector3>();
            foreach (Transform each in cars)
            {
                carsBefore.Add(each.position);
            }

            Transform wheel = GameObject.Find("FerrisWheel").transform;
            Quaternion wheelBefore = wheel.rotation;
            yield return WaitSeconds(0.4f);
            int driven = 0;
            for (int i = 0; i < cars.Count; i++)
            {
                driven += (cars[i].position - carsBefore[i]).magnitude > 1f ? 1 : 0;
            }

            Check(cars.Count > 0 && driven * 2 > cars.Count, "traffic drives along the road: " + driven + " of " + cars.Count + " cars moved");
            Check(Quaternion.Angle(wheel.rotation, wheelBefore) > 0.5f, "the Ferris wheel turns");

            // Line the view up with the road first, so the moves below have room.
            float roadYaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.6f);
            CheckBackView("looking along the road");
            Vector2 forward = ViewForward;
            Vector2 right = new Vector2(forward.y, -forward.x);
            Vector2 before = Me.Position;
            yield return HoldKey(Key.D, 0.35f);
            Vector2 moved = Me.Position - before;
            Check(moved.magnitude > 1.5f && Vector2.Dot(moved.normalized, right) > 0.8f, "D strafes right of the camera, delta " + moved);
            yield return HoldKey(Key.A, 0.35f);

            before = Me.Position;
            yield return HoldKey(Key.W, 0.5f);
            moved = Me.Position - before;
            Check(moved.magnitude > 3f && Vector2.Dot(moved.normalized, forward) > 0.9f, "W moves where the camera looks, delta " + moved);
            CheckBackView("after walking");

            float yawBefore = Flow.LocalInput.Yaw;
            _lookBurst = new Vector2(90f / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.2f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yawBefore + 90f, Flow.LocalInput.Yaw)) < 3f, "mouse X turns the view, yaw " + Flow.LocalInput.Yaw);
            _lookBurst = new Vector2(0f, 90000f);
            yield return WaitSeconds(0.2f);
            Check(Mathf.Abs(Flow.LocalInput.Pitch - SkylineSquabble.Input.LocalPlayerInput.MaxPitch) < 0.01f, "looking up is limited, pitch " + Flow.LocalInput.Pitch);
            _lookBurst = new Vector2(0f, -90000f);
            yield return WaitSeconds(0.2f);
            Check(Mathf.Abs(Flow.LocalInput.Pitch - SkylineSquabble.Input.LocalPlayerInput.MinPitch) < 0.01f, "looking down is limited, pitch " + Flow.LocalInput.Pitch);
            _lookBurst = new Vector2(-90f / Flow.LocalInput.MouseSensitivity, 38f / Flow.LocalInput.MouseSensitivity);
            yield return WaitSeconds(0.2f);

            yield return WaitSeconds(0.2f);
            before = Me.Position;
            SetKey(Key.W, true);
            yield return PulseKey(Key.LeftShift);
            SetKey(Key.W, true);
            yield return WaitSeconds(0.2f);
            SetKey(Key.W, false);
            float dashed = (Me.Position - before).magnitude;
            Check(dashed > 5f, "space dashes, moved " + dashed);
            Check(Me.DashCooldown > 0f, "dash starts cooldown");

            float fpsTotal = 0f;
            int fpsFrames = 0;
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until)
            {
                fpsTotal += Time.unscaledDeltaTime;
                fpsFrames++;
                yield return null;
            }

            float fps = fpsFrames / fpsTotal;
            Log("average fps " + fps.ToString("F1"));
            Check(fps >= 30f, "the whole city holds at least 30 fps: " + fps.ToString("F1"));

            Log("loopback " + Flow.Launcher.Transport.ConnectionData.ServerListenAddress);
            Check(Flow.Launcher.Transport.ConnectionData.ServerListenAddress == "127.0.0.1", "single-player binds loopback only");
        }

        IEnumerator MoveNetworked(bool isHost)
        {
            yield return WaitSeconds(1f);
            if (isHost)
            {
                Flow.HostOnline();
                yield return WaitUntil(() => Flow.State == AppState.Lobby, 10f, "room open");
            }
            else
            {
                Flow.JoinOnline(Arg("--join") ?? "127.0.0.1");
            }

            yield return WaitUntil(() => View.InSession && View.HasSnapshot && Latest.MatchPhase == MatchPhase.Fighting, 40f, "fighting");
            Vector2 foeSpawn = Foe.Position;
            Vector2 mineBefore = Me.Position;

            Vector2 towardCentre = (-Me.Position).normalized;
            float angle = isHost ? 0f : 0f;
            Log("slot " + View.LocalSlot + " angle " + angle);
            Vector2 drawnBefore = View.LocalMonsterPosition;
            HoldMove(towardCentre);
            yield return null;
            yield return null;
            yield return null;
            yield return null;
            float earlyMove = (View.LocalMonsterPosition - drawnBefore).magnitude;
            Log("moved " + earlyMove.ToString("F3") + " within 4 frames of the key press");
            if (!isHost)
            {
                Check(earlyMove > 0.001f, "client monster responds at once through prediction");
            }

            yield return WaitSeconds(1.2f);
            StopMoving();
            yield return WaitSeconds(0.6f);
            float predictionError = (View.LocalMonsterPosition - Me.Position).magnitude;
            Log("prediction error at rest " + predictionError.ToString("F3"));
            Check(predictionError < 1f, "predicted position settles on the server position");
            if (!isHost)
            {
                Flow.Session.OffsetPredictionForTesting(new Vector2(30f, 0f));
                yield return null;
                float pushed = (View.LocalMonsterPosition - Me.Position).magnitude;
                Log("prediction pushed " + pushed.ToString("F1") + " away from the server");
                yield return WaitSeconds(0.15f);
                float afterSnap = (View.LocalMonsterPosition - Me.Position).magnitude;
                Check(afterSnap < 1f, "a large prediction error snaps to the server position, now " + afterSnap.ToString("F2"));
            }
            Check((Me.Position - mineBefore).magnitude > 3f, "own monster moved via server, delta " + (Me.Position - mineBefore));

            yield return WaitUntil(() => (Foe.Position - foeSpawn).magnitude > 3f, 8f, "remote monster replicated");
            Check((Foe.Position - foeSpawn).magnitude > 3f, "remote monster position replicated, delta " + (Foe.Position - foeSpawn));
            Log("final me " + Me.Position + " foe " + Foe.Position);
            yield return Screenshot(isHost ? "03-host-view" : "04-client-view");
            yield return WaitSeconds(3f);
        }
    }
}
#endif
