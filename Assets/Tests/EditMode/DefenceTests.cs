using System.Linq;
using NUnit.Framework;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Defence force rules that need no scene (story-023-defence-force.md).</summary>
    public sealed class DefenceTests : SimulationTestBase
    {
        const float ViewAngle = 110f;
        const float ViewRange = 75f;

        [Test]
        public void AlertRules_AllowOnlyTheListedTransitions()
        {
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Patrol, AlertState.Suspicious));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Suspicious, AlertState.Alert));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Suspicious, AlertState.Patrol));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Alert, AlertState.Search));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Search, AlertState.Alert));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Search, AlertState.Patrol));
            Assert.IsTrue(AlertRules.CanTransition(AlertState.Disabled, AlertState.Patrol));

            Assert.IsFalse(AlertRules.CanTransition(AlertState.Patrol, AlertState.Alert), "A tank must be suspicious before it is alert");
            Assert.IsFalse(AlertRules.CanTransition(AlertState.Alert, AlertState.Patrol), "An alert tank must search before it gives up");
            Assert.IsFalse(AlertRules.CanTransition(AlertState.Alert, AlertState.Suspicious));
            Assert.IsFalse(AlertRules.CanTransition(AlertState.Disabled, AlertState.Alert));
        }

        [Test]
        public void AlertRules_EveryStateCanBeKnockedOut_ExceptOneAlreadyOut()
        {
            foreach (AlertState state in new[] { AlertState.Patrol, AlertState.Suspicious, AlertState.Alert, AlertState.Search })
            {
                Assert.IsTrue(AlertRules.CanTransition(state, AlertState.Disabled), state.ToString());
            }

            Assert.IsFalse(AlertRules.CanTransition(AlertState.Disabled, AlertState.Disabled));
        }

        [Test]
        public void ViewCone_SeesAhead_ButNotBehindOrBeyondRange()
        {
            Vector2 eye = Vector2.zero;
            Vector2 forward = Vector2.up;
            Assert.IsTrue(PerceptionMath.InViewCone(eye, forward, new Vector2(0f, 40f), ViewAngle, ViewRange), "straight ahead");
            Assert.IsTrue(PerceptionMath.InViewCone(eye, forward, new Vector2(30f, 30f), ViewAngle, ViewRange), "45 degrees to the side");
            Assert.IsFalse(PerceptionMath.InViewCone(eye, forward, new Vector2(40f, 20f), ViewAngle, ViewRange), "63 degrees to the side");
            Assert.IsFalse(PerceptionMath.InViewCone(eye, forward, new Vector2(0f, -10f), ViewAngle, ViewRange), "behind");
            Assert.IsFalse(PerceptionMath.InViewCone(eye, forward, new Vector2(0f, ViewRange + 1f), ViewAngle, ViewRange), "too far");
        }

        [Test]
        public void SightGain_IsFasterUpClose()
        {
            float near = PerceptionMath.SightGain(5f, ViewRange, 2.6f, 0.7f);
            float far = PerceptionMath.SightGain(70f, ViewRange, 2.6f, 0.7f);
            Assert.Greater(near, far);
            Assert.AreEqual(2.6f, PerceptionMath.SightGain(0f, ViewRange, 2.6f, 0.7f), 0.0001f);
            Assert.AreEqual(0.7f, PerceptionMath.SightGain(ViewRange * 2f, ViewRange, 2.6f, 0.7f), 0.0001f);
        }

        [Test]
        public void Awareness_RisesWhileSeen_DecaysOtherwise_AndStaysInRange()
        {
            float awareness = 0f;
            for (int i = 0; i < 10; i++)
            {
                awareness = PerceptionMath.StepAwareness(awareness, true, 1f, 0.35f, 0.15f);
            }

            Assert.AreEqual(1f, awareness, "one and a half seconds at one per second fills it, and it stops at 1");
            awareness = PerceptionMath.StepAwareness(awareness, false, 1f, 0.35f, 1f);
            Assert.AreEqual(0.65f, awareness, 0.0001f);
            awareness = PerceptionMath.StepAwareness(awareness, false, 1f, 0.35f, 10f);
            Assert.AreEqual(0f, awareness);
        }

        [Test]
        public void Hearing_ReachesOnlyAsFarAsTheNoiseCarries()
        {
            Assert.IsTrue(PerceptionMath.CanHear(Vector2.zero, new Vector2(30f, 40f), 50f));
            Assert.IsFalse(PerceptionMath.CanHear(Vector2.zero, new Vector2(30f, 41f), 50f));
        }

        [Test]
        public void SquadSlots_SurroundTheTargetAtEachRolesAngleAndDistance()
        {
            // Arrange
            DefenceConfig config = ScriptableObject.CreateInstance<DefenceConfig>();
            Vector2 target = new Vector2(10f, -5f);
            Vector2 front = Vector2.right;

            // Act
            Vector2[] slots = config.Roles.Select(role => SquadTactics.SlotPosition(target, front, in role)).ToArray();

            // Assert
            for (int i = 0; i < slots.Length; i++)
            {
                Assert.AreEqual(config.Roles[i].Radius, (slots[i] - target).magnitude, 0.001f, config.Roles[i].Name);
                Assert.AreEqual(Mathf.Abs(config.Roles[i].AngleDegrees), Vector2.Angle(front, slots[i] - target), 0.01f, config.Roles[i].Name);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                for (int j = i + 1; j < slots.Length; j++)
                {
                    Assert.Greater((slots[i] - slots[j]).magnitude, 20f, "Slots must be spread around the target");
                }
            }

            Assert.IsTrue(config.Roles.Any(role => !role.Fires), "One job only watches");
            Object.DestroyImmediate(config);
        }

        [Test]
        public void SquadAssign_GivesEachMemberItsOwnSlot_NearestFirst()
        {
            // Arrange: three tanks, three slots; the second tank is closest to the first slot.
            Vector2[] members = { new Vector2(50f, 0f), new Vector2(1f, 1f), new Vector2(-40f, 5f) };
            Vector2[] slots = { new Vector2(0f, 0f), new Vector2(45f, 0f), new Vector2(-45f, 0f) };
            int[] assignment = new int[3];

            // Act
            SquadTactics.Assign(members, 3, slots, 3, assignment);

            // Assert
            CollectionAssert.AreEqual(new[] { 1, 0, 2 }, assignment);
        }

        [Test]
        public void SquadAssign_LeavesExtraMembersWithoutASlot()
        {
            Vector2[] members = { new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(20f, 0f) };
            Vector2[] slots = { new Vector2(19f, 0f) };
            int[] assignment = new int[3];
            SquadTactics.Assign(members, 3, slots, 1, assignment);
            CollectionAssert.AreEqual(new[] { -1, -1, 0 }, assignment);
        }

        [Test]
        public void ImpactNoise_CarriesFurtherForBiggerBuildings()
        {
            DefenceConfig config = ScriptableObject.CreateInstance<DefenceConfig>();
            Assert.Less(config.ImpactNoise(BuildingSize.Small), config.ImpactNoise(BuildingSize.Medium));
            Assert.Less(config.ImpactNoise(BuildingSize.Medium), config.ImpactNoise(BuildingSize.Large));
            Object.DestroyImmediate(config);
        }

        [Test]
        public void HazardHit_HurtsWithoutStunningOrDisarming()
        {
            // Arrange
            MonsterState monster = Sim.Monsters[0];
            GiveBuilding(monster, BuildingSize.Small);
            Vector2 before = monster.Position;

            // Act
            bool applied = Sim.ApplyHazardHit(0, 1.5f, before + Vector2.up);
            TickOnce();

            // Assert
            Assert.IsTrue(applied);
            Assert.AreEqual(Config.MaxHealth - 1.5f, monster.Health, 0.0001f);
            Assert.AreEqual(MonsterAction.Free, monster.Action, "A shell must not stun");
            Assert.IsTrue(monster.IsHolding, "A shell must not make the monster drop its building");
            Assert.AreEqual(before, monster.Position, "A shell must not push the monster");
            SimEvent hit = Sim.Events.Single(e => e.Kind == SimEventKind.HazardHit);
            Assert.AreEqual(0, hit.Monster);
            Assert.AreEqual(-1, hit.Other);
            Assert.AreEqual(monster.Health, hit.Value2, 0.0001f);
        }

        [Test]
        public void HazardHit_CanEndTheMatch()
        {
            Sim.Monsters[1].Health = 1f;
            Assert.IsTrue(Sim.ApplyHazardHit(1, 5f, Vector2.zero));
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.AreEqual(0, Sim.Winner);
        }

        [Test]
        public void HazardHit_IsIgnoredOutsideAFight_AndForBadInput()
        {
            Assert.IsFalse(Sim.ApplyHazardHit(2, 5f, Vector2.zero), "no such monster");
            Assert.IsFalse(Sim.ApplyHazardHit(-1, 5f, Vector2.zero), "no such monster");
            Assert.IsFalse(Sim.ApplyHazardHit(0, 0f, Vector2.zero), "no damage");
            Sim.Monsters[1].Health = 0f;
            TickOnce();
            Assert.AreEqual(MatchPhase.Finished, Sim.Phase);
            Assert.IsFalse(Sim.ApplyHazardHit(0, 5f, Vector2.zero), "the match is over");
            Assert.AreEqual(Config.MaxHealth, Sim.Monsters[0].Health);
        }
    }
}
