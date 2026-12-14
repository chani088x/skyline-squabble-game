using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: what a client foresees of its own pull is what the rules do with the same press. The target and the
    /// length come from the shared <see cref="PullRules"/>; the gauge of a <see cref="PullForecast"/> begun on the
    /// frame of the press is the rules' own gauge at every step.
    /// </summary>
    public sealed class PullRulesTests : SimulationTestBase
    {
        static readonly Vector2 Open = Vector2.zero;
        static readonly Vector2 TankSpot = new Vector2(0f, 4f);

        MonsterState Me => Sim.Monsters[0];

        /// <summary>What a client would choose from the same place and aim, with the world as the rules have it.</summary>
        void Choose(Vector2 aim, out int building, out int tank)
        {
            PullRules.Choose(Me.Position, aim, PullRules.AimSlack(Config, false), Config.BuildLayout(), Config,
                index => Sim.Buildings[index].Phase == BuildingPhase.Standing && GrabTargeting.CanLift(Sim.Buildings[index].Size, Me.IsRaging) && !Sim.BuildingPulledByAnother(index, -1),
                Sim.TankCount, Sim.Tank, Sim.TankTaken, out building, out tank);
        }

        void PutTank(Vector2 at)
        {
            Sim.SetTankCount(1);
            var state = new TankState { Position = new Vector3(at.x, 1f, at.y) };
            Sim.SetTank(0, in state);
        }

        [Test]
        public void Choose_BesideABuildingAimedAt_IsTheBuildingTheRulesPull()
        {
            // Arrange
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Medium);
            PlaceBeside(Me, building);

            // Act
            Choose(building.Position, out int chosen, out int tank);
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });

            // Assert
            Assert.AreEqual(building.Index, chosen);
            Assert.AreEqual(MonsterState.NoTank, tank);
            Assert.AreEqual(MonsterAction.Grabbing, Me.Action);
            Assert.AreEqual(Me.GrabTarget, chosen);
            Assert.AreEqual(Me.GrabDuration, PullRules.BuildingSeconds(Config, building.Size, false), 0.0001f);
        }

        [Test]
        public void Choose_AimedAtATankInReach_IsTheTankTheRulesPull()
        {
            // Arrange
            Me.Position = Open;
            PutTank(TankSpot);

            // Act
            Choose(TankSpot, out int building, out int tank);
            TickOnce(new MonsterInput { Action = true, Aim = TankSpot, ActionHeld = true });

            // Assert
            Assert.AreEqual(0, tank);
            Assert.AreEqual(MonsterState.NoBuilding, building);
            Assert.AreEqual(Me.GrabTank, tank);
            Assert.AreEqual(Me.GrabDuration, PullRules.TankSeconds(Config, false), 0.0001f);
        }

        [Test]
        public void Choose_NothingUnderTheAim_IsNothing_AndTheRulesPullNothing()
        {
            // Arrange
            Me.Position = Open;
            var aim = new Vector2(0f, 3f);

            // Act
            Choose(aim, out int building, out int tank);
            TickOnce(new MonsterInput { Action = true, Aim = aim, ActionHeld = true });

            // Assert
            Assert.AreEqual(MonsterState.NoBuilding, building);
            Assert.AreEqual(MonsterState.NoTank, tank);
            Assert.AreEqual(MonsterAction.Free, Me.Action);
        }

        [Test]
        public void Seconds_Raging_AreShorterByTheRageFactor()
        {
            Config.RageGrabSpeedFactor = 1.5f;

            Assert.AreEqual(Config.SpecOf(BuildingSize.Large).GrabSeconds / 1.5f, PullRules.BuildingSeconds(Config, BuildingSize.Large, true), 0.0001f);
            Assert.AreEqual(Config.TankGrabSeconds / 1.5f, PullRules.TankSeconds(Config, true), 0.0001f);
            Assert.AreEqual(Config.TankGrabSeconds, PullRules.TankSeconds(Config, false), 0.0001f);
        }

        [Test]
        public void Forecast_BegunOnTheFrameOfThePress_HasTheRulesGaugeAtEveryStep()
        {
            // Arrange
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(Me, building);
            Choose(building.Position, out int chosen, out int tank);
            var forecast = new PullForecast();
            double clock = 0d;

            // Act: the press, on the rules and on the forecast in the same step.
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });
            clock += Step;
            forecast.Begin(clock, chosen, tank, PullRules.BuildingSeconds(Config, building.Size, false));
            var holding = new MonsterInput { Aim = building.Position, ActionHeld = true };
            int compared = 0;
            float widest = 0f;
            for (int step = 0; step < 200 && Me.Action == MonsterAction.Grabbing; step++)
            {
                Assert.AreEqual(Me.GrabProgress, forecast.Progress(clock), 0.002f, "step " + step);
                widest = Mathf.Max(widest, Mathf.Abs(Me.GrabProgress - forecast.Progress(clock)));
                compared++;
                TickOnce(holding);
                clock += Step;
                forecast.Advance(clock, Step, true, false);
            }

            // Assert
            Assert.Greater(compared, 20, "the pull lasted");
            Assert.AreEqual(building.Index, Me.HeldBuilding, "the rules have the building in hand");
            Assert.AreEqual(1f, forecast.Progress(clock), 0.0001f, "and the forecast's gauge is full at that step");
            Assert.Less(widest, 0.002f);
        }

        [Test]
        public void Forecast_KeyLetGo_EndsOnTheStepTheRulesCancel()
        {
            // Arrange
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(Me, building);
            var forecast = new PullForecast();
            double clock = 0d;
            TickOnce(new MonsterInput { Action = true, Aim = building.Position, ActionHeld = true });
            clock += Step;
            forecast.Begin(clock, building.Index, MonsterState.NoTank, PullRules.BuildingSeconds(Config, building.Size, false));
            var holding = new MonsterInput { Aim = building.Position, ActionHeld = true };
            for (int step = 0; step < 10; step++)
            {
                TickOnce(holding);
                clock += Step;
                forecast.Advance(clock, Step, true, false);
            }

            // Act: the key comes up.
            TickOnce(new MonsterInput { Aim = building.Position });
            clock += Step;
            PullChange change = forecast.Advance(clock, Step, false, false);

            // Assert
            Assert.AreEqual(MonsterAction.Free, Me.Action, "the rules stop the pull");
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.AreEqual(PullChange.LetGo, change, "and so does the forecast, on the same step");
        }

        [Test]
        public void Choose_ATankAgainstAWall_AimedAtTheTank_IsTheTankAndNotTheBuilding_AsTheRulesHaveIt()
        {
            // Arrange: the aim is on the tank and within the slack of the wall, so both could be meant.
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Medium);
            PlaceBeside(Me, building);
            float half = Config.SpecOf(building.Size).FootprintHalfSize;
            Vector2 spot = building.Position + new Vector2(half + (PullRules.AimSlack(Config, false) * 0.5f), 0f);
            PutTank(spot);

            // Act
            Choose(spot, out int chosen, out int tank);
            TickOnce(new MonsterInput { Action = true, Aim = spot, ActionHeld = true });

            // Assert
            Assert.AreEqual(0, tank);
            Assert.AreEqual(MonsterState.NoBuilding, chosen);
            Assert.AreEqual(Me.GrabTank, tank);
        }
    }
}
