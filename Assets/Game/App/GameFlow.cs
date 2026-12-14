using System;
using System.Threading.Tasks;
using SkylineSquabble.AI;
using SkylineSquabble.Input;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>Top-level application states shown by the UI.</summary>
    public enum AppState : byte
    {
        Menu = 0,
        Connecting = 1,
        WaitingForOpponent = 2,
        InSession = 3,
        OpponentLeft = 4,
        FindingRooms = 5,

        /// <summary>In a room's lobby: players gather and say they are ready (2026-11-28 improvements, phase 4).</summary>
        Lobby = 6,

        /// <summary>Finding a random match of four online, then reaching its host, until the match begins (story 088).</summary>
        Matching = 7,

        /// <summary>Seated in an online room until everyone is ready, then reaching its host until the match begins (story 090).</summary>
        Room = 8
    }

    /// <summary>
    /// Orchestrates the application: which session is running and what the UI should present.
    /// UI talks to this class only through its public commands.
    /// </summary>
    public sealed class GameFlow : MonoBehaviour
    {
        public GameConfig Config;
        public GameView View;
        public LocalPlayerInput LocalInput;
        public SessionLauncher Launcher;

        /// <summary>Finds a random match of four online (story 088).</summary>
        public OnlineMatchmaker Matchmaker;
        public AudioDirector Audio;
        public GraphicsQuality Graphics;
        public DefenceForce Defence;

        /// <summary>True in the training scene, which starts its match by itself and has no menu.</summary>
        public bool TrainingScene;
        public TrainingDirector Training;

        /// <summary>The first-run tutorial (story 079).</summary>
        public TutorialDirector Tutorial;

        /// <summary>The opening cutscene; only the menu scene has one.</summary>
        public CutsceneDirector Cutscene;

        /// <summary>True while the opening cutscene is on screen.</summary>
        public bool CutscenePlaying => Cutscene != null && Cutscene.IsPlaying;

        /// <summary>True while the opening's last scene goes round behind the title screen (story 130).</summary>
        public bool TitleSceneOn => Cutscene != null && Cutscene.Looping;

        /// <summary>
        /// Plays the opening cutscene from the menu. It films the city, which the menu does not hold (story 118): the
        /// map is loaded for it first, behind the loading screen. When it ends, its last scene stays as the title's
        /// (story 130), and the city goes when the player goes on to the menu.
        /// </summary>
        public void PlayIntro()
        {
            if (Cutscene == null || CutscenePlaying || State != AppState.Menu || AppSession.Current.IsLoading)
            {
                return;
            }

            if (Maps == null)
            {
                Cutscene.Play();
                return;
            }

            _introAsked = true;
            _titleAsked = false;
        }

        /// <summary>Loads a round's map and lets it go after (story 118). None on the training ground, whose scene holds its own.</summary>
        public MapLoader Maps;

        /// <summary>The longest the loading screen stays up after the host has begun the round, waiting for its countdown to arrive here.</summary>
        const float RoundArrivesWithinSeconds = 1.5f;

        bool _introAsked;

        /// <summary>True from the menu asking for the title until its scene is up (story 130).</summary>
        bool _titleAsked;
        int _reportedLoad;
        float _roundBegunAt = -1f;

#if AUTOTEST
        /// <summary>Test builds only: the map is loaded while the menu is up, for the scenarios that look at the city without playing on it.</summary>
        public bool ShowMapForTesting { get; set; }

        /// <summary>Test builds only: seconds this machine waits, with its map loaded, before it says so: a slow machine.</summary>
        public static float MapLoadDelayForTesting { get; set; }

        int _delayedLoad;
        float _delayedUntil;
#endif

        /// <summary>
        /// Every frame: the map follows what is going on (story 118). A round has it loaded fresh, numbered by the
        /// host; the opening and the title's scene after it (story 130) have it shown; the menu, a room's lobby and
        /// everything else have none. This machine tells the host when its map for a round stands ready, and the
        /// loading screen stays up until that round begins.
        /// </summary>
        void FollowMap()
        {
            if (Session == null)
            {
                _reportedLoad = 0;
            }

            bool match = Session != null && Session.IsSpawned && Session.Stage == SessionStage.Match && Session.LoadSerial != 0;
            int load = match ? Session.LoadSerial : 0;
            if (Maps == null)
            {
                // The training ground's map is part of its scene: it is there already.
                ReportLoad(match, load, true);
                return;
            }

            // The title is the opening's last scene, going round (story 130): asked for from the menu, or standing
            // before it with no opening first (the menu's scene loaded again from the title), the city is loaded for
            // it behind the loading screen.
            bool titleComing = Cutscene != null && Session == null && !_introAsked && !CutscenePlaying && !Cutscene.WaitingToPlay && !Cutscene.Looping
                && (_titleAsked || TitleShowing);
            bool show = _introAsked || titleComing || CutscenePlaying || (Cutscene != null && (Cutscene.WaitingToPlay || Cutscene.Looping));
#if AUTOTEST
            show |= ShowMapForTesting;
#endif

            // A game stopped by someone leaving keeps the map it was played on, behind the notice.
            bool stopped = Session != null && Session.IsSpawned && Session.Stage == SessionStage.Halted;
            Maps.Want(match ? load : stopped ? Maps.Wanted : show && Session == null ? MapLoader.Show : MapLoader.None);
            ReportLoad(match, load, Maps.Loaded == load);
            if (_introAsked && Maps.Loaded == MapLoader.Show)
            {
                _introAsked = false;
                Cutscene.Play();
            }
            else if (titleComing && Maps.Loaded == MapLoader.Show)
            {
                _titleAsked = false;
                if (!Cutscene.ShowLoop())
                {
                    // No scene to stand behind it: the menu is where the player is.
                    AppSession.Current.TitleDismissed = true;
                    NotifyChanged();
                }
            }

            if (!match)
            {
                // The opening asked for from the menu, and the title's scene, start behind the screen, which then
                // lifts on them.
                Maps.HoldCover = (_introAsked || (titleComing && !Cutscene.Looping)) && State == AppState.Menu;
                _introAsked &= State == AppState.Menu;
                _titleAsked &= State == AppState.Menu;
                _roundBegunAt = -1f;
                return;
            }

            if (Session.GateOpen || _reportedLoad != load)
            {
                Maps.HoldCover = true;
                _roundBegunAt = -1f;
                return;
            }

            // The host has begun the round: the screen lifts on its countdown, which is a moment behind that word.
            if (_roundBegunAt < 0f)
            {
                _roundBegunAt = Time.unscaledTime;
            }

            MatchPhase phase = View.HasSnapshot ? View.Latest.MatchPhase : MatchPhase.Waiting;
            bool arrived = phase == MatchPhase.Countdown || phase == MatchPhase.Fighting;
            Maps.HoldCover = !arrived && Time.unscaledTime - _roundBegunAt < RoundArrivesWithinSeconds;
        }

        /// <summary>Tells the host, once for each load it asks for, that this machine has the map.</summary>
        void ReportLoad(bool match, int load, bool loaded)
        {
            if (!match || !loaded || load == _reportedLoad)
            {
                return;
            }

#if AUTOTEST
            if (MapLoadDelayForTesting > 0f)
            {
                if (_delayedLoad != load)
                {
                    _delayedLoad = load;
                    _delayedUntil = Time.unscaledTime + MapLoadDelayForTesting;
                }

                if (Time.unscaledTime < _delayedUntil)
                {
                    return;
                }
            }
#endif

            _reportedLoad = load;
            Session.ReportMapLoaded(load);
        }

        /// <summary>
        /// Switches between Korean and English. Screens take their text when they are built, so the
        /// menu scene is loaded again, behind the loading screen.
        /// </summary>
        public void ToggleLanguage()
        {
            if (State != AppState.Menu || CutscenePlaying || AppSession.Current.IsLoading || AppSession.Current.Covered)
            {
                return;
            }

            Settings.Language = Settings.Language == GameLanguage.Korean ? GameLanguage.English : GameLanguage.Korean;
            Settings.Save();
            Strings.Language = Settings.Language;
            Launcher.Stop();
            AppSession.Current.Load(AppSession.MainScene);
        }

        /// <summary>True while the title screen stands before the menu: at a run's first menu, until the player starts.</summary>
        public bool TitleShowing => State == AppState.Menu && !TrainingScene && !AppSession.Current.TitleDismissed;

        /// <summary>
        /// Leaves the title screen for the menu. The scene behind the title stops, the camera and the monsters are
        /// given back, and the city is let go in the same frame, so the menu's stage is what stands behind it
        /// (story 130).
        /// </summary>
        public void DismissTitle()
        {
            if (!TitleShowing)
            {
                return;
            }

            AppSession.Current.TitleDismissed = true;
            _titleAsked = false;
            if (Cutscene != null)
            {
                Cutscene.LeaveLoop();
            }

            FollowMap();
            NotifyChanged();
        }

        /// <summary>
        /// Goes back from the menu to the title screen: the home screen's back arrow (story 049). The title stands
        /// over the opening's last scene (story 130): the city is loaded for it behind the loading screen, and the
        /// menu stays as it is until then.
        /// </summary>
        public void ShowTitle()
        {
            if (State != AppState.Menu || TrainingScene || !AppSession.Current.TitleDismissed || CutscenePlaying || AppSession.Current.IsLoading)
            {
                return;
            }

            if (Maps == null || Cutscene == null)
            {
                // No scene for it here: the title alone, or with the city this scene holds.
                AppSession.Current.TitleDismissed = false;
                if (Cutscene != null)
                {
                    Cutscene.ShowLoop();
                }

                NotifyChanged();
                return;
            }

            _introAsked = false;
            _titleAsked = true;
        }

        /// <summary>
        /// Opens an online room from the room list (story 090; story 049: a battle mode's play button lists the rooms,
        /// and opening one's own is a button on that list): named after this player, on the chosen map, with the
        /// battle mode's seats. Whoever opens it only names it; the machine that hosts best hosts its match.
        /// </summary>
        public void OpenRoom()
        {
            if ((State != AppState.FindingRooms && State != AppState.Menu) || Matchmaker == null)
            {
                return;
            }

            Matchmaker.Leave();
            if (!UseChosenMap(PendingPlay.Host))
            {
                return;
            }

            Launcher.MapIndex = Config.ActiveMapIndex;
            SetState(AppState.Room, string.Empty);
            Matchmaker.OpenRoom(Config, NetProtocol.SanitizeName(Settings.PlayerName), Config.ActiveMapIndex, Settings.RoomSize, Settings.PackedLook);
        }

        /// <summary>Tells the screens to refresh after something other than the state changed.</summary>
        public void NotifyChanged()
        {
            Changed?.Invoke();
        }

        Action _pendingStart;

        // When the pending start may run (unscaled seconds); only a test build's join delay sets it.
        float _pendingStartAt;
        GameSettings _settings;
        bool _settingsOpen;

        /// <summary>The online rooms listed while <see cref="AppState.FindingRooms"/> (story 090); empty otherwise.</summary>
        public System.Collections.Generic.IReadOnlyList<OnlineRoom> Rooms => State == AppState.FindingRooms && Matchmaker != null ? Matchmaker.Rooms : Array.Empty<OnlineRoom>();

        /// <summary>Changes whenever <see cref="Rooms"/> would look different on screen.</summary>
        public int RoomsRevision => Matchmaker != null ? Matchmaker.RoomsRevision : 0;

        /// <summary>True once the room list has been read since it was opened: "no rooms" is then a fact, not a wait.</summary>
        public bool RoomsRead => Matchmaker != null && Matchmaker.RoomsRead;

        /// <summary>This machine's saved preferences.</summary>
        public GameSettings Settings => _settings ??= GameSettings.Load();

        /// <summary>True while a single-player match is stopped by the settings window.</summary>
        public bool IsPaused => _settingsOpen && Session != null && Session.Mode == SessionMode.Single;

        /// <summary>
        /// True where the map's introduction (story 126) can be skipped: a game alone. In a room everyone sees the
        /// same length, and the countdown begins together.
        /// </summary>
        public bool MapIntroSkippable => State == AppState.InSession && Session != null && Session.Mode == SessionMode.Single;

        /// <summary>Skips what is left of the map's introduction, in a game alone: the countdown begins at once.</summary>
        /// <returns>False when there was none to skip.</returns>
        public bool SkipMapIntro()
        {
            return MapIntroSkippable && Session.SkipMapIntro();
        }

        public AppState State { get; private set; } = AppState.Menu;
        public string Notice { get; private set; } = string.Empty;
        public NetSession Session { get; private set; }

        /// <summary>Raised whenever <see cref="State"/> or <see cref="Notice"/> changes.</summary>
        public event Action Changed;

        /// <summary>Test hook: receives the AI instance of a new single-player session.</summary>
        public event Action<AiBrain> AiCreated;

        const int HardDifficulty = 2;

        /// <summary>Frames a second on the on-screen controller: the full rate, and the battery saver's.</summary>
        public const int PhoneFrameRate = 60;
        public const int SaverFrameRate = 30;

        bool _roundCounted;
        bool _setCounted;
        bool? _roundCounts;
        RoundCredit _credit;

        RoundCredit Credit => _credit ??= new RoundCredit(Config.OnlineCreditMinimumSeconds);

        bool OnlineMatch => Session != null && Session.Mode == SessionMode.Online;

        /// <summary>
        /// The most of one kind of blow a finished round may add to what is saved: the round's cap online, where
        /// the counts are the host's word (SEC-007), and no limit against the AI, where they are this machine's own.
        /// </summary>
        public int RoundCountLimit => OnlineMatch ? Mathf.Max(0, Config.RoundCountCap) : int.MaxValue;

#if AUTOTEST
        /// <summary>
        /// Test builds only: a player entering a lobby says ready at once, so the scenarios written
        /// before there was a lobby still start their game when the second player joins.
        /// </summary>
        public static bool AutoReadyForTesting { get; set; }

        /// <summary>
        /// Test builds only: seconds a machine waits, once its room's match is ready, before it connects to the host,
        /// so a scenario can have a room's second player connect after its third (story 113).
        /// </summary>
        public static float JoinDelayForTesting { get; set; }
#endif

        bool RoundFinished => !TrainingScene && State == AppState.InSession && Session != null && View.HasSnapshot
            && View.Latest.MatchPhase == MatchPhase.Finished;

        /// <summary>
        /// True when the round that has just finished goes on the record and towards achievements
        /// (SEC-007); false while no round has just finished. Decided once for each round.
        /// </summary>
        public bool RoundCounted
        {
            get
            {
                if (!RoundFinished)
                {
                    return false;
                }

                _roundCounts ??= Credit.Judge(OnlineMatch, Time.time);
                return _roundCounts.Value;
            }
        }

        /// <summary>Counts what the player's monster does in a real match towards the achievements (story 028).</summary>
        void OnViewEvent(SimEvent simEvent)
        {
            if (!TrainingScene && State == AppState.InSession)
            {
                AchievementTracker tracker = AppSession.Current.Achievements;
                if (simEvent.Kind == SimEventKind.PhaseChanged && (MatchPhase)simEvent.Value == MatchPhase.Fighting)
                {
                    Credit.Begin(Time.time);

                    // Against another player nothing counts until the round is over and judged.
                    tracker.EndHold(false, 0);
                    if (OnlineMatch)
                    {
                        tracker.BeginHold();
                    }
                }

                Credit.Observe(in simEvent, View.LocalSlot);
                tracker.Handle(in simEvent, View.LocalSlot);
            }
        }

        void UpdateAchievements()
        {
            AppSession app = AppSession.Current;
            if (!RoundFinished)
            {
                _roundCounted = false;
                _setCounted = false;
                _roundCounts = null;
                if (State != AppState.InSession)
                {
                    // An online round that was left before it ended is not one that counts.
                    app.Achievements.EndHold(false, 0);
                    if (app.Achievements.Dirty)
                    {
                        // Hits from a match against the AI that was left before it ended.
                        app.SaveAchievements();
                    }
                }

                return;
            }

            AchievementTracker tracker = app.Achievements;
            Snapshot latest = View.Latest;
            bool counts = RoundCounted;
            if (!_roundCounted)
            {
                _roundCounted = true;
                tracker.EndHold(counts, Config.RoundCountCap);
                if (counts)
                {
                    bool hardAi = Session.Mode == SessionMode.Single && Settings.Difficulty == HardDifficulty;
                    tracker.RoundEnded(latest.Winner, View.LocalSlot, latest.Monster(View.LocalSlot).Health, Config.MaxHealth, hardAi);
                }
            }

            // The set score can arrive a moment after the round's result, so it is looked at until it shows a win.
            if (!_setCounted && counts && MatchRules.SetWinner(Session.AllWins(), Session.PlayerCount, Config.RoundsToWinSet) == View.LocalSlot)
            {
                _setCounted = true;
                tracker.Add(AchievementKind.SetsWon);
            }

            if (tracker.Dirty)
            {
                app.SaveAchievements();
            }
        }

        void OnEnable()
        {
            // The training scene has no home screen, so it has no lobby to load either (story 053).
            View.HasHome = !TrainingScene;
            View.EventRaised += OnViewEvent;
            Application.wantsToQuit += HoldQuitForLobby;
            Launcher.LocalConnectionLost += OnLocalConnectionLost;
            Launcher.RemoteConnected += OnRemoteConnected;
            Launcher.RemoteDisconnected += OnRemoteDisconnected;
            if (Matchmaker != null)
            {
                Matchmaker.Backend ??= new UgsOnlineBackend(OnlineProfile());
                Matchmaker.HostReady += OnMatchHost;
                Matchmaker.JoinReady += OnMatchJoin;
                Matchmaker.Failed += OnMatchFailed;
                Matchmaker.HostPlayersChanged += OnMatchHostPlayersChanged;
            }
        }

        /// <summary>
        /// The sign-in profile: none in the game; in the test build "--ugsProfile name" makes several copies on one
        /// machine different players (story 088).
        /// </summary>
        static string OnlineProfile()
        {
#if AUTOTEST
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--ugsProfile")
                {
                    return args[i + 1];
                }
            }
#endif
            return null;
        }

        void OnDisable()
        {
            View.EventRaised -= OnViewEvent;
            Application.wantsToQuit -= HoldQuitForLobby;
            Launcher.LocalConnectionLost -= OnLocalConnectionLost;
            Launcher.RemoteConnected -= OnRemoteConnected;
            Launcher.RemoteDisconnected -= OnRemoteDisconnected;
            if (Matchmaker != null)
            {
                Matchmaker.HostReady -= OnMatchHost;
                Matchmaker.JoinReady -= OnMatchJoin;
                Matchmaker.Failed -= OnMatchFailed;
                Matchmaker.HostPlayersChanged -= OnMatchHostPlayersChanged;
                Matchmaker.Leave();
            }

            if (_lowLatencyHeld)
            {
                _lowLatencyHeld = false;
                AndroidWifi.ReleaseLowLatency();
            }
        }

        void Start()
        {
            LocalInput.LoadBindings(Settings.Bindings);
            View.SetMenuLook(Settings.PackedLook);
            View.CameraRig.ZoomFactor = Settings.CameraZoom;
            View.CameraRig.ZoomChanged += OnZoomChanged;
            ApplySettings();
            ApplyDisplay();
            if (Application.isMobilePlatform)
            {
                // A phone dims a screen nobody types on.
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }

            AppSession app = AppSession.Current;
            if (app.PendingNotice.Length > 0)
            {
                string notice = app.PendingNotice;
                app.PendingNotice = string.Empty;
                SetState(AppState.Menu, notice);
            }

            StartCoroutine(ReportReady());
            Launcher.MapIndex = Config.ActiveMapIndex;
            if (TrainingScene)
            {
                // The training ground opened for the first-run tutorial plays it, against its dummy.
                TutorialScene = app.TutorialRun;
                app.TutorialRun = false;
                if (TutorialScene)
                {
                    StartTutorial();
                }
                else
                {
                    StartSingle();
                }
            }
            else
            {
                ResumePendingPlay();
            }
        }

        /// <summary>What was asked for before the world was built again for another map (story 080).</summary>
        void ResumePendingPlay()
        {
            AppSession app = AppSession.Current;
            PendingPlay play = app.PendingPlay;
            app.PendingPlay = PendingPlay.None;
            switch (play)
            {
                case PendingPlay.Single:
                    StartSingle();
                    break;

                case PendingPlay.Host:
                    OpenRoom();
                    break;

                case PendingPlay.Join:
                    // The world is now built for the room's map: its seat is taken straight away.
                    string room = app.PendingRoom;
                    app.PendingRoom = string.Empty;
                    EnterRoom(room);
                    break;
            }
        }

        /// <summary>The world is built in the scene's first frames; after that the loading screen may lift.</summary>
        System.Collections.IEnumerator ReportReady()
        {
            yield return null;
            yield return null;

            // A run's first menu opens with the cutscene, which films the city: the map is loaded for it behind
            // this same loading screen (story 118). So is the title's scene, when the menu's scene comes back to the
            // title with no opening before it (story 130).
            float deadline = Time.realtimeSinceStartup + OpeningMapSeconds;
            while (Maps != null && Cutscene != null && Time.realtimeSinceStartup < deadline
                && (Cutscene.WaitingToPlay ? Maps.Loaded != MapLoader.Show : TitleShowing && !Cutscene.Looping && !CutscenePlaying))
            {
                yield return null;
            }

            AppSession.Current.WorldReady = true;
        }

        /// <summary>The longest the first loading screen waits for the opening's map.</summary>
        const float OpeningMapSeconds = 15f;

        /// <summary>Leaves for the training ground, carrying on from the save or starting again.</summary>
        public void OpenTraining(bool continueRun)
        {
            _pendingStart = null;
            Launcher.Stop();
            AppSession.Current.ContinueTraining = continueRun;
            AppSession.Current.Load(AppSession.TrainingScene);
        }

        /// <summary>Starts the training ground again from the beginning.</summary>
        public void RestartTraining()
        {
            EndSession(string.Empty);
            AppSession.Current.ContinueTraining = false;
            AppSession.Current.Load(AppSession.TrainingScene);
        }

        void OnZoomChanged(float zoom)
        {
            Settings.CameraZoom = zoom;
            Settings.Save();
        }

        /// <summary>
        /// Puts the game on the screen the way the player chose. A phone always fills its screen. On a
        /// PC nothing is touched while the game is already in the chosen mode, so a window keeps the
        /// size the player dragged it to. Full screen is a borderless window over the whole desktop,
        /// never exclusive full screen (2026-11-30): with Direct3D 12 the game froze or crashed while
        /// changing in or out of exclusive mode, which a notice, Alt+Tab or another program's window
        /// sets off at any moment; through the flip model a borderless window is as quick.
        /// </summary>
        public void ApplyDisplay()
        {
            if (Application.isMobilePlatform)
            {
                Screen.fullScreen = true;
                return;
            }

            FullScreenMode wanted = Settings.ScreenMode == ScreenMode.Windowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            if (Screen.fullScreenMode == wanted)
            {
                return;
            }

            int desktopWidth = Display.main.systemWidth;
            int desktopHeight = Display.main.systemHeight;
            if (wanted == FullScreenMode.Windowed)
            {
                Vector2Int window = GameSettings.WindowSizeFor(desktopWidth, desktopHeight);
                Screen.SetResolution(window.x, window.y, FullScreenMode.Windowed);
            }
            else
            {
                Screen.SetResolution(desktopWidth, desktopHeight, wanted);
            }
        }

        /// <summary>Applies the current preferences to input and audio.</summary>
        public void ApplySettings()
        {
            LocalInput.MouseSensitivity = Settings.MouseSensitivity;
            LocalInput.InvertLook = Settings.InvertLook;

            // Which shoulder the water gun's view comes in over, and with it the hand its gun is drawn in (story 124).
            View.CameraRig.AimOnRight = Settings.AimShoulderRight;
            if (View.HeldWeapons != null)
            {
                View.HeldWeapons.GunOnLeft = Settings.AimShoulderRight;
            }

            AudioListener.volume = Settings.MasterVolume;
            Audio.SetMusicVolume(Settings.MusicVolume);
            Graphics.Apply(Settings.Quality, Settings.VerticalSync);
            View.SetAssistedColours(Settings.ColorAssist);
            if (LocalInput.TouchMode)
            {
                // A phone draws 30 frames a second unless asked for more; the player chooses which.
                Application.targetFrameRate = Settings.BatterySaver ? SaverFrameRate : PhoneFrameRate;
            }
        }

        /// <summary>Tells the game the settings window opened or closed.</summary>
        public void SetSettingsOpen(bool open)
        {
            _settingsOpen = open;
            UpdateInputSuspension();
        }

        /// <summary>The player's controls do nothing while a window is open or the match has stopped.</summary>
        void UpdateInputSuspension()
        {
            LocalInput.Suspended = _settingsOpen || State == AppState.OpponentLeft;
        }

        /// <summary>The name to show for a slot in the current session.</summary>
        public string DisplayName(int slot)
        {
            if (Session != null)
            {
                return Session.DisplayName(slot);
            }

            return Strings.CharacterNames[Mathf.Clamp(View.Monsters[slot].Character, 0, Strings.CharacterNames.Length - 1)];
        }

        bool _lowLatencyHeld;

        void Update()
        {
            UpdateAchievements();
            FollowSessionStage();
            FollowMap();
            bool online = Session != null && Session.Mode == SessionMode.Online;
            if (online != _lowLatencyHeld)
            {
                _lowLatencyHeld = online;
                if (online)
                {
                    AndroidWifi.HoldLowLatency();
                }
                else
                {
                    AndroidWifi.ReleaseLowLatency();
                }
            }

            if (_pendingStart != null && !Launcher.IsBusy && Time.unscaledTime >= _pendingStartAt)
            {
                Action start = _pendingStart;
                _pendingStart = null;
                start();
            }
        }

        /// <summary>True when this training ground was opened for the first-run tutorial: no course quests, no saves.</summary>
        public bool TutorialScene { get; private set; }

        /// <summary>
        /// Starts the first-run tutorial (story 079): on the training ground, against its dummy, with no clock,
        /// taught step by step (the user, 2026-12-01: "훈련장에서 훈련시켜"). From the menu the training ground
        /// is loaded for it first. The menu comes back when it ends.
        /// </summary>
        public void StartTutorial()
        {
            if (Tutorial == null)
            {
                StartSingle();
                return;
            }

            if (!TutorialScene)
            {
                _pendingStart = null;
                Launcher.Stop();
                AppSession.Current.TutorialRun = true;
                AppSession.Current.Load(AppSession.TrainingScene);
                return;
            }

            Tutorial.Prepare();
            _pendingStart = () =>
            {
                if (Launcher.StartSingle(GameSimulation.MonsterCount, false))
                {
                    SetState(AppState.InSession, string.Empty);
                }
                else
                {
                    // There is no menu here to show the problem on: go back to the one that has.
                    Tutorial.Abort();
                    AppSession.Current.PendingNotice = Strings.NoticeStartFailed;
                    AppSession.Current.Load(AppSession.MainScene);
                }
            };
        }

        /// <summary>
        /// The map to play for this player's choice; when it is not the one this world was built from, the
        /// scene is loaded again for it and <paramref name="then"/> starts there. False while that happens.
        /// </summary>
        bool UseChosenMap(PendingPlay then, int wanted = -2)
        {
            int map = wanted >= 0 ? wanted : MapChoice.Resolve(Settings.MapChoice, Config.MapCount, UnityEngine.Random.value);
            Launcher.MapIndex = Config.ActiveMapIndex;
            if (TrainingScene || !MapChoice.NeedsReload(Config.ActiveMapIndex, map))
            {
                return true;
            }

            AppSession app = AppSession.Current;
            app.MapIndex = map;
            app.PendingPlay = then;
            app.Load(AppSession.MainScene);
            return false;
        }

        /// <summary>Starts a game against the AI.</summary>
        public void StartSingle()
        {
            if (!UseChosenMap(PendingPlay.Single))
            {
                return;
            }

            _pendingStart = () =>
            {
                // The item rule waits for its design: no game is started with it yet.
                if (Launcher.StartSingle(TrainingScene ? 2 : Settings.SoloPlayers, false))
                {
                    SetState(AppState.InSession, string.Empty);
                }
                else if (TrainingScene)
                {
                    // There is no menu here to show the problem on: go back to the one that has.
                    AppSession.Current.PendingNotice = Strings.NoticeStartFailed;
                    AppSession.Current.Load(AppSession.MainScene);
                }
                else
                {
                    SetState(AppState.Menu, Strings.NoticeStartFailed);
                }
            };
        }

        /// <summary>
        /// Looks for a random match of four over the internet (story 088). There is no room owner: once four are
        /// found, the machine that hosts best hosts through Unity Relay and the others connect to it.
        /// </summary>
        public void QuickMatch()
        {
            if (State != AppState.Menu || Matchmaker == null)
            {
                return;
            }

            Launcher.MapIndex = Config.ActiveMapIndex;
            SetState(AppState.Matching, string.Empty);
            Matchmaker.Begin(Config, NetProtocol.SanitizeName(Settings.PlayerName), Config.ActiveMapIndex);
        }

        /// <summary>True while an online search or room (story 088, 090) is reaching its match.</summary>
        bool Gathering => State == AppState.Matching || State == AppState.Room;

        void OnMatchHost(RelayServerData relay, int players)
        {
            if (!Gathering)
            {
                return;
            }

            _pendingStart = () =>
            {
                if (!Launcher.StartRelayHost(relay, players))
                {
                    EndSession(Strings.NoticeOnlineFailed);
                }
            };
        }

        void OnMatchJoin(RelayServerData relay, int place)
        {
            if (!Gathering)
            {
                return;
            }

#if AUTOTEST
            _pendingStartAt = Time.unscaledTime + JoinDelayForTesting;
#endif

            _pendingStart = () =>
            {
                if (!Launcher.StartRelayClient(relay, place))
                {
                    EndSession(Strings.NoticeOnlineFailed);
                }
            };
        }

        void OnMatchFailed()
        {
            if (State == AppState.Matching)
            {
                EndSession(Strings.NoticeOnlineFailed);
            }
            else if (State == AppState.Room)
            {
                EndSession(Matchmaker.LastFailure == OnlineMatchmaker.Failure.RoomGone ? Strings.NoticeRoomGone : Strings.NoticeOnlineFailed);
            }
            else if (State == AppState.FindingRooms)
            {
                EndSession(Strings.NoticeFindFailed);
            }
        }

        /// <summary>A room's player gave up before connecting to this host: its match begins with those still coming.</summary>
        void OnMatchHostPlayersChanged(int players)
        {
            if (State == AppState.Room && Session != null && Session.IsServer && Session.Stage == SessionStage.Lobby)
            {
                Session.SetRoomSize(players);
            }
        }

        /// <summary>Shows the online rooms of the battle mode's size (story 090), read again every few seconds.</summary>
        public void FindRooms()
        {
            if (State != AppState.Menu || Matchmaker == null)
            {
                return;
            }

            SetState(AppState.FindingRooms, string.Empty);
            Matchmaker.BrowseRooms(Config, Settings.RoomSize);
        }

        /// <summary>
        /// Takes a seat in a listed room (story 090). A room on another map has the world built for that map first,
        /// and is entered there. Ignored if the room is no longer listed.
        /// </summary>
        public void JoinRoom(string roomId)
        {
            if (State != AppState.FindingRooms || Matchmaker == null)
            {
                return;
            }

            int map = -1;
            foreach (OnlineRoom room in Matchmaker.Rooms)
            {
                if (room.Id == roomId)
                {
                    map = room.Map;
                }
            }

            if (map < 0)
            {
                return;
            }

            Matchmaker.Leave();
            if (map != Config.ActiveMapIndex)
            {
                AppSession.Current.PendingRoom = roomId;
                if (!UseChosenMap(PendingPlay.Join, map))
                {
                    return;
                }
            }

            EnterRoom(roomId);
        }

        void EnterRoom(string roomId)
        {
            if (string.IsNullOrEmpty(roomId) || Matchmaker == null)
            {
                return;
            }

            Launcher.MapIndex = Config.ActiveMapIndex;
            SetState(AppState.Room, string.Empty);
            Matchmaker.JoinRoom(Config, roomId, NetProtocol.SanitizeName(Settings.PlayerName), Settings.PackedLook);
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only (story 090): opens a room on this machine's port and waits in its lobby, for the scripted
        /// tests of two or more copies of the game on one machine. Players reach rooms online, never by address.
        /// </summary>
        public void HostOnline()
        {
            Launcher.MapIndex = Config.ActiveMapIndex;
            _pendingStart = () =>
            {
                if (Launcher.StartOnlineHost(TestPort()))
                {
                    SetState(AppState.Lobby, string.Empty);
                }
                else
                {
                    Launcher.Stop();
                    SetState(AppState.Menu, Strings.NoticeHostFailed);
                }
            };
        }

        /// <summary>
        /// Test builds only: the port rooms are opened on and joined at by address. "--port N" on the command line
        /// gives a test run a port of its own, so two runs on one machine do not walk into each other's rooms.
        /// </summary>
        static ushort TestPort()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--port" && ushort.TryParse(args[i + 1], out ushort port) && port > 1023)
                {
                    return port;
                }
            }

            return NetProtocol.DefaultPort;
        }

        /// <summary>Test builds only (story 090): joins a room by its address, as the scripted tests on one machine do.</summary>
        public void JoinOnline(string address)
        {
            string trimmed = address == null ? string.Empty : address.Trim();
            if (trimmed.Length == 0)
            {
                return;
            }

            if (State == AppState.FindingRooms)
            {
                Matchmaker?.Leave();
                SetState(AppState.Connecting, string.Empty);
            }

            Launcher.MapIndex = Config.ActiveMapIndex;
            _pendingStart = () =>
            {
                if (Launcher.StartClient(trimmed, TestPort()))
                {
                    SetState(AppState.Connecting, string.Empty);
                }
                else
                {
                    SetState(AppState.Menu, Strings.NoticeJoinFailed);
                }
            };
        }
