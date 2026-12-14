using NUnit.Framework;
using SkylineSquabble.UI;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 059 (the user, 2026-11-30: "수평으로 똑바로 하고 마우스 올릴 때만 기울게"): a sticker button stands
    /// level at rest and leans only while it is pointed at.
    /// </summary>
    public sealed class SignMotionTests
    {
        const float Lean = 1.2f;

        [Test]
        public void LeanFor_AtRest_IsLevel()
        {
            // Arrange
            bool pointedAt = false;
            bool pressed = false;

            // Act
            float lean = SignMotion.LeanFor(pointedAt, pressed, Lean);

            // Assert
            Assert.AreEqual(0f, lean);
        }

        [Test]
        public void LeanFor_PointedAt_LeansByItsLean()
        {
            // Arrange
            bool pointedAt = true;
            bool pressed = false;

            // Act
            float lean = SignMotion.LeanFor(pointedAt, pressed, Lean);

            // Assert
            Assert.AreEqual(Lean, lean);
        }

        [Test]
        public void LeanFor_PointedAtAndPressed_IsPushedBackLevel()
        {
            // Arrange
            bool pointedAt = true;
            bool pressed = true;

            // Act
            float lean = SignMotion.LeanFor(pointedAt, pressed, Lean);

            // Assert
            Assert.AreEqual(0f, lean);
        }

        [Test]
        public void LeanFor_PressedWithoutPointer_IsLevel()
        {
            // Arrange
            bool pointedAt = false;
            bool pressed = true;

            // Act
            float lean = SignMotion.LeanFor(pointedAt, pressed, Lean);

            // Assert
            Assert.AreEqual(0f, lean);
        }
    }
}
