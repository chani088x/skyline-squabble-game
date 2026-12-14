using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Jump rules (production/epics/skyline-squabble/story-022-jump-zoom-lockon.md).</summary>
    public sealed class JumpTests : SimulationTestBase
    {
        const float ApexTolerance = 0.12f;

        float FullApex => Config.JumpSpeed * Config.JumpSpeed / (2f * Config.JumpGravity);

        /// <summary>Jumps and returns the highest point reached before touching down.</summary>
        float JumpAndMeasure(MonsterState monster, bool hold)
        {
            float apex = 0f;
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true, Aim = monster.Position + monster.Facing });
            var later = new MonsterInput { JumpHeld = hold, Aim = monster.Position + monster.Facing };
            for (int i = 0; i < 200 && monster.IsAirborne; i++)
            {
                apex = Mathf.Max(apex, monster.Height);
                TickOnce(later);
            }

            return apex;
        }

        [Test]
        public void Jump_HeldButton_ReachesFullHeightAndLands()
        {
            // Arrange
            MonsterState monster = Sim.Monsters[0];

            // Act
            float apex = JumpAndMeasure(monster, true);

            // Assert
            Assert.That(apex, Is.InRange(FullApex * (1f - ApexTolerance), FullApex * 1.01f));
            Assert.AreEqual(0f, monster.Height);
            Assert.IsFalse(monster.IsAirborne);
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.Jumped));
            Assert.AreEqual(1, Sim.Events.Count(e => e.Kind == SimEventKind.Landed));
        }

        [Test]
        public void Jump_TappedButton_IsLowerThanHeld()
        {
            float tapped = JumpAndMeasure(Sim.Monsters[0], false);
            float held = JumpAndMeasure(Sim.Monsters[0], true);
            Assert.Greater(tapped, 0.2f);
            Assert.Less(tapped, held * 0.6f);
        }

        [Test]
        public void AirJump_WorksOnce_AndGoesHigherThanOneJump()
        {
            // Arrange: rise to about the top of the first jump.
            MonsterState monster = Sim.Monsters[0];
            var held = new MonsterInput { JumpHeld = true, Aim = monster.Position + monster.Facing };
            var press = new MonsterInput { Jump = true, JumpHeld = true, Aim = held.Aim };
            TickOnce(press);
            while (monster.VerticalSpeed > 1f)
            {
                TickOnce(held);
            }

            // Act: jump again, then try a third time.
            float before = monster.Height;
            TickOnce(press);
            float apex = monster.Height;
            TickOnce(press);
            while (monster.VerticalSpeed > 0f)
            {
                TickOnce(held);
                apex = Mathf.Max(apex, monster.Height);
            }

            // Assert
            Assert.Greater(apex, before + 2f, "The second jump must add height");
            Assert.Greater(apex, FullApex * 1.4f);
            Assert.AreEqual(2, Sim.Events.Count(e => e.Kind == SimEventKind.Jumped), "Only one extra jump is allowed in the air");
            Assert.AreEqual(1f, Sim.Events.Last(e => e.Kind == SimEventKind.Jumped).Value, "The second jump is reported as an air jump");
        }

        [Test]
        public void Landing_RestoresTheAirJump()
        {
            MonsterState monster = Sim.Monsters[0];
            monster.AirJumpsUsed = Config.MaxAirJumps;
            monster.Height = 0.2f;
            RunSeconds(0.5f);
            Assert.AreEqual(0, monster.AirJumpsUsed);
        }

        [Test]
        public void Jump_WhileGrabbing_IsRefused()
        {
            // Arrange
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Large);
            PlaceBeside(monster, building);
            TickOnce(new MonsterInput { Action = true, ActionHeld = true, Aim = building.Position });
            Assert.AreEqual(MonsterAction.Grabbing, monster.Action);

            // Act: jump while still holding the button through the pull (story 096).
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true, ActionHeld = true, Aim = building.Position });

            // Assert
            Assert.IsFalse(monster.IsAirborne);
            Assert.AreEqual(MonsterAction.Grabbing, monster.Action);
        }

        [Test]
        public void Jump_WhileStunned_IsRefused()
        {
            // Arrange: a slap stuns the enemy for longer than a press is remembered.
            Config.SlapStunSeconds = Config.JumpBufferSeconds + 0.2f;
            MonsterState attacker = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            attacker.Position = Vector2.zero;
            enemy.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.AreEqual(MonsterAction.Stunned, enemy.Action);
            Sim.ClearEvents();

            // Act
            var press = new MonsterInput { Jump = true, JumpHeld = true, Aim = attacker.Position };
            TickOnce(default, press);
            RunSeconds(Config.JumpBufferSeconds + 0.05f);

            // Assert
            Assert.IsFalse(enemy.IsAirborne);
            Assert.AreEqual(0, Sim.Events.Count(e => e.Kind == SimEventKind.Jumped));
        }

        [Test]
        public void Grab_WhileAirborne_IsRefused()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings.First(b => b.Size == BuildingSize.Small);
            PlaceBeside(monster, building);
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true, Aim = building.Position });
            TickOnce(new MonsterInput { Action = true, JumpHeld = true, Aim = building.Position });
            Assert.IsTrue(monster.IsAirborne);
            Assert.AreEqual(MonsterAction.Free, monster.Action);
            Assert.AreEqual(MonsterState.NoBuilding, monster.GrabTarget);
        }

        [Test]
        public void Jump_PressedJustBeforeLanding_HappensOnLanding()
        {
            // Arrange: about to touch down with no air jump left.
            MonsterState monster = Sim.Monsters[0];
            monster.Height = 0.1f;
            monster.VerticalSpeed = -5f;
            monster.AirJumpsUsed = Config.MaxAirJumps;

            // Act: the press comes one tick before the feet touch.
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true, Aim = monster.Position + Vector2.up });
            Assert.AreEqual(0f, monster.Height, "The monster lands on this tick");
            TickOnce(new MonsterInput { JumpHeld = true, Aim = monster.Position + Vector2.up });

            // Assert
            Assert.Greater(monster.VerticalSpeed, 0f, "The remembered press jumps from the ground");
            Assert.AreEqual(0f, Sim.Events.Last(e => e.Kind == SimEventKind.Jumped).Value, "It is a ground jump");
        }

        [Test]
        public void Jump_CarryingALargeBuilding_IsLower()
        {
            MonsterState monster = Sim.Monsters[0];
            float free = JumpAndMeasure(monster, true);
            GiveBuilding(monster, BuildingSize.Large);
            float carrying = JumpAndMeasure(monster, true);
            Assert.Less(carrying, free * 0.5f);
            Assert.Less(carrying, Config.BlastDodgeHeight, "A monster carrying the heaviest building cannot jump over a blast");
        }

        [Test]
        public void Dash_InTheAir_StillWorks()
        {
            MonsterState monster = Sim.Monsters[0];
            TickOnce(new MonsterInput { Jump = true, JumpHeld = true, Aim = monster.Position + Vector2.up });
            TickOnce(new MonsterInput { Dash = true, Move = Vector2.right, JumpHeld = true, Aim = monster.Position + Vector2.up });
            Assert.IsTrue(monster.IsDashing);
            Assert.IsTrue(monster.IsAirborne);
        }

        [Test]
        public void Blast_MissesAMonsterHighInTheAir()
        {
            // Arrange: the enemy is inside the blast but not under the building.
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Medium);
            BuildingSpec spec = Config.SpecOf(BuildingSize.Medium);
            thrower.Position = Vector2.zero;
            Vector2 stand = new Vector2(spec.BlastRadius * 0.9f, 0f);
            enemy.Position = stand;
            TickOnce(new MonsterInput { Action = true, Aim = Vector2.zero });

            // Act: hold the enemy above the dodge height until the building lands.
            while (Sim.Throws.Count > 0)
            {
                enemy.Position = stand;
                enemy.Height = Config.BlastDodgeHeight + 1f;
                enemy.VerticalSpeed = 0f;
                TickOnce();
            }

            // Assert
            Assert.AreEqual(Config.MaxHealth, enemy.Health);
        }

        [Test]
        public void DirectHit_StillHurtsAMonsterInTheAir()
        {
            MonsterState thrower = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            GiveBuilding(thrower, BuildingSize.Small);
            thrower.Position = Vector2.zero;
            Vector2 stand = new Vector2(10f, 0f);
            enemy.Position = stand;
            TickOnce(new MonsterInput { Action = true, Aim = stand });
            while (Sim.Throws.Count > 0)
            {
                enemy.Position = stand;
                enemy.Height = Config.BlastDodgeHeight + 1f;
                enemy.VerticalSpeed = 0f;
                TickOnce();
            }

            Assert.Less(enemy.Health, Config.MaxHealth);
        }

        [Test]
        public void Slap_MissesAnEnemyHighInTheAir()
        {
            MonsterState attacker = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            attacker.Position = Vector2.zero;
            enemy.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            enemy.Height = Config.SlapReachHeight + 1f;
            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.AreEqual(Config.MaxHealth, enemy.Health);
        }

        [Test]
        public void Hit_InTheAir_StopsTheRise()
        {
            MonsterState attacker = Sim.Monsters[0];
            MonsterState enemy = Sim.Monsters[1];
            attacker.Position = Vector2.zero;
            enemy.Position = new Vector2(Config.SlapRange - 0.5f, 0f);
            enemy.Height = 1f;
            enemy.VerticalSpeed = 20f;
            TickOnce(new MonsterInput { Slap = true, Aim = enemy.Position });
            Assert.Less(enemy.Health, Config.MaxHealth);
            Assert.LessOrEqual(enemy.VerticalSpeed, 0f);
        }

        [Test]
        public void MatchEnd_BringsAnAirborneMonsterDown()
        {
            MonsterState winner = Sim.Monsters[0];
            winner.Height = 5f;
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            RunSeconds(1f);
            Assert.AreEqual(0f, winner.Height);
        }

        [Test]
        public void Rematch_StartsOnTheGround()
        {
            Sim.Monsters[0].Height = 4f;
            Sim.Monsters[0].VerticalSpeed = 9f;
            Sim.Monsters[0].AirJumpsUsed = 1;
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Assert.IsTrue(Sim.BeginMatch());
            Assert.AreEqual(0f, Sim.Monsters[0].Height);
            Assert.AreEqual(0f, Sim.Monsters[0].VerticalSpeed);
            Assert.AreEqual(0, Sim.Monsters[0].AirJumpsUsed);
        }

        [Test]
        public void Snapshot_CarriesHeight_AndBlendsIt()
        {
            MonsterState monster = Sim.Monsters[0];
            monster.Height = 4f;
            MonsterSnapshot high = MonsterSnapshot.From(monster);
            monster.Height = 0f;
            MonsterSnapshot low = MonsterSnapshot.From(monster);
            Assert.AreEqual(4f, high.Height);
            Assert.AreEqual(2f, MonsterSnapshot.Lerp(in low, in high, 0.5f).Height, 0.0001f);
        }

        [Test]
        public void AiDodge_JumpsBeforeTheBuildingLands_WhenTheProfileAlwaysJumps()
        {
            // Arrange
            AiProfile profile = Config.Ai;
            profile.DodgeChance = 1f;
            profile.DodgeDashChance = 0f;
            profile.DodgeJumpChance = 1f;
            profile.ReactionSeconds = 0f;
            var brain = new AiBrain(profile, 1, 77);
            MonsterState player = Sim.Monsters[0];
            MonsterState ai = Sim.Monsters[1];
            GiveBuilding(player, BuildingSize.Large);
            player.Position = Vector2.zero;
            ai.Position = new Vector2(12f, 0f);
            TickOnce(new MonsterInput { Action = true, Aim = ai.Position });

            // Act
            bool jumped = false;
            float highest = 0f;
            MonsterInput idle = default;
            while (Sim.Throws.Count > 0)
            {
                MonsterInput decision = brain.Decide(Sim, Step);
                jumped |= decision.Jump;
                Sim.Tick(Step, in idle, in decision);
                highest = Mathf.Max(highest, ai.Height);
            }

            // Assert
            Assert.IsTrue(jumped, "The AI must press jump");
            Assert.Greater(highest, Config.BlastDodgeHeight, "The AI must get above the blast");
        }

        [Test]
        public void AiDodge_NeverJumps_WhenTheProfileForbidsIt()
        {
            AiProfile profile = Config.Ai;
            profile.DodgeChance = 1f;
            profile.DodgeJumpChance = 0f;
            profile.ReactionSeconds = 0f;
            var brain = new AiBrain(profile, 1, 77);
            MonsterState player = Sim.Monsters[0];
            MonsterState ai = Sim.Monsters[1];
            GiveBuilding(player, BuildingSize.Large);
            player.Position = Vector2.zero;
            ai.Position = new Vector2(12f, 0f);
            TickOnce(new MonsterInput { Action = true, Aim = ai.Position });

            bool jumped = false;
            MonsterInput idle = default;
            while (Sim.Throws.Count > 0)
            {
                MonsterInput decision = brain.Decide(Sim, Step);
                jumped |= decision.Jump;
                Sim.Tick(Step, in idle, in decision);
            }

            Assert.IsFalse(jumped);
        }

        [Test]
        public void Difficulty_LowerLevelsJumpLessOften()
        {
            Assert.Less(Config.AiFor(0).DodgeJumpChance, Config.AiFor(1).DodgeJumpChance);
            Assert.Less(Config.AiFor(1).DodgeJumpChance, Config.AiFor(2).DodgeJumpChance);
        }
    }
}
