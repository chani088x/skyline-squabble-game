#if AUTOTEST
using System.Collections;
using Cinemachine;
using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 130: the title screen is the opening's last scene going round. Both scenarios are run with
    /// "opening=on,title=on", as a player's launch is. "title-loop" watches the launch's film run into the loop,
    /// the loop come round twice, its three buttons, the way on to the menu and back from it, the film watched
    /// again and skipped, and a game begun from the title. "title-loop-skip" skips the launch's film, then changes
    /// the language from the title, which loads the menu's scene again on the title. With "touch=1" they are a
    /// phone's: a tap skips, and Back on the title asks before quitting.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string TitleLoopShot = "ShotC_Duel";

        /// <summary>Where the film's last shot stops and its loop stands, and how near that the loop's camera stays, in metres.</summary>
        static readonly Vector3 TitleLoopEye = new Vector3(6f, 7.5f, -21.5f);
        const float TitleLoopNear = 2.5f;

        /// <summary>How far from there the loop's camera must get in a round, in metres: it drifts, it does not stand.</summary>
        const float TitleLoopDrifts = 0.3f;

        /// <summary>When the film's logo is looked at, in seconds: it comes at 12.3.</summary>
        const float TitleLoopLogoAt = 12.7f;

        /// <summary>The end of the film that is watched for a jump of the camera, in seconds, and the loop's start after it.</summary>
        const float TitleLoopSeamSeconds = 0.2f;
        const float TitleLoopAfterSeamSeconds = 1f;

        /// <summary>The fastest the camera may go over the seam, where the film's shot is coming to rest, and in the loop, in metres a second.</summary>
        const float TitleLoopSeamSpeed = 2f;
        const float TitleLoopDriftSpeed = 1f;

        /// <summary>How far the title's logo may stand from the film's, in pixels.</summary>
        const float TitleLoopLogoPixels = 2f;

        /// <summary>How much the roar must change a monster's size in a round.</summary>
        const float TitleLoopRoarSwell = 0.08f;

        /// <summary>When in the loop's first round its roar is pictured, in seconds.</summary>
        const float TitleLoopRoarPictureAt = 4.3f;

        /// <summary>How long the title's scene may take to come up from the menu, in seconds: its city is loaded for it.</summary>
        const float TitleSceneSeconds = 30f;

        /// <summary>How long after the film gives way its bars have surely gone, in seconds.</summary>
        const float TitleLoopBarsGoneSeconds = 0.6f;

        static readonly string[] TitleLoopButtons = { "Btn_Start", "Btn_Settings", "Btn_TitleQuit" };

        void SelectStory130(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "title-loop": routine = TitleLoopScenario(); break;
                case "title-loop-skip": routine = TitleLoopSkipScenario(); break;
            }
        }

        bool TitleLoopButtonsShown()
        {
            foreach (string button in TitleLoopButtons)
            {
                if (!IsShown(button))
                {
                    return false;
                }
            }

            return IsShown("Title_Logo");
        }

        static bool TitleLoopSameRect(Rect a, Rect b)
        {
            return (a.min - b.min).magnitude <= TitleLoopLogoPixels && (a.max - b.max).magnitude <= TitleLoopLogoPixels;
        }

        /// <summary>The title as it stands over its scene: the last shot's picture with the city behind it, and nothing of the film or the lobby.</summary>
        IEnumerator CheckTitleScene(CutsceneDirector cutscene, CinemachineBrain brain, string label, string picture)
        {
            Check(cutscene.Looping && !cutscene.IsPlaying && brain.enabled && View.CameraRig.Suspended, label + ": the last scene goes round and Cinemachine keeps the camera");
            Check(brain.ActiveVirtualCamera != null && brain.ActiveVirtualCamera.Name == TitleLoopShot && !brain.IsBlending, label + ": the last shot's camera is the live one");
            float away = (View.MainCamera.transform.position - TitleLoopEye).magnitude;
            Check(away < TitleLoopNear, label + ": the camera is where the film stops: " + away.ToString("F1") + " m from it");
            Check(View.HasMap && Flow.Maps.Loaded == MapLoader.Show && !View.HomeStageShown, label + ": the city is behind it, not the lobby's street");
            Check((View.Monsters[0].Position - cutscene.StageFirst).magnitude < 0.5f && (View.Monsters[1].Position - cutscene.StageSecond).magnitude < 0.5f, label + ": the two monsters stand on their marks");
            Check(Ui.TitleOpen && TitleLoopButtonsShown() && !IsShown("Menu"), label + ": the logo, play, the settings and the way out are over it");
            Check(!IsShown("CutsceneScreen") && !IsShown("Cutscene_Skip"), label + ": the film's bars and its skip line are gone");
            CheckUiFitsScreen(label);
            yield return Screenshot(picture);
        }

        /// <summary>The skip a player makes: a tap on a phone, Escape (or the key given) otherwise.</summary>
        IEnumerator SkipTheFilm(Key key)
        {
            if (!Ui.TouchActive)
            {
                yield return PulseKey(key);
                yield break;
            }

            Touchscreen screen = InputSystem.AddDevice<Touchscreen>("AutoTouch");
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Began, position = middle, pressure = 1f });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = middle });
            yield return null;
            yield return null;
            InputSystem.RemoveDevice(screen);
        }

        /// <summary>What a skip leaves: the last scene at once, cut to, with the title up, and the same press playing nothing.</summary>
        IEnumerator CheckSkippedToTheLoop(CutsceneDirector cutscene, CinemachineBrain brain, int skips, string picture)
        {
            Check(cutscene.Looping && !cutscene.IsPlaying && cutscene.SkippedCount == skips && cutscene.LoopFromFilm, "skipped, the film gives way to its last scene at once: skipped " + cutscene.SkippedCount + " times");
            float away = (View.MainCamera.transform.position - TitleLoopEye).magnitude;
            Check(brain.ActiveVirtualCamera != null && brain.ActiveVirtualCamera.Name == TitleLoopShot && !brain.IsBlending && away < TitleLoopNear,
                "the picture cuts straight to the last scene, past the shots between: " + away.ToString("F1") + " m from where it stands");
            Check(Ui.TitleOpen && TitleLoopButtonsShown() && !IsShown("Menu"), "with the logo and the buttons up already");
            Check(!IsShown("Cutscene_Skip") && !IsShown("Cutscene_Title"), "and the skip line gone");
            yield return Screenshot(picture);
            yield return WaitSeconds(TitleLoopBarsGoneSeconds);
            Check(cutscene.Looping && Ui.TitleOpen && Flow.TitleShowing && !IsShown("Btn_CloseSettings"), "the press that skipped did not also play, nor open anything");
            Check(!IsShown("CutsceneScreen"), "the film's bars have gone off the picture");
        }

        IEnumerator TitleLoopScenario()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            CinemachineBrain brain = View.MainCamera.GetComponent<CinemachineBrain>();
            Transform eye = View.MainCamera.transform;
            yield return WaitUntil(() => cutscene != null && cutscene.IsPlaying && !cutscene.HeldForLoading, 30f, "the opening at launch");
            Check(Flow.TitleShowing && !Ui.TitleOpen && !IsShown("Menu"), "during the film neither the title nor the menu is up");

            // The film's own logo, late in the film.
            yield return WaitUntil(() => cutscene.Elapsed > TitleLoopLogoAt || !cutscene.IsPlaying, 20f, "the film's logo");
            Check(cutscene.IsPlaying && IsShown("Cutscene_Title") && IsShown("Cutscene_BarTop") && IsShown("Cutscene_Skip"), "the film shows the logo before it ends, between its bars");
            Rect filmLogo = IsShown("Cutscene_Title") ? ScreenRect("Cutscene_Title") : default;
            yield return Screenshot("01-film-logo-and-bars");

            // The seam: the end of the film and the start of the loop, frame by frame.
            bool gap = false;
            bool otherCamera = false;
            bool titleLate = false;
            float fastest = 0f;
            int loopFrames = 0;
            Vector3 last = eye.position;
            float deadline = Time.realtimeSinceStartup + 12f;
            var endOfFrame = new WaitForEndOfFrame();
            while (Time.realtimeSinceStartup < deadline && !(cutscene.Looping && Time.unscaledTime - cutscene.LoopBeganAt > TitleLoopAfterSeamSeconds))
            {
                yield return endOfFrame;
                bool film = cutscene.IsPlaying;
                bool loop = cutscene.Looping;
                gap |= !film && !loop;
                if (film && cutscene.Elapsed < cutscene.Duration - TitleLoopSeamSeconds)
                {
                    last = eye.position;
                    continue;
                }

                fastest = Mathf.Max(fastest, (eye.position - last).magnitude / Mathf.Max(Time.deltaTime, 0.0001f));
                last = eye.position;
                otherCamera |= brain.ActiveVirtualCamera == null || brain.ActiveVirtualCamera.Name != TitleLoopShot || brain.IsBlending;
                if (loop)
                {
                    loopFrames++;
                    titleLate |= loopFrames > 2 && !Ui.TitleOpen;
                }
            }

            Check(!gap, "the film runs into the loop with no frame between them");
            if (!cutscene.Looping)
            {
                Fail("the film's last scene does not go round behind a title");
                yield break;
            }

            Check(fastest < TitleLoopSeamSpeed, "the camera does not jump as the film becomes the loop: fastest " + fastest.ToString("F2") + " m/s");
            Check(!otherCamera, "the last shot's camera stays live across it, with no blend");
            Check(cutscene.FinishedCount == 1 && cutscene.SkippedCount == 0 && cutscene.LoopCount == 1 && cutscene.LoopFromFilm, "the film ended by itself and its loop began");
            Check(!titleLate, "the title is up from the loop's start");
            Rect titleLogo = IsShown("Title_Logo") ? ScreenRect("Title_Logo") : default;
            Check(TitleLoopSameRect(filmLogo, titleLogo), "the film's logo stays where it is as the title's: " + filmLogo + " and " + titleLogo);
            yield return CheckTitleScene(cutscene, brain, "the title after the film", "02-loop-scene");

            // Two rounds of the loop.
            int stomps = cutscene.StompCount;
            int rounds = 0;
            float lastElapsed = cutscene.LoopElapsed;
            float quickest = 0f;
            float farthest = 0f;
            bool roarPictured = false;
            var roarLeast = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var roarMost = new float[3];
            last = eye.position;
            float until = Time.realtimeSinceStartup + (cutscene.LoopDuration * 2f) + 1.5f;
            while (Time.realtimeSinceStartup < until && cutscene.Looping)
            {
                yield return endOfFrame;
                float elapsed = cutscene.LoopElapsed;
                if (elapsed < lastElapsed - 1f)
                {
                    rounds++;
                }

                lastElapsed = elapsed;
                quickest = Mathf.Max(quickest, (eye.position - last).magnitude / Mathf.Max(Time.deltaTime, 0.0001f));
                last = eye.position;
                farthest = Mathf.Max(farthest, (eye.position - TitleLoopEye).magnitude);
                int round = Mathf.Min(rounds, roarMost.Length - 1);
                float size = View.Monsters[0].Body.localScale.x;
                roarLeast[round] = Mathf.Min(roarLeast[round], size);
                roarMost[round] = Mathf.Max(roarMost[round], size);
                if (!roarPictured && rounds == 0 && elapsed > TitleLoopRoarPictureAt)
                {
                    roarPictured = true;
                    yield return Screenshot("03-loop-roar");
                    last = eye.position;
                }
            }

            Check(rounds >= 2, "the loop came round twice: " + rounds);
            Check(quickest < TitleLoopDriftSpeed, "the camera only drifts, also where the loop comes round: fastest " + quickest.ToString("F2") + " m/s");
            Check(farthest > TitleLoopDrifts && farthest < TitleLoopNear, "it moves a little and stays by where the film stopped: up to " + farthest.ToString("F2") + " m away");
            Check(cutscene.StompCount - stomps >= 4, "the monsters stomp twice every round: " + (cutscene.StompCount - stomps) + " times in two");
            Check(roarMost[0] - roarLeast[0] > TitleLoopRoarSwell && roarMost[1] - roarLeast[1] > TitleLoopRoarSwell,
                "and roar in every round: " + (roarMost[0] - roarLeast[0]).ToString("F2") + " then " + (roarMost[1] - roarLeast[1]).ToString("F2"));
            Check(cutscene.Looping && Ui.TitleOpen && cutscene.PlayCount == 1 && cutscene.LoopCount == 1, "the title stays up all the while");

            // The settings open over the loop, which goes on behind them.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_CloseSettings") && cutscene.Looping && View.HasMap && brain.enabled && !View.HomeStageShown, "the settings open over the loop, which goes on behind them");
            yield return Screenshot("04-settings-over-the-loop");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.3f);
            Check(Ui.TitleOpen && Flow.TitleShowing && cutscene.Looping, "closing them brings the title back");

            // The way out asks first.
            yield return ClickButton("Btn_TitleQuit");
            yield return WaitSeconds(0.3f);
            Check(Ui.QuitConfirmOpen && cutscene.Looping, "the way out asks first, over the loop");
            yield return ClickButton("Btn_QuitNo");
            yield return WaitSeconds(0.3f);
            Check(!Ui.QuitConfirmOpen && Ui.TitleOpen, "and Cancel leaves the title up");

            // Play: on to the menu, with no loading screen.
            int covers = AppSession.Current.CoverCount;
            yield return ClickButton("Btn_Start");
            Check(!cutscene.Looping && !brain.enabled && !View.CameraRig.Suspended, "play ends the loop and hands the camera back");
            yield return WaitUntil(() => IsShown("Menu") && Ui.CurrentMenuPage == GameUI.MenuPage.Home && !View.HasMap, 5f, "home, with the city let go");
            Check(!Ui.TitleOpen && !Flow.TitleShowing && AppSession.Current.CoverCount == covers, "play goes straight on to the menu, with no loading screen");
            yield return WaitSeconds(0.8f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage && View.HomeStageShown, "the lobby's stage is behind the menu: " + View.CameraRig.CurrentShot);
            yield return Screenshot("05-home-after-play");

            // Back from home: the title's scene, loaded behind the loading screen, with no film before it.
            int plays = cutscene.PlayCount;
            yield return PulseKey(Key.Escape);
            bool titleBeforeItsScene = false;
            float sceneBy = Time.realtimeSinceStartup + TitleSceneSeconds;
            while (!cutscene.Looping && Time.realtimeSinceStartup < sceneBy)
            {
                titleBeforeItsScene |= Ui.TitleOpen;
                yield return null;
            }

            Check(cutscene.Looping, "Escape at home brings the title's scene up");
            Check(!titleBeforeItsScene, "the title is never up before its scene: not over the lobby's street");
            Check(AppSession.Current.CoverCount == covers + 1, "its city is loaded behind the loading screen");
            yield return WaitUntil(() => !AppSession.Current.Covered, 10f, "the loading screen has lifted");
            Check(cutscene.PlayCount == plays && cutscene.LoopCount == 2 && !cutscene.LoopFromFilm, "the film is not played again: its last scene comes up by itself");
            yield return CheckTitleScene(cutscene, brain, "the title after Escape at home", "06-title-after-escape-at-home");

            // Escape on the title: a phone's Back asks before quitting; a keyboard's does nothing.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            if (Ui.TouchActive)
            {
                Check(Ui.QuitConfirmOpen && cutscene.Looping, "Back on the title asks whether to quit");
                yield return Screenshot("07-back-asks-to-quit");
                yield return ClickButton("Btn_QuitNo");
                yield return WaitSeconds(0.3f);
            }

            Check(!Ui.QuitConfirmOpen && Ui.TitleOpen && cutscene.Looping, "the title is still up");

            // Enter plays, as the button does.
            yield return WaitSeconds(0.5f);
            yield return PulseKey(Key.Enter);
            yield return WaitSeconds(0.3f);
            Check(!cutscene.Looping && !Ui.TitleOpen && IsShown("Menu") && Ui.CurrentMenuPage == GameUI.MenuPage.Home, "Enter plays, as the button does");

            // The film watched again from home's settings, and skipped: to the title, not back to the menu.
            yield return ClickButton("Btn_HomeSettings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsIntro");
            yield return WaitUntil(() => cutscene.IsPlaying && !AppSession.Current.Covered && !cutscene.HeldForLoading, TitleSceneSeconds, "the film again, from home's settings");
            Check(!Ui.TitleOpen && !IsShown("Menu") && IsShown("Cutscene_BarTop") && IsShown("Cutscene_Skip"), "the film has its bars and its skip line again");
            yield return WaitUntil(() => cutscene.Elapsed > 1.5f, 5f, "a second and a half in");
            yield return SkipTheFilm(Key.Escape);
            yield return CheckSkippedToTheLoop(cutscene, brain, 1, "08-right-after-skip");
            Check(!IsShown("Menu"), "it does not go back to the menu it was started from");

            // And from the title's own settings: the city is there already. Enter skips, and does not also play.
            covers = AppSession.Current.CoverCount;
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsIntro");
            yield return WaitUntil(() => cutscene.IsPlaying, 5f, "the film again, from the title's settings");
            Check(!cutscene.Looping && !cutscene.HeldForLoading && AppSession.Current.CoverCount == covers, "from the title the film starts with no loading screen");
            yield return WaitUntil(() => cutscene.Elapsed > 0.8f, 5f, "most of a second in");
            yield return SkipTheFilm(Key.Enter);
            yield return CheckSkippedToTheLoop(cutscene, brain, 2, "09-skipped-with-enter");

            // A game begun from the title ends its loop.
            Flow.AiCreated += ai => ai.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => IsFighting, 30f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(!cutscene.Looping && !cutscene.IsPlaying && !brain.enabled && !View.CameraRig.Suspended, "a game begun from the title ends the loop and takes the camera");
            yield return Screenshot("10-match-from-the-title");
        }

        IEnumerator TitleLoopSkipScenario()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            CinemachineBrain brain = View.MainCamera.GetComponent<CinemachineBrain>();
            yield return WaitUntil(() => cutscene != null && cutscene.IsPlaying && !cutscene.HeldForLoading, 30f, "the opening at launch");
            yield return WaitUntil(() => cutscene.Elapsed > 2.4f, 5f, "the first shot");
            Check(brain.ActiveVirtualCamera != null && brain.ActiveVirtualCamera.Name != TitleLoopShot && IsShown("Cutscene_BarTop") && IsShown("Cutscene_Skip"), "the film is on its first shot, between its bars");
            yield return Screenshot("01-first-shot");

            yield return SkipTheFilm(Key.Escape);
            if (!cutscene.Looping)
            {
                Fail("skipped, the film's last scene does not go round behind a title");
                yield break;
            }

            yield return CheckSkippedToTheLoop(cutscene, brain, 1, "02-right-after-skip");
            Check(cutscene.StartedAtLaunch && cutscene.PlayCount == 1 && cutscene.FinishedCount == 0, "it was the launch's film that was skipped");
            yield return CheckTitleScene(cutscene, brain, "the title after a skip", "03-title-after-skip");

            // The menu's scene loaded again on the title (a change of language) comes back to the title's scene.
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_SettingsLanguage");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the scene loads again for the new language");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && Flow.Cutscene != null, 60f, "the menu's scene is back");
            cutscene = Flow.Cutscene;
            brain = View.MainCamera.GetComponent<CinemachineBrain>();
            yield return WaitUntil(() => cutscene.Looping && !AppSession.Current.Covered, TitleSceneSeconds, "the title's scene again");
            Check(cutscene.PlayCount == 0 && !cutscene.LoopFromFilm, "with no film before it: the opening is once a launch");
            yield return WaitSeconds(0.5f);
            yield return CheckTitleScene(cutscene, brain, "the title after the language change", "04-title-after-language-change");

            // And play goes on from there.
            yield return ClickButton("Btn_Start");
            yield return WaitUntil(() => IsShown("Menu") && !View.HasMap, 5f, "home, with the city let go");
            Check(!cutscene.Looping && !Ui.TitleOpen, "play goes on to the menu");
        }
    }
}
#endif
