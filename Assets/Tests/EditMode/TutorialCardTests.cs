using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 125: the tutorial's card. A card with no control shows a check when its step is done; the steps that
    /// send the player to a thing on the ground get an arrow over it, or at the screen's edge on its side when it is
    /// off the screen or behind the camera; a key picture is a little bigger the moment it lights.
    /// </summary>
    public sealed class TutorialCardTests
    {
        // A 16:9 screen in the canvas's units, and how the game places the arrow on it.
        static readonly Vector2 Screen = new Vector2(1920f, 1080f);
        const float Margin = 110f;
        const float Lift = 70f;
        const float Near = 0.5f;
        const float NearWay = 0.01f;
        const float Ahead = 10f;
        const float Behind = -10f;

        // How far the arrow may go from the middle.
        static readonly Vector2 Reach = new Vector2((1920f * 0.5f) - Margin, (1080f * 0.5f) - Margin);

        // The card in the middle of the upper screen, and the room the arrow needs round it.
        static readonly Rect Card = new Rect(-310f, 133f, 620f, 190f);
        const float Clearance = 56f;

        // The sweep: from a screen's width off one side to a screen's width off the other.
        const float SweepFrom = -1f;
        const float SweepTo = 2f;
        const float SweepStep = 0.25f;

        [Test]
        public void Item_OnlyPickingUpAndTheSnackSendThePlayerToAThing()
        {
            // Act & Assert
            Assert.That(TutorialProgress.ItemOf(TutorialStep.PickUp), Is.EqualTo(TutorialItem.Weapon));
            Assert.That(TutorialProgress.ItemOf(TutorialStep.Snack), Is.EqualTo(TutorialItem.Snack));
            foreach (TutorialStep step in TutorialProgress.Order)
            {
                if (step != TutorialStep.PickUp && step != TutorialStep.Snack)
                {
                    Assert.That(TutorialProgress.ItemOf(step), Is.EqualTo(TutorialItem.None), step.ToString());
                }
            }
        }

        [Test]
        public void Check_IsForTheCardsWithNoControl()
        {
            // Act & Assert
            Assert.That(TutorialProgress.ShowsCheck(TutorialStep.Health), Is.True, "the health bar is only looked at");
            Assert.That(TutorialProgress.ShowsCheck(TutorialStep.PickUp), Is.True, "a thing is picked up by walking onto it");
            Assert.That(TutorialProgress.ShowsCheck(TutorialStep.Jump), Is.False, "a key lights instead");
            foreach (TutorialStep step in TutorialProgress.Order)
            {
                Assert.That(TutorialProgress.ShowsCheck(step), Is.EqualTo(TutorialProgress.ControlOf(step) == TutorialControl.None), step.ToString());
            }
        }

        [Test]
        public void Pointer_AThingOnTheScreen_SitsOverItPointingDown()
        {
            // Arrange: right of the middle and a little under it.
            var seen = new Vector3(0.7f, 0.4f, Ahead);

            // Act
            bool onIt = TutorialPointer.Place(seen, Screen, Margin, Lift, out Vector2 at, out float degrees);

            // Assert
            Assert.That(onIt, Is.True);
            Assert.That(at.x, Is.EqualTo((seen.x - 0.5f) * Screen.x).Within(Near));
            Assert.That(at.y, Is.EqualTo(((seen.y - 0.5f) * Screen.y) + Lift).Within(Near));
            Assert.That(degrees, Is.EqualTo(TutorialPointer.Down));
        }

        [Test]
        public void Pointer_AThingNearTheTopOfTheScreen_StopsAtTheMarginStillOverIt()
        {
            // Arrange: on the screen, but nearer the top margin than the lift.
            var seen = new Vector3(0.5f, 0.88f, Ahead);

            // Act
            bool onIt = TutorialPointer.Place(seen, Screen, Margin, Lift, out Vector2 at, out float degrees);

            // Assert
            Assert.That(onIt, Is.True);
            Assert.That(at.y, Is.EqualTo(Reach.y).Within(Near));
            Assert.That(degrees, Is.EqualTo(TutorialPointer.Down));
        }

        [TestCase(1.4f, 0.5f, 1f, 0f, TestName = "Pointer_AThingOffToTheRight_SitsAtTheRightEdgePointingRight")]
        [TestCase(-0.3f, 0.5f, -1f, 0f, TestName = "Pointer_AThingOffToTheLeft_SitsAtTheLeftEdgePointingLeft")]
        [TestCase(0.5f, -0.6f, 0f, -1f, TestName = "Pointer_AThingUnderTheScreen_SitsAtTheBottomEdgePointingDown")]
        [TestCase(0.5f, 1.7f, 0f, 1f, TestName = "Pointer_AThingOverTheScreen_SitsAtTheTopEdgePointingUp")]
        public void Pointer_AThingOffTheScreen_SitsAtThatEdgePointingOut(float x, float y, float wayX, float wayY)
        {
            // Act
            bool onIt = TutorialPointer.Place(new Vector3(x, y, Ahead), Screen, Margin, Lift, out Vector2 at, out float degrees);
            Vector2 pointing = TutorialPointer.Pointing(degrees);

            // Assert
            Assert.That(onIt, Is.False);
            Assert.That(at.x, Is.EqualTo(wayX * Reach.x).Within(Near));
            Assert.That(at.y, Is.EqualTo(wayY * Reach.y).Within(Near));
            Assert.That(pointing.x, Is.EqualTo(wayX).Within(NearWay));
            Assert.That(pointing.y, Is.EqualTo(wayY).Within(NearWay));
        }

        [Test]
        public void Pointer_AThingBehindAndToTheRight_SitsAtTheRightEdge()
        {
            // Arrange: behind the camera the picture is mirrored through the middle, so a thing behind, to the
            // right and on the ground is seen left of the middle and above it.
            var seen = new Vector3(0.2f, 0.7f, Behind);

            // Act
            bool onIt = TutorialPointer.Place(seen, Screen, Margin, Lift, out Vector2 at, out float degrees);
            Vector2 pointing = TutorialPointer.Pointing(degrees);

            // Assert: at the right edge, in the lower half, pointing right and down.
            Assert.That(onIt, Is.False);
            Assert.That(at.x, Is.EqualTo(Reach.x).Within(Near));
            Assert.That(at.y, Is.LessThan(0f));
            Assert.That(pointing.x, Is.GreaterThan(0f));
            Assert.That(pointing.y, Is.LessThan(0f));
        }

        [Test]
        public void Pointer_AThingStraightBehind_SitsAtTheBottomPointingDown()
        {
            // Act
            bool onIt = TutorialPointer.Place(new Vector3(0.5f, 0.5f, Behind), Screen, Margin, Lift, out Vector2 at, out float degrees);
            Vector2 pointing = TutorialPointer.Pointing(degrees);

            // Assert
            Assert.That(onIt, Is.False);
            Assert.That(at.x, Is.EqualTo(0f).Within(Near));
            Assert.That(at.y, Is.EqualTo(-Reach.y).Within(Near));
            Assert.That(pointing.y, Is.EqualTo(-1f).Within(NearWay));
        }

        [Test]
        public void Pointer_WhereverTheThingIs_StaysInsideTheMarginsAndOffTheScreenIsOnAnEdge()
        {
            foreach (float depth in new[] { Ahead, Behind })
            {
                for (float x = SweepFrom; x <= SweepTo; x += SweepStep)
                {
                    for (float y = SweepFrom; y <= SweepTo; y += SweepStep)
                    {
                        // Act
                        bool onIt = TutorialPointer.Place(new Vector3(x, y, depth), Screen, Margin, Lift, out Vector2 at, out float _);
                        string where = "seen at " + x + ", " + y + ", " + depth;

                        // Assert
                        Assert.That(Mathf.Abs(at.x), Is.LessThanOrEqualTo(Reach.x + Near), where);
                        Assert.That(Mathf.Abs(at.y), Is.LessThanOrEqualTo(Reach.y + Near), where);
                        if (!onIt)
                        {
                            float share = Mathf.Max(Mathf.Abs(at.x) / Reach.x, Mathf.Abs(at.y) / Reach.y);
                            Assert.That(share, Is.EqualTo(1f).Within(NearWay), where + " is on an edge");
                        }
                    }
                }
            }
        }

        [Test]
        public void Pointer_OverTheCard_IsMovedToJustUnderItAndElsewhereStays()
        {
            // Arrange
            var onTheCard = new Vector2(40f, 205f);
            var touchingItsBottom = new Vector2(-200f, Card.yMin - (Clearance * 0.5f));
            var besideIt = new Vector2(Card.xMax + Clearance + 30f, 205f);
            var underIt = new Vector2(0f, -120f);
            var overIt = new Vector2(0f, Card.yMax + Clearance + 10f);

            // Act & Assert
            Assert.That(TutorialPointer.KeepUnder(onTheCard, Card, Clearance), Is.EqualTo(new Vector2(onTheCard.x, Card.yMin - Clearance)));
            Assert.That(TutorialPointer.KeepUnder(touchingItsBottom, Card, Clearance), Is.EqualTo(new Vector2(touchingItsBottom.x, Card.yMin - Clearance)));
            Assert.That(TutorialPointer.KeepUnder(besideIt, Card, Clearance), Is.EqualTo(besideIt));
            Assert.That(TutorialPointer.KeepUnder(underIt, Card, Clearance), Is.EqualTo(underIt));
            Assert.That(TutorialPointer.KeepUnder(overIt, Card, Clearance), Is.EqualTo(overIt));
        }

        [Test]
        public void Glow_TheMomentAKeyLights_ItIsDrawnBigger()
        {
            // Act
            float scale = TutorialGlow.Scale(0f, false);

            // Assert
            Assert.That(scale, Is.EqualTo(TutorialGlow.PopScale).Within(NearWay));
            Assert.That(scale, Is.GreaterThan(1f));
        }

        [Test]
        public void Glow_PartWayThroughItsPop_IsBetweenTheTwoSizes()
        {
            // Act
            float scale = TutorialGlow.Scale(TutorialGlow.PopSeconds * 0.5f, false);

            // Assert
            Assert.That(scale, Is.GreaterThan(1f).And.LessThan(TutorialGlow.PopScale));
        }

        [Test]
        public void Glow_AfterItsPop_IsItsOwnSize()
        {
            // Act & Assert
            Assert.That(TutorialGlow.Scale(TutorialGlow.PopSeconds, false), Is.EqualTo(1f));
            Assert.That(TutorialGlow.Scale(TutorialGlow.PopSeconds * 3f, false), Is.EqualTo(1f));
        }

        [Test]
        public void Glow_WithMotionReduced_NeverChangesSize()
        {
            // Act & Assert
            Assert.That(TutorialGlow.Scale(0f, true), Is.EqualTo(1f));
            Assert.That(TutorialGlow.Scale(TutorialGlow.PopSeconds * 0.5f, true), Is.EqualTo(1f));
        }
    }
}
