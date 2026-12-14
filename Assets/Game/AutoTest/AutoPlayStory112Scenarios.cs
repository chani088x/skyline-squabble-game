#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 112 (feedback 2026-12-06, item 5): the water gun in hand. Picked up, the view moves in over the monster's
    /// left shoulder, smoothly: the monster stands right of the crosshair with the gun in its right hand clear of the
    /// crosshair, and the crosshair stays in the middle. The
    /// stream flies straight along the crosshair: at an opponent ahead it splashes on its body, aimed up into the sky
    /// it is spent in the air at its range, at an opponent behind a building the building takes it. Dropped, the view
    /// moves back out. With the touch controller ("--touch 1") the view is turned and tilted without a mouse.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // How far ahead the opponent stands for the first stream, and how high on its body the crosshair rests.
        const float ShoulderFoeAhead = 15f;
        const float ShoulderBodyHeight = 4f;

        // A point up in the sky ahead: higher than the view tilts, so the crosshair points as high as it goes.
        const float ShoulderSkyAhead = 20f;
        const float ShoulderSkyHeight = 40f;

        // Where the opponent waits while the stream goes into the sky: behind the player.
        const float ShoulderFoeBehind = 30f;

        // How long the crosshair is steered before a shot, and how far into the view's move a picture is taken.
        const float ShoulderLookSeconds = 0.9f;
        const float ShoulderMidwaySeconds = 0.1f;

        // The shoulder view is at most this part of the plain view's distance, with the monster right of this part of the screen.
        const float ShoulderCloser = 0.75f;
        const float ShoulderMonsterRightOf = 0.58f;

        // How far the gun on the screen keeps from the crosshair, in parts of the screen.
        const float ShoulderGunClearance = 0.02f;

        // Seen from inside something, nearly the whole screen is one colour: at most this part of it may be.
        const float ShoulderMostOneColour = 0.9f;

        // How far off the middle of the screen the crosshair and, in the plain view, the monster may be.
        const float ShoulderCentreSlack = 0.08f;

        // How far a spent stream's end may be from its range, and a splash from the near side of a body, in metres.
        const float ShoulderRangeSlack = 0.6f;
        const float ShoulderBodySlack = 0.8f;

        IEnumerator WaterShoulderScenario()
        {
            yield return StartPassiveSingle();
            SetUpBlocked();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            HeldWeaponsView held = View.HeldWeapons;
            GameCamera rig = View.CameraRig;
            int foe = 1 - View.LocalSlot;

            // The view as it was first made, to see the checks fail: "--shoulderSide -5" over the right shoulder,
            // "--levelLookUp 0" swinging down when looking up.
            if (float.TryParse(Arg("--shoulderSide"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float shoulderSide))
            {
                rig.AimSideOffset = shoulderSide;
            }

            rig.AimLevelLookUp = Arg("--levelLookUp") != "0";
            Log("[shoulder] " + (IsShown("Touch_Action") ? "touch play" : "mouse play") + ", the view " + rig.AimSideOffset + " m left of the monster, " + (rig.AimLevelLookUp ? "level" : "swinging down") + " looking up");

            // The plain view: the monster in the middle.
            yield return StandInTheOpen();
            Vector2 ahead = Ahead();
            Vector2 stand = SimMe.Position;
            Vector2 away = stand - (ahead * ShoulderFoeBehind);
            yield return LookAtPoint(new Vector3(stand.x + (ahead.x * ShoulderFoeAhead), ShoulderBodyHeight, stand.y + (ahead.y * ShoulderFoeAhead)), stand, away, ShoulderLookSeconds);
            float plain = ViewDistance();
            float plainX = MonsterOnScreen().x;
            Log("[shoulder] plain view: " + plain.ToString("F1") + " m from the monster, monster at " + plainX.ToString("F2") + " across the screen");
            Check(rig.ShoulderShown == 0f && !Flow.LocalInput.AimStraight, "empty-handed the view is the plain one: " + rig.ShoulderShown.ToString("F2"));
            Check(Mathf.Abs(plainX - 0.5f) < ShoulderCentreSlack, "in the plain view the monster stands in the middle: " + plainX.ToString("F2"));
            yield return Screenshot("01-plain-view");

            // The water gun in hand: the view moves in over the shoulder, a little at a time.
            sim.SpawnGroundItem(GroundItemKind.WaterGun, stand);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 2f, "picked the water gun up");
            yield return WaitSeconds(ShoulderMidwaySeconds);
            float midway = rig.ShoulderShown;
            Check(midway > 0.02f && midway < 0.98f, "the view moves in over the shoulder smoothly: " + midway.ToString("F2") + " of the way after " + ShoulderMidwaySeconds + " s");
            Vector2 foeAt = stand + (ahead * ShoulderFoeAhead);
            yield return LookAtPoint(new Vector3(foeAt.x, ShoulderBodyHeight, foeAt.y), stand, foeAt, ShoulderLookSeconds);
            float near = ViewDistance();
            Vector3 monster = MonsterOnScreen();
            Vector2 crosshair = CrosshairOnScreen();
            Log("[shoulder] shoulder view: " + near.ToString("F1") + " m from the monster (" + (near / plain).ToString("F2") + " of the plain view), monster at "
                + monster.x.ToString("F2") + " across, crosshair at " + crosshair.ToString("F2") + "; aim " + Flow.LocalInput.LastAimHeight.ToString("F1") + " m up");
            Check(rig.ShoulderShown == 1f && Flow.LocalInput.AimStraight, "with the gun the view is all the way over the shoulder: " + rig.ShoulderShown.ToString("F2"));
            Check(near < plain * ShoulderCloser, "the shoulder view is close: " + near.ToString("F1") + " m, the plain " + plain.ToString("F1") + " m");
            Rect gun = GunOnScreen();
            Log("[shoulder] the gun on the screen: " + gun.ToString("F2"));
            Check(monster.z > 0f && monster.x > ShoulderMonsterRightOf, "the monster stands right of the crosshair: " + monster.x.ToString("F2"));
            Check((crosshair - new Vector2(0.5f, 0.5f)).magnitude < ShoulderCentreSlack, "the crosshair is in the middle: " + crosshair.ToString("F2"));
            Check(gun.width > 0f && gun.xMin > 0.5f + ShoulderGunClearance, "the gun in hand is clear of the crosshair: " + gun.ToString("F2"));
            yield return CheckViewOpen("the shoulder view");
            yield return Screenshot("02-shoulder-view");

            // At the opponent ahead: the stream flies straight and splashes on its body.
            float health = SimFoe.Health;
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PressAction();
            yield return PictureNearTheEnd(starts, landings, "03-stream-on-its-way");
            yield return WaitUntil(() => _blockedLandings > landings, 3f, "the stream lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("04-splash-on-the-opponent");
            float offBody = (_blockedLanding.A - foeAt).magnitude;
            Check(_blockedStart.Kind == SimEventKind.WaterFired && Mathf.Abs(_blockedStart.Value3) < 0.001f, "the stream flies straight: arc " + _blockedStart.Value3.ToString("F2"));
            Check(_blockedLanding.Kind == SimEventKind.WaterLanded && _blockedLanding.Other == foe, "it splashes on the opponent: " + _blockedLanding.Other);
            Check(SimFoe.Health < health - 0.01f, "the opponent is hurt: " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(offBody <= game.MonsterRadius + game.WaterStreamRadius + ShoulderBodySlack && _blockedLanding.Value2 > 0.5f && _blockedLanding.Value2 < game.WaterBodyHeight,
                "on the near side of its body: " + offBody.ToString("F1") + " m from its middle, " + _blockedLanding.Value2.ToString("F1") + " m up");

            // Up into the sky, where no building stands in the stream's way (the rules' own plan of it says where):
            // the stream is spent in the air at its range and hurts nobody.
            SimMe.HandSeconds = 0f;
            // Eight ways round: where the round put the monster, tall buildings can stand in all four straight ones
            // (the stream then ended on a wall, and the run failed for where it stood).
            Vector2 side = new Vector2(ahead.y, -ahead.x);
            Vector2[] ways = { ahead, side, -ahead, -side, (ahead + side).normalized, (side - ahead).normalized, (-ahead - side).normalized, (ahead - side).normalized };
            bool open = false;
            foreach (Vector2 way in ways)
            {
                away = stand - (way * ShoulderFoeBehind);
                Vector3 sky = new Vector3(stand.x + (way.x * ShoulderSkyAhead), ShoulderSkyHeight, stand.y + (way.y * ShoulderSkyAhead));
                yield return LookAtPoint(sky, stand, away, ShoulderLookSeconds + 0.5f);
                FlightPath plan = sim.PlanWater(SimMe, Flow.LocalInput.LastAim, Flow.LocalInput.LastAimHeight);
                Log("[shoulder] up into the sky toward " + way.ToString("F1") + ": the stream would end " + plan.EndHeight.ToString("F1") + " m up" + (plan.Blocked ? " on building " + plan.Blocker : " in the air"));
                if (!plan.Blocked)
                {
                    open = true;
                    break;
                }
            }

            if (!open)
            {
                Log("[shoulder] a building stands in the stream's way every way round from here: the checks of a stream spent in the air cannot hold");
            }

            Check(Flow.LocalInput.LastAimHeight > game.WaterMuzzleHeight + 2f, "the crosshair rests in the air: " + Flow.LocalInput.LastAimHeight.ToString("F1") + " m up");
            Vector3 view = View.MainCamera.transform.position - MyView.transform.position;
            Log("[shoulder] looking up: pitch " + Flow.LocalInput.Pitch.ToString("F0") + ", the view " + view.ToString("F1") + " from the monster's feet; inside " + WhatHoldsTheView());
            yield return CheckViewOpen("looking up");
            health = SimFoe.Health;
            int spent = held.SpentInAir;
            starts = _blockedStarts;
            landings = _blockedLandings;
            yield return PressAction();
            yield return PictureNearTheEnd(starts, landings, "05-stream-into-the-sky");
            yield return WaitUntil(() => _blockedLandings > landings, 3f, "the stream ends");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("06-spent-in-the-air");
            var muzzle = new Vector3(stand.x, SimMe.Height + game.WaterMuzzleHeight, stand.y);
            var end = new Vector3(_blockedLanding.A.x, _blockedLanding.Value2, _blockedLanding.A.y);
            float length = (end - muzzle).magnitude;
            Check(_blockedLanding.Value3 > 0.5f && _blockedLanding.Other < 0 && held.SpentInAir == spent + 1, "it is spent in the air, drawn as a spray: " + _blockedLanding.Value3 + ", " + (held.SpentInAir - spent));
            Check(Mathf.Abs(length - game.WaterRange) < ShoulderRangeSlack && end.y > 1f, "it ends at its range, up in the air: " + length.ToString("F1") + " m, " + end.y.ToString("F1") + " m up");
            Check(Mathf.Abs(SimFoe.Health - health) < 0.01f, "nobody is hurt");

            // At an opponent behind a building: the building takes the stream.
            SimMe.HandSeconds = 0f;
            int wall = BuildingBetween(BuildingSize.Small, BlockedStandGap, BlockedBehindGap, out Vector2 wallStand, out Vector2 beyond);
            if (wall < 0)
            {
                Fail("no small building with open ground on two sides");
                yield break;
            }

            yield return LookAtPoint(new Vector3(beyond.x, 3f, beyond.y), wallStand, beyond, ShoulderLookSeconds + 0.5f);
            health = SimFoe.Health;
            starts = _blockedStarts;
            landings = _blockedLandings;
            yield return PressAction();
            yield return PictureNearTheEnd(starts, landings, "07-stream-at-a-building");
            yield return WaitUntil(() => _blockedLandings > landings, 3f, "the stream lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("08-splash-on-the-building");
            yield return WaitSeconds(0.3f);
            CheckBurstOn(wall, game.ShotBlockPadding, health, false, "the stream");

            // Dropped: the view moves back out, a little at a time.
            yield return PressDrop();
            yield return WaitUntil(() => SimMe.Weapon == MonsterState.NoItem, 1f, "threw the gun away");
            yield return WaitSeconds(ShoulderMidwaySeconds);
            midway = rig.ShoulderShown;
            Check(midway > 0.02f && midway < 0.98f, "the view moves back out smoothly: " + midway.ToString("F2") + " of the way in after " + ShoulderMidwaySeconds + " s");
            yield return WaitSeconds(ShoulderLookSeconds);
            float backX = MonsterOnScreen().x;
            Check(rig.ShoulderShown == 0f && !Flow.LocalInput.AimStraight, "the view is the plain one again: " + rig.ShoulderShown.ToString("F2"));
            Check(Mathf.Abs(backX - 0.5f) < ShoulderCentreSlack, "the monster stands in the middle again: " + backX.ToString("F2"));
            yield return Screenshot("09-plain-view-again");
            _lookTarget = null;
            View.EventRaised -= RecordBlocked;
        }

        /// <summary>
        /// Holds the two monsters on their spots and points the crosshair at <paramref name="point"/> for a while: the
        /// driver's mouse look, or in touch play the view itself, turned and tilted each frame.
        /// </summary>
        IEnumerator LookAtPoint(Vector3 point, Vector2 mine, Vector2 theirs, float seconds)
        {
            bool touch = IsShown("Touch_Action");
            _lookHeight = point.y;
            AimAt(new Vector2(point.x, point.z));
            Vector2 facing = new Vector2(point.x, point.z) - mine;
            facing = facing.sqrMagnitude > 0.01f ? facing.normalized : Vector2.up;
            float until = Time.realtimeSinceStartup + seconds;
            do
            {
                Place(View.LocalSlot, mine, facing);
                Place(1 - View.LocalSlot, theirs, -facing);
                if (touch)
                {
                    _lookTarget = null;
                    Vector3 to = point - View.MainCamera.transform.position;
                    float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    float pitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                    Flow.LocalInput.ResetLook(yaw, pitch);
                }

                yield return null;
            }
            while (Time.realtimeSinceStartup < until);
        }

        /// <summary>The part of the screen the gun in the local monster's hand covers, 0 to 1; empty without one.</summary>
        Rect GunOnScreen()
        {
            Transform gun = View.HeldWeapons.HeldBy(View.LocalSlot);
            if (gun == null)
            {
                return Rect.zero;
            }

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (Renderer part in gun.GetComponentsInChildren<Renderer>())
            {
                Bounds bounds = part.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 at = bounds.center + Vector3.Scale(bounds.extents, new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                    Vector3 seen = View.MainCamera.WorldToViewportPoint(at);
                    min = Vector2.Min(min, seen);
                    max = Vector2.Max(max, seen);
                }
            }

            return min.x > max.x ? Rect.zero : Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>The names of what the view stands inside (by their bounds), for the log.</summary>
        string WhatHoldsTheView()
        {
            Vector3 at = View.MainCamera.transform.position;
            var names = new System.Text.StringBuilder();
            foreach (Renderer shown in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (shown.enabled && shown.bounds.Contains(at) && shown.bounds.size.magnitude < 200f && !(shown is ParticleSystemRenderer))
                {
                    names.Append(names.Length > 0 ? ", " : string.Empty).Append(shown.name);
                }
            }

            return names.Length > 0 ? names.ToString() : "nothing";
        }

        /// <summary>Fails when nearly the whole middle of the screen is one colour, as it is seen from inside something.</summary>
        IEnumerator CheckViewOpen(string what)
        {
            yield return new WaitForEndOfFrame();
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
            const int Across = 24;
            const int Up = 14;
            var colours = new Color[Across * Up];
            Color mean = Color.clear;
            for (int i = 0; i < colours.Length; i++)
            {
                float x = Mathf.Lerp(0.15f, 0.85f, ((i % Across) + 0.5f) / Across);
                float y = Mathf.Lerp(0.2f, 0.8f, ((i / Across) + 0.5f) / Up);
                colours[i] = screen.GetPixel(Mathf.RoundToInt(x * (screen.width - 1)), Mathf.RoundToInt(y * (screen.height - 1)));
                mean += colours[i] / colours.Length;
            }

            Destroy(screen);
            int alike = 0;
            foreach (Color colour in colours)
            {
                alike += new Vector3(colour.r - mean.r, colour.g - mean.g, colour.b - mean.b).magnitude < 0.08f ? 1 : 0;
            }

            float share = alike / (float)colours.Length;
            Check(share <= ShoulderMostOneColour, what + " is open, not inside something: " + share.ToString("F2") + " of the screen is one colour");
        }

        /// <summary>How far the view is from the local monster's feet.</summary>
        float ViewDistance()
        {
            return (View.MainCamera.transform.position - MyView.transform.position).magnitude;
        }

        /// <summary>Where the local monster's middle is on the screen, 0 to 1 across and up; z is how far in front.</summary>
        Vector3 MonsterOnScreen()
        {
            return View.MainCamera.WorldToViewportPoint(MyView.transform.position + (Vector3.up * (Flow.Config.WaterBodyHeight * 0.5f)));
        }

        /// <summary>Where the crosshair is on the screen, 0 to 1 across and up.</summary>
        static Vector2 CrosshairOnScreen()
        {
            GameObject crosshair = GameObject.Find("Hud_Crosshair");
            if (crosshair == null)
            {
                return new Vector2(-1f, -1f);
            }

            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, crosshair.transform.position);
            return new Vector2(screen.x / Screen.width, screen.y / Screen.height);
        }
    }
}
#endif
