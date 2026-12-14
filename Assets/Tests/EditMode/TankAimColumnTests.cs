using NUnit.Framework;
using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 096: the view looks down on the monster from above its head, so even at its lowest the crosshair passes
    /// over a tank within reach. It counts as on the tank when it passes through the air above it.
    /// </summary>
    public sealed class TankAimColumnTests
    {
        const float PivotHeight = 9.5f;
        const float LowestPitch = 38f;
        const float ColumnHeight = 10f;
        static readonly Vector3 TankSize = new Vector3(3.6f, 2.2f, 5f);

        GameObject _tank;

        [TearDown]
        public void TearDown()
        {
            if (_tank != null)
            {
                Object.DestroyImmediate(_tank);
            }
        }

        BoxCollider TankAt(Vector3 position)
        {
            _tank = new GameObject("Tank");
            _tank.transform.position = position;
            var body = _tank.AddComponent<BoxCollider>();
            body.size = TankSize;
            body.center = new Vector3(0f, TankSize.y * 0.5f, 0f);
            return body;
        }

        /// <summary>The crosshair's ray at the view's lowest, from above the monster at the origin, looking along +Z.</summary>
        static Vector3 LookingDown => Quaternion.Euler(LowestPitch, 0f, 0f) * Vector3.forward;

        [Test]
        public void Ray_OverATankWithinReach_IsOnIt()
        {
            // Arrange: 6 m ahead the ray is still nearly 5 m up, over the tank's roof.
            BoxCollider tank = TankAt(new Vector3(0f, 0f, 6f));
            var origin = new Vector3(0f, PivotHeight, 0f);

            // Act
            bool on = LocalPlayerInput.ThroughTankColumn(tank, origin, LookingDown, ColumnHeight, out float enter, out float leave);

            // Assert
            Assert.IsTrue(on);
            Vector3 middle = origin + (LookingDown * ((enter + leave) * 0.5f));
            Assert.Less(Mathf.Abs(middle.z - 6f), TankSize.z * 0.5f, "the middle of the way through is over the tank");
            Assert.Greater(middle.y, TankSize.y, "and above its roof");
        }

        [Test]
        public void Ray_BesideATank_IsNotOnIt()
        {
            // Arrange: the tank a few metres to the side of the line the ray looks along.
            BoxCollider tank = TankAt(new Vector3(TankSize.x + 1f, 0f, 6f));

            // Act
            bool on = LocalPlayerInput.ThroughTankColumn(tank, new Vector3(0f, PivotHeight, 0f), LookingDown, ColumnHeight, out _, out _);

            // Assert
            Assert.IsFalse(on);
        }

        [Test]
        public void Ray_AboveTheColumn_IsNotOnIt()
        {
            // Arrange: looking level from the pivot, higher than the column reaches.
            BoxCollider tank = TankAt(new Vector3(0f, 0f, 6f));

            // Act
            bool on = LocalPlayerInput.ThroughTankColumn(tank, new Vector3(0f, ColumnHeight + 1f, 0f), Vector3.forward, ColumnHeight, out _, out _);

            // Assert
            Assert.IsFalse(on);
        }
    }
}
