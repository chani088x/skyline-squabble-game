using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    public sealed class MovementTests : SimulationTestBase
    {
        [Test]
        public void Layout_HasTwentyTwoBuildings_AndIsPointSymmetric()
        {
            BuildingPlacement[] layout = Config.BuildLayout();
            Assert.AreEqual(22, layout.Length);
            for (int i = 0; i < layout.Length / 2; i++)
            {
                BuildingPlacement mirrored = layout[i + (layout.Length / 2)];
                Assert.AreEqual(-layout[i].Position, mirrored.Position);
                Assert.AreEqual(layout[i].Size, mirrored.Size);
            }
        }

        [Test]
        public void Monsters_StartAtOppositeSpawns()
        {
            Assert.AreEqual(Config.SpawnOf(0), Sim.Monsters[0].Position);
            Assert.AreEqual(Config.SpawnOf(1), Sim.Monsters[1].Position);
            Assert.AreEqual(-Sim.Monsters[0].Position, Sim.Monsters[1].Position);
        }

        [Test]
        public void Move_ReachesConfiguredSpeed()
        {
            Vector2 start = Sim.Monsters[0].Position;
            var input = new MonsterInput { Move = Vector2.right, Aim = start };
            RunSeconds(1f, input);
            float travelled = (Sim.Monsters[0].Position - start).x;
            Assert.That(travelled, Is.InRange(Config.MoveSpeed * 0.85f, Config.MoveSpeed * 1.02f));
        }

        [Test]
        public void Dash_MovesFasterThanWalking_AndRespectsCooldown()
        {
            MonsterState monster = Sim.Monsters[0];
            Vector2 start = monster.Position;
            TickOnce(new MonsterInput { Move = Vector2.right, Dash = true, Aim = start });
            Assert.IsTrue(monster.IsDashing);
            RunSeconds(Config.DashSeconds);
            Assert.IsFalse(monster.IsDashing);
            float dashed = (monster.Position - start).magnitude;
            Assert.Greater(dashed, Config.MoveSpeed * Config.DashSeconds * 2f);

            Sim.ClearEvents();
            TickOnce(new MonsterInput { Move = Vector2.right, Dash = true, Aim = start });
            Assert.IsFalse(monster.IsDashing, "Dash must be refused while cooling down");

            RunSeconds(Config.DashCooldownSeconds);
            TickOnce(new MonsterInput { Move = Vector2.right, Dash = true, Aim = start });
            Assert.IsTrue(monster.IsDashing, "Dash must work again after the cooldown");
        }

        [Test]
        public void Monster_CannotLeaveArena()
        {
            MonsterState monster = Sim.Monsters[0];
            monster.Position = new Vector2(Config.ArenaHalfSize - 3f, Config.ArenaHalfSize - 3f);
            RunSeconds(3f, new MonsterInput { Move = new Vector2(1f, 1f).normalized, Aim = monster.Position });
            float limit = Config.ArenaHalfSize - Config.MonsterRadius;
            Assert.LessOrEqual(monster.Position.x, limit + 0.001f);
            Assert.LessOrEqual(monster.Position.y, limit + 0.001f);
        }

        [Test]
        public void Monster_CannotPassThroughBuilding()
        {
            MonsterState monster = Sim.Monsters[0];
            BuildingState building = Sim.Buildings[0];
            float half = Config.SpecOf(building.Size).FootprintHalfSize;
            monster.Position = building.Position + new Vector2(half + Config.MonsterRadius + 2f, 0f);
            RunSeconds(1.5f, new MonsterInput { Move = Vector2.left, Aim = building.Position });
            Assert.GreaterOrEqual(monster.Position.x - building.Position.x, half + Config.MonsterRadius - 0.01f);
        }

        [Test]
        public void Monsters_CannotOverlap()
        {
            MonsterState first = Sim.Monsters[0];
            MonsterState second = Sim.Monsters[1];
            first.Position = new Vector2(-5f, 0f);
            second.Position = new Vector2(5f, 0f);
            RunSeconds(2f,
                new MonsterInput { Move = Vector2.right, Aim = second.Position },
                new MonsterInput { Move = Vector2.left, Aim = first.Position });
            Assert.GreaterOrEqual((first.Position - second.Position).magnitude, (Config.MonsterRadius * 2f) - 0.01f);
        }

        [Test]
        public void CollisionMath_PushesCentreOutOfSquare()
        {
            Vector2 pushed = CollisionMath.PushOutOfSquare(new Vector2(0.5f, 0f), 1f, Vector2.zero, 2f);
            Assert.AreEqual(3f, pushed.x, 0.001f);
            Assert.AreEqual(0f, pushed.y, 0.001f);
        }
    }
}
