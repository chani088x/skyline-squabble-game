using NUnit.Framework;
using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>What the on-screen controller reports to the player's input (story 035).</summary>
    public sealed class TouchPadTests
    {
        const float Radius = 120f;
        const float DeadZone = 0.12f;
        const float Tolerance = 0.0001f;

        static readonly Vector2 SmallDrag = new Vector2(0.1f, -0.05f);
        static readonly Vector2 SecondDrag = new Vector2(0.02f, 0.2f);

        [Test]
        public void Stick_ThumbInsideDeadZone_IsNoPush()
        {
            // Arrange
            var offset = new Vector2(Radius * DeadZone * 0.9f, 0f);

            // Act
            Vector2 value = TouchPadState.StickValue(offset, Radius, DeadZone);

            // Assert
            Assert.AreEqual(Vector2.zero, value);
        }

        [Test]
        public void Stick_ThumbAtTheRim_IsAFullPushThatWay()
        {
            // Arrange
            var offset = new Vector2(0f, Radius);

            // Act
            Vector2 value = TouchPadState.StickValue(offset, Radius, DeadZone);

            // Assert
            Assert.AreEqual(0f, value.x, Tolerance);
            Assert.AreEqual(1f, value.y, Tolerance);
        }

        [Test]
        public void Stick_ThumbPastTheRim_IsStillOneFullPush()
        {
            // Arrange
            var offset = new Vector2(-Radius * 3f, 0f);

            // Act
            Vector2 value = TouchPadState.StickValue(offset, Radius, DeadZone);

            // Assert
            Assert.AreEqual(-1f, value.x, Tolerance);
            Assert.AreEqual(1f, value.magnitude, Tolerance);
        }

        [Test]
        public void Stick_ThumbHalfwayFromDeadZoneToRim_IsHalfAPush()
        {
            // Arrange
            float halfway = Radius * (DeadZone + ((1f - DeadZone) * 0.5f));
            var offset = new Vector2(halfway, 0f);

            // Act
            Vector2 value = TouchPadState.StickValue(offset, Radius, DeadZone);

            // Assert
            Assert.AreEqual(0.5f, value.x, Tolerance);
        }

        [Test]
        public void Stick_WithNoRadius_IsNoPush()
        {
            // Act
            Vector2 value = TouchPadState.StickValue(new Vector2(Radius, Radius), 0f, DeadZone);

            // Assert
            Assert.AreEqual(Vector2.zero, value);
        }

        [Test]
        public void Move_SetLongerThanOne_IsCutToOne()
        {
            // Arrange
            var pad = new TouchPadState();

            // Act
            pad.SetMove(new Vector2(3f, 4f));

            // Assert
            Assert.AreEqual(1f, pad.Move.magnitude, Tolerance);
            Assert.AreEqual(0.6f, pad.Move.x, Tolerance);
        }

        [Test]
        public void Button_HeldForSeveralReads_IsOnePress()
        {
            // Arrange
            var pad = new TouchPadState();
            pad.SetButton(TouchButton.Action, true);
            pad.SetButton(TouchButton.Action, true);

            // Act
            bool first = pad.ConsumePress(TouchButton.Action);
            bool second = pad.ConsumePress(TouchButton.Action);

            // Assert
            Assert.IsTrue(first);
            Assert.IsFalse(second);
            Assert.IsTrue(pad.IsHeld(TouchButton.Action));
        }

        [Test]
        public void Button_TappedBetweenTwoReads_IsStillSeen()
        {
            // Arrange: down and up again before the game looks.
            var pad = new TouchPadState();
            pad.SetButton(TouchButton.Jump, true);
            pad.SetButton(TouchButton.Jump, false);

            // Act
            bool pressed = pad.ConsumePress(TouchButton.Jump);

            // Assert
            Assert.IsTrue(pressed);
            Assert.IsFalse(pad.IsHeld(TouchButton.Jump));
        }

        [Test]
        public void Button_PressedTwice_IsTwoPresses()
        {
            // Arrange
            var pad = new TouchPadState();
            pad.SetButton(TouchButton.Dash, true);
            bool first = pad.ConsumePress(TouchButton.Dash);
            pad.SetButton(TouchButton.Dash, false);

            // Act
            pad.SetButton(TouchButton.Dash, true);
            bool second = pad.ConsumePress(TouchButton.Dash);

            // Assert
            Assert.IsTrue(first);
            Assert.IsTrue(second);
        }

        [Test]
        public void Button_OnePressed_LeavesTheOthersAlone()
        {
            // Arrange
            var pad = new TouchPadState();

            // Act
            pad.SetButton(TouchButton.Dash, true);

            // Assert
            for (int i = 0; i < TouchPadState.ButtonCount; i++)
            {
                var button = (TouchButton)i;
                Assert.AreEqual(button == TouchButton.Dash, pad.ConsumePress(button), button.ToString());
            }
        }

        [Test]
        public void Look_DraggedTwiceBeforeARead_AddsUpAndThenEmpties()
        {
            // Arrange
            var pad = new TouchPadState();
            pad.AddLook(SmallDrag);
            pad.AddLook(SecondDrag);

            // Act
            Vector2 first = pad.ConsumeLook();
            Vector2 second = pad.ConsumeLook();

            // Assert
            Assert.AreEqual(SmallDrag.x + SecondDrag.x, first.x, Tolerance);
            Assert.AreEqual(SmallDrag.y + SecondDrag.y, first.y, Tolerance);
            Assert.AreEqual(Vector2.zero, second);
        }

        [Test]
        public void Clear_WithEverythingInUse_LetsGoOfAllOfIt()
        {
            // Arrange
            var pad = new TouchPadState();
            pad.SetMove(Vector2.up);
            pad.AddLook(SmallDrag);
            pad.SetButton(TouchButton.Action, true);

            // Act
            pad.Clear();

            // Assert
            Assert.AreEqual(Vector2.zero, pad.Move);
            Assert.AreEqual(Vector2.zero, pad.ConsumeLook());
            Assert.IsFalse(pad.IsHeld(TouchButton.Action));
            Assert.IsFalse(pad.ConsumePress(TouchButton.Action));
        }
    }
}
