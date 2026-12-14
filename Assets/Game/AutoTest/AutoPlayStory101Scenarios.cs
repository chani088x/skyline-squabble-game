#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 101, attacks stopped by the buildings in their way. <c>throw-aim</c> (with the 2026-11-28 improvements)
    /// throws a building into a wall. <c>blocked-water</c>: water shot at an opponent behind a small building splashes
    /// on it. <c>blocked-shell</c>: shells from a tank in hand burst on a medium building, which stands, and break a
    /// small one. <c>blocked-patrol</c>: a patrolling tank's shell runs into a small building and breaks it.
    /// <c>blocked-strike</c>: a hammer and a slap across a building's corner miss, and the slap lands once the
    /// building is gone. <c>blocked-net-host</c> and <c>blocked-net-client</c>: the host throws a building into a
    /// wall, and the client sees it burst at the same spot and the wall break.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // How far off a building's faces the player and the opponent stand.
        const float BlockedStandGap = 6f;
        const float BlockedBehindGap = 3f;
        const float BlockedWatchGap = 18f;
        const float BlockedTankGap = 6f;
        const float BlockedHoldSeconds = 0.8f;

        // The picture before a burst is taken this far through the flight; the one after, this long after it lands.
        const float BlockedNearEnd = 0.85f;
        const float BlockedBurstDelay = 0.1f;

        // How far off the building a burst may be, past the flying thing's own padding.
        const float BlockedSpotSlack = 0.6f;

        // How far from a building's corner the two monsters stand along its sides, for a blow across the corner.
        const float CornerInset = 1f;
        const float CornerClearance = 0.2f;

        SimEvent _blockedStart;
        SimEvent _blockedLanding;
        SimEvent _blockedSwing;
        int _blockedStarts;
        int _blockedLandings;
        int _blockedSwings;
        float _blockedStartedAt;

        void RecordBlocked(SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.ThrowStarted:
                case SimEventKind.ShotFired:
                case SimEventKind.WaterFired:
                    _blockedStart = simEvent;
                    _blockedStarts++;
                    _blockedStartedAt = Time.realtimeSinceStartup;
                    Log("[blocked] " + simEvent.Kind + " by " + simEvent.Monster + " to " + simEvent.B.ToString("F1") + ", ending " + simEvent.Value4.ToString("F2") + " m up after " + simEvent.Value.ToString("F2") + " s");
                    break;

                case SimEventKind.ThrowLanded:
                case SimEventKind.ShotLanded:
                case SimEventKind.WaterLanded:
                    _blockedLanding = simEvent;
                    _blockedLandings++;
                    Log("[blocked] " + simEvent.Kind + " at " + simEvent.A.ToString("F1") + ", " + simEvent.Value2.ToString("F2") + " m up");
                    break;

                case SimEventKind.WeaponSwung:
                case SimEventKind.SlapMissed:
                case SimEventKind.Slapped:
                    _blockedSwing = simEvent;
                    _blockedSwings++;
                    Log("[blocked] " + simEvent.Kind + " by " + simEvent.Monster + " on " + simEvent.Other);
                    break;
            }
        }

        /// <summary>No items to pick up by chance, a clear noon, no patrol tank firing on its own, and the events watched.</summary>
        void SetUpBlocked()
        {
            Flow.Config.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            if (Force != null)
            {
                Force.BlindForTesting = true;
            }

            View.EventRaised += RecordBlocked;
        }

        /// <summary>
        /// A picture when the flight that started after <paramref name="starts"/> is most of the way to where it ends:
        /// at the building in its way, before it bursts there.
        /// </summary>
        IEnumerator PictureNearTheEnd(int starts, int landings, string picture)
        {
            yield return WaitUntil(() => _blockedStarts > starts, 3f, "the flight starts");
            while (_blockedLandings == landings && Time.realtimeSinceStartup < _blockedStartedAt + (_blockedStart.Value * BlockedNearEnd))
            {
                yield return null;
            }

            yield return Screenshot(picture);
        }

        bool InArena(Vector2 spot)
        {
            float edge = Flow.Config.ArenaHalfSize - 10f;
            return Mathf.Abs(spot.x) < edge && Mathf.Abs(spot.y) < edge;
        }

        /// <summary>
        /// A standing building of a size with open ground off two opposite faces: where the player stands,
        /// <paramref name="before"/> metres of ground between its body and the near face, and where the opponent
        /// stands, <paramref name="behind"/> metres off the far face. With <paramref name="alsoBefore"/> set, the ground
        /// that far before the near face is open too. -1 when there is none.
        /// </summary>
        int BuildingBetween(BuildingSize size, float before, float behind, out Vector2 stand, out Vector2 beyond, float alsoBefore = -1f)
        {
            GameConfig game = Flow.Config;
            Vector2[] sides = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            float reach = game.SpecOf(size).FootprintHalfSize + game.MonsterRadius;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != size || !View.IsStanding(i))
                {
                    continue;
                }

                foreach (Vector2 side in sides)
                {
                    Vector2 near = Layout[i].Position - (side * (reach + before));
                    Vector2 far = Layout[i].Position + (side * (reach + behind));
                    Vector2 also = Layout[i].Position - (side * (reach + alsoBefore));
                    if (IsOpenGround(near, i) && IsOpenGround(far, i) && InArena(near) && InArena(far)
                        && (alsoBefore < 0f || IsOpenGround(also, i)))
                    {
                        stand = near;
                        beyond = far;
                        return i;
                    }
                }
            }

            stand = Vector2.zero;
            beyond = Vector2.zero;
            return -1;
        }

        /// <summary>
        /// A standing small building with two monsters' spots off two sides that meet at a corner, so the straight line
        /// between them cuts the corner: within a hammer's reach of each other, with the building in between.
        /// </summary>
        int CornerBetween(out Vector2 mine, out Vector2 theirs)
        {
            GameConfig game = Flow.Config;
            float half = game.SpecOf(BuildingSize.Small).FootprintHalfSize;
            float off = half + game.MonsterRadius + CornerClearance;
            float along = half - CornerInset;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != BuildingSize.Small || !View.IsStanding(i))
                {
                    continue;
                }

                for (int corner = 0; corner < 4; corner++)
                {
                    float sx = (corner & 1) == 0 ? 1f : -1f;
                    float sy = (corner & 2) == 0 ? 1f : -1f;
                    Vector2 a = Layout[i].Position + new Vector2(-sx * off, sy * along);
                    Vector2 b = Layout[i].Position + new Vector2(sx * along, -sy * off);
                    if (IsOpenGround(a, i) && IsOpenGround(b, i) && InArena(a) && InArena(b))
                    {
                        mine = a;
                        theirs = b;
                        return i;
                    }
                }
            }

            mine = Vector2.zero;
            theirs = Vector2.zero;
            return -1;
        }

        /// <summary>Holds the two monsters on their spots, facing each other, for a while.</summary>
        IEnumerator HoldTwo(int slot, Vector2 at, int otherSlot, Vector2 otherAt, float seconds)
        {
            Vector2 facing = (otherAt - at).sqrMagnitude > 0.01f ? (otherAt - at).normalized : Vector2.up;
            float until = Time.realtimeSinceStartup + seconds;
            do
            {
                Place(slot, at, facing);
                Place(otherSlot, otherAt, -facing);
                yield return null;
            }
            while (Time.realtimeSinceStartup < until);
        }

        /// <summary>True when the camera looks away from a building rather than toward it, seen from above.</summary>
        bool LooksAwayFrom(int building)
        {
            Vector3 forward = View.MainCamera.transform.forward;
            Vector3 from = View.MainCamera.transform.position;
            Vector2 toward = Layout[building].Position - new Vector2(from.x, from.z);
            return Vector2.Dot(new Vector2(forward.x, forward.z), toward) < 0f;
        }

        IEnumerator HoldBoth(Vector2 mine, Vector2 theirs, float seconds)
        {
            yield return HoldTwo(View.LocalSlot, mine, 1 - View.LocalSlot, theirs, seconds);
        }

        /// <summary>
        /// Checks the last landing is on the building's walls or roof, up off the ground, that the opponent behind it
        /// was not hurt, and whether the building stands.
        /// </summary>
        void CheckBurstOn(int building, float padding, float opponentHealth, bool breaks, string what)
        {
            float half = SpecAt(building).FootprintHalfSize;
            float off = CollisionMath.DistanceToSquare(_blockedLanding.A, Layout[building].Position, half);
            Check(off <= padding + BlockedSpotSlack && _blockedLanding.Value2 > 0.05f,
                what + " bursts on the building in its way: " + off.ToString("F2") + " m off it, " + _blockedLanding.Value2.ToString("F2") + " m up");
            Check(Mathf.Abs(SimFoe.Health - opponentHealth) < 0.01f, "the opponent behind the building is not hit: " + SimFoe.Health.ToString("F1"));
            Check(View.IsStanding(building) != breaks, breaks ? "the building it ran into breaks" : "the building it ran into stands");
        }

        IEnumerator BlockedWaterScenario()
        {
            yield return StartPassiveSingle();
            SetUpBlocked();
            GameSimulation sim = Flow.Session.Simulation;
            int wall = BuildingBetween(BuildingSize.Small, BlockedStandGap, BlockedBehindGap, out Vector2 stand, out Vector2 beyond);
            if (wall < 0)
            {
                Fail("no small building with open ground on two sides");
                yield break;
            }

            yield return HoldBoth(stand, beyond, 0.2f);
            sim.SpawnGroundItem(GroundItemKind.WaterGun, stand);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 2f, "picked the water gun up");

            // At the opponent behind the building: the water flies lower than its roof.
            _lookHeight = 3f;
            AimAt(beyond);
            yield return HoldBoth(stand, beyond, BlockedHoldSeconds);
            Log("[blocked] aim " + (Flow.LocalInput.LastAim - stand).magnitude.ToString("F1") + " m ahead; the opponent is " + (beyond - stand).magnitude.ToString("F1") + " m ahead");
            float health = SimFoe.Health;
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PressAction();
            yield return PictureNearTheEnd(starts, landings, "02b-water-reaches-the-building");
            yield return WaitUntil(() => _blockedLandings > landings, 3f, "the water lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("03-water-splashes-on-a-building");
            Check(_blockedStart.Kind == SimEventKind.WaterFired && _blockedLanding.Kind == SimEventKind.WaterLanded, "a water shot: " + _blockedStart.Kind + ", " + _blockedLanding.Kind);
            yield return WaitSeconds(0.3f);
            CheckBurstOn(wall, Flow.Config.ShotBlockPadding, health, false, "the water");
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        IEnumerator BlockedShellScenario()
        {
            yield return StartDefenceMatch();
            SetUpBlocked();
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            int medium = BuildingBetween(BuildingSize.Medium, BlockedStandGap, BlockedBehindGap, out Vector2 stand, out Vector2 beyond);
            int small = BuildingBetween(BuildingSize.Small, BlockedStandGap, BlockedBehindGap, out Vector2 smallStand, out Vector2 smallBeyond);
            if (medium < 0 || small < 0)
            {
                Fail("no medium or no small building with open ground on two sides: " + medium + ", " + small);
                yield break;
            }

            // A tank beside the player to pull up.
            Vector2 ahead = (beyond - stand).normalized;
            var right = new Vector2(ahead.y, -ahead.x);
            Vector2 tankSpot = IsOpenGround(stand + (right * TankBeside), medium) ? stand + (right * TankBeside) : stand - (right * TankBeside);
            tank.PlaceForTesting(tankSpot, 0f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return HoldBoth(stand, beyond, 0.3f);
            AimAt(tank.Position);
            yield return HoldBoth(stand, beyond, 0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldTank == tank.Id, 3f, "pulled the tank up");
            Check(SimMe.HeldTank == tank.Id, "a tank in hand to fire");

            // At the opponent behind a medium building: the shell bursts on its wall and the building stands.
            AimAtWall(medium);
            yield return HoldBoth(stand, beyond, 1f);
            yield return ShellInto(medium, false, "04-shell-bursts-on-a-medium-building");

            // At a small building's wall: it breaks.
            AimAtWall(small);
            yield return HoldBoth(smallStand, smallBeyond, 1.2f);
            yield return ShellInto(small, true, "05-shell-breaks-a-small-building");
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        IEnumerator ShellInto(int building, bool breaks, string picture)
        {
            float health = SimFoe.Health;
            int landings = _blockedLandings;
            yield return PressAction();
            yield return WaitUntil(() => _blockedLandings > landings, 4f, "the shell lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot(picture);
            Check(_blockedStart.Kind == SimEventKind.ShotFired && _blockedLanding.Kind == SimEventKind.ShotLanded, "a shell: " + _blockedStart.Kind + ", " + _blockedLanding.Kind);
            yield return WaitSeconds(0.3f);
            CheckBurstOn(building, Flow.Config.ShotBlockPadding, health, breaks, "the shell");
        }

        IEnumerator BlockedPatrolScenario()
        {
            yield return StartDefenceMatch();
            SetUpBlocked();
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            int wall = BuildingBetween(BuildingSize.Small, BlockedWatchGap, BlockedBehindGap, out Vector2 watch, out Vector2 beyond, BlockedTankGap);
            if (wall < 0)
            {
                Fail("no small building with open ground on two sides and room for a tank");
                yield break;
            }

            // The tank a few metres off the near face, aimed past the building; the player watching from behind it.
            Vector2 toward = (beyond - watch).normalized;
            float half = SpecAt(wall).FootprintHalfSize;
            Vector2 tankSpot = Layout[wall].Position - (toward * (half + Flow.Config.MonsterRadius + BlockedTankGap));
            tank.PlaceForTesting(tankSpot, Mathf.Atan2(toward.x, toward.y) * Mathf.Rad2Deg);
            tank.HoldPosition = true;
            tank.Calm();
            Vector2 aside = beyond + (toward * 30f);
            AimAtWall(wall);
            yield return HoldBoth(watch, aside, 1.2f);

            // At a monster against the far wall: the shell's high arc comes down through the roof. Aimed further
            // out, it passes over a building this low, as a high flight should.
            Vector2 target = Layout[wall].Position + (toward * (half + Flow.Config.MonsterRadius));
            Vector3 muzzle = tank.Muzzle.position;
            FlightPath open = FlightPath.Open(new Vector2(muzzle.x, muzzle.z), target, muzzle.y, 0f, Force.Config.ShellArcHeight, Force.Config.ShellSeconds);
            FlightPath plan = Flow.Session.Simulation.StopAtBuildings(in open, Flow.Config.ShotBlockPadding);
            Log("[blocked] the patrol shell's path from " + muzzle.ToString("F1") + " runs into building " + plan.Blocker + " at " + plan.End.ToString("F1"));
            Check(plan.Blocker == wall, "the patrol shell's path runs into the small building: " + plan.Blocker);
            int fired = Force.ShellsFired;
            Force.FireForTesting(tank, target);
            Check(Force.ShellsFired > fired, "the patrol tank fires past the building");
            float until = Time.realtimeSinceStartup + Force.Config.ShellSeconds + 1.5f;
            while (Time.realtimeSinceStartup < until && View.IsStanding(wall))
            {
                Place(View.LocalSlot, watch, toward);
                yield return null;
            }

            yield return Screenshot("06-patrol-shell-breaks-a-small-building");
            Check(!View.IsStanding(wall), "the patrol tank's shell runs into the small building and breaks it");
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        IEnumerator BlockedStrikeScenario()
        {
            yield return StartPassiveSingle();
            SetUpBlocked();
            GameSimulation sim = Flow.Session.Simulation;
            GameConfig game = Flow.Config;
            int wall = CornerBetween(out Vector2 mine, out Vector2 theirs);
            if (wall < 0)
            {
                Fail("no small building with open ground round a corner");
                yield break;
            }

            float apart = (theirs - mine).magnitude;
            Log("[blocked] the monsters stand " + apart.ToString("F1") + " m apart across a corner of building " + wall);

            // A hammer across the corner hits no one.
            yield return HoldBoth(mine, theirs, 0.3f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, mine);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 2f, "picked the hammer up");
            Check(apart <= game.HammerRange, "the opponent is within a hammer's reach: " + apart.ToString("F1") + " m");
            _lookHeight = 3f;
            AimAt(theirs);
            yield return HoldBoth(mine, theirs, BlockedHoldSeconds);
            float health = SimFoe.Health;
            int swings = _blockedSwings;
            yield return PressAction();
            yield return WaitUntil(() => _blockedSwings > swings, 2f, "the hammer swings");
            yield return HoldBoth(mine, theirs, 0.2f);
            yield return Screenshot("07-hammer-misses-across-a-building");
            Check(_blockedSwing.Kind == SimEventKind.WeaponSwung && _blockedSwing.Other < 0, "the hammer strikes no one across the building: " + _blockedSwing.Kind + " on " + _blockedSwing.Other);
            Check(Mathf.Abs(SimFoe.Health - health) < 0.01f, "the opponent is not hurt: " + SimFoe.Health.ToString("F1"));
            yield return PressDrop();

            // A slap the same: a slap reaches 8.5 m and two monsters stand at least 12 m apart round a building, so the
            // slap's reach is lengthened for this picture only.
            float slapRange = game.SlapRange;
            game.SlapRange = apart + 0.5f;
            yield return HoldBoth(mine, theirs, game.SlapCooldownSeconds + BlockedHoldSeconds);
            health = SimFoe.Health;
            swings = _blockedSwings;
            yield return PulseSlap();
            yield return WaitUntil(() => _blockedSwings > swings, 2f, "the slap swings");
            yield return HoldBoth(mine, theirs, 0.15f);
            yield return Screenshot("08-slap-misses-across-a-building");
            Check(_blockedSwing.Kind == SimEventKind.SlapMissed, "the slap across the building swings at the air: " + _blockedSwing.Kind);
            Check(Mathf.Abs(SimFoe.Health - health) < 0.01f, "the opponent is not hurt: " + SimFoe.Health.ToString("F1"));

            // The building gone, the same slap lands.
            sim.BreakByShell(wall);
            yield return WaitUntil(() => !View.IsStanding(wall), 2f, "the building between is gone");
            yield return HoldBoth(mine, theirs, game.SlapCooldownSeconds + BlockedHoldSeconds);
            health = SimFoe.Health;
            yield return PulseSlap();
            yield return WaitUntil(() => SimFoe.Health < health, 2f, "the slap lands");
            yield return Screenshot("09-slap-lands-with-the-building-gone");
            Check(SimFoe.Health < health, "with the building gone the slap lands: " + SimFoe.Health.ToString("F1"));
            game.SlapRange = slapRange;
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        IEnumerator BlockedNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Flow.Config.GroundItemMax = 0;
            View.EventRaised += RecordBlocked;
            yield return WaitSeconds(1f);
            int wall = OpenSideBuilding(BuildingSize.Large, RoadPoint(0f), out Vector2 side, out Vector2 outward);
            if (wall < 0)
            {
                Fail("no large building with an open side");
                yield break;
            }

            // The thrower a few steps off the wall; the watcher further out and to one side, both machines alike.
            Vector2 thrower = side + (outward * BlockedStandGap);
            var across = new Vector2(outward.y, -outward.x);
            Vector2 watcher = side + (outward * BlockedWatchGap);
            foreach (float offset in new[] { 7f, -7f })
            {
                if (IsOpenGround(watcher + (across * offset), wall))
                {
                    watcher += across * offset;
                    break;
                }
            }

            if (isHost)
            {
                yield return BlockedNetHost(wall, thrower, watcher);
            }
            else
            {
                yield return BlockedNetClient(wall, watcher);
            }

            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        IEnumerator BlockedNetHost(int wall, Vector2 thrower, Vector2 watcher)
        {
            GameSimulation sim = Flow.Session.Simulation;
            if (Force != null)
            {
                Force.BlindForTesting = true;
            }

            int guest = 1 - View.LocalSlot;
            int held = NearestStanding(BuildingSize.Small);
            sim.Buildings[held].Phase = BuildingPhase.Held;
            SimMe.HeldBuilding = held;
            AimAtWall(wall);
            yield return HoldTwo(View.LocalSlot, thrower, guest, watcher, 5f);

            // This close to a wall the driver's aim has two resting places: behind the monster looking at the wall, and
            // (the camera stands further back than the wall is away) the other way round, the wall behind the camera.
            // Which one it settles in depends on where the camera happened to look; one run in four threw away from
            // the wall. Turned round, it is in reach of the first.
            if (LooksAwayFrom(wall))
            {
                Log("[blocked] the camera settled looking away from the wall: turned round");
                _lookBurst = new Vector2(180f / Flow.LocalInput.MouseSensitivity, 0f);
                yield return HoldTwo(View.LocalSlot, thrower, guest, watcher, 2.5f);
            }

            Check(!LooksAwayFrom(wall), "the host's camera faces the wall before the throw");

            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => sim.Throws.Count > 0 || _blockedLandings > landings, 2f, "the host's building leaves the hand");
            if (sim.Throws.Count > 0)
            {
                Check(sim.Throws[0].Blocker == wall, "the host's throw runs into the wall: " + sim.Throws[0].Blocker);
            }

            yield return PictureNearTheEnd(starts, landings, "09b-host-throw-reaches-the-wall");
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until && _blockedLandings == landings)
            {
                Place(guest, watcher, (Layout[wall].Position - watcher).normalized);
                yield return null;
            }

            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("10-host-burst-on-the-wall");
            Check(_blockedLandings > landings && _blockedLanding.Kind == SimEventKind.ThrowLanded, "the host's throw lands");
            yield return WaitSeconds(0.3f);
            CheckBurstOn(wall, Flow.Config.ThrowBlockPadding, SimFoe.Health, true, "on the host, the building");

            // The client looks on a while.
            yield return HoldTwo(View.LocalSlot, thrower, guest, watcher, 3f);
        }

        IEnumerator BlockedNetClient(int wall, Vector2 watcher)
        {
            int host = 1 - View.LocalSlot;
            yield return WaitUntil(() => (Me.Position - watcher).magnitude < 1f, 15f, "the host stands the client to watch");
            AimAtWall(wall);
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return WaitUntil(() => _blockedStarts > starts, 20f, "the host throws");
            yield return PictureNearTheEnd(starts, landings, "10b-client-throw-reaches-the-wall");
            yield return WaitUntil(() => _blockedLandings > landings, 4f, "the host's throw lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("11-client-burst-on-the-wall");
            SimEvent start = _blockedStart;
            SimEvent landing = _blockedLanding;
            Check(_blockedStarts > starts && start.Kind == SimEventKind.ThrowStarted && start.Monster == host, "the client is told of the host's throw: " + start.Kind + " by " + start.Monster);
            float off = CollisionMath.DistanceToSquare(start.B, Layout[wall].Position, SpecAt(wall).FootprintHalfSize);
            Check(off <= Flow.Config.ThrowBlockPadding + BlockedSpotSlack && start.Value4 > 0.05f,
                "on the client the throw ends at the wall: " + off.ToString("F2") + " m off it, " + start.Value4.ToString("F2") + " m up");
            Check((landing.A - start.B).magnitude < 0.3f && Mathf.Abs(landing.Value2 - start.Value4) < 0.3f,
                "and bursts there: " + (landing.A - start.B).magnitude.ToString("F2") + " m from where it was to end, " + landing.Value2.ToString("F2") + " m up");
            yield return WaitUntil(() => !View.IsStanding(wall), 3f, "the wall breaks on the client");
            Check(!View.IsStanding(wall), "on the client the wall breaks too");
            yield return WaitSeconds(2f);
        }
    }
}
#endif
