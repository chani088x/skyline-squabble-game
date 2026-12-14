using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 114 (feedback 2026-12-06): once the local monster is down in a game of three or four, the view follows
    /// the monster that knocked it out, or the standing one nearest where it fell when nothing of the sort did it.
    /// The player steps through the standing monsters; when the one followed falls the view moves on; when the round
    /// ends, or in a game of two, nothing is followed.
    /// </summary>
    public sealed class SpectatingTests : SimulationTestBase
    {
        /// <summary>The local monster's seat.</summary>
        const int Self = 0;

        /// <summary>Where the local monster falls: the others are placed round it.</summary>
        static readonly Vector2 Fell = new Vector2(0f, 0f);

        Spectating _watch;
        MonsterInput[] _inputs;

        MonsterState Me => Sim.Monsters[Self];

        /// <summary>A new match of <paramref name="players"/> past its countdown, the others round the local monster.</summary>
        void Arena(int players)
        {
            Sim = new GameSimulation(Config, 12345, players);
            Assert.IsTrue(Sim.BeginMatch());
            RunSeconds(Config.CountdownSeconds + Step);
            Assert.AreEqual(MatchPhase.Fighting, Sim.Phase);
            Sim.ClearEvents();
            _inputs = new MonsterInput[players];
            _watch = new Spectating();
            Me.Position = Fell;
            for (int slot = 1; slot < players; slot++)
            {
                // Seat 1 nearest, then each further out, all on a line east of the local one.
                Sim.Monsters[slot].Position = Fell + new Vector2(slot * 8f, 0f);
            }
        }

        /// <summary>Hands the step's blows to the view, as the screen hears of them, and has it decide.</summary>
        int Watch(int step = 0)
        {
            foreach (SimEvent simEvent in Sim.Events)
            {
                if (simEvent.Kind == SimEventKind.MonsterHit || simEvent.Kind == SimEventKind.HazardHit)
                {
                    _watch.NoteHit(simEvent.Monster, simEvent.Kind == SimEventKind.HazardHit ? Spectating.Nobody : simEvent.Other, simEvent.Value2, Self);
                }
            }

            Sim.ClearEvents();
            return _watch.Update(Snapshot.From(Sim, 1, 0, 0), Self, step);
        }

        void TickAll()
        {
            Sim.Tick(Step, _inputs);
            System.Array.Clear(_inputs, 0, _inputs.Length);
        }

        /// <summary>The local monster goes down with nothing that hits it: as the sea takes the last of its health.</summary>
        void FallWithNoBlow()
        {
            Me.Health = 0f;
            TickAll();
        }

        [Test]
        public void Knockout_ByAMonster_FollowsTheKnocker()
        {
            // Arrange: seat 1 stands nearer the local monster than seat 2, which slaps it from in front.
            Arena(3);
            MonsterState knocker = Sim.Monsters[2];
            Sim.Monsters[1].Position = Fell + new Vector2(-3.2f, 0f);
            knocker.Position = Fell + new Vector2(3.5f, 0f);
            knocker.Facing = Vector2.left;
            Me.Health = 1f;
            Assert.That(_watch.Update(Snapshot.From(Sim, 1, 0, 0), Self, 0), Is.EqualTo(Spectating.Nobody), "standing, the view is its own");

            // Act
            _inputs[2] = new MonsterInput { Slap = true, Aim = Fell };
            TickAll();
            int watched = Watch();

            // Assert
            Assert.That(Me.Health, Is.EqualTo(0f), "the slap knocked it out");
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Fighting), "two still fight");
            Assert.That(watched, Is.EqualTo(2), "the one that knocked it out, not the nearest");
        }

        [Test]
        public void Knockout_ByATankShell_FollowsTheNearestStanding()
        {
            // Arrange: seat 2 hit it a moment before; a shell from the defence takes the rest.
            Arena(3);
            Sim.Monsters[1].Position = Fell + new Vector2(0f, 5f);
            Sim.Monsters[2].Position = Fell + new Vector2(9f, 0f);
            _watch.NoteHit(Self, 2, 4f, Self);

            // Act
            Assert.IsTrue(Sim.ApplyHazardHit(Self, Config.MaxHealth * 2f, Fell + Vector2.right));
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(1), "a tank is no monster: the nearest standing one");
        }

        [Test]
        public void Knockout_WithNoBlow_FollowsTheNearestStanding()
        {
            // Arrange: seat 2 nearer this time.
            Arena(4);
            Sim.Monsters[1].Position = Fell + new Vector2(12f, 0f);
            Sim.Monsters[2].Position = Fell + new Vector2(0f, -6f);
            Sim.Monsters[3].Position = Fell + new Vector2(-9f, 0f);

            // Act
            FallWithNoBlow();
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(2));
        }

        [Test]
        public void Knockout_ByOneAlreadyDown_FollowsTheNearestStanding()
        {
            // Arrange: seat 3's last throw lands after seat 3 itself is down.
            Arena(4);
            Sim.Monsters[3].Health = 0f;
            Sim.Monsters[1].Position = Fell + new Vector2(10f, 0f);
            Sim.Monsters[2].Position = Fell + new Vector2(5f, 0f);

            // Act
            FallWithNoBlow();
            _watch.NoteHit(Self, 3, 0f, Self);
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(2));
        }

        [Test]
        public void StillStanding_FollowsNobody()
        {
            // Arrange
            Arena(3);
            Me.Health = 3f;

            // Act
            TickAll();
            int watched = Watch(1);

            // Assert
            Assert.That(watched, Is.EqualTo(Spectating.Nobody));
            Assert.IsFalse(_watch.Active);
        }

        [Test]
        public void GameOfTwo_FollowsNobody()
        {
            // Arrange: a state drawn as the local monster's health reaches zero, the round not yet called.
            Arena(2);
            Me.Health = 0f;

            // Act
            int watched = _watch.Update(Snapshot.From(Sim, 1, 0, 0), Self, 0);

            // Assert
            Assert.That(watched, Is.EqualTo(Spectating.Nobody), "falling ends a game of two");
        }

        [Test]
        public void Step_GoesThroughTheStandingOnly_ForwardAndBack()
        {
            // Arrange: of four, seat 2 is down too; the view starts on seat 1, the nearest.
            Arena(4);
            Sim.Monsters[2].Health = 0f;
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(1));

            // Act and Assert
            Assert.That(Watch(1), Is.EqualTo(3), "next: past the one down");
            Assert.That(Watch(1), Is.EqualTo(1), "and round again");
            Assert.That(Watch(-1), Is.EqualTo(3), "back");
            Assert.That(Watch(-1), Is.EqualTo(1));
            Assert.That(Watch(), Is.EqualTo(1), "no press, no change");
        }

        [Test]
        public void FollowedFalls_MovesOnToTheNextStanding()
        {
            // Arrange
            Arena(4);
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(1));

            // Act
            Sim.Monsters[1].Health = 0f;
            TickAll();
            int watched = Watch();

            // Assert
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Fighting));
            Assert.That(watched, Is.EqualTo(2));
        }

        [Test]
        public void RoundOver_FollowsNobody()
        {
            // Arrange
            Arena(3);
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(1));

            // Act: the one followed falls too, and the last one standing wins.
            Sim.Monsters[1].Health = 0f;
            TickAll();
            int watched = Watch(1);

            // Assert
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Finished));
            Assert.That(watched, Is.EqualTo(Spectating.Nobody), "the winner view takes over");
        }

        [Test]
        public void KnockoutHeardAfterTheFall_TurnsToTheKnocker()
        {
            // Arrange: a guest's screen sees the fall first; seat 1 is the nearer.
            Arena(3);
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(1));

            // Act: then hears it was seat 2's slap.
            _watch.NoteHit(Self, 2, 0f, Self);
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(2));
        }

        [Test]
        public void PlayerStepped_KnockoutHeardLater_KeepsTheirChoice()
        {
            // Arrange: of four, the player has stepped on before hearing who did it.
            Arena(4);
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(1));
            Assert.That(Watch(1), Is.EqualTo(2));

            // Act
            _watch.NoteHit(Self, 3, 0f, Self);
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(2));
        }

        [Test]
        public void NextRound_ForgetsTheKnocker()
        {
            // Arrange: knocked out by seat 2 in one round.
            Arena(3);
            _watch.NoteHit(Self, 2, 0f, Self);
            FallWithNoBlow();
            Assert.That(Watch(), Is.EqualTo(2));

            // Act: seat 1 falls too and seat 2 wins; then a new round's countdown, and a fall to the sea with seat 1 nearer.
            Sim.Monsters[1].Health = 0f;
            TickAll();
            Assert.That(Sim.Phase, Is.EqualTo(MatchPhase.Finished));
            Assert.IsTrue(Sim.BeginMatch());
            Assert.That(Watch(), Is.EqualTo(Spectating.Nobody), "the countdown has nothing to follow");
            RunSeconds(Config.CountdownSeconds + Step);
            Me.Position = Fell;
            Sim.Monsters[1].Position = Fell + new Vector2(4f, 0f);
            Sim.Monsters[2].Position = Fell + new Vector2(12f, 0f);
            FallWithNoBlow();
            int watched = Watch();

            // Assert
            Assert.That(watched, Is.EqualTo(1));
        }

        [Test]
        public void Changes_CountsEachNewMonsterFollowed()
        {
            // Arrange
            Arena(4);
            FallWithNoBlow();
            Watch();
            int first = _watch.Changes;

            // Act
            Watch(1);
            Watch();
            Watch(1);

            // Assert
            Assert.That(first, Is.EqualTo(1), "the first one followed");
            Assert.That(_watch.Changes, Is.EqualTo(3), "and one for each step");
        }
    }
}
