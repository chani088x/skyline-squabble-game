#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using Cue = SkylineSquabble.Presentation.AudioDirector.Cue;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks that recorded sound effects are loaded, audible and played by the right events.</summary>
    public sealed partial class AutoPlayDriver
    {
        static readonly Cue[] RecordedCues =
        {
            Cue.Throw, Cue.ImpactSmall, Cue.ImpactLarge, Cue.Crumble, Cue.Regrow, Cue.Hit, Cue.Slap, Cue.Dash,
            Cue.Click, Cue.Footstep, Cue.CarKick, Cue.GrabCancel,
            Cue.UiHover, Cue.UiBack, Cue.UiToggle, Cue.UiOpen, Cue.UiClose, Cue.UiError, Cue.Jump, Cue.Land,
            Cue.TankFire, Cue.ShellHit, Cue.TankAlert, Cue.Bonk, Cue.Squirt, Cue.Splash, Cue.BubblePop
        };

        IEnumerator MusicScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            AudioDirector audio = Flow.Audio;
            Check(audio.Bank.MenuMusic != null && audio.Bank.BattleMusic.Length == 3 && audio.Bank.ResultMusic != null, "the bank holds a menu track, three battle tracks and a result track");
            Check(audio.Mood == AudioDirector.MusicMood.Menu && audio.MusicIsRecorded && audio.MusicIsPlaying && audio.MusicTrack == "TitleScreen", "the menu plays the title track: " + audio.MusicTrack);
            Check(audio.MusicVolumeNow > 0.01f && audio.MusicVolumeNow <= 1f, "the menu music is audible: " + audio.MusicVolumeNow.ToString("F3"));

            var heard = new System.Collections.Generic.HashSet<string>();
            GameSimulation sim = null;
            for (int match = 1; match <= 3; match++)
            {
                if (match == 1)
                {
                    yield return ClickButton("Btn_Single");
                }
                else
                {
                    yield return NextRound();
                }

                yield return WaitUntil(() => IsFighting, 12f, "fight " + match);
                yield return WaitSeconds(1.6f);
                sim = Flow.Session.Simulation;
                Check(audio.Mood == AudioDirector.MusicMood.Battle && audio.MusicIsRecorded && audio.MusicIsPlaying && audio.MusicTrack.StartsWith("Level"), "match " + match + " plays a battle track: " + audio.MusicTrack);
                Check(Mathf.Abs(audio.MusicVolumeNow - audio.MusicTargetVolume) < 0.01f, "the cross-fade has finished: " + audio.MusicVolumeNow.ToString("F3"));
                heard.Add(audio.MusicTrack);
                int playing = 0;
                foreach (AudioSource source in audio.GetComponents<AudioSource>())
                {
                    playing += source.isPlaying && source.loop && source.clip != null && source.clip.length > 5f ? 1 : 0;
                }

                Check(playing == 1, "only one music track is running after the fade: " + playing);
                if (match < 3)
                {
                    sim.Monsters[1 - View.LocalSlot].Health = 0f;
                    yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won");
                    yield return WaitSeconds(1.6f);
                    Check(audio.Mood == AudioDirector.MusicMood.Result && audio.MusicTrack == "Ending", "winning plays the ending track: " + audio.MusicTrack);
                }
            }

            Check(heard.Count == 3, "each match uses a different battle track: " + string.Join(", ", heard));
            string battleTrack = audio.MusicTrack;
            float full = audio.MusicTargetVolume;
            sim.Monsters[View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "lost");
            yield return WaitSeconds(1.6f);
            Check(audio.MusicTrack == battleTrack && audio.MusicTargetVolume < full * 0.5f && Mathf.Abs(audio.MusicVolumeNow - audio.MusicTargetVolume) < 0.01f, "losing keeps the battle track and turns it down");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == SkylineSquabble.App.AppState.Menu, 6f, "menu");
            yield return WaitSeconds(1.6f);
            Check(audio.Mood == AudioDirector.MusicMood.Menu && audio.MusicTrack == "TitleScreen", "back on the menu the title track returns");

            Flow.Settings.MusicVolume = 0f;
            Flow.ApplySettings();
            Check(audio.MusicVolumeNow <= 0f, "music volume zero silences the music at once");
            Flow.Settings.MusicVolume = 1f;
            Flow.ApplySettings();
            Check(Mathf.Abs(audio.MusicVolumeNow - audio.MusicTargetVolume) < 0.001f && audio.MusicVolumeNow > 0.01f, "and full brings it back");
        }

        IEnumerator PortRetryScenario()
        {
            yield return WaitSeconds(1f);
            const ushort Taken = 51873;
            var blocker = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, Taken));
            Flow.Launcher.SetLoopbackPortsForTesting(Taken, Taken);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 23f, "the match starts although the first ports were taken");
            Check(Flow.State == SkylineSquabble.App.AppState.InSession, "single player starts when the first ports cannot be used");
            Check(Flow.Launcher.LastLoopbackAttempts == 3, "it tried the two taken ports, then a free one: " + Flow.Launcher.LastLoopbackAttempts + " attempts");
            Check(string.IsNullOrEmpty(Flow.Notice), "no error is shown to the player");
            blocker.Close();
        }

        IEnumerator DifficultyScenario()
        {
            Flow.AiCreated += brain =>
            {
                _brain = brain;
                brain.Passive = true;
            };
            yield return WaitSeconds(1f);
            // The plate at the end of the "alone" line says how many play and how well the AI plays;
            // the board it opens changes them (2026-11-28 improvements, phase 4).
            UnityEngine.UI.Text label = MenuFind("Btn_SoloSetup").GetComponentInChildren<UnityEngine.UI.Text>();
            Check(label.text.EndsWith(SkylineSquabble.App.Strings.DifficultyNormal), "difficulty starts at normal: " + label.text);
            Check(GameObject.Find("Menu_Record") == null && GameObject.Find("Menu_RecordPlate") == null, "the menu has no record on it");
            CheckUiFitsScreen("menu with difficulty");
            yield return Screenshot("01-menu-difficulty");
            yield return ClickButton("Btn_SoloSetup");
            yield return ClickButton("Btn_DifficultyNext");
            Check(UiText("Label_Difficulty") == SkylineSquabble.App.Strings.DifficultyHard && label.text.EndsWith(SkylineSquabble.App.Strings.DifficultyHard) && Flow.Settings.Difficulty == 2, "the board moves to hard: " + label.text);
            yield return ClickButton("Btn_DifficultyNext");
            Check(label.text.EndsWith(SkylineSquabble.App.Strings.DifficultyEasy) && Flow.Settings.Difficulty == 0, "then to easy: " + label.text);
            yield return ClickButton("Btn_CloseSoloSetup");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            AiProfile easy = Flow.Config.AiFor(0);
            AiProfile hard = Flow.Config.AiFor(2);
            Check(Mathf.Approximately(_brain.Profile.AimErrorRadius, easy.AimErrorRadius) && Mathf.Approximately(_brain.Profile.ThrowDelaySeconds, easy.ThrowDelaySeconds), "the opponent plays with the easy tuning");
            Check(easy.AimErrorRadius > hard.AimErrorRadius && easy.ThrowDelaySeconds > hard.ThrowDelaySeconds && easy.DodgeChance < hard.DodgeChance, "easy aims worse, waits longer and dodges less than hard");

            GameSimulation sim = Flow.Session.Simulation;
            sim.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won");
            yield return WaitSeconds(0.5f);
            string score = ResultScore();
            Check(score.Contains("1 : 0"), "the result keeps the session score: " + score);
            CheckUiFitsScreen("result with score");
            yield return Screenshot("02-result-score");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "second fight");
            sim.Monsters[View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "lost");
            yield return WaitSeconds(0.5f);
            score = ResultScore();
            Check(score.Contains("1 : 1"), "the score counts the loss too: " + score);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == SkylineSquabble.App.AppState.Menu, 6f, "menu");
            yield return WaitSeconds(0.3f);
            Check(Flow.Settings.Wins == 1 && Flow.Settings.Losses == 1 && Flow.Settings.Draws == 0, "the win and the loss are kept: " + Flow.Settings.Wins + " " + Flow.Settings.Losses + " " + Flow.Settings.Draws);
            Check(GameObject.Find("Menu_Record") == null && GameObject.Find("Menu_RecordPlate") == null, "the menu still shows no record after two matches");
            CheckUiFitsScreen("menu after two matches");
            yield return Screenshot("03-menu-after-matches");
        }

        IEnumerator RecordLoadScenario()
        {
            yield return WaitSeconds(1f);
            Check(Flow.Settings.Wins == 1 && Flow.Settings.Losses == 1 && Flow.Settings.Draws == 0, "the record survived the restart: " + Flow.Settings.Wins + " " + Flow.Settings.Losses + " " + Flow.Settings.Draws);
            Check(GameObject.Find("Menu_Record") == null, "the menu shows no record after the restart");
            Check(Flow.Settings.Difficulty == 0, "the difficulty survived the restart");
        }

        IEnumerator SoundsScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            AudioDirector audio = Flow.Audio;
            Check(audio.Bank != null && audio.Bank.Entries.Length == RecordedCues.Length, "the sound bank is loaded with " + (audio.Bank != null ? audio.Bank.Entries.Length : 0) + " cues");

            int recorded = 0;
            int audible = 0;
            foreach (Cue cue in RecordedCues)
            {
                recorded += audio.UsesRecording(cue) ? 1 : 0;
                bool heard = audio.HasAudibleSamples(cue);
                audible += heard ? 1 : 0;
                if (!heard)
                {
                    Log("silent recording: " + cue);
                }
            }

            Check(recorded == RecordedCues.Length, "every effect cue plays a recorded sound: " + recorded + " of " + RecordedCues.Length);
            Check(audible == RecordedCues.Length, "every recorded sound has audible samples: " + audible + " of " + RecordedCues.Length);
            foreach (SoundBank.Entry entry in audio.Bank.Entries)
            {
                bool sane = entry.Volume > 0f && entry.Volume <= 1f && entry.PitchMin > 0.3f && entry.PitchMax >= entry.PitchMin && entry.Gains.Length == entry.Clips.Length;
                foreach (float gain in entry.Gains)
                {
                    sane &= gain > 0.2f && gain <= 1f;
                }

                if (!sane)
                {
                    Fail("bank entry " + entry.Cue + " has out-of-range values");
                }
            }

            foreach (Cue cue in new[] { Cue.Tick, Cue.Go, Cue.Win, Cue.Lose, Cue.Draw })
            {
                Check(!audio.UsesRecording(cue) && audio.HasAudibleSamples(cue), cue + " keeps its synthesised tone");
            }

            int hovers = audio.TimesPlayed(Cue.UiHover);
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, MenuFind("Btn_Shop").GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.2f);
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, MenuFind("Btn_Achievements").GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.2f);
            Check(audio.TimesPlayed(Cue.UiHover) > hovers, "moving the pointer over a button plays the hover sound");

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            Check(audio.TimesPlayed(Cue.UiOpen) == 1 && audio.TimesPlayed(Cue.Click) >= 1, "opening settings plays the click and open sounds");
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.1f);
            Check(audio.TimesPlayed(Cue.UiClose) == 1, "closing settings plays the close sound");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown, 25f, "countdown");
            yield return WaitUntil(() => IsFighting, 21f, CheckerPhaseFighting);
            Check(audio.TimesPlayed(Cue.Tick) >= 3 && audio.TimesPlayed(Cue.Go) == 1, "the countdown ticks and the start sound plays");

            int steps = audio.TimesPlayed(Cue.Footstep);
            float roadYaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.2f);
            yield return HoldKey(Key.W, 1.6f);
            int walked = audio.TimesPlayed(Cue.Footstep) - steps;
            Check(walked >= 2 && walked <= 8, "walking plays footsteps at a calm rate: " + walked + " in 1.6 s");
            Check(audio.TryGetLastPosition(Cue.Footstep, out Vector3 stepAt) && (new Vector2(stepAt.x, stepAt.z) - Me.Position).magnitude < 12f, "footsteps come from the monster");
            yield return WaitSeconds(0.6f);
            Check(audio.TimesPlayed(Cue.Footstep) - steps == walked, "standing still plays no footsteps");

            int building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            yield return PulseKey(Key.Q);
            yield return WaitSeconds(0.2f);
            Check(audio.TimesPlayed(Cue.GrabCancel) == 1 && audio.TimesPlayed(Cue.Grab) == 1, "starting and cancelling a grab each play their sound");

            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding, 3f, "lifted");
            AimAt(Me.Position + (ViewForward * 28f));
            yield return WaitSeconds(0.5f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.ActiveThrowCount == 1, 1f, "thrown");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            yield return null;
            Check(audio.TimesPlayed(Cue.Lift) == 1 && audio.TimesPlayed(Cue.Throw) == 1 && audio.TimesPlayed(Cue.ImpactLarge) == 1, "lift, throw and impact each play once");
        }
    }
}
#endif
