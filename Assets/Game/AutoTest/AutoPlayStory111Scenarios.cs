#if AUTOTEST
using System.Collections;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// <c>hit-numbers</c> (story 111, the feedback session's 2026-12-06 item 4): the number over the opponent the
    /// player slaps is yellow, the number over the player the opponent slaps is red, and with the colour assist on,
    /// violet; a picture of each.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float HitNumberAhead = 6f;

        static bool SameColour(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
        }

        IEnumerator HitNumbersScenario()
        {
            AiBrain brain = null;
            Flow.AiCreated += created => brain = created;
            yield return StartPassiveSingle();
            Check(brain != null, "the opponent's brain is at hand");
            Flow.Config.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            View.EventRaised += RecordHit;
            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();
            bool assist = Flow.Settings.ColorAssist;

            foreach (bool colourAssist in new[] { false, true })
            {
                Flow.Settings.ColorAssist = colourAssist;
                string with = colourAssist ? "-colour-assist" : string.Empty;

                // The player slaps the opponent: yellow over the opponent.
                yield return HoldForASlap(stand, stand + (ahead * HitNumberAhead), 1.2f);
                AimAt(SimFoe.Position);
                yield return WaitSeconds(0.3f);
                int before = _hitsSeen;
                yield return PulseSlap();
                yield return WaitUntil(() => _hitsSeen > before, 2f, "the player's slap lands");
                Color dealt = Ui.LastHitNumberColour;
                Log("[hit-numbers] dealt" + with + ": hit on " + _lastHit.Monster + " by " + _lastHit.Other + ", colour " + dealt + ", numbers up " + Ui.VisiblePopups);
                Check(_lastHit.Monster == 1 - View.LocalSlot && _lastHit.Other == View.LocalSlot, "the player hurt the opponent");
                Check(SameColour(dealt, HitNumbers.DealtColour), "what the player deals is yellow" + with + ": " + dealt);
                yield return WaitSeconds(0.12f);
                Check(Ui.VisiblePopups > 0, "the number is up");
                yield return Screenshot((colourAssist ? "03" : "01") + "-dealt-yellow" + with);

                // The opponent slaps the player: red (violet with the colour assist) over the player.
                yield return HoldForASlap(stand, stand + (ahead * HitNumberAhead), 0.8f);
                before = _hitsSeen;
                brain.Passive = false;
                float until = Time.realtimeSinceStartup + 6f;
                while (Time.realtimeSinceStartup < until && !(_hitsSeen > before && _lastHit.Monster == View.LocalSlot))
                {
                    SimMe.Position = stand;
                    SimMe.Knockback = Vector2.zero;
                    Place(1 - View.LocalSlot, stand + (ahead * HitNumberAhead), -ahead);
                    yield return null;
                }

                brain.Passive = true;
                Color taken = Ui.LastHitNumberColour;
                Color expected = colourAssist ? HitNumbers.TakenAssistedColour : HitNumbers.TakenColour;
                Log("[hit-numbers] taken" + with + ": hit on " + _lastHit.Monster + " by " + _lastHit.Other + ", colour " + taken + ", numbers up " + Ui.VisiblePopups);
                Check(_hitsSeen > before && _lastHit.Monster == View.LocalSlot && _lastHit.Other == 1 - View.LocalSlot, "the opponent hurt the player");
                Check(SameColour(taken, expected), "what the player takes is " + (colourAssist ? "violet" : "red") + ": " + taken);
                yield return WaitSeconds(0.12f);
                Check(Ui.VisiblePopups > 0, "the number is up");
                yield return Screenshot((colourAssist ? "04" : "02") + "-taken-" + (colourAssist ? "violet" : "red") + with);
                SimMe.Health = Flow.Config.MaxHealth;
            }

            Flow.Settings.ColorAssist = assist;
            View.EventRaised -= RecordHit;
            _lookTarget = null;
        }
    }
}
#endif
