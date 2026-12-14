#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The on-screen controller (story 035), driven on a PC: the game is started with "--touch" and the
    /// test's pointer presses the controller as one finger would. What two thumbs at once do on a real
    /// phone, and how the controller feels under them, is not covered here.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        static readonly string[] TouchParts = { "Touch_StickBase", "Touch_Action", "Touch_Slap", "Touch_Jump", "Touch_Dash", "Touch_Pause" };

        partial void SelectTouch(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "touch": routine = TouchScenario(); break;
                case "touch-training": routine = TouchTrainingScenario(); break;
                case "touch-off": routine = TouchOffScenario(); break;
            }
        }

        /// <summary>Presses the pointer at a place and drags it to another over a few frames, then lets go if asked.</summary>
        IEnumerator DragPointer(Vector2 from, Vector2 to, bool release)
        {
            const int Steps = 8;
            _mousePosition = from;
            yield return null;
            yield return null;
            yield return null;
            _leftButton = true;
            yield return null;
            yield return null;
            for (int step = 1; step <= Steps; step++)
            {
                _mousePosition = Vector2.Lerp(from, to, step / (float)Steps);
                yield return null;
            }

            yield return null;
            if (release)
            {
                _leftButton = false;
                yield return null;
                yield return null;
            }
        }

        /// <summary>
        /// A direction in which the monster can walk furthest from where it stands, up to the distance
        /// given, by the game's own rules for what blocks it: standing buildings, fences, towers and
        /// the edge of the arena. Among directions equally open, the one nearest the preferred.
        /// </summary>
        Vector2 OpenWayFrom(Vector2 from, float distance, Vector2 preferred)
        {
            const int directions = 16;
            const float step = 0.5f;
            Vector2 best = preferred;
            float bestScore = float.MinValue;
            for (int i = 0; i < directions; i++)
            {
                float angle = i * Mathf.PI * 2f / directions;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float open = 0f;
                for (float along = step; along <= distance; along += step)
                {
                    Vector2 point = from + (direction * along);
                    Vector2 allowed = point;
                    View.ResolveLocalCollisions(ref allowed);
                    if ((allowed - point).sqrMagnitude > 0.0025f)
                    {
                        break;
                    }

                    open = along;
                }

                float score = open + (Vector2.Dot(direction, preferred) * 0.1f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = direction;
                }
            }

            return best;
        }

        /// <summary>No two parts of the controller, and nothing else of the HUD they could cover, share any of the screen.</summary>
        void CheckTouchPartsApart(string label, params string[] others)
        {
            var names = new System.Collections.Generic.List<string>(TouchParts);
            names.AddRange(others);
            int clashes = 0;
            for (int i = 0; i < names.Count; i++)
            {
                for (int j = i + 1; j < names.Count; j++)
                {
                    if (IsShown(names[i]) && IsShown(names[j]) && ScreenRect(names[i]).Overlaps(ScreenRect(names[j])))
                    {
                        clashes++;
                        Log("overlap: " + names[i] + " " + ScreenRect(names[i]) + " and " + names[j] + " " + ScreenRect(names[j]));
                    }
                }
            }

            Check(clashes == 0, label + ": the parts of the controller stand clear of each other and of the HUD");
        }

        IEnumerator TouchScenario()
        {
            // The opponent stands still: this is about the controller, and a hit in the middle of it
            // would decide whether a check passes.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            GameUI ui = Ui;
            Check(ui.TouchActive && Flow.LocalInput.TouchMode, "started with " + GameUI.TouchArgument + ", the on-screen controller is on");

            Check(!IsShown("Touch_StickBase"), "the controller is not drawn over the menu");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            MonsterState me = SimMe;

            foreach (string part in TouchParts)
            {
                Check(IsShown(part), part + " is on screen during a round");
            }

            CanvasGroup group = GameObject.Find("Touch").GetComponent<CanvasGroup>();
            Check(group.alpha < 1f && group.alpha >= 0.5f && Mathf.Approximately(group.alpha, GameUI.TouchOpacity), "the controller is drawn part see-through: " + group.alpha);
            Check(!IsShown("Touch_Cancel"), "letting go is not offered with empty hands");
            Check(!IsShown("Hud_DashPlate"), "the keyboard HUD's dash plate gives way to the dash button");
            Check(Cursor.lockState == CursorLockMode.None, "the pointer is free to press the controller");
            CheckTouchPartsApart("round", "Hud_TimerPlate", "Hud_NamePlate0", "Hud_NamePlate1", "Hud_HpPlate0");
            CheckUiFitsScreen("HUD with the controller");

            // No map on the left under the player's own name any more (story 103).
            Check(GameObject.Find("Hud_MinimapRim") == null && GameObject.Find("Hud_FoeMarker") == null, "the controller's HUD has no map and no tag over the opponent");
            yield return Screenshot("01-controller-in-a-round");

            // Moving the pointer with nothing pressed does not turn the view: it is a finger in the air.
            float yaw = Flow.LocalInput.Yaw;
            _mousePosition = new Vector2(Screen.width * 0.4f, Screen.height * 0.6f);
            yield return null;
            _mousePosition = new Vector2(Screen.width * 0.6f, Screen.height * 0.6f);
            yield return null;
            yield return null;
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw, Flow.LocalInput.Yaw)) < 0.01f, "an unpressed pointer does not turn the view");

            // The stick: pushed up, the monster walks the way the view faces.
            Rect stickBase = ScreenRect("Touch_StickBase");
            Vector2 before = me.Position;
            float radians = Flow.LocalInput.Yaw * Mathf.Deg2Rad;
            var facing = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            yield return DragPointer(stickBase.center, stickBase.center + new Vector2(0f, stickBase.height * 0.5f), false);
            Check(Flow.LocalInput.Touch.Move.y > 0.95f && Mathf.Abs(Flow.LocalInput.Touch.Move.x) < 0.05f, "a thumb at the rim is a full push: " + Flow.LocalInput.Touch.Move);
            yield return WaitSeconds(0.6f);
            Check(ScreenRect("Touch_StickKnob").center.y > ScreenRect("Touch_StickBase").center.y + (stickBase.height * 0.25f), "the knob follows the thumb");
            yield return Screenshot("02-stick-pushed");
            Vector2 walked = me.Position - before;
            Check(walked.magnitude > 4f && Vector2.Dot(walked.normalized, facing) > 0.9f, "the stick walks the monster the way the view faces: " + walked.magnitude.ToString("F1") + " m");
            _leftButton = false;
            yield return null;
            yield return null;
            yield return null;
            Check(Flow.LocalInput.Touch.Move == Vector2.zero, "letting go of the stick stops the push");
            Check((ScreenRect("Touch_StickKnob").center - ScreenRect("Touch_StickBase").center).magnitude < 1f, "and the knob returns to the middle");

            // A drag across the open part of the screen turns the view, by the same angle on any screen.
            // The opponent stands behind, out of the way: near it the aim assist slows a finger (story 072).
            float back = (Flow.LocalInput.Yaw + 180f) * Mathf.Deg2Rad;
            SimFoe.Position = me.Position + (new Vector2(Mathf.Sin(back), Mathf.Cos(back)) * 50f);
            yield return WaitSeconds(0.4f);
            yaw = Flow.LocalInput.Yaw;
            var open = new Vector2(Screen.width * 0.5f, Screen.height * 0.62f);
            const float DragHeights = 0.2f;
            yield return DragPointer(open, open + new Vector2(Screen.height * DragHeights, 0f), true);
            yield return null;
            float turned = Mathf.DeltaAngle(yaw, Flow.LocalInput.Yaw);
            float expected = DragHeights * Flow.LocalInput.TouchDegreesPerScreenHeight;
            Check(Mathf.Abs(turned - expected) < expected * 0.25f, "a drag to the right turns the view right by about " + expected.ToString("F0") + " degrees: " + turned.ToString("F1"));

            // Jump and dash.
            yield return ClickButton("Touch_Jump");
            yield return WaitUntil(() => me.IsAirborne, 0.5f, "the jump button jumps");
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed");
            yield return WaitUntil(() => me.DashCooldown <= 0f, 3f, "dash is ready");
            yield return ClickButton("Touch_Dash");
            Check(me.DashCooldown > 0f, "the dash button dashes");
            yield return null;
            Check(GameObject.Find("Touch_Dash").transform.Find("Rim").GetComponent<UnityEngine.UI.Image>().fillAmount < 1f, "and its rim shows the charge coming back");

            // Beside a building, facing it: the big button says what it would do, does it, and can be undone.
            // The dash is let run out first, or the rest of it would carry the monster off again.
            yield return WaitSeconds(0.8f);
            int building = NearestStanding(BuildingSize.Large);
            float half = Flow.Config.SpecOf(BuildingSize.Large).FootprintHalfSize;
            me.Position = Layout[building].Position + new Vector2(half + Flow.Config.MonsterRadius + 1f, 0f);
            yield return WaitSeconds(0.3f);

            // The monster may have been nudged clear of a neighbouring wall; face the building from where it now stands.
            Vector2 toBuilding = Layout[building].Position - me.Position;
            Flow.LocalInput.ResetLook(Mathf.Atan2(toBuilding.x, toBuilding.y) * Mathf.Rad2Deg);
            yield return WaitSeconds(0.5f);
            Check(ui.Offered == GameUI.OfferedAction.Grab && UiTextUnder("Touch_Action", Strings.TouchGrab), "facing a building the big button offers to pull it up: " + ui.Offered + ", " + toBuilding.magnitude.ToString("F1") + " m from its middle, action " + me.Action);
            Check(Flow.LocalInput.PromptLabel(RebindSlot.Action) == Strings.TouchGrab && Flow.LocalInput.PromptLabel(RebindSlot.Jump) == Strings.KeyJump, "hints name the controller's buttons, not keys");
            yield return ClickButton("Touch_Action");
            yield return WaitUntil(() => me.Action == MonsterAction.Grabbing, 1f, "the big button starts the grab");
            yield return WaitSeconds(0.15f);
            Check(IsShown("Touch_Cancel"), "with a building in hand, letting go is offered");
            CheckTouchPartsApart("pulling", "Touch_Cancel", "Hud_TimerPlate");
            yield return Screenshot("03-pulling-with-drop-button");
            yield return ClickButton("Touch_Cancel");
            Check(me.Action == MonsterAction.Free && me.GrabTarget == MonsterState.NoBuilding, "the drop button cancels the grab");
            yield return WaitSeconds(0.2f);
            Check(!IsShown("Touch_Cancel"), "and goes away again");

            // A press on the open part of the screen is a finger on the view, not an order to act.
            yield return WaitSeconds(0.3f);
            _mousePosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.62f);
            yield return null;
            yield return null;
            _leftButton = true;
            yield return null;
            yield return null;
            _leftButton = false;
            yield return WaitSeconds(0.2f);
            Check(me.Action == MonsterAction.Free && me.GrabTarget == MonsterState.NoBuilding, "pressing the open screen does not grab");

            // Lock-on is gone (story 072): the controller has no button for it.
            Vector2 awayFromBuilding = (me.Position - Layout[building].Position).normalized;
            Check(GameObject.Find("Touch_Lock") == null, "the controller has no lock-on button");

            // There is no Esc on a phone: the pause button opens the same window.
            yield return ClickButton("Touch_Pause");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Slider_Sensitivity") && Flow.IsPaused, "the pause button opens the pause window");

            // A phone fills its screen and that is all: no screen mode and no resolution to choose.
            Check(GameObject.Find("Btn_ScreenMode") == null && GameObject.Find("Label_Resolution") == null && !UiTextUnder("Settings", Strings.SettingScreenMode), "on the controller the settings offer no screen mode and no resolution");
            Check(ButtonText("Btn_Quality") == Strings.QualityHigh || ButtonText("Btn_Quality") == Strings.QualityMedium || ButtonText("Btn_Quality") == Strings.QualityLow, "graphics quality is one of high, middle and low: " + ButtonText("Btn_Quality"));
            CheckUiFitsScreen("settings on the controller");
            yield return Screenshot("04a-settings-on-the-controller");

            // On the controller the V-Sync row is the battery saver: 30 frames a second while it is on.
            Check(UiTextUnder("Settings", Strings.SettingBatterySaver) && !UiTextUnder("Settings", Strings.SettingVerticalSync), "the settings offer a battery saver in place of V-Sync");
            Check(Application.targetFrameRate == GameFlow.PhoneFrameRate, "play starts at the full frame rate: " + Application.targetFrameRate);
            yield return ClickButton("Btn_VSync");
            Check(Flow.Settings.BatterySaver && Application.targetFrameRate == GameFlow.SaverFrameRate && ButtonText("Btn_VSync") == Strings.SettingOn, "switched on, it halves the frame rate: " + Application.targetFrameRate);
            yield return Screenshot("04b-battery-saver-on");
            yield return ClickButton("Btn_VSync");
            Check(!Flow.Settings.BatterySaver && Application.targetFrameRate == GameFlow.PhoneFrameRate, "switched off, the full rate is back: " + Application.targetFrameRate);

            // The lock button used to lie outside the window's card, under its scrim. Since story 052 the
            // HUD and the controller are put away while the window is open, so nothing of them is there
            // to be pressed through it.
            Check(!IsShown("Touch_Jump") && !IsShown("Touch_Action"), "the controller is put away under the pause window");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            Check(!Flow.IsPaused, "the window closes and play goes on");

            // Facing a way that is open, so the push that follows has room to walk. The monster stands
            // beside a building and may have another at its back.
            Vector2 openWay = OpenWayFrom(me.Position, 8f, awayFromBuilding);
            Flow.LocalInput.ResetLook(Mathf.Atan2(openWay.x, openWay.y) * Mathf.Rad2Deg);
            yield return WaitSeconds(0.2f);
            Vector2 slideStart = me.Position;
            int placedBefore = ui.TouchPlacementCount;
            Rect stickAgain = ScreenRect("Touch_StickBase");
            yield return DragPointer(stickAgain.center, stickAgain.center + new Vector2(0f, stickAgain.height * 0.5f), false);
            for (int frame = 0; frame < 40; frame++)
            {
                yield return new WaitForEndOfFrame();
            }

            // The parts are put in their places again when the screen changes shape. That happened in
            // the middle of this push in some runs and used to let go of the stick (story 036).
            Check(Flow.LocalInput.Touch.Move.y > 0.9f, "the push is still held at the end of the watch: " + Flow.LocalInput.Touch.Move + ", parts placed " + (ui.TouchPlacementCount - placedBefore) + " times meanwhile");
            _leftButton = false;
            yield return null;
            Check((me.Position - slideStart).magnitude > 1f, "the monster walked while the stick was held: " + (me.Position - slideStart).magnitude.ToString("F1") + " m"
                + " (action " + me.Action + ", phase " + Latest.MatchPhase + ", paused " + Flow.IsPaused + ", holding " + me.IsHolding + ", airborne " + me.IsAirborne
                + ", at " + me.Position + ", way " + openWay + ", yaw " + Flow.LocalInput.Yaw.ToString("F0")
                + ", edge of building " + EdgeDistance(building).ToString("F2") + " m, nearest standing " + EdgeDistance(NearestStanding()).ToString("F2") + " m, time scale " + Time.timeScale + ")");

            // A phone's shape (20:9), and the widest and the squarest windows the game is checked at.
            foreach ((int width, int height, string shot) in new[] { (1600, 720, "05-controller-20x9"), (1280, 800, "06-controller-16x10"), (1920, 1080, "07-controller-1920") })
            {
                yield return SetWindow(width, height);
                yield return WaitSeconds(0.3f);
                CheckTouchPartsApart(width + "x" + height, "Hud_TimerPlate", "Hud_NamePlate0", "Hud_NamePlate1");
                CheckUiFitsScreen("controller at " + width + "x" + height);
                yield return Screenshot(shot);
            }

            yield return SetWindow(1280, 720);
        }

        /// <summary>The training ground with the controller: its two extra buttons, and the items moved out from under the thumb.</summary>
        IEnumerator TouchTrainingScenario()
        {
            yield return EnterTraining("Btn_Training");
            Check(Ui.TouchActive, "the controller is on in the training ground too");
            Check(IsShown("Touch_Snack") && IsShown("Touch_Respawn"), "the training ground adds a snack button and a way back to the checkpoint");
            CheckTouchPartsApart("training", "Touch_Snack", "Touch_Respawn", "Inventory", "Quest_Panel", "Quest_HintPlate", "Hud_TimerPlate", "Hud_NamePlate1");
            Rect taskSign = ScreenRect("Quest_Panel");
            Check(GameObject.Find("Hud_MinimapRim") == null && taskSign.xMin < Screen.width * 0.25f && taskSign.yMin > ScreenRect("Touch_StickBase").yMax, "on the training ground there is no map; the task sign stays on the left, above the stick: " + taskSign);
            CheckUiFitsScreen("training HUD with the controller");
            string hint = UiText("Quest_Hint");
            Check(hint.Contains(Strings.KeyJump) && hint.Contains(Strings.KeyDash) && !hint.Contains("Space") && !hint.Contains("Shift"), "the first task names the controller's buttons: " + hint);
            yield return Screenshot("08-training-with-controller");

            // Back to the checkpoint from somewhere else.
            MonsterState me = SimMe;
            Vector2 start = me.Position;
            Rect stickBase = ScreenRect("Touch_StickBase");
            yield return DragPointer(stickBase.center, stickBase.center + new Vector2(0f, stickBase.height * 0.5f), false);
            yield return WaitSeconds(1.2f);
            _leftButton = false;
            yield return null;
            Check((me.Position - start).magnitude > 6f, "the stick walks the monster away from the start: " + (me.Position - start).magnitude.ToString("F1") + " m");
            yield return ClickButton("Touch_Respawn");
            yield return WaitUntil(() => (me.Position - start).magnitude < 2f, 3f, "the reset button returns to the checkpoint");

            yield return SetWindow(1600, 720);
            CheckTouchPartsApart("training at 1600x720", "Touch_Snack", "Touch_Respawn", "Inventory", "Quest_Panel", "Quest_HintPlate");
            CheckUiFitsScreen("training with the controller at 1600x720");
            yield return Screenshot("09-training-20x9");
            yield return SetWindow(1280, 720);
        }

        /// <summary>Without "--touch" on a PC nothing of the controller exists and the HUD is as it was.</summary>
        IEnumerator TouchOffScenario()
        {
            yield return WaitSeconds(1.5f);
            Check(!Ui.TouchActive && !Flow.LocalInput.TouchMode, "on a PC the on-screen controller is off");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(GameObject.Find("Touch") == null && GameObject.Find("Touch_Action") == null, "none of it is built");
            Check(IsShown("Hud_DashPlate") && Cursor.lockState == CursorLockMode.Locked, "the dash plate and the locked pointer are as before");
            Check(GameObject.Find("Hud_MinimapRim") == null && GameObject.Find("Hud_FoeMarker") == null, "no map in the top-left corner and no tag over the opponent (story 103)");
        }
    }
}
#endif
