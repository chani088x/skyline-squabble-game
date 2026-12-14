using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class GrabThrowTests : SimulationTestBase
    {
        BuildingState FirstOfSize(BuildingSize size)
        {
            return Sim.Buildings.First(b => b.Size == size);
        }

        [Test]
        public void Grab_TakesConfiguredTime_AndRootsTheMonster()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = FirstOfSize(BuildingSize.Medium);
            PlaceBeside(monster, building);
            Vector2 start = monster.Position;

            TickOnce(new MonsterInput { Action = true, Aim = building.Position });
            Assert.AreEqual(MonsterAction.Grabbing, monster.Action);

            RunSeconds(Config.SpecOf(building.Size).GrabSeconds * 0.5f, new MonsterInput { Move = Vector2.right, Aim = building.Position, ActionHeld = true });
            Assert.AreEqual(MonsterState.NoBuilding, monster.HeldBuilding);
            Assert.Less((monster.Position - start).magnitude, 0.05f, "Must not walk while pulling up a building");

            RunSeconds(Config.SpecOf(building.Size).GrabSeconds, new MonsterInput { Aim = building.Position, ActionHeld = true });
            Assert.AreEqual(building.Index, monster.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Held, building.Phase);
        }

        [Test]
        public void Grab_OutOfReach_DoesNothing()
        {
            MonsterState monster = Sim.Monsters[0];
            monster.Position = Vector2.zero;
            TickOnce(new MonsterInput { Action = true, Aim = Vector2.up });
            Assert.AreEqual(MonsterAction.Free, monster.Action);
        }

        [Test]
        public void Sizes_DifferInEveryTradeOff()
        {
            BuildingSpec small = Config.SpecOf(BuildingSize.Small);
            BuildingSpec medium = Config.SpecOf(BuildingSize.Medium);
            BuildingSpec large = Config.SpecOf(BuildingSize.Large);
            Assert.That(new[] { small.GrabSeconds, medium.GrabSeconds, large.GrabSeconds }, Is.Ordered.Ascending);
            Assert.That(new[] { small.Damage, medium.Damage, large.Damage }, Is.Ordered.Ascending);
            Assert.That(new[] { small.BlastRadius, medium.BlastRadius, large.BlastRadius }, Is.Ordered.Ascending);
            Assert.That(new[] { small.CarrySpeedMultiplier, medium.CarrySpeedMultiplier, large.CarrySpeedMultiplier }, Is.Ordered.Descending);
            Assert.That(new[] { small.MaxRange, medium.MaxRange, large.MaxRange }, Is.Ordered.Descending);
        }

        [Test]
        public void Carrying_SlowsTheMonsterBySize()
        {
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, BuildingSize.Large);
            monster.Position = Vector2.zero;
            monster.Velocity = Vector2.zero;
            Sim.Buildings.ToList().ForEach(b => { if (b.Phase == BuildingPhase.Standing) { b.Phase = BuildingPhase.Regrowing; b.RegrowTimer = 100f; } });
            RunSeconds(1f, new MonsterInput { Move = Vector2.right, Aim = Vector2.zero });
            float expected = Config.MoveSpeed * Config.SpecOf(BuildingSize.Large).CarrySpeedMultiplier;
            Assert.That(monster.Position.x, Is.InRange(expected * 0.8f, expected * 1.02f));
        }

        [Test]
        public void Throw_FliesAlongArc_AndIsLimitedToRange()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = GiveBuilding(monster, BuildingSize.Large);
            float range = Config.SpecOf(BuildingSize.Large).MaxRange;
            Vector2 farAim = monster.Position + (Vector2.right * (range * 3f));

            TickOnce(new MonsterInput { Action = true, Aim = farAim });
            Assert.AreEqual(1, Sim.Throws.Count);
            ThrowState flight = Sim.Throws[0];
            Assert.LessOrEqual((flight.Target - flight.Origin).magnitude, range + 0.001f, "Throw must be limited to the building's range");
            Assert.AreEqual(BuildingPhase.Flying, building.Phase);
            Assert.AreEqual(MonsterState.NoBuilding, monster.HeldBuilding);

            Vector3 middle = ThrowArc.Evaluate(flight.Origin, flight.Target, flight.OriginHeight, flight.ArcHeight, 0.5f);
            Assert.Greater(middle.y, flight.OriginHeight, "The path must arc above the launch height");
            Vector3 end = ThrowArc.Evaluate(flight.Origin, flight.Target, flight.OriginHeight, flight.ArcHeight, 1f);
            Assert.AreEqual(0f, end.y, 0.001f);
        }

        [Test]
        public void Landing_HurtsEnemyWithFalloff_AndSparesThrower()
        {
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Medium);
            BuildingSpec spec = Config.SpecOf(BuildingSize.Medium);

            // Landing right on the thrower while the enemy stands at the edge of the blast.
            thrower.Position = new Vector2(0f, 0f);
            enemy.Position = new Vector2(spec.BlastRadius * 0.9f, 0f);
            Vector2 target = Vector2.zero;
            TickOnce(new MonsterInput { Action = true, Aim = target });
            Sim.Monsters[1].Position = enemy.Position;
            float before = thrower.Health;
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));

            Assert.AreEqual(before, thrower.Health, "The thrower must not be hurt by its own building");
            float dealt = Config.MaxHealth - enemy.Health;
            Assert.Greater(dealt, 0f);
            Assert.Less(dealt, spec.Damage * 0.7f, "Damage must fall off with distance from the centre");
        }

        [Test]
        public void Landing_CentreDealsFullDamage()
        {
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Small);
            thrower.Position = Vector2.zero;
            enemy.Position = new Vector2(10f, 0f);
            TickOnce(new MonsterInput { Action = true, Aim = enemy.Position });
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));
            Assert.AreEqual(Config.MaxHealth - Config.SpecOf(BuildingSize.Small).Damage, enemy.Health, 0.5f);
        }

        [Test]
        public void Landing_BreaksStandingBuildingsInRadius()
        {
            MonsterState thrower = Sim.Monsters[0];
            GiveBuilding(thrower, BuildingSize.Large);
            BuildingState neighbour = Sim.Buildings.First(b => b.Phase == BuildingPhase.Standing && b.Size == BuildingSize.Small);
            thrower.Position = neighbour.Position + new Vector2(0f, 8f);
            Sim.Monsters[1].Position = new Vector2(20f, 20f);
            TickOnce(new MonsterInput { Action = true, Aim = neighbour.Position });
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));
            Assert.AreEqual(BuildingPhase.Regrowing, neighbour.Phase);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.BuildingBroken && e.Building == neighbour.Index));
        }

        [Test]
        public void Regrow_RestoresBuilding_AndWaitsForMonsterToLeave()
        {
            MonsterState thrower = Sim.Monsters[0];
            BuildingState building = GiveBuilding(thrower, BuildingSize.Small);
            thrower.Position = building.Position + new Vector2(8f, 0f);
            TickOnce(new MonsterInput { Action = true, Aim = thrower.Position + new Vector2(8f, 0f) });
            RunSeconds(Sim.Throws[0].Duration + (Step * 2f));
            Assert.AreEqual(BuildingPhase.Regrowing, building.Phase);

            MonsterState squatter = Sim.Monsters[1];
            squatter.Position = building.Position;
            RunSeconds(Config.RegrowSeconds + 0.2f);
            Assert.AreEqual(BuildingPhase.Regrowing, building.Phase, "Must wait while a monster stands in the slot");

            squatter.Position = building.Position + new Vector2(8f, 8f);
            RunSeconds(Step * 2f);
            Assert.AreEqual(BuildingPhase.Standing, building.Phase);
        }

        [Test]
        public void Slap_HitsWithoutBuilding_PushesBack_AndHasCooldown()
        {
            MonsterState attacker = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            attacker.Position = Vector2.zero;
            enemy.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            float before = enemy.Position.x;

            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.AreEqual(Config.MaxHealth - Config.SlapDamage, enemy.Health, 0.001f);
            RunSeconds(0.1f);
            Assert.Greater(enemy.Position.x, before + 0.5f);

            float afterFirst = enemy.Health;
            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.AreEqual(afterFirst, enemy.Health, "Slap must respect its cooldown");
        }

        [Test]
        public void Slap_MakesTheEnemyDropItsBuilding()
        {
            MonsterState attacker = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            BuildingState carried = GiveBuilding(enemy, BuildingSize.Small);
            enemy.Position = new Vector2(0f, 0f);
            attacker.Position = new Vector2(-(Config.SlapRange - 0.5f), 0f);

            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.AreEqual(MonsterState.NoBuilding, enemy.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Regrowing, carried.Phase);
        }

        void PlaceFightBesideABuilding(out MonsterState attacker, out MonsterState enemy, out BuildingState building)
        {
            attacker = Sim.Monsters[0];
            enemy = Sim.Monsters[1];
            building = Sim.Buildings.First(b => b.Size == BuildingSize.Small);
            PlaceBeside(attacker, building);
            enemy.Position = attacker.Position + new Vector2(0f, -(Config.SlapRange - 0.5f));
        }

        // From the attacker beside the building, which is to its west: 56 degrees off the way to the building and
        // 4.3 m away, so in front of an attacker aiming at the building and inside the front reach (a slap reaches
        // nobody to the sides, story 121), clear of the building's corner and with its body off the building.
        static readonly Vector2 InFrontPastTheBuildingsCorner = new Vector2(-2.4f, -3.6f);

        [Test]
        public void SlapKey_BesideABuilding_SlapsTheEnemyNotTheBuilding()
        {
            PlaceFightBesideABuilding(out MonsterState attacker, out MonsterState enemy, out BuildingState building);
            enemy.Position = attacker.Position + InFrontPastTheBuildingsCorner;
            TickOnce(new MonsterInput { Slap = true, Aim = building.Position });
            Assert.AreEqual(Config.MaxHealth - Config.SlapDamage, enemy.Health, 0.001f);
            Assert.AreEqual(MonsterAction.Free, attacker.Action);
            Assert.AreEqual(BuildingPhase.Standing, building.Phase);
        }

        [Test]
        public void Click_AimedAtABuilding_GrabsEvenWithTheEnemyClose()
        {
            PlaceFightBesideABuilding(out MonsterState attacker, out MonsterState enemy, out BuildingState building);
            TickOnce(new MonsterInput { Action = true, Aim = building.Position });
            Assert.AreEqual(Config.MaxHealth, enemy.Health, 0.001f);
            Assert.AreEqual(MonsterAction.Grabbing, attacker.Action);
            Assert.AreEqual(building.Index, attacker.GrabTarget);
        }

        [Test]
        public void ActionKey_AimedAtTheEnemyInReach_DoesNotSlap()
        {
            PlaceFightBesideABuilding(out MonsterState attacker, out MonsterState enemy, out BuildingState _);
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = enemy.Position });
            Assert.AreEqual(Config.MaxHealth, enemy.Health, 0.001f);
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.Slapped));
            Assert.AreEqual(MonsterState.NoBuilding, attacker.GrabTarget);
        }

        [Test]
        public void GrabProgress_RisesFromZeroToOne()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(monster, building);
            Assert.AreEqual(0f, monster.GrabProgress);
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });
            float seconds = Config.SpecOf(BuildingSize.Large).GrabSeconds;
            var holding = new MonsterInput { Aim = building.Position, ActionHeld = true };
            RunSeconds(seconds * 0.5f, holding);
            Assert.AreEqual(0.5f, monster.GrabProgress, 0.08f);
            RunSeconds(seconds * 0.4f, holding);
            Assert.AreEqual(0.9f, monster.GrabProgress, 0.08f);
            RunSeconds(seconds * 0.2f, holding);
            Assert.AreEqual(building.Index, monster.HeldBuilding);
            Assert.AreEqual(0f, monster.GrabProgress, "Progress is only reported during a grab");
        }

        [Test]
        public void CancelGrab_FreesTheMonsterAndLeavesTheBuildingStanding()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(monster, building);
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });
            Assert.AreEqual(MonsterAction.Grabbing, monster.Action);
            RunSeconds(Config.SpecOf(BuildingSize.Large).GrabSeconds * 0.5f, new MonsterInput { Aim = building.Position, ActionHeld = true });
            Sim.ClearEvents();

            TickOnce(new MonsterInput { CancelGrab = true });

            Assert.AreEqual(MonsterAction.Free, monster.Action);
            Assert.AreEqual(MonsterState.NoBuilding, monster.GrabTarget);
            Assert.AreEqual(MonsterState.NoBuilding, monster.HeldBuilding);
            Assert.AreEqual(0f, monster.GrabProgress);
            Assert.AreEqual(BuildingPhase.Standing, building.Phase);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.GrabCancelled && e.Building == building.Index));
        }

        [Test]
        public void CancelGrab_LetsTheSameBuildingBeGrabbedAgain()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Medium);
            PlaceBeside(monster, building);
            TickOnce(new MonsterInput { Action = true, Aim = building.Position });
            TickOnce(new MonsterInput { CancelGrab = true });
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });
            RunSeconds(Config.SpecOf(BuildingSize.Medium).GrabSeconds + Step, new MonsterInput { Aim = building.Position, ActionHeld = true });
            Assert.AreEqual(building.Index, monster.HeldBuilding);
        }

        [Test]
        public void CancelGrab_WithABuildingInHand_DropsItToRegrow()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = GiveBuilding(monster, BuildingSize.Small);
            Sim.ClearEvents();

            TickOnce(new MonsterInput { CancelGrab = true });

            Assert.AreEqual(MonsterState.NoBuilding, monster.HeldBuilding);
            Assert.AreEqual(MonsterAction.Free, monster.Action, "letting go costs no recovery time");
            Assert.AreEqual(BuildingPhase.Regrowing, building.Phase);
            Assert.AreEqual(Config.RegrowSeconds, building.RegrowTimer, Step);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.BuildingBroken && e.Building == building.Index && e.Monster == monster.Slot));
        }

        [Test]
        public void CancelGrab_WithABuildingInHand_DoesNotAlsoThrowIt()
        {
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, BuildingSize.Small);
            Sim.ClearEvents();

            TickOnce(new MonsterInput { CancelGrab = true, Action = true, Aim = monster.Position + Vector2.up });

            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.ThrowStarted));
        }

        [Test]
        public void CancelGrab_WithEmptyHands_DoesNothing()
        {
            MonsterState monster = Sim.Monsters[0];
            Sim.ClearEvents();

            TickOnce(new MonsterInput { CancelGrab = true });

            Assert.AreEqual(MonsterAction.Free, monster.Action);
            Assert.IsEmpty(Sim.Events.Where(e => e.Kind == SimEventKind.BuildingBroken || e.Kind == SimEventKind.GrabCancelled));
        }
    }
}
