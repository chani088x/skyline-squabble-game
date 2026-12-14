#if AUTOTEST
using System.Collections;
using System.IO;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The fixes from the security audit of 2026-11-24
    /// (production/security/security-audit-2026-11-24-full.md): a name cannot carry text markup onto
    /// another player's screen (SEC-004), and a client refuses malformed states and events from its
    /// host instead of drawing from them (SEC-002). The host scenario plays an altered host through a
    /// hook that exists only in test builds.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string MarkupName = "<size=900>X";
        const string MarkupNameCleaned = "size=900X";

        partial void SelectSecurity(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "sec-names": routine = SecurityNamesScenario(); break;
                case "sec-net-host": routine = SecurityHostScenario(); break;
                case "sec-net-client": routine = SecurityClientScenario(); break;
                case "sec-save": routine = SecuritySaveScenario(); break;
                case "sec-idle-host": routine = SecurityIdleHostScenario(); break;
                case "sec-idle-client": routine = SecurityIdleClientScenario(); break;
            }
        }

        /// <summary>The save file and the record notice a value changed outside the game (SEC-001).</summary>
        IEnumerator SecuritySaveScenario()
        {
            yield return WaitSeconds(1.5f);
            AppSession app = AppSession.Current;
            app.Profile.TrainingStarted = true;
            app.Profile.Stage = 1;
            Check(SaveStore.Save(app.Profile), "the progress is saved");
            string path = SaveStore.FilePath;
            string text = File.ReadAllText(path);
            const string Marker = "\n#seal:";
            Check(text.Contains(Marker) && text.Contains("\"TrainingStarted\": true") && text.Contains("\"Stage\": 1"), "the save is readable text with a seal on its last line");
            SaveData read = SaveStore.Load();
            Check(SaveStore.LastResult == SaveLoadResult.Loaded && read.Stage == 1, "untouched, it loads: " + SaveStore.LastResult);

            // A stage typed in with a text editor.
            File.WriteAllText(path, text.Replace("\"Stage\": 1", "\"Stage\": 5"));
            read = SaveStore.Load();
            Check(SaveStore.LastResult == SaveLoadResult.Tampered && read.Stage == 0 && !read.TrainingStarted, "with one number edited it is refused and progress starts fresh: " + SaveStore.LastResult + ", stage " + read.Stage);
            Check(File.Exists(SaveStore.BackupPath) && !File.Exists(path), "the edited file is set aside, not destroyed");

            // The seal cut off, to pass the file off as one from before seals.
            File.WriteAllText(path, text.Substring(0, text.LastIndexOf(Marker, System.StringComparison.Ordinal)));
            read = SaveStore.Load();
            Check(SaveStore.LastResult == SaveLoadResult.Tampered, "with its seal cut off it is refused too: " + SaveStore.LastResult);

            // A damaged file is still a damaged file, not an edited one.
            File.WriteAllText(path, "{\"Version\": 1, \"TrainingStarted\": tr");
            SaveStore.Load();
            Check(SaveStore.LastResult == SaveLoadResult.Corrupt, "a file cut short is still reported as damaged: " + SaveStore.LastResult);

            File.WriteAllText(path, text);
            read = SaveStore.Load();
            Check(SaveStore.LastResult == SaveLoadResult.Loaded && read.Stage == 1, "put back as it was written, it loads again: " + SaveStore.LastResult);

            // The win/loss record, which is kept with the preferences.
            GameSettings settings = Flow.Settings;
            settings.Wins = 3;
            settings.Losses = 1;
            settings.Save();
            Check(GameSettings.Load().Wins == 3 && GameSettings.Load().Losses == 1, "the record is read back as saved");
            const string WinsKey = "autotest.wins";
            PlayerPrefs.SetInt(WinsKey, 99);
            PlayerPrefs.Save();
            GameSettings edited = GameSettings.Load();
            Check(edited.Wins == 0 && edited.Losses == 0 && edited.Draws == 0, "with the wins typed in by hand the record starts again: " + edited.Wins + " " + edited.Losses);
            PlayerPrefs.SetInt(WinsKey, 3);
            PlayerPrefs.Save();
            Check(GameSettings.Load().Wins == 3, "put back, it is accepted");
        }

        /// <summary>
        /// The host of a round whose opponent does nothing but flood it with name changes: the flood
        /// is turned away (SEC-008) and winning the round earns nothing (SEC-007).
        /// </summary>
        IEnumerator SecurityIdleHostScenario()
        {
            Flow.Settings.PlayerName = "host";
            yield return WaitSeconds(1.5f);
            int winsBefore = Flow.Settings.Wins;
            int roundsBefore = AppSession.Current.Achievements.Count(AchievementKind.RoundsWon);
            int slapsBefore = AppSession.Current.Achievements.Count(AchievementKind.Slaps);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => IsFighting, 60f, CheckerPhaseFighting);
            NetSession session = Flow.Session;

            yield return WaitUntil(() => session.RefusedFromClient >= 40, 15f, "the flood of name changes arrives");
            string name = Flow.DisplayName(1);
            Check(session.RefusedFromClient >= 40, "nearly all of fifty name changes sent at once were turned away: " + session.RefusedFromClient);
            Check(name == "guest" || name == "flood0", "at most one of them took effect: '" + name + "'");

            // Slap the idle opponent, then end the round: none of it may count.
            MonsterState me = SimMe;
            MonsterState foe = SimFoe;
            me.Position = foe.Position + new Vector2(Flow.Config.SlapRange - 0.8f, 0f);
            yield return WaitSeconds(0.4f);
            AimAt(foe.Position);
            yield return WaitSeconds(0.5f);
            yield return PulseSlap();
            yield return WaitSeconds(0.6f);
            Check(foe.Health < Flow.Config.MaxHealth, "the host slapped the idle opponent: health " + foe.Health);
            foe.Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round ends");
            yield return WaitSeconds(1.5f);
            Check(Latest.Winner == View.LocalSlot, "the host won the round");
            Check(!Flow.RoundCounted, "a round against an opponent who never acted does not count");
            Check(Flow.Settings.Wins == winsBefore, "the record is unchanged: " + Flow.Settings.Wins);
            Check(AppSession.Current.Achievements.Count(AchievementKind.RoundsWon) == roundsBefore
                && AppSession.Current.Achievements.Count(AchievementKind.Slaps) == slapsBefore, "and nothing went towards achievements");
            yield return Screenshot("04-round-against-idle-opponent-not-counted");
            _lookTarget = null;
            yield return WaitUntil(() => Flow.State != AppState.InSession, 30f, "the other player leaves");
        }

        /// <summary>The opponent of that host: joins, floods name changes, and otherwise does nothing.</summary>
        IEnumerator SecurityIdleClientScenario()
        {
            Flow.Settings.PlayerName = "guest";
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(1.5f);
            Flow.Session.FloodNamesForTesting(50);
            Log("sent fifty name changes in one frame");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 20f, "the host ends the round");

            // Looked at while the result is still up: the host's next round of the set follows in a few seconds.
            yield return WaitSeconds(1.5f);
            Check(Latest.MatchPhase == MatchPhase.Finished, "the result is still up");
            Check(!Flow.RoundCounted, "the loser's side does not count the round either");
            Check(Flow.Settings.Losses == 0, "no loss went on the record: " + Flow.Settings.Losses);
        }

        /// <summary>How many labels on every screen, shown or not, would treat their words as markup.</summary>
        static int LabelsWithMarkup(out string names)
        {
            int count = 0;
            names = string.Empty;
            foreach (Text label in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (label.supportRichText)
                {
                    count++;
                    names += (names.Length > 0 ? ", " : string.Empty) + label.transform.parent.name + "/" + label.name;
                }
            }

            return count;
        }

        /// <summary>A name written as markup is shown as plain words, on this machine's own screens.</summary>
        IEnumerator SecurityNamesScenario()
        {
            Flow.Settings.PlayerName = MarkupName;
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            int marked = LabelsWithMarkup(out string which);
            Check(marked <= 1, "at most the room search's own dots use markup; every other label draws its words as written: " + marked + " (" + which + ")");
            yield return StartSingleAndFight();
            yield return WaitSeconds(0.5f);
            Check(Flow.DisplayName(0) == MarkupNameCleaned, "a name written as markup loses its brackets: '" + Flow.DisplayName(0) + "'");
            string shown = HudName(View.LocalSlot);
            Check(shown.Contains(MarkupNameCleaned) && !shown.Contains("<") && !shown.Contains(">"), "the HUD shows it as plain words: '" + shown + "'");
            Text ownName = GameObject.Find("Hud_Name0").GetComponent<Text>();
            Text foeName = GameObject.Find("Hud_Name1").GetComponent<Text>();
            Check(!ownName.supportRichText && !foeName.supportRichText, "and the name labels would not obey markup if any got through");
            CheckUiFitsScreen("HUD with a markup name");
            yield return Screenshot("01-markup-name-shown-as-plain-words");

            // The result screen shows both names again.
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round ends");
            yield return WaitSeconds(1.5f);
            CheckUiFitsScreen("result with a markup name");
            yield return Screenshot("02-result-with-markup-name");
        }

        /// <summary>A host that, a moment into the round, starts sending what an altered copy could.</summary>
        IEnumerator SecurityHostScenario()
        {
            Flow.Settings.PlayerName = "host";
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => IsFighting, 60f, CheckerPhaseFighting);
            yield return WaitSeconds(2f);
            Flow.Session.SendMalformedForTesting();
            Log("sent a markup name, two malformed events and a malformed state");
            yield return WaitSeconds(1f);
            Flow.Session.SendMalformedForTesting();
            yield return WaitSeconds(2f);
            Check(IsFighting, "the host's own round goes on");

            // Stays up until the player who joined has finished looking and left.
            yield return WaitUntil(() => Flow.State != AppState.InSession, 30f, "the other player leaves");
        }

        /// <summary>The player who joined that host: nothing malformed is drawn from, and the round goes on.</summary>
        IEnumerator SecurityClientScenario()
        {
            Flow.Settings.PlayerName = "guest";
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            Check(View.LocalSlot == 1, "joined as the second player");
            NetSession session = Flow.Session;
            int refusedBefore = session.RefusedFromHost;
            Check(refusedBefore == 0, "an honest host's states and events are all accepted: " + refusedBefore + " refused so far");

            // Twice: two malformed events and one malformed state each time.
            yield return WaitUntil(() => session.RefusedFromHost >= 6, 12f, "the malformed messages arrive and are refused");
            Check(session.RefusedFromHost == 6, "exactly the malformed ones were refused: " + session.RefusedFromHost);
            Check(View.ActiveThrowCount == 0, "the throw of a building that does not exist was not drawn");
            Check(Latest.Monster(0).Held == MonsterState.NoBuilding && Latest.Monster(1).Held == MonsterState.NoBuilding, "nor the state that held one");
            yield return WaitUntil(() => Flow.DisplayName(0) == MarkupNameCleaned, 3f, "the host's new name arrives");
            Check(Flow.DisplayName(0) == MarkupNameCleaned, "the host's markup name is cleaned on this side too: '" + Flow.DisplayName(0) + "'");
            string foeShown = HudName(0);
            Check(foeShown.Contains(MarkupNameCleaned) && !foeShown.Contains("<"), "the opponent's name plate shows it as plain words: '" + foeShown + "'");
            CheckUiFitsScreen("client HUD after the malformed messages");
            yield return Screenshot("03-client-after-malformed-host-messages");

            // The round is still being received and can still be played.
            uint sequence = Latest.Sequence;
            Vector2 before = Me.Position;
            HoldMove(ViewForward);
            yield return WaitSeconds(1f);
            StopMoving();
            Check(Latest.Sequence > sequence, "states keep arriving afterwards: " + sequence + " to " + Latest.Sequence);
            Check((Me.Position - before).magnitude > 2f, "and the round can still be played: walked " + (Me.Position - before).magnitude.ToString("F1") + " m");
            Check(session.RefusedFromHost == 6, "nothing honest was refused meanwhile: " + session.RefusedFromHost);

            // Stays a little, so the host can see its own round going on before this player leaves.
            yield return WaitSeconds(5f);
        }
    }
}
#endif
