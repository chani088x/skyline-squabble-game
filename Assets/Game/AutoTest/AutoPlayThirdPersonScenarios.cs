#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks for the back-view camera, settings, grab feedback, bars, names and start positions.</summary>
    public sealed partial class AutoPlayDriver
    {
        const string CustomName = "말랑대장";

        static bool IsRoadLine(float value)
        {
            return Mathf.Abs(value - CityLayout.NearestRoad(value)) < 0.01f;
        }

        void CheckStartPlacement()
        {
            Vector2 first = Latest.Monster0.Position;
            Vector2 second = Latest.Monster1.Position;
            float separation = (first - second).magnitude;
            Check(IsRoadLine(first.x) && IsRoadLine(first.y) && IsRoadLine(second.x) && IsRoadLine(second.y), "both monsters start on road intersections: " + first + " " + second);
            Check(separation >= Flow.Config.SpawnMinSeparation - 0.01f && separation <= Flow.Config.SpawnMaxSeparation + 0.01f, "start separation is in range: " + separation.ToString("F1"));

            Vector2 toFoe = Foe.Position - Me.Position;
            float wanted = Mathf.Atan2(toFoe.x, toFoe.y) * Mathf.Rad2Deg;
            Check(Mathf.Abs(Mathf.DeltaAngle(Flow.LocalInput.Yaw, wanted)) < 3f, "the view starts facing the opponent, off by " + Mathf.DeltaAngle(Flow.LocalInput.Yaw, wanted).ToString("F1"));
        }

        Bounds MonsterBounds(MonsterView monster)
        {
            Bounds bounds = monster.Renderers[0].bounds;
            foreach (Renderer part in monster.Renderers)
            {
                bounds.Encapsulate(part.bounds);
            }

            return bounds;
        }

        void CheckBackView(string moment)
        {
            Camera camera = View.MainCamera;
            MonsterView mine = View.Monsters[View.LocalSlot];
            Bounds body = MonsterBounds(mine);
            Vector3 feet = camera.WorldToViewportPoint(new Vector3(body.center.x, body.min.y, body.center.z));
            Vector3 head = camera.WorldToViewportPoint(new Vector3(body.center.x, body.max.y, body.center.z));
            Check(feet.z > 0f && feet.y >= 0f && head.y <= 1f && Mathf.Abs(feet.x - 0.5f) < 0.2f, "the whole monster is on screen " + moment + ": feet " + feet + " head " + head);

            Vector3 toMonster = mine.transform.position - camera.transform.position;
            var flat = new Vector2(toMonster.x, toMonster.z);
            Check(flat.magnitude > 8f && Vector2.Dot(flat.normalized, ViewForward) > 0.95f, "the camera follows from behind " + moment + ", distance " + flat.magnitude.ToString("F1"));

            bool visible = true;
            foreach (Renderer part in mine.Renderers)
            {
                visible &= part.enabled && part.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On;
            }

            Check(visible, "the player's own monster is drawn " + moment);
        }

        bool CrosshairCovered(Renderer renderer, out Rect area)
        {
            Bounds local = renderer.localBounds;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 viewport = View.MainCamera.WorldToViewportPoint(renderer.transform.TransformPoint(corner));
                if (viewport.z <= 0f)
                {
                    area = default;
                    return true;
                }

                min = Vector2.Min(min, viewport);
                max = Vector2.Max(max, viewport);
            }

            area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return area.Contains(new Vector2(0.5f, 0.5f));
        }

        void LevelTo(float pitch)
        {
            _lookBurst = new Vector2(0f, (pitch - Flow.LocalInput.Pitch) / Flow.LocalInput.MouseSensitivity);
        }

        IEnumerator ThirdPersonCarryScenario()
        {
            // The opponent stands still: walking into the line of fire it took the throw onto its body, and its hits
            // knocked the building out of hand, while this checks the carrying view and where a throw goes.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();

            // Nothing lies about to pick up: walking from building to building for a minute and a half the monster
            // now and then walked over a weapon, and with one in hand its press shoots instead of grabbing
            // (2026-12-07: "offered Shoot" at the building it had walked to, once in a regression).
            Flow.Config.GroundItemMax = 0;
            yield return WaitSeconds(0.7f);
            MonsterView mine = View.Monsters[View.LocalSlot];
            Bounds body = MonsterBounds(mine);
            Log("monster height " + body.size.y.ToString("F1") + " width " + body.size.x.ToString("F1"));
            Check(Mathf.Approximately(mine.transform.localScale.y, 2f), "the monster is drawn at twice its old size");
            Check(body.size.y > 7f, "the monster towers over the street: " + body.size.y.ToString("F1"));
            Check(Mathf.Approximately(mine.Hitbox.transform.lossyScale.y, 2f), "the hit area grew with the monster");
            yield return Screenshot("01-back-view");

            foreach (BuildingSize size in new[] { BuildingSize.Small, BuildingSize.Medium, BuildingSize.Large })
            {
                yield return GrabBuilding(NearestStanding(size));
                int held = Me.Held;
                Check(held != MonsterState.NoBuilding, "a " + size + " building was lifted");
                if (held == MonsterState.NoBuilding)
                {
                    continue;
                }

                yield return WaitSeconds(0.7f);
                _lookTarget = null;
                foreach (float pitch in new[] { 0f, -32f, 18f })
                {
                    LevelTo(pitch);
                    yield return WaitSeconds(0.25f);
                    bool covered = CrosshairCovered(View.BuildingAt(held).Body, out Rect area);
                    Check(!covered, "a carried " + Layout[held].Size + " building leaves the crosshair clear at pitch " + pitch + ": " + area);
                }

                if (size == BuildingSize.Large)
                {
                    // Stand in the open, along a road, so the camera reaches its full distance.
                    Vector2 here = Me.Position;
                    Flow.Session.Simulation.Monsters[View.LocalSlot].Position = new Vector2(CityLayout.NearestRoad(here.x), CityLayout.NearestRoad(here.y));
                    float roadYaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
                    _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw), -Flow.LocalInput.Pitch) / Flow.LocalInput.MouseSensitivity;
                    yield return WaitSeconds(0.9f);
                    CheckBackView("while carrying");
                    Check(!CrosshairCovered(View.BuildingAt(held).Body, out Rect open), "the carried building leaves the crosshair clear on the road: " + open);
                }

                LevelTo(-6f);
                yield return WaitSeconds(0.25f);
                yield return Screenshot("02-carrying-" + Layout[held].Size);

                AimAt(Me.Position + (ViewForward * 28f));
                yield return WaitSeconds(0.6f);
                Vector2 crosshair = Flow.LocalInput.LastAim;

                // Since story 101 a throw ends at the first standing building in its way: the point it flies to is the
                // one the rules plan from the crosshair at the click.
                GameSimulation sim = Flow.Session.Simulation;
                FlightPath plan = sim.PlanThrow(sim.Monsters[View.LocalSlot], Layout[held].Size, crosshair);
                Log("the throw's plan ends " + (plan.Blocked ? "on building " + plan.Blocker : "on the ground") + " at " + plan.Target);
                yield return PulseLeftMouse();
                Check(Me.Held == MonsterState.NoBuilding, "left click throws");
                IReadOnlyList<ThrowState> throws = Flow.Session.Simulation.Throws;
                Check(throws.Count == 1 && (throws[0].Target - plan.Target).magnitude < 2f, "the building flies to the crosshair point, or the building in its way, " + plan.Target
                    + ": " + throws.Count + " in the air" + (throws.Count > 0 ? ", aimed at " + throws[0].Target + ", " + (throws[0].Target - Me.Position).magnitude.ToString("F1") + " m from the thrower, the crosshair " + (crosshair - Me.Position).magnitude.ToString("F1") + " m" : string.Empty));
                if (size == BuildingSize.Large)
                {
                    yield return WaitSeconds(0.2f);
                    yield return Screenshot("03-thrown");
                }

                yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
                _lookTarget = null;
            }

            yield return Screenshot("04-after-impact");
            yield return PlayToWin();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 10f, "finished");
            yield return WaitSeconds(1f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Outro, "the match ends on the winner camera");
            Check(Cursor.lockState == CursorLockMode.None && FreePointerShown, "the cursor is released on the result screen, the game's own drawn");
            yield return Screenshot("05-winner-camera");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "menu");
            yield return WaitSeconds(0.8f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage, "the menu comes back to the home stage");
        }

        bool IsInsideSolid(Vector3 point)
        {
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                // A tower that is a huge building (story 081) is drawn on the huge class's footprint, while it stands.
                Vector2 half = blocker.HalfSize;
                if (Flow.Config.IsHugeBuilding(in blocker))
                {
                    int slot = System.Array.FindIndex(Layout, placement => placement.Size == BuildingSize.Huge && placement.Position == blocker.Center);
                    if (slot >= 0 && !View.IsStanding(slot))
                    {
                        continue;
                    }

                    half = Vector2.one * Flow.Config.HugeSpec.FootprintHalfSize;
                }

                if (point.y < blocker.Height && Mathf.Abs(point.x - blocker.Center.x) < half.x && Mathf.Abs(point.z - blocker.Center.y) < half.y)
                {
                    return true;
                }
            }

            for (int i = 0; i < Layout.Length; i++)
            {
                BuildingSpec spec = SpecAt(i);
                if (Layout[i].Size != BuildingSize.Huge && View.IsStanding(i) && point.y < spec.Height && Mathf.Abs(point.x - Layout[i].Position.x) < spec.FootprintHalfSize && Mathf.Abs(point.z - Layout[i].Position.y) < spec.FootprintHalfSize)
                {
                    return true;
                }
            }

            return false;
        }

        IEnumerator SpinCheckingCamera(string place)
        {
            int inside = 0;
            int frames = 0;
            float closest = float.MaxValue;
            float end = Time.realtimeSinceStartup + 4.2f;
            while (Time.realtimeSinceStartup < end)
            {
                _lookBurst = new Vector2(180f * Time.unscaledDeltaTime / Flow.LocalInput.MouseSensitivity, 0f);
                yield return null;
                frames++;
                closest = Mathf.Min(closest, View.CameraRig.CurrentFollowDistance);
                if (IsInsideSolid(View.MainCamera.transform.position))
                {
                    inside++;
                }
            }

            Log(place + ": " + frames + " frames, closest camera distance " + closest.ToString("F1"));
            Check(inside == 0, "the camera stays out of solid objects beside the " + place + ", inside on " + inside + " frames");
            Check(closest < View.CameraRig.FollowDistance - 2f, "the camera pulls in beside the " + place);
        }

        IEnumerator CameraCollisionScenario()
        {
            yield return StartSingleAndFight();
            yield return WaitSeconds(0.7f);
            MonsterState me = Flow.Session.Simulation.Monsters[View.LocalSlot];

            StaticBlocker tower = default;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind == BlockerKind.Skyscraper)
                {
                    tower = blocker;
                    break;
                }
            }

            me.Position = tower.Center + new Vector2(tower.HalfSize.x + Flow.Config.MonsterRadius + 0.4f, 0f);
            yield return WaitSeconds(0.3f);
            yield return SpinCheckingCamera("skyscraper");

            // Look away from the wall, so the camera has to come in between the wall and the monster.
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, 90f) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.5f);
            Check(View.CameraRig.CurrentFollowDistance < View.CameraRig.FollowDistance - 2f, "the camera stays in front of the wall: " + View.CameraRig.CurrentFollowDistance.ToString("F1"));
            yield return Screenshot("01-camera-against-skyscraper");

            int large = NearestStanding(BuildingSize.Large);
            me.Position = Layout[large].Position + new Vector2(SpecAt(large).FootprintHalfSize + Flow.Config.MonsterRadius + 0.4f, 0f);
            yield return WaitSeconds(0.3f);
            yield return SpinCheckingCamera("large building");
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, 90f) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.5f);
            yield return Screenshot("02-camera-against-building");
        }

        IEnumerator ClickSlider(string name, float fraction)
        {
            GameObject slider = MenuFind(name);
            if (slider == null)
            {
                Fail("slider not found: " + name);
                yield break;
            }

            var corners = new Vector3[4];
            slider.transform.Find("HandleArea").GetComponent<RectTransform>().GetWorldCorners(corners);
            _mousePosition = new Vector2(Mathf.Lerp(corners[0].x, corners[2].x, fraction), (corners[0].y + corners[2].y) * 0.5f);
            yield return null;
            yield return null;
            yield return null;
            _leftButton = true;
            yield return null;
            yield return null;
            _leftButton = false;
            yield return null;
            yield return null;
        }

        IEnumerator RebindKey(RebindSlot slot, Key key)
        {
            yield return ClickButton("Btn_Key_" + slot);
            yield return WaitUntil(() => Flow.LocalInput.IsRebinding, 1f, "waiting for a key for " + slot);
            yield return WaitSeconds(0.1f);
            SetKey(key, true);
            yield return WaitUntil(() => !Flow.LocalInput.IsRebinding, 2f, slot + " assigned");
            SetKey(key, false);
            yield return WaitSeconds(0.15f);
        }

        IEnumerator RebindRightMouse(RebindSlot slot)
        {
            yield return ClickButton("Btn_Key_" + slot);
            yield return WaitUntil(() => Flow.LocalInput.IsRebinding, 1f, "waiting for a button for " + slot);
            yield return WaitSeconds(0.1f);
            _rightButton = true;
            yield return WaitUntil(() => !Flow.LocalInput.IsRebinding, 2f, slot + " assigned");
            _rightButton = false;
            yield return WaitSeconds(0.15f);
        }

        string ButtonLabel(RebindSlot slot)
        {
            return MenuFind("Btn_Key_" + slot).GetComponentInChildren<Text>().text;
        }

        /// <summary>The music volume now, as a fraction of the current track's full volume.</summary>
        float MusicVolume()
        {
            AudioDirector audio = Flow.Audio;
            return audio.MusicTargetVolume > 0f || audio.MusicLevel <= 0f ? audio.MusicVolumeNow / Mathf.Max(0.0001f, audio.MusicTargetVolume / Mathf.Max(0.0001f, audio.MusicLevel)) : -1f;
        }

        static float SavedSensitivity => Mathf.Lerp(GameSettings.MinSensitivity, GameSettings.MaxSensitivity, 0.75f);

        IEnumerator SettingsScenario()
        {
            Flow.AiCreated += brain => _brain = brain;
            yield return WaitSeconds(1f);
            Check(MenuFind("Btn_Settings") != null, "the menu has a settings button: home's gear, as the title has its plate");
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            Check(GameObject.Find("Slider_Sensitivity") != null, "settings opens from the menu");
            Check(GameObject.Find("Btn_SettingsToMenu") == null, "leaving the match is not offered on the menu");
            CheckUiFitsScreen("settings");
            yield return Screenshot("01-settings-defaults");

            yield return ClickSlider("Slider_Sensitivity", 0.75f);
            Check(Mathf.Abs(Flow.LocalInput.MouseSensitivity - SavedSensitivity) < 0.03f, "sensitivity applies at once: " + Flow.LocalInput.MouseSensitivity);
            yield return ClickSlider("Slider_Master", 0.5f);
            Check(Mathf.Abs(AudioListener.volume - 0.5f) < 0.06f, "master volume applies at once: " + AudioListener.volume);
            yield return ClickSlider("Slider_Music", 0.25f);
            Check(Mathf.Abs(MusicVolume() - 0.25f) < 0.06f && Mathf.Abs(Flow.Audio.MusicLevel - 0.25f) < 0.06f, "music volume applies at once: " + MusicVolume());
            yield return ClickButton("Btn_InvertLook");
            Check(Flow.LocalInput.InvertLook, "invert look applies at once");

            // There is no screen size to choose (story 035): a window is resized by its edge, and the
            // quality row is the one graphics choice.
            Check(GameObject.Find("Label_Resolution") == null && GameObject.Find("Btn_ResolutionNext") == null && !UiTextUnder("Settings", "해상도"), "the settings offer no resolution");
            Check(ButtonText("Btn_Quality") == Strings.QualityHigh && Strings.QualityHigh == "상", "graphics quality reads as high, middle or low: " + ButtonText("Btn_Quality"));
            CheckUiFitsScreen("settings without the resolution row");
            yield return Screenshot("01b-settings-no-resolution");

            yield return RebindKey(RebindSlot.Forward, Key.I);
            Check(ButtonLabel(RebindSlot.Forward) == "I", "forward was reassigned: " + ButtonLabel(RebindSlot.Forward));
            yield return RebindKey(RebindSlot.Back, Key.K);
            yield return RebindKey(RebindSlot.Left, Key.J);
            yield return RebindKey(RebindSlot.Right, Key.L);
            Check(ButtonLabel(RebindSlot.Back) == "K" && ButtonLabel(RebindSlot.Left) == "J" && ButtonLabel(RebindSlot.Right) == "L", "back, left and right were reassigned");

            yield return RebindRightMouse(RebindSlot.Action);
            Check(ButtonLabel(RebindSlot.Action) == Strings.MouseRight, "a mouse button can be assigned: " + ButtonLabel(RebindSlot.Action));

            yield return RebindKey(RebindSlot.Dash, Key.Q);
            Check(ButtonLabel(RebindSlot.Dash) == "Q", "dash takes the key in use: " + ButtonLabel(RebindSlot.Dash));
            Check(ButtonLabel(RebindSlot.CancelGrab).Contains("Shift"), "the other function receives the old key: " + ButtonLabel(RebindSlot.CancelGrab));

            yield return ClickButton("Btn_Key_" + RebindSlot.Back);
            yield return WaitUntil(() => Flow.LocalInput.IsRebinding, 1f, "waiting for a key to cancel");
            Check(GameObject.Find("RebindOverlay") != null, "the window asks for a key");
            yield return Screenshot("02-waiting-for-key");
            yield return WaitSeconds(0.1f);
            yield return PulseKey(Key.Escape);
            yield return WaitUntil(() => !Flow.LocalInput.IsRebinding, 2f, "assignment cancelled");
            yield return WaitSeconds(0.1f);
            Check(GameObject.Find("Btn_CloseSettings") != null && GameObject.Find("Btn_Key_Back") != null, "esc cancels the assignment without closing the window");
            Check(ButtonLabel(RebindSlot.Back) == "K", "the cancelled key is unchanged: " + ButtonLabel(RebindSlot.Back));
            yield return Screenshot("03-keys-changed");

            yield return ClickButton("Btn_ResetKeys");
            yield return WaitSeconds(0.1f);
            Check(ButtonLabel(RebindSlot.Forward) == "W" && ButtonLabel(RebindSlot.Action) == Strings.MouseLeft && ButtonLabel(RebindSlot.Dash).Contains("Shift") && ButtonLabel(RebindSlot.CancelGrab) == "Q"
                && ButtonLabel(RebindSlot.Jump) == "Space", "reset restores the default keys");
            Check(GameObject.Find("Btn_Key_LockOn") == null && MenuFind("Btn_Key_CancelGrab") != null, "there is no lock-on key to assign (story 072)");

            yield return RebindKey(RebindSlot.Forward, Key.I);
            yield return RebindRightMouse(RebindSlot.Action);
            yield return RebindKey(RebindSlot.Dash, Key.G);
            yield return RebindKey(RebindSlot.CancelGrab, Key.F);
            yield return RebindKey(RebindSlot.Jump, Key.V);
            Check(ButtonLabel(RebindSlot.Jump) == "V", "jump can be reassigned: " + ButtonLabel(RebindSlot.Jump));

            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.2f);
            Check(GameObject.Find("Slider_Sensitivity") == null, "the close button closes the window");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.9f);

            yield return Screenshot("04-hud-with-new-keys");

            float sensitivity = Flow.LocalInput.MouseSensitivity;
            float yaw = Flow.LocalInput.Yaw;
            _lookBurst = new Vector2(100f, 0f);
            yield return WaitSeconds(0.15f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw + (100f * sensitivity), Flow.LocalInput.Yaw)) < 0.5f, "the view turns at the chosen sensitivity");
            float pitch = Flow.LocalInput.Pitch;
            _lookBurst = new Vector2(0f, 10f / sensitivity);
            yield return WaitSeconds(0.15f);
            Check(Mathf.Abs(Flow.LocalInput.Pitch - (pitch - 10f)) < 0.5f, "moving the mouse up looks down when inverted, pitch " + Flow.LocalInput.Pitch);
            _lookBurst = new Vector2(0f, 10f / sensitivity);
            Flow.LocalInput.ResetLook(Flow.LocalInput.Yaw);
            yield return WaitSeconds(0.15f);

            Vector2 before = Me.Position;
            yield return HoldKey(Key.W, 0.3f);
            Check((Me.Position - before).magnitude < 0.01f, "the old forward key does nothing");
            before = Me.Position;
            yield return HoldKey(Key.I, 0.3f);
            Check((Me.Position - before).magnitude > 1.5f, "the new forward key walks: " + (Me.Position - before).magnitude);

            before = Me.Position;
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            Check(GameObject.Find("Btn_CloseSettings") != null, "esc opens settings during a match");
            Check(GameObject.Find("Btn_SettingsToMenu") != null, "settings offers a way out of the match");
            Check(!MenuFind("Btn_Key_Forward").GetComponent<Button>().interactable && !MenuFind("Btn_ResetKeys").GetComponent<Button>().interactable,
                "the keys cannot be changed in the middle of a round");
            string forwardBefore = ButtonLabel(RebindSlot.Forward);
            yield return ClickButton("Btn_Key_" + RebindSlot.Forward);
            yield return WaitSeconds(0.2f);
            Check(!Flow.LocalInput.IsRebinding && !IsShown("RebindOverlay") && ButtonLabel(RebindSlot.Forward) == forwardBefore, "pressing a locked key does not ask for a new one");
            Check(Cursor.lockState == CursorLockMode.None && FreePointerShown, "the cursor is free while settings is open, the game's own drawn");
            CheckUiFitsScreen("settings over the match");
            yield return Screenshot("05-settings-in-match");

            float timer = Latest.PhaseTimer;
            yaw = Flow.LocalInput.Yaw;
            pitch = Flow.LocalInput.Pitch;
            Vector2 mine = Me.Position;
            Vector2 foe = Foe.Position;
            SetKey(Key.I, true);
            _lookBurst = new Vector2(200f, 200f);
            yield return WaitSeconds(1f);
            SetKey(Key.I, false);
            Check(Mathf.Approximately(timer, Latest.PhaseTimer), "the match clock stops while settings is open");
            Check(Me.Position == mine && Foe.Position == foe, "neither monster moves while settings is open");
            Check(Mathf.Approximately(yaw, Flow.LocalInput.Yaw) && Mathf.Approximately(pitch, Flow.LocalInput.Pitch), "the view does not move while settings is open");

            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(GameObject.Find("Btn_CloseSettings") == null, "esc closes settings again");
            Check(Cursor.lockState == CursorLockMode.Locked, "the cursor locks again");
            yield return WaitSeconds(0.5f);
            Check(Latest.PhaseTimer < timer - 0.3f, "the match continues after settings closes");

            // The reassigned buttons really drive the game. The AI stands aside so it cannot interrupt.
            _brain.Passive = true;
            _forwardKey = Key.I;
            _actionOnRightButton = true;
            int building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            Check(Flow.LocalInput.PromptLabel(RebindSlot.Action) == Strings.MouseRight && Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Grab, "the assigned button is the action button, and beside a building it would grab: " + Flow.LocalInput.PromptLabel(RebindSlot.Action) + ", " + Ui.Offered);
            _leftButton = true;
            yield return null;
            yield return null;
            _leftButton = false;
            yield return WaitSeconds(0.1f);
            Check(Me.Grabbing == MonsterState.NoBuilding && Me.Held == MonsterState.NoBuilding, "the old action button does nothing");
            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            Check(Me.Grabbing != MonsterState.NoBuilding, "the assigned mouse button starts a grab");
            yield return PulseKey(Key.Q);
            yield return WaitSeconds(0.1f);
            Check(Me.Grabbing != MonsterState.NoBuilding || Me.Held != MonsterState.NoBuilding, "the old cancel key does nothing");
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding, 2f, "lifted");
            yield return WaitSeconds(0.2f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            Check(Flow.LocalInput.PromptLabel(RebindSlot.CancelGrab) == "F" && Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Pulling, "the assigned key is the cancel key while the pull is under way: " + Flow.LocalInput.PromptLabel(RebindSlot.CancelGrab) + ", " + Ui.Offered);
            yield return PulseKey(Key.F);
            yield return WaitUntil(() => Me.Grabbing == MonsterState.NoBuilding, 1f, "the grab ended");
            Check(Me.Held == MonsterState.NoBuilding, "the assigned cancel key stops a grab");
            yield return PulseKey(Key.G);
            yield return WaitSeconds(0.05f);
            Check(Me.DashCooldown > 0f, "the assigned dash key dashes");

            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "menu");
            Check(GameObject.Find("Slider_Sensitivity") == null, "settings closes on the way out");
            Flow.Settings.Save();
        }

        IEnumerator SettingsLoadScenario()
        {
            yield return WaitSeconds(1f);
            Check(Mathf.Abs(Flow.LocalInput.MouseSensitivity - SavedSensitivity) < 0.03f, "sensitivity survived the restart: " + Flow.LocalInput.MouseSensitivity);
            Check(Flow.LocalInput.InvertLook, "invert look survived the restart");
            Check(Mathf.Abs(AudioListener.volume - 0.5f) < 0.06f, "master volume survived the restart");
            Check(Mathf.Abs(Flow.Audio.MusicLevel - 0.25f) < 0.06f, "music volume survived the restart: " + Flow.Audio.MusicLevel);
            Check(Flow.LocalInput.KeyLabel(RebindSlot.Forward) == "I" && Flow.LocalInput.KeyLabel(RebindSlot.Action) == Strings.MouseRight
                && Flow.LocalInput.KeyLabel(RebindSlot.Dash) == "G" && Flow.LocalInput.KeyLabel(RebindSlot.CancelGrab) == "F"
                && Flow.LocalInput.KeyLabel(RebindSlot.Jump) == "V", "keys survived the restart");
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            Check(Mathf.Abs(MenuFind("Slider_Master").GetComponent<Slider>().value - 0.5f) < 0.06f, "the window shows the saved values");
            Check(ButtonLabel(RebindSlot.Forward) == "I", "the window shows the saved keys");
            yield return Screenshot("06-settings-after-restart");
        }

        IEnumerator WaitForGrabStart(float timeout)
        {
            yield return WaitUntil(() => Me.Grabbing != MonsterState.NoBuilding, timeout, "a grab begins");
        }

        IEnumerator WalkBeside(int building)
        {
            yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach - 0.4f, 25f, "building " + building);
            StopMoving();
            _lookHeight = SpecAt(building).Height * 0.5f;
            AimAt(Layout[building].Position);
            yield return WaitSeconds(0.45f);
        }

        IEnumerator GrabUiScenario(bool online)
        {
            if (online)
            {
                yield return WaitSeconds(1.5f);
                yield return JoinByAddress();
                yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            }
            else
            {
                yield return StartSingleAndFight();
            }

            yield return WaitSeconds(0.3f);
            string tag = online ? "client: " : string.Empty;
            string shot = online ? "02-client-" : "01-";
            int building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            Transform body = View.BuildingAt(building).transform;
            float homeY = body.position.y;
            Check(GameObject.Find("Hud_GrabRing") == null, tag + "no progress ring before a grab");

            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            Check(Me.Grabbing == building, tag + "the building under the crosshair is being pulled up");
            yield return WaitUntil(() => Me.GrabProgress >= 0.45f, 2f, "half way");
            Image ring = GameObject.Find("Hud_GrabRing").GetComponent<Image>();
            Check(ring.fillAmount > 0.3f && ring.fillAmount < 0.95f, tag + "the ring shows the progress: " + ring.fillAmount);
            Check(Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Pulling && GameObject.Find("Hud_Prompt") == null, tag + "the pull is shown by the ring alone, with no words under it: " + Ui.Offered);
            Check(body.position.y > homeY + 0.5f, tag + "the building lifts out of the ground: " + (body.position.y - homeY).ToString("F2"));
            yield return Screenshot(shot + "grab-progress-half");

            float cancelled = Me.GrabProgress;
            Log("pressing cancel at progress " + cancelled.ToString("F2"));
            yield return PulseKey(Key.Q);
            yield return WaitUntil(() => Me.Grabbing == MonsterState.NoBuilding, 1f, "the grab ended");
            Check(Me.Held == MonsterState.NoBuilding, tag + "cancelling leaves the hands empty");
            Check(View.IsStanding(building), tag + "the building stays standing");
            yield return WaitSeconds(0.3f);
            Check(Mathf.Abs(body.position.y - homeY) < 0.05f, tag + "the building settles back: " + (body.position.y - homeY).ToString("F2"));
            Check(GameObject.Find("Hud_GrabRing") == null, tag + "the ring disappears");
            yield return Screenshot(shot + "grab-cancelled");

            Vector2 before = Me.Position;
            Vector2 away = (Me.Position - Layout[building].Position).normalized;
            HoldMove(away);
            yield return WaitSeconds(0.25f);
            StopMoving();
            yield return WaitSeconds(0.25f);
            Check((Me.Position - before).magnitude > 1f, tag + "the monster can move at once after cancelling");

            yield return WalkBeside(building);
            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            float last = -1f;
            bool rising = true;
            float maxFill = 0f;
            float minFill = 1f;
            float highest = 0f;
            float lowestX = float.MaxValue;
            float highestX = float.MinValue;
            while (Me.Grabbing == building)
            {
                GameObject live = GameObject.Find("Hud_GrabRing");
                if (live != null)
                {
                    float fill = live.GetComponent<Image>().fillAmount;
                    rising &= fill >= last - 0.001f;
                    last = fill;
                    maxFill = Mathf.Max(maxFill, fill);
                    minFill = Mathf.Min(minFill, fill);
                }

                highest = Mathf.Max(highest, body.position.y - homeY);
                lowestX = Mathf.Min(lowestX, body.position.x);
                highestX = Mathf.Max(highestX, body.position.x);
                yield return null;
            }

            Log("ring " + minFill.ToString("F2") + " to " + maxFill.ToString("F2") + ", rise " + highest.ToString("F2") + ", shake " + (highestX - lowestX).ToString("F3"));
            Check(rising && minFill < 0.4f && maxFill > 0.85f, tag + "the ring fills steadily");
            Check(highest > 2f, tag + "the building keeps rising with the progress");
            Check(highestX - lowestX > 0.05f, tag + "the building shakes while it is pulled");
            yield return WaitUntil(() => Me.Held == building, 2f, "the same building was lifted");
            Check(Me.Held == building, tag + "the cancelled building can be grabbed again");
            yield return WaitSeconds(0.2f);
            Check(GameObject.Find("Hud_GrabRing") == null, tag + "the ring disappears after the lift");
        }

        IEnumerator MeasureBar(string name, System.Action<float> result)
        {
            yield return new WaitForEndOfFrame();
            Texture2D capture = ScreenCapture.CaptureScreenshotAsTexture();
            Image bar = GameObject.Find(name).GetComponent<Image>();
            var corners = new Vector3[4];
            ((RectTransform)bar.transform.parent).GetWorldCorners(corners);
            int y = Mathf.RoundToInt((corners[0].y + corners[2].y) * 0.5f);
            const int Samples = 200;
            int matching = 0;
            for (int i = 0; i < Samples; i++)
            {
                int x = Mathf.RoundToInt(Mathf.Lerp(corners[0].x, corners[2].x, (i + 0.5f) / Samples));
                Color pixel = capture.GetPixel(x, y);
                Vector3 difference = new Vector3(pixel.r - bar.color.r, pixel.g - bar.color.g, pixel.b - bar.color.b);
                if (difference.magnitude < 0.12f)
                {
                    matching++;
                }
            }

            Destroy(capture);
            result(matching / (float)Samples);
        }

        IEnumerator BarsScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.8f);

            float left = 0f;
            float right = 0f;
            float dash = 0f;
            yield return MeasureBar("Hud_Health0", value => left = value);
            yield return MeasureBar("Hud_Health1", value => right = value);
            yield return MeasureBar("Hud_Dash", value => dash = value);
            Log("full bars on screen: " + left + " " + right + " " + dash);
            Check(left > 0.96f && right > 0.96f, "full health bars fill their frames");
            Check(dash > 0.96f, "the ready dash bar fills its frame");
            yield return Screenshot("01-bars-full");

            GameSimulation sim = Flow.Session.Simulation;
            sim.Monsters[0].Health = 25f;
            sim.Monsters[1].Health = 60f;
            yield return WaitSeconds(0.2f);
            yield return MeasureBar("Hud_Health0", value => left = value);
            yield return MeasureBar("Hud_Health1", value => right = value);
            Log("damaged bars on screen: " + left + " " + right);
            Check(Mathf.Abs(left - 0.25f) < 0.04f, "the left bar shrinks to the real health: " + left);
            Check(Mathf.Abs(right - 0.6f) < 0.04f, "the right bar shrinks to the real health: " + right);
            yield return Screenshot("02-bars-damaged");

            yield return PulseKey(Key.LeftShift);
            yield return MeasureBar("Hud_Dash", value => dash = value);
            Log("dash bar after a dash: " + dash);
            Check(dash < 0.5f, "the dash bar empties after a dash: " + dash);
            yield return Screenshot("03-dash-bar-empty");
            yield return WaitSeconds(Flow.Config.DashCooldownSeconds + 0.2f);
            yield return MeasureBar("Hud_Dash", value => dash = value);
            Check(dash > 0.96f, "the dash bar refills: " + dash);
        }

        string HudName(int slot)
        {
            return GameObject.Find("Hud_Name" + slot).GetComponent<Text>().text;
        }

        void TypeInto(InputField field, string text)
        {
            foreach (char character in text)
            {
                field.ProcessEvent(new Event { type = EventType.KeyDown, character = character });
            }

            field.ForceLabelUpdate();
        }

        IEnumerator LeaveMatchToMenu()
        {
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && !Flow.Launcher.IsBusy && IsShown("Menu"), 8f, "menu");
            yield return WaitSeconds(0.2f);
        }

        IEnumerator NamesScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            var field = MenuFind("Field_PlayerName").GetComponent<InputField>();
            Check(field.text.Length == 0, "the name starts blank");
            CheckUiFitsScreen("menu with the name field");
            yield return Screenshot("01-name-field-blank");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(HudName(0).StartsWith(Strings.MonsterName0 + Strings.YouTag), "a blank name uses the slot default: " + HudName(0));
            Check(HudName(1).EndsWith(Strings.MonsterName1), "the AI keeps its default name: " + HudName(1));
            yield return Screenshot("02-default-names");
            yield return LeaveMatchToMenu();

            yield return ClickButton("Field_PlayerName");
            field = MenuFind("Field_PlayerName").GetComponent<InputField>();
            yield return WaitSeconds(0.1f);
            Check(EventSystem.current.currentSelectedGameObject == field.gameObject && field.isFocused, "clicking the name field focuses it");
            TypeInto(field, "abcdefghijklmnopqrst");
            yield return null;
            Check(field.text.Length == NetProtocol.MaxNameLength, "the field stops at the length limit: " + field.text);
            field.text = string.Empty;
            TypeInto(field, CustomName);
            yield return null;
            Check(field.text == CustomName, "the field accepts Korean text: " + field.text);
            yield return Screenshot("03-name-typed");
            EventSystem.current.SetSelectedGameObject(null);

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(HudName(0).StartsWith(CustomName + Strings.YouTag), "the HUD shows the entered name: " + HudName(0));
            Check(HudName(1).EndsWith(Strings.MonsterName1), "the AI still uses its default name");
            yield return Screenshot("04-custom-name-hud");
        }

        IEnumerator NamesLoadScenario()
        {
            yield return WaitSeconds(1f);
            var field = MenuFind("Field_PlayerName").GetComponent<InputField>();
            Check(field.text == CustomName, "the name survived the restart: " + field.text);
            yield return Screenshot("05-name-after-restart");
            field.text = string.Empty;
            yield return null;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(HudName(0).StartsWith(Strings.MonsterName0 + Strings.YouTag), "clearing the name brings the default back: " + HudName(0));
        }

        IEnumerator NetNamesScenario(bool isHost)
        {
            const string HostName = "방장괴수";
            const string ClientName = "손님괴수";
            const string RawName = "  Con\u0001trol\u0007NameThatIsTooLong ";
            const string CleanedName = "ControlNameT";
            Flow.Settings.PlayerName = isHost ? HostName : ClientName;
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitUntil(() => Flow.DisplayName(1) != Strings.MonsterName1, 5f, "the client's name");
            yield return WaitSeconds(0.5f);
            Check(Flow.DisplayName(0) == HostName, "slot 0 shows the host's name: " + Flow.DisplayName(0));
            Check(Flow.DisplayName(1) == ClientName, "slot 1 shows the client's name: " + Flow.DisplayName(1));
            string foeName = isHost ? ClientName : HostName;
            Check(HudName(1 - View.LocalSlot).Contains(foeName), "the opponent's name plate shows the other player's name: " + HudName(1 - View.LocalSlot));
            Check(HudName(View.LocalSlot).Contains(isHost ? HostName : ClientName), "the HUD shows my own name");
            yield return Screenshot(isHost ? "06-host-sees-names" : "07-client-sees-names");

            if (!isHost)
            {
                Flow.Session.SubmitRawNameForTesting(RawName);
            }

            yield return WaitUntil(() => Flow.DisplayName(1) == CleanedName, 5f, "the host cleaned the raw name");
            Check(Flow.DisplayName(1) == CleanedName, "the host removes control characters and limits the length: '" + Flow.DisplayName(1) + "'");
            yield return WaitSeconds(2f);
        }

        IEnumerator SpawnScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            var seen = new HashSet<Vector2>();
            yield return WaitSeconds(1f);
            for (int match = 1; match <= 4; match++)
            {
                yield return ClickButton("Btn_Single");
                yield return WaitUntil(() => View.InSession && View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 12f, "countdown " + match);
                yield return WaitSeconds(0.8f);
                Log("match " + match + " starts at " + Latest.Monster0.Position + " and " + Latest.Monster1.Position);
                CheckStartPlacement();
                seen.Add(Latest.Monster0.Position);
                yield return Screenshot("0" + match + "-start-view");
                yield return LeaveMatchToMenu();
            }

            Check(seen.Count >= 2, "new matches start from different places: " + seen.Count + " of 4");
        }

        IEnumerator FullscreenSaveScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            yield return ClickButton("Btn_ScreenMode");
            yield return WaitSeconds(1f);
            Check(Screen.fullScreenMode == FullScreenMode.FullScreenWindow && Flow.Settings.ScreenMode == ScreenMode.Fullscreen, "the game covers the screen before quitting");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.2f);
        }

        IEnumerator FullscreenLoadScenario()
        {
            yield return WaitSeconds(1.5f);
            Check(Flow.Settings.ScreenMode == ScreenMode.Fullscreen, "the full screen choice was saved: " + Flow.Settings.ScreenMode);
            Check(Screen.fullScreenMode == FullScreenMode.FullScreenWindow, "full screen survived the restart: " + Screen.fullScreenMode);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            Check(ButtonText("Btn_ScreenMode") == Strings.ScreenFullscreen, "the window shows full screen after the restart");
            yield return Screenshot("10-fullscreen-after-restart");

            // One more press: round to a window again.
            yield return ClickButton("Btn_ScreenMode");
            yield return WaitSeconds(0.8f);
            Check(Screen.fullScreenMode == FullScreenMode.Windowed && Flow.Settings.ScreenMode == ScreenMode.Windowed, "the game returns to a window");
        }

        IEnumerator DisplayModeScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            Resolution desktop = Screen.currentResolution;
            System.Func<string> mode = () => ButtonText("Btn_ScreenMode");
            Check(Screen.fullScreenMode == FullScreenMode.Windowed && mode() == Strings.ScreenWindowed, "the game starts in a window and says so: " + mode());

            // Two modes, in the order a press steps through them: window, full screen (2026-11-30: the
            // borderless window between them is gone, full screen being that window now).
            Check(GameObject.Find("Btn_ScreenMode_1") != null && GameObject.Find("Btn_ScreenMode_2") == null, "the screen mode row offers two choices, a window and full screen");
            yield return ClickButton("Btn_ScreenMode");
            yield return WaitSeconds(1.5f);

            // Full screen is a borderless window over the desktop, never exclusive full screen (2026-11-30):
            // changing in or out of exclusive mode froze or crashed the game under Direct3D 12.
            Check(Screen.fullScreenMode == FullScreenMode.FullScreenWindow && mode() == Strings.ScreenFullscreen && Flow.Settings.ScreenMode == ScreenMode.Fullscreen, "the first press covers the whole screen with a borderless window, not exclusive full screen: " + Screen.fullScreenMode + ", " + mode());
            Check(Screen.width == desktop.width && Screen.height == desktop.height, "full screen uses the desktop size: " + Screen.width + "x" + Screen.height);
            CheckUiFitsScreen("settings in full screen");
            yield return Screenshot("07b-settings-fullscreen");

            yield return ClickButton("Btn_ScreenMode");
            yield return WaitSeconds(1.5f);
            Check(Screen.fullScreenMode == FullScreenMode.Windowed && mode() == Strings.ScreenWindowed, "the second press is back to a window: " + Screen.fullScreenMode);
            Check(Screen.width < desktop.width && Screen.height < desktop.height, "the window is smaller than the desktop: " + Screen.width + "x" + Screen.height);

            foreach ((int width, int height) in new[] { (1024, 768), (1720, 720) })
            {
                yield return SetWindow(width, height);
                CheckUiFitsScreen("settings at " + width + "x" + height);
                yield return Screenshot("08-settings-" + width);
                yield return ClickButton("Btn_CloseSettings");
                yield return WaitSeconds(0.2f);
                CheckUiFitsScreen("menu at " + width + "x" + height);
                yield return ClickButton("Btn_Single");
                yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
                yield return WaitSeconds(0.9f);
                CheckUiFitsScreen("HUD at " + width + "x" + height);
                yield return Screenshot("09-hud-" + width);
                yield return LeaveMatchToMenu();
                yield return ClickButton("Btn_Settings");
                yield return WaitSeconds(0.1f);
            }
        }

        static Rect ScreenRect(string name)
        {
            var corners = new Vector3[4];
            MenuFind(name).GetComponent<RectTransform>().GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        Rect MonsterScreenRect(MonsterView monster)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            foreach (Renderer part in monster.Renderers)
            {
                Bounds local = part.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 screen = View.MainCamera.WorldToScreenPoint(part.transform.TransformPoint(corner));
                    min = Vector2.Min(min, screen);
                    max = Vector2.Max(max, screen);
                }
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        IEnumerator UiLayoutScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);

            TurnMenuTo("Btn_Play");
            // Story 050: home has the monster on its podium in the middle, who is playing at the top left,
            // the gems and the settings at the top right, the shop, dress-up and the achievements down the
            // left, the battle pass at the foot of them, and the mode and play at the bottom right.
            foreach (string name in new[] { "Btn_Play", "Btn_Profile", "Btn_Gems", "Btn_HomeSettings", "Btn_Shop", "Btn_Customize", "Btn_Achievements", "Btn_BattlePass", "Btn_ModeChip" })
            {
                Rect box = ScreenRect(name);
                Check(box.xMin >= 0f && box.xMax <= Screen.width && box.yMin >= 0f && box.yMax <= Screen.height, name + " is inside the screen: " + box);
            }

            Rect playBox = ScreenRect("Btn_Play");
            Check(playBox.center.x > Screen.width * 0.7f && playBox.yMax < Screen.height * 0.35f, "play is at the foot, on the right: " + playBox);
            Check(ScreenRect("Btn_Shop").xMax < Screen.width * 0.3f && Mathf.Abs(ScreenRect("Btn_Stage").center.x - (Screen.width * 0.5f)) < Screen.width * 0.02f, "the ways on are at the left, the monster in the middle");

            // Since story 026 the highlight can be steered, but only along links the game works out itself.
            int automatic = 0;
            foreach (Selectable selectable in Resources.FindObjectsOfTypeAll<Selectable>())
            {
                automatic += selectable.navigation.mode == Navigation.Mode.Explicit ? 0 : 1;
            }

            Check(automatic == 0, "every control takes its neighbours from the game, not from Unity's guess; others: " + automatic);

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            yield return ClickSlider("Slider_Master", 0.5f);
            yield return null;
            yield return null;
            Check(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == null, "a control clicked with the mouse does not keep the highlight");
            var master = MenuFind("Slider_Master").GetComponent<Slider>();
            float volume = master.value;
            yield return PulseKey(Key.RightArrow);
            yield return PulseKey(Key.D);
            Check(Mathf.Approximately(volume, master.value), "movement keys do not change a focused slider");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.1f);

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            float roadYaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.8f);

            foreach ((int width, int height) in new[] { (1280, 720), (1920, 1080) })
            {
                yield return SetWindow(width, height);
                yield return WaitSeconds(0.3f);
                Rect monster = MonsterScreenRect(View.Monsters[View.LocalSlot]);
                Rect dash = ((RectTransform)GameObject.Find("Hud_Dash").transform.parent).rect;
                var corners = new Vector3[4];
                ((RectTransform)GameObject.Find("Hud_Dash").transform.parent).GetWorldCorners(corners);
                Check(corners[2].x <= monster.xMin, "the dash bar stays clear of the monster at " + width + "x" + height + ": " + corners[2].x + " vs " + monster.xMin);
                Check(dash.width > 0f, "the dash bar has a size");
                yield return Screenshot("10-hud-layout-" + width);
            }

            yield return SetWindow(1280, 720);
            Check(GameObject.Find("Hud_Hints") == null && GameObject.Find("Hud_ControlsHint") == null, "the controls panel is gone from the HUD");
            yield return Screenshot("11-hud-without-hint");

            // The winner camera can take a while to settle; the next round of the set waits for it.
            HoldResults(ResultHoldSeconds);
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(1.2f);
            float fullOrbit = new Vector2(View.CameraRig.OutroOrbitRadius, View.CameraRig.OutroHeight - View.CameraRig.OutroLookHeight).magnitude;
            yield return WaitUntil(() => View.CameraRig.CurrentFollowDistance >= fullOrbit - 0.05f, 14f, "the winner camera has a clear view");
            Rect winner = MonsterScreenRect(View.Monsters[View.LocalSlot]);
            var detailCorners = new Vector3[4];
            // Between rounds the foot holds only the count to the next round (story 053).
            float buttonsTop = ScreenRect("Result_NextRound").yMax;
            Log("winner spans " + winner.yMin + " to " + winner.yMax + ", buttons top " + buttonsTop);
            Check(buttonsTop <= winner.yMin + 12f, "the result buttons stay below the winner");
            foreach (Text text in GameObject.Find("Result").GetComponentsInChildren<Text>())
            {
                // The count to the next round stands in the row of buttons, so it is measured with them.
                if (text.GetComponentInParent<Button>() == null && text.name != "Result_NextRoundText" && text.fontSize >= 44 && text.text.Length > 0)
                {
                    text.rectTransform.GetWorldCorners(detailCorners);
                    float textBottom = text.rectTransform.position.y - (text.preferredHeight * text.rectTransform.lossyScale.y * 0.5f);
                    Check(textBottom >= winner.yMax - 12f, "'" + text.fontSize + "pt' result text stays above the winner");
                }
            }

            yield return Screenshot("12-result-layout");
        }

        /// <summary>Touches no devices: records what real hardware does to the game.</summary>
        IEnumerator RealObserveScenario()
        {
            foreach (InputDevice device in InputSystem.devices)
            {
                Log("device " + device.displayName + " layout=" + device.layout + " enabled=" + device.enabled);
            }

            float end = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < end)
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                var pad = Gamepad.current;
                string state = "state=" + Flow.State + " inSession=" + View.InSession;
                if (View.InSession && View.HasSnapshot)
                {
                    state += " phase=" + Latest.MatchPhase + " pos=" + Me.Position + " yaw=" + Flow.LocalInput.Yaw.ToString("F0") + " pitch=" + Flow.LocalInput.Pitch.ToString("F0") + " held=" + Me.Held + " grabbing=" + Me.Grabbing;
                }

                state += " keyW=" + (keyboard != null && keyboard.wKey.isPressed) + " keyEsc=" + (keyboard != null && keyboard.escapeKey.isPressed) + " keyE=" + (keyboard != null && keyboard.eKey.isPressed);
                state += " mouseL=" + (mouse != null && mouse.leftButton.isPressed) + " focused=" + Application.isFocused;
                if (pad != null)
                {
                    state += " pad=" + pad.displayName + " left=" + pad.leftStick.ReadValue() + " right=" + pad.rightStick.ReadValue() + " rt=" + pad.rightTrigger.ReadValue().ToString("F2");
                }

                Log(state);
                yield return WaitSeconds(0.5f);
            }
        }

        IEnumerator HudScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 25f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);

            Check(GameObject.Find("Hud_Crosshair") != null, "HUD shows the crosshair");
            // Story 103: no map, no tag or arrow over the opponent.
            foreach (string name in new[] { "Hud_Minimap", "Hud_MinimapRim", "Hud_FoeMarker", "Hud_FoeArrow" })
            {
                Check(GameObject.Find(name) == null, "HUD has no " + name);
            }

            Check(GameObject.Find("Hud_Prompt") == null && GameObject.Find("Hud_PromptPlate") == null, "nothing on the HUD tells the player which button to press (story 034)");

            CheckUiFitsScreen("back-view HUD");
            yield return Screenshot("01-hud-1280x720");

            // With the opponent behind, nothing on the screen points at it (story 103).
            Vector2 toFoe = Foe.Position - Me.Position;
            _lookBurst = new Vector2((Mathf.DeltaAngle(Flow.LocalInput.Yaw, (Mathf.Atan2(toFoe.x, toFoe.y) * Mathf.Rad2Deg) + 180f)) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.25f);
            Check(GameObject.Find("Hud_FoeMarker") == null && GameObject.Find("Hud_FoeArrow") == null, "no tag or arrow shows where the opponent is behind the view");
            yield return Screenshot("02-opponent-behind");

            yield return SetWindow(1920, 1080);
            CheckUiFitsScreen("back-view HUD at large size");
            yield return Screenshot("03-hud-1920x1080");
            yield return SetWindow(1280, 720);

            int building = NearestStanding();
            yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach - 0.4f, 15f, "nearest building");
            AimAt(Layout[building].Position);
            yield return WaitSeconds(0.4f);
            Check(Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Grab && Ui.OfferedBuilding >= 0, "near a building a click would pull one up, and that building is lit: " + Ui.Offered + " " + Ui.OfferedBuilding);
            yield return Screenshot("04-grab-prompt");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding || Latest.MatchPhase != MatchPhase.Fighting, 4f, "lifted");
            yield return WaitSeconds(0.2f);
            if (Me.Held != MonsterState.NoBuilding)
            {
                Check(Ui.Offered == SkylineSquabble.UI.GameUI.OfferedAction.Throw, "while carrying a click would throw: " + Ui.Offered);
            }

            // A building thrown by the opponent comes with no warning sign (story 103): the sky is looked at.
            yield return WaitUntil(() => View.ActiveThrowCount > 0 || Latest.MatchPhase != MatchPhase.Fighting, 70f, "a building thrown by the opponent");
            if (View.ActiveThrowCount > 0)
            {
                Check(GameObject.Find("Hud_ThreatSign") == null && GameObject.Find("Hud_ThreatLabel") == null && GameObject.Find("Hud_ThreatArrow") == null, "no warning sign or arrow for an incoming building");
                yield return Screenshot("05-incoming-no-warning");
            }
            else
            {
                Fail("no building was thrown before the match ended");
            }
        }
    }
}
#endif
