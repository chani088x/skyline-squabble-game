using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 124: the water gun's shoulder view comes in over the shoulder chosen in the settings, the gun of the
    /// monster the view follows is then drawn in its other hand, and a slider's fill is a pink pill with a line
    /// round it and a lighter top.
    /// </summary>
    public sealed class ShoulderSideTests
    {
        // Far from anything another test may have left in the scene, so nothing blocks the view.
        static readonly Vector3 Monster = new Vector3(30000f, 0f, 30000f);
        const float Frame = 0.1f;
        const float ShortFrame = 0.05f;
        const int SettleFrames = 40;
        const float Near = 0.05f;
        const int Mine = 0;
        const int Theirs = 1;
        const int Hammer = (int)GroundItemKind.Hammer;
        const int WaterGun = (int)GroundItemKind.WaterGun;

        // Points of the fill's round end, in half-heights from its middle.
        const float InTheLowerFace = -0.3f;
        const float InTheUpperFace = 0.5f;
        const float WellOutside = 0.9f;
        const int PointsRound = 16;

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
            var rig = new GameObject("Shoulder view rig");
            _made.Add(rig);
            var sky = new GameObject("Sky");
            _made.Add(sky);
            GameCamera camera = rig.AddComponent<GameCamera>();
            camera.View = rig.AddComponent<Camera>();
            camera.Sky = sky.transform;
            return camera;
        }

        /// <summary>
        /// One frame of the view behind a monster that looks toward +Z, so +X is the view's right. Returns where
        /// the view stands, from the monster.
        /// </summary>
        static Vector3 Show(GameCamera camera, bool gunInHand, float frame)
        {
            camera.ShowThirdPerson(Monster, 0f, 0f, false, false, frame, false, gunInHand);
            return camera.transform.position - Monster;
        }

        /// <summary>Shows the view long enough for it to come to rest.</summary>
        static Vector3 Settle(GameCamera camera, bool gunInHand)
        {
            Vector3 from = Vector3.zero;
            for (int i = 0; i < SettleFrames; i++)
            {
                from = Show(camera, gunInHand, Frame);
            }

            return from;
        }

        static float Brightness(Color colour)
        {
            return (colour.r + colour.g + colour.b) / 3f;
        }

        [TestCase(false, -1f, TestName = "ShoulderView_WithTheLeftShoulderChosen_StandsLeftOfTheMonster")]
        [TestCase(true, 1f, TestName = "ShoulderView_WithTheRightShoulderChosen_StandsRightOfTheMonster")]
        public void ShoulderView_WithTheGunInHand_StandsOnTheSideChosen(bool onRight, float side)
        {
            // Arrange
            GameCamera camera = MakeCamera();
            camera.AimOnRight = onRight;

            // Act
            Vector3 from = Settle(camera, true);

            // Assert
            Assert.That(from.x, Is.EqualTo(side * camera.AimSideOffset).Within(Near));
        }

        [Test]
        public void ShoulderView_OnTheRight_IsTheLeftOneMirrored()
        {
            // Arrange
            GameCamera left = MakeCamera();
            GameCamera right = MakeCamera();
            right.AimOnRight = true;

            // Act
            Vector3 fromLeft = Settle(left, true);
            Vector3 fromRight = Settle(right, true);

            // Assert: across the monster, and no higher, lower, nearer or farther.
            Assert.That(fromRight.x, Is.EqualTo(-fromLeft.x).Within(Near));
            Assert.That(fromRight.y, Is.EqualTo(fromLeft.y).Within(Near));
            Assert.That(fromRight.z, Is.EqualTo(fromLeft.z).Within(Near));
        }

        [Test]
        public void ShoulderSide_ChangedWithTheGunInHand_CrossesOverALittleAtATime()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            float reach = camera.AimSideOffset;
            Settle(camera, true);

            // Act
            camera.AimOnRight = true;
            float soon = Show(camera, true, ShortFrame).x;
            float settled = Settle(camera, true).x;

            // Assert
            Assert.That(soon, Is.GreaterThan(-reach + Near).And.LessThan(reach - Near), "one frame on, the view is part of the way across");
            Assert.That(settled, Is.EqualTo(reach).Within(Near));
        }

        [Test]
        public void ShoulderSide_ChangedEmptyHanded_ComesInOverTheNewShoulderOnly()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            Settle(camera, false);
            camera.AimOnRight = true;

            // Act: the gun is picked up, and the view moves in.
            float farthestLeft = float.PositiveInfinity;
            for (int i = 0; i < SettleFrames; i++)
            {
                farthestLeft = Mathf.Min(farthestLeft, Show(camera, true, ShortFrame).x);
            }

            // Assert: it never stood left of the monster on its way in, and it ends over the right shoulder.
            Assert.That(farthestLeft, Is.GreaterThan(-Near));
            Assert.That(Show(camera, true, ShortFrame).x, Is.EqualTo(camera.AimSideOffset).Within(Near));
        }

        [TestCase(WaterGun, Mine, Mine, true, true, TestName = "InLeftHand_TheGunOfTheMonsterFollowedWithTheRightShoulderChosen_IsInTheLeft")]
        [TestCase(WaterGun, Theirs, Theirs, true, true, TestName = "InLeftHand_TheGunOfAMonsterWatchedAfterGoingDown_IsInTheLeft")]
        [TestCase(Hammer, Mine, Mine, true, false, TestName = "InLeftHand_AHammer_StaysInTheRight")]
        [TestCase(WaterGun, Theirs, Mine, true, false, TestName = "InLeftHand_TheGunOfAMonsterNotFollowed_StaysInTheRight")]
        [TestCase(WaterGun, Mine, Mine, false, false, TestName = "InLeftHand_WithTheLeftShoulderChosen_StaysInTheRight")]
        [TestCase(MonsterState.NoItem, Mine, Mine, true, false, TestName = "InLeftHand_EmptyHanded_IsNot")]
        public void InLeftHand_ByWeaponMonsterAndShoulder(int kind, int slot, int followed, bool gunOnLeft, bool expected)
        {
            // Act
            bool left = HeldWeaponsView.InLeftHand(kind, slot, followed, gunOnLeft);

            // Assert
            Assert.That(left, Is.EqualTo(expected));
        }

        [Test]
        public void SliderFill_BelowTheMiddle_IsTheFace()
        {
            // Act
            SliderFill.Part part = SliderFill.PartAt(new Vector2(0f, InTheLowerFace));

            // Assert
            Assert.That(part, Is.EqualTo(SliderFill.Part.Face));
        }

        [Test]
        public void SliderFill_AboveTheMiddle_IsTheLighterTop()
        {
            // Act
            SliderFill.Part part = SliderFill.PartAt(new Vector2(0f, InTheUpperFace));

            // Assert
            Assert.That(part, Is.EqualTo(SliderFill.Part.Top));
        }

        [Test]
        public void SliderFill_AllRoundItsEdge_IsTheLineAndOutsideItNothing()
        {
            // Arrange: the middle of the line's width.
            float onTheLine = 1f - (SliderFill.LineShare * 0.5f);

            for (int i = 0; i < PointsRound; i++)
            {
                // Act
                float angle = i * Mathf.PI * 2f / PointsRound;
                var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                // Assert
                Assert.That(SliderFill.PartAt(way * onTheLine), Is.EqualTo(SliderFill.Part.Line), "on the line at " + (angle * Mathf.Rad2Deg).ToString("F0") + " degrees");
                Assert.That(SliderFill.PartAt(way * (1f + (SliderFill.LineShare * 0.5f))), Is.EqualTo(SliderFill.Part.Clear), "outside it at " + (angle * Mathf.Rad2Deg).ToString("F0") + " degrees");
            }

            Assert.That(SliderFill.PartAt(new Vector2(WellOutside, WellOutside)), Is.EqualTo(SliderFill.Part.Clear), "the square's corner, outside the round end");
        }

        [Test]
        public void SliderFill_ItsTop_IsLighterThanItsFaceAndItsLineDarker()
        {
            // Act
            Color line = SliderFill.ColourOf(SliderFill.Part.Line);
            Color top = SliderFill.ColourOf(SliderFill.Part.Top);
            Color face = SliderFill.ColourOf(SliderFill.Part.Face);
            Color outside = SliderFill.ColourOf(SliderFill.Part.Clear);

            // Assert: pink (more red than green), solid, and nothing drawn outside.
            Assert.That(Brightness(top), Is.GreaterThan(Brightness(face)));
            Assert.That(Brightness(face), Is.GreaterThan(Brightness(line)));
            Assert.That(face.r, Is.GreaterThan(face.g));
            Assert.That(new[] { line.a, top.a, face.a }, Is.All.EqualTo(1f));
            Assert.That(outside.a, Is.EqualTo(0f));
        }

        [Test]
        public void SliderFill_ItsLineOnScreen_IsFinerThanItsFace()
        {
            // Act: the face left between the two lines, in canvas units.
            float face = SliderFill.Height - (SliderFill.LineWidth * 2f);

            // Assert: the line is there, and most of the height is still the face.
            Assert.That(SliderFill.LineWidth, Is.GreaterThan(0f));
            Assert.That(face, Is.GreaterThan(SliderFill.Height * 0.5f));
            Assert.That(SliderFill.PartAt(new Vector2(0f, 1f - (SliderFill.LineShare * 1.5f))), Is.EqualTo(SliderFill.Part.Top), "just inside the line the face begins");
        }
    }
}
