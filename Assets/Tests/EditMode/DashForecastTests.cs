using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 117: a client's own dash cooldown runs on its own clock from the frame of the press, the host's cooldown
    /// corrects it only once the host has heard the press, and the dash is drawn for as long as it lasts here.
    /// </summary>
    public sealed class DashForecastTests
    {
        const double Press = 10d;
        const float DashSeconds = 0.2f;
        const float Cooldown = 1.5f;
        const ushort PressInput = 7;
        const ushort BeforeThePress = 6;

        static DashForecast Pressed()
        {
            var dash = new DashForecast();
            dash.Begin(Press, DashSeconds, Cooldown);
            dash.MarkSent(PressInput);
            return dash;
        }

        [Test]
        public void Begin_CooldownRunsFromThePress_OnThisClock()
        {
            // Arrange
            var dash = new DashForecast();

            // Act
            dash.Begin(Press, DashSeconds, Cooldown);

            // Assert
            Assert.AreEqual(Cooldown, dash.Left(Press), 0.0001f);
            Assert.AreEqual(1f, dash.Left(Press + 0.5d), 0.0001f);
            Assert.IsFalse(dash.Ready(Press + Cooldown - 0.01d));
            Assert.IsTrue(dash.Ready(Press + Cooldown));
            Assert.AreEqual(0f, dash.Left(Press + 5d), 0.0001f, "never below zero");
        }

        [Test]
        public void Reconcile_HostHasNotHeardThePress_ItsCooldownIsNotLookedAt()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act: a state from before the press, with the host's dash still free.
            bool refused = dash.Reconcile(0f, false, BeforeThePress, true, Press - 0.1d, Press + 0.05d);

            // Assert
            Assert.IsFalse(refused);
            Assert.IsTrue(dash.Unanswered);
            Assert.AreEqual(Cooldown - 0.05f, dash.Left(Press + 0.05d), 0.0001f);
            Assert.AreEqual(0, dash.Corrections);
        }

        [Test]
        public void Reconcile_HostHeardAndDashes_ACooldownWithinTrustIsLeftAlone()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act: the host began its own cooldown 0.01 s after the moment the press was made for, and its state is
            // the first to give the round trip its margin: 0.06 s later than this machine has it, inside the trust.
            bool refused = dash.Reconcile(Cooldown, true, PressInput, true, Press + 0.01d, Press + 0.13d);

            // Assert
            Assert.IsFalse(refused);
            Assert.IsFalse(dash.Unanswered);
            Assert.AreEqual(0, dash.Corrections);
            Assert.AreEqual(Cooldown - 0.13f, dash.Left(Press + 0.13d), 0.0001f);
        }

        [Test]
        public void Reconcile_HostCooldownFarOff_IsTaken_CarriedOnToThisMoment()
        {
            // Arrange: nothing begun here; the host's state stands for a moment a tenth of a second ago.
            var dash = new DashForecast();
            dash.Clear(0d);

            // Act
            dash.Reconcile(1f, false, 0, true, 20d, 20.1d);

            // Assert: free a second after that moment, and the margin after that.
            Assert.AreEqual(1, dash.Corrections);
            Assert.AreEqual(0.9f + DashForecast.MarginSeconds, dash.Left(20.1d), 0.0001f);
        }

        [Test]
        public void Reconcile_HostHeardAndDidNotDash_SaysRefused_AndTheDashIsFreeAgain()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act
            bool refused = dash.Reconcile(0f, false, PressInput, true, Press + 0.02d, Press + 0.15d);

            // Assert
            Assert.IsTrue(refused);
            Assert.AreEqual(1, dash.Refusals);
            Assert.IsTrue(dash.Ready(Press + 0.15d));
        }

        [Test]
        public void Reconcile_HostHeardAndStillCoolingDown_IsNotARefusalToStopFor_ItsCooldownIsTaken()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act: the host's dash was not free yet when the press reached it; 0.4 s of its cooldown is left.
            bool refused = dash.Reconcile(0.4f, false, PressInput, true, Press + 0.02d, Press + 0.15d);

            // Assert
            Assert.IsFalse(refused);
            Assert.AreEqual(1, dash.Corrections);
            Assert.AreEqual(0.4f - 0.13f + DashForecast.MarginSeconds, dash.Left(Press + 0.15d), 0.0001f);
        }

        [Test]
        public void Reconcile_NoAnswerForASecond_TakesTheHostsWordAsItIs()
        {
            // Arrange
            DashForecast dash = Pressed();
            double late = Press + DashForecast.UnansweredSeconds + 0.1d;

            // Act: the host still has not heard the press.
            bool refused = dash.Reconcile(0f, false, BeforeThePress, true, late - 0.1d, late);

            // Assert
            Assert.IsFalse(refused, "a press that never arrived was not refused");
            Assert.IsFalse(dash.Unanswered);
            Assert.IsTrue(dash.Ready(late));
        }

        [Test]
        public void MarkSent_OnlyTheFirstInputAfterThePressIsThePress()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act: later inputs go out; the host then answers the first.
            dash.MarkSent(8);
            dash.MarkSent(9);
            dash.Reconcile(Cooldown, true, PressInput, true, Press, Press + 0.1d);

            // Assert
            Assert.IsFalse(dash.Unanswered);
        }

        [Test]
        public void Margin_IsHalfTheRoundTrip_AndNeverMoreThanTheMargin()
        {
            // Arrange
            var quick = new DashForecast();
            var slow = new DashForecast();
            quick.Clear(0d);
            slow.Clear(0d);

            // Act: a round trip of 0.04 s, and one of 0.3 s.
            quick.Reconcile(1f, false, 0, true, 20d, 20.04d);
            slow.Reconcile(1f, false, 0, true, 20d, 20.3d);

            // Assert
            Assert.AreEqual(1f - 0.04f + 0.02f, quick.Left(20.04d), 0.0001f);
            Assert.AreEqual(1f - 0.3f + DashForecast.MarginSeconds, slow.Left(20.3d), 0.0001f);
        }

        [Test]
        public void Reconcile_HostCooldownOver_TheDashIsFreeWithNoMargin()
        {
            // Arrange
            var dash = new DashForecast();
            dash.Clear(30d);

            // Act
            dash.Reconcile(0f, false, 0, true, 20d, 20.1d);

            // Assert
            Assert.IsTrue(dash.Ready(20.1d));
        }

        [Test]
        public void Shows_DashBegunHere_IsDrawnWhileItLastsHere_NotWhileTheHostsFlagLingers()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act and assert: dashing here; then over here while the host's states still show it.
            Assert.IsTrue(dash.Shows(true, false, Press + 0.1d));
            dash.Reconcile(Cooldown, true, PressInput, true, Press, Press + 0.13d);
            Assert.IsFalse(dash.Shows(false, true, Press + 0.25d), "the host's flag is of the dash already drawn");

            // The host's states stop showing it: a dash they show from now on is another, not begun here.
            dash.Reconcile(Cooldown - 0.3f, false, 9, true, Press + 0.3d, Press + 0.43d);
            Assert.IsTrue(dash.Shows(false, true, Press + 0.5d));
        }

        [Test]
        public void Shows_HostsFlagForADashNeverAnswered_IsDrawnAgainAfterTheWait()
        {
            // Arrange
            DashForecast dash = Pressed();

            // Act and assert
            Assert.IsFalse(dash.Shows(false, true, Press + DashSeconds + 0.5d));
            Assert.IsTrue(dash.Shows(false, true, Press + DashSeconds + DashForecast.UnansweredSeconds + 0.01d));
        }

        [Test]
        public void Shows_HostDashNotBegunHere_IsDrawn()
        {
            var dash = new DashForecast();

            Assert.IsTrue(dash.Shows(false, true, 5d));
            Assert.IsFalse(dash.Shows(false, false, 5d));
        }

        [Test]
        public void Apply_PutsThisClocksCooldownAndDashIntoTheMonster()
        {
            // Arrange: the host's state is of before the press.
            DashForecast dash = Pressed();
            var mine = new MonsterSnapshot { Action = (byte)MonsterAction.Free, DashCooldown = 0f, Dashing = false };

            // Act
            dash.Apply(ref mine, true, Press + 0.1d);

            // Assert
            Assert.IsTrue(mine.Dashing);
            Assert.AreEqual(Cooldown - 0.1f, mine.DashCooldown, 0.0001f);
        }
    }
}
