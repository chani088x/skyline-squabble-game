#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 051: the result leaves its middle to the winner; the ranking and the experience the round
    /// brought are in a window opened by "결과 보기". Experience is saved, and the battle pass shows it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // A round won with no hit and no slap: playing it and winning it.
        static int BareWin => PlayerExperience.ForPlaying + PlayerExperience.ForWinning;

        IEnumerator ResultDetailsScenario()
        {
            yield return StartPassiveSingle();
            GameUI ui = Ui;
            int before = Flow.Settings.Experience;
            Check(before == 0, "a fresh player has no experience: " + before);

            HoldResults(ResultHoldSeconds);
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won");
            yield return WaitSeconds(1f);

            // Story 053: between rounds of the open set the foot holds only the count to the next round, in
            // the middle; no table over the winner. The round's experience is kept all the same.
            Check(IsShown("Result_NextRound") && GameObject.Find("Btn_ResultDetails") == null && GameObject.Find("Btn_ToMenu") == null && GameObject.Find("Btn_Rematch") == null,
                "between rounds the result holds only the count to the next round");
            Check(Mathf.Abs(ScreenRect("Result_NextRound").center.x - (Screen.width * 0.5f)) < 2f, "in the middle of its foot");
            Check(!ui.ResultDetailsOpen && GameObject.Find("Result_Plate") == null && GameObject.Find("Result_Score") == null, "the ranking is not on the result itself");
            MatchStatLine first = View.Stats.Of(View.LocalSlot);
            int firstEarned = PlayerExperience.Earned(true, first.ThrowHits, first.Slaps);
            Check(ui.ExperienceGained == firstEarned && firstEarned == BareWin && Flow.Settings.Experience == before + firstEarned,
                "a bare win brings playing and winning, added to the total: " + ui.ExperienceGained + ", " + Flow.Settings.Experience);
            CheckUiFitsScreen("result between rounds");
            yield return Screenshot("01-result-next-round");

            // The second win takes the set: the foot holds only "결과 보기", in the middle.
            int afterOne = Flow.Settings.Experience;
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "second round");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set won");
            yield return WaitSeconds(1f);
            Check(GameObject.Find("Result_NextRound") == null && GameObject.Find("Btn_ToMenu") == null && GameObject.Find("Btn_Rematch") == null && IsShown("Btn_ResultDetails"),
                "with the set's winner the result holds only 결과 보기");
            Check(Mathf.Abs(ScreenRect("Btn_ResultDetails").center.x - (Screen.width * 0.5f)) < 2f, "in the middle of its foot");
            CheckUiFitsScreen("result of the set");
            yield return Screenshot("01b-result-set-winner");

            // The window: the ranking, the experience, and the ways on.
            yield return ClickButton("Btn_ResultDetails");
            yield return WaitSeconds(0.3f);
            Check(ui.ResultDetailsOpen && GameObject.Find("Result_Plate") != null && GameObject.Find("Result_Experience") != null, "결과 보기 opens the ranking with the experience under it");
            MatchStatLine mine = View.Stats.Of(View.LocalSlot);
            int earned = PlayerExperience.Earned(true, mine.ThrowHits, mine.Slaps);
            int total = Flow.Settings.Experience;
            Check(ui.ExperienceGained == earned && earned == BareWin, "a bare win brings playing and winning: " + ui.ExperienceGained + " of " + earned);
            Check(total == afterOne + earned, "and it is added to the total: " + total);
            Check(UiText("Result_ExperienceEarned") == string.Format(Strings.ExperienceEarnedFormat, earned), "the window says how much: " + UiText("Result_ExperienceEarned"));
            string lines = UiText("Result_ExperienceLines");
            Check(lines.Contains(string.Format(Strings.ExperiencePlayingFormat, PlayerExperience.ForPlaying)) && lines.Contains(string.Format(Strings.ExperienceWinFormat, PlayerExperience.ForWinning)), "and what for: " + lines);
            Check(UiText("Result_Level") == string.Format(Strings.LevelFormat, PlayerExperience.LevelOf(total)) && UiText("Result_ExperienceNumbers") == string.Format(Strings.ExperienceProgressFormat, PlayerExperience.IntoLevel(total), PlayerExperience.PerLevel),
                "with the level and how far into it: " + UiText("Result_Level") + ", " + UiText("Result_ExperienceNumbers"));
            Check(ResultScore().Contains("2 : 0") && IsShown("Result_StatsGroup0") && IsShown("Result_StatsGroup1") && !IsShown("Result_LevelUp"), "the ranking is in the window, and no level was reached");

            // Story 053: the main menu at the left of its foot, the rematch at the right, clear of the tables.
            Rect table = ScreenRect("Result_Plate");
            Rect experience = ScreenRect("Result_Experience");
            Rect toMenu = ScreenRect("Btn_ToMenu");
            Rect rematch = ScreenRect("Btn_Rematch");
            Check(IsShown("Btn_ToMenu") && IsShown("Btn_Rematch") && toMenu.xMax < Mathf.Min(table.xMin, experience.xMin) && rematch.xMin > Mathf.Max(table.xMax, experience.xMax)
                && Mathf.Abs(toMenu.center.y - rematch.center.y) < 1f && toMenu.yMax < experience.yMax,
                "the window holds the main menu at the left of its foot and the rematch at the right: " + toMenu + ", " + rematch);
            Check(ButtonText("Btn_ToMenu") == Strings.MainMenu, "the way out names the main menu: " + ButtonText("Btn_ToMenu"));
            CheckUiFitsScreen("result window");
            yield return Screenshot("02-result-window");

            // Escape shuts the window, not the round.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(!ui.ResultDetailsOpen && IsShown("Btn_ResultDetails") && !IsShown("Btn_CloseSettings"), "Escape shuts the window and leaves the result");

            // Its back arrow does too; the rematch starts a new set and puts it away.
            yield return ClickButton("Btn_ResultDetails");
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_CloseResultDetails");
            yield return WaitSeconds(0.2f);
            Check(!ui.ResultDetailsOpen, "the back arrow shuts it");
            yield return ClickButton("Btn_ResultDetails");
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_Rematch");
            yield return WaitUntil(() => IsFighting, 12f, "the new set");
            Check(!ui.ResultDetailsOpen && !IsShown("ResultDetails") && Flow.Session.Wins(View.LocalSlot) == 0, "the rematch starts a new set and puts the window away");

            // Each round adds again; the new set won, the window's main menu goes home.
            int afterTwo = Flow.Settings.Experience;
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won again");
            yield return WaitSeconds(0.5f);
            Check(Flow.Settings.Experience == afterTwo + ui.ExperienceGained && ui.ExperienceGained >= BareWin, "the next round adds its own: " + Flow.Settings.Experience);
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the new set's second round");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the new set won");
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Btn_ResultDetails");
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == SkylineSquabble.App.AppState.Menu, 6f, "menu");

            // The battle pass shows the level and the bar from the same total.
            yield return ClickButton("Btn_BattlePass");
            yield return WaitSeconds(0.4f);
            total = Flow.Settings.Experience;
            Check(UiText("Pass_Level") == string.Format(Strings.LevelFormat, PlayerExperience.LevelOf(total)) && UiText("Pass_Experience") == string.Format(Strings.ExperienceProgressFormat, PlayerExperience.IntoLevel(total), PlayerExperience.PerLevel),
                "the battle pass shows the level and the experience: " + UiText("Pass_Level") + ", " + UiText("Pass_Experience"));
            Check(IsShown("Pass_Soon"), "its rewards are still not ready");
            yield return Screenshot("03-battle-pass-level");
            yield return ClickButton("Btn_CloseBattlePass");
            Flow.Settings.Save();
            Log("experience saved: " + total);
        }

        IEnumerator ResultDetailsLoadScenario()
        {
            yield return WaitSeconds(1f);
            int total = Flow.Settings.Experience;
            Check(total >= BareWin * 2, "the experience survived the restart: " + total);
            yield return ClickButton("Btn_BattlePass");
            yield return WaitSeconds(0.4f);
            Check(UiText("Pass_Experience") == string.Format(Strings.ExperienceProgressFormat, PlayerExperience.IntoLevel(total), PlayerExperience.PerLevel), "and the battle pass shows it: " + UiText("Pass_Experience"));
        }
    }
}
#endif
