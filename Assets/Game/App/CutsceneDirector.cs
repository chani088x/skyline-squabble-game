using Cinemachine;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Plays the opening cutscene: once by itself when the game is launched, and again from the
    /// settings window. The cutscene itself is a Timeline: a Cinemachine track
    /// cuts and blends between virtual cameras, animation tracks move them and make the monsters roar,
    /// and signals on the timeline call back here to show the title and make noise. This class starts
    /// it and lets the player skip it. When it ends, or is skipped, its last scene goes round as a second
    /// timeline behind the title screen (story 130): the two monsters facing each other, until the player goes
    /// on to the menu. Then the camera and the monsters are given back.
    /// </summary>
    public sealed class CutsceneDirector : MonoBehaviour
    {
        const float SkipGuardSeconds = 0.35f;

        /// <summary>How near its end the film's clock counts as there, in seconds: it holds on its last frame.</summary>
        const double EndMargin = 0.0005;

        public GameFlow Flow;
        public PlayableDirector Timeline;

        /// <summary>The film's last scene, going round (story 130).</summary>
        public PlayableDirector Loop;

        public CinemachineBrain Brain;
        public GameCamera Rig;
        public Transform Sky;
        public ParticleFx Particles;
        public AudioDirector Audio;

        /// <summary>Where the two monsters stand for the last shot.</summary>
        public Vector2 StageFirst = new Vector2(-13f, -1.5f);
        public Vector2 StageSecond = new Vector2(13f, 1.5f);

        /// <summary>True while the film is on screen: from its first frame to its end, or until it is skipped.</summary>
        public bool IsPlaying { get; private set; }

        /// <summary>True while the film's last scene goes round behind the title screen (story 130).</summary>
        public bool Looping { get; private set; }

        /// <summary>True when the loop followed the film, ended or skipped, rather than coming up by itself from behind the loading screen.</summary>
        public bool LoopFromFilm { get; private set; }

        /// <summary>When the loop last began, by the unscaled clock.</summary>
        public float LoopBeganAt { get; private set; }

        /// <summary>True while the timeline wants the game's title on screen.</summary>
        public bool TitleVisible { get; private set; }

        /// <summary>How many times the cutscene has been started, finished by itself, and skipped.</summary>
        public int PlayCount { get; private set; }
        public int FinishedCount { get; private set; }
        public int SkippedCount { get; private set; }

        /// <summary>How many times the loop has begun, and how many times the monsters have stomped, in the film and in the loop.</summary>
        public int LoopCount { get; private set; }
        public int StompCount { get; private set; }

        /// <summary>How many timeline signals have arrived since the cutscene started.</summary>
        public int SignalsReceived { get; private set; }

        /// <summary>Seconds into the cutscene.</summary>
        public float Elapsed => IsPlaying ? (float)Timeline.time : 0f;

        public float Duration => (float)Timeline.duration;

        /// <summary>Seconds into the loop's round, and how long a round is.</summary>
        public float LoopElapsed => Looping ? (float)Loop.time : 0f;

        public float LoopDuration => (float)Loop.duration;

        /// <summary>True when this run's launch started the cutscene, rather than the player.</summary>
        public bool StartedAtLaunch { get; private set; }

        /// <summary>True while the first frame is held behind the loading screen.</summary>
        public bool HeldForLoading { get; private set; }

        bool _playWhenReady;

        /// <summary>True from this run's first menu until its opening has started: the city it films is loaded for it meanwhile (story 118).</summary>
        public bool WaitingToPlay => _playWhenReady;

        void Awake()
        {
            Brain.enabled = false;
            Timeline.playOnAwake = false;
            Loop.playOnAwake = false;
            Timeline.stopped += OnTimelineStopped;
        }

        void Start()
        {
            // The first menu of a run opens with the cutscene. Later loads of the menu scene (after a
            // match, a language change, the training ground) go straight to the menu.
            AppSession app = AppSession.Current;
            if (!app.OpeningPlayed && Flow.State == AppState.Menu && !Flow.TrainingScene)
            {
                app.OpeningPlayed = true;
                _playWhenReady = true;
            }
        }

        void OnDestroy()
        {
            if (Timeline != null)
            {
                Timeline.stopped -= OnTimelineStopped;
            }
        }

        /// <summary>
        /// Starts the cutscene. Only from the menu, with the city it films loaded, and not while a scene is loading.
        /// Asked for from the title, it takes the loop's place, and the loop comes back after it.
        /// </summary>
        public void Play()
        {
            if (IsPlaying || Flow.State != AppState.Menu || AppSession.Current.IsLoading || !Flow.View.HasMap)
            {
                return;
            }

            if (Looping)
            {
                Looping = false;
                Loop.Stop();
            }

            Begin();

            // The city was loaded for it behind the loading screen (story 118): it waits on its first frame until
            // that has lifted, as the launch's does.
            if (AppSession.Current.Covered)
            {
                HoldFirstFrame();
            }
        }

        /// <summary>
        /// Holds the timeline on its first frame, with that frame in place. Paused before it was ever evaluated,
        /// the timeline has not told Cinemachine its first shot yet: the camera that ranks highest (the last
        /// shot's) would be the picture behind the loading screen as it lifts, and the first shot would cut in
        /// after it.
        /// </summary>
        void HoldFirstFrame()
        {
            HeldForLoading = true;
            Timeline.Pause();
            Timeline.Evaluate();
        }

        /// <summary>
        /// The launch's start: the world is built but the loading screen may still be lifting, so
        /// the timeline is started and held on its first frame until the screen is gone.
        /// </summary>
        void PlayAtLaunch()
        {
            if (IsPlaying || Looping || Flow.State != AppState.Menu)
            {
                return;
            }

            StartedAtLaunch = true;
            Begin();
            if (AppSession.Current.IsLoading || AppSession.Current.Covered)
            {
                HoldFirstFrame();
            }
        }

        void Begin()
        {
            IsPlaying = true;
            TitleVisible = false;
            SignalsReceived = 0;
            PlayCount++;
            Rig.Suspended = true;
            Brain.enabled = true;
            Flow.View.PoseForCutscene(StageFirst, StageSecond);
            BindMonsters(Timeline);
            Timeline.time = 0d;
            Timeline.Play();
            Flow.NotifyChanged();
        }

        /// <summary>
        /// Points a timeline's roar tracks at the monsters drawn now. A slot is drawn by a new object when its
        /// player chooses another monster, and the track would still name the one that is gone.
        /// </summary>
        void BindMonsters(PlayableDirector director)
        {
            const string RoarPrefix = "Roar_";
            foreach (PlayableBinding output in director.playableAsset.outputs)
            {
                string stream = output.streamName;
                if (stream != null && stream.StartsWith(RoarPrefix, System.StringComparison.Ordinal)
                    && int.TryParse(stream.Substring(RoarPrefix.Length), out int slot) && slot < Flow.View.Monsters.Length)
                {
                    director.SetGenericBinding(output.sourceObject, Flow.View.Monsters[slot].Animator);
                }
            }
        }

        /// <summary>Ends the film at once, as the player asked: its last scene, going round, is up the same frame.</summary>
        public void Skip()
        {
            if (!IsPlaying)
            {
                return;
            }

            SkippedCount++;
            EndFilm();
        }

        /// <summary>
        /// Brings the last scene up by itself, with no film before it (story 130): the title, asked for from the
        /// menu. Only from the menu, with the city loaded. False when it could not.
        /// </summary>
        public bool ShowLoop()
        {
            if (Looping)
            {
                return true;
            }

            if (IsPlaying || Flow.State != AppState.Menu || Flow.TrainingScene || !Flow.View.HasMap)
            {
                return false;
            }

            EnterLoop(false);
            return true;
        }

        /// <summary>Ends the loop and gives the camera and the monsters back: the player goes on to the menu, or a game begins.</summary>
        public void LeaveLoop()
        {
            if (!Looping)
            {
                return;
            }

            Looping = false;
            Loop.Stop();
            Release();
        }

        void Update()
        {
            if (_playWhenReady && AppSession.Current.WorldReady)
            {
                _playWhenReady = false;
                PlayAtLaunch();
            }

            if (Looping)
            {
                // The player has gone on to the menu, or a game has begun from here: the loop is over.
                if (!Flow.TitleShowing)
                {
                    LeaveLoop();
                }

                return;
            }

            if (!IsPlaying)
            {
                return;
            }

            if (Flow.State != AppState.Menu)
            {
                // A game has begun under the film: it gives way.
                EndFilm();
                return;
            }

            if (HeldForLoading)
            {
                if (AppSession.Current.IsLoading || AppSession.Current.Covered)
                {
                    return;
                }

                HeldForLoading = false;
                Timeline.Resume();
            }

            // The film holds on its last frame, so that this is where it hands over, in one frame.
            if (Timeline.time >= Timeline.duration - EndMargin)
            {
                FinishedCount++;
                EndFilm();
            }
            else if (Timeline.time >= SkipGuardSeconds && SkipPressed())
            {
                Skip();
            }
        }

        void LateUpdate()
        {
            if (IsPlaying || Looping)
            {
                // The sky dome is drawn around whichever camera is in use.
                Sky.position = Brain.transform.position;
            }
        }

        static bool SkipPressed()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            Touchscreen touch = Touchscreen.current;

            // A phone's Back arrives as Escape; a tap anywhere on the screen skips as a click does.
            return (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
                || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
                || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
        }

        void OnTimelineStopped(PlayableDirector director)
        {
            // The film holds on its last frame until this class takes it off. Stopped by anything else (its object
            // switched off, the scene going), it is simply over.
            if (!IsPlaying)
            {
                return;
            }

            IsPlaying = false;
            HeldForLoading = false;
            TitleVisible = false;
            if (Brain != null)
            {
                Brain.enabled = false;
            }

            if (Rig != null)
            {
                Rig.Suspended = false;
            }
        }

        /// <summary>
        /// The film is over, by itself or skipped: its last scene goes round as the title's (story 130). With no
        /// menu for it any more, or no city, everything is given back instead.
        /// </summary>
        void EndFilm()
        {
            IsPlaying = false;
            HeldForLoading = false;
            TitleVisible = false;
            Timeline.Stop();
            if (Flow.State == AppState.Menu && !Flow.TrainingScene && Flow.View.HasMap)
            {
                EnterLoop(true);
            }
            else
            {
                Release();
            }
        }

        void EnterLoop(bool fromFilm)
        {
            // The loop is the title screen's picture: the player stands before the menu again.
            AppSession.Current.TitleDismissed = false;
            Looping = true;
            LoopFromFilm = fromFilm;
            LoopBeganAt = Time.unscaledTime;
            LoopCount++;
            Rig.Suspended = true;
            Brain.enabled = true;
            Flow.View.PoseForCutscene(StageFirst, StageSecond);
            BindMonsters(Loop);
            Loop.time = 0d;
            Loop.Play();

            // Its first frame now, so that no frame of the picture is without it: the camera would stand that
            // frame where the scene keeps it, at the start of the last shot.
            Loop.Evaluate();
            Flow.NotifyChanged();
        }

        void Release()
        {
            Brain.enabled = false;
            Rig.Suspended = false;
            Flow.View.RestoreIdlePose();
            Flow.NotifyChanged();
        }

        // ---- called by signals on the timelines

        public void ShowTitle()
        {
            SignalsReceived++;
            TitleVisible = true;
            Audio.Play(AudioDirector.Cue.Win, 0.6f);
        }

        public void HideTitle()
        {
            SignalsReceived++;
            TitleVisible = false;
        }

        public void MonstersStomp()
        {
            SignalsReceived++;
            StompCount++;
            foreach (MonsterView monster in Flow.View.Monsters)
            {
                Particles.Dust(monster.transform.position, 14, 1.6f);
                Audio.PlayAt(AudioDirector.Cue.Land, monster.transform.position);
            }
        }
    }
}
