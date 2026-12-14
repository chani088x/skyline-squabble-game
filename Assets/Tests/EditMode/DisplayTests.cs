using NUnit.Framework;
using SkylineSquabble.App;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The size a window is given when the game leaves a full-screen mode (story 035).</summary>
    public sealed class DisplayTests
    {
        [TestCase(1920, 1080, 1600, 900)]
        [TestCase(2560, 1440, 1920, 1080)]
        [TestCase(3840, 2160, 2560, 1440)]
        [TestCase(1366, 768, 1280, 720)]
        [TestCase(1280, 800, 1280, 720)]
        public void WindowSize_OnADesktop_IsTheLargestUsualSizeThatLeavesItShowing(int desktopWidth, int desktopHeight, int width, int height)
        {
            // Act
            Vector2Int size = GameSettings.WindowSizeFor(desktopWidth, desktopHeight);

            // Assert
            Assert.AreEqual(new Vector2Int(width, height), size);
        }

        [Test]
        public void WindowSize_OnAWideDesktop_IsHeldBackByItsHeight()
        {
            // Arrange: wide enough for the largest window, but only 1080 high.
            const int Width = 3440;
            const int Height = 1080;

            // Act
            Vector2Int size = GameSettings.WindowSizeFor(Width, Height);

            // Assert
            Assert.AreEqual(new Vector2Int(1600, 900), size);
        }

        [Test]
        public void Sanitize_FormerBorderlessAndFullScreen_ReadAsFullScreen()
        {
            // Arrange: the numbers a save from before 2026-11-30 may hold - 1 borderless, 2 full screen.
            var formerBorderless = new GameSettings { ScreenMode = (ScreenMode)1 };
            var formerFullScreen = new GameSettings { ScreenMode = (ScreenMode)2 };

            // Act
            formerBorderless.Sanitize();
            formerFullScreen.Sanitize();

            // Assert: both cover the screen, as both did before.
            Assert.AreEqual(ScreenMode.Fullscreen, formerBorderless.ScreenMode);
            Assert.AreEqual(ScreenMode.Fullscreen, formerFullScreen.ScreenMode);
        }

        [Test]
        public void ScreenMode_Count_CoversEveryMode()
        {
            // Assert: the settings button steps through exactly the modes that exist.
            Assert.AreEqual(System.Enum.GetValues(typeof(ScreenMode)).Length, GameSettings.ScreenModeCount);
        }
    }
}
