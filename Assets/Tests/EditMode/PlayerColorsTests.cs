using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Players' colours and monsters (2026-11-28 improvements, phase 3): every player in a game wears
    /// a different colour, and the monster a player chose travels with their look.
    /// </summary>
    public sealed class PlayerColorsTests
    {
        static readonly Color MungchiSkin = new Color32(0xFF, 0x9E, 0xC4, 0xFF);

        [Test]
        public void Assign_DifferentChoices_EachKeepsTheirOwn()
        {
            var result = new int[3];

            PlayerColors.Assign(new[] { 2, 0, 3 }, result);

            Assert.AreEqual(new[] { 2, 0, 3 }, result);
        }

        [Test]
        public void Assign_SameChoice_TheLaterSlotMovesToTheNextFreeColour()
        {
            var result = new int[2];

            PlayerColors.Assign(new[] { 2, 2 }, result);

            Assert.AreEqual(2, result[0]);
            Assert.AreEqual(3, result[1]);
        }

        [Test]
        public void Assign_NoChoice_TakesTheFirstFreeAddedColour()
        {
            var result = new int[2];

            PlayerColors.Assign(new[] { 0, PlayerColors.None }, result);

            Assert.AreEqual(2, result[1]);
        }

        [Test]
        public void Assign_AnyChoicesOfFourPlayers_NoTwoShareAColour()
        {
            var result = new int[4];
            var preferred = new int[4];
            const int Choices = PlayerColors.Count + 1;
            for (int code = 0; code < Choices * Choices * Choices * Choices; code++)
            {
                int rest = code;
                for (int slot = 0; slot < 4; slot++)
                {
                    preferred[slot] = (rest % Choices) - 1;
                    rest /= Choices;
                }

                PlayerColors.Assign(preferred, result);
                for (int a = 0; a < 4; a++)
                {
                    for (int b = a + 1; b < 4; b++)
                    {
                        Assert.AreNotEqual(result[a], result[b], "choices " + string.Join(",", preferred));
                    }
                }
            }
        }

        [Test]
        public void OwnColour_EachMonsterHasTheColourItWasMadeIn()
        {
            Assert.AreEqual(0, PlayerColors.OwnColourOf(0), "Mungchi is pink");
            Assert.AreEqual(1, PlayerColors.OwnColourOf(1), "Todol is green");
            Assert.AreEqual(2, PlayerColors.OwnColourOf(2), "Joreumi is yellow");
            Assert.AreEqual(3, PlayerColors.OwnColourOf(3), "Suyeomi is blue");
            Assert.AreEqual(PlayerColors.None, PlayerColors.OwnColourOf(PlayerColors.Count));
        }

        [Test]
        public void Assign_TwoOfTheSameMonster_TheSecondTakesYellowNotTheOtherMonstersColour()
        {
            var result = new int[3];

            PlayerColors.Assign(new[] { PlayerColors.OwnColourOf(0), PlayerColors.OwnColourOf(0), PlayerColors.OwnColourOf(1) }, result);

            Assert.AreEqual(new[] { 0, 2, 1 }, result);
        }

        [Test]
        public void Assign_FourOfOneMonster_GetPinkYellowBlueGreen()
        {
            var result = new int[4];

            PlayerColors.Assign(new[] { 0, 0, 0, 0 }, result);

            Assert.AreEqual(new[] { 0, 2, 3, 1 }, result);
        }

        [Test]
        public void Assign_SecondOfAMonster_LeavesALaterMonsterItsOwnColour()
        {
            // Arrange: two Todols seated before Joreumi, whose own colour is the first spare one.
            var result = new int[3];
            int[] preferred = { PlayerColors.OwnColourOf(1), PlayerColors.OwnColourOf(1), PlayerColors.OwnColourOf(2) };

            // Act
            PlayerColors.Assign(preferred, result);

            // Assert: Joreumi keeps yellow; the second Todol takes blue, which nobody's monster wears here.
            Assert.AreEqual(new[] { 1, 3, 2 }, result);
        }

        [Test]
        public void BodyHue_TheColourTheMonsterWasModelledIn_LeavesItAsItWas()
        {
            Vector4 hue = PlayerColors.BodyHue(0, false, MungchiSkin);

            Color.RGBToHSV(MungchiSkin, out float skinHue, out float _, out float _);
            Assert.AreEqual(skinHue, hue.x, 0.001f);
            Assert.AreEqual(1f, hue.y, 0.01f);
            Assert.AreEqual(1f, hue.z, 0.01f);
            Assert.AreEqual(1f, hue.w);
        }

        [Test]
        public void BodyHue_AnotherColour_TakesThatColoursHue()
        {
            Vector4 hue = PlayerColors.BodyHue(2, false, MungchiSkin);

            Color.RGBToHSV(PlayerColors.Of(2, false), out float skyHue, out float _, out float _);
            Assert.AreEqual(skyHue, hue.x, 0.001f);
        }

        [Test]
        public void BodyHueFor_TheColourItWasPaintedIn_LeavesItAsItWas()
        {
            // Arrange: the podium's body is painted in Mungchi's deep pink (story 049).
            Color painted = new Color32(0xE8, 0x70, 0x9F, 0xFF);

            // Act
            Vector4 hue = PlayerColors.BodyHueFor(painted, painted);

            // Assert
            Color.RGBToHSV(painted, out float paintedHue, out float _, out float _);
            Assert.AreEqual(paintedHue, hue.x, 0.001f);
            Assert.AreEqual(1f, hue.y, 0.01f);
            Assert.AreEqual(1f, hue.z, 0.01f);
            Assert.AreEqual(1f, hue.w);
        }

        [Test]
        public void BodyHueFor_AnyColour_ComesOutAsThatColour()
        {
            // Arrange: the deep mint of Todol's home screen, on the pink the podium was painted in.
            Color painted = new Color32(0xE8, 0x70, 0x9F, 0xFF);
            Color mint = new Color32(0x3D, 0xB5, 0x92, 0xFF);

            // Act
            Vector4 hue = PlayerColors.BodyHueFor(mint, painted);

            // Assert: the shader's sum (hue replaced, saturation and value scaled) gives the mint back.
            Color.RGBToHSV(painted, out float _, out float s, out float v);
            Color result = Color.HSVToRGB(hue.x, Mathf.Clamp01(s * hue.y), Mathf.Clamp01(v * hue.z));
            Assert.AreEqual(mint.r, result.r, 0.01f);
            Assert.AreEqual(mint.g, result.g, 0.01f);
            Assert.AreEqual(mint.b, result.b, 0.01f);
        }

        [Test]
        public void Of_ColourAssist_UsesADifferentSet()
        {
            Assert.AreNotEqual(PlayerColors.Of(0, false), PlayerColors.Of(0, true));
        }

        [Test]
        public void PackLook_Character_RoundTrips()
        {
            int packed = NetProtocol.PackLook(3, 2, 1, 1);

            NetProtocol.UnpackLook(packed, out int tint, out int hat, out int dance, out int character);

            Assert.AreEqual(new[] { 3, 2, 1, 1 }, new[] { tint, hat, dance, character });
            Assert.AreEqual(1, NetProtocol.CharacterOf(packed));
            Assert.AreEqual(3, NetProtocol.ColourOf(packed));
        }

        [Test]
        public void SanitizeLook_CharacterOutOfRange_IsBroughtIntoRange()
        {
            int raw = 0x7F << 24;

            int clean = NetProtocol.SanitizeLook(raw);

            Assert.AreEqual(NetProtocol.LookCharacterCount - 1, NetProtocol.CharacterOf(clean));
        }

        [Test]
        public void PackLook_FourthMonster_RoundTrips()
        {
            // Arrange: Suyeomi, the last monster (story 047), would have been clamped to Todol before.
            int packed = NetProtocol.PackLook(3, 0, 0, 3);

            // Act
            int character = NetProtocol.CharacterOf(NetProtocol.SanitizeLook(packed));

            // Assert
            Assert.AreEqual(3, character);
        }

        [Test]
        public void PackLook_WithoutCharacter_IsMungchi()
        {
            Assert.AreEqual(0, NetProtocol.CharacterOf(NetProtocol.PackLook(1, 1, 1)));
        }
    }
}
