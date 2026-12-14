using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 074: a monster pulls a defence tank up like a building and fires its five shells through the
    /// crosshair; the fifth, a drop or a hit breaks it in hand. The rules judge it all; the host's defence
    /// force only writes where the tanks are.
    /// </summary>
    public sealed class TankGrabTests : SimulationTestBase
    {
        /// <summary>An open spot of the compact arena, a few metres from every building.</summary>
        static readonly Vector2 Open = Vector2.zero;
        static readonly Vector2 TankSpot = new Vector2(0f, 4f);

        MonsterState Me => Sim.Monsters[0];
        MonsterState Foe => Sim.Monsters[1];

        void PutTank(Vector2 at, AlertStateByte alert = AlertStateByte.Patrol, bool hidden = false)
        {
            Sim.SetTankCount(1);
            var state = new TankState { Position = new Vector3(at.x, 1f, at.y), Alert = (byte)alert, Hidden = hidden };
            Sim.SetTank(0, in state);
        }

        /// <summary>The defence's alert states as the rules see them: a byte (the rules do not know the AI).</summary>
        enum AlertStateByte : byte
        {
            Patrol = 0,
            Disabled = 4
        }

        void GrabTheTank()
        {
            Me.Position = Open;
            Foe.Position = new Vector2(0f, -20f);
            PutTank(TankSpot);
            TickOnce(new MonsterInput { Action = true, Aim = TankSpot, ActionHeld = true });
            RunSeconds(Config.TankGrabSeconds + Step, new MonsterInput { Aim = TankSpot, ActionHeld = true });
            Assert.AreEqual(0, Me.HeldTank, "the tank is in hand");
            Sim.ClearEvents();
        }

        [Test]
        public void Action_AimedAtATankInReach_PullsItUpAndHoldsItWithFiveShells()
        {
            // Arrange
            Me.Position = Open;
            PutTank(TankSpot);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = TankSpot, ActionHeld = true });
            bool pulling = Me.Action == MonsterAction.Grabbing && Me.GrabTank == 0;
            RunSeconds(Config.TankGrabSeconds + Step, new MonsterInput { Aim = TankSpot, ActionHeld = true });

            // Assert
            Assert.IsTrue(pulling, "it is pulled up first, like a building");
            Assert.AreEqual(0, Me.HeldTank);
            Assert.AreEqual(Config.TankShots, Me.TankShots);
            Assert.AreEqual(MonsterState.NoBuilding, Me.HeldBuilding);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.TankGrabbed && e.Monster == 0 && e.Building == 0));
        }

        [Test]
        public void Action_TankOutOfReach_IsNotPulled()
        {
            // Arrange
            Me.Position = Open;
            PutTank(new Vector2(0f, 9f));

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = new Vector2(0f, 9f) });

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.GrabTank);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Action_TankKnockedOutOrHidden_IsNotPulled(bool disabled, bool hidden)
        {
            // Arrange
            Me.Position = Open;
            PutTank(TankSpot, disabled ? AlertStateByte.Disabled : AlertStateByte.Patrol, hidden);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = TankSpot });

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.GrabTank);
        }

        [Test]
        public void Action_TankAnotherMonsterHolds_IsNotPulled()
        {
            // Arrange
            GrabTheTank();
            Foe.Position = Open + new Vector2(2f, 0f);

            // Act
            TickOnce(default, new MonsterInput { Action = true, Aim = Sim.Tank(0).Position });

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Foe.GrabTank);
        }

        [Test]
        public void Shoot_WhileHolding_FiresOneShellAndWaitsTheInterval()
        {
            // Arrange
            GrabTheTank();
            var target = new Vector2(0f, -15f);

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = target });
            int afterFirst = Me.TankShots;
            TickOnce();
            TickOnce(new MonsterInput { Action = true, Aim = target });
            int tooSoon = Me.TankShots;
            RunSeconds(Config.TankShotIntervalSeconds);
            TickOnce(new MonsterInput { Action = true, Aim = target });

            // Assert
            Assert.AreEqual(Config.TankShots - 1, afterFirst);
            Assert.AreEqual(afterFirst, tooSoon, "a second press within the interval fires nothing");
            Assert.AreEqual(Config.TankShots - 2, Me.TankShots);
            SimEvent shot = Sim.Events.First(e => e.Kind == SimEventKind.ShotFired);
            Assert.AreEqual(0, shot.Monster);
            Assert.AreEqual(target, shot.B);
            Assert.Greater(shot.Value, 0f);
        }

        [Test]
        public void Shot_LandingBesideTheOpponent_HurtsItTheShotsDamage()
        {
            // Arrange
            GrabTheTank();
            Foe.Position = new Vector2(0f, -15f);
            float before = Foe.Health;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position + new Vector2(Config.TankShotBlastRadius * 0.5f, 0f) });
            RunSeconds(2f);

            // Assert
            Assert.AreEqual(before - Config.TankShotDamage, Foe.Health, 0.001f);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.ShotLanded && e.Other == 1));
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.MonsterHit && e.Monster == 1 && e.Other == 0), "the damage is the shooter's");
        }

        [Test]
        public void Shot_Hit_HurtsOneAndDoesNotStun()
        {
            // Arrange: 2026-12-01, the tank was nerfed: 3 a shell (was 10) and no stun (was 0.2 s); 2026-12-04, 1 a
            // shell (story 098).
            GrabTheTank();
            Foe.Position = new Vector2(0f, -15f);
            float before = Foe.Health;

            // Act: fire, run until the shell lands, then one more step.
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position + new Vector2(Config.TankShotBlastRadius * 0.5f, 0f) });
            bool landed = false;
            for (int i = 0; i < 200 && !landed; i++)
            {
                Sim.ClearEvents();
                TickOnce();
                landed = Sim.Events.Any(e => e.Kind == SimEventKind.ShotLanded);
            }

            TickOnce();

            // Assert
            Assert.IsTrue(landed, "the shell landed");
            Assert.AreEqual(1f, Config.TankShotDamage);
            Assert.AreEqual(0f, Config.TankShotStunSeconds);
            Assert.AreEqual(before - 1f, Foe.Health, 0.001f);
            Assert.AreNotEqual(MonsterAction.Stunned, Foe.Action, "free to act the step after the hit");
        }

        [Test]
        public void Shot_LandingOnTheNearSideOfTheBody_HurtsIt()
        {
            // Arrange: aimed at a monster, the crosshair meets its body on the near side, so the shell lands
            // that far from its middle (story 074 found shells aimed at a body all missing).
            GrabTheTank();
            Foe.Position = new Vector2(0f, -15f);
            float before = Foe.Health;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position + new Vector2(0f, Config.TankShotBlastRadius + (Config.MonsterRadius * 0.5f)) });
            RunSeconds(2f);

            // Assert
            Assert.AreEqual(before - Config.TankShotDamage, Foe.Health, 0.001f);
        }

        [Test]
        public void Shot_LandingOutsideTheBlast_HurtsNobody()
        {
            // Arrange
            GrabTheTank();
            Foe.Position = new Vector2(0f, -15f);
            float before = Foe.Health;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Foe.Position + new Vector2(Config.TankShotBlastRadius + Config.MonsterRadius + 1f, 0f) });
            RunSeconds(2f);

            // Assert
            Assert.AreEqual(before, Foe.Health);
        }

        [Test]
        public void Shot_LandingAtTheShootersOwnFeet_DoesNotHurtTheShooter()
        {
            // Arrange
            GrabTheTank();
            float before = Me.Health;

            // Act
            TickOnce(new MonsterInput { Action = true, Aim = Me.Position + new Vector2(0.5f, 0f) });
            RunSeconds(2f);

            // Assert
            Assert.AreEqual(before, Me.Health);
        }

        [Test]
        public void FifthShot_BreaksTheTankInHand_AndHurtsNoHolder()
        {
            // Arrange
            GrabTheTank();
            float before = Me.Health;
            var far = new Vector2(0f, -20f);

            // Act
            for (int shot = 0; shot < Config.TankShots; shot++)
            {
                TickOnce(new MonsterInput { Action = true, Aim = far });
                RunSeconds(Config.TankShotIntervalSeconds + Step);
            }

            RunSeconds(2f);

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
            Assert.AreEqual(0, Me.TankShots);
            Assert.AreEqual(Config.TankShots, Sim.Events.Count(e => e.Kind == SimEventKind.ShotFired));
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.TankBroken && e.Building == 0));
            Assert.AreEqual(before, Me.Health);
        }

        [Test]
        public void Drop_WhileHolding_BreaksTheTankWhereTheMonsterStands()
        {
            // Arrange
            GrabTheTank();

            // Act
            TickOnce(new MonsterInput { CancelGrab = true });

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
            SimEvent broken = Sim.Events.Single(e => e.Kind == SimEventKind.TankBroken);
            Assert.AreEqual(Me.Position, broken.A);
        }

        [Test]
        public void Hit_WhileHolding_KnocksTheTankLooseAndBreaksIt()
        {
            // Arrange
            GrabTheTank();

            // Act: the opponent slaps the monster with the tank.
            Foe.Position = Me.Position + new Vector2(2f, 0f);
            TickOnce(default, new MonsterInput { Slap = true, Aim = Me.Position });

            // Assert
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
            Assert.IsTrue(Sim.Events.Any(e => e.Kind == SimEventKind.TankBroken));
        }

        [Test]
        public void Walking_WithATankInHand_IsSlowedByTheTanksCarryFactor()
        {
            // Arrange
            GrabTheTank();

            // Act
            RunSeconds(1f, new MonsterInput { Move = Vector2.left, Aim = Me.Position + Vector2.left * 10f });

            // Assert
            Assert.AreEqual(Config.MoveSpeed * Config.TankCarrySpeedMultiplier, Me.Velocity.magnitude, 0.05f);
        }

        [Test]
        public void NewMatch_LeavesNoTankInHand()
        {
            // Arrange: a game that has finished, whose next round begins.
            GrabTheTank();
            Foe.Health = 0f;
            RunSeconds(Step * 2f);

            // Act
            bool began = Sim.BeginMatch();

            // Assert
            Assert.IsTrue(began);
            Assert.AreEqual(MonsterState.NoTank, Me.HeldTank);
            Assert.AreEqual(0, Me.TankShots);
        }

        [Test]
        public void MonsterSnapshot_CarriesTheTankInHandAndItsShells()
        {
            // Arrange
            GrabTheTank();

            // Act
            MonsterSnapshot snapshot = MonsterSnapshot.From(Me);

            // Assert
            Assert.AreEqual(0, snapshot.HeldTank);
            Assert.AreEqual(Config.TankShots, snapshot.Shots);
            Assert.AreEqual(MonsterState.NoTank, snapshot.GrabTank);
        }

        [Test]
        public void Sanitize_TankInHandThatCannotBe_IsRefused()
        {
            // Arrange
            var snapshot = new Snapshot { Count = 2, Phase = (byte)MatchPhase.Fighting, Winner = MatchRules.Undecided };
            MonsterSnapshot monster = snapshot.Monster0;
            monster.Held = MonsterState.NoBuilding;
            monster.Grabbing = MonsterState.NoBuilding;
            monster.HeldTank = GameSimulation.MaxTanks;
            snapshot.Monster0 = monster;
            MonsterSnapshot other = snapshot.Monster1;
            other.Held = MonsterState.NoBuilding;
            other.Grabbing = MonsterState.NoBuilding;
            other.HeldTank = MonsterState.NoTank;
            other.GrabTank = MonsterState.NoTank;
            snapshot.Monster1 = other;

            // Act & Assert
            Assert.IsFalse(NetProtocol.TrySanitize(ref snapshot, 10, 196f));
            monster.HeldTank = 3;
            monster.GrabTank = MonsterState.NoTank;
            snapshot.Monster0 = monster;
            Assert.IsTrue(NetProtocol.TrySanitize(ref snapshot, 10, 196f));
        }

        [Test]
        public void TankSnapshot_Hidden_ComesThroughWithItsAlertState()
        {
            // Arrange
            var state = new TankState { Position = Vector3.one, Alert = 4, Hidden = true };

            // Act
            TankState back = TankSnapshot.From(in state).ToState();

            // Assert
            Assert.IsTrue(back.Hidden);
            Assert.AreEqual(4, back.Alert);
        }
    }
}
