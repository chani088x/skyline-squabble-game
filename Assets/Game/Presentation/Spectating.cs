using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Story 114 (feedback 2026-12-06): which monster the view follows once the local one is down in a game of three
    /// or four, while the rest fight on. From the moment it falls the view goes to the monster that knocked it out;
    /// knocked out by something that is no monster (the sea, a tank) or by one already down, to the standing monster
    /// nearest where it fell. The player steps through the standing monsters, forward and back, and when the one
    /// followed falls the view moves on to the next. When the round ends it stops: the winner view takes over.
    /// Only this screen's view changes; the game itself is not told.
    /// </summary>
    public sealed class Spectating
    {
        /// <summary>No monster: the view follows the local one.</summary>
        public const int Nobody = -1;

        /// <summary>Fewer than this many in the game, the round ends when the local monster falls: nothing to watch.</summary>
        const int FewestToWatch = 3;

        int _knockedOutBy = Nobody;
        bool _knockoutNoted;
        bool _settled;

        /// <summary>The monster the view follows in place of the local one, or <see cref="Nobody"/>.</summary>
        public int Watched { get; private set; } = Nobody;

        /// <summary>True while the local monster is down and the view follows another.</summary>
        public bool Active => Watched != Nobody;

        /// <summary>Counts each time the view went to another monster, so the screen can show the new one's name.</summary>
        public int Changes { get; private set; }

        /// <summary>
        /// A blow landed (a monster's or the world's, <paramref name="attacker"/> <see cref="Nobody"/>). The one that
        /// took the local monster's last health is remembered; a down monster takes no more blows, so the first such
        /// blow of a round is the one.
        /// </summary>
        public void NoteHit(int victim, int attacker, float healthAfter, int self)
        {
            if (victim != self || healthAfter > 0f || _knockoutNoted)
            {
                return;
            }

            _knockoutNoted = true;
            _knockedOutBy = attacker >= 0 && attacker != self ? attacker : Nobody;
        }

        /// <summary>A new round, or another seat: nothing followed and nobody remembered.</summary>
        public void Forget()
        {
            Watched = Nobody;
            _knockedOutBy = Nobody;
            _knockoutNoted = false;
            _settled = false;
        }

        /// <summary>
        /// Decides the monster to follow in this frame. <paramref name="step"/> is the player's press: 1 the next
        /// standing monster, -1 the one before, 0 none.
        /// </summary>
        /// <returns><see cref="Watched"/>.</returns>
        public int Update(in Snapshot frame, int self, int step)
        {
            int count = frame.MonsterCount;
            if (frame.MatchPhase == MatchPhase.Countdown)
            {
                Forget();
                return Watched;
            }

            bool down = self >= 0 && self < count && frame.Monster(self).Health <= 0f;
            if (frame.MatchPhase != MatchPhase.Fighting || count < FewestToWatch || !down)
            {
                Watched = Nobody;
                return Watched;
            }

            if (!Active)
            {
                Follow(Standing(in frame, self, _knockedOutBy) ? _knockedOutBy : Nearest(in frame, self));
            }
            else if (!_settled && _knockedOutBy != Watched && Standing(in frame, self, _knockedOutBy))
            {
                // On a guest's screen the blow can be heard of a moment after the fall is seen.
                Follow(_knockedOutBy);
            }
            else if (!Standing(in frame, self, Watched))
            {
                _settled = true;
                Follow(Beside(in frame, self, Watched, 1));
            }

            if (Active && step != 0)
            {
                _settled = true;
                Follow(Beside(in frame, self, Watched, step > 0 ? 1 : -1));
            }

            _settled |= Active && Watched == _knockedOutBy;
            return Watched;
        }

        void Follow(int slot)
        {
            if (slot == Nobody || slot == Watched)
            {
                return;
            }

            Watched = slot;
            Changes++;
        }

        static bool Standing(in Snapshot frame, int self, int slot)
        {
            return slot >= 0 && slot < frame.MonsterCount && slot != self && frame.Monster(slot).Health > 0f;
        }

        /// <summary>The standing monster nearest where the local one lies, or <see cref="Nobody"/>.</summary>
        static int Nearest(in Snapshot frame, int self)
        {
            Vector2 fell = frame.Monster(self).Position;
            int best = Nobody;
            float bestDistance = float.MaxValue;
            for (int slot = 0; slot < frame.MonsterCount; slot++)
            {
                if (!Standing(in frame, self, slot))
                {
                    continue;
                }

                float distance = (frame.Monster(slot).Position - fell).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = slot;
                }
            }

            return best;
        }

        /// <summary>The first standing monster after <paramref name="from"/> in seat order, going round; <see cref="Nobody"/> when none stands.</summary>
        static int Beside(in Snapshot frame, int self, int from, int direction)
        {
            int count = frame.MonsterCount;
            for (int i = 1; i <= count; i++)
            {
                int slot = ((from + (direction * i)) % count + count) % count;
                if (Standing(in frame, self, slot))
                {
                    return slot;
                }
            }

            return Nobody;
        }
    }
}
