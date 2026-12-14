using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The home screen's colours by monster (story 049): each monster's own colour, a deeper tone for
    /// the podium, and a ring that stays visible on the yellow monster's buttons.
    /// </summary>
    public sealed class CharacterThemeTests
    {
        [Test]
        public void LightOf_EachMonster_IsItsOwnPlayerColour()
        {
            for (int character = 0; character < CharacterTheme.Count; character++)
            {
                Color own = PlayerColors.Of(PlayerColors.OwnColourOf(character), false);
                Assert.AreEqual((Color32)own, (Color32)CharacterTheme.LightOf(character), "monster " + character);
            }
        }

        [Test]
        public void DeepOf_EachMonster_IsDarkerThanItsLight()
        {
            for (int character = 0; character < CharacterTheme.Count; character++)
            {
                Color.RGBToHSV(CharacterTheme.LightOf(character), out _, out _, out float light);
                Color.RGBToHSV(CharacterTheme.DeepOf(character), out _, out _, out float deep);
                Assert.Less(deep, light, "monster " + character);
            }
        }

        [Test]
        public void RingOf_YellowMonster_IsInkAndTheOthersYellow()
        {
            Assert.AreEqual(CharacterTheme.Ink, CharacterTheme.RingOf(2));
            Assert.AreEqual(CharacterTheme.RingYellow, CharacterTheme.RingOf(0));
            Assert.AreEqual(CharacterTheme.RingYellow, CharacterTheme.RingOf(3));
        }
    }
}
