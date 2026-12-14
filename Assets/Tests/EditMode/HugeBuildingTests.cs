using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 081 (design/feature-plan-2026-12.md S11b): the downtown towers are buildings of a fourth size.
    /// Only a raging monster pulls one up (story 089; the finale before, story 083, and the power boost before
    /// that), with the button held (story 084), slowly enough for a hit to stop it; a calm monster's grab only
    /// makes it shudder. It is carried slowly, thrown short and hard, stands through every blast, is flattened by
    /// the rolling Ferris wheel (counting as one building) and stands again after a longer wait.
    /// </summary>
    public sealed class HugeBuildingTests : SimulationTestBase
    {
        // The compact arena's half: a tower at the top middle with a medium, a large and a small building
        // beside it; each is point-mirrored, and both spawn corners stay clear.
        static readonly Vector2 TowerAt = new Vector2(0f, 14f);

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        BuildingState Tower => Sim.Buildings.First(b => (b.Position - TowerAt).sqrMagnitude < 0.01f);

        [SetUp]
        public void UseTowers()
        {
            Config.HalfLayout = new[]
            {
                new BuildingPlacement(TowerAt.x, TowerAt.y, BuildingSize.Huge),
                new BuildingPlacement(-14f, 14f, BuildingSize.Medium),
                new BuildingPlacement(14f, 14f, BuildingSize.Large),
                new BuildingPlacement(-14f, 3f, BuildingSize.Small)
            };

            Config.HugeSpec = new BuildingSpec
            {
                GrabSeconds = 1.6f, CarrySpeedMultiplier = 0.45f, Damage = 45f, BlastRadius = 8f,
                MaxRange = 20f, FootprintHalfSize = 4f, Height = 40f,
                FlightBaseSeconds = 0.6f, FlightSecondsPerMeter = 0.03f
            };
            Config.HugeRegrowSeconds = 20f;
            Restart();
        }

        void Restart()
        {
            Sim = new GameSimulation(Config);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Sim.ClearEvents();
        }

        /// <summary>The action button held down at the tower: a tower comes up only while it is held (story 084).</summary>
        MonsterInput HoldAt(Vector2 aim) => new MonsterInput { ActionHeld = true, Aim = aim };

        /// <summary>The press that starts a pull, with the button down.</summary>
        static MonsterInput PressAt(Vector2 aim) => new MonsterInput { Action = true, ActionHeld = true, Aim = aim };

        /// <summary>Brings a monster down to the rage line and lets one step pass, so it rages (story 089).</summary>
        void Enrage(MonsterState monster)
        {
            Config.Rage = true;
            monster.Health = Config.RageHealth;
            TickOnce();
            Assert.IsTrue(monster.IsRaging, "it rages");
            Sim.ClearEvents();
        }

        /// <summary>The seconds a raging monster takes to pull the tower up.</summary>
        float RagingTowerSeconds => Config.HugeSpec.GrabSeconds / Config.RageGrabSpeedFactor;

        /// <summary>
        /// Me, raging, beside the tower, holding the button to pull it up and holding it at the end; then healed
        /// above the rage line, so the tower stays in hand and what follows is measured on a calm monster.
        /// </summary>
        void LiftTower()
        {
            Enrage(Me);
            PlaceBeside(Me, Tower);
            TickOnce(PressAt(Tower.Position));
            RunSeconds(RagingTowerSeconds + Step, HoldAt(Tower.Position));
            Assert.AreEqual(Tower.Index, Me.HeldBuilding, "the tower is in hand");
            Me.Health = Config.MaxHealth;
            TickOnce();
            Assert.IsFalse(Me.IsRaging, "calm again");
            Assert.AreEqual(Tower.Index, Me.HeldBuilding, "the tower stays in hand once the rage ends");
            Sim.ClearEvents();
        }

        [Test]
        public void Grab_TowerWhileCalm_DoesNotStartAndTheTowerShudders()
        {
            // Arrange: rage on, but Me at full health (story 089).
            Config.Rage = true;
            PlaceBeside(Me, Tower);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Tower.Position });

            // Assert
            Assert.IsFalse(Me.IsRaging);
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreNotEqual(MonsterAction.Grabbing, Me.Action);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.GrabStarted));
            SimEvent refused = Sim.Events.Single(e => e.Kind == SimEventKind.GrabRefused);
            Assert.AreEqual(Tower.Index, refused.Building);
            Assert.AreEqual(0, refused.Monster);
            Assert.AreEqual(BuildingPhase.Standing, Tower.Phase);
        }

        [Test]
        public void Grab_TowerWhileRaging_TakesItsGrabSecondsOverTheRageFactorThenHoldsIt()
        {
            // Arrange (story 089)
            Enrage(Me);
            PlaceBeside(Me, Tower);

            // Act
            TickOnce(PressAt(Tower.Position));
            RunSeconds(RagingTowerSeconds - (Step * 5f), HoldAt(Tower.Position));
            bool heldEarly = Me.HeldBuilding == Tower.Index;
            RunSeconds(Step * 6f, HoldAt(Tower.Position));

            // Assert
            Assert.IsFalse(heldEarly, "not before its grab seconds, made shorter by the rage");
            Assert.AreEqual(Tower.Index, Me.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Held, Tower.Phase);
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.GrabRefused));
        }

        [Test]
        public void Grab_TowerHitWhilePulling_StopsThePull()
        {
            // Arrange: Me, raging, pulling the tower, the foe beside Me.
            Enrage(Me);
            PlaceBeside(Me, Tower);
            TickOnce(PressAt(Tower.Position));
            RunSeconds(0.4f, HoldAt(Tower.Position));
            Assert.AreEqual(Tower.Index, Me.GrabTarget, "pulling");
            Foe.Position = Me.Position + new Vector2(0f, -2.5f);
            Foe.SlapCooldown = 0f;

            // Act: the button stays down, so only the slap can stop the pull.
            TickOnce(HoldAt(Tower.Position), new MonsterInput { Slap = true, Aim = Me.Position });
            RunSeconds(Config.HugeSpec.GrabSeconds, HoldAt(Tower.Position));

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, Me.GrabTarget);
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.AreEqual(BuildingPhase.Standing, Tower.Phase);
        }

        [Test]
        public void Carrying_ATower_SlowsTheMonsterToItsMultiplier()
        {
            // Arrange
            LiftTower();
            Me.Position = new Vector2(-20f, 0f);
            Me.Velocity = Vector2.zero;
            Foe.Position = new Vector2(20f, -24f);
            foreach (BuildingState building in Sim.Buildings.Where(b => b.Phase == BuildingPhase.Standing))
            {
                building.Phase = BuildingPhase.Regrowing;
                building.RegrowTimer = 100f;
            }

            // Act
            RunSeconds(1f, new MonsterInput { Move = Vector2.right, Aim = Vector2.zero });

            // Assert
            float expected = Config.MoveSpeed * Config.HugeSpec.CarrySpeedMultiplier;
            Assert.That(Me.Position.x + 20f, Is.InRange(expected * 0.8f, expected * 1.02f));
        }

        [Test]
        public void Throw_ATower_HurtsItsDamage()
        {
            // Arrange
            LiftTower();
            Foe.Position = Me.Position + new Vector2(0f, -8f);
            Foe.Health = Config.MaxHealth;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position });
            RunSeconds(Sim.Throws[0].Duration + Step);

            // Assert
            float expected = Config.HugeSpec.Damage;
            Assert.AreEqual(Config.MaxHealth - expected, Foe.Health, 0.01f);
        }

        [Test]
        public void Throw_ATower_FliesNoFartherThanItsRange()
        {
            // Arrange
            LiftTower();

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Me.Position + new Vector2(0f, -200f) });

            // Assert
            ThrowState flight = Sim.Throws.Single();
            Assert.AreEqual(Config.HugeSpec.MaxRange, (flight.Target - flight.Origin).magnitude, 0.01f);
        }

        [Test]
        public void Blast_BesideATower_LeavesItStanding()
        {
            // Arrange: Me holding the large building, throwing it right beside the tower.
            BuildingState large = GiveBuilding(Me, BuildingSize.Large);
            Foe.Position = new Vector2(20f, -24f);
            Vector2 beside = Tower.Position + new Vector2(Config.HugeSpec.FootprintHalfSize + 1f, -Config.HugeSpec.FootprintHalfSize - 1f);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = beside });
            RunSeconds(Sim.Throws[0].Duration + Step);

            // Assert
            Assert.AreEqual(BuildingPhase.Regrowing, large.Phase, "the thrown building landed");
            Assert.AreEqual(BuildingPhase.Standing, Tower.Phase, "the tower stands through the blast");
            Assert.IsFalse(Sim.Events.Any(e => e.Kind == SimEventKind.BuildingBroken && e.Building == Tower.Index));
        }

        [Test]
        public void Regrow_AThrownTower_TakesTheTowersRegrowSeconds()
        {
            // Arrange
            LiftTower();
            BuildingState tower = Tower;
            TickOnce(new MonsterInput { Action = true, Aim = Me.Position + new Vector2(0f, -10f) });
            RunSeconds(Sim.Throws[0].Duration + Step);
            Assert.AreEqual(BuildingPhase.Regrowing, tower.Phase);
            Me.Position = new Vector2(-20f, -20f);

            // Act
            RunSeconds(Config.HugeRegrowSeconds - 1f);
            BuildingPhase early = tower.Phase;
            RunSeconds(1.5f);

            // Assert
            Assert.That(Config.HugeRegrowSeconds, Is.GreaterThan(Config.RegrowSeconds), "the test tells the two waits apart");
            Assert.AreEqual(BuildingPhase.Regrowing, early, "still away after a plain building's wait");
            Assert.AreEqual(BuildingPhase.Standing, tower.Phase);
        }

        [Test]
        public void Wheel_RollingIntoTowers_FlattensThemOneBuildingEach()
        {
            // Arrange: two towers on the wheel's line (y = 0), and a wheel that breaks after one building. The
            // wheel is small, so the nearer tower is out of its reach while it stands on its stand.
            Config.HalfLayout = new[] { new BuildingPlacement(8f, 0f, BuildingSize.Huge) };
            Config.WheelRadius = 6f;
            Config.FerrisWheel = true;
            Config.CompactWheelHome = new Vector2(-24f, 0f);
            Config.CompactWheelAlongX = true;
            Config.WheelBuildingWear = Config.WheelDurability;
            Restart();
            Foe.Position = new Vector2(0f, -24f);
            Me.Position = Config.CompactWheelHome + new Vector2(0f, Config.WheelStandHalfWidth + Config.MonsterRadius - 0.5f);
            Me.Facing = Vector2.right;
            Me.HasWheelTicket = true;
            TickOnce(new MonsterInput { Aim = Config.CompactWheelHome + (Vector2.right * 10f), Board = true });
            Assert.IsTrue(Me.RidingWheel, "on the wheel with a ticket and the board key (story 089)");
            Sim.ClearEvents();

            // Act
            RunSeconds(2f);

            // Assert: the nearer tower is flattened and counts as the one building; the farther still stands.
            BuildingState near = Sim.Buildings.Single(b => b.Position.x < 0f);
            BuildingState far = Sim.Buildings.Single(b => b.Position.x > 0f);
            Assert.AreEqual(BuildingPhase.Regrowing, near.Phase);
            Assert.AreEqual(BuildingPhase.Standing, far.Phase);
            Assert.AreEqual(WheelPhase.Gone, Sim.Wheel.Phase);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.BuildingBroken));
        }

        [Test]
        public void Layout_TheCitysTowers_AreHugeBuildingsAfterEveryOther()
        {
            // Arrange
            Config.UseCityLayout = true;
            Config.HugeBuildings = true;
            StaticBlocker[] towers = Config.City.Blockers.Where(b => b.Kind == BlockerKind.Skyscraper).ToArray();

            // Act
            BuildingPlacement[] layout = Config.BuildLayout();
            StaticBlocker[] solid = Config.BuildSolidBlockers();

            // Assert
            Assert.AreEqual(8, towers.Length, "one tower in each downtown block");
            BuildingPlacement[] tail = layout.Skip(layout.Length - towers.Length).ToArray();
            Assert.IsTrue(tail.All(p => p.Size == BuildingSize.Huge), "the towers come last");
            Assert.AreEqual(towers.Length, layout.Count(p => p.Size == BuildingSize.Huge));
            CollectionAssert.AreEqual(towers.Select(t => t.Center).ToArray(), tail.Select(p => p.Position).ToArray());
            Assert.IsFalse(solid.Any(b => b.Kind == BlockerKind.Skyscraper), "a tower collides as a building");
            Assert.IsTrue(Config.BuildBlockers().Any(b => b.Kind == BlockerKind.Skyscraper), "the drawn city keeps its towers");
            CollectionAssert.AreEqual(Config.City.Buildings, layout.Take(Config.City.Buildings.Length).ToArray(), "every other building keeps its slot");
        }

        [Test]
        public void Layout_TowersTurnedOff_AreBlockersAsBefore()
        {
            // Arrange
            Config.UseCityLayout = true;
            Config.HugeBuildings = false;

            // Act
            BuildingPlacement[] layout = Config.BuildLayout();
            StaticBlocker[] solid = Config.BuildSolidBlockers();

            // Assert
            Assert.IsFalse(layout.Any(p => p.Size == BuildingSize.Huge));
            Assert.AreEqual(8, solid.Count(b => b.Kind == BlockerKind.Skyscraper));
        }

        [Test]
        public void Ai_Raging_GoesForTheTower()
        {
            // Arrange: the AI (slot 1) just below the tower, raging (story 089); the player far away.
            var brain = new AiBrain(Config.Ai, 1, 4242);
            Me.Position = new Vector2(-24f, -24f);
            Foe.Position = new Vector2(0f, 4f);
            Enrage(Foe);

            // Act
            int pulled = PulledByTheAi(brain);

            // Assert
            Assert.AreEqual(Tower.Index, pulled);
        }

        [Test]
        public void Ai_Calm_LeavesTheTowerAlone()
        {
            // Arrange: rage on, but the AI at full health (story 089).
            Config.Rage = true;
            var brain = new AiBrain(Config.Ai, 1, 4242);
            Me.Position = new Vector2(-24f, -24f);
            Foe.Position = new Vector2(0f, 4f);

            // Act
            int pulled = PulledByTheAi(brain);

            // Assert
            Assert.GreaterOrEqual(pulled, 0, "it pulls up something");
            Assert.AreNotEqual(BuildingSize.Huge, Sim.Buildings[pulled].Size);
        }

        int PulledByTheAi(AiBrain brain)
        {
            for (int i = 0; i < 500; i++)
            {
                MonsterInput ai = brain.Decide(Sim, Step);
                Sim.Tick(Step, default, in ai);
                SimEvent grab = Sim.Events.FirstOrDefault(e => e.Kind == SimEventKind.GrabStarted && e.Monster == 1);
                Sim.ClearEvents();
                if (grab.Kind == SimEventKind.GrabStarted)
                {
                    return grab.Building;
                }
            }

            return -1;
        }

        [Test]
        public void Sanitize_ATowersEvents_AreAcceptedAndARefusalNeedsATower()
        {
            // Arrange
            int buildings = Sim.Buildings.Length;
            var broken = new SimEvent { Kind = SimEventKind.BuildingBroken, Building = (short)Tower.Index, Size = (byte)BuildingSize.Huge };
            var refused = new SimEvent { Kind = SimEventKind.GrabRefused, Building = (short)Tower.Index, Size = (byte)BuildingSize.Huge, Other = -1 };
            var refusedPlain = new SimEvent { Kind = SimEventKind.GrabRefused, Building = 1, Size = (byte)BuildingSize.Medium, Other = -1 };
            var refusedNowhere = new SimEvent { Kind = SimEventKind.GrabRefused, Building = (short)buildings, Size = (byte)BuildingSize.Huge, Other = -1 };
            var tooBig = new SimEvent { Kind = SimEventKind.BuildingBroken, Building = 0, Size = GameConfig.BuildingSizeCount };

            // Act / Assert
            Assert.IsTrue(NetProtocol.TrySanitize(ref broken, buildings, 0, GameConfig.BuildingSizeCount));
            Assert.IsTrue(NetProtocol.TrySanitize(ref refused, buildings, 0, GameConfig.BuildingSizeCount));
            Assert.IsFalse(NetProtocol.TrySanitize(ref refusedPlain, buildings, 0, GameConfig.BuildingSizeCount), "only a tower refuses");
            Assert.IsFalse(NetProtocol.TrySanitize(ref refusedNowhere, buildings, 0, GameConfig.BuildingSizeCount), "a building that is not there");
            Assert.IsFalse(NetProtocol.TrySanitize(ref tooBig, buildings, 0, GameConfig.BuildingSizeCount), "a size that does not exist");
        }
    }
}
