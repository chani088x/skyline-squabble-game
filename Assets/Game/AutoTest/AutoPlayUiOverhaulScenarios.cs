#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// What story 034 added and no older scenario walks through: the signpost's own behaviour (the
    /// lit line, the title, nothing that coaches), the reduce-motion switch, and the screens whose
    /// pictures the other scenarios take at another size or half-way through a fade.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The sticker city's way forward and its cream plates (story 049).
        static readonly Color StickerPink = new Color32(0xF7, 0xA3, 0xBC, 0xFF);
        static readonly Color StickerCream = new Color32(0xFB, 0xF8, 0xF3, 0xFF);

        partial void SelectUiOverhaul(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "ui-034": routine = UiOverhaulScenario(); break;
                case "ui-034-load": routine = UiOverhaulLoadScenario(); break;
            }
        }

        static float ColourGap(Color a, Color b)
        {
            return ((Vector4)(a - b)).magnitude;
        }

        IEnumerator UiOverhaulScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);

            // The menu names the game once, in the one name it has, and tells nobody what to do.
            Check(Strings.Title == "SKYLINE SQUABBLE", "the game has one name: " + Strings.Title);
            Check(GameObject.Find("Menu_FirstHint") == null, "no hint coaches a first-time player");
            Check(MenuFind("Field_PlayerName").GetComponent<InputField>().placeholder.GetComponent<Text>().text == Strings.PlayerNamePlaceholder && Strings.PlayerNamePlaceholder.Length <= 4, "the name plate's placeholder is one word: " + Strings.PlayerNamePlaceholder);
            Check(MenuFind("Btn_ModeChip").GetComponentInChildren<Text>().font == UiFont.Get() && UiFont.IsBundled, "the lettering is the font shipped with the game");
            CheckUiFitsScreen("signpost menu");
            yield return Screenshot("01-menu-1280x720");

            // Pointing at the play button swells it a little (story 049: stickers keep their colour).
            var host = MenuFind("Btn_Play");
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, host.GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.4f);
            Check(host.transform.localScale.x > 1.01f, "pointed at, the play button swells: scale " + host.transform.localScale.x.ToString("F3"));
            yield return Screenshot("02-menu-line-pointed-at");
            _mousePosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.6f);
            yield return WaitSeconds(0.4f);
            Check(host.transform.localScale.x < 1.005f, "pointed away from, it is as it was");

            // Reduce motion: a new switch, off to begin with, green when on, and signs then change at once.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_ReduceMotion") && ButtonText("Btn_ReduceMotion") == Strings.SettingOff && !Flow.Settings.ReduceMotion, "settings has a reduce-motion switch, off to begin with");
            // Story 052: a switch is drawn in code, a pale track with the knob at the left when off.
            float knobOff = ((RectTransform)GameObject.Find("Btn_ReduceMotion").transform.Find("Knob")).anchoredPosition.x;
            Color trackOff = GameObject.Find("Btn_ReduceMotion").GetComponent<Image>().color;
            Check(knobOff < 0f, "an off switch is drawn off: knob at " + knobOff.ToString("F0"));
            CheckUiFitsScreen("settings");
            yield return Screenshot("03-settings-1280x720");

            // A chip keeps its cream when pointed at, and swells a little (story 050).
            Check(IsShown("Btn_CloseSettings"), "the settings close by the back arrow");
            var key = MenuFind("Btn_Key_Forward");
            yield return WaitSeconds(0.2f);
            Check(ColourGap(key.GetComponent<Image>().color, StickerCream) < 0.02f && key.transform.localScale.x < 1.005f, "a chip not pointed at is its own size");
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, key.GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.4f);
            Check(ColourGap(key.GetComponent<Image>().color, StickerCream) < 0.02f && key.transform.localScale.x > 1.02f, "a pointed-at chip keeps its cream and swells: " + key.transform.localScale.x.ToString("F3"));
            yield return Screenshot("03b-settings-key-pointed-at");
            yield return ClickButton("Btn_Key_Back");
            yield return WaitSeconds(0.3f);
            Check(IsShown("RebindOverlay"), "pressing a key's plate asks for the new key");
            CheckUiFitsScreen("settings asking for a key");
            yield return Screenshot("04-settings-rebind-1280x720");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(!IsShown("RebindOverlay") && IsShown("Btn_CloseSettings"), "Esc cancels the assignment and leaves the settings open");
            yield return ClickButton("Btn_ReduceMotion");
            yield return WaitSeconds(0.2f);
            Check(Flow.Settings.ReduceMotion && SignMotion.Reduced && ButtonText("Btn_ReduceMotion") == Strings.SettingOn, "the switch turns reduce motion on");
            float knobOn = ((RectTransform)GameObject.Find("Btn_ReduceMotion").transform.Find("Knob")).anchoredPosition.x;
            Color trackOn = GameObject.Find("Btn_ReduceMotion").GetComponent<Image>().color;
            Check(knobOn > 0f && ColourGap(trackOn, trackOff) > 0.2f, "and it is drawn on: knob at " + knobOn.ToString("F0") + ", track " + trackOff + " to " + trackOn);
            _mousePosition = new Vector2(Screen.width * 0.75f, Screen.height * 0.9f);
            yield return WaitSeconds(0.3f);
            yield return Screenshot("04b-settings-switch-on-1280x720");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, host.GetComponent<RectTransform>().position);
            yield return null;
            yield return null;
            yield return null;
            Check(host.transform.localScale.x > 1.02f, "with it on, a pointed-at button changes within a few frames: scale " + host.transform.localScale.x.ToString("F3"));
            _mousePosition = new Vector2(Screen.width * 0.75f, Screen.height * 0.5f);
            yield return WaitSeconds(0.2f);

            // A warning beside the sign, with nothing of the development build's own drawn over the menu.
            Flow.JoinOnline("127.0.0.1");
            yield return WaitUntil(() => Flow.State == AppState.Menu && Flow.Notice.Length > 0, 25f, "failed and back at the menu");
            Debug.developerConsoleVisible = false;
            yield return WaitSeconds(0.4f);
            Check(IsShown("MenuNoticePlate") && UiText("Menu_Notice") == Strings.NoticeJoinFailed, "the menu says what went wrong: " + UiText("Menu_Notice"));
            CheckUiFitsScreen("menu with a warning");
            yield return Screenshot("05-menu-warning-1280x720");

            // In a round: the HUD names no buttons, and the result gives the score with no remark.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 12f, "countdown");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Hud_Signal") && !IsShown("Hud_GoSign"), "the countdown is the start signal, not yet the word to go");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.2f);
            Check(IsShown("Hud_GoSign"), "at the start the green sign says go");
            yield return WaitSeconds(1.2f);
            Check(!IsShown("Hud_Signal") && !IsShown("Hud_GoSign"), "and the signal is put away once the round is on");
            Check(GameObject.Find("Hud_Prompt") == null && GameObject.Find("Hud_PromptPlate") == null, "nothing on the HUD says which button to press");
            Check(UiText("Hud_Name" + View.LocalSlot).Length > 0 && IsShown("Hud_NamePlate" + View.LocalSlot) && IsShown("Hud_HpPlate" + View.LocalSlot), "the name and the health left are each on a plate");
            CheckUiFitsScreen("HUD");
            yield return Screenshot("06-hud-1280x720");

            // Lose the round: the ribbon says so, with no spark beside it, at the smallest size the game supports.
            Flow.Session.Simulation.ApplyHazardHit(View.LocalSlot, Flow.Config.MaxHealth * 2f, Foe.Position);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(0.8f);
            Check(Latest.Winner != View.LocalSlot && IsShown("Result_Sign") && UiText("Result_Title") == Strings.Lose && !IsShown("Result_Spark"), "a lost round says so on the ribbon, with no spark: " + UiText("Result_Title"));
            Check(GameObject.Find("Result_Detail") == null && ResultScore().Length > 0, "under it the score, and no remark: " + ResultScore());
            CheckUiFitsScreen("lost result");
            yield return Screenshot("07-result-lose-1280x720");

            // That left the set open, so the next round comes by itself; a second loss decides the set
            // and brings the rematch button back (story 039).
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            yield return WaitSeconds(0.5f);
            Flow.Session.Simulation.ApplyHazardHit(View.LocalSlot, Flow.Config.MaxHealth * 2f, Foe.Position);
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set is lost");
            yield return WaitSeconds(0.8f);
            // Story 053: the rematch is in the result's window.
            var rematch = MenuFind("Btn_Rematch");
            // Story 052: the face is the main action's pink, drawn in code, and stays so pointed at.
            Color rematchRest = rematch.GetComponent<Image>().color;
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, rematch.GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.4f);
            Check(ColourGap(rematch.GetComponent<Image>().color, rematchRest) < 0.02f && rematch.transform.localScale.x > 1.02f, "pointed at, the way to play again keeps its colour and swells: " + rematch.transform.localScale.x.ToString("F3"));
            CheckUiFitsScreen("lost result with a button pointed at");
            yield return Screenshot("07b-result-button-pointed-at");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && IsShown("Btn_Play"), 8f, "menu");
            yield return WaitUntil(() => !Flow.Launcher.IsBusy, 8f, "session torn down");

            // The loading screen, caught while it covers everything.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsLanguage");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the scene reloads for the new language");
            var overlay = GameObject.Find("LoadingCanvas").GetComponent<CanvasGroup>();
            yield return WaitUntil(() => overlay.alpha >= 0.999f, 2f, "the loading screen covers the view");
            Check(GameObject.Find("Loading_Label").GetComponent<Text>().font == UiFont.Get(), "the loading screen is lettered in the same font");
            Check(IsShown("Loading_Logo") && IsShown("Loading_Lane") && IsShown("Loading_TipPlate") && !IsShown("Splash_Team2"), "it shows the logo, a lane line for progress and the tip, and no developer card after the first load");
            yield return Screenshot("08-loading-1280x720");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null, 40f, "the menu is back");
            yield return WaitSeconds(0.5f);
            Check(Strings.Language == GameLanguage.English && Strings.Title == "SKYLINE SQUABBLE", "in English the name is the same");
            CheckUiFitsScreen("English signpost menu");
            Check(Flow.Settings.ReduceMotion, "reduce motion is still on after the reload");
        }

        /// <summary>After a restart: the reduce-motion switch was saved.</summary>
        IEnumerator UiOverhaulLoadScenario()
        {
            yield return WaitSeconds(1f);
            Check(Flow.Settings.ReduceMotion && SignMotion.Reduced, "reduce motion survived the restart");
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(ButtonText("Btn_ReduceMotion") == Strings.SettingOn, "and the settings show it on: " + ButtonText("Btn_ReduceMotion"));
            yield return ClickButton("Btn_ReduceMotion");
            yield return WaitSeconds(0.2f);
            Check(!Flow.Settings.ReduceMotion && !SignMotion.Reduced, "it can be switched off again");
            yield return ClickButton("Btn_CloseSettings");
        }
    }
}
#endif
