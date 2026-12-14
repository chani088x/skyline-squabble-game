#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 072: lock-on is gone, and touch and the gamepad get an aim assist. The view is swept across a
    /// standing opponent at a steady pace with a finger, the stick or the mouse, and every frame's turn is
    /// written down (the stick's per second, as it turns by time, the others' per frame): inside the zone
    /// round the body a finger turns at half pace and the stick at 0.7, the mouse at full pace. No picture
    /// is taken during the sweep: the frame that takes one is long. Then the opponent walks across the crosshair with nothing pressed: the view
    /// follows 35% of it on touch, 20% on the pad, none with the mouse.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far either side of the opponent the sweep starts and ends, in degrees.</summary>
        const float SweepDegrees = 25f;

        /// <summary>How far off the expected share a measured one may be.</summary>
        const float AssistTolerance = 0.12f;

        IEnumerator AimAssistScenario(LookDevice device)
        {
            yield return StartPassiveSingle();
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = sim.Monsters[View.LocalSlot];
            MonsterState foe = sim.Monsters[1 - View.LocalSlot];
            LocalPlayerInput input = Flow.LocalInput;
            AimAssistSettings settings = input.Assist;
            Check(settings != null, "the input has its aim assist settings");
            if (settings == null)
            {
                yield break;
            }

            Check(device != LookDevice.Touch || input.TouchMode, "the game is on the on-screen controller");
            yield return StandInTheOpen();

            // The opponent 40 m down the road, where nothing stands between.
            Vector2 here = me.Position;
            float limit = Flow.Config.ArenaHalfSize - 30f;
            Vector2 along = here.x + 40f < limit ? Vector2.right : Vector2.left;
            Vector2 across = new Vector2(-along.y, along.x);
            foe.Position = here + (along * 40f);
            yield return WaitSeconds(0.6f);

            // The old lock-on buttons do nothing now.
            float yawBefore = input.Yaw;
            if (device == LookDevice.Mouse)
            {
                yield return PulseMiddleMouse();
            }
            else if (device == LookDevice.Pad)
            {
                yield return PadPress(GamepadButton.RightStick);
            }

            yield return WaitSeconds(0.3f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yawBefore, input.Yaw)) < 0.5f && GameObject.Find("Hud_LockRing") == null && GameObject.Find("Touch_Lock") == null,
                "the old lock-on button turns nothing and nothing shows a lock");

            // The sweep: from one side of the opponent to the other at a steady pace, level with its body.
            yield return FaceFoe(-SweepDegrees);
            var turns = new List<(bool InZone, float Turn)>(400);
            float previous = input.Yaw;
            float started = Time.realtimeSinceStartup;
            bool seenZone = false;
            while (Time.realtimeSinceStartup - started < 8f)
            {
                Push(device, true);
                yield return null;
                float turn = Mathf.DeltaAngle(previous, input.Yaw);
                previous = input.Yaw;
                turns.Add((input.AimAssisted, device == LookDevice.Pad ? turn / Mathf.Max(Time.deltaTime, 0.0001f) : turn));
                seenZone |= input.AimAssisted;
                if (BearingOffFoe() > SweepDegrees)
                {
                    break;
                }
            }

            Push(device, false);
            yield return WaitSeconds(0.3f);
            (float inside, int insideFrames) = MeanTurn(turns, true);
            (float outside, int outsideFrames) = MeanTurn(turns, false);
            float expected = AimAssist.TurnScale(device, true, settings);
            float ratio = outside > 0.0001f ? inside / outside : 0f;
            string unit = device == LookDevice.Pad ? " deg a second" : " deg a frame";
            Log("[aim-assist] " + Name(device) + " sweep: " + turns.Count + " frames, inside the zone " + insideFrames + " at " + inside.ToString("F3") + unit + ", outside " + outsideFrames
                + " at " + outside.ToString("F3") + ", ratio " + ratio.ToString("F2") + " (expected " + expected.ToString("F2") + ")");
            Check(seenZone && insideFrames >= 5 && outsideFrames >= 5, "the sweep crossed the zone round the opponent: " + insideFrames + " frames in it, " + outsideFrames + " out");
            Check(Mathf.Abs(ratio - expected) <= AssistTolerance, Name(device) + ": turning slows to " + ratio.ToString("F2") + " of its pace over the opponent (expected " + expected.ToString("F2") + ")");

            // The follow: the crosshair on the opponent and nothing pressed, the opponent walks 4 m across.
            // The share is of its move as the player's monster sees it, which is how the view follows it.
            yield return FaceFoe(0f);
            yield return WaitSeconds(0.4f);
            Check(input.AimAssisted, "facing the opponent, the crosshair is in the zone");
            yield return Screenshot("01-" + Name(device) + "-crosshair-in-the-zone");
            yield return WaitSeconds(0.2f);
            float yawStart = input.Yaw;
            float bearingStart = BearingFromMeToFoe();
            Vector2 from = foe.Position;
            const int Steps = 60;
            for (int step = 1; step <= Steps; step++)
            {
                foe.Position = from + (across * (4f * step / Steps));
                yield return null;
            }

            yield return WaitSeconds(0.6f);
            float moved = Mathf.DeltaAngle(bearingStart, BearingFromMeToFoe());
            float followed = Mathf.DeltaAngle(yawStart, input.Yaw);
            float share = Mathf.Abs(moved) > 0.01f ? followed / moved : 0f;
            float wanted = AimAssist.FollowShare(device, settings);
            Log("[aim-assist] " + Name(device) + " follow: the opponent moved " + moved.ToString("F2") + " deg across, the view turned " + followed.ToString("F2") + ", share " + share.ToString("F2") + " (expected " + wanted.ToString("F2") + ")");
            Check(Mathf.Abs(moved) > 3f, "the opponent moved across the view: " + moved.ToString("F1") + " deg");
            Check(Mathf.Abs(share - wanted) <= AssistTolerance, Name(device) + ": the view follows " + share.ToString("F2") + " of the opponent's move (expected " + wanted.ToString("F2") + ")");
            yield return Screenshot("02-" + Name(device) + "-after-the-follow");

            // With lock-on gone, the screen's marker and the map's red dot are about the nearest opponent.
            Check(View.FoeSlot == 1 - View.LocalSlot, "the screen's marker is about the only opponent");
        }

        static string Name(LookDevice device)
        {
            return device.ToString().ToLowerInvariant();
        }

        /// <summary>Holds the device's turn to the right at a steady pace, or lets go.</summary>
        void Push(LookDevice device, bool on)
        {
            const float DegreesAFrame = 0.5f;
            LocalPlayerInput input = Flow.LocalInput;
            switch (device)
            {
                case LookDevice.Touch:
                    if (on)
                    {
                        float degreesPerScreenHeight = input.TouchDegreesPerScreenHeight * input.MouseSensitivity / GameSettings.DefaultSensitivity;
                        input.Touch.AddLook(new Vector2(DegreesAFrame / degreesPerScreenHeight, 0f));
                    }

                    break;

                case LookDevice.Pad:
                    _padState.rightStick = on ? new Vector2(0.5f, 0f) : Vector2.zero;
                    SendPad();
                    break;

                default:
                    _lookBurst = on ? new Vector2(DegreesAFrame / input.MouseSensitivity, 0f) : Vector2.zero;
                    break;
            }
        }

        /// <summary>Turns the view to the opponent's body, then the given degrees to its left (negative) or right.</summary>
        IEnumerator FaceFoe(float offsetDegrees)
        {
            LocalPlayerInput input = Flow.LocalInput;
            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 eye = View.MainCamera.transform.position;
                Vector3 body = FoeBody();
                Vector3 to = body - eye;
                float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                input.ResetLook(Mathf.Repeat(BearingToFoe() + offsetDegrees, 360f), pitch);
                yield return WaitSeconds(0.3f);
            }
        }

        Vector3 FoeBody()
        {
            return View.Monsters[1 - View.LocalSlot].Hitbox.bounds.center;
        }

        /// <summary>The heading from the camera to the opponent's body.</summary>
        float BearingToFoe()
        {
            Vector3 to = FoeBody() - View.MainCamera.transform.position;
            return Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        }

        /// <summary>The heading from the player's monster to the opponent's body.</summary>
        float BearingFromMeToFoe()
        {
            return AimAssist.Bearing(View.LocalMonsterPosition, FoeBody());
        }

        /// <summary>How far right of the opponent the view points, in degrees.</summary>
        float BearingOffFoe()
        {
            return Mathf.DeltaAngle(BearingToFoe(), Flow.LocalInput.Yaw);
        }

        static (float Mean, int Frames) MeanTurn(List<(bool InZone, float Turn)> turns, bool inZone)
        {
            float sum = 0f;
            int count = 0;
            foreach ((bool zone, float turn) in turns)
            {
                // The first frames of the push and the frame that crosses the zone's edge are left out.
                if (zone == inZone && Mathf.Abs(turn) > 0.0001f)
                {
                    sum += turn;
                    count++;
                }
            }

            return (count > 0 ? sum / count : 0f, count);
        }
    }
}
#endif
