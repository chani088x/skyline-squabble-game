#if AUTOTEST
using System.Collections;
using System.Linq;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks jumping, camera zoom and lock-on by driving the real input devices.</summary>
    public sealed partial class AutoPlayDriver
    {
        const float SavedZoomNotchesFromClosest = 4f;

        int _jumpEvents;
        int _airJumpEvents;
        int _landEvents;
        int _airDashEvents;

        void CountMoveEvents(SimEvent simEvent)
        {
            if (simEvent.Monster != View.LocalSlot)
            {
                return;
            }

            MonsterState me = Flow.Session.Simulation.Monsters[View.LocalSlot];
            switch (simEvent.Kind)
            {
                case SimEventKind.Jumped:
                    _jumpEvents++;
                    _airJumpEvents += simEvent.Value > 0.5f ? 1 : 0;
                    break;
                case SimEventKind.Landed:
                    _landEvents++;
                    break;
                case SimEventKind.Dashed:
                    _airDashEvents += me.IsAirborne ? 1 : 0;
                    break;
            }
        }

        IEnumerator PulseMiddleMouse()
        {
            _middleButton = true;
            yield return null;
            yield return null;
            _middleButton = false;
            yield return null;
            yield return null;
        }

        /// <summary>Turns the mouse wheel; positive notches roll it away from the player.</summary>
        IEnumerator ScrollNotches(int notches)
        {
            for (int i = 0; i < Mathf.Abs(notches); i++)
            {
                _scrollBurst = Mathf.Sign(notches) * 120f;
                yield return null;
                yield return null;
            }
        }

        IEnumerator StartPassiveSingle()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.3f);
        }

        /// <summary>
        /// Stands the local monster on a road and looks along it, so nothing blocks the camera: the way it faces
        /// rounded to the road, or the way given (which way it faces at the start comes with its random spawn).
        /// </summary>
        IEnumerator StandInTheOpen(Vector2? facing = null)
        {
            MonsterState me = Flow.Session.Simulation.Monsters[View.LocalSlot];
            me.Position = new Vector2(CityLayout.NearestRoad(me.Position.x), CityLayout.NearestRoad(me.Position.y));
            float roadYaw = facing.HasValue ? Mathf.Atan2(facing.Value.x, facing.Value.y) * Mathf.Rad2Deg : Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
            _lookTarget = null;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw), -Flow.LocalInput.Pitch) / Flow.LocalInput.MouseSensitivity;
            yield return WaitSeconds(0.9f);
        }

        IEnumerator JumpScenario()
        {
            yield return StartPassiveSingle();
            GameConfig config = Flow.Config;
            MonsterState me = Flow.Session.Simulation.Monsters[View.LocalSlot];
            Animator animator = MyView.Animator;
            View.EventRaised += CountMoveEvents;
            yield return StandInTheOpen();

            Check(Flow.LocalInput.KeyLabel(RebindSlot.Jump) == "Space", "jump is on Space by default: " + Flow.LocalInput.KeyLabel(RebindSlot.Jump));
            Check(Flow.LocalInput.KeyLabel(RebindSlot.Dash).Contains("Shift"), "dash is on Left Shift by default: " + Flow.LocalInput.KeyLabel(RebindSlot.Dash));

            // A held jump goes to full height.
            float fullApex = config.JumpSpeed * config.JumpSpeed / (2f * config.JumpGravity);
            float cameraBase = View.MainCamera.transform.position.y;
            float apex = 0f;
            float viewApex = 0f;
            float cameraApex = cameraBase;
            bool sawAirState = false;
            bool pictured = false;
            SetKey(Key.Space, true);
            yield return WaitUntil(() => me.IsAirborne, 1f, "took off");
            while (me.IsAirborne)
            {
                apex = Mathf.Max(apex, me.Height);
                viewApex = Mathf.Max(viewApex, MyView.transform.position.y);
                cameraApex = Mathf.Max(cameraApex, View.MainCamera.transform.position.y);
                sawAirState |= InState(animator, 0, MonsterView.AirborneState);
                if (!pictured && me.VerticalSpeed <= 0f)
                {
                    pictured = true;
                    yield return Screenshot("01-jump-apex");
                }

                yield return null;
            }

            SetKey(Key.Space, false);
            yield return WaitSeconds(0.4f);
            Log("held jump apex " + apex + " of " + fullApex + ", drawn " + viewApex + ", camera rose " + (cameraApex - cameraBase));
            Check(apex > fullApex * 0.86f && apex < fullApex * 1.02f, "a held jump reaches full height: " + apex + " of " + fullApex);
            Check(viewApex > apex * 0.8f, "the monster is drawn in the air: " + viewApex);
            Check(sawAirState, "the Animator enters the airborne state");
            Check(cameraApex - cameraBase > 1.5f, "the camera rises with the jump: " + (cameraApex - cameraBase));
            Check(_jumpEvents == 1 && _landEvents == 1, "one jump and one landing were reported: " + _jumpEvents + "/" + _landEvents);
            Check(MyView.LandCount == 1 && Mathf.Approximately(MyView.transform.position.y, 0f), "the monster is back on the ground and squashed once: " + MyView.LandCount);
            Check(InState(animator, 0, MonsterView.LocomotionState), "the Animator returns to locomotion after landing");

            // A tap makes a short hop.
            float tapApex = 0f;
            yield return PulseKey(Key.Space);
            float tapEnd = Time.realtimeSinceStartup + 2f;
            while ((me.IsAirborne || tapApex <= 0f) && Time.realtimeSinceStartup < tapEnd)
            {
                tapApex = Mathf.Max(tapApex, me.Height);
                yield return null;
            }

            yield return WaitSeconds(0.3f);
            Check(tapApex > 0.2f && tapApex < apex * 0.6f, "a tap makes a much lower hop: " + tapApex + " against " + apex);

            // A second press in the air jumps again, a third does nothing.
            int jumpsBefore = _jumpEvents;
            float doubleApex = 0f;
            SetKey(Key.Space, true);
            yield return WaitUntil(() => me.IsAirborne, 1f, "took off for the double jump");
            yield return WaitUntil(() => me.VerticalSpeed <= 2f, 2f, "top of the first jump");
            SetKey(Key.Space, false);
            yield return null;
            yield return null;
            SetKey(Key.Space, true);
            yield return null;
            yield return null;
            yield return WaitUntil(() => me.VerticalSpeed <= 2f, 2f, "top of the second jump");
            doubleApex = me.Height;
            yield return Screenshot("02-double-jump");
            SetKey(Key.Space, false);
            yield return null;
            yield return null;
            yield return PulseKey(Key.Space);
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed after the double jump");
            yield return WaitSeconds(0.3f);
            Check(doubleApex > fullApex * 1.4f, "the second jump adds height: " + doubleApex + " against " + fullApex);
            Check(_jumpEvents - jumpsBefore == 2 && _airJumpEvents == 1, "exactly one extra jump is allowed in the air: " + (_jumpEvents - jumpsBefore) + " jumps, " + _airJumpEvents + " in the air");

            // Dashing works in the air.
            yield return WaitSeconds(config.DashCooldownSeconds);
            Vector2 before = me.Position;
            SetKey(Key.W, true);
            SetKey(Key.Space, true);
            yield return WaitUntil(() => me.IsAirborne, 1f, "took off for the air dash");
            yield return WaitSeconds(0.15f);
            yield return PulseKey(Key.LeftShift);
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed after the air dash");
            SetKey(Key.Space, false);
            SetKey(Key.W, false);
            yield return WaitSeconds(0.3f);
            Check(_airDashEvents == 1, "a dash in the air is accepted: " + _airDashEvents);
            Check((me.Position - before).magnitude > config.DashSpeed * config.DashSeconds, "the air dash carried the monster forward: " + (me.Position - before).magnitude);

            // No jumping while pulling a building up, and no pulling one up from the air.
            int target = NearestStanding(BuildingSize.Large);
            yield return WalkUntil(() => Layout[target].Position, () => EdgeDistance(target) <= Reach - 0.2f, 20f, "large building");
            AimAt(Layout[target].Position);
            yield return WaitSeconds(0.5f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => me.Action == MonsterAction.Grabbing, 1f, "grab started");
            jumpsBefore = _jumpEvents;
            yield return PulseKey(Key.Space);
            yield return WaitSeconds(0.2f);
            Check(me.Action == MonsterAction.Grabbing && !me.IsAirborne && _jumpEvents == jumpsBefore, "jump is refused while pulling a building up");
            yield return PulseKey(Key.Q);
            yield return WaitUntil(() => me.Action == MonsterAction.Free, 1f, "grab cancelled");
            yield return WaitSeconds(0.3f);
            SetKey(Key.Space, true);
            yield return WaitUntil(() => me.IsAirborne, 1f, "took off beside the building");
            yield return PulseLeftMouse();
            yield return null;
            Check(me.Action == MonsterAction.Free && me.GrabTarget == MonsterState.NoBuilding && me.IsAirborne, "a building cannot be pulled up from the air");
            SetKey(Key.Space, false);
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed beside the building");
            yield return WaitSeconds(0.3f);
            yield return Screenshot("03-after-jumps");
            View.EventRaised -= CountMoveEvents;
        }

        IEnumerator ZoomScenario()
        {
            yield return StartPassiveSingle();
            GameCamera rig = View.CameraRig;
            yield return StandInTheOpen();

            Check(Mathf.Approximately(rig.ZoomFactor, 1f), "the camera starts at the default distance: " + rig.ZoomFactor);
            float baseDistance = rig.CurrentFollowDistance;
            Log("default follow distance " + baseDistance);
            yield return Screenshot("01-zoom-default");

            yield return ScrollNotches(3);
            yield return WaitSeconds(0.8f);
            Check(Mathf.Abs(rig.ZoomFactor - (1f - (3f * rig.ZoomStep))) < 0.001f, "three notches forward zoom in three steps: " + rig.ZoomFactor);
            Check(Mathf.Abs(rig.ShownZoom - rig.ZoomFactor) < 0.01f, "the view eases to the chosen zoom: " + rig.ShownZoom);
            Check(rig.CurrentFollowDistance < baseDistance * 0.75f, "the camera moved closer: " + rig.CurrentFollowDistance + " from " + baseDistance);
            yield return Screenshot("02-zoom-in");

            yield return ScrollNotches(-14);
            yield return WaitSeconds(1.6f);
            Check(Mathf.Approximately(rig.ZoomFactor, rig.MaxZoomFactor), "zooming out stops at the limit: " + rig.ZoomFactor);
            Check(rig.CurrentFollowDistance > baseDistance * 1.3f, "the camera moved away: " + rig.CurrentFollowDistance + " from " + baseDistance);
            yield return Screenshot("03-zoom-out");

            yield return ScrollNotches(30);
            yield return WaitSeconds(1.2f);
            Check(Mathf.Approximately(rig.ZoomFactor, rig.MinZoomFactor), "zooming in stops at the limit: " + rig.ZoomFactor);
            Check(rig.CurrentFollowDistance < baseDistance * 0.62f, "the closest view is much closer: " + rig.CurrentFollowDistance);
            yield return Screenshot("04-zoom-closest");

            Flow.SetSettingsOpen(true);
            yield return ScrollNotches(-3);
            yield return WaitSeconds(0.2f);
            Flow.SetSettingsOpen(false);
            yield return WaitSeconds(0.2f);
            Check(Mathf.Approximately(rig.ZoomFactor, rig.MinZoomFactor), "the wheel does nothing while input is suspended: " + rig.ZoomFactor);

            yield return ScrollNotches(-(int)SavedZoomNotchesFromClosest);
            yield return WaitSeconds(0.5f);
            float expected = rig.MinZoomFactor + (SavedZoomNotchesFromClosest * rig.ZoomStep);
            Check(Mathf.Abs(rig.ZoomFactor - expected) < 0.001f, "the zoom to keep is set: " + rig.ZoomFactor);
            Check(Mathf.Abs(Flow.Settings.CameraZoom - expected) < 0.001f && Mathf.Abs(GameSettings.Load().CameraZoom - expected) < 0.001f, "the zoom is saved as it changes: " + GameSettings.Load().CameraZoom);
        }

        IEnumerator ZoomLoadScenario()
        {
            yield return WaitSeconds(1f);
            GameCamera rig = View.CameraRig;
            float expected = rig.MinZoomFactor + (SavedZoomNotchesFromClosest * rig.ZoomStep);
            Check(Mathf.Abs(rig.ZoomFactor - expected) < 0.001f, "the zoom survived the restart: " + rig.ZoomFactor + " expected " + expected);
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return StandInTheOpen();
            Check(Mathf.Abs(rig.ShownZoom - expected) < 0.02f, "the match is drawn at the saved zoom: " + rig.ShownZoom);
            yield return Screenshot("05-zoom-after-restart");
        }

        float YawTo(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            return Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;
        }

        float YawErrorTo(Vector2 point)
        {
            return Mathf.Abs(Mathf.DeltaAngle(Flow.LocalInput.Yaw, YawTo(Me.Position, point)));
        }

        static bool IsShown(string objectName)
        {
            // A setting on another tab of the open settings window counts as shown: its tab is opened to look.
            // So does a line of the result's window (story 051): the window is opened to look.
            GameUI ui = FindAnyObjectByType<GameUI>();
            ui?.ShowSettingsTabOf(objectName);
            ui?.ShowResultDetailsOf(objectName);
            GameObject found = GameObject.Find(objectName);
            return found != null && found.activeInHierarchy;
        }

        /// <summary>Two machines: each jumps and must see both monsters leave the ground.</summary>
        IEnumerator NetJumpScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);

            Check(!Flow.Defence.Deployed && Flow.Defence.Tanks.All(tank => !tank.gameObject.activeInHierarchy), "the defence force is left out of this check, as the driver asks (it takes part in LAN matches since story 073)");
            int mine = View.LocalSlot;
            float myApex = 0f;
            float theirApex = 0f;
            float watchUntil = Time.realtimeSinceStartup + 8f;
            bool pressed = false;
            bool pictured = false;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                if (!pressed && Time.realtimeSinceStartup > watchUntil - (isHost ? 7f : 4f))
                {
                    pressed = true;
                    SetKey(Key.Space, true);
                }

                myApex = Mathf.Max(myApex, View.Monsters[mine].Height);
                theirApex = Mathf.Max(theirApex, View.Monsters[1 - mine].Height);
                if (!pictured && View.Monsters[mine].Height > 3f)
                {
                    pictured = true;
                    yield return Screenshot(isHost ? "06-host-jumps" : "07-client-jumps");
                }

                yield return null;
            }

            SetKey(Key.Space, false);
            float fullApex = Flow.Config.JumpSpeed * Flow.Config.JumpSpeed / (2f * Flow.Config.JumpGravity);
            Log("apex seen: mine " + myApex + ", theirs " + theirApex + ", full " + fullApex);
            Check(myApex > fullApex * 0.8f, "my own jump is drawn at full height: " + myApex);
            Check(theirApex > fullApex * 0.8f, "the other player's jump is drawn at full height: " + theirApex);
            Check(View.Monsters[mine].Height < 0.01f && View.Monsters[1 - mine].Height < 0.01f, "both monsters are back on the ground");
            yield return WaitSeconds(1.5f);
        }
    }
}
#endif
