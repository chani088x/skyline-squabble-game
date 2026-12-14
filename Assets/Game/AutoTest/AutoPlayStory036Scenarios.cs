#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 036: arms that come down when a building is knocked or let out of the hands, the drop
    /// button, Back on the menu, moving the controller's buttons, the outline on buildings within
    /// reach, and a search of the drawn world for surfaces that would z-fight. The touch scenarios are
    /// driven on a PC started with "--touch"; what a real phone's Back button and keyboard do is not
    /// covered here.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float ArmsUpDegrees = 120f;
        const float ArmsDownDegrees = 50f;
        const float ArmsSwingDegrees = 12f;

        // The grass of a city block and the pond on it are the highest things the ground is drawn as.
        const float HighestGroundLayer = 0.25f;

        partial void SelectStory036(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "arms-drop": routine = ArmsDropScenario(); break;
                case "touch-fixes": routine = TouchFixesScenario(); break;
                case "touch-fixes-load": routine = TouchFixesLoadScenario(); break;
                case "reach-outline": routine = ReachOutlineScenario(); break;
                case "zfight": routine = ZFightScenario(false); break;
                case "zfight-training": routine = ZFightScenario(true); break;
            }
        }

        /// <summary>How far a monster's left arm is turned from hanging straight down, as drawn this frame.</summary>
        static float ArmLift(MonsterView monster)
        {
            return Quaternion.Angle(Quaternion.identity, monster.ArmLeft.localRotation);
        }

        /// <summary>Has the opponent slap the player this instant, from beside them.</summary>
        void SlapPlayerNow()
        {
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = sim.Monsters[View.LocalSlot];
            MonsterState foe = sim.Monsters[1 - View.LocalSlot];
            foe.Position = me.Position + new Vector2(Flow.Config.SlapRange - 0.8f, 0f);
            foe.SlapCooldown = 0f;
            foe.Action = MonsterAction.Free;
            var slap = new MonsterInput { Slap = true, Aim = me.Position };
            MonsterInput idle = default;
            if (View.LocalSlot == 0)
            {
                sim.Tick(0.001f, in idle, in slap);
            }
            else
            {
                sim.Tick(0.001f, in slap, in idle);
            }
        }

        IEnumerator WatchArm(MonsterView monster, float seconds, System.Action<float, float> report)
        {
            float lowest = float.MaxValue;
            float highest = 0f;
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return new WaitForEndOfFrame();
                float lift = ArmLift(monster);
                lowest = Mathf.Min(lowest, lift);
                highest = Mathf.Max(highest, lift);
            }

            report(lowest, highest);
        }

        /// <summary>The reported fault: hit while carrying, the arms stayed overhead with nothing in them.</summary>
        IEnumerator ArmsDropScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            yield return WaitSeconds(0.5f);
            GameSimulation sim = Flow.Session.Simulation;
            MonsterView mine = View.Monsters[View.LocalSlot];

            // Hit while carrying.
            int building = NearestStanding(BuildingSize.Small);
            yield return GrabBuilding(building);
            yield return WaitSeconds(0.5f);
            yield return new WaitForEndOfFrame();
            Check(Me.Held == building && ArmLift(mine) > ArmsUpDegrees, "carrying, the arms are overhead: " + ArmLift(mine).ToString("F0") + " degrees");
            yield return Screenshot("01-carrying");
            float health = Me.Health;
            SlapPlayerNow();
            yield return WaitUntil(() => Me.Held == MonsterState.NoBuilding && Me.Health < health, 1f, "the slap knocks the building out of the player's hands");
            yield return WaitSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Check(ArmLift(mine) < ArmsDownDegrees, "a second after the hit the arms are down again: " + ArmLift(mine).ToString("F0") + " degrees");
            Check(mine.ArmLayerWeight < 0.01f, "and the arm layer has let go of them: " + mine.ArmLayerWeight.ToString("F2"));
            yield return Screenshot("02-arms-down-after-the-hit");

            // Empty hands swing with the walk again, which they did not after the first throw or drop.
            sim.Monsters[1 - View.LocalSlot].Position = OpenSpotNear(Me.Position, 60f, 0);
            float swing = 0f;
            HoldMove(ViewForward);
            yield return WatchArm(mine, 1.2f, (lowest, highest) => swing = highest);
            StopMoving();
            Check(swing > ArmsSwingDegrees, "walking with empty hands swings the arms: up to " + swing.ToString("F0") + " degrees");

            // Hit while still pulling.
            yield return WaitSeconds(0.4f);
            int large = NearestStanding(BuildingSize.Large);
            sim.Monsters[View.LocalSlot].Position = Layout[large].Position + new Vector2(SpecAt(large).FootprintHalfSize + Flow.Config.MonsterRadius + 0.8f, 0f);
            yield return WaitSeconds(0.3f);
            _lookHeight = SpecAt(large).Height * 0.3f;
            AimAt(Layout[large].Position);
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Grabbing == large, 1f, "the pull begins");
            yield return WaitSeconds(0.25f);
            yield return new WaitForEndOfFrame();
            bool pulling = Me.Grabbing == large;
            Check(pulling && ArmLift(mine) > ArmsUpDegrees * 0.5f, "pulling, the arms reach up for the building: " + ArmLift(mine).ToString("F0") + " degrees");
            SlapPlayerNow();
            yield return WaitUntil(() => pulling && Me.Grabbing == MonsterState.NoBuilding, 1f, "the slap breaks the pull");
            yield return WaitSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Check(ArmLift(mine) < ArmsDownDegrees, "after a hit during the pull the arms are down: " + ArmLift(mine).ToString("F0") + " degrees");

            // Letting go of a building in hand, on the cancel key.
            sim.Monsters[1 - View.LocalSlot].Position = OpenSpotNear(Me.Position, 60f, 0);
            yield return WaitSeconds(0.4f);
            int second = NearestStanding(BuildingSize.Small);
            yield return GrabBuilding(second);
            yield return WaitSeconds(0.4f);
            Check(Me.Held == second, "a second building is in hand");
            yield return PulseKey(Key.Q);
            yield return WaitSeconds(0.1f);
            Check(Me.Held == MonsterState.NoBuilding && sim.Buildings[second].Phase == BuildingPhase.Regrowing && !View.IsStanding(second), "the cancel key lets go of it and it starts to grow back");
            Check(Me.Action == (byte)MonsterAction.Free, "letting go costs no recovery");
            yield return WaitSeconds(1f);
            yield return new WaitForEndOfFrame();
            Check(ArmLift(mine) < ArmsDownDegrees, "and the arms come down: " + ArmLift(mine).ToString("F0") + " degrees");
            yield return Screenshot("03-arms-down-after-letting-go");

            // A throw still swings from overhead to the side, and ends down.
            int third = NearestStanding(BuildingSize.Small);
            yield return GrabBuilding(third);
            yield return WaitSeconds(0.4f);
            AimAt(Me.Position + (ViewForward * 25f));
            yield return WaitSeconds(0.4f);
            float throwStart = 0f;
            yield return PulseLeftMouse();
            yield return WatchArm(mine, 0.12f, (lowest, highest) => throwStart = highest);
            Check(throwStart > ArmsUpDegrees * 0.6f, "a throw starts with the arms still up: " + throwStart.ToString("F0") + " degrees");
            yield return WaitSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Check(ArmLift(mine) < ArmsDownDegrees, "and ends with them down: " + ArmLift(mine).ToString("F0") + " degrees");
            _lookTarget = null;
        }

        /// <summary>Back on the menu, the buttons moved about, and the drop button with a building in hand.</summary>
        IEnumerator TouchFixesScenario()
        {
            // The other monster stands by: a building it threw would be in the air when the drop is counted.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            GameUI ui = Ui;
            Check(ui.TouchActive, "started with " + GameUI.TouchArgument + ", the on-screen controller is on");

            // Back on home goes to the title (story 049); Back on the title asks before quitting;
            // Back again, or Cancel, takes the question away.
            Check(!ui.QuitConfirmOpen, "nothing asks to quit before Back is pressed");
            yield return PulseKey(Key.Escape);
            // The title stands over the opening's last scene, whose city is loaded for it (story 130).
            yield return WaitUntil(() => ui.TitleOpen && !AppSession.Current.Covered, TitleSceneSeconds, "Back on home brings the title's scene up");
            yield return WaitSeconds(0.5f);
            Check(ui.TitleOpen && !ui.QuitConfirmOpen, "Back on home goes to the title");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(ui.QuitConfirmOpen && IsShown("Btn_QuitYes") && IsShown("Btn_QuitNo") && UiTextUnder("QuitConfirm", Strings.QuitConfirm), "Back on the title asks whether to quit");
            CheckUiFitsScreen("the quit question");
            yield return Screenshot("01-back-asks-to-quit");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            Check(!ui.QuitConfirmOpen && Flow.State == AppState.Menu, "Back again takes the question away and the game is still running");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_QuitNo");
            yield return WaitSeconds(0.2f);
            Check(!ui.QuitConfirmOpen && ui.TitleOpen, "Cancel does the same, and the title is back");
            Flow.DismissTitle();
            yield return WaitSeconds(0.2f);

            // The settings offer to move the buttons where a keyboard's keys would be listed.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_TouchLayout") && GameObject.Find("Btn_Key_Forward") == null && GameObject.Find("Btn_ResetKeys") == null, "on the controller the settings list no keys, and offer to move the buttons");
            Check(UiTextUnder("Settings", Strings.SettingTouchButtons) && !UiTextUnder("Settings", Strings.SettingKeys), "the column is headed for the on-screen buttons");
            CheckUiFitsScreen("settings with the move-buttons row");
            yield return Screenshot("02-settings-offer-to-move-buttons");
            yield return ClickButton("Btn_TouchLayout");
            yield return WaitSeconds(0.3f);
            Check(GameObject.Find("Layout_Lock") == null, "there is no lock-on button to move (story 072)");
            Check(ui.TouchLayoutOpen && IsShown("Layout_Action") && IsShown("Layout_Stick") && !IsShown("Slider_Sensitivity"), "the window for moving the buttons opens in place of the settings");
            foreach (string part in new[] { "Layout_Stick", "Layout_Action", "Layout_Slap", "Layout_Jump", "Layout_Dash", "Layout_Drop", "Layout_Snack" })
            {
                Check(IsShown(part), part + " is there to be moved");
            }

            CheckUiFitsScreen("the move-buttons window");
            yield return Screenshot("03-buttons-where-the-game-puts-them");

            // Drag the jump button up and to the left; it goes where the finger goes.
            Rect jump = ScreenRect("Layout_Jump");
            var by = new Vector2(-Screen.width * 0.18f, Screen.height * 0.3f);
            Vector2 placeBefore = ui.TouchPlaces.PlaceOf(TouchPart.Jump);
            yield return DragPointer(jump.center, jump.center + by, true);
            Rect jumpMoved = ScreenRect("Layout_Jump");
            Check((jumpMoved.center - (jump.center + by)).magnitude < 3f, "the jump button follows the finger: " + jump.center + " to " + jumpMoved.center);
            Check(ui.TouchPlaces.PlaceOf(TouchPart.Jump) != placeBefore, "and the layout has its new place: " + ui.TouchPlaces.PlaceOf(TouchPart.Jump));

            // The stick goes to the middle of the left half.
            Rect stick = ScreenRect("Layout_Stick");
            var stickBy = new Vector2(Screen.width * 0.12f, Screen.height * 0.14f);
            yield return DragPointer(stick.center, stick.center + stickBy, true);
            Rect stickMoved = ScreenRect("Layout_Stick");
            Check((stickMoved.center - (stick.center + stickBy)).magnitude < 3f, "the stick follows the finger too: " + stickMoved.center);

            // Dragged off the screen, a button stops at the edge, whole.
            Rect dash = ScreenRect("Layout_Dash");
            yield return DragPointer(dash.center, new Vector2(Screen.width + 300f, Screen.height + 300f), true);
            Rect dashMoved = ScreenRect("Layout_Dash");
            Check(dashMoved.xMax <= Screen.width + 1f && dashMoved.yMax <= Screen.height + 1f && dashMoved.xMin >= Screen.width * 0.8f, "a button dragged off the screen stops whole at the edge: " + dashMoved);
            yield return Screenshot("04-buttons-moved");

            // Back closes the window like Done does, keeping the places.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(!ui.TouchLayoutOpen && IsShown("Slider_Sensitivity"), "Back closes the window and the settings are there again");
            Check(Flow.Settings.TouchLayout.Length > 0 && !TouchLayout.Load(Flow.Settings.TouchLayout).IsDefault, "the places are kept in the settings: " + Flow.Settings.TouchLayout);
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);

            // In a round the real parts stand where their copies were put, and work there.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            MonsterState me = SimMe;
            Check((ScreenRect("Touch_Jump").center - jumpMoved.center).magnitude < 3f, "the jump button is where it was put: " + ScreenRect("Touch_Jump").center);
            Check((ScreenRect("Touch_StickBase").center - stickMoved.center).magnitude < 3f, "so is the stick: " + ScreenRect("Touch_StickBase").center);
            Check((ScreenRect("Touch_Dash").center - dashMoved.center).magnitude < 3f, "and the dash button in its corner: " + ScreenRect("Touch_Dash").center);
            Check(GameObject.Find("Touch_Lock") == null, "and there is no lock-on button in the round");
            CheckUiFitsScreen("HUD with the buttons moved");
            yield return Screenshot("05-round-with-buttons-moved");
            yield return ClickButton("Touch_Jump");
            yield return WaitUntil(() => me.IsAirborne, 0.5f, "the moved jump button jumps");
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed");
            Rect stickBase = ScreenRect("Touch_StickBase");
            Vector2 before = me.Position;
            yield return DragPointer(stickBase.center, stickBase.center + new Vector2(0f, stickBase.height * 0.5f), false);
            Check(Flow.LocalInput.Touch.Move.y > 0.95f, "the moved stick is a full push at its rim: " + Flow.LocalInput.Touch.Move);
            yield return WaitSeconds(0.5f);
            _leftButton = false;
            yield return null;
            yield return null;
            Check((me.Position - before).magnitude > 3f, "and walks the monster: " + (me.Position - before).magnitude.ToString("F1") + " m");

            // The screen changing shape under a thumb puts the parts in their places again; the push must outlast it.
            int placed = ui.TouchPlacementCount;
            yield return DragPointer(stickBase.center, stickBase.center + new Vector2(0f, stickBase.height * 0.5f), false);
            yield return SetWindow(1280, 800);
            yield return WaitSeconds(0.3f);
            Check(ui.TouchPlacementCount > placed, "a new window shape puts the parts in their places again: " + (ui.TouchPlacementCount - placed) + " times");
            Check(Flow.LocalInput.Touch.Move.y > 0.9f, "and a thumb already on the stick keeps its push: " + Flow.LocalInput.Touch.Move);
            _leftButton = false;
            yield return null;
            yield return null;
            yield return SetWindow(1280, 720);
            yield return WaitSeconds(0.3f);
            stickBase = ScreenRect("Touch_StickBase");
            Check((ScreenRect("Touch_StickKnob").center - ScreenRect("Touch_StickBase").center).magnitude < 1f, "let go, the knob rests in the middle of the stick where it now stands");

            // The reported fault: with a building in hand the drop button did nothing.
            yield return WaitSeconds(0.6f);
            int building = NearestStanding(BuildingSize.Small);
            float half = Flow.Config.SpecOf(BuildingSize.Small).FootprintHalfSize;
            me.Position = Layout[building].Position + new Vector2(half + Flow.Config.MonsterRadius + 1f, 0f);
            yield return WaitSeconds(0.3f);
            // Looking down onto it: level, the crosshair passes over a small building's roof (story 096: only what it is on).
            Vector2 toBuilding = Layout[building].Position - me.Position;
            Flow.LocalInput.ResetLook(Mathf.Atan2(toBuilding.x, toBuilding.y) * Mathf.Rad2Deg, -30f);
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Touch_Action");
            yield return WaitUntil(() => me.IsHolding, 4f, "the building is pulled up");
            yield return WaitSeconds(0.3f);
            int held = me.HeldBuilding;
            Check(IsShown("Touch_Cancel") && UiTextUnder("Touch_Cancel", Strings.TouchDrop) && UiTextUnder("Touch_Action", Strings.TouchThrow), "with a building in hand the controller offers Throw and Drop");
            yield return Screenshot("06-building-in-hand-drop-offered");
            yield return ClickButton("Touch_Cancel");
            yield return WaitSeconds(0.1f);
            Check(!me.IsHolding && Flow.Session.Simulation.Buildings[held].Phase == BuildingPhase.Regrowing, "the drop button lets go of the building, which starts to grow back");
            Check(View.ActiveThrowCount == 0, "it is dropped, not thrown");
            yield return WaitSeconds(0.4f);
            Check(!IsShown("Touch_Cancel") && UiTextUnder("Touch_Action", Strings.TouchGrab), "and the controller is back to empty hands");
            yield return Screenshot("07-building-dropped");

            // In a round Back pauses, as Esc does; it does not ask to quit there.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(Flow.IsPaused && IsShown("Slider_Sensitivity") && !ui.QuitConfirmOpen, "in a round Back opens the pause window, not the quit question");

            // The places can be changed from the pause window too, and put back.
            yield return ClickButton("Btn_TouchLayout");
            yield return WaitSeconds(0.3f);
            Check(ui.TouchLayoutOpen && !IsShown("Touch_Action"), "from the pause window the buttons can be moved; the real ones step aside meanwhile");
            yield return Screenshot("08-moving-buttons-during-a-round");
            yield return ClickButton("Btn_TouchLayoutDone");
            yield return WaitSeconds(0.3f);
            Check(!ui.TouchLayoutOpen && IsShown("Slider_Sensitivity"), "Done goes back to the pause window");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            Check(!Flow.IsPaused && IsShown("Touch_Action"), "and closing that, the round goes on with the controller back");
        }

        /// <summary>After a restart the buttons stand where they were left; Defaults puts them back.</summary>
        IEnumerator TouchFixesLoadScenario()
        {
            yield return WaitSeconds(1.5f);
            GameUI ui = Ui;
            Check(ui.TouchPlaces != null && !ui.TouchPlaces.IsDefault, "the moved places are read back at the next start: " + Flow.Settings.TouchLayout);
            Vector2 kept = ui.TouchPlaces.PlaceOf(TouchPart.Jump);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_TouchLayout");
            yield return WaitSeconds(0.3f);
            yield return Screenshot("09-places-kept-after-restart");
            yield return ClickButton("Btn_TouchLayoutReset");
            yield return WaitSeconds(0.2f);
            Check(ui.TouchPlaces.IsDefault && ui.TouchPlaces.PlaceOf(TouchPart.Jump) != kept, "Defaults puts every part back");
            yield return Screenshot("10-defaults-again");
            yield return ClickButton("Btn_TouchLayoutDone");
            yield return WaitSeconds(0.2f);
            Check(Flow.Settings.TouchLayout.Length == 0, "and an untouched layout is saved as nothing");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            CheckTouchPartsApart("defaults after a reset", "Hud_TimerPlate", "Hud_NamePlate0", "Hud_NamePlate1");
        }

        /// <summary>Buildings within reach are outlined; the one a grab would take, more strongly.</summary>
        IEnumerator ReachOutlineScenario()
        {
            yield return StartPassiveSingle();
            yield return WaitSeconds(0.5f);
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = SimMe;
            GameConfig config = Flow.Config;

            // Out in the open nothing is marked.
            int marked = 0;
            for (int i = 0; i < Layout.Length; i++)
            {
                marked += View.BuildingAt(i).Mark != BuildingMark.None ? 1 : 0;
            }

            Check(Ui.BuildingsInReach == marked, "only buildings within reach are marked: " + marked + " marked, " + Ui.BuildingsInReach + " in reach");

            // A spot from which two buildings can be reached at once: the gap between them fits the monster.
            int first = -1;
            int second = -1;
            Vector2 spot = Vector2.zero;
            for (int i = 0; i < Layout.Length && first < 0; i++)
            {
                for (int j = i + 1; j < Layout.Length; j++)
                {
                    Vector2 middle = (Layout[i].Position + Layout[j].Position) * 0.5f;
                    float toFirst = CollisionMath.DistanceToSquare(middle, Layout[i].Position, config.SpecOf(Layout[i].Size).FootprintHalfSize);
                    float toSecond = CollisionMath.DistanceToSquare(middle, Layout[j].Position, config.SpecOf(Layout[j].Size).FootprintHalfSize);
                    if (toFirst >= config.MonsterRadius + 0.1f && toSecond >= config.MonsterRadius + 0.1f && toFirst <= Reach - 0.3f && toSecond <= Reach - 0.3f)
                    {
                        first = i;
                        second = j;
                        spot = middle;
                        break;
                    }
                }
            }

            if (first < 0)
            {
                Fail("no two buildings stand close enough to reach both from between them");
                yield break;
            }

            me.Position = spot;
            sim.Monsters[1 - View.LocalSlot].Position = OpenSpotNear(spot, 80f, 0);
            yield return WaitSeconds(0.3f);
            _lookHeight = SpecAt(first).Height * 0.5f;
            AimAt(Layout[first].Position);
            yield return WaitSeconds(0.6f);
            BuildingView target = View.BuildingAt(first);
            BuildingView other = View.BuildingAt(second);
            Check(Ui.OfferedBuilding == first && target.Mark == BuildingMark.Target, "the building looked at is the one a grab would take: " + Ui.OfferedBuilding + ", marked " + target.Mark);
            Check(other.Mark == BuildingMark.InReach, "the other one within reach is outlined as liftable: " + other.Mark);
            Check(target.MarkOutlinePixels > other.MarkOutlinePixels && other.MarkOutlinePixels > 2.5f, "both outlines are well wider than the city's own thin line, the target's widest: " + target.MarkOutlinePixels + " and " + other.MarkOutlinePixels);
            var block = new MaterialPropertyBlock();
            other.Body.GetPropertyBlock(block);
            Check(Mathf.Approximately(block.GetFloat("_OutlineWidth"), other.MarkOutlinePixels) && block.GetColor("_OutlineColor").r > 0.9f, "the drawing has been given that outline: " + block.GetFloat("_OutlineWidth") + " " + block.GetColor("_OutlineColor"));
            marked = 0;
            for (int i = 0; i < Layout.Length; i++)
            {
                marked += View.BuildingAt(i).Mark != BuildingMark.None ? 1 : 0;
            }

            Check(marked == Ui.BuildingsInReach && marked >= 2 && marked < 8, "only the few within reach are marked: " + marked + " of " + Layout.Length);
            yield return Screenshot("11-reach-outlines-target-and-other");

            // Looking at the other swaps which is which.
            _lookHeight = SpecAt(second).Height * 0.5f;
            AimAt(Layout[second].Position);
            yield return WaitSeconds(0.6f);
            Check(other.Mark == BuildingMark.Target && target.Mark == BuildingMark.InReach, "looking at the other one swaps the marks: " + other.Mark + ", " + target.Mark);
            yield return Screenshot("12-reach-outlines-swapped");

            // Looking along the gap between them, both are in view but the crosshair is on neither (story 096): neither
            // is the target, both are outlined as within reach.
            Vector2 across = (Layout[second].Position - Layout[first].Position).normalized;
            var along = new Vector2(-across.y, across.x);
            _lookHeight = 6f;
            AimAt(spot + (along * 40f));
            yield return WaitSeconds(0.8f);
            Check(target.Mark == BuildingMark.InReach && other.Mark == BuildingMark.InReach && Ui.OfferedBuilding < 0,
                "looking between them, the crosshair is on neither: both are only outlined as within reach: " + target.Mark + ", " + other.Mark + ", offered " + Ui.OfferedBuilding);
            yield return Screenshot("13-reach-outlines-both-in-view");
            _lookHeight = SpecAt(second).Height * 0.5f;
            AimAt(Layout[second].Position);
            yield return WaitSeconds(0.6f);

            // Pulling, carrying and walking away all clear them.
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Grabbing == second, 1f, "the pull begins");
            yield return null;
            Check(target.Mark == BuildingMark.None && other.Mark == BuildingMark.None, "while pulling nothing is outlined: " + target.Mark + ", " + other.Mark);
            yield return WaitUntil(() => Me.Held == second, 4f, "lifted");
            yield return null;
            Check(target.Mark == BuildingMark.None, "nor while carrying");
            other.Body.GetPropertyBlock(block);
            Check(block.isEmpty, "and the carried building is drawn with the city's own outline again");
            yield return PulseKey(Key.Q);
            yield return WaitSeconds(0.3f);
            Check(target.Mark != BuildingMark.None, "hands empty again, the one still standing is outlined: " + target.Mark);
            me.Position = OpenSpotNear(spot, 40f, 1);
            yield return WaitSeconds(0.4f);
            Check(View.BuildingAt(first).Mark == BuildingMark.None || Ui.BuildingsInReach > 0, "walking away takes the outline off");
            _lookTarget = null;
        }

        /// <summary>
        /// Searches everything drawn solid in the scene for surfaces that would z-fight: facing the same
        /// way, in the same plane or within a few millimetres of it, and sharing area.
        /// </summary>
        IEnumerator ZFightScenario(bool training)
        {
            if (training)
            {
                yield return EnterTraining("Btn_Training");
            }
            else
            {
                yield return StartPassiveSingle();
            }

            yield return WaitSeconds(1f);
            var finder = new CoplanarFinder();
            int renderers = 0;
            int unreadable = 0;
            int lowDetail = 0;
            int treePatches = 0;
            var skipped = new List<string>();
            foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                Material material = renderer.sharedMaterial;
                if (!renderer.enabled || filter == null || filter.sharedMesh == null || material == null || material.renderQueue >= 2500)
                {
                    continue;
                }

                // The mainland's trees, merged into patches (story 116). The terrain drew them itself before, so they
                // were never part of this search, and their meshes are not kept readable.
                if (renderer.GetComponentInParent<TerrainTrees>() != null)
                {
                    treePatches++;
                    continue;
                }

                // The simple stand-in of a building is drawn instead of the detailed one, never with it.
                var lod = renderer.GetComponentInParent<LODGroup>();
                if (lod != null && lod.lodCount > 1 && System.Array.IndexOf(lod.GetLODs()[0].renderers, renderer) < 0)
                {
                    lowDetail++;
                    continue;
                }

                if (!filter.sharedMesh.isReadable)
                {
                    unreadable++;
                    if (skipped.Count < 6 && !skipped.Contains(filter.sharedMesh.name))
                    {
                        skipped.Add(filter.sharedMesh.name);
                    }

                    continue;
                }

                Color tint = material.HasProperty("_Tint") ? material.GetColor("_Tint") : Color.white;
                finder.AddMesh(renderer.name + "/" + filter.sharedMesh.name, filter.sharedMesh, renderer.localToWorldMatrix, tint);
                renderers++;
            }

            Log("z-fight search: " + renderers + " solid renderers, " + finder.TriangleCount + " triangles; " + lowDetail + " low-detail stand-ins left out; " + treePatches + " patches of terrain trees left out; " + unreadable + " meshes could not be read" + (skipped.Count > 0 ? " (" + string.Join(", ", skipped) + ")" : string.Empty));
            Check(renderers > 50 && finder.TriangleCount > 5000, "the search covers the drawn world");
            float laneGap = View.City.TrafficSystem.SmallestLaneGap;
            Check(laneGap >= TrafficSystem.MinimumGap, "no two cars share a lane inside each other: the closest pair is " + laneGap.ToString("F1") + " m apart");
            Check(unreadable == 0, "every solid mesh could be read: " + unreadable + " could not");
            yield return null;

            // Overlaps between surfaces of one colour cannot be seen; they are counted, not listed, so
            // that they cannot use up the limit and hide one that can.
            const int reportLimit = 400;
            float started = Time.realtimeSinceStartup;
            List<CoplanarFinder.Clash> same = finder.Find(0.001f, 0.02f, reportLimit, false);
            int sameColourSame = finder.SameColourPassedOver;
            Log("same plane (within 1 mm), sharing at least 0.02 square metres: searched in " + (Time.realtimeSinceStartup - started).ToString("F1") + "s");
            yield return null;
            started = Time.realtimeSinceStartup;
            List<CoplanarFinder.Clash> near = finder.Find(0.012f, 0.02f, reportLimit, false);
            int sameColourNear = finder.SameColourPassedOver;
            Log("within 12 mm of each other: searched in " + (Time.realtimeSinceStartup - started).ToString("F1") + "s");

            int visibleSame = ReportClashes("same plane", same, sameColourSame);
            int visibleNear = ReportClashes("within 12 mm", near, sameColourNear) - visibleSame;
            Check(same.Count < reportLimit && near.Count < reportLimit, "the search ran to the end: it stops at " + reportLimit + " and found " + same.Count + " and " + near.Count);
            Check(visibleSame == 0, "no two differently coloured surfaces lie in the same plane over the same area: " + visibleSame);
            Check(visibleNear <= 0, "none lie within 12 mm of each other either: " + Mathf.Max(0, visibleNear));
        }

        /// <summary>Logs the clashes that could be seen (two colours), grouped by which two things they are between. Returns how many.</summary>
        int ReportClashes(string label, List<CoplanarFinder.Clash> clashes, int sameColour)
        {
            var groups = new Dictionary<string, (int Count, float Area, CoplanarFinder.Clash Sample)>();
            int visible = 0;
            int undersides = 0;
            foreach (CoplanarFinder.Clash clash in clashes)
            {
                // The undersides of things that stand on the ground meet in the ground's own plane,
                // facing down. Nothing looks up at them from under the road.
                if (clash.Normal.y < -0.99f && clash.Point.y < HighestGroundLayer)
                {
                    undersides++;
                    continue;
                }

                visible++;
                string key = string.CompareOrdinal(clash.First, clash.Second) <= 0 ? clash.First + " | " + clash.Second : clash.Second + " | " + clash.First;
                groups.TryGetValue(key, out (int Count, float Area, CoplanarFinder.Clash Sample) group);
                groups[key] = (group.Count + 1, group.Area + clash.Area, group.Count == 0 ? clash : group.Sample);
            }

            Log(label + ": " + visible + " between surfaces of different colours, " + sameColour + " between surfaces of one colour (not visible), " + undersides + " between undersides resting on the ground (never seen)");
            int shown = 0;
            foreach (KeyValuePair<string, (int Count, float Area, CoplanarFinder.Clash Sample)> group in groups)
            {
                if (shown++ >= 25)
                {
                    Log("  ... and " + (groups.Count - 25) + " more pairs");
                    break;
                }

                CoplanarFinder.Clash sample = group.Value.Sample;
                Log("  " + group.Key + ": " + group.Value.Count + " overlaps, " + group.Value.Area.ToString("F2") + " m2 in all; for example at " + sample.Point.ToString("F2") + " facing " + sample.Normal.ToString("F2") + ", " + (sample.Gap * 1000f).ToString("F1") + " mm apart");
            }

            return visible;
        }
    }
}
#endif