#endif

        /// <summary>Requests another match in the current session.</summary>
        public void RequestRematch()
        {
            if (Session != null)
            {
                Session.RequestRematch();
            }
        }

        /// <summary>Ends the session and shows the menu, optionally with a message.</summary>
        public void ReturnToMenu()
        {
            EndSession(string.Empty);
            if (TrainingScene)
            {
                AppSession.Current.Load(AppSession.MainScene);
            }
        }

        /// <summary>Closes the application.</summary>
        public void QuitGame()
        {
            Quit(0);
        }

        int _exitCode;
        bool _quitting;

        /// <summary>Closes the application with <paramref name="exitCode"/>, once it has left any online lobby.</summary>
        public void Quit(int exitCode)
        {
            _exitCode = exitCode;
            Application.Quit(exitCode);
        }

        /// <summary>
        /// A game closed while in an online lobby leaves it first (story 090): the services otherwise keep its seat
        /// taken, so a random match counts a player who never comes and a room stays on the list. The quit waits for
        /// the services' answer, at most <see cref="GameConfig.QuitLeaveSeconds"/>; a second close does not wait.
        /// </summary>
        bool HoldQuitForLobby()
        {
            if (_quitting || Matchmaker == null || !Matchmaker.InLobby)
            {
                return true;
            }

            _quitting = true;
            Matchmaker.Leave();
            _ = QuitOnceLeft(Matchmaker.Leaving);
            return false;
        }

        async Task QuitOnceLeft(Task leaving)
        {
            await Task.WhenAny(leaving, Task.Delay(Mathf.RoundToInt(Config.QuitLeaveSeconds * 1000f)));
            Debug.Log("[online] left the lobby before closing: " + (leaving.IsCompleted ? "done" : "no answer in time"));
            Application.Quit(_exitCode);
        }

        /// <summary>Called by the session once it exists on this machine.</summary>
        public void OnSessionSpawned(NetSession session)
        {
            Session = session;
            if (State == AppState.Connecting)
            {
                SetState(StateOf(session.Stage), string.Empty);
            }
        }

        /// <summary>What the screens show for where an online room is.</summary>
        static AppState StateOf(SessionStage stage)
        {
            return stage == SessionStage.Lobby ? AppState.Lobby : stage == SessionStage.Halted ? AppState.OpponentLeft : AppState.InSession;
        }

        SessionStage _lastStage = SessionStage.Lobby;

        /// <summary>
        /// An online room moves between its lobby, a game, and a game stopped by someone leaving; the
        /// host moves it, and every player's screens follow.
        /// </summary>
        void FollowSessionStage()
        {
            if (Session == null || Session.Mode != SessionMode.Online
                || (State != AppState.Lobby && State != AppState.InSession && State != AppState.OpponentLeft && !Gathering))
            {
                _lastStage = SessionStage.Lobby;
                return;
            }

            SessionStage stage = Session.Stage;

            // A random match (story 088) has no lobby to show: its players wait on the matching screen until the
            // host has all four and begins, and then leave the match's listing. An online room's players (story 090)
            // wait in the room in the same way, and the room closes behind them.
            if (Gathering)
            {
                if (stage == SessionStage.Lobby)
                {
                    return;
                }

                Matchmaker?.Leave();
            }
            if (stage == SessionStage.Lobby && _lastStage != SessionStage.Lobby)
            {
                View.ReturnToLobby();
            }

            _lastStage = stage;
            AppState wanted = StateOf(stage);
            if (wanted != State)
            {
                SetState(wanted, wanted == AppState.OpponentLeft ? LeaverNotice() : string.Empty);
            }

#if AUTOTEST
            if (AutoReadyForTesting && wanted == AppState.Lobby && Session.LocalSlot >= 0 && !Session.LocalReady)
            {
                Session.SetReady(true);
            }
#endif
        }

        /// <summary>Who left: "your opponent" in a game of two, the player's name in a bigger one.</summary>
        string LeaverNotice()
        {
            int leaver = Session.Leaver;
            if (Session.PlayerCount <= 2 || leaver < 0)
            {
                return Strings.NoticeOpponentLeft;
            }

            return string.Format(Strings.NoticePlayerLeftFormat, Session.DisplayName(leaver));
        }

        /// <summary>Says this player is ready to start, or not: in an online room (story 090) or a room's lobby.</summary>
        public void SetReady(bool ready)
        {
            if (State == AppState.Room)
            {
                Matchmaker?.SetReady(ready);
            }
            else if (State == AppState.Lobby)
            {
                Session?.SetReady(ready);
            }
        }

        /// <summary>True when this player has said they are ready, in an online room or a room's lobby.</summary>
        public bool LocalReady => State == AppState.Room ? Matchmaker != null && Matchmaker.LocalReady : Session != null && Session.LocalReady;

        /// <summary>Host only: how many seats the room has. Remembered for the next room.</summary>
        public void SetRoomSize(int size)
        {
            if (State == AppState.Lobby && Session != null && Session.IsServer)
            {
                Session.SetRoomSize(size);
                Settings.RoomSize = Session.RoomSize;
                Settings.Save();
            }
        }

        /// <summary>Host only: takes the room back to its lobby, from a game stopped by a player leaving or from a finished set.</summary>
        public void ReturnRoomToLobby()
        {
            if (Session != null && Session.IsServer && Session.Mode == SessionMode.Online)
            {
                Session.ReturnToLobby();
            }
        }

        /// <summary>Called by the session when it is torn down.</summary>
        public void OnSessionDespawned(NetSession session)
        {
            if (Session == session)
            {
                Session = null;
                View.EndSession();
                FollowMap();
            }
        }

        /// <summary>Offers a new AI instance to the test hook.</summary>
        public void ConfigureAiForTesting(AiBrain brain)
        {
            AiCreated?.Invoke(brain);
        }

        void EndSession(string notice)
        {
            Matchmaker?.Leave();
            _pendingStart = null;
            Launcher.Stop();
            Session = null;
            View.EndSession();

            // The map goes with the game (story 118), in this frame: the menu that comes up has no city behind it.
            FollowMap();
            SetState(AppState.Menu, notice);
        }

        void OnLocalConnectionLost(string reason)
        {
            if (State == AppState.Menu)
            {
                return;
            }

            string notice;
            if (reason == NetProtocol.RejectSameDevice)
            {
                // Story 090: this machine is already in that match (another copy of the game on it).
                notice = Strings.NoticeSameDevice;
            }
            else if (Gathering)
            {
                notice = Strings.NoticeOnlineFailed;
            }
            else if (State == AppState.Connecting)
            {
                notice = reason == NetProtocol.RejectFull ? Strings.NoticeRoomFull
                    : reason == NetProtocol.RejectVersion ? Strings.NoticeVersionMismatch
                    : reason == NetProtocol.RejectMap ? Strings.NoticeMapMismatch
                    : Strings.NoticeJoinFailed;
            }
            else
            {
                notice = Strings.NoticeHostLeft;
            }

            EndSession(notice);
        }

        void OnRemoteConnected(ulong clientId)
        {
            // The room gave the seat when it let the player in; the screens follow the room.
            Session?.OnRemoteJoined(clientId);
        }

        void OnRemoteDisconnected(ulong clientId)
        {
            // The room has already freed the seat, or stopped its game (see SessionLauncher).
            FollowSessionStage();
        }

        void SetState(AppState state, string notice)
        {
            State = state;
            Notice = notice;
            UpdateInputSuspension();
            Changed?.Invoke();
        }
    }
}
