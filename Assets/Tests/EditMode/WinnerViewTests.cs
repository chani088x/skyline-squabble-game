using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 048: the player can drag the winner view round the winner and up, to see a building held
    /// overhead above the result plates. The view turns the way it turns in play, stops swaying once
    /// turned, keeps within its limits, and starts afresh for the next winner.
    /// </summary>
    public sealed class WinnerViewTests
    {
        // Far from anything another test may have left in the scene, so nothing blocks the view.
        static readonly Vector3 Winner = new Vector3(10000f, 0f, 10000f);
        const float Frame = 0.1f;
        const int SettleFrames = 12;
        const float Instant = 0.0001f;

        readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void DestroyMade()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        GameCamera MakeCamera()
        {
            var rig = new GameObject("Winner view rig");
            _made.Add(rig);
            var sky = new GameObject("Sky");
            _made.Add(sky);
            GameCamera camera = rig.AddComponent<GameCamera>();
            camera.View = rig.AddComponent<Camera>();
            camera.Sky = sky.transform;
            return camera;
        }

        /// <summary>Shows the winner long enough for the blend from the last shot to finish.</summary>
        static void Settle(GameCamera camera)
        {
            for (int i = 0; i < SettleFrames; i++)
            {
                camera.ShowOutro(Winner, Vector2.zero, 0f, Frame);
            }
        }

        static float Heading(GameCamera camera)
        {
            Vector3 forward = camera.transform.forward;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        static float Elevation(GameCamera camera)
        {
            return Mathf.Asin(Mathf.Clamp(camera.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        [Test]
        public void OrbitTurn_DragTheHeightOfTheScreen_TurnsByTheGivenDegrees()
        {
            // Act
            Vector2 turn = LocalPlayerInput.OrbitTurn(new Vector2(360f, 720f), 720f, 150f, false);

            // Assert
            Assert.That(turn.x, Is.EqualTo(75f).Within(0.001f));
            Assert.That(turn.y, Is.EqualTo(150f).Within(0.001f));
        }

        [Test]
        public void OrbitTurn_Inverted_FlipsOnlyUpAndDown()
        {
            // Act
            Vector2 turn = LocalPlayerInput.OrbitTurn(new Vector2(72f, 72f), 720f, 150f, true);

            // Assert
            Assert.That(turn.x, Is.EqualTo(15f).Within(0.001f));
            Assert.That(turn.y, Is.EqualTo(-15f).Within(0.001f));
        }

        [Test]
        public void OrbitTurn_NoScreen_IsNothing()
        {
            // Act
            Vector2 turn = LocalPlayerInput.OrbitTurn(new Vector2(72f, 72f), 0f, 150f, false);

            // Assert
            Assert.That(turn, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void OutroAim_LookUp_RaisesTheViewByThatMuch()
        {
            // Arrange: facing the winner a little downwards.
            Quaternion toWinner = Quaternion.LookRotation(new Vector3(0f, -0.2f, 1f));
            float before = Mathf.Asin((toWinner * Vector3.forward).y) * Mathf.Rad2Deg;

            // Act
            Quaternion aimed = GameCamera.OutroAim(toWinner, 15f);

            // Assert
            float after = Mathf.Asin((aimed * Vector3.forward).y) * Mathf.Rad2Deg;
            Assert.That(after - before, Is.EqualTo(15f).Within(0.01f));
            Assert.That(Mathf.Abs((aimed * Vector3.right).y), Is.LessThan(0.0001f), "the view does not roll");
        }

        [Test]
        public void ShowOutro_DragRight_TurnsTheViewRightByTheDrag()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);
            float before = Heading(camera);

            // Act
            camera.ShowOutro(Winner, new Vector2(30f, 0f), 0f, Instant);

            // Assert: the same way the mouse turns the view in play, and still at the winner.
            Assert.That(Mathf.DeltaAngle(before, Heading(camera)), Is.EqualTo(30f).Within(0.2f));
            Assert.IsTrue(camera.OutroTurnedByPlayer);
            Vector3 toWinner = (Winner + (Vector3.up * camera.OutroLookHeight)) - camera.transform.position;
            Assert.That(Vector3.Angle(camera.transform.forward, toWinner), Is.LessThan(0.2f));
        }

        [Test]
        public void ShowOutro_OnceTurned_StopsSwaying()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);
            camera.ShowOutro(Winner, new Vector2(5f, 0f), 0f, Instant);
            float turned = Heading(camera);

            // Act: a few seconds with no drag, over which the sway would have moved it.
            for (int i = 0; i < 30; i++)
            {
                camera.ShowOutro(Winner, Vector2.zero, 0f, Frame);
            }

            // Assert
            Assert.That(Mathf.DeltaAngle(turned, Heading(camera)), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void ShowOutro_NotTurned_StillSways()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);
            float before = Heading(camera);

            // Act: half a sway, from near one end to near the other.
            for (int i = 0; i < 45; i++)
            {
                camera.ShowOutro(Winner, Vector2.zero, 0f, Frame);
            }

            // Assert
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before, Heading(camera))), Is.GreaterThan(1f));
            Assert.IsFalse(camera.OutroTurnedByPlayer);
        }

        [Test]
        public void ShowOutro_DragUp_LooksUpAsFarAsTheLimit()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);
            float before = Elevation(camera);

            // Act: one small drag up, then one far beyond the limit.
            camera.ShowOutro(Winner, new Vector2(0f, 10f), 0f, Instant);
            float small = Elevation(camera);
            camera.ShowOutro(Winner, new Vector2(0f, 500f), 0f, Instant);

            // Assert
            Assert.That(small - before, Is.EqualTo(10f).Within(0.2f));
            Assert.That(camera.OutroLookUp, Is.EqualTo(camera.OutroMaxLookUp));
            Assert.That(Elevation(camera) - before, Is.EqualTo(camera.OutroMaxLookUp).Within(0.2f));
        }

        [Test]
        public void ShowOutro_DragDown_StopsAtTheLowerLimit()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);

            // Act
            camera.ShowOutro(Winner, new Vector2(0f, -500f), 0f, Instant);

            // Assert
            Assert.That(camera.OutroLookUp, Is.EqualTo(-camera.OutroMaxLookDown));
        }

        [Test]
        public void ShowOutro_ZoomOut_MovesTheViewFartherAway()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera);
            float before = camera.CurrentFollowDistance;

            // Act: three steps out, then time for the view to move back.
            camera.ShowOutro(Winner, Vector2.zero, -3f, Frame);
            Settle(camera);

            // Assert
            Assert.That(camera.CurrentFollowDistance / before, Is.EqualTo(1f + (3f * camera.ZoomStep)).Within(0.01f));
        }

        [Test]
        public void ShowOutro_NextWinner_StartsUnturned()
        {
            // Arrange: turned, looking up and zoomed out for one winner.
            GameCamera camera = MakeCamera();
            Settle(camera);
            camera.ShowOutro(Winner, new Vector2(40f, 12f), -2f, Frame);
            Settle(camera);
            float turnedDistance = camera.CurrentFollowDistance;

            // Act: play goes on, and the next round has a winner again.
            camera.ShowThirdPerson(Winner, 0f, 0f, false, false, Frame);
            Settle(camera);

            // Assert
            Assert.IsFalse(camera.OutroTurnedByPlayer);
            Assert.That(camera.OutroLookUp, Is.EqualTo(0f));
            Assert.That(camera.CurrentFollowDistance, Is.LessThan(turnedDistance));
        }
    }
}
