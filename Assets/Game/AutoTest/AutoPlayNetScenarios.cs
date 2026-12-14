#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Online play-throughs: two or three real processes talking over localhost.</summary>
    public sealed partial class AutoPlayDriver
    {
        const string CheckerPhaseFighting = "fighting";

        // A round is on this screen once its map stands (story 118).
        bool IsFighting => Flow.State == AppState.InSession && View.MatchShown && Latest.MatchPhase == MatchPhase.Fighting;

        void LogSync(string moment)
        {
            int standing = 0;
            int hash = 17;
            for (int i = 0; i < View.Layout.Length; i++)
            {
                if (View.IsStanding(i))
                {
                    standing++;
                    hash = unchecked((hash * 31) + i);
                }
            }

            Log("sync " + moment + " slot0=" + Latest.Monster0.Health + " slot1=" + Latest.Monster1.Health + " phase=" + Latest.MatchPhase + " winner=" + Latest.Winner + " standing=" + standing + "/" + View.Layout.Length + " hash=" + hash);
        }

        IEnumerator NetHostScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "room open");
            yield return WaitSeconds(0.3f);
            Check(GameObject.Find("Btn_LobbyLeave") != null, "the lobby is shown");
            yield return WaitSeconds(0.1f);
            yield return Screenshot("01-host-waiting");

            yield return WaitUntil(() => Flow.State == AppState.InSession && View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 40f, "countdown when the opponent arrives");
            yield return WaitUntil(() => IsFighting, 21f, CheckerPhaseFighting);
            Check(View.LocalSlot == 0, "host plays slot 0");

            // The two can start up to 220 m apart, and a monster carrying a large building along the roads is
            // slow, so the first hit can take most of a minute. This waits for it; it does not time it.
            yield return WaitUntil(() => Me.Health < Flow.Config.MaxHealth, 80f, "hit by the client's throw");
            LogSync("after first hit");
            yield return WaitSeconds(0.1f);
            yield return Screenshot("02-host-hit-by-client");

            // The client needs several throws, each a walk with a building in hand, so this waits as long
            // as a round can last rather than guessing how quick the client will be.
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, Flow.Config.MatchSeconds + 5f, "match over");
            LogSync("final");
            Check(Latest.Winner == 1, "the client won on the host's screen too");
            yield return WaitSeconds(0.4f);

            // Story 039: 0 : 1 leaves the set open, so the next round comes by itself, with no vote.
            Check(NextRoundCounting && GameObject.Find("Btn_Rematch") == null && GameObject.Find("Result_NextRound") != null, "the open set counts down to the next round on the host");
            yield return Screenshot("03-host-next-round-count");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, Flow.Config.NextRoundDelaySeconds + 18f, "the second round begins by itself");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth), "the next round restored health");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "second fight");

            // The host gives the second round away: the client takes the set, and a rematch then needs both.
            yield return WaitSeconds(1f);
            Flow.Session.Simulation.Monsters[View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set is decided");
            Check(Latest.Winner == 1 && !NextRoundCounting, "a decided set does not go on by itself");
            yield return WaitUntil(() => (Latest.RematchVotes & 2) != 0, 25f, "client asked for a rematch");
            yield return WaitSeconds(2f);
            Check(Latest.MatchPhase == MatchPhase.Finished, "one vote does not restart the match");
            yield return Screenshot("03b-host-sees-rematch-request");
            yield return ClickButton("Btn_Rematch");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, 23f, "third countdown after both voted");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth), "rematch restored health");
            Check(Flow.Session.Wins(0) == 0 && Flow.Session.Wins(1) == 0, "the rematch opens a new set");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "third fight");

            yield return WaitUntil(() => Flow.State == AppState.OpponentLeft, 30f, "opponent left notice");
            yield return WaitSeconds(0.3f);
            Check(Flow.Notice == Strings.NoticeOpponentLeft, "host is told the opponent left");
            float clockAtLeave = Latest.PhaseTimer;
            Vector2 mineAtLeave = Me.Position;
            Vector2 theirsAtLeave = Foe.Position;
            SetKey(Key.W, true);
            yield return WaitSeconds(1f);
            SetKey(Key.W, false);
            Check(Flow.Session.Halted && Mathf.Approximately(clockAtLeave, Latest.PhaseTimer) && Me.Position == mineAtLeave && Foe.Position == theirsAtLeave,
                "the match stops when the opponent leaves: clock " + clockAtLeave.ToString("F2") + " -> " + Latest.PhaseTimer.ToString("F2"));
            Check(GameObject.Find("Btn_NoticeMenu") != null, "host can leave from the notice");
            yield return Screenshot("05-host-opponent-left");
            yield return ClickButton("Btn_NoticeMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && IsShown("Menu"), 8f, "back at the menu");
        }

        IEnumerator NetClientScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Check(View.LocalSlot == 1, "client plays slot 1");

            yield return PlayToWin();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 10f, "match over");
            LogSync("final");
            Check(Latest.Winner == View.LocalSlot, "the client's inputs won through the server");
            yield return WaitSeconds(0.4f);

            // Story 039: the set is open, so the host's count to the next round shows here too.
            Check(NextRoundCounting && GameObject.Find("Btn_Rematch") == null && GameObject.Find("Result_NextRound") != null, "the open set counts down to the next round on the client");
            yield return Screenshot("04-client-next-round-count");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, Flow.Config.NextRoundDelaySeconds + 20f, "the second round begins by itself");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth), "the next round restored health");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "second fight");

            // The host gives this round away, which decides the set: now a rematch is asked for.
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 30f, "the second round ends");
            Check(Latest.Winner == View.LocalSlot, "the client takes the set");
            yield return WaitSeconds(0.6f);
            yield return ClickButton("Btn_Rematch");
            yield return WaitSeconds(0.5f);
            Check(Latest.MatchPhase == MatchPhase.Finished, "the rematch waits for the host");
            Check((Latest.RematchVotes & 2) != 0, "the vote reached the server");
            yield return Screenshot("04b-client-waiting-for-host");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, 30f, "third countdown");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth), "rematch restored health");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "third fight");
            yield return WaitSeconds(2f);
            Log("client leaves in the middle of the match");
        }

        IEnumerator NetHostLeavesScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "host back at the menu");
            yield return WaitSeconds(2f);
        }

        IEnumerator NetClientStaysScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitUntil(() => Flow.State == AppState.Menu, 30f, "client returned to the menu");
            yield return WaitSeconds(0.3f);
            Check(Flow.Notice == Strings.NoticeHostLeft, "client is told the room closed: " + Flow.Notice);
            yield return Screenshot("06-client-room-closed");
        }

        IEnumerator NetWaitHostScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            float linger = float.TryParse(Arg("--linger"), out float parsed) ? parsed : 20f;
            yield return WaitSeconds(linger);
        }

        IEnumerator NetIdleClientScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => IsFighting, 30f, CheckerPhaseFighting);
            float linger = float.TryParse(Arg("--linger"), out float parsed) ? parsed : 10f;
            yield return WaitSeconds(linger);
        }

        IEnumerator NetRejectedScenario(string expectedNotice, string screenshot)
        {
            yield return WaitSeconds(1.5f);
            if (Arg("--protocol") != null)
            {
                Flow.Launcher.SetProtocolVersionForTesting(ushort.Parse(Arg("--protocol")));
            }

            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.State == AppState.Menu && !string.IsNullOrEmpty(Flow.Notice), 20f, "refused and back at the menu");
            yield return WaitSeconds(0.3f);
            Check(Flow.Notice == expectedNotice, "player sees: " + Flow.Notice);
            Check(IsShown("Menu"), "menu is usable again");
            yield return Screenshot(screenshot);
        }

        IEnumerator NetUnreachableScenario()
        {
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.State == AppState.Connecting, 3f, "connecting screen");
            yield return WaitSeconds(0.3f);
            yield return Screenshot("07-connecting");
            yield return WaitUntil(() => Flow.State == AppState.Menu && !string.IsNullOrEmpty(Flow.Notice), 20f, "failed and back at the menu");
            yield return WaitSeconds(0.3f);
            Check(Flow.Notice == Strings.NoticeJoinFailed, "player sees: " + Flow.Notice);
            yield return Screenshot("08-join-failed");
        }

        IEnumerator DrawOnScreenScenario()
        {
            // Two monsters standing still to the end: the sea (story 084) would hurt whichever stands outside its
            // circle, and the match would not be a draw.
            Flow.Config.SeaZone = false;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 25f, CheckerPhaseFighting);
            yield return WaitSeconds(0.25f);
            yield return Screenshot("10-go-banner");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, Flow.Config.MatchSeconds + 5f, "time up");
            yield return WaitSeconds(0.4f);
            Check(Latest.Winner == MatchRules.Draw, "equal health at time up is a draw");
            Check(FindAnyObjectByType<SkylineSquabble.Presentation.AudioDirector>().TimesPlayed(SkylineSquabble.Presentation.AudioDirector.Cue.Draw) > 0, "draw jingle played");
            yield return Screenshot("11-result-draw");
        }

        IEnumerator DuelScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 25f, CheckerPhaseFighting);
            float started = Time.realtimeSinceStartup;

            // The bot never dodges and is often interrupted while grabbing; that is normal play here.
            _tolerateTimeouts = true;
            yield return PlayToWin();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, Flow.Config.MatchSeconds + 5f, "match over");
            float elapsed = Time.realtimeSinceStartup - started;
            Log("duel winner=" + Latest.Winner + " local=" + View.LocalSlot + " me=" + Me.Health + " ai=" + Foe.Health + " seconds=" + elapsed.ToString("F1"));
            Check(Latest.MatchPhase == MatchPhase.Finished, "a match against the active AI runs to a result");
        }
    }
}
#endif
