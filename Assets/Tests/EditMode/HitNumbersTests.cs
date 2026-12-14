using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 111 ("피해 받은거하고 입힌거 색깔 다르게"): the damage number over a hurt monster is red when this screen's
    /// player is hurt (by anyone, or by nobody, as with a patrol tank's shell), yellow when it hurts another, and white
    /// for two others in a game of three or four; with the colour assist on, what it takes stays apart from what it
    /// deals for red-green colour blindness.
    /// </summary>
    public sealed class HitNumbersTests
    {
        const int Me = 1;
        const int Someone = 2;
        const int SomeoneElse = 3;
        const int Nobody = -1;

        static SimEvent Hit(int hurt, int by)
        {
            return new SimEvent { Kind = SimEventKind.MonsterHit, Monster = (sbyte)hurt, Other = (sbyte)by, Value = 7f };
        }

        [Test]
        public void ToneOf_ThisPlayerHurtBySomeone_IsTakenAndRed()
        {
            // Arrange
            SimEvent hit = Hit(Me, Someone);

            // Act
            HitNumberTone tone = HitNumbers.ToneOf(in hit, Me);

            // Assert
            Assert.AreEqual(HitNumberTone.Taken, tone);
            Assert.AreEqual(HitNumbers.TakenColour, HitNumbers.ColourOf(tone, false));
        }

        [Test]
        public void ToneOf_ThisPlayerHurtByNobody_IsTaken()
        {
            // Arrange: a patrol tank's shell names no attacker.
            SimEvent hit = Hit(Me, Nobody);

            // Act
            HitNumberTone tone = HitNumbers.ToneOf(in hit, Me);

            // Assert
            Assert.AreEqual(HitNumberTone.Taken, tone);
        }

        [Test]
        public void ToneOf_ThisPlayerHurtAnother_IsDealtAndYellow()
        {
            // Arrange
            SimEvent hit = Hit(Someone, Me);

            // Act
            HitNumberTone tone = HitNumbers.ToneOf(in hit, Me);

            // Assert
            Assert.AreEqual(HitNumberTone.Dealt, tone);
            Assert.AreEqual(HitNumbers.DealtColour, HitNumbers.ColourOf(tone, false));
        }

        [Test]
        public void ToneOf_TwoOthers_IsOthersAndWhite()
        {
            // Arrange
            SimEvent hit = Hit(Someone, SomeoneElse);

            // Act
            HitNumberTone tone = HitNumbers.ToneOf(in hit, Me);

            // Assert
            Assert.AreEqual(HitNumberTone.Others, tone);
            Assert.AreEqual(Color.white, HitNumbers.ColourOf(tone, false));
        }

        [Test]
        public void ColourOf_TheThreeTones_DifferWithAndWithoutTheColourAssist()
        {
            foreach (bool assist in new[] { false, true })
            {
                // Act
                Color taken = HitNumbers.ColourOf(HitNumberTone.Taken, assist);
                Color dealt = HitNumbers.ColourOf(HitNumberTone.Dealt, assist);
                Color others = HitNumbers.ColourOf(HitNumberTone.Others, assist);

                // Assert
                Assert.AreNotEqual(taken, dealt, "taken and dealt, assist " + assist);
                Assert.AreNotEqual(taken, others, "taken and others, assist " + assist);
                Assert.AreNotEqual(dealt, others, "dealt and others, assist " + assist);
            }
        }

        [Test]
        public void ColourOf_TakenWithTheColourAssist_StandsApartFromDealtOnTheBlueYellowAxis()
        {
            // Arrange: red-green colour blindness keeps the blue-yellow difference; and how bright each is.
            Color taken = HitNumbers.ColourOf(HitNumberTone.Taken, true);
            Color dealt = HitNumbers.ColourOf(HitNumberTone.Dealt, true);

            // Act
            float blueApart = taken.b - dealt.b;
            float brightnessApart = dealt.grayscale - taken.grayscale;

            // Assert
            Assert.Greater(blueApart, 0.5f, "taken has blue in it, dealt has none");
            Assert.Greater(brightnessApart, 0.2f, "and dealt is clearly brighter");
        }
    }
}
