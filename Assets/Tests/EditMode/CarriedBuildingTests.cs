using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 048: a winner holding a building dances with it, so the building rides on the body
    /// through the real dance clips; and a building coming down shakes the camera by its size and
    /// how far away it falls.
    /// </summary>
    public sealed class CarriedBuildingTests
    {
        // MonsterView's rest carry height, in the monster's own units.
        const float CarryHeight = 4.3f;
        const int Samples = 36;

        // The hop lifts the body 1.1 (monsters.py celebrate_hop); the spin turns it a full turn; the sway rolls it 14 degrees.
        const float HopHeight = 1.1f;
        const float SwayDegrees = 14f;

        // Camera to landing: 46.5 in the falling-shake scenario for a throw at 70% of the range; farther here, to leave room.
        const float TypicalLandingDistance = 60f;

        readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void DestroyCopies()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        Transform Rig(out GameObject rig)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(MonsterModels.PathOf("Mungchi"));
            Assert.IsNotNull(model, "Mungchi has been exported");
            rig = Object.Instantiate(model);
            _made.Add(rig);
            Transform body = rig.transform.Find("Body");
            Assert.IsNotNull(body, "the rig has a body");
            return body;
        }

        static Vector3 RestPoint(GameObject rig)
        {
            return rig.transform.position + (Vector3.up * (CarryHeight * rig.transform.localScale.y));
        }

        static float HeightRange(GameObject rig, Transform body, AnimationClip clip, float follow)
        {
            float low = float.MaxValue;
            float high = float.MinValue;
            for (int i = 0; i <= Samples; i++)
            {
                clip.SampleAnimation(rig, clip.length * i / Samples);
                MonsterView.CarryPoseOn(body, RestPoint(rig), rig.transform.rotation, follow, out Vector3 position, out _);
                low = Mathf.Min(low, position.y);
                high = Mathf.Max(high, position.y);
            }

            return high - low;
        }

        [Test]
        public void CarryPose_BodyAtRest_StaysAtTheRestPoint()
        {
            // Arrange: Unity brings the model in posed in a clip's first frame; put the body back at
            // rest, as MonsterModels does for the prefab.
            Transform body = Rig(out GameObject rig);
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            rig.transform.SetPositionAndRotation(new Vector3(3f, 0f, -7f), Quaternion.Euler(0f, 40f, 0f));
            rig.transform.localScale = Vector3.one * 1.6f;

            // Act
            MonsterView.CarryPoseOn(body, RestPoint(rig), rig.transform.rotation, 1f, out Vector3 position, out Quaternion rotation);

            // Assert
            Assert.That((position - RestPoint(rig)).magnitude, Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(rotation, rig.transform.rotation), Is.LessThan(0.1f));
        }

        [Test]
        public void CarryPose_CelebrateHop_RidesUpAndDownWithTheBody()
        {
            // Arrange
            Transform body = Rig(out GameObject rig);
            AnimationClip hop = MonsterModels.Clip("CelebrateHop");

            // Act
            float riding = HeightRange(rig, body, hop, 1f);
            float fixedAtRest = HeightRange(rig, body, hop, 0f);

            // Assert: the building goes up and down at least as far as the body hops; left at rest it would not move.
            Assert.That(riding, Is.GreaterThan(HopHeight), "the building hops with the body");
            Assert.That(fixedAtRest, Is.LessThan(0.001f), "with no follow the building stays where it was");
        }

        [Test]
        public void CarryPose_CelebrateHop_StaysOnTopOfTheBody()
        {
            // Arrange
            Transform body = Rig(out GameObject rig);
            AnimationClip hop = MonsterModels.Clip("CelebrateHop");

            // Act: at the top of the hop.
            hop.SampleAnimation(rig, hop.length * 0.25f);
            MonsterView.CarryPoseOn(body, RestPoint(rig), rig.transform.rotation, 1f, out Vector3 position, out _);

            // Assert: lifted by the hop and still straight above the monster.
            Assert.That(position.y - RestPoint(rig).y, Is.GreaterThan(HopHeight - 0.05f));
            Assert.That(new Vector2(position.x - RestPoint(rig).x, position.z - RestPoint(rig).z).magnitude, Is.LessThan(0.05f));
        }

        [Test]
        public void CarryPose_CelebrateSpin_TurnsWithTheBody()
        {
            // Arrange
            Transform body = Rig(out GameObject rig);
            AnimationClip spin = MonsterModels.Clip("CelebrateSpin");

            // Act: a quarter of the way round.
            spin.SampleAnimation(rig, spin.length * 0.25f);
            MonsterView.CarryPoseOn(body, RestPoint(rig), rig.transform.rotation, 1f, out _, out Quaternion rotation);

            // Assert
            Assert.That(Mathf.DeltaAngle(0f, rotation.eulerAngles.y), Is.EqualTo(90f).Within(1f));
        }

        [Test]
        public void CarryPose_CelebrateSway_TiltsWithTheBody()
        {
            // Arrange
            Transform body = Rig(out GameObject rig);
            AnimationClip sway = MonsterModels.Clip("CelebrateSway");

            // Act: at the far end of the sway.
            sway.SampleAnimation(rig, sway.length * 0.25f);
            MonsterView.CarryPoseOn(body, RestPoint(rig), rig.transform.rotation, 1f, out _, out Quaternion rotation);

            // Assert
            Assert.That(Vector3.Angle(rotation * Vector3.up, Vector3.up), Is.EqualTo(SwayDegrees).Within(1f));
        }

        [Test]
        public void CarryPose_HalfFollow_IsHalfway()
        {
            // Arrange
            Transform body = Rig(out GameObject rig);
            AnimationClip hop = MonsterModels.Clip("CelebrateHop");
            hop.SampleAnimation(rig, hop.length * 0.25f);
            Vector3 rest = RestPoint(rig);
            MonsterView.CarryPoseOn(body, rest, rig.transform.rotation, 1f, out Vector3 full, out _);

            // Act
            MonsterView.CarryPoseOn(body, rest, rig.transform.rotation, 0.5f, out Vector3 half, out _);

            // Assert
            Assert.That((half - Vector3.Lerp(rest, full, 0.5f)).magnitude, Is.LessThan(0.001f));
        }

        [Test]
        public void FallingBuildingShake_Close_IsTheSizesOwnAmount()
        {
            // Arrange
            float[] perSize = { 0.2f, 0.5f, 0.9f };

            // Act
            float shake = FeedbackDirector.FallingBuildingShake(perSize, 2, 10f, 45f, 150f);

            // Assert
            Assert.That(shake, Is.EqualTo(0.9f).Within(0.0001f));
        }

        [Test]
        public void FallingBuildingShake_Far_IsNothing()
        {
            // Arrange
            float[] perSize = { 0.2f, 0.5f, 0.9f };

            // Act
            float shake = FeedbackDirector.FallingBuildingShake(perSize, 2, 200f, 45f, 150f);

            // Assert
            Assert.That(shake, Is.EqualTo(0f));
        }

        [Test]
        public void FallingBuildingShake_HalfwayOut_IsHalf()
        {
            // Arrange
            float[] perSize = { 0.2f, 0.5f, 0.9f };

            // Act
            float shake = FeedbackDirector.FallingBuildingShake(perSize, 1, 97.5f, 45f, 150f);

            // Assert
            Assert.That(shake, Is.EqualTo(0.25f).Within(0.0001f));
        }

        [Test]
        public void FallingBuildingShake_SizeOutOfRange_UsesTheNearestSize()
        {
            // Arrange
            float[] perSize = { 0.2f, 0.5f, 0.9f };

            // Act
            float tooLarge = FeedbackDirector.FallingBuildingShake(perSize, 7, 0f, 45f, 150f);
            float none = FeedbackDirector.FallingBuildingShake(null, 1, 0f, 45f, 150f);

            // Assert
            Assert.That(tooLarge, Is.EqualTo(0.9f).Within(0.0001f));
            Assert.That(none, Is.EqualTo(0f));
        }

        [Test]
        public void FallingBuildingShake_ShippedValues_TurnTheCameraVisiblyAtThrowDistance()
        {
            // Arrange: the values a new director and camera start with, which the built scenes keep.
            var holder = new GameObject("Shake values");
            _made.Add(holder);
            FeedbackDirector feedback = holder.AddComponent<FeedbackDirector>();
            float fullDegrees = holder.AddComponent<GameCamera>().ShakeDegrees;

            // Act
            float smallLanding = GameCamera.ShakeAngleFor(FeedbackDirector.FallingBuildingShake(feedback.LandingShake, 0, TypicalLandingDistance, feedback.BuildingShakeNear, feedback.BuildingShakeFar), fullDegrees);
            float largeLanding = GameCamera.ShakeAngleFor(FeedbackDirector.FallingBuildingShake(feedback.LandingShake, 2, TypicalLandingDistance, feedback.BuildingShakeNear, feedback.BuildingShakeFar), fullDegrees);
            float droppedAtFeet = GameCamera.ShakeAngleFor(FeedbackDirector.FallingBuildingShake(feedback.CrumbleShake, 1, 30f, feedback.BuildingShakeNear, feedback.BuildingShakeFar), fullDegrees);

            // Assert: a degree turns the picture by about a dozen pixels at 720p; the old values gave 0.1 to 0.4.
            Assert.That(smallLanding, Is.GreaterThan(0.8f), "a small building landing");
            Assert.That(largeLanding, Is.GreaterThan(1.4f), "a large building landing");
            Assert.That(largeLanding, Is.GreaterThan(smallLanding), "bigger buildings shake harder");
            Assert.That(droppedAtFeet, Is.GreaterThan(0.6f), "a building dropped at the monster's feet");
        }
    }
}
