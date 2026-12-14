using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Menu, HUD and result screens, built in code so no art assets are needed. Only displays state and
    /// forwards button presses to <see cref="GameFlow"/>.
    /// </summary>
    public sealed partial class GameUI : MonoBehaviour
    {
        const float GoBannerSeconds = 0.8f;
        const float PopupSeconds = 0.8f;
        const int ReferenceWidth = 1920;
        const int ReferenceHeight = 1080;
        const float ChipHoldSeconds = 0.35f;
        const float ChipDrainPerSecond = 0.9f;
        const float LowTimeSeconds = 10f;


        public GameFlow Flow;
        public AudioDirector Audio;

        Font _font;
        Sprite _rounded;
        Image _menuNoticePlate;
        readonly Image[] _statChips = new Image[NetProtocol.MaxPlayers];
        GameObject _signal;
        GameObject _goSign;
        Image _resultSign;
        Image _rematchPlate;
        Image _nextRoundPlate;
        Text _nextRound;
        Image _dashPlate;
        Image _tankShotsPlate;
        Text _tankShotsLabel;
        Text _pouchLabel;

        // The Ferris wheel ticket carried (story 087): a pink chip beside the pouch.
        static readonly Color TicketChip = new Color32(0xF2, 0x6F, 0xB4, 0xFF);
        Image _ticketPlate;
        Text _ticketLabel;

        // What the Ferris wheel under the player can still take (story 122): a bar in the ticket's colour, where the
        // ticket was until the ride used it up.
        static readonly Vector2 WheelGaugeSize = new Vector2(170f, 34f);
        Image _wheelFill;
        GameObject WheelGauge => _wheelFill.transform.parent.parent.gameObject;
        readonly float[] _chipShown = { 1f, 1f, 1f, 1f };
        readonly float[] _chipHold = new float[NetProtocol.MaxPlayers];
        readonly float[] _lastHealth = { 1f, 1f, 1f, 1f };
        Text _difficultyLabel;
        bool _resultRecorded;
        InputField _playerName;
        RectTransform _root;

        GameObject _menu;
        GameObject _connecting;
        GameObject _matching;
        Text _matchingLine;
        GameObject _waiting;
        GameObject _hud;
        GameObject _result;
        GameObject _notice;
        Text _menuNotice;
        Text _timer;

        // The seconds until the sea next rises (story 084): a small blue chip under the clock.
        static readonly Color SeaChip = new Color32(0x3E, 0x8E, 0xE8, 0xFF);
        Image _seaPlate;
        Text _seaLabel;

        // The whole seconds the clock and the sea's chip show: their words are made only when one passes.
        int _timerShown = int.MinValue;
        int _seaShown = int.MinValue;

        // The sea plate (story 103): its height, its narrowest, the room either side of its words, and how wide its
        // words may run before they shrink.
        const float SeaPlateHeight = 58f;
        const float SeaPlateMinWidth = 112f;
        const float SeaPlatePadding = 40f;
        const float SeaLabelBoxWidth = 440f;

        Text _countdown;
        Text _dashLabel;
        Text _resultTitle;
        Text _rematchStatus;
        readonly Text[] _statNames = new Text[NetProtocol.MaxPlayers];
        readonly Text[][] _statValues = { new Text[3], new Text[3], new Text[3], new Text[3] };
        Text _noticeText;
        Image _dashFill;
        Button _rematchButton;

        MatchPhase _lastPhase = MatchPhase.Waiting;
        float _goTimer;
        bool _snapshotFighting;

        sealed class Popup
        {
            public Text Label;
            public Vector3 World;
            public float Age;
        }

        readonly Popup[] _popups = new Popup[8];
        int _nextPopup;

        GameView View => Flow.View;

        void Awake()
        {
            _font = UiFont.Get();
            SignMotion.Reduced = Flow.Settings.ReduceMotion;
            _rounded = FaceSprite();
            _circle = CreateDiscSprite(256, 0f);

            // The sticker kit every plate is dressed in (StickerFace): which colour is which piece.
            StickerSkin.SetPalette(new[]
            {
                (UiPink, "pink"), (StickerCream, "cream"), (UiNavy, "navy"),
                (StickerGoFace, "green"), (StickerStopFace, "red"), (StickerYellowFace, "yellow"),
                (ToggleOff, "grey"),
            });

            // Made before any screen: the result's colour chips, the sliders and the HUD all use it.
            _outlinedDot = CreateOutlinedDotSprite(128);
            BuildEventSystem();
            BuildCanvas();
            BuildMenu();
            BuildTitle();
            BuildConnecting();
            BuildMatching();
            BuildWaiting();
            BuildLobby();
            BuildRooms();
            BuildHud();
            BuildMapIntro();
            BuildResult();
            BuildNotice();
            BuildPopups();
            BuildHitWords();
            BuildHitSigns();
            BuildCombatHud();
            BuildSettings();
            BuildCustomize();
            BuildSoloSetup();
            BuildPerf();
            BuildTraining();
            BuildTouch();
            BuildWatchHud();
            BuildQuitConfirm();
            BuildCutscene();
            BuildAchievements();
            BuildCredits();
            BuildProfile();
            BuildShop();
            BuildBattlePass();
            BuildNavigation();
            MatchLabels("Btn_SettingsIntro", "Btn_SettingsCredits");
            RegisterTexts();
            ApplyTextSize();
            ApplyPlayerColors();
        }

        void BuildPopups()
        {
            for (int i = 0; i < _popups.Length; i++)
            {
                Text label = CreateText(_root, string.Empty, 72, UiWhite, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(240f, 100f), true);
                label.gameObject.SetActive(false);
                _popups[i] = new Popup { Label = label };
            }
        }

        void OnEnable()
        {
            Flow.Changed += RefreshScreens;
            View.EventRaised += OnSimEvent;
            View.LooksChanged += ApplyPlayerColors;
            RefreshScreens();
        }

        void OnDisable()
        {
            Flow.Changed -= RefreshScreens;
            View.EventRaised -= OnSimEvent;
            View.LooksChanged -= ApplyPlayerColors;
            ReleaseTraining();
        }

        void OnSimEvent(SimEvent simEvent)
        {
            if (simEvent.Monster < 0 || simEvent.Monster >= View.Monsters.Length)
            {
                return;
            }

            switch (simEvent.Kind)
            {
                case SimEventKind.MonsterHit:
                {
                    // The blow came from the monster that dealt it, where it is drawn now.
                    bool byAnother = simEvent.Other >= 0 && simEvent.Other < View.Monsters.Length && simEvent.Other != simEvent.Monster;
                    Vector3 dealer = byAnother ? View.Monsters[simEvent.Other].transform.position : Vector3.zero;
                    ShowHurt(in simEvent, (HitKind)simEvent.Size, true, byAnother ? new Vector2(dealer.x, dealer.z) : (Vector2?)null);
                    break;
                }

                // A patrol tank's shell (story 123): the word and the number of any other blow; B is where it landed.
                case SimEventKind.HazardHit:
                    ShowHurt(in simEvent, HitKind.Shell, true, simEvent.B);
                    break;

                // What the sea took (story 123): a number, and no word.
                case SimEventKind.SeaHurt:
                    ShowHurt(in simEvent, HitKind.Shell, false, null);
                    break;
            }
        }

        /// <summary>
        /// A monster was hurt: the number over its head, the comic word when it was a blow, and for this screen's
        /// player the border and the mark of where the blow came from (story 123).
        /// </summary>
        void ShowHurt(in SimEvent simEvent, HitKind kind, bool blow, Vector2? from)
        {
            if (blow)
            {
                ShowHitWord(simEvent.Monster, kind, simEvent.Value, simEvent.Value2);
            }

            if (simEvent.Monster == View.LocalSlot)
            {
                ShowHitTaken(from, blow ? HitSigns.WeightOf(simEvent.Value, simEvent.Value2, Flow.Config.MaxHealth) : 0f);
            }

            Popup popup = _popups[_nextPopup];
            _nextPopup = (_nextPopup + 1) % _popups.Length;
            popup.Age = 0f;
            popup.World = View.Monsters[simEvent.Monster].transform.position + (Vector3.up * (5f * Flow.Config.MonsterScale));

            // A blow's number is rounded up, as ever; what the sea took in a second is a whole number but for the rounding of its steps.
            popup.Label.text = "-" + (blow ? Mathf.CeilToInt(simEvent.Value) : Mathf.Max(1, Mathf.RoundToInt(simEvent.Value)));
            LastPopupText = popup.Label.text;

            // Red for what this screen's player takes, yellow for what it deals, white for others' fights (story 111).
            popup.Label.color = HitNumbers.ColourOf(HitNumbers.ToneOf(in simEvent, View.LocalSlot), Flow.Settings.ColorAssist);
            LastHitNumberColour = popup.Label.color;

            // The harder the hit, the larger the number: a slap is small print, a tower is a headline.
            float weight = Mathf.Clamp01(simEvent.Value / (Flow.Config.MaxHealth * PopupFullWeight));
            float size = Mathf.Lerp(PopupSmallest, PopupLargest, weight);
            popup.Label.rectTransform.localScale = new Vector3(size, size, 1f);
            popup.Label.gameObject.SetActive(true);
        }

        /// <summary>The colour the last damage number came up in (story 111). For tests.</summary>
        public Color LastHitNumberColour { get; private set; }

        /// <summary>What the last damage number said (story 123). For tests.</summary>
        public string LastPopupText { get; private set; } = string.Empty;

        const float PopupFullWeight = 0.4f;
        const float PopupSmallest = 0.7f;
        const float PopupLargest = 1.5f;

        /// <summary>How many damage numbers are on screen. For tests.</summary>
        public int VisiblePopups
        {
            get
            {
                int count = 0;
                foreach (Popup popup in _popups)
                {
                    count += popup.Label.gameObject.activeSelf ? 1 : 0;
                }

                return count;
            }
        }

        void UpdatePopups()
        {
            // The result screen has the view to itself: a number from the last hit would sit on its title.
            bool resultShown = _result.activeSelf || (_trainingDone != null && _trainingDone.activeSelf);
            foreach (Popup popup in _popups)
            {
                if (!popup.Label.gameObject.activeSelf)
                {
                    continue;
                }

                if (resultShown)
                {
                    popup.Label.gameObject.SetActive(false);
                    continue;
                }

                popup.Age += Time.deltaTime;
                float t = popup.Age / PopupSeconds;
                if (t >= 1f)
                {
                    popup.Label.gameObject.SetActive(false);
                    continue;
                }

                Vector3 screen = View.MainCamera.WorldToScreenPoint(popup.World + (Vector3.up * (t * 3.5f)));
                if (screen.z < 0f || screen.x < 120f || screen.x > Screen.width - 120f || screen.y < 60f || screen.y > Screen.height - 60f)
                {
                    popup.Label.gameObject.SetActive(false);
                    continue;
                }

                popup.Label.rectTransform.position = new Vector3(screen.x, screen.y, 0f);
                Color color = popup.Label.color;
                color.a = 1f - (t * t);
                popup.Label.color = color;
            }
        }

        void Update()
        {
            UpdatePopups();
            UpdateHitWords();
            UpdateHitSigns();
            UpdatePerf();
            UpdateTitle();
            UpdateHub();
            UpdateNavigation();
            UpdateAchievementToast();
            UpdateTouchFit();

            if (BackPressed() && !Flow.LocalInput.IsRebinding && !RebindJustEnded)
            {
                HandleEscape();
            }

            // A round is on screen once its map stands (story 118): until then the loading screen is over it.
            bool inSession = Flow.State == AppState.InSession && View.MatchShown;
            if (inSession)
            {
                // The newest state, with a client's own pull as it foresees it (story 117).
                UpdateHud(View.LatestForeseen);
                UpdateTraining();
            }

            UpdateTutorial();

            bool trainingDone = Training != null && Training.IsComplete;
            UpdateCursor(inSession && View.Latest.MatchPhase != MatchPhase.Finished && !SettingsOpen && !trainingDone);
            RefreshScreens();
        }

        void HandleEscape()
        {
            if (TouchLayoutOpen)
            {
                CloseTouchLayout();
            }
            else if (SoloSetupOpen)
            {
                CloseSoloSetup();
            }
            else if (QuitConfirmOpen)
            {
                CloseQuitConfirm();
            }
            else if (AchievementsOpen)
            {
                CloseAchievements();
            }
            else if (ProfileOpen)
            {
                CloseProfile();
            }
            else if (ShopOpen)
            {
                CloseShop();
            }
            else if (BattlePassOpen)
            {
                CloseBattlePass();
            }
            else if (CreditsOpen)
            {
                CloseCredits();
            }
            else if (CustomizeOpen)
            {
                CloseCustomize();
            }
            else if (SettingsOpen)
            {
                CloseSettings();
            }
            else if (ResultDetailsOpen)
            {
                CloseResultDetails();
            }
            else if (Flow.State == AppState.InSession)
            {
                OpenSettings();
            }
            else if (Flow.State != AppState.Menu)
            {
                Flow.ReturnToMenu();
            }
            else if (_menu.activeSelf && StepMenuBack())
            {
                // Back along the menu's pages before anything else.
            }
            else if (_menu.activeSelf)
            {
                // Home's back is the title, as its arrow is (story 049).
                Flow.ShowTitle();
            }
            else if (TouchActive && _title.activeSelf && Time.unscaledTime - _titleShownAt >= TitleGuardSeconds)
            {
                // A phone's Back on the title: there is nothing left to go back to but out. Not the press that
                // skipped the opening: the title is up in that same frame (story 130).
                OpenQuitConfirm();
            }
        }

        void RefreshScreens()
        {
            AppState state = Flow.State;
            bool inSession = state == AppState.InSession && View.MatchShown;
            bool finished = inSession && View.Latest.MatchPhase == MatchPhase.Finished;

            // A window opened from the menu covers its middle only, so the menu's own words would show
            // round its edges; the menu steps aside until the window closes.
            bool windowOpen = SettingsOpen || CustomizeOpen || AchievementsOpen || CreditsOpen || TouchLayoutOpen || SoloSetupOpen || ProfileOpen || ShopOpen || BattlePassOpen;
            // The title stands over the opening's last scene, going round (story 130): it is up once that is. A
            // scene with no opening has the title alone.
            bool titleUp = Flow.TitleShowing && !Flow.CutscenePlaying && !windowOpen && (Flow.TitleSceneOn || Flow.Cutscene == null);
            if (titleUp && !_title.activeSelf)
            {
                _titleShownAt = Time.unscaledTime;
            }

            SetActive(_title, titleUp);
            _titleGroup.blocksRaycasts = !TitleFollowsTheFilm;
            SetActive(_menu, state == AppState.Menu && !Flow.TrainingScene && !Flow.CutscenePlaying && !windowOpen && !Flow.TitleShowing);
            UpdateCutscene();
            SetActive(_connecting, state == AppState.Connecting);
            SetActive(_matching, state == AppState.Matching);
            RefreshMatching();
            SetActive(_waiting, state == AppState.WaitingForOpponent);
            SetActive(_lobby, (state == AppState.Lobby || state == AppState.Room) && !SettingsOpen);
            RefreshLobby();
            SetActive(_rooms, state == AppState.FindingRooms);
            RefreshRooms();

            // Like a finished match, a finished training run shows its result without the HUD under it.
            // The settings window (the pause) is shown over the city alone, as the lobby's is: the
            // HUD's faces, bars and map would otherwise show through it and under its buttons.
            bool trainingDone = Training != null && Training.IsComplete;
            // Nor is it under the map's introduction (story 126): it comes with the countdown.
            bool hudShown = inSession && !finished && !trainingDone && !SettingsOpen && !MapIntroShowing;
            if (hudShown && !_hud.activeSelf)
            {
                ForgetHudFits();
            }

            SetActive(_hud, hudShown);
            UpdateMapIntro();
            SetActive(_result, finished);

            // The window with the ranking and the experience (story 051) is opened from the result, and
            // goes with it.
            _resultDetailsOpen &= finished;
            SetActive(_resultDetails, _resultDetailsOpen);
            SetActive(_notice, state == AppState.OpponentLeft);
            if (_notice.activeSelf)
            {
                RefreshNoticeButtons();
            }

            if (_menuNotice.text != Flow.Notice && Flow.Notice.Length > 0)
            {
                Audio.Play(AudioDirector.Cue.UiError);
            }

            _menuNotice.text = Flow.Notice;
            FitPlate(_menuNoticePlate, _menuNotice, NoticePaddingX, NoticePaddingY, NoticeIconSpace);
            _noticeText.text = Flow.Notice;
        }

        static void SetActive(GameObject target, bool active)
        {
            if (target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        void UpdateHud(in Snapshot snapshot)
        {
            GameConfig config = Flow.Config;
            MonsterSnapshot local = snapshot.Monster(View.LocalSlot);

            UpdateHudRows(in snapshot);

            // Amber while it charges, green the moment it can be used: the colour is the answer.
            float dashReady = config.DashCooldownSeconds > 0f ? 1f - Mathf.Clamp01(local.DashCooldown / config.DashCooldownSeconds) : 1f;
            SetBar(_dashFill, dashReady, false);
            _dashFill.color = dashReady >= 1f ? BrightGreen : BrightYellow;

            MatchPhase phase = snapshot.MatchPhase;
            bool fighting = phase == MatchPhase.Fighting;
            if (Training != null)
            {
                // The training ground has no time limit: the clock counts up.
                float elapsed = Training.ElapsedSeconds;
                int whole = WholeSeconds(elapsed);
                if (whole != _timerShown)
                {
                    _timerShown = whole;
                    _timer.text = FormatTime(elapsed);
                }

                _timer.color = StickerInk;
            }
            else
            {
                float left = fighting ? Mathf.Max(0f, snapshot.PhaseTimer) : config.MatchSeconds;
                int clock = Mathf.CeilToInt(left);
                if (clock != _timerShown)
                {
                    _timerShown = clock;
                    _timer.text = clock.ToString();
                }

                // Like the count on a crossing signal: green while there is time, red at the end.
                _timer.color = left <= LowTimeSeconds ? BrightRed : StickerInk;
            }

            float rise = Training == null && fighting ? SecondsToSeaRise(in snapshot, config) : 0f;
            SetActive(_seaPlate.gameObject, rise > 0f);
            if (rise > 0f)
            {
                int toRise = Mathf.CeilToInt(rise);
                if (toRise != _seaShown)
                {
                    _seaShown = toRise;
                    _seaLabel.text = SeaRiseWords(toRise);

                    // The plate is as wide as its words (story 103), never narrower than the clock's number alone.
                    float words = _seaLabel.preferredWidth * DrawnScale(_seaLabel);
                    _seaPlate.rectTransform.sizeDelta = new Vector2(Mathf.Max(SeaPlateMinWidth, words + SeaPlatePadding), SeaPlateHeight);
                }
            }

            if (phase == MatchPhase.Fighting && _lastPhase == MatchPhase.Countdown)
            {
                _goTimer = GoBannerSeconds;
            }

            _lastPhase = phase;
            _snapshotFighting = fighting;

            // Down in a game of three or four, the controls step aside for the arrows that change who is watched (story 114).
            UpdateWatchHud();
            if (!TouchActive)
            {
                SetActive(_dashPlate.gameObject, !_watching);
                SetActive(_dashLabel.gameObject, !_watching);
                SetActive(_dashFill.transform.parent.parent.gameObject, !_watching);
            }

            UpdateSnackSlot(in local);

            UpdateTouch(in snapshot);
            UpdateCountdown(in snapshot);
            UpdateResult(in snapshot);
            if (phase != MatchPhase.Finished)
            {
                UpdateCombatHud(in snapshot);
            }
        }

        /// <summary>
        /// Moves the white piece that stays behind a health bar for a moment after a hit, so the eye
        /// catches how much was lost before it drains away.
        /// </summary>
        void UpdateHealthBar(int slot, Image fill, Image chip, float amount)
        {
            amount = Mathf.Clamp01(amount);
            bool fromRight = false;
            SetBar(fill, amount, fromRight);
            if (amount < _lastHealth[slot] - 0.0001f)
            {
                _chipHold[slot] = ChipHoldSeconds;
            }

            _lastHealth[slot] = amount;
            if (amount >= _chipShown[slot] || SignMotion.Reduced)
            {
                _chipShown[slot] = amount;
            }
            else if (_chipHold[slot] > 0f)
            {
                _chipHold[slot] -= Time.deltaTime;
            }
            else
            {
                _chipShown[slot] = Mathf.MoveTowards(_chipShown[slot], amount, ChipDrainPerSecond * Time.deltaTime);
            }

            // Only the part beyond the fill shows; drawing the whole piece would put a white edge round the fill.
            chip.enabled = _chipShown[slot] > amount + 0.001f;
            chip.rectTransform.anchorMin = new Vector2(fromRight ? 1f - _chipShown[slot] : amount, 0f);
            chip.rectTransform.anchorMax = new Vector2(fromRight ? 1f - amount : _chipShown[slot], 1f);
        }

        /// <summary>
        /// The start (story 052): the seconds left, large on a cream disc, each new one popping in a
        /// little large and settling; then the disc gives way to the word to go on a green pill.
        /// </summary>
        void UpdateCountdown(in Snapshot snapshot)
        {
            if (snapshot.MatchPhase == MatchPhase.Countdown)
            {
                int left = Mathf.Max(1, Mathf.CeilToInt(snapshot.PhaseTimer));
                SetActive(_signal, true);
                SetActive(_goSign, false);
                if (left != _countdownShown)
                {
                    _countdownShown = left;
                    _countdownAge = 0f;
                    _countdown.text = left.ToString();
                }

                _countdownAge += Time.deltaTime;
                float swell = SignMotion.Reduced ? 1f : 1f + (0.35f * Mathf.Exp(-_countdownAge * 12f));
                _signal.transform.localScale = new Vector3(swell, swell, 1f);
                return;
            }

            _countdownShown = 0;
            SetActive(_signal, false);
            if (_goTimer > 0f)
            {
                _goTimer -= Time.deltaTime;
                SetActive(_goSign, true);

                // The word drops in a little large and settles: the one flourish the HUD allows itself.
                float age = GoBannerSeconds - _goTimer;
                float pop = SignMotion.Reduced ? 1f : 1f + (0.3f * Mathf.Exp(-age * 16f));
                _goSign.transform.localScale = new Vector3(pop, pop, 1f);
                return;
            }

            SetActive(_goSign, false);
        }

        const float CountdownDiscSize = 230f;

        /// <summary>Whether the finished round was won here: the spark beside the title shows only then.</summary>
        bool _resultWon;
        int _countdownShown;
        float _countdownAge;

        // The count to the next round as shown, and the words it was put in.
        int _nextRoundShown;
        string _nextRoundFormat;

        void UpdateResult(in Snapshot snapshot)
        {
            if (snapshot.MatchPhase != MatchPhase.Finished)
            {
                _resultRecorded = false;
                return;
            }

            // The outcome is the title; a win is on the reward's yellow with a spark beside it (story 052),
            // the rest on the UI's navy.
            bool won = snapshot.Winner != MatchRules.Draw && snapshot.Winner == View.LocalSlot;
            string outcome = snapshot.Winner == MatchRules.Draw ? Strings.Draw : won ? Strings.Win : Strings.Lose;
            if (_resultTitle.text != outcome)
            {
                _resultTitle.text = outcome;
                _resultSign.color = won ? CharacterTheme.RingYellow : UiNavy;
                _resultTitle.color = won ? StickerInk : StickerCream;
                FitTitle(_resultTitle);
                RectTransform sign = _resultSign.rectTransform;
                _resultSpark.rectTransform.anchoredPosition = new Vector2((sign.sizeDelta.x * 0.5f) + 34f, sign.anchoredPosition.y + 40f);
            }

            _resultWon = won;
            ShowResultTitle();

            if (!_resultRecorded)
            {
                _resultRecorded = true;
                GameSettings settings = Flow.Settings;

                // An online round against an opponent who never played, or over in moments, is not
                // one for the record (SEC-007).
                if (!Flow.RoundCounted)
                {
                }
                else if (snapshot.Winner == MatchRules.Draw)
                {
                    settings.Draws++;
                }
                else if (snapshot.Winner == View.LocalSlot)
                {
                    settings.Wins++;
                }
                else
                {
                    settings.Losses++;
                }

                RecordExperience(in snapshot, Flow.RoundCounted);
                settings.Save();
            }

            int count = snapshot.MonsterCount;
            int setWinner = MatchRules.SetWinner(Flow.Session.AllWins(), count, Flow.Config.RoundsToWinSet);
            if (ScoreLineChanged(count, setWinner))
            {
                string setText = setWinner == MatchRules.Undecided
                    ? string.Format(Strings.SetRuleFormat, Flow.Config.RoundsToWinSet)
                    : setWinner == View.LocalSlot ? Strings.SetWon : Strings.SetLost;
                _scoreLine = ScoreLine(count) + Strings.SetSeparator + setText;
            }

            RefreshResultTable(in snapshot, count, _scoreLine);
            RefreshExperience();

            // Between rounds of an open set there is nothing to choose: the next round comes by itself (story 039),
            // and the foot holds only its count. "결과 보기" waits for the set's winner (story 053).
            bool nextRound = snapshot.PhaseTimer > 0f;
            SetActive(_rematchButton.gameObject, !nextRound);
            // Put away while its window is open, so it does not show through under the window's ways on.
            SetActive(_resultDetailsButton.gameObject, !nextRound && !_resultDetailsOpen);
            SetActive(_nextRoundPlate.gameObject, nextRound);
            if (nextRound)
            {
                // The host sends the count; it is not shown above the configured wait, whatever arrives.
                int most = Mathf.Max(1, Mathf.CeilToInt(Flow.Config.NextRoundDelaySeconds));
                int next = Mathf.Clamp(Mathf.CeilToInt(snapshot.PhaseTimer), 1, most);
                string format = Strings.NextRoundFormat;
                if (next != _nextRoundShown || format != _nextRoundFormat)
                {
                    _nextRoundShown = next;
                    _nextRoundFormat = format;
                    _nextRound.text = string.Format(format, next);
                }

                _rematchStatus.text = string.Empty;
                FitPlate(_rematchPlate, _rematchStatus, 56f, 14f);
                return;
            }

            int localVote = 1 << View.LocalSlot;
            bool votedLocal = (snapshot.RematchVotes & localVote) != 0;
            _rematchButton.interactable = !votedLocal;
            _rematchStatus.text = RematchLine(in snapshot);
            FitPlate(_rematchPlate, _rematchStatus, 56f, 14f);
        }

        void BuildEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        void BuildCanvas()
        {
            var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _root = canvasObject.GetComponent<RectTransform>();
        }

        const float NoticePaddingX = 56f;
        const float NoticePaddingY = 28f;
        const float NoticeIconSpace = 64f;
        const float ResultSignPaddingX = 150f;
        const float ResultSignPaddingY = 12f;

        /// <summary>
        /// The menu (story 049, "sticker city"): a home screen with the player's monster on its podium,
        /// and a page of mode cards. The title screen comes before it; the settings are on the title.
        /// </summary>
        void BuildMenu()
        {
            // Story 050: the monster on its podium stands on the home stage behind every screen, so a
            // window opened from home leaves it where it was.
            _stageScreen = CreateScreen("HomeStage", Color.clear);
            BuildPodium(_stageScreen.transform);
            _menu = CreateScreen("Menu", Color.clear);
            BuildHomePage();
            BuildModesPage();

            // Something that went wrong is said near the top, on a yellow panel with the round alert mark.
            var noticeAt = new Vector2(0f, -250f);
            var top = new Vector2(0.5f, 1f);
            _menuNoticePlate = CreatePanel(_menu.transform, "MenuNoticePlate", top, noticeAt, new Vector2(600f, 80f), Tone.Attention);
            SetRound(_menuNoticePlate, PillRound(80f));
            CreateAlertMark(_menuNoticePlate.transform, "Alert", new Vector2(0f, 0.5f), new Vector2(46f, 0f), 56f);
            _menuNotice = CreateText(_menu.transform, string.Empty, 34, StickerInk, top, noticeAt, new Vector2(1040f, 60f), false);
            _menuNotice.name = "Menu_Notice";
            FitToBox(_menuNotice, 24);
            ShowMenuPage(MenuPage.Home);
        }

        /// <summary>Which page of the menu shows: home, or the mode cards (story 049).</summary>
        public enum MenuPage
        {
            Home,
            Play
        }

        MenuPage _menuPage = MenuPage.Home;

        /// <summary>Which page of the menu shows now. For tests.</summary>
        public MenuPage CurrentMenuPage => _menuPage;

        /// <summary>Shows one page of the menu. The page stays as it was while a game is played, so the menu comes back to it.</summary>
        void ShowMenuPage(MenuPage page)
        {
            _menuPage = page;
            SetActive(_homePage, page == MenuPage.Home);
            SetActive(_modesPage, page == MenuPage.Play);
            if (page == MenuPage.Play)
            {
                OpenModes();
            }

            RefreshHubTheme();
        }

#if AUTOTEST
        /// <summary>Test builds only: shows a page of the menu at once, for a check that is about something on it.</summary>
        public void ShowMenuPageForTesting(MenuPage page)
        {
            ShowMenuPage(page);
        }
#endif

        /// <summary>One step back along the menu's pages. False at home, where back goes to the title instead.</summary>
        bool StepMenuBack()
        {
            if (_menuPage == MenuPage.Play)
            {
                ShowMenuPage(MenuPage.Home);
                return true;
            }

            return false;
        }

        /// <summary>Where the pad's highlight starts on each page of the menu.</summary>
        string MenuDefaultControl()
        {
            return _menuPage == MenuPage.Play ? "Mode_" + (MenuMode)_modeCentre : "Btn_Play";
        }

        /// <summary>Lets a text shrink to stay inside its box instead of running past it.</summary>
        static void FitToBox(Text text, int smallest)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = smallest;
            text.resizeTextMaxSize = text.fontSize;
        }

        /// <summary>The plate at the end of the "alone" line: how many play, and how well the AI plays.</summary>
        void RefreshDifficulty()
        {
            int level = Flow.Settings.Difficulty;
            _difficultyLabel.text = string.Format(Strings.SoloSetupFormat, Flow.Settings.SoloPlayers, DifficultyName(level));
        }

        void OnPlayerNameChanged(string value)
        {
            Flow.Settings.PlayerName = value;
            Flow.Settings.Save();
        }

        void BuildConnecting()
        {
            _connecting = CreateScreen("Connecting", Scrim);
            Transform card = CreateNoticeCard(_connecting, "ConnectingCard", new Vector2(860f, 360f), out Text line);
            line.text = Strings.Connecting;
            CreateButton(card, "Btn_CancelConnect", Strings.Cancel, Tone.Secondary, new Vector2(0f, -92f), new Vector2(340f, 84f), Flow.ReturnToMenu);
        }

        /// <summary>The random match's search (story 088): one line that says where it stands, and cancel.</summary>
        void BuildMatching()
        {
            _matching = CreateScreen("Matching", Scrim);
            Transform card = CreateNoticeCard(_matching, "MatchingCard", new Vector2(860f, 360f), out _matchingLine);
            _matchingLine.name = "Matching_Line";
            _matchingLine.text = Strings.MatchingSignIn;
            CreateButton(card, "Btn_CancelMatch", Strings.Cancel, Tone.Secondary, new Vector2(0f, -92f), new Vector2(340f, 84f), Flow.ReturnToMenu);
        }

        void RefreshMatching()
        {
            if (!_matching.activeSelf || Flow.Matchmaker == null)
            {
                return;
            }

            OnlineMatchmaker search = Flow.Matchmaker;
            _matchingLine.text = search.Current == OnlineMatchmaker.Phase.Waiting ? MatchingCount(Mathf.Max(1, search.Players), search.Needed)
                : search.Current == OnlineMatchmaker.Phase.Connecting ? Strings.Connecting
                : Strings.MatchingSignIn;
        }

        int _matchingPlayers;
        int _matchingNeeded;
        string _matchingFormat;
        string _matchingCount;

        /// <summary>The search's count of players found, made again only when a number or the words change.</summary>
        string MatchingCount(int players, int needed)
        {
            string format = Strings.MatchingFormat;
            if (players != _matchingPlayers || needed != _matchingNeeded || format != _matchingFormat)
            {
                _matchingPlayers = players;
                _matchingNeeded = needed;
                _matchingFormat = format;
                _matchingCount = string.Format(format, players, needed);
            }

            return _matchingCount;
        }

        void BuildWaiting()
        {
            _waiting = CreateScreen("Waiting", Scrim);
            Transform card = CreateBoard(_waiting, "WaitingCard", new Vector2(1200f, 440f), Strings.WaitingForOpponent, out Text _, dialog: true);

            // The one way in: other players see this room, by its maker's name, in the room list.
            Text nearby = CreateText(card, Strings.WaitingListed, 38, StickerInk, Center, new Vector2(0f, 14f), new Vector2(1120f, 60f), false);
            nearby.name = "Waiting_Nearby";
            CreateButton(card, "Btn_CancelHost", Strings.Cancel, Tone.Secondary, new Vector2(0f, -120f), new Vector2(340f, 84f), Flow.ReturnToMenu);
        }

        void BuildHud()
        {
            _hud = CreateScreen("Hud", Color.clear);

            var topLeft = new Vector2(0f, 1f);
            var topRight = new Vector2(1f, 1f);
            var topMiddle = new Vector2(0.5f, 1f);
            BuildHudRows();

            // The clock: a round cream disc with an ink ring and dark numerals.
            CreateStickerDisc(_hud.transform, "Hud_TimerPlate", topMiddle, new Vector2(0f, -105f), 168f);
            _timer = CreateText(_hud.transform, string.Empty, 81, StickerInk, topMiddle, new Vector2(-1f, -101f), new Vector2(150f, 120f), false);
            FitToBox(_timer, 28);

            // "The sea is coming!" and the seconds (story 103), only while the next rise is shown and the water is still (story 084).
            _seaPlate = CreateStickerPlate(_hud.transform, "Hud_SeaPlate", topMiddle, new Vector2(0f, -224f), new Vector2(SeaPlateMinWidth, SeaPlateHeight), SeaChip, PillRound(SeaPlateHeight));
            _seaLabel = CreateText(_seaPlate.transform, string.Empty, 40, StickerCream, Center, new Vector2(0f, 2f), new Vector2(SeaLabelBoxWidth, 52f), false);
            _seaLabel.name = "Hud_SeaRise";
            _seaPlate.gameObject.SetActive(false);

            // The start (story 052): the seconds counted down large on a cream disc, each one popping in,
            // then the word to go on a green pill. It used to be a traffic light.
            Image dial = CreateStickerDisc(_hud.transform, "Hud_Signal", Center, new Vector2(0f, 230f), CountdownDiscSize);
            _signal = dial.gameObject;
            _countdown = CreateText(dial.transform, string.Empty, 150, StickerInk, Center, new Vector2(0f, 4f), new Vector2(CountdownDiscSize, CountdownDiscSize), false);
            _countdown.name = "Hud_Countdown";
            _signal.SetActive(false);
            Image go = CreateStickerPlate(_hud.transform, "Hud_GoSign", Center, new Vector2(0f, 230f), new Vector2(460f, 150f), StickerGoFace, PillRound(150f));
            _goSign = go.gameObject;
            Text goText = CreateStickerText(go.transform, Strings.Go, 96, Center, new Vector2(0f, 3f), new Vector2(400f, 130f));
            FitToBox(goText, 60);
            _goSign.SetActive(false);

            // One line: the word, and a bar that is amber while it charges and green when it is ready.
            _dashPlate = CreateStickerPlate(_hud.transform, "Hud_DashPlate", new Vector2(0f, 0f), HudBottomRow.DashPlace, HudBottomRow.DashSize, StickerCream, 0.7f);
            _dashLabel = CreateText(_hud.transform, Strings.Dash, 34, StickerInk, new Vector2(0f, 0f), new Vector2(468f, 66f), new Vector2(118f, 56f), false, TextAnchor.MiddleLeft);
            FitToBox(_dashLabel, 24);
            _dashFill = CreateStickerBar(_hud.transform, new Vector2(0f, 0f), new Vector2(612f, 66f), new Vector2(176f, 26f), BrightYellow, "Hud_Dash", out Image _);

            // The shells left in a tank in hand (story 074), beside the dash bar; shown only while one is held.
            _tankShotsPlate = CreateStickerPlate(_hud.transform, "Hud_TankShotsPlate", new Vector2(0f, 0f), HudBottomRow.ShotsPlace, HudBottomRow.ShotsSize, StickerCream, 0.7f);
            _tankShotsLabel = CreateText(_hud.transform, string.Format(Strings.TankShotsFormat, 0), 34, StickerInk, new Vector2(0f, 0f), HudBottomRow.ShotsPlace, new Vector2(180f, 56f), false, TextAnchor.MiddleCenter);
            _tankShotsLabel.name = "Hud_TankShots";
            FitToBox(_tankShotsLabel, 24);
            _tankShotsPlate.gameObject.SetActive(false);
            _tankShotsLabel.gameObject.SetActive(false);

            // The snack in the pouch (story 075), in a slot of its own (story 127).
            BuildSnackSlot();
            // The ticket stands right of the row; on a touch screen, where the controller is there, left of it.
            Vector2 ticketPlace = HudBottomRow.TicketPlaceOf(TouchActive);
            _ticketPlate = CreateStickerPlate(_hud.transform, "Hud_TicketPlate", new Vector2(0f, 0f), ticketPlace, HudBottomRow.TicketSize, TicketChip, PillRound(HudBottomRow.TicketSize.y));
            _ticketLabel = CreateText(_ticketPlate.transform, Strings.WheelTicket, 32, StickerCream, Center, new Vector2(0f, 2f), new Vector2(160f, 56f), false, TextAnchor.MiddleCenter);
            _ticketLabel.name = "Hud_Ticket";
            FitToBox(_ticketLabel, 20);
            _ticketPlate.gameObject.SetActive(false);
            _wheelFill = CreateStickerBar(_hud.transform, new Vector2(0f, 0f), ticketPlace, WheelGaugeSize, TicketChip, "Hud_WheelGauge", out Image _);
            WheelGauge.name = "Hud_WheelGaugeBar";
            WheelGauge.SetActive(false);

            // The first-run tutorial's card, arrow and skip button (story 079), over the HUD.
            BuildTutorial();
        }

        void BuildNotice()
        {
            _notice = CreateScreen("Notice", Scrim);
            Transform card = CreateNoticeCard(_notice, "NoticeCard", new Vector2(1100f, 360f), out _noticeText);
            _noticeMenu = CreateButton(card, "Btn_NoticeMenu", Strings.ToMenu, Tone.Secondary, new Vector2(0f, -92f), new Vector2(340f, 84f), Flow.ReturnToMenu);

            // The host of a room whose game was stopped by a player leaving can take the rest back to the lobby.
            _noticeLobby = CreateButton(card, "Btn_NoticeLobby", Strings.ToLobby, Tone.Primary, new Vector2(190f, -92f), new Vector2(340f, 84f), Flow.ReturnRoomToLobby);
            _noticeLobby.gameObject.SetActive(false);
        }

        Button _noticeMenu;
        Button _noticeLobby;

        /// <summary>The way back to the lobby is offered to the host of an online room only; the menu button moves aside for it.</summary>
        void RefreshNoticeButtons()
        {
            bool host = Flow.Session != null && Flow.Session.IsServer && Flow.Session.Mode == SessionMode.Online;
            SetActive(_noticeLobby.gameObject, host);
            ((RectTransform)_noticeMenu.transform).anchoredPosition = new Vector2(host ? -190f : 0f, -92f);
        }

        GameObject CreateScreen(string name, Color color)
        {
            var screen = new GameObject(name, typeof(RectTransform), typeof(Image));
            screen.transform.SetParent(_root, false);
            var rect = screen.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = screen.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = color.a > 0f;
            return screen;
        }

        Text CreateText(Transform parent, string content, int size, Color color, Vector2 anchor, Vector2 position, Vector2 box, bool outlined, TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(parent, false);
            Place(textObject.GetComponent<RectTransform>(), anchor, position, box);
            var text = textObject.GetComponent<Text>();
            text.font = _font;

            // The sign lettering has one weight; asking for bold would only smear it.
            text.fontStyle = FontStyle.Normal;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;

            // Words are drawn as written. Markup is off unless a label asks for it: several labels
            // show a name another player chose, and "<size=900>" in a name is not a size (SEC-004).
            text.supportRichText = false;
            text.text = content;
            if (outlined)
            {
                // Only for words that float over the city itself, with no plate behind them.
                var outline = textObject.AddComponent<SoftOutline>();
                outline.OutlineColor = StickerInk;
                outline.Thickness = size >= 150 ? 5f : size >= 90 ? 4f : size >= 56 ? 3f : 2f;
            }

            return text;
        }

        Button CreateButton(Transform parent, string name, string label, Tone tone, Vector2 centerOffset, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            return CreateButton(parent, name, label, tone, Center, centerOffset, size, onClick);
        }

        /// <summary>A pill that can be pressed: lettering on a face of the tone's colour, inside the one line.</summary>
        Button CreateButton(Transform parent, string name, string label, Tone tone, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Place(buttonObject.GetComponent<RectTransform>(), anchor, position, size);
            var image = buttonObject.GetComponent<Image>();
            image.sprite = _rounded;
            image.type = Image.Type.Sliced;
            image.color = FaceOf(tone);

            // A pill, as every button is since story 052.
            image.pixelsPerUnitMultiplier = PillRound(size.y);
            AddInkFrame(image);
            AddDrop(image, size.y <= SmallPanelHeight ? 0.6f : 0.9f);
            var button = buttonObject.GetComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.78f, 0.78f, 0.82f, 1f);
            colors.selectedColor = colors.normalColor;

            // A button that cannot be used is greyed: no colour left in it.
            colors.disabledColor = new Color(0.62f, 0.64f, 0.68f, 0.6f);
            colors.fadeDuration = 0.07f;
            button.colors = colors;
            WireButton(button, onClick);
            int labelSize = Mathf.RoundToInt(Mathf.Clamp(size.y * 0.5f, 28f, 46f));
            Text text = CreateText(buttonObject.transform, label, labelSize, InkOf(tone), Center, Vector2.zero, size - new Vector2(28f, 8f), false);
            text.raycastTarget = false;
            if (label.Length > 0)
            {
                ShrinkToFit(text, size.x - 32f, 18);
            }
            else
            {
                FitToBox(text, 18);
            }

            // Pointed at, a button keeps its colour, is marked by a yellow line over its own and leans out
            // to the hand; at rest it stands level (the user, 2026-11-30: "수평으로 똑바로 하고 마우스 올릴
            // 때만 기울게"). One on a board swells a little less, so it stays inside its row.
            var motion = buttonObject.AddComponent<SignMotion>();
            motion.SwapFace = image;
            motion.SwapLegends = new Graphic[] { text };
            motion.SwapFrame = AddHalo(image);
            motion.SetColours(FaceOf(tone), FaceOf(tone), InkOf(tone), InkOf(tone));
            if (_boards.Contains(parent))
            {
                motion.FocusScale = 1.04f;
            }

            return button;
        }

        readonly System.Collections.Generic.HashSet<Transform> _boards = new System.Collections.Generic.HashSet<Transform>();

        /// <summary>Makes a label smaller, once, until its words fit the width given.</summary>
        static void ShrinkToFit(Text text, float width, int smallest)
        {
            while (text.preferredWidth > width && text.fontSize > smallest)
            {
                text.fontSize--;
            }
        }

        /// <summary>Sets the labels of buttons that sit in one row to the size of the smallest, so the row reads as one.</summary>
        void MatchLabels(params string[] buttonNames)
        {
            int smallest = int.MaxValue;
            var labels = new System.Collections.Generic.List<Text>();
            foreach (string buttonName in buttonNames)
            {
                Transform button = FindDeep(_root, buttonName);
                if (button != null)
                {
                    Text label = button.GetComponentInChildren<Text>(true);
                    labels.Add(label);
                    smallest = Mathf.Min(smallest, label.fontSize);
                }
            }

            foreach (Text label in labels)
            {
                label.fontSize = smallest;
                label.resizeTextMaxSize = smallest;
            }
        }

        static Transform FindDeep(Transform root, string objectName)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == objectName)
                {
                    return child;
                }
            }

            return null;
        }

        /// <summary>
        /// The border of a button while it is pointed at: one line in the highlight colour, laid
        /// exactly over the button's own border. It used to be a second ring standing clear of the
        /// button with a dark edge of its own, so a pointed-at button carried three lines round it.
        /// The mouse and the pad mark a button the same way: the pad's ring stays off a button that has this.
        /// </summary>
        static Image AddHalo(Image face)
        {
            var haloObject = new GameObject("Halo", typeof(RectTransform), typeof(Image));
            haloObject.transform.SetParent(face.transform, false);
            Stretch(haloObject.GetComponent<RectTransform>(), 0f, 0f);
            var halo = haloObject.GetComponent<Image>();
            halo.type = Image.Type.Sliced;
            MatchLine(halo, face.pixelsPerUnitMultiplier, FocusLineWidth);
            halo.color = BrightYellow;
            halo.raycastTarget = false;
            halo.enabled = false;
            return halo;
        }

        /// <summary>What every button does besides its own job: it clicks, and it ticks when the pointer comes onto it.</summary>
        void WireButton(Button button, UnityEngine.Events.UnityAction onClick)
        {
            button.onClick.AddListener(() => Audio.Play(AudioDirector.Cue.Click));
            button.onClick.AddListener(onClick);
            var hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            hover.callback.AddListener(_ =>
            {
                if (button.interactable)
                {
                    Audio.Play(AudioDirector.Cue.UiHover, 0.5f);
                }
            });
            button.gameObject.AddComponent<EventTrigger>().triggers.Add(hover);
        }

        InputField CreateInputField(Transform parent, string objectName, string placeholderText, string initial, int characterLimit, Vector2 centerOffset, Vector2 size)
        {
            return CreateInputField(parent, objectName, placeholderText, initial, characterLimit, Center, centerOffset, size);
        }

        /// <summary>A place to type: a cream panel in the one line, navy lettering.</summary>
        InputField CreateInputField(Transform parent, string objectName, string placeholderText, string initial, int characterLimit, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var fieldObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(InputField));
            fieldObject.transform.SetParent(parent, false);
            Place(fieldObject.GetComponent<RectTransform>(), anchor, position, size);
            var image = fieldObject.GetComponent<Image>();
            image.sprite = _rounded;
            image.type = Image.Type.Sliced;
            image.color = StickerCream;
            image.pixelsPerUnitMultiplier = PanelRound(size.y);
            AddInkFrame(image);

            Text content = CreateText(fieldObject.transform, string.Empty, 40, StickerInk, Center, Vector2.zero, size - new Vector2(40f, 16f), false);
            content.horizontalOverflow = HorizontalWrapMode.Wrap;
            content.supportRichText = false;
            Text placeholder = CreateText(fieldObject.transform, placeholderText, 34, StickerMuted, Center, Vector2.zero, size - new Vector2(40f, 16f), false);
            FitToBox(placeholder, 22);

            var field = fieldObject.GetComponent<InputField>();
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            field.caretWidth = 3;
            field.customCaretColor = true;
            field.caretColor = UiNavy;
            field.selectionColor = new Color(UiPink.r, UiPink.g, UiPink.b, 0.45f);
            field.textComponent = content;
            field.placeholder = placeholder;
            field.characterLimit = characterLimit;
            field.text = initial;
            return field;
        }

        Image CreateFill(Transform area, string objectName, Color color)
        {
            var fillObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(area, false);
            RectTransform fillRect = fillObject.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fill = fillObject.GetComponent<Image>();
            fill.sprite = _rounded;
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 2.5f;
            fill.color = color;
            fill.raycastTarget = false;
            return fill;
        }

        static void SetBar(Image fill, float amount, bool fromRight)
        {
            amount = Mathf.Clamp01(amount);
            fill.enabled = amount > 0f;
            fill.rectTransform.anchorMin = new Vector2(fromRight ? 1f - amount : 0f, 0f);
            fill.rectTransform.anchorMax = new Vector2(fromRight ? 1f : amount, 1f);
        }

        Image CreatePlate(Transform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            var plateObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            plateObject.transform.SetParent(parent, false);
            Place(plateObject.GetComponent<RectTransform>(), anchor, position, size);
            var plate = plateObject.GetComponent<Image>();
            plate.sprite = _rounded;
            plate.type = Image.Type.Sliced;
            plate.color = color;
            plate.raycastTarget = false;
            return plate;
        }

        /// <summary>
        /// Keeps a backing plate just behind a text, sized to the words as they are drawn, and hides it
        /// when the text is empty. Words set to one side of their box are followed to that side.
        /// leadSpace is room kept clear before the words, for a picture on the plate.
        /// </summary>
        static void FitPlate(Image plate, Text text, float paddingX, float paddingY, float leadSpace = 0f)
        {
            bool visible = text.text.Length > 0;
            SetActive(plate.gameObject, visible);
            if (!visible)
            {
                return;
            }

            // Measured at its built size, the plate came out shorter than its words and the notice's alert mark
            // covered the first letter (story 090).
            Rect box = text.rectTransform.rect;
            float width = DrawnWidth(text);
            float middle = box.center.x;
            switch (text.alignment)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.MiddleLeft:
                case TextAnchor.LowerLeft:
                    middle = box.xMin + (width * 0.5f);
                    break;
                case TextAnchor.UpperRight:
                case TextAnchor.MiddleRight:
                case TextAnchor.LowerRight:
                    middle = box.xMax - (width * 0.5f);
                    break;
            }

            plate.rectTransform.position = text.rectTransform.TransformPoint(new Vector3(middle - (leadSpace * 0.5f), box.center.y, 0f));
            plate.rectTransform.sizeDelta = new Vector2(width + paddingX + leadSpace, Mathf.Min(text.preferredHeight * DrawnScale(text), box.height) + paddingY);
        }

        /// <summary>
        /// How much larger than its size <paramref name="text"/> may be drawn: a text that fits itself is drawn up to
        /// its ceiling, and large text (always on since 2026-11-29) raises the ceiling past the size it was built at.
        /// </summary>
        static float DrawnScale(Text text)
        {
            return text.resizeTextForBestFit && text.fontSize > 0 ? (float)text.resizeTextMaxSize / text.fontSize : 1f;
        }

        /// <summary>
        /// How wide <paramref name="text"/>'s words are drawn, for whatever is placed after them: measured at the
        /// size it is drawn (<see cref="DrawnScale"/>), not the size it was built at; words too long for their box
        /// shrink to the box.
        /// </summary>
        static float DrawnWidth(Text text)
        {
            return Mathf.Min(text.preferredWidth * DrawnScale(text), text.rectTransform.rect.width);
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
