#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 098, ranged hits that no longer interrupt. <c>ranged-pull</c>: the player's water lands on an opponent
    /// pulling a building up: it is hurt and its pull goes on; then the player throws a large building at the
    /// opponent a step away, which hurts the opponent and never the thrower (story 098 had the blast hurt the thrower
    /// too; taken out 2026-12-05). <c>ranged-net-host</c> and <c>ranged-net-client</c>: the host pulls a building up
    /// while the client's water lands on it, and the pull goes on; then the client throws a large building at the host
    /// a step away, and only the host is hurt.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        int _ownHits;
        int _throwLandings;

        void CountOwnHits(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.MonsterHit && simEvent.Monster == simEvent.Other && simEvent.Size == (byte)HitKind.Building)
            {
                _ownHits++;
            }

            if (simEvent.Kind == SimEventKind.ThrowStarted)
            {
                Log("throw by " + simEvent.Monster + ": " + (simEvent.B - simEvent.A).magnitude.ToString("F1") + " m, " + simEvent.Value.ToString("F2") + " s in the air");
            }

            if (simEvent.Kind == SimEventKind.ThrowLanded)
            {
                _throwLandings++;
                Log("landed " + (simEvent.A - View.Latest.Monster(simEvent.Monster).Position).magnitude.ToString("F1") + " m from the thrower");
            }
        }

        /// <summary>
        /// A building of a size near a point with an open run out from one of its sides: a spot beside it to pull it
        /// from, and every few metres out to 24 m clear of other buildings, so a monster out there sees the side
        /// spot. -1 when there is none. The same on every machine: it reads only the layout and what stands.
        /// </summary>
        int OpenSideBuilding(BuildingSize size, Vector2 near, out Vector2 side, out Vector2 outward)
        {
            GameConfig game = Flow.Config;
            BuildingPlacement[] layout = View.Layout;
            int best = -1;
            float bestDistance = float.MaxValue;
            side = Vector2.zero;
            outward = Vector2.zero;
            for (int b = 0; b < layout.Length; b++)
            {
                if (layout[b].Size != size || !View.IsStanding(b))
                {
                    continue;
                }

                float half = game.SpecOf(size).FootprintHalfSize;
                foreach (Vector2 direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    Vector2 spot = layout[b].Position + (direction * (half + game.MonsterRadius + 1f));
                    bool open = true;
                    for (float run = 0f; run <= 24f && open; run += 3f)
                    {
                        Vector2 at = spot + (direction * run);
                        open = Mathf.Abs(at.x) < game.ArenaHalfSize - 10f && Mathf.Abs(at.y) < game.ArenaHalfSize - 10f;
                        for (int i = 0; i < layout.Length && open; i++)
                        {
                            open = i == b || !View.IsStanding(i)
                                || CollisionMath.DistanceToSquare(at, layout[i].Position, game.SpecOf(layout[i].Size).FootprintHalfSize) > game.MonsterRadius + 1f;
                        }
                    }

                    float distance = (spot - near).sqrMagnitude;
                    if (open && distance < bestDistance)
                    {
                        best = b;
                        bestDistance = distance;
                        side = spot;
                        outward = direction;
                    }
                }
            }

            return best;
        }

        /// <summary>Keeps a monster pulling a building up, slowly, as the host's long pull in story 096.</summary>
        static void KeepPulling(MonsterState monster, int building)
        {
            monster.Action = MonsterAction.Grabbing;
            monster.GrabTarget = building;
            monster.GrabDuration = 30f;
            monster.ActionTimer = 30f;
        }

        /// <summary>
        /// With a large building in hand, throws it at the opponent a step away. The crosshair on the opponent's body
        /// stops the aim there; the blast would reach back over the thrower, but a building never hurts its thrower.
        /// </summary>
        IEnumerator ThrowAtTheNearFoe()
        {
            yield return AimOnTheFoe(3f);
            Log("throwing at the opponent " + (Foe.Position - Me.Position).magnitude.ToString("F1") + " m away, aim " + (Flow.LocalInput.LastAim - Me.Position).magnitude.ToString("F1") + " m away");
            yield return PulseLeftMouse();
        }

        /// <summary>
        /// Turns the crosshair until the game's own aim point is on the opponent's body: looking at a point is steered
        /// from the camera, which does not stand on the crosshair's line, so the look is raised or lowered until the
        /// aim is there.
        /// </summary>
        IEnumerator AimOnTheFoe(float seconds)
        {
            _lookHeight = 3f;
            float until = Time.realtimeSinceStartup + seconds;
            int steady = 0;
            float onBody = Flow.Config.MonsterRadius + 0.5f;
            while (Time.realtimeSinceStartup < until && steady < 10)
            {
                AimAt(Foe.Position);
                yield return null;
                Vector2 aim = Flow.LocalInput.LastAim;
                if ((aim - Foe.Position).magnitude <= onBody)
                {
                    steady++;
                    continue;
                }

                steady = 0;
                Vector2 toward = Foe.Position - Me.Position;
                float beyond = Vector2.Dot(aim - Foe.Position, toward.sqrMagnitude > 0.01f ? toward.normalized : Vector2.up);
                _lookHeight = Mathf.Clamp(_lookHeight + (beyond > 0f ? -0.15f : 0.15f), -20f, 20f);
            }

            Log("aim " + (Flow.LocalInput.LastAim - Foe.Position).magnitude.ToString("F1") + " m from the opponent, look height " + _lookHeight.ToString("F1")
                + ", pitch " + Flow.LocalInput.Pitch.ToString("F0") + ", camera " + View.MainCamera.transform.position.ToString("F1") + ", me " + Me.Position.ToString("F1"));
        }

        IEnumerator RangedPullScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            GameSimulation sim = Flow.Session.Simulation;
            View.EventRaised += CountOwnHits;

            // The opponent pulls a building up; the player stands off with a water gun.
            int building = OpenSideBuilding(BuildingSize.Large, SimMe.Position, out Vector2 foeSide, out Vector2 outward);
            if (building < 0)
            {
                Fail("no large building with an open side");
                yield break;
            }

            Vector2 stand = foeSide + (outward * 16f);
            float until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = stand;
                Place(1 - View.LocalSlot, foeSide, -outward);
                yield return null;
            }

            sim.SpawnGroundItem(GroundItemKind.WaterGun, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 2f, "picked the water gun up");
            KeepPulling(SimFoe, building);
            yield return WaitSeconds(0.3f);
            Check(SimFoe.GrabTarget == building, "the opponent is pulling the building up");
            _lookHeight = 0f;
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.5f);
            float health = SimFoe.Health;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimFoe.Health < health, 2f, "the water lands on the opponent");
            yield return WaitSeconds(0.1f);
            yield return Screenshot("01-water-on-a-pull");
            Check(Mathf.Abs((health - SimFoe.Health) - game.WaterDamage) < 0.01f, "a water shot hurts " + game.WaterDamage + ": " + (health - SimFoe.Health));
            Check(SimFoe.Action == MonsterAction.Grabbing && SimFoe.GrabTarget == building, "and the pull goes on: " + SimFoe.Action);
            yield return PressDrop();
            yield return WaitSeconds(0.4f);

            // A large building thrown at the opponent a step away hurts the opponent, never the thrower.
            SimFoe.Action = MonsterAction.Free;
            SimFoe.GrabTarget = MonsterState.NoBuilding;
            yield return GrabBuilding(NearestStanding(BuildingSize.Large));
            Check(SimMe.IsHolding, "a large building is in hand");
            Vector2 at = SimMe.Position;
            float step = (game.MonsterRadius * 2f) + 3f;
            until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = at;
                Place(1 - View.LocalSlot, at + (ViewForward * step), -ViewForward);
                yield return null;
            }

            float mine = SimMe.Health;
            float theirs = SimFoe.Health;
            int ownHits = _ownHits;
            int landings = _throwLandings;
            yield return ThrowAtTheNearFoe();
            yield return WaitUntil(() => _throwLandings > landings, 3f, "the building lands");
            yield return WaitSeconds(0.15f);
            yield return Screenshot("02-own-building");
            Check(SimFoe.Health < theirs, "it hurt the opponent: " + SimFoe.Health);
            Check(_ownHits == ownHits && Mathf.Abs(SimMe.Health - mine) < 0.01f, "its own building did not hurt the thrower: " + SimMe.Health);
            View.EventRaised -= CountOwnHits;
        }

        IEnumerator RangedNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Flow.Config.GroundItemMax = 0;
            yield return WaitSeconds(1f);
            int building = OpenSideBuilding(BuildingSize.Large, RoadPoint(0f), out Vector2 hostSide, out Vector2 outward);
            if (building < 0)
            {
                Fail("no large building with an open side");
                yield break;
            }

            if (isHost)
            {
                yield return RangedNetHost(building, hostSide, outward);
            }
            else
            {
                yield return RangedNetClient(building);
            }
        }

        IEnumerator RangedNetHost(int building, Vector2 hostSide, Vector2 outward)
        {
            GameSimulation sim = Flow.Session.Simulation;
            int guest = 1 - View.LocalSlot;
            MonsterState them = sim.Monsters[guest];
            for (int i = 0; i < 20; i++)
            {
                SimMe.Position = hostSide;
                them.Position = hostSide + (outward * 16f);
                yield return null;
            }

            sim.SpawnGroundItem(GroundItemKind.WaterGun, them.Position);
            yield return WaitUntil(() => them.Weapon == (int)GroundItemKind.WaterGun, 3f, "the client picked the water gun up");

            // The host pulls the building up, slowly, while the client's water lands on it.
            AimAtWall(building);
            yield return WaitSeconds(0.8f);
            SetActionButton(true);
            yield return WaitUntil(() => SimMe.GrabTarget == building, 2f, "the host begins to pull the building up");
            float health = SimMe.Health;
            float until = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < until && SimMe.Health >= health && SimMe.GrabTarget == building)
            {
                SimMe.ActionTimer = SimMe.GrabDuration;
                yield return null;
            }

            Check(SimMe.Health < health, "the client's water hurt the host: " + SimMe.Health);
            Check(SimMe.GrabTarget == building, "and the host's pull went on");

            // Still pulling a while longer, so the client sees the pull go on past its hit too.
            until = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < until && SimMe.GrabTarget == building)
            {
                SimMe.ActionTimer = SimMe.GrabDuration;
                yield return null;
            }

            yield return Screenshot("03-host-pull-goes-on");
            SetActionButton(false);
            yield return WaitSeconds(0.5f);

            // The client takes a large building; the host stands it a step away in the open, and its throw at the host
            // hurts the host and not the client.
            View.EventRaised += CountOwnHits;
            yield return WaitUntil(() => them.HeldBuilding != MonsterState.NoBuilding, 30f, "the client holds a building");
            float step = (Flow.Config.MonsterRadius * 2f) + 3f;
            for (int i = 0; i < 30; i++)
            {
                SimMe.Position = hostSide;
                them.Position = hostSide + (outward * step);
                yield return null;
            }

            float hostBefore = SimMe.Health;
            float clientBefore = them.Health;
            int landings = _throwLandings;
            yield return WaitUntil(() => _throwLandings > landings, 30f, "the client's building lands");
            Check(SimMe.Health < hostBefore, "on the host, the client's building hurt the host: " + SimMe.Health);
            Check(_ownHits == 0 && Mathf.Abs(them.Health - clientBefore) < 0.01f, "on the host, the client's own building did not hurt the client: " + them.Health);
            View.EventRaised -= CountOwnHits;
            yield return WaitSeconds(2f);
        }

        IEnumerator RangedNetClient(int building)
        {
            int mine = View.LocalSlot;
            int host = 1 - mine;
            yield return WaitUntil(() => Me.Weapon == (int)GroundItemKind.WaterGun, 10f, "the water gun is in hand");
            yield return WaitUntil(() => View.Latest.Monster(host).Grabbing == building, 15f, "the host pulls the building up");
            // At the host's body: aimed at its feet, the line passed the corner of the building it stands at.
            yield return AimOnTheFoe(3f);
            float health = Foe.Health;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Foe.Health < health, 3f, "the water lands on the host");
            yield return WaitSeconds(0.3f);
            Check(View.Latest.Monster(host).Grabbing == building, "on the client too, the host's pull goes on");
            yield return Screenshot("04-client-water-on-the-pull");
            yield return WaitUntil(() => View.Latest.Monster(host).Grabbing == MonsterState.NoBuilding, 10f, "the host lets go");
            yield return PressDrop();
            yield return WaitSeconds(0.6f);

            // A large building thrown at the host a step away: it hurts the host and not the client.
            View.EventRaised += CountOwnHits;
            yield return GrabBuilding(NearestStanding(BuildingSize.Large));
            Check(Me.Held != MonsterState.NoBuilding, "the client holds a large building");
            StopMoving();
            float step = (Flow.Config.MonsterRadius * 2f) + 3.5f;
            yield return WaitUntil(() => (Foe.Position - Me.Position).magnitude <= step, 10f, "the host stands the client a step away");
            yield return WaitSeconds(0.8f);
            float mineBefore = Me.Health;
            float hostBefore = Foe.Health;
            yield return ThrowAtTheNearFoe();
            yield return WaitUntil(() => Foe.Health < hostBefore, 3f, "the client's building hurts the host");
            yield return WaitSeconds(0.15f);
            yield return Screenshot("05-client-own-building");
            Check(Mathf.Abs(Me.Health - mineBefore) < 0.01f, "the client's own building did not hurt it: " + Me.Health);
            View.EventRaised -= CountOwnHits;
            yield return WaitSeconds(3f);
        }
    }
}
#endif
