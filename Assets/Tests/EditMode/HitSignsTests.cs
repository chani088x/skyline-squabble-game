using NUnit.Framework;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 123 ("내가 머에 맞았고 이런게 좀 덜 명확한 느낌"): a mark round the middle of the screen says which way a
    /// blow on this screen's player came from, as the view looks (ahead at the top, behind at the bottom), and the
    /// screen's border comes up red, heavier for a heavier blow and fainter with reduced motion.
    /// </summary>
    public sealed class HitSignsTests
    {
        const float Away = 8f;
        const float MaxHealth = 100f;
        const float SlapDamage = 10f;
        const float FullDamage = MaxHealth * HitSigns.FullWeight;
        const float DegreeSlack = 0.01f;
        const float Slack = 0.0001f;
        static readonly Vector2 Me = new Vector2(3f, -2f);
        static readonly Vector2 North = Vector2.up;
        static readonly Vector2 East = Vector2.right;
        static readonly Vector2 Reach = new Vector2(700f, 300f);

        [TestCase(0f, 1f, 0f, TestName = "Bearing_LookingNorthABlowFromTheNorth_IsAhead")]
        [TestCase(1f, 0f, 90f, TestName = "Bearing_LookingNorthABlowFromTheEast_IsToTheRight")]
        [TestCase(0f, -1f, 180f, TestName = "Bearing_LookingNorthABlowFromTheSouth_IsBehind")]
        [TestCase(-1f, 0f, -90f, TestName = "Bearing_LookingNorthABlowFromTheWest_IsToTheLeft")]
        public void Bearing_LookingNorth(float wayX, float wayY, float expected)
        {
            // Arrange
            Vector2 from = Me + (new Vector2(wayX, wayY) * Away);

            // Act
            bool has = HitSigns.TryBearing(Me, from, North, out float degrees);

            // Assert
            Assert.IsTrue(has);
            Assert.AreEqual(0f, Mathf.DeltaAngle(expected, degrees), DegreeSlack);
        }

        [Test]
        public void Bearing_WithTheViewTurnedEast_ABlowFromTheNorthIsToTheLeft()
        {
            // Arrange
            Vector2 from = Me + (North * Away);

            // Act
            bool has = HitSigns.TryBearing(Me, from, East, out float degrees);

            // Assert
            Assert.IsTrue(has);
            Assert.AreEqual(-90f, degrees, DegreeSlack);
        }

        [Test]
        public void Bearing_ABlowFromWhereTheVictimStands_HasNoDirection()
        {
            // Arrange: its own building's blast, or a blow from on top of it.
            Vector2 inside = Me + (East * (HitSigns.NearMetres * 0.5f));
            Vector2 outside = Me + (East * (HitSigns.NearMetres * 2f));

            // Act
            bool near = HitSigns.TryBearing(Me, inside, North, out float _);
            bool far = HitSigns.TryBearing(Me, outside, North, out float _);

            // Assert
            Assert.IsFalse(near);
            Assert.IsTrue(far);
        }

        [TestCase(0f, 0f, 1f, TestName = "PlaceOf_Ahead_IsTheTopOfTheEllipse")]
        [TestCase(90f, 1f, 0f, TestName = "PlaceOf_ToTheRight_IsItsRightEnd")]
        [TestCase(180f, 0f, -1f, TestName = "PlaceOf_Behind_IsItsBottom")]
        [TestCase(-90f, -1f, 0f, TestName = "PlaceOf_ToTheLeft_IsItsLeftEnd")]
        public void PlaceOf_ABearing(float degrees, float acrossShare, float upShare)
        {
            // Act
            Vector2 place = HitSigns.PlaceOf(degrees, Reach);

            // Assert
            Assert.AreEqual(Reach.x * acrossShare, place.x, 0.01f);
            Assert.AreEqual(Reach.y * upShare, place.y, 0.01f);
        }

        [Test]
        public void WeightOf_ASlap_IsItsShareOfTheFullWeight()
        {
            // Act
            float weight = HitSigns.WeightOf(SlapDamage, MaxHealth - SlapDamage, MaxHealth);

            // Assert
            Assert.AreEqual(SlapDamage / FullDamage, weight, Slack);
        }

        [Test]
        public void WeightOf_ABlowOfTheFullWeightOrMore_IsWhole()
        {
            // Act
            float full = HitSigns.WeightOf(FullDamage, MaxHealth - FullDamage, MaxHealth);
            float more = HitSigns.WeightOf(FullDamage * 2f, MaxHealth - (FullDamage * 2f), MaxHealth);

            // Assert
            Assert.AreEqual(1f, full, Slack);
            Assert.AreEqual(1f, more, Slack);
        }

        [Test]
        public void WeightOf_ALightBlowThatKnocksOut_IsWhole()
        {
            // Act
            float weight = HitSigns.WeightOf(SlapDamage, 0f, MaxHealth);

            // Assert
            Assert.AreEqual(1f, weight, Slack);
        }

        [Test]
        public void BorderPeak_GrowsFromTheLightestToTheHeaviestWithTheWeight()
        {
            // Act
            float none = HitSigns.BorderPeak(0f, false);
            float half = HitSigns.BorderPeak(0.5f, false);
            float whole = HitSigns.BorderPeak(1f, false);

            // Assert
            Assert.AreEqual(HitSigns.BorderLightest, none, Slack);
            Assert.AreEqual((HitSigns.BorderLightest + HitSigns.BorderHeaviest) * 0.5f, half, Slack);
            Assert.AreEqual(HitSigns.BorderHeaviest, whole, Slack);
        }

        [Test]
        public void BorderPeak_WithReducedMotion_IsItsStillShare()
        {
            // Act
            float still = HitSigns.BorderPeak(1f, true);

            // Assert
            Assert.AreEqual(HitSigns.BorderHeaviest * HitSigns.BorderStillShare, still, Slack);
        }

        [Test]
        public void BorderAlpha_FadesToNothingInItsSeconds()
        {
            // Arrange
            float peak = HitSigns.BorderHeaviest;

            // Act
            float atOnce = HitSigns.BorderAlpha(peak, 0f);
            float halfWay = HitSigns.BorderAlpha(peak, HitSigns.BorderSeconds * 0.5f);
            float after = HitSigns.BorderAlpha(peak, HitSigns.BorderSeconds);
            float later = HitSigns.BorderAlpha(peak, HitSigns.BorderSeconds * 3f);

            // Assert
            Assert.AreEqual(peak, atOnce, Slack);
            Assert.AreEqual(peak * 0.5f, halfWay, Slack);
            Assert.AreEqual(0f, after, Slack);
            Assert.AreEqual(0f, later, Slack);
        }

        [Test]
        public void SizeOf_AHeavierBlow_IsDrawnLarger()
        {
            // Act
            float light = HitSigns.SizeOf(0f);
            float heavy = HitSigns.SizeOf(1f);

            // Assert
            Assert.AreEqual(HitSigns.Smallest, light, Slack);
            Assert.AreEqual(HitSigns.Largest, heavy, Slack);
            Assert.Greater(heavy, light);
        }

        [Test]
        public void FadeOf_IsWholeUntilItsLastThirdThenFadesOut()
        {
            // Act
            float early = HitSigns.FadeOf(HitSigns.Seconds * 0.5f);
            float late = HitSigns.FadeOf(HitSigns.Seconds * (5f / 6f));
            float over = HitSigns.FadeOf(HitSigns.Seconds);

            // Assert
            Assert.AreEqual(1f, early, Slack);
            Assert.AreEqual(0.5f, late, 0.001f);
            Assert.AreEqual(0f, over, Slack);
        }
    }
}
