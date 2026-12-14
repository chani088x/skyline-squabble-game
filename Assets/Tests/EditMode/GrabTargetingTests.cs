using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Which buildings a monster could pull up from where it stands: the ones outlined for the player (story 036).</summary>
    public sealed class GrabTargetingTests
    {
        const float Reach = 4f;

        static readonly Vector2 Monster = Vector2.zero;

        GameConfig _config;
        BuildingPlacement[] _layout;
        float _half;

        [SetUp]
        public void CreateLayout()
        {
            _config = ScriptableObject.CreateInstance<GameConfig>();
            _half = _config.SpecOf(BuildingSize.Small).FootprintHalfSize;

            // Two within reach either side of the monster, one just past reach, one far away.
            _layout = new[]
            {
                new BuildingPlacement(-(_half + (Reach * 0.5f)), 0f, BuildingSize.Small),
                new BuildingPlacement(_half + (Reach * 0.5f), 0f, BuildingSize.Small),
                new BuildingPlacement(0f, _half + (Reach * 1.2f), BuildingSize.Small),
                new BuildingPlacement(200f, 200f, BuildingSize.Small)
            };
        }

        [TearDown]
        public void DestroyConfig()
        {
            Object.DestroyImmediate(_config);
        }

        [Test]
        public void FindAllInReach_ListsEveryStandingBuildingWithinReach()
        {
            // Arrange
            var found = new List<int>();

            // Act
            GrabTargeting.FindAllInReach(Monster, Reach, _layout, _config, _ => true, found);

            // Assert
            CollectionAssert.AreEqual(new[] { 0, 1 }, found);
        }

        [Test]
        public void FindAllInReach_LeavesOutABuildingThatIsNotStanding()
        {
            // Arrange
            var found = new List<int>();

            // Act
            GrabTargeting.FindAllInReach(Monster, Reach, _layout, _config, index => index != 0, found);

            // Assert
            CollectionAssert.AreEqual(new[] { 1 }, found);
        }

        [Test]
        public void FindAllInReach_NothingNear_EmptiesTheList()
        {
            // Arrange
            var found = new List<int> { 7 };

            // Act
            GrabTargeting.FindAllInReach(new Vector2(-300f, -300f), Reach, _layout, _config, _ => true, found);

            // Assert
            CollectionAssert.IsEmpty(found);
        }

        [Test]
        public void FindAllInReach_BuildingExactlyAtReach_IsIncluded()
        {
            // Arrange
            var layout = new[] { new BuildingPlacement(_half + Reach, 0f, BuildingSize.Small) };
            var found = new List<int>();

            // Act
            GrabTargeting.FindAllInReach(Monster, Reach, layout, _config, _ => true, found);

            // Assert
            CollectionAssert.AreEqual(new[] { 0 }, found);
        }

        [Test]
        public void Find_CrosshairOnABuildingOutOfReach_TakesNothing()
        {
            // Act: aim at the far building (story 096: only what the crosshair is on, and only in reach).
            int chosen = GrabTargeting.Find(Monster, _layout[3].Position, Reach, _config.GrabAimSlack, _layout, _config, _ => true);

            // Assert
            Assert.AreEqual(-1, chosen);
        }

        [Test]
        public void Find_CrosshairOnABuildingInReach_TakesIt()
        {
            // Act: aim at the right-hand building's wall facing the monster.
            var wall = new Vector2(_layout[1].Position.x - _half, 0.5f);
            int chosen = GrabTargeting.Find(Monster, wall, Reach, _config.GrabAimSlack, _layout, _config, _ => true);

            // Assert
            Assert.AreEqual(1, chosen);
        }

        [Test]
        public void Find_CrosshairOnTheGroundBesideABuilding_TakesNothing()
        {
            // Arrange: a metre short of the right-hand building's wall, still in reach of the monster.
            var ground = new Vector2(_layout[1].Position.x - _half - 1f, 0f);

            // Act
            int chosen = GrabTargeting.Find(Monster, ground, Reach, _config.GrabAimSlack, _layout, _config, _ => true);

            // Assert
            Assert.AreEqual(-1, chosen, "near a building is not on it (story 096)");
        }

        [Test]
        public void Find_WithAFingerOrAStick_TakesTheBuildingJustBeside()
        {
            // Arrange: the same metre short of the wall, aimed with the leeway a finger or stick gets.
            var ground = new Vector2(_layout[1].Position.x - _half - 1f, 0f);

            // Act
            int chosen = GrabTargeting.Find(Monster, ground, Reach, _config.GrabAimLeeway, _layout, _config, _ => true);

            // Assert
            Assert.AreEqual(1, chosen);
        }

        [Test]
        public void Find_CrosshairOnABuildingNoOneMayTake_TakesNothing()
        {
            // Act: the building is being pulled up by someone else (story 096).
            int chosen = GrabTargeting.Find(Monster, _layout[1].Position, Reach, _config.GrabAimSlack, _layout, _config, index => index != 1);

            // Assert
            Assert.AreEqual(-1, chosen);
        }
    }
}
