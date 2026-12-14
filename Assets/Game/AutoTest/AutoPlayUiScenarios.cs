#if AUTOTEST
using System.Collections;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>End-to-end runs that go through the real screens with virtual mouse clicks.</summary>
    public sealed partial class AutoPlayDriver
    {
        AiBrain _brain;

        // Where each control of the menu lives (story 049: a home screen and the mode cards; the
        // settings and the way out are on the title screen).
        static readonly string[] HomePageControls = { "Btn_Play", "Btn_Profile", "Btn_Gems", "Btn_HomeSettings", "Btn_Shop", "Btn_Customize", "Btn_Achievements", "Btn_BattlePass", "Btn_ModeChip", "Btn_Stage" };

        // Story 050: the name is typed in the profile window, which the home screen opens.
        static readonly string[] ProfileControls = { "Field_PlayerName", "Btn_ProfileAchievements", "Btn_CloseProfile" };
        static readonly string[] PlayPageControls = { "Btn_SoloSetup", "Btn_TrainingNew", "Btn_ModeSelect", "Btn_ModePrev", "Btn_ModeNext", "Btn_ModesBack" };
        static readonly string[] TitleControls = { "Btn_Start", "Btn_Settings", "Btn_TitleQuit" };

        /// <summary>
        /// The old menu's ways into a game, which are now a mode card and the home screen's play button
        /// (story 049): the mode a press of one of them stands for, or null for any other control.
        /// A room is the size the settings say, as it was when hosting from the old menu.
        /// </summary>
        static MenuMode? LegacyModeOf(string name, GameFlow flow)
        {
            switch (name)
            {
                case "Btn_Single": return MenuMode.Solo;
                case "Btn_Training": return MenuMode.Training;
                case "Btn_Find":
                    return (MenuMode)Mathf.Clamp(flow.Settings.RoomSize - 2, 0, 2);
                default: return null;
            }
        }

        /// <summary>
        /// The control a check means by a name. The settings open from the title's plate and from home's gear: a
        /// check that only wants them open presses the one on the screen that is up, since going to the title
        /// loads the city of its scene (story 130).
        /// </summary>
        static string MenuName(string name)
        {
            if (name != "Btn_Settings")
            {
                return name;
            }

            GameFlow flow = FindAnyObjectByType<GameFlow>();
            return flow != null && flow.State == AppState.Menu && !flow.TitleShowing ? "Btn_HomeSettings" : name;
        }

        /// <summary>
        /// The title asked for from the menu, and waited for: it stands over the opening's last scene, whose city
        /// is loaded for it behind the loading screen (story 130).
        /// </summary>
        IEnumerator ShowTitleAndWait()
        {
            if (!Flow.TitleShowing)
            {
                Flow.ShowTitle();
            }

            yield return WaitUntil(() => Ui.TitleOpen && !AppSession.Current.Covered, TitleSceneSeconds, "the title's scene is up");
        }

        /// <summary>
        /// Brings up the menu page that holds a control, when the menu is up. A shortcut
        /// for checks about something else; the way through the pages by their own buttons is checked
        /// by the "menu-pages" scenario.
        /// </summary>
        static void TurnMenuTo(string name)
        {
            GameUI ui = FindAnyObjectByType<GameUI>();
            GameFlow flow = FindAnyObjectByType<GameFlow>();
            if (ui != null)
            {
                // A setting on another tab of the open settings window: open its tab first, as a player would.
                ui.ShowSettingsTabOf(name);

                // Something in the result's window, or a button the window covers (story 051).
                ui.ShowResultDetailsOf(name);
            }

            if (ui == null || flow == null || flow.State != AppState.Menu)
            {
                return;
            }

            if (System.Array.IndexOf(TitleControls, name) >= 0)
            {
                // The title's own: a check goes to the title itself, and waits for its scene (story 130).
                return;
            }

            // A mode card is looked at with it in the middle.
            if (name.StartsWith("Mode_", System.StringComparison.Ordinal) && System.Enum.TryParse(name.Substring(5), out MenuMode card))
            {
                if (flow.TitleShowing)
                {
                    flow.DismissTitle();
                }

                if (ui.CurrentMenuPage != GameUI.MenuPage.Play || ui.CentredMode != card)
                {
                    ui.SelectModeForTesting(card);
                    ui.ShowMenuPageForTesting(GameUI.MenuPage.Play);
                }

                return;
            }

            bool profile = System.Array.IndexOf(ProfileControls, name) >= 0;
            bool home = profile || System.Array.IndexOf(HomePageControls, name) >= 0;
            bool play = System.Array.IndexOf(PlayPageControls, name) >= 0;
            if ((home || play) && flow.TitleShowing)
            {
                flow.DismissTitle();
            }

            if (home && ui.CurrentMenuPage != GameUI.MenuPage.Home)
            {
                ui.ShowMenuPageForTesting(GameUI.MenuPage.Home);
            }

            if (profile || home || play)
            {
                // The profile window is opened for what is in it, and shut for what is behind it.
                ui.ShowProfileForTesting(profile);
            }

            if (play)
            {
                // A control on one card is pressed with its card in the middle. Otherwise the cards
                // are left as they are, so a check can turn them step by step.
                if (name == "Btn_SoloSetup" && (ui.CurrentMenuPage != GameUI.MenuPage.Play || ui.CentredMode != MenuMode.Solo))
                {
                    ui.SelectModeForTesting(MenuMode.Solo);
                    ui.ShowMenuPageForTesting(GameUI.MenuPage.Play);
                }
                else if (name == "Btn_TrainingNew" && (ui.CurrentMenuPage != GameUI.MenuPage.Play || ui.CentredMode != MenuMode.Training))
                {
                    ui.SelectModeForTesting(MenuMode.Training);
                    ui.ShowMenuPageForTesting(GameUI.MenuPage.Play);
                }
                else if (ui.CurrentMenuPage != GameUI.MenuPage.Play)
                {
                    ui.ShowMenuPageForTesting(GameUI.MenuPage.Play);
                }
            }
        }

        /// <summary>Finds a control, turning the menu to its page first.</summary>
        static GameObject MenuFind(string name)
        {
            name = MenuName(name);
            TurnMenuTo(name);
            return GameObject.Find(name);
        }

        IEnumerator ClickButton(string name)
        {
            // Story 090: rooms are online, and the list's own button opens one there; the scenarios of two or more
            // copies on one machine open their room on this machine's port instead, as only a test build can.
            if (name == "Btn_Host" && Flow != null && Flow.State == AppState.Menu)
            {
                if (Flow.TitleShowing)
                {
                    Flow.DismissTitle();
                }

                Flow.HostOnline();
                yield return null;
                yield break;
            }

            // The old menu's ways into a game choose a mode and press play (story 049).
            MenuMode? mode = Flow != null && Flow.State == AppState.Menu ? LegacyModeOf(name, Flow) : null;
            if (mode.HasValue)
            {
                if (Flow.TitleShowing)
                {
                    Flow.DismissTitle();
                }

                Ui.SelectModeForTesting(mode.Value);
                yield return ClickButton("Btn_Play");
                yield break;
            }

            // A row of chips (quality, screen mode, text size, language) is pressed on the chip of its next value.
            GameUI settingsUi = FindAnyObjectByType<GameUI>();
            if (settingsUi != null)
            {
                name = settingsUi.SettingsPressTarget(name);
            }

            name = MenuName(name);

            // Story 053: the shop, dress-up, achievements and battle pass are the lobby's signs; they can be
            // pressed once the camera is back on the square (after a shop's window, it swings back).
            if (name == "Btn_Shop" || name == "Btn_Customize" || name == "Btn_Achievements" || name == "Btn_BattlePass")
            {
                float waited = 0f;
                while (MenuFind(name) == null && waited < 5f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            GameObject button = MenuFind(name);
            if (button == null)
            {
                Fail("button not found: " + name);
                yield break;
            }

            var rect = button.GetComponent<RectTransform>();
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, rect.position);
            yield return null;
            yield return null;
            yield return null;
            Log("click " + name + " at " + _mousePosition);

            // The on-screen action button pulls a building up while it is held (story 096): held through the pull.
            bool pull = name == "Touch_Action" && PullOffered;
            _pullHeld = false;
            _leftButton = true;
            yield return null;
            yield return null;
            if (pull)
            {
                HoldThroughThePull(false);
                yield return null;
                yield break;
            }

            _leftButton = false;
            yield return null;
            yield return null;
            yield return null;
        }

        bool _resultsHeld;

        /// <summary>Long enough for any scenario's look at a result; <see cref="NextRound"/> cuts it short.</summary>
        const float ResultHoldSeconds = 60f;

        /// <summary>True while a finished round of an open set counts down to the next one (story 039).</summary>
        bool NextRoundCounting => Latest.MatchPhase == MatchPhase.Finished && Latest.PhaseTimer > 0f;

        /// <summary>
        /// For a scenario that looks at a result at length: the next round of an open set waits this
        /// long instead of the game's own few seconds. <see cref="NextRound"/> does not wait it out.
        /// </summary>
        void HoldResults(float seconds)
        {
            Flow.Config.NextRoundDelaySeconds = seconds;
            _resultsHeld = true;
        }

        /// <summary>
        /// Moves on from a finished round. A round that left the set open goes on by itself, with the
        /// count where the rematch button was (story 039); one that decided the set needs the button.
        /// Returns at once when the next round has already begun.
        /// </summary>
        IEnumerator NextRound()
        {
            if (Latest.MatchPhase != MatchPhase.Finished)
            {
                yield break;
            }

            if (!NextRoundCounting)
            {
                yield return ClickButton("Btn_Rematch");
                yield break;
            }

            Check(GameObject.Find("Btn_Rematch") == null && GameObject.Find("Result_NextRound") != null, "between rounds of a set the count stands where the rematch button was");
            if (_resultsHeld && Flow.Session.IsServer)
            {
                Flow.Session.Simulation.ScheduleNextRound(0.1f);
            }

            yield return WaitUntil(() => Latest.MatchPhase != MatchPhase.Finished, Flow.Config.NextRoundDelaySeconds + 18f, "the next round of the set begins by itself");
        }

        void CheckUiFitsScreen(string label)
        {
            int checkedCount = 0;
            int outside = 0;
            var corners = new Vector3[4];
            foreach (Graphic graphic in FindObjectsByType<Graphic>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                // Lettering on the lobby's signs (story 053) is in the world, not on the screen. A plate's
                // sticker piece (StickerFace, story 054) has its white border and shadow outside the plate,
                // which may run off a screen's edge as a drop shadow did: the plate under it is what is checked.
                if (graphic.canvas == null || graphic.canvas.renderMode == RenderMode.WorldSpace || graphic.color.a <= 0f || graphic.GetComponentInParent<Mask>() != null
                    || (graphic.name == "Sticker" && graphic.transform.parent != null && graphic.transform.parent.GetComponent<StickerFace>() != null))
                {
                    continue;
                }

                // The game's cursor (story 129) follows the pointer and hangs past the screen's edge when the pointer
                // is at it: it is no part of the layout.
                if (GameCursor.Current != null && graphic.canvas == GameCursor.Current.Canvas)
                {
                    continue;
                }

                // A comic word (story 095) stands where a monster was hit, and that is the world's place, not the
                // layout's: with the computer's monsters fighting each other it can be at the screen's edge.
                if (graphic.transform.parent != null && graphic.transform.parent.name.StartsWith("HitWord"))
                {
                    continue;
                }

                graphic.rectTransform.GetWorldCorners(corners);
                checkedCount++;
                bool inside = corners[0].x >= -1f && corners[0].y >= -1f && corners[2].x <= Screen.width + 1f && corners[2].y <= Screen.height + 1f;
                bool textFits = true;
                if (graphic is Text text && !string.IsNullOrEmpty(text.text))
                {
                    // A text that is fitted to its box cannot run past it; whether it was cut short is checked separately.
                    textFits = text.resizeTextForBestFit || text.preferredWidth <= text.rectTransform.rect.width + 2f;
                }

                if (!inside || !textFits)
                {
                    outside++;
                    Log("off-screen or overflowing: " + graphic.name + " in " + graphic.transform.parent.name + (graphic is Text t ? " '" + t.text + "'" : string.Empty));
                }
            }

            Check(checkedCount > 0 && outside == 0, label + " fits " + Screen.width + "x" + Screen.height + " (" + checkedCount + " elements)");
        }

        IEnumerator SetWindow(int width, int height)
        {
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
            yield return WaitSeconds(0.6f);
            Log("window now " + Screen.width + "x" + Screen.height);
        }

        IEnumerator PlayToWin()
        {
            int throws = 0;
            while (Latest.MatchPhase == MatchPhase.Fighting && throws < 14)
            {
                int target = NearestStanding(BuildingSize.Large);
                target = target >= 0 ? target : NearestStanding();
                if (target >= 0)
                {
                    yield return GrabBuilding(target);
                    if (Latest.MatchPhase != MatchPhase.Fighting)
                    {
                        break;
                    }

                    int held = Me.Held != MonsterState.NoBuilding ? Me.Held : target;
                    yield return ApproachFoeWithin(SpecAt(held).MaxRange * 0.7f);
                    if (Latest.MatchPhase != MatchPhase.Fighting)
                    {
                        break;
                    }

                    AimAt(Foe.Position);
                    yield return WaitSeconds(0.4f);
                    yield return PulseLeftMouse();
                    throws++;
                    float launched = Time.realtimeSinceStartup + 1f;
                    while (View.ActiveThrowCount == 0 && Time.realtimeSinceStartup < launched)
                    {
                        yield return null;
                    }

                    // A round can end with the building still in the air (a defence shell finishing the opponent):
                    // it then never lands.
                    yield return WaitUntil(() => View.ActiveThrowCount == 0 || Latest.MatchPhase != MatchPhase.Fighting, 4f, "landing " + throws);
                    yield return WaitSeconds(0.25f);
                }

                yield return null;
            }

            // The round is over: stop steering the view at where the opponent last stood. Left on, it
            // would turn the view in the next round as soon as the pointer is captured again.
            _lookTarget = null;
            Log("player made " + throws + " throws");
        }

        IEnumerator EndToEndScenario()
        {
            Flow.AiCreated += brain =>
            {
                _brain = brain;
                brain.Passive = true;
            };

            yield return WaitSeconds(1.5f);
            Check(Flow.State == AppState.Menu, "game opens on the menu");
            // The menu opens at home (story 050): play, the mode and who is playing.
            foreach (string name in new[] { "Btn_Play", "Btn_ModeChip", "Btn_Profile" })
            {
                Check(GameObject.Find(name) != null, "menu shows " + name);
            }

            CheckUiFitsScreen("menu");
            yield return Screenshot("01-menu-1280x720");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 23f, "countdown after clicking play");
            yield return WaitSeconds(0.2f);
            Vector2 firstStart = Me.Position;
            Vector2 firstFoeStart = Foe.Position;
            Check(GameObject.Find("Btn_Play") == null, "menu hides during the match");
            CheckUiFitsScreen("hud countdown");
            yield return Screenshot("02-countdown");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "fighting");
            yield return WaitSeconds(0.2f);
            yield return Screenshot("03-go-banner");
            yield return WaitSeconds(1.2f);
            CheckUiFitsScreen("hud");
            yield return Screenshot("04-hud-1280x720");

            // The window is resized while the result is up; the next round of the set waits for that.
            HoldResults(ResultHoldSeconds);
            yield return PlayToWin();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 6f, "first match finished");
            Check(Latest.Winner == View.LocalSlot, "player won the first match");
            yield return WaitSeconds(0.4f);
            Check(GameObject.Find("Result_NextRound") != null && GameObject.Find("Btn_ResultDetails") == null && GameObject.Find("Btn_ToMenu") == null, "an open set's result shows only the count to the next round");
            CheckUiFitsScreen("result");
            yield return Screenshot("05-result-win");

            yield return SetWindow(1920, 1080);
            CheckUiFitsScreen("result at large size");
            yield return Screenshot("06-result-1920x1080");

            yield return NextRound();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown, 21f, "second countdown");
            Check(Mathf.Approximately(Me.Health, Flow.Config.MaxHealth), "rematch restored health");
            yield return WaitSeconds(0.1f);
            CheckStartPlacement();
            Check(Me.Position != firstStart || Foe.Position != firstFoeStart, "the rematch starts from different places");
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Fighting, 21f, "second fight");
            yield return WaitSeconds(0.9f);
            CheckUiFitsScreen("hud at large size");
            yield return Screenshot("07-hud-1920x1080");

            Log("second match: AI wakes up, player stands still");
            _brain.Passive = false;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, Flow.Config.MatchSeconds + 5f, "second match finished");
            Check(Latest.Winner == 1 - View.LocalSlot, "idle player lost the second match to the AI");
            yield return WaitSeconds(0.4f);
            Check(FindAnyObjectByType<SkylineSquabble.Presentation.AudioDirector>().TimesPlayed(SkylineSquabble.Presentation.AudioDirector.Cue.Lose) > 0, "lose jingle played");
            yield return Screenshot("08-result-lose");

            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && GameObject.Find("Btn_Play") != null, 6f, "back at the menu");
            CheckUiFitsScreen("menu at large size");
            yield return Screenshot("09-menu-1920x1080");
            yield return SetWindow(1280, 720);

            yield return WaitUntil(() => !Flow.Launcher.IsBusy, 8f, "session torn down");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 23f, "third match starts from the menu");
            Check(Flow.State == AppState.InSession, "a new session starts after returning to the menu");
            yield return WaitSeconds(0.5f);
        }

        IEnumerator EscScenario()
        {
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Fighting, 25f, "fighting");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.2f);
            Check(GameObject.Find("Btn_SettingsToMenu") != null, "esc opens settings with a way out");
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "the button returns to the menu");
            Check(Flow.State == AppState.Menu, "the player can leave the match");
        }
    }
}
#endif
