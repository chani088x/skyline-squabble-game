#if AUTOTEST
using System.Collections;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 104, the new tank shell. <c>shell-look</c>: a patrolling tank's shell crosses the player's view, and then
    /// the player pulls a tank up and fires one; both are pictured in flight, nose along the arc with their smoke
    /// behind. With <c>touch=1</c> the same on the phone's controller, its pictures named "phone-".
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The flight is watched from the side: the player this far off the road the shell flies along.
        const float ShellWatchGap = 11f;
        const float ShellFlightLength = 30f;

        // How far the nose may turn from the arc, in degrees; how far it must turn from its highest to its lowest
        // through the flight; how far down it must point as it lands. A monster's shot starts high and barely rises.
        const float ShellTiltSlack = 6f;
        const float ShellNoseTurn = 0.5f;
        const float ShellNoseDown = 0.15f;

        // The parts of a flight its pictures are taken at: the patrol's at the top of its arc, side on; the monster's
        // early, while it is still near the camera.
        const float PatrolShellPictureAt = 0.5f;
        const float MonsterShellPictureAt = 0.3f;

        string ShellShot(string name) => (Ui.TouchActive ? "phone-" : string.Empty) + name;

        /// <summary>
        /// Follows the first shell in flight to its end, logging how far its nose turns from the arc and taking a
        /// picture part of the way. Reports the worst turn, the nose's highest and lowest rise, and the smoke puffs left.
        /// </summary>
        IEnumerator FollowShell(float seconds, float pictureAt, string picture, System.Action<float, float, float, int> report)
        {
            yield return WaitUntil(() => Force.FlyingShell(out _, out _, out _), 4f, "a shell in flight");
            int puffs = Force.Particles.ShellTrailPuffs;
            float started = Time.time;
            float worst = 0f;
            float highest = -1f;
            float lowest = 1f;
            bool pictured = false;
            while (Force.FlyingShell(out Vector3 position, out Vector3 nose, out Vector3 along))
            {
                worst = Mathf.Max(worst, Vector3.Angle(nose, along));
                highest = Mathf.Max(highest, nose.y);
                lowest = Mathf.Min(lowest, nose.y);
                if (!pictured && Time.time - started >= seconds * pictureAt)
                {
                    pictured = true;
                    Log("[shell] pictured at " + position.ToString("F1") + ", nose " + nose.ToString("F2"));
                    yield return Screenshot(picture);
                }

                yield return null;
            }

            report(worst, highest, lowest, Force.Particles.ShellTrailPuffs - puffs);
        }

        /// <summary>Turns the view to a point: by the aim on a PC, by the look on the phone's controller, which the aim does not steer.</summary>
        void FaceTo(Vector2 point)
        {
            AimAt(point);
            if (Ui.TouchActive)
            {
                Vector2 toward = point - SimMe.Position;
                Flow.LocalInput.ResetLook(Mathf.Atan2(toward.x, toward.y) * Mathf.Rad2Deg);
            }
        }

        void CheckShellFlight(string which, float worst, float highest, float lowest, int puffs)
        {
            Check(worst <= ShellTiltSlack, which + " points along its arc all the way: at most " + worst.ToString("F1") + " degrees off");
            Check(highest - lowest >= ShellNoseTurn && lowest <= -ShellNoseDown, which + " turns over its arc and comes down nose first: " + highest.ToString("F2") + " to " + lowest.ToString("F2"));
            Check(puffs > 0, which + " leaves a trail of smoke: " + puffs + " puffs");
        }

        IEnumerator ShellLookScenario()
        {
            yield return StartDefenceMatch();
            SetUpBlocked();
            View.EventRaised -= RecordBlocked;
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);

            // The player on the road across the shell's, looking over it; the opponent well behind.
            Vector2 middle = RoadPoint(20f);
            Vector2 stand = middle - new Vector2(0f, ShellWatchGap);
            Vector2 foe = stand - new Vector2(0f, 30f);
            Log("[shell] watching from " + stand + ", open " + IsOpenGround(stand, -1));
            yield return HoldBoth(stand, foe, 0.2f);
            FaceTo(middle + new Vector2(0f, 20f));
            yield return HoldBoth(stand, foe, 1f);

            // A patrolling tank's shell, from one side of the view to the other.
            Vector2 from = middle - new Vector2(ShellFlightLength * 0.5f, 0f);
            Vector2 to = middle + new Vector2(ShellFlightLength * 0.5f, 0f);
            tank.PlaceForTesting(from, 90f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return HoldBoth(stand, foe, 0.6f);
            int fired = Force.ShellsFired;
            Force.FireForTesting(tank, to);
            Check(Force.ShellsFired > fired, "the patrol tank fires");
            float worst = 0f, highest = 0f, lowest = 0f;
            int puffs = 0;
            yield return FollowShell(Force.Config.ShellSeconds, PatrolShellPictureAt, ShellShot("01-patrol-shell-in-flight"), (w, h, l, p) => { worst = w; highest = h; lowest = l; puffs = p; });
            CheckShellFlight("the patrol tank's shell", worst, highest, lowest, puffs);

            // The player pulls the tank up and fires it ahead.
            Vector2 tankSpot = stand + new Vector2(TankBeside, 0f);
            tank.PlaceForTesting(tankSpot, 0f);
            tank.HoldPosition = true;
            tank.Calm();
            FaceTo(tank.Position);
            yield return HoldBoth(stand, foe, 0.6f);
            yield return PressAction();
            yield return WaitUntil(() => SimMe.HeldTank == tank.Id, 3f, "pulled the tank up");
            FaceTo(stand + new Vector2(0f, 26f));
            yield return HoldBoth(stand, foe, 1f);
            yield return PressAction();
            float shotSeconds = Flow.Config.TankShotFlightBaseSeconds + (Flow.Config.TankShotFlightSecondsPerMeter * 26f);
            yield return FollowShell(shotSeconds, MonsterShellPictureAt, ShellShot("02-monster-shell-in-flight"), (w, h, l, p) => { worst = w; highest = h; lowest = l; puffs = p; });
            CheckShellFlight("the monster's shell", worst, highest, lowest, puffs);
            _lookTarget = null;
        }
    }
}
#endif
