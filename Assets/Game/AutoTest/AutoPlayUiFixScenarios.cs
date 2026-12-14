#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The screen fixes of story 033 that no older scenario walks through: the menu behind a window,
    /// the address on the room list, the warning under the menu, and a result screen with nothing left
    /// over from the fight.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        static readonly Color NoticeYellow = new Color32(0xF9, 0xD8, 0x4A, 0xFF);

        partial void SelectUiFix(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "ui-033": routine = UiFixMenuScenario(); break;
                case "ui-033b": routine = UiFixOptionsScenario(); break;
                case "defence-result": routine = DefenceResultScenario(); break;
            }
        }

        IEnumerator UiFixMenuScenario()
        {
            yield return WaitSeconds(1.5f);
            Check(!IsShown("Field_Address") && !IsShown("Btn_Join"), "the menu no longer asks for an address");
            // Story 050: home has the monster on its podium in the middle, who is playing at the top left,
            // the gems and the settings at the top right, the shop, dress-up and the achievements down the
            // left, the battle pass at the foot of them, and the mode and play at the bottom right.
            foreach (string name in new[] { "Btn_Play", "Btn_Profile", "Btn_Gems", "Btn_HomeSettings", "Btn_Shop", "Btn_Customize", "Btn_Achievements", "Btn_BattlePass", "Btn_ModeChip" })
            {
                Rect box = ScreenRect(name);
                Check(box.xMin >= 0f && box.xMax <= Screen.width && box.yMin >= 0f && box.yMax <= Screen.height, name + " is inside the screen: " + box);
            }

            Rect playBox = ScreenRect("Btn_Play");
            Check(playBox.center.x > Screen.width * 0.7f && playBox.yMax < Screen.height * 0.35f, "play is at the foot, on the right: " + playBox);
            Check(ScreenRect("Btn_Shop").xMax < Screen.width * 0.3f && Mathf.Abs(ScreenRect("Btn_Stage").center.x - (Screen.width * 0.5f)) < Screen.width * 0.02f, "the ways on are at the left, the monster in the middle");
            Check(GameObject.Find("Btn_Quit") == null && GameObject.Find("Btn_Intro") == null && GameObject.Find("Btn_Credits") == null && GameObject.Find("Btn_Language") == null,
                "the row under the plates is gone: quit, opening, credits and language are in the settings (story 037)");
            Check(GameObject.Find("Menu_FirstHint") == null, "the menu no longer tells a first-time player where to go");
            CheckUiFitsScreen("menu without the address row");
            yield return Screenshot("01-menu-home");

            // A window opened from the menu has the screen to itself.
            foreach ((string open, string close, string shot) in new[]
            {
                ("Btn_Settings", "Btn_CloseSettings", "02-settings-alone"),
                ("Btn_Customize", "Btn_CloseCustomize", "03-customise-alone"),
                ("Btn_Achievements", "Btn_CloseAchievements", "04-achievements-alone")
            })
            {
                yield return ClickButton(open);
                yield return WaitSeconds(0.3f);
                Check(IsShown(close), open + " opens its window");
                Check(!IsShown("Menu") && !IsShown("Btn_ModeChip") && !IsShown("Btn_Play"), "the menu steps aside behind " + close);
                yield return Screenshot(shot);
                yield return ClickButton(close);
                yield return WaitSeconds(0.3f);
                Check(IsShown("Btn_Play") && IsShown("Btn_ModeChip"), "the menu is back after " + close);
            }

            // The credits come from the settings window and go back to it.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsCredits");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_CloseCredits") && !IsShown("Btn_CloseSettings") && !IsShown("Menu"), "the credits have the screen to themselves");
            yield return Screenshot("05-credits-alone");
            yield return ClickButton("Btn_CloseCredits");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_CloseSettings") && !IsShown("Menu"), "closing them goes back to the settings");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_Play") && IsShown("Btn_ModeChip"), "the menu is back after the settings");

            // No screen asks for an address (story 035): the room list is names to press, and nothing else.
            yield return ClickButton("Btn_Find");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "room list open");
            Check(GameObject.Find("Field_Address") == null && GameObject.Find("Btn_Join") == null && GameObject.Find("Rooms_Notice") == null, "the room list has no address row");
            Check(IsShown("Rooms_Mode"), "the one line under the title says which battle's rooms these are (story 090)");
            CheckUiFitsScreen("room list without an address row");
            yield return Screenshot("06-rooms-names-only");
            yield return ClickButton("Btn_CloseRooms");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "back at the menu");

            // A room that is gone by the time it is joined: back at the menu, the warning stands beside the sign.
            Flow.JoinOnline("127.0.0.1");
            yield return WaitUntil(() => Flow.State == AppState.Connecting, 3f, "connecting");
            yield return WaitUntil(() => Flow.State == AppState.Menu && Flow.Notice.Length > 0, 20f, "failed and back at the menu");
            yield return WaitSeconds(0.3f);
            Check(UiText("Menu_Notice") == Strings.NoticeJoinFailed, "the menu says what went wrong: " + UiText("Menu_Notice"));
            Rect plate = ScreenRect("MenuNoticePlate");

            // At the top in the middle, over the monster and clear of the profile and the gems (story 050).
            Rect profile = ScreenRect("Btn_Profile");
            Rect gems = ScreenRect("Btn_Gems");
            Color plateColor = GameObject.Find("MenuNoticePlate").GetComponent<Image>().color;
            Check(((Vector4)(plateColor - NoticeYellow)).magnitude < 0.02f, "the warning is on a yellow warning sign: " + plateColor);
            Check(plate.yMin > Screen.height * 0.6f && Mathf.Abs(plate.center.x - (Screen.width * 0.5f)) < Screen.width * 0.05f && !plate.Overlaps(profile) && !plate.Overlaps(gems), "it stands at the top in the middle, clear of the profile and the gems: " + plate);
            CheckUiFitsScreen("menu with a warning");
            yield return Screenshot("08-menu-warning");

            yield return SwitchLanguage();
            CheckUiFitsScreen("English menu without the address row");
            yield return ClickButton("Btn_Find");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "English room list open");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("English room list");
            yield return Screenshot("09-rooms-english");
            yield return ClickButton("Btn_CloseRooms");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "back at the English menu");
        }

        /// <summary>
        /// Every text is drawn large (once an option, the only size since 2026-11-29): no text is drawn
        /// smaller than it was built, most are drawn larger, and none is cut short. Sizes are compared through the largest ratio found, because
        /// the size a fitted text reports is in screen pixels, not in the screen's own units.
        /// </summary>
        /// <param name="mostLarger">False where the lines already fill their width and cannot grow: the English
        /// menu's direction lines, which since the menu has pages (2026-11-28) are the longest words on it.</param>
        void CheckLargeText(string label, bool mostLarger = true)
        {
            GameUI ui = Ui;
            var measured = new List<(Text Text, int Built, float Used)>();
            float scale = 0f;
            foreach (Text text in FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (text.text.Length == 0 || !ui.TryBuiltSize(text, out int built) || !text.resizeTextForBestFit)
                {
                    continue;
                }

                float used = text.cachedTextGenerator.fontSizeUsedForBestFit;
                measured.Add((text, built, used));
                scale = Mathf.Max(scale, used / (built * GameUI.LargeTextFactor));
            }

            int larger = 0;
            int smaller = 0;
            int cut = 0;
            foreach ((Text text, int built, float used) in measured)
            {
                float drawn = used / scale;
                larger += drawn > built + 0.5f ? 1 : 0;
                bool tooSmall = drawn < built - 0.5f;
                bool cutShort = !text.text.Contains("<") && text.cachedTextGenerator.characterCountVisible < text.text.TrimEnd().Length;
                smaller += tooSmall ? 1 : 0;
                cut += cutShort ? 1 : 0;
                if (tooSmall || cutShort)
                {
                    Log("large text problem: " + text.name + " in " + text.transform.parent.name + " '" + text.text + "' built " + built + " drawn " + drawn.ToString("F1") + " visible " + text.cachedTextGenerator.characterCountVisible + "/" + text.text.Length);
                }
            }

            Check(measured.Count > 0 && smaller == 0 && cut == 0, label + ": no text is smaller than before or cut short (" + measured.Count + " fitted texts)");
            if (mostLarger)
            {
                Check(larger * 2 >= measured.Count, label + ": most texts are drawn larger: " + larger + " of " + measured.Count);
            }
        }

        /// <summary>The settings rows, large text, colour assist, set dots, preview framing and the language row (story 033, second half).</summary>
        IEnumerator UiFixOptionsScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            Check(Strings.Title == "SKYLINE SQUABBLE", "the game's name carries no working name of the build: " + Strings.Title);

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(GameObject.Find("Btn_TextSize") == null && IsShown("Btn_ColorAssist") && IsShown("Btn_SettingsLanguage"), "settings has colour assist and language, and no text size: every text is large (2026-11-29)");
            Check(ButtonText("Btn_ColorAssist") == Strings.SettingOff && ButtonText("Btn_SettingsLanguage") == "한국어", "they start at off and Korean");
            Rect panel = ScreenRect("SettingsPanel");
            // Story 050 (draft 1): the bottom chips stand in a row under the window, on the screen.
            Check(ScreenRect("Btn_SettingsLanguage").yMin > ScreenRect("Btn_SettingsQuit").yMax && ScreenRect("Btn_SettingsLanguage").yMin > panel.yMin && ScreenRect("Btn_SettingsQuit").yMin >= 0f,
                "the last row sits inside the panel, above the bottom chips, which stay on the screen");
            CheckUiFitsScreen("settings with the new rows");
            yield return Screenshot("12-settings-new-rows");

            yield return ClickButton("Btn_ColorAssist");
            yield return WaitSeconds(0.3f);
            Check(Flow.Settings.ColorAssist && ButtonText("Btn_ColorAssist") == Strings.SettingOn, "colour assist is on, and the row says so");
            CheckUiFitsScreen("settings in large text");
            CheckLargeText("settings");
            yield return Screenshot("13-settings-large-text");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("menu in large text");
            CheckLargeText("menu");
            yield return Screenshot("14-menu-large-text");

            // The preview keeps the whole monster in the picture through each dance, tallest hat on.
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.4f);
            CheckUiFitsScreen("customise in large text");
            CheckLargeText("customise");
            Camera lens = View.Preview.Lens;
            for (int dance = 0; dance < SkylineSquabble.Networking.NetProtocol.LookDanceCount; dance++)
            {
                Flow.Settings.LookHat = SkylineSquabble.Networking.NetProtocol.LookHatCount - 1;
                Flow.Settings.LookDance = dance;
                View.SetMenuLook(Flow.Settings.PackedLook);
                float lowest = 1f;
                float highest = 0f;
                float narrowest = 1f;
                float widest = 0f;
                float until = Time.realtimeSinceStartup + 2.2f;
                while (Time.realtimeSinceStartup < until)
                {
                    // The monster's outline is taken at its own depth: the corners of its bounding boxes
                    // nearer the camera would project well outside a monster that is in fact inside the picture.
                    bool any = false;
                    var whole = new Bounds();
                    foreach (Renderer part in View.Monsters[0].Renderers)
                    {
                        if (!part.enabled || !part.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        if (any)
                        {
                            whole.Encapsulate(part.bounds);
                        }
                        else
                        {
                            whole = part.bounds;
                            any = true;
                        }
                    }

                    if (any)
                    {
                        Vector3 centre = whole.center;
                        float halfWidth = Mathf.Max(whole.extents.x, whole.extents.z);
                        lowest = Mathf.Min(lowest, lens.WorldToViewportPoint(new Vector3(centre.x, whole.min.y, centre.z)).y);
                        highest = Mathf.Max(highest, lens.WorldToViewportPoint(new Vector3(centre.x, whole.max.y, centre.z)).y);
                        narrowest = Mathf.Min(narrowest, lens.WorldToViewportPoint(centre - (lens.transform.right * halfWidth)).x);
                        widest = Mathf.Max(widest, lens.WorldToViewportPoint(centre + (lens.transform.right * halfWidth)).x);
                    }

                    yield return null;
                }

                Log("preview, dance " + dance + ": monster spans " + lowest.ToString("F2") + " to " + highest.ToString("F2") + " up the picture, " + narrowest.ToString("F2") + " to " + widest.ToString("F2") + " across; lens " + lens.fieldOfView.ToString("F0") + " degrees");
                // The head was what got cut off, so the top is what is held to the picture's edge. The other
                // three sides are logged: bounding boxes are looser than the monster, most of all at its feet.
                // Since 2026-11-29 the monster stands on its podium in the picture, so its feet are well up it.
                Check(highest <= 1f && lowest < 0.45f && highest > 0.5f, "the monster's head and hat stay in the preview through dance " + dance + ": " + lowest.ToString("F2") + " to " + highest.ToString("F2") + " up, " + narrowest.ToString("F2") + " to " + widest.ToString("F2") + " across");
                if (dance == 0)
                {
                    yield return Screenshot("15-preview-hop-in-frame");
                }
            }

            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);

            yield return ClickButton("Btn_Achievements");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("achievements in large text");
            CheckLargeText("achievements");
            yield return ClickButton("Btn_CloseAchievements");
            yield return WaitSeconds(0.3f);

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsCredits");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("credits in large text");
            CheckLargeText("credits");
            yield return ClickButton("Btn_CloseCredits");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);

            // The room list: large text fits, and the three dots light up in turn without moving the words. Since
            // story 090 the list is read online and the dots stop once it has been read, so a stand-in keeps it looking.
            IOnlineBackend services = Flow.Matchmaker.Backend;
            Flow.Matchmaker.Backend = new StandInRooms { Silent = true };
            yield return ClickButton("Btn_Find");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "room list open");
            yield return WaitSeconds(0.3f);
            CheckUiFitsScreen("room list in large text");
            CheckLargeText("room list");
            var status = GameObject.Find("Rooms_Status").GetComponent<Text>();
            var seenTexts = new HashSet<string>();
            float firstWidth = status.preferredWidth;
            float widthChange = 0f;
            float watchUntil = Time.realtimeSinceStartup + 1.6f;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                seenTexts.Add(status.text);
                widthChange = Mathf.Max(widthChange, Mathf.Abs(status.preferredWidth - firstWidth));
                yield return null;
            }

            Check(seenTexts.Count == 3, "the searching dots light up one after another: " + seenTexts.Count + " different states");
            Check(widthChange < 0.5f, "and the words do not shift as they do: width changed by " + widthChange.ToString("F2"));
            yield return Screenshot("16-rooms-large-text");
            yield return ClickButton("Btn_CloseRooms");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "menu");
            Flow.Matchmaker.Backend = services;

            // In a round: the assist colours, the set dots, and the language row out of reach.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.8f);
            int mine = View.LocalSlot;
            int needed = Flow.Config.RoundsToWinSet;
            Color bar0 = GameObject.Find("Hud_Health0").GetComponent<Image>().color;
            Color bar1 = GameObject.Find("Hud_Health1").GetComponent<Image>().color;
            // The players' colours come from the colour-blind set (2026-11-28: four colours, the monster's own first).
            Check(ColourGap(bar0, PlayerColors.Of(View.ColourOf(0), true)) < 0.01f && ColourGap(bar1, PlayerColors.Of(View.ColourOf(1), true)) < 0.01f && ColourGap(bar0, bar1) > 0.3f,
                "with colour assist the bars wear the assist colours: " + bar0 + " " + bar1);
            // Story 050: a round won is a star by the winner's name; nothing stands there before one is won.
            Check(needed > 1 && !IsShown("Hud_SetPip0_0") && !IsShown("Hud_SetPip1_0") && GameObject.Find("Hud_SetPipBack0_0") == null, "no star stands by a name before a round is won");
            Check(ScreenRect("Hud_Hp" + mine).xMax < ScreenRect("Hud_TimerPlate").xMin && ScreenRect("Hud_Health" + mine).xMax < ScreenRect("Hud_TimerPlate").xMin, "my bar and its number stay clear of the clock");
            CheckUiFitsScreen("HUD in large text");
            CheckLargeText("HUD");
            yield return Screenshot("17-hud-assist-colours-set-dots");

            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_SettingsLanguage") && !Interactable("Btn_SettingsLanguage"), "the language cannot be changed in the middle of a round");
            CheckUiFitsScreen("pause in large text");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);

            Flow.Session.Simulation.ApplyHazardHit(1 - mine, Flow.Config.MaxHealth * 2f, Me.Position);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(0.6f);
            CheckUiFitsScreen("result in large text");
            CheckLargeText("result");
            // Since story 034 the player's colour on the result is a chip beside the name.
            Color statName = MenuFind("Result_StatChip1").GetComponent<Image>().color;
            Check(ColourGap(statName, PlayerColors.Of(View.ColourOf(1), true)) < 0.01f, "the result uses the assist colours too: " + statName);
            yield return Screenshot("18-result-large-text");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "second round");
            yield return WaitSeconds(0.5f);
            Check(Flow.Session.Wins(mine) == 1 && IsShown("Hud_SetPip" + mine + "_0") && !IsShown("Hud_SetPip" + mine + "_1") && !IsShown("Hud_SetPip" + (1 - mine) + "_0"), "one star stands by the name of the round's winner");
            yield return Screenshot("19-set-dot-after-a-win");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && IsShown("Btn_Play"), 6f, "menu");

            // The language from the settings window; the loading screen in between is in bold like the rest.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsLanguage");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the scene reloads for the new language");
            // The lettering has one weight (story 034), so what is checked is that the loading screen is set in it.
            Check(IsShown("Loading_Logo") && GameObject.Find("Loading_Label").GetComponent<Text>().font == UiFont.Get(), "the loading screen shows the logo and is set in the same lettering as every other screen");
            yield return Screenshot("20-loading-lettering");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null, 40f, "the menu is back");
            yield return WaitSeconds(0.5f);
            Check(Strings.Language == GameLanguage.English && ButtonText("Btn_Single") == "Single Player", "the settings row switched the language");
            // The menu's page was just turned to read a line: its words are laid out on the next frame.
            yield return WaitSeconds(0.2f);
            CheckUiFitsScreen("English menu in large text");
            CheckLargeText("English menu", false);
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(ButtonText("Btn_SettingsLanguage") == "English" && Flow.Settings.ColorAssist, "the options survived the reload and the row names the language in use");
            CheckUiFitsScreen("English settings in large text");
            CheckLargeText("English settings");
            yield return Screenshot("21-settings-english-large");
            yield return ClickButton("Btn_CloseSettings");
        }

        /// <summary>True when a shown text under the named screen reads exactly this.</summary>
        static bool UiTextUnder(string screen, string content)
        {
            GameObject found = GameObject.Find(screen);
            if (found == null)
            {
                return false;
            }

            foreach (Text text in found.GetComponentsInChildren<Text>(false))
            {
                if (text.text == content)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A round that ends with a tank's shell in the air and a damage number on screen leaves neither on the result.</summary>
        IEnumerator DefenceResultScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig config = Force.Config;
            GameSimulation sim = Flow.Session.Simulation;
            int theirs = 1 - View.LocalSlot;

            DefenceTank gunner = Force.Tanks[0];
            Force.BenchAllExcept(gunner);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimMe.Position = stand;
            gunner.PlaceForTesting(stand + (Vector2.left * 45f), 90f);
            gunner.HoldPosition = true;
            gunner.Calm();
            yield return StandInTheOpen();
            SimMe.Position = stand;
            AimAt(gunner.Position);
            yield return WaitUntil(() => gunner.State == AlertState.Alert, 5f, "the tank spots the monster");
            gunner.HoldPosition = false;
            yield return WaitSeconds(0.6f);
            _lookTarget = null;
            yield return WaitUntil(() => Force.ShellsFired >= 1, config.FireIntervalSeconds + 2f, "the tank fires");
            yield return null;
            int inFlight = Force.VisibleShellParts;
            Check(inFlight >= 2, "a shell and its landing ring are showing when the round is about to end: " + inFlight);

            // The round ends on a hit, which also puts a damage number up.
            sim.ApplyHazardHit(theirs, Flow.Config.MaxHealth * 2f, SimMe.Position);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return null;
            yield return null;
            Check(Force.VisibleShellParts == 0, "the shell and its ring are put away with the round: " + Force.VisibleShellParts);
            Check(Ui.VisiblePopups == 0, "no damage number is left over the result: " + Ui.VisiblePopups);
            yield return WaitSeconds(0.4f);
            Check(Latest.Winner == View.LocalSlot && IsShown("Result_Plate"), "the result is shown with its plate");
            Check(GameObject.Find("Result_Detail") == null, "the result gives the score with no remark about it (story 034)");

            CheckUiFitsScreen("result");
            yield return Screenshot("11-result-nothing-left-over");
            yield return SetWindow(1280, 800);
            CheckUiFitsScreen("result at 1280x800");
            yield return SetWindow(1280, 720);
        }
    }
}
#endif
