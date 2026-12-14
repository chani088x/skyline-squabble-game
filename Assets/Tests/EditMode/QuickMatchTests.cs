using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 088: a random match of four. Once the lobby is full its owner hosts, every player reaching the same
    /// answer alone; the others join with the code the owner wrote into the lobby's own data; an owner that has
    /// published keeps hosting. Until the security review of 2026-12-05 (finding 2) the best hosting score hosted,
    /// and a code any player wrote about themselves came first; the score is still worked out and published.
    /// </summary>
    public sealed class QuickMatchTests
    {
        const int Four = 4;

        static readonly DeviceFacts GamingPc = new DeviceFacts { Cores = 16, Gigahertz = 4.5f, MemoryGigabytes = 32f, GraphicsGigabytes = 12f, Desktop = true };
        static readonly DeviceFacts LaptopOnBattery = new DeviceFacts { Cores = 8, Gigahertz = 3f, MemoryGigabytes = 16f, GraphicsGigabytes = 4f, Desktop = true, OnBattery = true };
        static readonly DeviceFacts Phone = new DeviceFacts { Cores = 8, Gigahertz = 2.8f, MemoryGigabytes = 8f, GraphicsGigabytes = 0f };

        static MatchPlayer[] Lobby(params MatchPlayer[] players) => players;

        [Test]
        public void Score_GamingPc_IsItsWeightedSum()
        {
            // Arrange: 2·16 + 6·4.5 + 1·32 + 2·12 + 40 = 155.
            DeviceScoreWeights weights = DeviceScoreWeights.Default;

            // Act
            int score = DeviceScore.Of(GamingPc, weights);

            // Assert
            Assert.AreEqual(155, score);
        }

        [Test]
        public void Score_OrdersAGamingPcThenALaptopOnItsBatteryThenAPhone()
        {
            // Arrange
            DeviceScoreWeights weights = DeviceScoreWeights.Default;

            // Act
            int pc = DeviceScore.Of(GamingPc, weights);
            int laptop = DeviceScore.Of(LaptopOnBattery, weights);
            int phone = DeviceScore.Of(Phone, weights);

            // Assert
            Assert.Greater(pc, laptop);
            Assert.Greater(laptop, phone);
        }

        [Test]
        public void Score_BeyondTheCaps_CountsNoMore()
        {
            // Arrange
            DeviceScoreWeights weights = DeviceScoreWeights.Default;
            DeviceFacts huge = GamingPc;
            huge.Cores = 128;
            huge.Gigahertz = 9f;
            huge.MemoryGigabytes = 512f;
            huge.GraphicsGigabytes = 48f;

            // Act / Assert
            Assert.AreEqual(DeviceScore.Of(GamingPc, weights) + (int)(weights.PerGigahertz * (weights.GigahertzCap - 4.5f)), DeviceScore.Of(huge, weights));
        }

        [Test]
        public void Score_NothingKnown_IsNotBelowZero()
        {
            // Arrange: a machine that reports nothing, on its battery.
            var unknown = new DeviceFacts { OnBattery = true };

            // Act / Assert
            Assert.AreEqual(0, DeviceScore.Of(unknown, DeviceScoreWeights.Default));
        }

        // ---- Security review 2026-12-05, finding 2: the lobby's owner hosts; nothing a player writes about
        // themselves chooses the host.

        const string Code = "6BCD7F";

        [Test]
        public void Decide_FewerThanFour_Waits()
        {
            // Arrange
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 155), new MatchPlayer("b", 40), new MatchPlayer("c", 70));

            // Act
            QuickMatchStep step = QuickMatchPlan.Decide(players, "a", "a", string.Empty, Four, out string code);

            // Assert: even the owner waits for the fourth player.
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, step);
            Assert.AreEqual(string.Empty, code);
        }

        [Test]
        public void Decide_FullLobby_TheOwnerHostsWhateverTheScoresSay()
        {
            // Arrange: "b" claims the best machine there could be; "a" opened the lobby.
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 40), new MatchPlayer("b", int.MaxValue), new MatchPlayer("c", 70), new MatchPlayer("d", 15));

            // Act / Assert
            Assert.AreEqual(QuickMatchStep.Host, QuickMatchPlan.Decide(players, "a", "a", string.Empty, Four, out _));
            Assert.AreEqual(QuickMatchStep.WaitForHost, QuickMatchPlan.Decide(players, "b", "a", string.Empty, Four, out _));
            Assert.AreEqual(QuickMatchStep.WaitForHost, QuickMatchPlan.Decide(players, "c", "a", string.Empty, Four, out _));
            Assert.AreEqual(QuickMatchStep.WaitForHost, QuickMatchPlan.Decide(players, "d", "a", string.Empty, Four, out _));
        }

        [Test]
        public void Decide_TheOwnerPublished_TheOthersJoinWithItsCode()
        {
            // Arrange
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 40), new MatchPlayer("b", 155), new MatchPlayer("c", 70), new MatchPlayer("d", 15));
            string published = QuickMatchPlan.HostCode(QuickMatchPlan.WriteHostCode("a", Code), "a");

            // Act
            QuickMatchStep guest = QuickMatchPlan.Decide(players, "c", "a", published, Four, out string code);
            QuickMatchStep host = QuickMatchPlan.Decide(players, "a", "a", published, Four, out _);

            // Assert
            Assert.AreEqual(QuickMatchStep.Join, guest);
            Assert.AreEqual(Code, code);
            Assert.AreEqual(QuickMatchStep.WaitForGuests, host);
        }

        [Test]
        public void Decide_SomeoneLeftAfterTheOwnerPublished_TheRestStillJoin()
        {
            // Arrange: three left, the owner among them with its code.
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 40), new MatchPlayer("b", 155), new MatchPlayer("c", 70));

            // Act
            QuickMatchStep step = QuickMatchPlan.Decide(players, "c", "a", Code, Four, out string code);

            // Assert
            Assert.AreEqual(QuickMatchStep.Join, step);
            Assert.AreEqual(Code, code);
        }

        [Test]
        public void Decide_NoOwnerNamed_NobodyHosts()
        {
            // Arrange: a full lobby whose owner the service did not name.
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 40), new MatchPlayer("b", 155), new MatchPlayer("c", 70), new MatchPlayer("d", 15));

            // Act / Assert
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, QuickMatchPlan.Decide(players, "a", string.Empty, string.Empty, Four, out _));
            Assert.AreEqual(QuickMatchStep.WaitForPlayers, QuickMatchPlan.Decide(players, string.Empty, null, string.Empty, Four, out _));
        }

        [Test]
        public void Decide_TextThatIsNoRelayCode_IsNotJoined()
        {
            // Arrange: whatever reaches the plan as a code is joined only if it could be one.
            MatchPlayer[] players = Lobby(new MatchPlayer("a", 40), new MatchPlayer("b", 155), new MatchPlayer("c", 70), new MatchPlayer("d", 15));

            // Act
            QuickMatchStep step = QuickMatchPlan.Decide(players, "c", "a", "not a code", Four, out string code);

            // Assert
            Assert.AreEqual(QuickMatchStep.WaitForHost, step);
            Assert.AreEqual(string.Empty, code);
        }

        [Test]
        public void HostCode_WrittenByTheOwnerOfNow_IsTheCode()
        {
            Assert.AreEqual(Code, QuickMatchPlan.HostCode(QuickMatchPlan.WriteHostCode("owner-1", Code), "owner-1"));
        }

        [Test]
        public void HostCode_LeftByAnOwnerWhoHasGone_IsNobodysMatch()
        {
            // Arrange: "owner-1" hosted and left; the service passed the lobby to "owner-2".
            string left = QuickMatchPlan.WriteHostCode("owner-1", Code);

            // Act
            string code = QuickMatchPlan.HostCode(left, "owner-2");

            // Assert
            Assert.AreEqual(string.Empty, code);
        }

        [TestCase("owner-1|")]
        [TestCase("owner-1|hello!")]
        [TestCase("owner-1|6BCD7")]
        [TestCase("owner-1|6BCD7F6BCD7F6")]
        [TestCase("owner-1|AAAAAA")]
        [TestCase("owner-1|6BCD7F|x")]
        [TestCase("6BCD7F")]
        [TestCase("owner-10|6BCD7F")]
        [TestCase("owner|6BCD7F")]
        [TestCase("")]
        [TestCase(null)]
        public void HostCode_NotTheOwnersOrNotACode_IsEmpty(string written)
        {
            Assert.AreEqual(string.Empty, QuickMatchPlan.HostCode(written, "owner-1"));
        }

        [Test]
        public void HostCode_NoOwner_IsEmpty()
        {
            Assert.AreEqual(string.Empty, QuickMatchPlan.HostCode(QuickMatchPlan.WriteHostCode(string.Empty, Code), string.Empty));
            Assert.AreEqual(string.Empty, QuickMatchPlan.HostCode("|" + Code, null));
        }

        [TestCase("6BCD7F", true)]
        [TestCase("6bcd7f", true)]
        [TestCase("6789BCDFGHJK", true)]
        [TestCase("6789BCDFGHJKL", false)]
        [TestCase("6BCD7", false)]
        [TestCase("6BCD7A", false)]
        [TestCase("6BCD 7F", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsRelayCode_SixToTwelveOfTheRelaysCharacters(string code, bool expected)
        {
            Assert.AreEqual(expected, QuickMatchPlan.IsRelayCode(code));
        }

        static readonly System.DateTime Noon = new System.DateTime(2026, 12, 2, 12, 0, 0, System.DateTimeKind.Utc);

        static OpenLobby Open(string id, int players, int secondsAfterNoon) => new OpenLobby(id, players, Noon.AddSeconds(secondsAfterNoon));

        [Test]
        public void Fuller_AloneInTheOldestLobby_MovesToTheLobbyWithMorePlayers()
        {
            // Arrange: the run of 2026-12-02 — one player alone in the oldest lobby, three in a newer one.
            OpenLobby[] open = { Open("old", 1, 0), Open("new", 3, 20) };

            // Act
            string lonely = QuickMatchPlan.Fuller(open, "old", 1);
            string three = QuickMatchPlan.Fuller(open, "new", 3);

            // Assert
            Assert.AreEqual("new", lonely);
            Assert.IsNull(three);
        }

        [Test]
        public void Fuller_EqualLobbies_TheNewerMovesToTheOlder()
        {
            // Arrange
            OpenLobby[] open = { Open("a", 2, 0), Open("b", 2, 5) };

            // Act
            string fromNewer = QuickMatchPlan.Fuller(open, "b", 2);
            string fromOlder = QuickMatchPlan.Fuller(open, "a", 2);

            // Assert
            Assert.AreEqual("a", fromNewer);
            Assert.IsNull(fromOlder);
        }

        [Test]
        public void Fuller_EqualAndOpenedTogether_TheLowerIdWins()
        {
            // Arrange
            OpenLobby[] open = { Open("b", 1, 0), Open("a", 1, 0) };

            // Act
            string fromB = QuickMatchPlan.Fuller(open, "b", 1);
            string fromA = QuickMatchPlan.Fuller(open, "a", 1);

            // Assert
            Assert.AreEqual("a", fromB);
            Assert.IsNull(fromA);
        }

        [Test]
        public void Fuller_MyLobbyNotListedYet_CountsAsTheNewest()
        {
            // Arrange: a lobby just opened may not be listed yet.
            OpenLobby[] open = { Open("other", 1, 0) };

            // Act
            string alone = QuickMatchPlan.Fuller(open, "mine", 1);
            string pair = QuickMatchPlan.Fuller(open, "mine", 2);

            // Assert
            Assert.AreEqual("other", alone);
            Assert.IsNull(pair);
        }

        [Test]
        public void Fuller_NoOtherLobby_Stays()
        {
            // Arrange
            OpenLobby[] mineOnly = { Open("mine", 2, 0) };

            // Act
            string none = QuickMatchPlan.Fuller(new OpenLobby[0], "mine", 2);
            string self = QuickMatchPlan.Fuller(mineOnly, "mine", 2);
            string nullList = QuickMatchPlan.Fuller(null, "mine", 2);

            // Assert
            Assert.IsNull(none);
            Assert.IsNull(self);
            Assert.IsNull(nullList);
        }

        [Test]
        public void Fuller_MyOwnCountWins_OverAStaleListing()
        {
            // Arrange: the listing still shows my lobby with one, but I read three in it.
            OpenLobby[] open = { Open("mine", 1, 10), Open("other", 2, 0) };

            // Act
            string choice = QuickMatchPlan.Fuller(open, "mine", 3);

            // Assert
            Assert.IsNull(choice);
        }
    }
}
