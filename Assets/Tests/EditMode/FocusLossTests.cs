using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.UI;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// 2026-12-02, the user: "가끔씩 화면에 커서가 보이고 조작이 안되는 버그". A Windows question took the focus (Sticky
    /// Keys after five presses of Shift, the dash key). While the game has the focus its accessibility shortcuts are
    /// off unless the feature is in use; the cursor locks only while the game has the focus, so it is free for
    /// whatever took it and locks again when the focus comes back.
    /// </summary>
    public sealed class FocusLossTests
    {
        const uint OtherFlag = 0x20;

        [Test]
        public void WithoutShortcut_FeatureOff_SwitchesTheShortcutAndItsQuestionOff()
        {
            // Arrange: the shortcut on and asking, as Windows ships it, and some other flag.
            uint flags = WindowsKeyShortcuts.ShortcutActive | WindowsKeyShortcuts.ShortcutAsks | OtherFlag;

            // Act
            uint result = WindowsKeyShortcuts.WithoutShortcut(flags);

            // Assert
            Assert.AreEqual(OtherFlag, result);
        }

        [Test]
        public void WithoutShortcut_FeatureInUse_LeavesEverything()
        {
            // Arrange: someone who uses Sticky Keys keeps its shortcut.
            uint flags = WindowsKeyShortcuts.FeatureOn | WindowsKeyShortcuts.ShortcutActive | WindowsKeyShortcuts.ShortcutAsks;

            // Act
            uint result = WindowsKeyShortcuts.WithoutShortcut(flags);

            // Assert
            Assert.AreEqual(flags, result);
        }

        [TestCase(true, false, true, true, ExpectedResult = true)]
        [TestCase(true, false, false, true, ExpectedResult = false)]
        [TestCase(true, false, false, false, ExpectedResult = true)]
        [TestCase(true, true, true, true, ExpectedResult = false)]
        [TestCase(false, false, true, true, ExpectedResult = false)]
        public bool CursorLocks_OnlyInPlayWithTheFocus(bool playing, bool touch, bool focused, bool followFocus)
        {
            return GameUI.CursorLocks(playing, touch, focused, followFocus);
        }
    }
}
