#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 037: the opening plays when the game is launched, and the four small buttons at the foot
    /// of the menu (opening, credits, language, quit) live in the settings window. The launch scenarios
    /// are run with "opening=on"; every other scenario starts on the menu with the opening left out.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The loading screen lifts in a quarter of a second after the world is ready; a start that was
        // not held behind it would already be that far in when the menu scene is first seen.
        const float HeldStartTolerance = 0.12f;

        static readonly string[] MovedMenuButtons = { "Btn_Intro", "Btn_Credits", "Btn_Language", "Btn_Quit" };

        partial void SelectStory037(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "opening-start": routine = OpeningStartScenario(); break;
                case "opening-start-touch": routine = OpeningStartTouchScenario(); break;
                case "settings-quit": routine = SettingsQuitScenario(); break;
            }
        }

        /// <summary>What a launch looks like before anything is pressed: the opening, from its first frame.</summary>
        IEnumerator CheckOpeningAtLaunch()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            Check(cutscene != null && cutscene.IsPlaying && cutscene.StartedAtLaunch, "the launch opens with the cutscene");
            if (cutscene == null)
            {
                yield break;
            }

            float firstSeenAt = cutscene.Elapsed;
            Check(firstSeenAt >= 0f && firstSeenAt < HeldStartTolerance, "it waited on its first frame behind the loading screen: " + firstSeenAt.ToString("F2") + " s in when the screen lifted");
            // The cutscene notices the screen has lifted in its own next update.
            yield return null;
            yield return null;
            Check(!cutscene.HeldForLoading, "and runs once the screen is gone");
            Check(!IsShown("Menu") && IsShown("CutsceneScreen"), "the menu waits behind it");
            yield return WaitUntil(() => cutscene.Elapsed > 1f, 4f, "a second in");
            Check(cutscene.Elapsed > 0.8f, "the timeline moves on: " + cutscene.Elapsed.ToString("F2"));
        }

        IEnumerator OpeningStartScenario()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            yield return CheckOpeningAtLaunch();
            Check(UiText("Cutscene_Skip") == string.Format(Strings.SkipHintFormat, "Esc"), "the skip line names the key: " + UiText("Cutscene_Skip"));
            yield return WaitUntil(() => cutscene.Elapsed > 2.4f, 4f, "the first shot");
            yield return Screenshot("01-opening-at-launch");

            yield return PulseKey(Key.Escape);
            yield return null;
            Check(!cutscene.IsPlaying && cutscene.SkippedCount == 1, "Esc skips it");
            yield return WaitSeconds(0.4f);
            // Story 130: skipped or run out, the opening's last scene stays as the title's, whatever the driver
            // passed before it.
            Check(cutscene.Looping && Ui.TitleOpen && IsShown("Btn_Start") && !IsShown("Btn_CloseSettings"), "the title comes up over the opening's last scene, with nothing opened by the same press");
            Flow.DismissTitle();
            yield return WaitSeconds(0.8f);

            // The foot of the menu is bare: the four small buttons moved into the settings window.
            foreach (string name in MovedMenuButtons)
            {
                Check(GameObject.Find(name) == null, name + " is no longer on the menu");
            }

            CheckUiFitsScreen("menu without the bottom row");
            yield return Screenshot("02-menu-without-bottom-row");

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return CheckMovedButtonsInSettings(true);
            CheckUiFitsScreen("settings with the moved buttons");
            yield return Screenshot("03-settings-on-the-menu");

            // The credits go back to the settings they came from.
            yield return ClickButton("Btn_SettingsCredits");
            yield return WaitSeconds(0.3f);
            Check(IsShown("CreditsCard") && !IsShown("Btn_CloseSettings"), "the credits open from the settings");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(!IsShown("CreditsCard") && IsShown("Btn_CloseSettings"), "Esc on the credits goes back to the settings");

            // Watching it again from the settings.
            yield return ClickButton("Btn_SettingsIntro");
            // Its city is loaded for it first, behind the loading screen (story 118).
            yield return WaitUntil(() => cutscene.IsPlaying && !AppSession.Current.Covered, 30f, "the opening plays again from the settings");
            Check(!cutscene.StartedAtLaunch || cutscene.PlayCount == 2, "this time the player started it: played " + cutscene.PlayCount + " times");
            Check(!IsShown("Btn_CloseSettings") && !IsShown("Menu"), "the settings and the menu step aside for it");
            yield return WaitUntil(() => cutscene.Elapsed > 1f, 4f, "a second in");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.4f);
            Check(!cutscene.IsPlaying && cutscene.Looping && Ui.TitleOpen, "skipped, it stops on its last scene, the title's (story 130)");

            // A second load of the menu scene in the same run does not open with it again.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsLanguage");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the scene reloads for the new language");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && Flow.Cutscene != null, 40f, "the menu scene is back");
            yield return WaitSeconds(2f);
            Check(!Flow.Cutscene.IsPlaying && Flow.Cutscene.PlayCount == 0, "the reload goes straight to the menu: the opening is once a launch");
            Check((IsShown("Menu") || Ui.TitleOpen) && ButtonText("Btn_Single") == "Single Player", "the English menu is up");
            yield return Screenshot("04-menu-after-reload-no-opening");
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return CheckMovedButtonsInSettings(true);
            Check(ButtonText("Btn_SettingsIntro") == "Watch Intro" && ButtonText("Btn_SettingsQuit") == "Quit Game", "the moved buttons are in English");
            CheckUiFitsScreen("English settings with the moved buttons");
            yield return Screenshot("05-settings-english");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);

            // In a match the red plate leaves the match instead, and what needs the menu waits for it.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.4f);
            Check(IsShown("Btn_SettingsToMenu") && !IsShown("Btn_SettingsQuit"), "in a match the settings offer the way back to the menu, not out of the game");
            Check(!Interactable("Btn_SettingsIntro") && !Interactable("Btn_SettingsCredits") && !Interactable("Btn_SettingsLanguage"), "the opening, the credits and the language wait for the menu");
            CheckUiFitsScreen("settings in a match");
            yield return Screenshot("06-settings-in-a-match");
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && !Flow.Launcher.IsBusy, 8f, "back at the menu");
            yield return WaitSeconds(1f);
            Check(!Flow.Cutscene.IsPlaying && IsShown("Menu"), "leaving a match does not bring the opening back");
        }

        /// <summary>
        /// The settings window on the menu: the opening, the credits and the way out in one row under the
        /// window, as draft 1 draws it (story 050), on the screen and clear of everything else.
        /// </summary>
        IEnumerator CheckMovedButtonsInSettings(bool onMenu)
        {
            yield return null;
            Rect panel = ScreenRect("SettingsPanel");
            Rect intro = ScreenRect("Btn_SettingsIntro");
            Rect credits = ScreenRect("Btn_SettingsCredits");
            Rect exit = ScreenRect(onMenu ? "Btn_SettingsQuit" : "Btn_SettingsToMenu");
            Check(IsShown("Btn_SettingsIntro") && IsShown("Btn_SettingsCredits"), "the settings have the opening and the credits");
            Check(onMenu == (Interactable("Btn_SettingsIntro") && Interactable("Btn_SettingsCredits")), "they can be pressed on the menu");
            Check(onMenu == IsShown("Btn_SettingsQuit") && onMenu != IsShown("Btn_SettingsToMenu"), "on the menu the red plate quits the game");
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            Check(intro.yMax < panel.yMin + 2f && credits.yMax < panel.yMin + 2f, "both sit under the window: " + intro + " " + credits + " under " + panel);
            Check(screen.Contains(intro.min) && screen.Contains(intro.max) && screen.Contains(credits.min) && screen.Contains(credits.max), "both are on the screen");
            Check(Mathf.Abs(intro.center.y - exit.center.y) < 2f && Mathf.Abs(credits.center.y - exit.center.y) < 2f, "level with the way out");
            Check(intro.xMax < credits.xMin, "side by side");

            foreach (Selectable other in GameObject.Find("Settings").GetComponentsInChildren<Selectable>(false))
            {
                if (other.name == "Btn_SettingsIntro" || other.name == "Btn_SettingsCredits")
                {
                    continue;
                }

                var corners = new Vector3[4];
                ((RectTransform)other.transform).GetWorldCorners(corners);
                Rect rect = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                Check(!rect.Overlaps(intro) && !rect.Overlaps(credits), "nothing else in the window overlaps them: " + other.name);
            }

            if (onMenu)
            {
                Check(ButtonText("Btn_SettingsQuit") == Strings.QuitGame, "the red plate says quit: " + ButtonText("Btn_SettingsQuit"));
            }
        }

        static bool Interactable(string name)
        {
            GameObject control = MenuFind(name);
            bool? choice = FindAnyObjectByType<GameUI>()?.SettingChoiceInteractable(name);
            if (choice.HasValue)
            {
                return choice.Value;
            }

            return control != null && control.GetComponent<Selectable>().interactable;
        }

        /// <summary>The same launch on the on-screen controller: no key named, and a tap skips.</summary>
        IEnumerator OpeningStartTouchScenario()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            yield return CheckOpeningAtLaunch();
            Check(UiText("Cutscene_Skip") == Strings.Skip, "on a phone the skip line names no key: " + UiText("Cutscene_Skip"));
            yield return WaitUntil(() => cutscene.Elapsed > 2.4f, 4f, "the first shot");
            yield return Screenshot("07-opening-at-launch-touch");

            // A finger on the screen, as a phone reports it.
            Touchscreen screen = InputSystem.AddDevice<Touchscreen>("AutoTouch");
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Began, position = middle, pressure = 1f });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = middle });
            yield return null;
            yield return null;
            Check(!cutscene.IsPlaying && cutscene.SkippedCount == 1, "a tap skips the opening");
            InputSystem.RemoveDevice(screen);
            yield return WaitSeconds(0.4f);
            // Story 130: the title comes up over the opening's last scene; the tap that skipped does not also play.
            Check(cutscene.Looping && Ui.TitleOpen && Flow.TitleShowing && !Ui.QuitConfirmOpen, "the title comes up, and the same tap neither plays nor asks to quit");
            Flow.DismissTitle();
            yield return WaitSeconds(0.8f);
            Check(IsShown("Menu") && !Ui.QuitConfirmOpen, "then the menu, and nothing asks to quit");
            foreach (string name in MovedMenuButtons)
            {
                Check(GameObject.Find(name) == null, name + " is no longer on the menu");
            }

            CheckUiFitsScreen("touch menu without the bottom row");
            yield return Screenshot("08-menu-touch");

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return CheckMovedButtonsInSettings(true);
            CheckUiFitsScreen("touch settings with the moved buttons");
            yield return Screenshot("09-settings-touch");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);

            // Back on home goes to the title (story 049); Back on the title still asks before quitting (story 036).
            yield return PulseKey(Key.Escape);
            // The title stands over the opening's last scene, whose city is loaded for it (story 130).
            yield return WaitUntil(() => Ui.TitleOpen && !AppSession.Current.Covered, TitleSceneSeconds, "Back on home brings the title's scene up");
            yield return WaitSeconds(0.5f);
            Check(Ui.TitleOpen && !Ui.QuitConfirmOpen, "Back on home goes to the title");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(Ui.QuitConfirmOpen, "Back on the title asks whether to quit");
            yield return ClickButton("Btn_QuitNo");
        }

        /// <summary>
        /// Presses the red plate in the settings on the menu. The game closing with a clean exit is the
        /// pass; still running five seconds later is the failure.
        /// </summary>
        IEnumerator SettingsQuitScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_SettingsQuit"), "the settings on the menu offer to quit");
            if (_failures > 0)
            {
                yield break;
            }

            Log("pressing quit; the game should close now with exit code 0");
            yield return ClickButton("Btn_SettingsQuit");
            yield return WaitSeconds(5f);
            Fail("the game is still running five seconds after quit was pressed");
        }
    }
}
#endif
