using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.UI;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The mode cards of story 049: six modes in a ring (the online card of story 088 the sixth), the one in the
    /// middle large, its two neighbours beside it, and a battle's room sized by its mode.
    /// </summary>
    public sealed class MenuModesTests
    {
        GameLanguage _before;

        [SetUp]
        public void RememberLanguage()
        {
            _before = Strings.Language;
        }

        [TearDown]
        public void RestoreLanguage()
        {
            Strings.Language = _before;
        }

        [Test]
        public void PlayersOf_Battles_TwoToFourAndZeroForTheRest()
        {
            // Arrange
            MenuMode[] modes = { MenuMode.Versus2, MenuMode.Versus3, MenuMode.Versus4, MenuMode.Solo, MenuMode.Training, MenuMode.Online };

            // Act
            int[] players = System.Array.ConvertAll(modes, MenuModes.PlayersOf);

            // Assert
            Assert.AreEqual(new[] { 2, 3, 4, 0, 0, 0 }, players);
        }

        [Test]
        public void IsVersus_OnlyTheThreeBattles()
        {
            Assert.IsTrue(MenuModes.IsVersus(MenuMode.Versus2));
            Assert.IsTrue(MenuModes.IsVersus(MenuMode.Versus4));
            Assert.IsFalse(MenuModes.IsVersus(MenuMode.Solo));
            Assert.IsFalse(MenuModes.IsVersus(MenuMode.Training));
            Assert.IsFalse(MenuModes.IsVersus(MenuMode.Online), "the online match is not a battle on the local network");
        }

        [Test]
        public void SlotOf_CardsAroundTheMiddle_StandMinusTwoToThree()
        {
            // Arrange: the solo card (3) in the middle.
            const int centre = 3;

            // Act
            int[] slots = new int[MenuModes.Count];
            for (int card = 0; card < MenuModes.Count; card++)
            {
                slots[card] = MenuModes.SlotOf(card, centre);
            }

            // Assert: 4-player to its left, training to its right, the other three out of sight.
            Assert.AreEqual(new[] { 3, -2, -1, 0, 1, 2 }, slots);
        }

        [Test]
        public void SlotOf_FirstCardInTheMiddle_LastCardStandsToItsLeft()
        {
            Assert.AreEqual(-1, MenuModes.SlotOf(MenuModes.Count - 1, 0));
            Assert.AreEqual(1, MenuModes.SlotOf(1, 0));
        }

        [Test]
        public void Wrap_PastEitherEnd_GoesRoundTheRing()
        {
            Assert.AreEqual(0, MenuModes.Wrap(MenuModes.Count));
            Assert.AreEqual(MenuModes.Count - 1, MenuModes.Wrap(-1));
            Assert.AreEqual(4, MenuModes.Wrap(-8));
        }

        [Test]
        public void FromSetting_UnknownNumber_IsTheDefaultMode()
        {
            Assert.AreEqual(MenuMode.Solo, MenuModes.FromSetting(-1));
            Assert.AreEqual(MenuMode.Solo, MenuModes.FromSetting(MenuModes.Count));
            Assert.AreEqual(MenuMode.Versus3, MenuModes.FromSetting(1));
        }

        [Test]
        public void NameOf_Battle_ReadsItsPlayerCount()
        {
            // Arrange
            Strings.Language = GameLanguage.Korean;

            // Act
            string name = MenuModes.NameOf(MenuMode.Versus3);

            // Assert
            Assert.AreEqual("3인 대전", name);
        }
    }
}
