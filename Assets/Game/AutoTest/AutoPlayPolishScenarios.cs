#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks the two languages, and playing with a gamepad and no mouse (story 026).</summary>
    public sealed partial class AutoPlayDriver
    {
        Gamepad _pad;
        GamepadState _padState;

        GameUI Ui => FindAnyObjectByType<GameUI>();

        static string ButtonText(string buttonName)
        {
            // The old menu's lines are mode cards since story 049; a card's first words are its name.
            string name = buttonName == "Btn_Single" ? "Mode_" + MenuMode.Solo : buttonName == "Btn_Training" ? "Mode_" + MenuMode.Training : buttonName;
            GameObject found = MenuFind(name);

            // A toggle or a set of chips reads out its value in words (story 050).
            string value = found != null ? FindAnyObjectByType<GameUI>()?.SettingValueText(name) : null;
            if (value != null)
            {
                return value;
            }

            return found != null ? found.GetComponentInChildren<Text>().text : "(missing " + buttonName + ")";
        }

        void SendPad()
        {
            _pad ??= InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(_pad, _padState);
        }

        IEnumerator PadPress(GamepadButton button)
        {
            _padState = _padState.WithButton(button, true);
            SendPad();
            yield return null;
            yield return null;
            _padState = _padState.WithButton(button, false);
            SendPad();
            yield return null;
            yield return null;
            yield return null;
        }

        void PadStick(Vector2 leftStick)
        {
            _padState.leftStick = leftStick;
            SendPad();
        }

        /// <summary>
        /// Switches language from the settings window (story 037: the menu no longer has the button) and
        /// waits for the scene to be loaded again.
        /// </summary>
        IEnumerator SwitchLanguage()
        {
            if (!IsShown("Btn_SettingsLanguage"))
            {
                yield return ClickButton("Btn_Settings");
                yield return WaitSeconds(0.3f);
            }

            yield return ClickButton("Btn_SettingsLanguage");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the scene reloads for the new language");
            string loadingLabel = UiText("Loading_Label");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null, 40f, "the menu is back in the new language");
            yield return WaitSeconds(0.5f);
            Check(loadingLabel == Strings.Loading, "the loading screen is in the new language too: " + loadingLabel);
        }

        IEnumerator LanguageScenario()
        {
            yield return WaitSeconds(1f);
            Check(Strings.Language == GameLanguage.Korean, "automated runs start in Korean");
            Check(ButtonText("Btn_Single") == "혼자 하기" && GameObject.Find("Btn_Language") == null, "the Korean menu is in Korean, and the language is in the settings (story 037): " + ButtonText("Btn_Single"));
            Check(GameObject.Find("Menu_FirstHint") == null, "the menu does not coach a first-time player (story 034)");
            CheckUiFitsScreen("Korean menu");
            yield return SetWindow(1280, 800);
            CheckUiFitsScreen("Korean menu at 1280x800");
            yield return Screenshot("01-menu-korean-1280x800");
            yield return SetWindow(1280, 720);

            yield return SwitchLanguage();
            Check(Strings.Language == GameLanguage.English && Flow.Settings.Language == GameLanguage.English, "the language is now English");
            Check(ButtonText("Btn_Single") == "Single Player", "the menu is in English: " + ButtonText("Btn_Single"));
            Check(ButtonText("Btn_Training") == "Training", "every menu button is translated: " + ButtonText("Btn_Training"));
            CheckUiFitsScreen("English menu");
            yield return Screenshot("02-menu-english");
            yield return SetWindow(1280, 800);
            CheckUiFitsScreen("English menu at 1280x800");
            yield return SetWindow(1280, 720);

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            // The settings close by the back arrow since story 049, a picture with no words.
            Check(IsShown("Btn_CloseSettings") && ButtonText("Btn_ResetKeys") == "Default Keys", "the settings window is translated: " + ButtonText("Btn_ResetKeys"));
            Check(ButtonText("Btn_SettingsIntro") == "Watch Intro" && ButtonText("Btn_SettingsCredits") == "Credits" && ButtonText("Btn_SettingsQuit") == "Quit Game" &&ButtonText("Btn_SettingsLanguage") == "English",
                "so are the buttons moved there from the menu: " + ButtonText("Btn_SettingsIntro"));
            CheckUiFitsScreen("English settings");
            yield return Screenshot("03-settings-english");
            yield return ClickButton("Btn_CloseSettings");
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("English customise window");
            yield return Screenshot("04-customise-english");
            yield return ClickButton("Btn_CloseCustomize");

            // A match in English.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            // The AI plays a monster by chance; this check wants the other one, so the names differ.
            Flow.Session.SetLookForTesting(1 - View.LocalSlot, SkylineSquabble.Networking.NetProtocol.PackLook(0, 0, 0, 1));
            yield return WaitSeconds(1.2f);
            Check(UiText("Hud_Name0") == "Mungchi (you)" && UiText("Hud_Name1") == "Todol", "the HUD names are in English: " + UiText("Hud_Name0") + " / " + UiText("Hud_Name1"));
            CheckUiFitsScreen("English HUD");
            yield return Screenshot("05-hud-english");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the match ends");
            yield return WaitSeconds(0.5f);
            string toMainMenu = ButtonText("Btn_ToMenu");
            Check(UiText("Result_NextRoundText").StartsWith("Next round") && toMainMenu == "Main menu", "the result screen is translated: " + UiText("Result_NextRoundText") + ", " + toMainMenu);
            CheckUiFitsScreen("English result");
            yield return Screenshot("06-result-english");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && !Flow.Launcher.IsBusy, 8f, "back at the menu");

            // The training ground in English.
            yield return EnterTraining("Btn_Training");
            Check(UiText("Quest_Title") == "Warm Up" && UiText("Quest_Objective0").Contains("Jump") && UiText("Quest_Objective0").Contains("0/3"), "the quest is in English: " + UiText("Quest_Title") + " / " + UiText("Quest_Objective0"));
            Check(UiText("Quest_Hint").Contains("[Space] Jump"), "the hint is in English with the player's keys: " + UiText("Quest_Hint"));
            Check(UiText("Inv_Name0") == "Key" && UiText("Toast") == "Checkpoint saved", "the inventory and notices are in English: " + UiText("Toast"));
            Check(Flow.DisplayName(1 - View.LocalSlot) == "Dummy", "the dummy's name is in English");
            CheckUiFitsScreen("English training HUD");
            yield return Screenshot("07-training-english");
        }

        /// <summary>A new run of the game: it remembers English, and can go back to Korean.</summary>
        IEnumerator LanguageLoadScenario()
        {
            yield return WaitSeconds(1f);
            Check(Strings.Language == GameLanguage.English && ButtonText("Btn_Single") == "Single Player", "the chosen language survived the restart: " + ButtonText("Btn_Single"));
            yield return SwitchLanguage();
            Check(Strings.Language == GameLanguage.Korean && ButtonText("Btn_Single") == "혼자 하기", "the button switches back to Korean: " + ButtonText("Btn_Single"));
            CheckUiFitsScreen("Korean menu again");
        }

        /// <summary>The credits screen and the version number (story 030).</summary>
        IEnumerator CreditsScenario()
        {
            yield return WaitSeconds(1f);
            string version = string.Format(Strings.VersionFormat, Application.version);

            // The version is in the title screen's corner since story 049.
            yield return ShowTitleAndWait();
            Check(Application.version == "1.0.0" && UiText("Menu_Version") == version, "the title shows the version: " + UiText("Menu_Version") + " for " + Application.version);
            Flow.DismissTitle();
            yield return null;
            foreach ((int width, int height) in new[] { (1280, 720), (1280, 800) })
            {
                yield return SetWindow(width, height);
                yield return WaitSeconds(0.3f);
                CheckUiFitsScreen("menu with the version at " + width + "x" + height);
                yield return OpenCreditsFromSettings();
                Check(IsShown("CreditsCard") && UiText("Credits_Game") == Strings.Title && UiText("Credits_Version") == version, "the credits open with the game's name and version");
                Check(UiText("Credits_Value0") == Application.companyName && UiText("Credits_Value1") == Strings.CreditsSoundValue && UiText("Credits_Value2") == Strings.CreditsMusicValue,
                    "they name who made the game, the sounds and the music: " + UiText("Credits_Value0"));
                Check(UiText("Credits_Value5") == Strings.CreditsModelValue, "and the helicopter model's name, its author and its licence (story 132): " + UiText("Credits_Value5"));
                Check(CreditsRect("Credits_Value5").yMin >= CreditsRect("Credits_Notice").yMax,
                    "the last row stays above the line about the notices file: " + CreditsRect("Credits_Value5").yMin.ToString("F0") + " over " + CreditsRect("Credits_Notice").yMax.ToString("F0"));
                CheckUiFitsScreen("credits at " + width + "x" + height);
                yield return Screenshot("0" + (height == 720 ? 1 : 2) + "-credits-" + width + "x" + height);
                if (height == 720)
                {
                    yield return PulseKey(Key.Escape);
                }
                else
                {
                    yield return PadPress(GamepadButton.DpadDown);
                    Check(Ui.SelectedControl != null && Ui.SelectedControl.name == "Btn_CloseCredits", "the pad's highlight starts on the close button");
                    yield return PadPress(GamepadButton.East);
                }

                yield return WaitSeconds(0.2f);
                Check(!IsShown("CreditsCard") && IsShown("Btn_SettingsCredits"), (height == 720 ? "Esc" : "B") + " closes the credits, back to the settings they were opened from");
                yield return ClickButton("Btn_CloseSettings");
                yield return WaitSeconds(0.2f);
                Check(IsShown("Menu"), "and the settings close to the menu");
            }

            yield return SetWindow(1280, 720);
            yield return SwitchLanguage();
            yield return OpenCreditsFromSettings();
            Check(UiText("Credits_Game") == Strings.Title && UiText("Credits_Notice").StartsWith("Full notices"), "the credits are in English: " + UiText("Credits_Notice"));
            CheckUiFitsScreen("credits in English");
            yield return Screenshot("03-credits-english");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            CheckUiFitsScreen("English settings with the credits button");
            yield return ClickButton("Btn_CloseSettings");
        }

        /// <summary>Where a line of the credits is on the screen.</summary>
        static Rect CreditsRect(string name)
        {
            var corners = new Vector3[4];
            GameObject.Find(name).GetComponent<RectTransform>().GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        /// <summary>The credits are opened from the settings window (story 037).</summary>
        IEnumerator OpenCreditsFromSettings()
        {
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsCredits");
            yield return WaitSeconds(0.2f);
        }

        /// <summary>
        /// Takes the pictures for the store page at 1920x1080. It checks nothing about the game; it is
        /// run by hand on the shipping-configuration build and is not part of the regression list.
        /// </summary>
        IEnumerator StoreShotsScenario()
        {
            HoldResults(ResultHoldSeconds);
            yield return SetWindow(1920, 1080);
            yield return WaitSeconds(2.5f);
            yield return Screenshot("store-01-menu");

            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            yield return GrabBuilding(NearestStanding(BuildingSize.Medium));
            yield return ApproachFoeWithin(SpecAt(Me.Held).MaxRange * 0.6f);
            AimAt(Foe.Position);
            yield return WaitSeconds(0.8f);
            yield return Screenshot("store-02-aiming-a-building");
            yield return PulseLeftMouse();
            yield return WaitSeconds(0.3f);
            yield return Screenshot("store-03-building-in-flight");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 5f, "the building lands");
            yield return WaitSeconds(0.12f);
            yield return Screenshot("store-04-impact");
            yield return WaitSeconds(1f);

            yield return GrabBuilding(NearestStanding(BuildingSize.Large));
            _lookTarget = null;
            yield return WaitSeconds(0.6f);
            yield return Screenshot("store-05-carrying-a-tower");

            sim.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round ends");
            yield return WaitSeconds(2.2f);
            yield return Screenshot("store-06-result");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.5f);

            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(1f);
            yield return Screenshot("store-07-dress-up");
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);

            yield return EnterTraining("Btn_Training");
            yield return WaitSeconds(2f);
            yield return Screenshot("store-08-training-ground");
        }

        static int AchievementRow(string id)
        {
            System.Collections.Generic.IReadOnlyList<AchievementDefinition> definitions = AppSession.Current.Achievements.Definitions;
            for (int i = 0; i < definitions.Count; i++)
            {
                if (definitions[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        static string AchievementTitle(string id)
        {
            int row = AchievementRow(id);
            return row >= 0 ? AppSession.Current.Achievements.Definitions[row].Title : "(missing " + id + ")";
        }

        /// <summary>Counting towards the achievements, the unlock notice, the list screen and saving (story 028).</summary>
        IEnumerator AchievementsScenario()
        {
            HoldResults(ResultHoldSeconds);
            yield return WaitSeconds(1f);
            AchievementTracker tracker = AppSession.Current.Achievements;
            int total = tracker.Definitions.Count;
            Check(total == AchievementTracker.KindCount && tracker.UnlockedCount == 0, "a new player has " + total + " achievements and none of them unlocked");
            Check(!IsShown("Achievement_Toast"), "no notice is showing at the start");

            // The list screen, opened from the menu and closed with Esc.
            yield return ClickButton("Btn_Achievements");
            yield return WaitSeconds(0.2f);
            Check(IsShown("AchievementsCard") && UiText("Achievements_Count") == string.Format(Strings.AchievementCountFormat, 0, total), "the list opens and counts none: " + UiText("Achievements_Count"));
            Check(UiText("Achievement_Progress" + AchievementRow("first_win")) == Strings.AchievementLocked && UiText("Achievement_Progress" + AchievementRow("slapper")) == "0/20", "each row shows how far it has got");
            CheckUiFitsScreen("achievements list");
            yield return Screenshot("01-achievements-empty");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            Check(!IsShown("AchievementsCard") && IsShown("Menu"), "Esc closes the list");

            // A match: one slap, then a win without being hurt.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            sim.Monsters[mine].Position = sim.Monsters[theirs].Position + new Vector2(Flow.Config.SlapRange - 0.6f, 0f);
            yield return WaitSeconds(0.5f);
            AimAt(Foe.Position);
            yield return WaitSeconds(0.5f);
            yield return PulseSlap();
            yield return WaitUntil(() => tracker.Count(AchievementKind.Slaps) == 1, 2f, "the slap is counted");
            Check(tracker.Count(AchievementKind.Slaps) == 1 && tracker.UnlockedCount == 0, "one slap is counted and unlocks nothing yet");
            sim.Monsters[mine].Health = Flow.Config.MaxHealth;
            sim.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round is won");
            yield return WaitSeconds(0.4f);
            Check(tracker.Count(AchievementKind.RoundsWon) == 1 && tracker.Count(AchievementKind.PerfectRounds) == 1 && tracker.Count(AchievementKind.SetsWon) == 0,
                "the win and the unhurt win are counted once each");
            Check(IsShown("Achievement_Toast") && UiText("Achievement_ToastTitle") == AchievementTitle("first_win"), "the unlock notice names the first one: " + UiText("Achievement_ToastTitle"));
            int[] saved = AppSession.Current.Profile.Achievements;
            Check(saved.Length == AchievementTracker.KindCount && saved[(int)AchievementKind.RoundsWon] == 1 && saved[(int)AchievementKind.Slaps] == 1 && !tracker.Dirty,
                "the counts are in the save as soon as the round ends");
            CheckUiFitsScreen("result with the unlock notice");
            yield return Screenshot("02-unlock-notice-on-result");
            yield return WaitSeconds(3.4f);
            Check(IsShown("Achievement_Toast") && UiText("Achievement_ToastTitle") == AchievementTitle("untouched") && Ui.AchievementToastsShown == 2,
                "the second unlock waits its turn: " + UiText("Achievement_ToastTitle"));
            yield return WaitSeconds(3.4f);
            Check(!IsShown("Achievement_Toast") && Ui.AchievementToastsShown == 2, "then the notice goes away");

            // A second win, this time after being hurt: it takes the set but is not another unhurt win.
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            sim.Monsters[mine].Health = Flow.Config.MaxHealth - 10f;
            sim.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the second round is won");
            yield return WaitSeconds(0.6f);
            Check(tracker.Count(AchievementKind.RoundsWon) == 2 && tracker.Count(AchievementKind.PerfectRounds) == 1 && tracker.Count(AchievementKind.SetsWon) == 1,
                "the set is counted, and a win after being hurt is not an unhurt one");
            Check(UiText("Achievement_ToastTitle") == AchievementTitle("set_winner") && Ui.AchievementToastsShown == 3, "taking the set is announced: " + UiText("Achievement_ToastTitle"));
            yield return WaitSeconds(3.6f);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.5f);

            // The list now shows what was reached, at both window sizes, and the pad can close it.
            foreach ((int width, int height) in new[] { (1280, 720), (1280, 800) })
            {
                yield return SetWindow(width, height);
                yield return WaitSeconds(0.3f);
                yield return ClickButton("Btn_Achievements");
                yield return WaitSeconds(0.2f);
                Check(UiText("Achievements_Count") == string.Format(Strings.AchievementCountFormat, 3, total), "three are unlocked: " + UiText("Achievements_Count"));
                Check(UiText("Achievement_Progress" + AchievementRow("first_win")) == Strings.AchievementDone && UiText("Achievement_Progress" + AchievementRow("set_winner")) == Strings.AchievementDone
                    && UiText("Achievement_Progress" + AchievementRow("untouched")) == Strings.AchievementDone, "the three rows say so");
                Check(UiText("Achievement_Progress" + AchievementRow("slapper")) == "1/20" && UiText("Achievement_Progress" + AchievementRow("hard_win")) == Strings.AchievementLocked, "the others show their progress");
                CheckUiFitsScreen("achievements list at " + width + "x" + height);
                yield return Screenshot("0" + (height == 720 ? 3 : 4) + "-achievements-progress-" + width + "x" + height);
                yield return PadPress(GamepadButton.DpadDown);
                Check(Ui.SelectedControl != null && Ui.SelectedControl.name == "Btn_CloseAchievements", "the pad's highlight starts on the close button: " + (Ui.SelectedControl != null ? Ui.SelectedControl.name : "nothing"));
                yield return PadPress(GamepadButton.East);
                yield return WaitSeconds(0.2f);
                Check(!IsShown("AchievementsCard") && IsShown("Menu"), "B closes the list");
            }

            yield return SetWindow(1280, 720);

            // Beating the hard AI.
            yield return ClickButton("Btn_SoloSetup");
            for (int i = 0; i < 3 && Flow.Settings.Difficulty != 2; i++)
            {
                yield return ClickButton("Btn_DifficultyNext");
            }

            yield return ClickButton("Btn_CloseSoloSetup");

            Check(Flow.Settings.Difficulty == 2, "the difficulty is set to hard");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "the fight against the hard AI");
            Flow.Session.Simulation.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the hard AI is beaten");
            yield return WaitSeconds(0.5f);
            Check(tracker.Count(AchievementKind.HardWins) == 1 && UiText("Achievement_ToastTitle") == AchievementTitle("hard_win"), "beating the hard AI is counted and announced: " + UiText("Achievement_ToastTitle"));
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu again");

            // The list in English.
            yield return SwitchLanguage();
            yield return ClickButton("Btn_Achievements");
            yield return WaitSeconds(0.2f);
            Check(Strings.Language == GameLanguage.English && UiText("Achievements_Count") == "4/" + total + " unlocked", "the list is in English: " + UiText("Achievements_Count"));
            Check(UiText("Achievement_Name" + AchievementRow("first_win")) == "First Win" && UiText("Achievement_Progress" + AchievementRow("first_win")) == "Done", "names and marks are translated");
            CheckUiFitsScreen("achievements list in English");
            yield return Screenshot("05-achievements-english");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return SwitchLanguage();
            Check(Strings.Language == GameLanguage.Korean, "back to Korean for the next start");
        }

        /// <summary>Started again after <see cref="AchievementsScenario"/>: the counts are still there and nothing is announced twice.</summary>
        IEnumerator AchievementsLoadScenario()
        {
            yield return WaitSeconds(1.5f);
            AchievementTracker tracker = AppSession.Current.Achievements;
            Check(tracker.Count(AchievementKind.RoundsWon) == 3 && tracker.Count(AchievementKind.SetsWon) == 1 && tracker.Count(AchievementKind.Slaps) == 1
                && tracker.Count(AchievementKind.HardWins) == 1 && tracker.Count(AchievementKind.PerfectRounds) == 2,
                "the counts came back from the save: wins " + tracker.Count(AchievementKind.RoundsWon) + ", sets " + tracker.Count(AchievementKind.SetsWon) + ", slaps " + tracker.Count(AchievementKind.Slaps));
            Check(tracker.UnlockedCount == 4, "four are still unlocked: " + tracker.UnlockedCount);
            Check(Ui.AchievementToastsShown == 0 && !IsShown("Achievement_Toast"), "nothing is announced a second time");
            yield return ClickButton("Btn_Achievements");
            yield return WaitSeconds(0.2f);
            Check(UiText("Achievements_Count") == string.Format(Strings.AchievementCountFormat, 4, tracker.Definitions.Count), "the list shows them: " + UiText("Achievements_Count"));
            yield return Screenshot("06-achievements-after-restart");
        }

        const float ThrowTestDistance = 12f;

        /// <summary>
        /// A place at the given distance from a point with no standing building on the straight line
        /// between them, nor close around it. Falls back to the first direction tried if none is clear.
        /// </summary>
        Vector2 OpenSpotNear(Vector2 target, float distance, int skip)
        {
            const int directions = 16;
            float clearance = Flow.Config.MonsterRadius + 1.5f;
            for (int i = 0; i < directions; i++)
            {
                // "skip" turns the search round, so a second call offers a different side.
                float angle = (i + (skip * 3)) * Mathf.PI * 2f / directions;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                bool clear = true;
                for (float along = 0f; along <= distance + clearance && clear; along += 1f)
                {
                    Vector2 point = target + (direction * along);
                    for (int building = 0; building < Layout.Length && clear; building++)
                    {
                        clear = !View.IsStanding(building)
                            || CollisionMath.DistanceToSquare(point, Layout[building].Position, SpecAt(building).FootprintHalfSize) > clearance;
                    }
                }

                if (clear)
                {
                    return target + (direction * distance);
                }
            }

            Log("no open line found within " + distance + " m of the opponent; using the first direction");
            return target + (Vector2.right * distance);
        }

        /// <summary>
        /// Looks at the opponent and makes sure the aim really lands on it. The aim is whatever the view's
        /// centre line meets first, so a building, a tree, a lamp post or a passing car in between takes
        /// it. That is the game working as designed; a test that is about what happens after a hit needs
        /// the line open, so when it is not, the monster is moved to another side and looks again.
        /// </summary>
        IEnumerator AimAtFoeWithClearLine(float distance)
        {
            const int tries = 4;

            // The line of sight normally ends on the opponent's body, a few metres short of its centre.
            // The throw still hurts it as long as that point is inside the building's blast.
            float tolerance = Me.Held != MonsterState.NoBuilding ? SpecAt(Me.Held).BlastRadius * 0.85f : Flow.Config.MonsterRadius * 2f;
            for (int attempt = 1; attempt <= tries; attempt++)
            {
                AimAt(Foe.Position);
                yield return WaitSeconds(0.6f);
                float off = (Flow.LocalInput.LastAim - Foe.Position).magnitude;
                if (off <= tolerance)
                {
                    yield break;
                }

                Log("the aim lands " + off.ToString("F1") + " m from the opponent, outside the " + tolerance.ToString("F1") + " m that would hit (try " + attempt + "): something is in the way, moving to another side");
                if (attempt < tries && Flow.Session != null && Flow.Session.Simulation != null)
                {
                    Flow.Session.Simulation.Monsters[View.LocalSlot].Position = OpenSpotNear(Foe.Position, distance, attempt);
                    yield return WaitSeconds(0.6f);
                }
            }
        }

        /// <summary>Sets, the round statistics on the result screen, and the hit stop (story 027).</summary>
        IEnumerator SetScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            HoldResults(ResultHoldSeconds);
            yield return StartSingleAndFight();
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            var feedback = FindAnyObjectByType<SkylineSquabble.Presentation.FeedbackDirector>();
            Check(View.Stats.Of(mine).Throws == 0 && View.Stats.Of(mine).Damage == 0f && View.Stats.Of(theirs).Throws == 0, "a round starts with empty statistics");
            Check(View.HitStopsPlayed == 0 && !View.HitStopActive, "nothing is held still before the first hit");

            // A thrown building that hits: the monsters are held still for a moment.
            yield return GrabBuilding(NearestStanding(BuildingSize.Small));

            // The throw is aimed by looking, so a building between the two monsters would stop it short.
            // The monster is put where the way to the opponent is open; walking there is not what is tested.
            sim.Monsters[mine].Position = OpenSpotNear(Foe.Position, ThrowTestDistance, 0);
            yield return WaitSeconds(0.6f);
            yield return AimAtFoeWithClearLine(ThrowTestDistance);
            float healthBefore = Foe.Health;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.HitStopsPlayed > 0, 6f, "the thrown building hits");
            Transform foeView = View.Monsters[theirs].transform;
            Vector3 heldAt = foeView.position;
            float clockAtHit = sim.PhaseTimer;
            float startedAt = Time.unscaledTime;
            float drift = 0f;
            int heldFrames = 0;
            while (View.HitStopActive && Time.unscaledTime - startedAt < 1f)
            {
                yield return null;
                if (View.HitStopActive)
                {
                    heldFrames++;
                    drift = Mathf.Max(drift, (foeView.position - heldAt).magnitude);
                    Check(Mathf.Approximately(View.Monsters[theirs].Animator.speed, 0f), "the animation is stopped during the hold (frame " + heldFrames + ")");
                }
            }

            float throwStop = View.LastHitStopSeconds;
            Check(heldFrames >= 1 && drift < 0.01f, "the hit monster is held still: " + heldFrames + " frames, moved " + drift + " m");
            Check(throwStop >= feedback.HitStopMinimum - 0.001f && throwStop <= feedback.HitStopMaximum + 0.001f, "the hold lasts between the two configured lengths: " + throwStop + " s");
            Check(!Mathf.Approximately(sim.PhaseTimer, clockAtHit), "the match clock kept running during the hold: " + clockAtHit + " -> " + sim.PhaseTimer);
            Check(Mathf.Approximately(Time.timeScale, 1f), "time itself is not slowed");
            yield return WaitSeconds(0.5f);
            Check(Mathf.Approximately(View.Monsters[theirs].Animator.speed, 1f) && Mathf.Approximately(View.Monsters[mine].Animator.speed, 1f), "the animation runs again afterwards");
            Check((new Vector2(foeView.position.x, foeView.position.z) - Foe.Position).magnitude < 0.5f, "the picture catches up with the match");
            float throwDamage = healthBefore - Foe.Health;
            MatchStatLine line = View.Stats.Of(mine);
            Check(line.Throws == 1 && line.ThrowHits == 1, "the throw is counted as thrown and landed: " + line.ThrowHits + "/" + line.Throws);
            Check(throwDamage > 0f && Mathf.Abs(line.Damage - throwDamage) < 0.01f, "its damage is counted: " + line.Damage + " for " + throwDamage);

            // A slap: a shorter hold.
            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= Flow.Config.SlapRange - 0.3f, 25f, "melee range");
            AimAt(Foe.Position);
            yield return WaitSeconds(0.4f);
            int stops = View.HitStopsPlayed;
            yield return PulseSlap();
            yield return WaitUntil(() => View.HitStopsPlayed > stops, 2f, "the slap lands");
            float slapStop = View.LastHitStopSeconds;
            Check(slapStop < throwStop, "a slap holds for less time than a building: " + slapStop + " vs " + throwStop);
            yield return WaitSeconds(0.4f);
            Check(View.Stats.Of(mine).Slaps == 1, "the slap is counted: " + View.Stats.Of(mine).Slaps);

            // The hit that ends the round holds longest.
            sim.Monsters[theirs].Health = 1f;
            yield return WaitSeconds(Flow.Config.SlapCooldownSeconds + 0.2f);
            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= Flow.Config.SlapRange - 0.3f, 25f, "melee range again");
            AimAt(Foe.Position);
            yield return WaitSeconds(0.4f);
            yield return PulseSlap();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round ends");
            Check(Mathf.Approximately(View.LastHitStopSeconds, feedback.HitStopKnockout) && feedback.HitStopKnockout > feedback.HitStopMaximum, "the last hit holds longest: " + View.LastHitStopSeconds + " s");
            yield return WaitSeconds(1.2f);
            Check(View.Monsters[theirs].Ragdoll.Active, "after the hold the beaten monster falls");

            // The result screen: the set score and what each monster did.
            int damage = Mathf.RoundToInt(View.Stats.Of(mine).Damage);
            string rule = string.Format(Strings.SetRuleFormat, Flow.Config.RoundsToWinSet);
            Check(ResultScore().Contains("1 : 0") && ResultScore().Contains(rule), "the score line shows the round score and the set rule: " + ResultScore());
            Check(UiText("Result_Stat" + mine + "_0") == "1/1" && UiText("Result_Stat" + mine + "_1") == "2" && UiText("Result_Stat" + mine + "_2") == damage.ToString(),
                "my numbers are shown: " + UiText("Result_Stat" + mine + "_0") + ", " + UiText("Result_Stat" + mine + "_1") + ", " + UiText("Result_Stat" + mine + "_2") + " (damage " + damage + ")");
            Check(UiText("Result_Stat" + theirs + "_0") == "0/0" && UiText("Result_Stat" + theirs + "_1") == "0" && UiText("Result_Stat" + theirs + "_2") == "0", "the passive opponent's numbers are all zero");
            Check(UiText("Result_StatName0") == Flow.DisplayName(0) && UiText("Result_StatName1") == Flow.DisplayName(1), "each plate carries its monster's name");

            // Story 039: the set is open, so there is no rematch to ask for; the next round counts down.
            Check(NextRoundCounting && IsShown("Result_NextRound") && GameObject.Find("Btn_ResultDetails") == null && GameObject.Find("Btn_Rematch") == null && GameObject.Find("Btn_ToMenu") == null,
                "one round won leaves the set open: the result holds only the count to the next round (story 053)");
            Check(UiText("Result_NextRoundText").StartsWith(string.Format(Strings.NextRoundFormat, string.Empty).TrimEnd()), "the count reads as the next round: " + UiText("Result_NextRoundText"));
            foreach ((int width, int height) in new[] { (1280, 720), (1280, 800) })
            {
                yield return SetWindow(width, height);
                yield return WaitSeconds(0.3f);
                CheckUiFitsScreen("result with statistics");
                // Story 050: one table in the middle (draft 1), a row for each player, the winner first.
                Rect table = ScreenRect("Result_Plate");
                Rect first = ScreenRect("Result_Stats" + mine);
                Rect second = ScreenRect("Result_Stats" + (1 - mine));
                Check(first.yMin > second.yMax - 1f && second.yMin >= table.yMin && first.yMax <= table.yMax && first.xMin >= table.xMin && first.xMax <= table.xMax,
                    "the table holds a row for each player, the winner's first, at " + width + "x" + height + ": " + first + " over " + second + " in " + table);
                Check(table.yMin > ScreenRect("Btn_ToMenu").yMax && table.yMax < ScreenRect("Result_Sign").yMax, "the table stands between the ribbon and the buttons");
                Check(ScreenRect("Result_NextRound").yMax < table.yMin, "the count to the next round sits in the row of buttons");
                yield return Screenshot("0" + (height == 720 ? 1 : 2) + "-result-statistics-" + width + "x" + height);
            }

            yield return SetWindow(1280, 720);

            // Second round: the score carries on, the statistics start again, and two wins take the set.
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            Check(Flow.Session.Wins(mine) == 1 && Flow.Session.Wins(theirs) == 0, "the set score carries into the next round");
            Check(View.Stats.Of(mine).Throws == 0 && View.Stats.Of(mine).Slaps == 0 && View.Stats.Of(mine).Damage == 0f, "the statistics start again");
            sim.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the second round ends");
            yield return WaitSeconds(0.8f);
            Check(ResultScore().Contains("2 : 0") && ResultScore().Contains(Strings.SetWon), "two wins take the set: " + ResultScore());
            Check(UiText("Result_Stat" + mine + "_0") == "0/0", "a round won without a throw shows none");
            CheckUiFitsScreen("result with the set won");
            Check(!NextRoundCounting && IsShown("Btn_Rematch") && IsShown("Btn_ToMenu"), "a decided set's window holds the rematch and the way to the main menu");
            Check(IsShown("Btn_ResultDetails") && !IsShown("Result_NextRound") && GameObject.Find("Btn_Rematch") == null, "and the result itself holds only 결과 보기 (story 053)");
            yield return WaitSeconds(Flow.Config.CountdownSeconds);
            Check(Latest.MatchPhase == MatchPhase.Finished, "and does not go on by itself");
            yield return Screenshot("03-result-set-won");

            // A new set starts from nothing; losing a round shows the other side of it.
            yield return ClickButton("Btn_Rematch");
            yield return WaitUntil(() => IsFighting, 12f, "the new set");
            Check(Flow.Session.Wins(mine) == 0 && Flow.Session.Wins(theirs) == 0, "a new set starts from 0 : 0");
            sim.Monsters[mine].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the lost round ends");
            yield return WaitSeconds(0.8f);
            Check(ResultScore().Contains("0 : 1") && ResultScore().Contains(rule), "a lost round counts for the opponent and the set is open again: " + ResultScore());
            Check(NextRoundCounting, "a lost round of an open set goes on by itself too");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the round after the loss");
            sim.Monsters[mine].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set is lost");
            yield return WaitSeconds(0.8f);
            Check(ResultScore().Contains("0 : 2") && ResultScore().Contains(Strings.SetLost), "two losses lose the set: " + ResultScore());
            yield return Screenshot("04-result-set-lost");
        }

        /// <summary>
        /// True when the highlighted control is marked: a button lights its own border (one line,
        /// with no ring round it), anything else sits inside the highlight frame.
        /// </summary>
        static bool FrameSurrounds(GameUI ui)
        {
            if (ui.SelectedControl == null)
            {
                return false;
            }

            SignMotion motion = ui.SelectedControl.GetComponent<SignMotion>();
            if (motion != null && motion.SwapFrame != null)
            {
                return motion.SwapFrame.enabled && !ui.FocusRing.gameObject.activeInHierarchy;
            }

            if (!ui.FocusRing.gameObject.activeInHierarchy)
            {
                return false;
            }

            var ring = new Vector3[4];
            var control = new Vector3[4];
            ui.FocusRing.GetWorldCorners(ring);
            ((RectTransform)ui.SelectedControl.transform).GetWorldCorners(control);
            return ring[0].x < control[0].x && ring[0].y < control[0].y && ring[2].x > control[2].x && ring[2].y > control[2].y;
        }

        IEnumerator GamepadScenario()
        {
            yield return WaitSeconds(1f);
            GameUI ui = Ui;
            Check(ui.SelectedControl == null && !ui.Navigating && !ui.FocusRing.gameObject.activeSelf, "with the mouse, nothing is highlighted");
            Flow.AiCreated += brain => brain.Passive = true;

            // The D-pad brings up the highlight on home's one way, to play.
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.Navigating && ui.SelectedControl != null && ui.SelectedControl.name == "Btn_Play", "the first press highlights the way to play: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            Check(Flow.LocalInput.UsingGamepad, "the game knows a gamepad is in use");
            Check(ui.SelectedControl != null && ui.SelectedControl.transform.localScale.x > 1.03f, "the highlighted button is drawn larger");
            Check(FrameSurrounds(ui), "a frame is drawn round the highlighted button");
            yield return Screenshot("08-gamepad-menu-highlight");

            // Story 053: home's other ways are the lobby's signs. Left of play is the mode, in the middle of
            // the bottom edge, and the shop's sign past it; up from play are the battle pass's sign and the
            // achievements' above it. A opens the achievements, B closes them, and the highlight stays
            // inside the window on top.
            yield return PadPress(GamepadButton.DpadLeft);
            string left = ui.SelectedControl != null ? ui.SelectedControl.name : "nothing";
            for (int i = 0; i < 3 && ui.SelectedControl != null && ui.SelectedControl.name != "Btn_Shop" && ui.SelectedControl.name != "Btn_Customize"; i++)
            {
                yield return PadPress(GamepadButton.DpadLeft);
                left += " -> " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing");
            }

            Check(left.StartsWith("Btn_ModeChip") && ui.SelectedControl != null && (ui.SelectedControl.name == "Btn_Shop" || ui.SelectedControl.name == "Btn_Customize"),
                "left of play is the mode, and past it a shop's sign on the left: " + left);
            string path = ui.SelectedControl != null ? ui.SelectedControl.name : "nothing";
            for (int i = 0; i < 8 && ui.SelectedControl != null && ui.SelectedControl.name != "Btn_Achievements"; i++)
            {
                string at = ui.SelectedControl.name;
                GamepadButton next = at == "Btn_Play" || at == "Btn_BattlePass" ? GamepadButton.DpadUp
                    : at == "Btn_Gems" || at == "Btn_HomeSettings" ? GamepadButton.DpadDown
                    : GamepadButton.DpadRight;
                yield return PadPress(next);
                path += " -> " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing");
            }

            Check(ui.SelectedControl != null && ui.SelectedControl.name == "Btn_Achievements", "the pad reaches the achievements' sign across the square: " + path);
            yield return PadPress(GamepadButton.South);
            yield return WaitSeconds(0.2f);
            Check(IsShown("Btn_CloseAchievements"), "A presses the highlighted button: the achievements open");
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.SelectedControl != null && ui.SelectedControl.transform.IsChildOf(GameObject.Find("Achievements").transform), "the highlight moves into the window: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            for (int i = 0; i < 12; i++)
            {
                yield return PadPress(i % 2 == 0 ? GamepadButton.DpadUp : GamepadButton.DpadLeft);
                Check(ui.SelectedControl != null && ui.SelectedControl.transform.IsChildOf(GameObject.Find("Achievements").transform), "the highlight stays inside the window on top (step " + i + ")");
            }

            Check(FrameSurrounds(ui), "the frame is round the highlighted control: " + ui.SelectedControl.name);
            CheckUiFitsScreen("achievements with the highlight frame");
            yield return Screenshot("09-gamepad-achievements");
            yield return PadPress(GamepadButton.East);
            yield return WaitSeconds(0.2f);
            Check(!IsShown("Btn_CloseAchievements") && IsShown("Menu"), "B closes the window");

            // Moving the mouse puts the highlight away.
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.SelectedControl != null, "the highlight is back on the menu");
            _lookBurst = new Vector2(40f, 0f);
            yield return null;
            yield return null;
            yield return null;
            Check(ui.SelectedControl == null && !ui.Navigating && !Flow.LocalInput.UsingGamepad, "moving the mouse puts the highlight away");
            Check(!ui.FocusRing.gameObject.activeSelf, "and the frame with it");

            // Home's highlight starts on the play button (story 049); A starts the chosen mode, alone
            // against the AI unless another was chosen.
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.SelectedControl != null && ui.SelectedControl.name == "Btn_Play", "the highlight returns to the play button: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            Check(FrameSurrounds(ui), "the frame follows the highlight");

            // Start a match with the pad and play.
            yield return PadPress(GamepadButton.South);
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(ui.SelectedControl == null, "nothing is highlighted during play");
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = sim.Monsters[View.LocalSlot];

            Vector2 before = me.Position;
            PadStick(Vector2.up);
            yield return WaitSeconds(0.6f);
            PadStick(Vector2.zero);
            yield return WaitSeconds(0.2f);
            Check((me.Position - before).magnitude > 4f, "the left stick walks the monster: " + (me.Position - before).magnitude.ToString("F1") + " m");
            yield return PadPress(GamepadButton.South);
            yield return WaitUntil(() => me.IsAirborne, 0.5f, "A jumps");
            yield return WaitUntil(() => !me.IsAirborne, 3f, "landed");
            yield return PadPress(GamepadButton.West);
            Check(me.DashCooldown > 0f, "X dashes");

            // The dash is let run out first: one still under way carried the monster on from where it is put next,
            // out of reach of the building whenever it faced away from it (the spawn is a random one, so it failed
            // only in some runs).
            yield return WaitUntil(() => !me.IsDashing, 2f, "the dash is over");

            // Beside a building. The HUD no longer names buttons (story 034); the names the game keeps
            // for the pad, which the training hints use, are checked instead.
            // On a side of it clear of its neighbours: the match begins somewhere else every time, and put on a side
            // where another building stands the monster is pushed out of reach.
            int building = NearestStanding(BuildingSize.Large);
            me.Position = BesideBuilding(building);
            AimAt(Layout[building].Position);
            yield return WaitForViewTurned(Layout[building].Position, me.Position);
            _lookTarget = null;
            yield return null;
            PadStick(new Vector2(0f, 0.01f));
            yield return PadPress(GamepadButton.LeftShoulder);
            yield return WaitSeconds(0.2f);
            Log("beside building " + building + ": " + EdgeDistance(building).ToString("F2") + " m from its wall (reach " + Reach.ToString("F2") + "), aim " + (Flow.LocalInput.LastAim - Layout[building].Position).ToString("F1")
                + " from its middle, " + Ui.BuildingsInReach + " in reach, action " + me.Action + ", view " + View.CameraRig.CurrentFollowDistance.ToString("F1") + " m back");
            Check(Flow.LocalInput.UsingGamepad && Flow.LocalInput.PromptLabel(RebindSlot.Action) == Strings.PadAction && Ui.Offered == GameUI.OfferedAction.Grab, "with the pad in use the action is named after its trigger, and here it would grab: " + Flow.LocalInput.PromptLabel(RebindSlot.Action) + ", " + Ui.Offered);
            yield return Screenshot("10-gamepad-prompt");
            // Story 096: the pull goes on only while RT is held.
            _padState.rightTrigger = 1f;
            SendPad();
            yield return WaitUntil(() => me.Action == MonsterAction.Grabbing, 1f, "RT starts the grab");
            yield return WaitSeconds(0.15f);
            Check(Flow.LocalInput.PromptLabel(RebindSlot.CancelGrab) == Strings.PadCancel && Ui.Offered == GameUI.OfferedAction.Pulling, "cancelling is named after B, and the pull is under way: " + Flow.LocalInput.PromptLabel(RebindSlot.CancelGrab) + ", " + Ui.Offered);
            yield return PadPress(GamepadButton.East);
            Check(me.Action == MonsterAction.Free && me.GrabTarget == MonsterState.NoBuilding, "B cancels the grab");
            yield return WaitSeconds(0.2f);
            Check(me.GrabTarget == MonsterState.NoBuilding && !me.IsHolding, "RT still held after B does not start it again");
            _padState.rightTrigger = 0f;
            SendPad();

            // Start pauses; B resumes.
            yield return PadPress(GamepadButton.Start);
            yield return WaitSeconds(0.2f);
            Check(IsShown("Slider_Sensitivity") && Flow.IsPaused, "Start opens the pause window");
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.SelectedControl != null, "the pause window can be steered too");
            yield return PadPress(GamepadButton.East);
            yield return WaitSeconds(0.2f);
            Check(!IsShown("Slider_Sensitivity") && !Flow.IsPaused, "B closes it and the match goes on");

            // A key press switches the prompts back.
            yield return PulseKey(Key.F9);
            Check(!Flow.LocalInput.UsingGamepad, "pressing a key switches the prompts back to the keyboard");

            // The result screen with the pad, at the Steam Deck's size.
            yield return SetWindow(1280, 800);
            CheckUiFitsScreen("HUD at 1280x800");
            yield return Screenshot("11-hud-1280x800");
            sim.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the match ends");
            yield return WaitSeconds(0.5f);

            // Story 039: while the next round of the set counts down, a pad press lands on nothing, so a
            // press meant for the fight cannot take the player to the menu.
            Check(NextRoundCounting, "one round won leaves the set open");
            yield return PadPress(GamepadButton.DpadDown);
            yield return PadPress(GamepadButton.South);
            Check(ui.SelectedControl == null && Flow.State == AppState.InSession, "during the count the pad highlights nothing and leaves nothing: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            yield return Screenshot("12a-gamepad-next-round-count");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            yield return WaitSeconds(0.5f);
            sim.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set ends");
            yield return WaitSeconds(0.5f);
            yield return PadPress(GamepadButton.DpadDown);
            Check(ui.SelectedControl != null && ui.SelectedControl.name == "Btn_ResultDetails", "the result of a decided set highlights 결과 보기: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            CheckUiFitsScreen("result at 1280x800");
            yield return Screenshot("12-gamepad-result-1280x800");

            // Story 053: A opens the window, where the rematch is highlighted; A again asks for it.
            yield return PadPress(GamepadButton.South);
            yield return WaitSeconds(0.3f);
            Check(ui.ResultDetailsOpen && ui.SelectedControl != null && ui.SelectedControl.name == "Btn_Rematch", "A opens the result's window, the rematch highlighted: " + (ui.SelectedControl != null ? ui.SelectedControl.name : "nothing"));
            CheckUiFitsScreen("result window at 1280x800");
            yield return Screenshot("12b-gamepad-result-window-1280x800");
            yield return PadPress(GamepadButton.South);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown || Latest.MatchPhase == MatchPhase.Fighting, 19f, "A asks for the rematch");
            Check(Latest.MatchPhase != MatchPhase.Finished, "the rematch starts from the pad");
            yield return SetWindow(1280, 720);
        }
    }
}
#endif
