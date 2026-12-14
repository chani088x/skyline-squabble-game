using NUnit.Framework;
using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>Where the parts of the on-screen controller stand, and how that is kept (story 036).</summary>
    public sealed class TouchLayoutTests
    {
        static readonly Vector2 PhoneArea = new Vector2(2340f, 1080f);
        static readonly Vector2 MovedJump = new Vector2(-700f, 300f);
        static readonly Vector2 MovedStick = new Vector2(420f, 380f);

        [Test]
        public void NewLayout_HasEveryPartAtItsDefault()
        {
            // Arrange
            var layout = new TouchLayout();

            // Act
            bool untouched = layout.IsDefault;

            // Assert
            Assert.IsTrue(untouched);
            for (int i = 0; i < TouchLayout.PartCount; i++)
            {
                Assert.AreEqual(TouchLayout.DefaultOf((TouchPart)i), layout.PlaceOf((TouchPart)i));
            }
        }

        [Test]
        public void Defaults_FitAPhoneScreenWithoutMoving()
        {
            for (int i = 0; i < TouchLayout.PartCount; i++)
            {
                // Arrange
                var part = (TouchPart)i;

                // Act
                Vector2 clamped = TouchLayout.Clamp(part, TouchLayout.DefaultOf(part), PhoneArea);

                // Assert
                Assert.AreEqual(TouchLayout.DefaultOf(part), clamped, part + " is already wholly on screen");
            }
        }

        [Test]
        public void Defaults_StickIsFromTheLeftAndButtonsFromTheRight()
        {
            Assert.IsFalse(TouchLayout.FromRight(TouchPart.Stick));
            Assert.Greater(TouchLayout.DefaultOf(TouchPart.Stick).x, 0f);
            for (int i = 1; i < TouchLayout.PartCount; i++)
            {
                Assert.IsTrue(TouchLayout.FromRight((TouchPart)i));
                Assert.Less(TouchLayout.DefaultOf((TouchPart)i).x, 0f);
            }
        }

        [Test]
        public void Save_UnchangedLayout_IsEmpty()
        {
            // Arrange
            var layout = new TouchLayout();

            // Act
            string saved = layout.Save();

            // Assert
            Assert.AreEqual(string.Empty, saved);
        }

        [Test]
        public void SaveThenLoad_KeepsMovedPartsAndLeavesTheRest()
        {
            // Arrange
            var layout = new TouchLayout();
            layout.SetPlace(TouchPart.Jump, MovedJump);
            layout.SetPlace(TouchPart.Stick, MovedStick);

            // Act
            TouchLayout loaded = TouchLayout.Load(layout.Save());

            // Assert
            Assert.AreEqual(MovedJump, loaded.PlaceOf(TouchPart.Jump));
            Assert.AreEqual(MovedStick, loaded.PlaceOf(TouchPart.Stick));
            Assert.AreEqual(TouchLayout.DefaultOf(TouchPart.Action), loaded.PlaceOf(TouchPart.Action));
            Assert.IsFalse(loaded.IsDefault);
        }

        [Test]
        public void Load_NothingSaved_IsTheDefaultLayout()
        {
            Assert.IsTrue(TouchLayout.Load(null).IsDefault);
            Assert.IsTrue(TouchLayout.Load(string.Empty).IsDefault);
        }

        [Test]
        public void Load_DamagedText_KeepsDefaultsForWhatCannotBeRead()
        {
            // Arrange: the stick is readable, the second part is not, and the rest are missing.
            const string damaged = "420,380;oops";

            // Act
            TouchLayout loaded = TouchLayout.Load(damaged);

            // Assert
            Assert.AreEqual(MovedStick, loaded.PlaceOf(TouchPart.Stick));
            Assert.AreEqual(TouchLayout.DefaultOf(TouchPart.Action), loaded.PlaceOf(TouchPart.Action));
            Assert.AreEqual(TouchLayout.DefaultOf(TouchPart.Snack), loaded.PlaceOf(TouchPart.Snack));
        }

        [Test]
        public void Load_OldLayoutWithTheLockButton_KeepsTheSnackWhereItWas()
        {
            // Arrange: before story 072 the sixth of seven places was the lock-on button's, the seventh the snack's.
            const string old = "420,380;-210,230;-700,300;-441,271;-345,422;-169,461;-600,120";

            // Act
            TouchLayout loaded = TouchLayout.Load(old);

            // Assert
            Assert.AreEqual(MovedStick, loaded.PlaceOf(TouchPart.Stick));
            Assert.AreEqual(MovedJump, loaded.PlaceOf(TouchPart.Jump));
            Assert.AreEqual(new Vector2(-600f, 120f), loaded.PlaceOf(TouchPart.Snack));
            Assert.AreEqual(TouchLayout.DefaultOf(TouchPart.Slap), loaded.PlaceOf(TouchPart.Slap), "the slap button came later");
        }

        [Test]
        public void Load_LayoutFromBeforeTheSlapButton_LeavesItWhereTheGamePutsIt()
        {
            // Arrange: six places, as saved before story 097.
            const string old = "420,380;-210,230;-700,300;-441,271;-345,422;-600,120";

            // Act
            TouchLayout loaded = TouchLayout.Load(old);

            // Assert
            Assert.AreEqual(MovedStick, loaded.PlaceOf(TouchPart.Stick));
            Assert.AreEqual(new Vector2(-600f, 120f), loaded.PlaceOf(TouchPart.Snack));
            Assert.AreEqual(TouchLayout.DefaultOf(TouchPart.Slap), loaded.PlaceOf(TouchPart.Slap));
        }

        [Test]
        public void SaveThenLoad_SlapMoved_StaysWhereItWasPut()
        {
            // Arrange: seven places now, which must not be read as the old lock-on layout.
            var layout = new TouchLayout();
            layout.SetPlace(TouchPart.Slap, new Vector2(-500f, 480f));
            layout.SetPlace(TouchPart.Snack, new Vector2(-600f, 120f));

            // Act
            TouchLayout loaded = TouchLayout.Load(layout.Save());

            // Assert
            Assert.AreEqual(new Vector2(-500f, 480f), loaded.PlaceOf(TouchPart.Slap));
            Assert.AreEqual(new Vector2(-600f, 120f), loaded.PlaceOf(TouchPart.Snack));
        }

        [Test]
        public void SaveThenLoad_SnackMoved_StaysWhereItWasPut()
        {
            // Arrange
            var layout = new TouchLayout();
            layout.SetPlace(TouchPart.Snack, new Vector2(-600f, 120f));

            // Act
            TouchLayout loaded = TouchLayout.Load(layout.Save());

            // Assert
            Assert.AreEqual(new Vector2(-600f, 120f), loaded.PlaceOf(TouchPart.Snack));
        }

        [Test]
        public void Reset_PutsMovedPartsBack()
        {
            // Arrange
            var layout = new TouchLayout();
            layout.SetPlace(TouchPart.Dash, MovedJump);

            // Act
            layout.Reset();

            // Assert
            Assert.IsTrue(layout.IsDefault);
        }

        [Test]
        public void Clamp_ButtonDraggedPastTheRightEdge_StaysWhollyOnScreen()
        {
            // Arrange
            float half = TouchLayout.DiameterOf(TouchPart.Jump) * 0.5f;

            // Act: a finger 450 units past the right edge, as far out as the button started in.
            Vector2 place = TouchLayout.Clamp(TouchPart.Jump, new Vector2(450f, -30f), PhoneArea);

            // Assert
            Assert.AreEqual(new Vector2(-half, half), place);
        }

        [Test]
        public void Clamp_DashDraggedIntoTheCorner_KeepsItsChargeRimOnScreen()
        {
            // Arrange: the dash button wears a charge rim wider than itself (story 072 found it off screen).
            float rimHalf = TouchLayout.DiameterOf(TouchPart.Dash) * 1.12f * 0.5f;

            // Act: dragged past the bottom right corner and past the top.
            Vector2 low = TouchLayout.Clamp(TouchPart.Dash, new Vector2(450f, -30f), PhoneArea);
            Vector2 high = TouchLayout.Clamp(TouchPart.Dash, new Vector2(-300f, 9000f), PhoneArea);

            // Assert
            Assert.LessOrEqual(low.x, -rimHalf + 0.01f);
            Assert.GreaterOrEqual(low.y, rimHalf - 0.01f);
            Assert.LessOrEqual(high.y, PhoneArea.y - rimHalf + 0.01f);
        }

        [Test]
        public void Clamp_StickDraggedPastTheLeftEdge_DoesNotComeBackInFromTheOtherSide()
        {
            // Arrange
            float half = TouchLayout.DiameterOf(TouchPart.Stick) * 0.5f;

            // Act
            Vector2 place = TouchLayout.Clamp(TouchPart.Stick, new Vector2(-600f, 400f), PhoneArea);

            // Assert
            Assert.AreEqual(new Vector2(half, 400f), place);
        }

        [Test]
        public void Clamp_ButtonDraggedPastTheFarCorner_StopsAtTheOppositeEdges()
        {
            // Arrange
            float half = TouchLayout.DiameterOf(TouchPart.Action) * 0.5f;

            // Act
            Vector2 place = TouchLayout.Clamp(TouchPart.Action, new Vector2(-9000f, 9000f), PhoneArea);

            // Assert
            Assert.AreEqual(new Vector2(-(PhoneArea.x - half), PhoneArea.y - half), place);
        }

        [Test]
        public void Clamp_StickDraggedOffTheLeft_StaysWhollyOnScreen()
        {
            // Arrange
            float half = TouchLayout.DiameterOf(TouchPart.Stick) * 0.5f;

            // Act
            Vector2 place = TouchLayout.Clamp(TouchPart.Stick, new Vector2(-50f, 500f), PhoneArea);

            // Assert
            Assert.AreEqual(new Vector2(half, 500f), place);
        }

        [Test]
        public void Clamp_ScreenSmallerThanThePart_PutsItAgainstItsCorner()
        {
            // Arrange
            float half = TouchLayout.DiameterOf(TouchPart.Stick) * 0.5f;

            // Act
            Vector2 place = TouchLayout.Clamp(TouchPart.Stick, new Vector2(100f, 100f), new Vector2(200f, 200f));

            // Assert
            Assert.AreEqual(new Vector2(half, half), place);
        }
    }
}
