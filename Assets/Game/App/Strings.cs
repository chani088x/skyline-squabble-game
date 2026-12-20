namespace SkylineSquabble.App
{
    /// <summary>The languages the game can be shown in.</summary>
    public enum GameLanguage
    {
        Korean = 0,
        English = 1
    }

    /// <summary>
    /// Every player-facing string, in both languages. Screens read these when they are built, so a
    /// change of language takes effect when the scene is loaded again.
    /// </summary>
    public static class Strings
    {
        static GameLanguage? _language;

        /// <summary>The language in use. Read from the saved preferences the first time it is needed.</summary>
        public static GameLanguage Language
        {
            get
            {
                _language ??= GameSettings.LoadLanguage();
                return _language.Value;
            }

            set => _language = value;
        }

        /// <summary>Picks the text for the language in use; an empty English text falls back to Korean.</summary>
        public static string Pick(string korean, string english)
        {
            return Language == GameLanguage.English && !string.IsNullOrEmpty(english) ? english : korean;
        }

        static string L(string korean, string english)
        {
            return Language == GameLanguage.English ? english : korean;
        }

        static string[] L(string[] korean, string[] english)
        {
            return Language == GameLanguage.English ? english : korean;
        }

        /// <summary>The game's name. It is the same in every language.</summary>
        public const string Title = "SKYLINE SQUABBLE";
        public static string PlaySingle => L("혼자 하기", "Single Player");

        // The menu's pages (2026-11-28 improvements, phase 2): one way to play, then how.
        public static string Play => L("플레이", "Play");
        public static string PlayTogether => L("같이 하기", "Play Together");
        public static string Back => L("뒤로", "Back");

        // The sticker-city menus (story 049).
        public static string DeveloperName => "team2";
        public static string ModeSelect => L("모드 선택", "Modes");
        public static string ModeVersusFormat => L("{0}인 대전", "{0}-Player Battle");
        public static string BattlePass => L("배틀 패스", "Battle Pass");
        public static string ComingSoon => L("준비 중", "Soon");
        public static string OnlineRoomsLine => L("온라인 방", "Online rooms");

        // A random match of four online (story 088).
        public static string ModeOnline => L("온라인 대전", "Online Battle");
        public static string RandomFour => L("무작위 4인", "Random 4");
        public static string MatchingFormat => L("상대 찾는 중 {0}/{1}", "Finding players {0}/{1}");
        public static string MatchingSignIn => L("온라인 접속 중...", "Going online...");
        public static string NoticeOnlineFailed => L("온라인에 접속하지 못했어요.", "Could not go online.");
        public static string Select => L("선택", "Select");
        public static string TrainingStageFormat => L("{0}단계", "Step {0}");

        // The home with the monster in the middle, the profile, the shop and the battle pass (story 050).
        public static string Shop => L("상점", "Shop");
        public static string Profile => L("프로필", "Profile");
        public static string ProfileLineFormat => L("프로필 · {0}승 {1}패", "Profile · {0}W {1}L");
        public static string ModeWord => L("모드", "Mode");
        public static string Change => L("바꾸기", "Change");
        public static string RecordTitle => L("전적", "Record");
        public static string RecordWins => L("승", "Wins");
        public static string RecordLosses => L("패", "Losses");
        public static string RecordDraws => L("무", "Draws");
        public static string RecordRate => L("승률", "Win rate");
        public static string ProfileLookFormat => L("{0} · {1} · {2} 춤", "{0} · {1} · {2} dance");
        public static string ProfileTraining => L("훈련장", "Training");
        public static string ProfileTrainingDone => L("수료", "Finished");
        public static string ProfileTrainingNotYet => L("아직", "Not yet");
        public static string ProfileBestFormat => L("가장 빠른 기록 {0}", "Best time {0}");
        public static string ProfileNameCountFormat => "{0}/{1}";
        public static string PodiumWord => L("단상", "Podium");
        public static string SeasonFormat => L("시즌 {0}", "Season {0}");
        public static string LevelFormat => L("레벨 {0}", "Level {0}");
        public static string PassEmote => L("감정 표현", "Emote");
        public static string PassNameTag => L("이름표", "Name tag");

        // The result's window with the ranking and the experience (story 051).
        public static string ResultDetails => L("결과 보기", "Results");
        public static string ResultDetailsTitle => L("결과", "Results");
        public static string ExperienceWord => L("경험치", "XP");
        public static string ExperienceEarnedFormat => "+{0}";
        public static string ExperiencePlayingFormat => L("참가 +{0}", "Played +{0}");
        public static string ExperienceWinFormat => L("승리 +{0}", "Win +{0}");
        public static string ExperienceHitsFormat => L("명중 {0}번 +{1}", "{0} hits +{1}");
        public static string ExperienceSlapsFormat => L("따귀 {0}번 +{1}", "{0} slaps +{1}");
        public static string ExperienceNotCounted => L("기록에 들어가지 않는 판", "Not on the record");
        public static string LevelUp => L("레벨 업!", "Level up!");
        public static string ExperienceProgressFormat => "{0} / {1}";
        public static string EmoteWave => L("손 흔들기", "Wave");
        public static string EmoteHeart => L("하트", "Heart");
        public static string EmoteSparkle => L("반짝", "Sparkle");
        public static string EmoteHop => L("폴짝", "Hop");
        public static string[] EmoteNames => new[] { EmoteWave, EmoteHeart, EmoteSparkle, EmoteHop };

        // A room's lobby and a game against the AI of three or four (phase 4).
        public static string LobbyTitle => L("대기실", "Lobby");
        public static string LobbyPlayers => L("인원", "Players");
        public static string LobbyPlayersFormat => L("{0}인", "{0} players");
        public static string LobbyRule => L("규칙", "Rules");
        public static string RuleStandard => L("기본", "Standard");
        public static string RuleItems => L("아이템전", "Items");
        public static string LobbyLeave => L("나가기", "Leave");
        public static string Ready => L("준비", "Ready");
        public static string Unready => L("준비 취소", "Not Ready");
        public static string LobbyReadyTag => L("준비", "Ready");
        public static string LobbyEmptySeat => L("빈 자리", "Open seat");
        public static string LobbyHostTag => L(" (방장)", " (host)");
        public static string LobbyHostTagShort => L("방장", "Host");
        public static string LobbyYouTagShort => L("나", "You");
        public static string ToLobby => L("대기실로", "To Lobby");
        public static string SoloDifficulty => L("난이도", "AI");
        public static string SoloSetupFormat => L("{0}인 · {1}", "{0}P · {1}");
        public const string ScoreSeparator = "  ·  ";
        public static string DifficultyFormat => L("난이도 {0}", "AI: {0}");
        public static string DifficultyEasy => L("쉬움", "Easy");
        public static string DifficultyNormal => L("보통", "Normal");
        public static string DifficultyHard => L("어려움", "Hard");
        public static string Customize => L("꾸미기", "Dress Up");
        public static string CustomizeTitle => L("괴수 꾸미기", "Dress Up Your Monster");
        public static string LookTint => L("색", "Colour");
        public static string LookHat => L("모자", "Hat");
        public static string LookDance => L("승리 춤", "Dance");

        // The colours a player can play in (PlayerColors): the two monsters' own, then the two added.
        static readonly string[] TintNamesKorean = { "핑크", "초록", "노랑", "파랑" };
        static readonly string[] TintNamesEnglish = { "Pink", "Green", "Yellow", "Blue" };
        public static string[] TintNames => L(TintNamesKorean, TintNamesEnglish);

        public static string LookCharacter => L("괴수", "Monster");

        // The monsters a player can play, by their own names (story 047: working names given when the last two
        // were modelled). The screens read these every frame, so the lists are made once.
        static readonly string[] CharacterNamesKorean = { "뭉치", "토돌", "졸음이", "수염이" };
        static readonly string[] CharacterNamesEnglish = { "Mungchi", "Todol", "Joreumi", "Suyeomi" };

        /// <summary>The monsters a player can play, by their own names.</summary>
        public static string[] CharacterNames => L(CharacterNamesKorean, CharacterNamesEnglish);

        static readonly string[] HatNamesKorean = { "없음", "왕관", "중절모", "리본", "고깔" };
        static readonly string[] HatNamesEnglish = { "None", "Crown", "Fedora", "Ribbon", "Party Hat" };
        public static string[] HatNames => L(HatNamesKorean, HatNamesEnglish);

        static readonly string[] DanceNamesKorean = { "폴짝", "빙글", "흔들" };
        static readonly string[] DanceNamesEnglish = { "Hop", "Spin", "Sway" };
        public static string[] DanceNames => L(DanceNamesKorean, DanceNamesEnglish);

        public const string SessionScoreFormat = "{0}  {1} : {2}  {3}";
        public static string PlayHost => L("방 만들기", "Host a Room");
        public static string PlayFind => L("방 찾기", "Find Rooms");
        public static string RoomsTitle => L("온라인 방", "Online Rooms");
        public static string RoomsSearching => L("열린 방을 찾는 중", "Looking for open rooms");
        public static string RoomsNone => L("열린 방이 없어요", "No open rooms");
        public static string RoomsMoreFormat => L("외 {0}개", "and {0} more");
        public static string QuitGame => L("게임 종료", "Quit Game");
        public static string QuitConfirm => L("종료할까요?", "Quit?");
        public static string CreditsTitle => L("만든 사람들", "Credits");
        public static string CreditsMadeBy => L("만든 곳", "Made by");
        public static string CreditsSound => L("효과음", "Sound effects");
        public static string CreditsMusic => L("음악", "Music");
        public static string CreditsEngine => L("엔진", "Engine");
        public static string CreditsFont => L("글꼴", "Font");
        public const string CreditsFontValue = "Do Hyeon, Woowahan Brothers, OFL";
        public static string CreditsNotice => L("자세한 고지는 게임 폴더의 THIRD-PARTY-NOTICES 파일에 있습니다", "Full notices are in the THIRD-PARTY-NOTICES file in the game folder");
        public const string CreditsSoundValue = "Kenney (kenney.nl), CC0";
        public const string CreditsMusicValue = "Juhani Junkala, 5 Chiptunes (Action), CC0";
        public const string CreditsEngineValue = "Unity 6";
        public static string CreditsModel => L("헬기 모델", "Helicopter model");
        public const string CreditsModelValue = "Low Poly Helicopter, antonmoek, CC BY 4.0";
        public const string VersionFormat = "v{0}";

        public static string WatchIntro => L("오프닝 보기", "Watch Intro");
        public static string SkipHintFormat => L("건너뛰기  [{0}]", "Skip  [{0}]");
        public static string Skip => L("건너뛰기", "Skip");

        /// <summary>The map's introduction (story 126): the Ferris wheel's name, and the one line under it.</summary>
        public static string WheelName => L("관람차", "Ferris Wheel");
        public static string WheelIntroLine => L("탑승권을 주워서 탄다", "Pick up a ticket to ride");
        public static string Loading => L("불러오는 중", "Loading");

        static readonly string[] LoadingTipsKorean =
        {
            "큰 건물일수록 뽑는 데 오래 걸리지만 훨씬 아파요.",
            "점프 키를 길게 누르면 더 높이 뜁니다. 공중에서 한 번 더 뛸 수도 있어요.",
            "높이 떠 있으면 건물이 떨어진 자리의 폭발을 피할 수 있어요.",
            "방위대 탱크는 밟으면 날아갑니다."
        };

        static readonly string[] LoadingTipsEnglish =
        {
            "Bigger buildings take longer to pull up, but they hurt a lot more.",
            "Hold jump to go higher. You can jump once more in the air.",
            "High in the air, you are clear of the blast where a building lands.",
            "Step on a defence tank and it goes flying."
        };

        public static string[] LoadingTips => L(LoadingTipsKorean, LoadingTipsEnglish);

        public static string Training => L("훈련장", "Training");
        public static string TrainingContinueFormat => L("훈련 이어하기 ({0}단계)", "Continue Training (Step {0})");
        public static string TrainingNew => L("처음부터", "Start Over");
        public static string TrainingDoneTag => L("훈련장 (완료)", "Training (Done)");
        public static string DummyName => L("허수아비", "Dummy");
        public static string QuestStageFormat => L("훈련 {0}/{1}", "Training {0}/{1}");
        public const string QuestObjectiveFormat = "{0}  {1}/{2}";
        public static string QuestCompleteToastFormat => L("완료: {0}", "Done: {0}");
        public static string CheckpointSaved => L("체크포인트 저장됨", "Checkpoint saved");
        public static string ReturnedToCheckpoint => L("체크포인트로 돌아왔어요", "Back at the checkpoint");
        public static string TrainingComplete => L("훈련 완료!", "Training Complete!");
        public static string TrainingTimeFormat => L("걸린 시간 {0}     최고 기록 {1}", "Time {0}     Best {1}");
        public static string TrainingAgain => L("다시 훈련", "Train Again");
        public static string TrainingHintKeysFormat => L("[{0}] 간식 먹기    [{1}] 체크포인트로", "[{0}] Eat snack    [{1}] To checkpoint");

        static readonly string[] ItemNamesKorean = { "열쇠", "간식", "트로피" };
        static readonly string[] ItemNamesEnglish = { "Key", "Snack", "Trophy" };
        public static string[] ItemNames => L(ItemNamesKorean, ItemNamesEnglish);

        public const string ItemCountFormat = "×{0}";
        public static string ItemPickedFormat => L("{0} 획득!", "Got the {0}!");
        public static string DoorUnlocked => L("잠긴 문이 열렸어요", "The locked gate is open");
        public static string DoorOpened => L("문이 열렸어요", "The gate is open");
        public static string SaveUnreadable => L("저장 파일을 읽지 못해 새로 시작했어요.", "The save file could not be read, so progress starts fresh.");

        public static string Connecting => L("접속하는 중...", "Connecting...");
        public static string WaitingForOpponent => L("상대를 기다리는 중", "Waiting for an opponent");
        public static string WaitingListed => L("방 목록에 표시 중", "Shown in the room list");
        public static string Cancel => L("취소", "Cancel");

        public static string MonsterName0 => CharacterNames[0];
        public static string MonsterName1 => CharacterNames[1];
        public static string MonsterName2 => CharacterNames[2];
        public static string MonsterName3 => CharacterNames[3];
        public static string YouTag => L(" (나)", " (you)");
        public static string Go => L("시작!", "GO!");
        public static string Dash => L("대시", "Dash");
        public static string MouseLeft => L("좌클릭", "LMB");
        public static string MouseRight => L("우클릭", "RMB");
        public static string MouseMiddle => L("휠 클릭", "MMB");

        // Gamepad controls are named the same in both languages.
        public const string PadAction = "RT";
        public const string PadJump = "A";
        public const string PadDash = "X";
        public const string PadCancel = "B";

        /// <summary>The slap's own button on the pad (story 097).</summary>
        public const string PadSlap = "RB";
        public const string PadUseItem = "D-Pad ←";
        public const string PadRespawn = "View";
        public const string PadStart = "Start";
        public static string PadMove => L("왼쪽 스틱", "Left Stick");

        // The words on the on-screen controller's buttons. The largest says what a press would do now.
        public static string TouchGrab => L("뽑기", "Grab");
        public static string TouchSlap => L("따귀", "Slap");
        public static string TouchThrow => L("던지기", "Throw");

        /// <summary>The action button while a defence tank is in hand (story 074).</summary>
        public static string TouchShoot => L("쏘기", "Shoot");

        /// <summary>The first-run tutorial (story 079): a step's short name.</summary>
        public static string TutorialStepName(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Move: return L("이동", "Move");
                case TutorialStep.Look: return L("시점", "Look");
                case TutorialStep.Jump: return L("점프", "Jump");
                case TutorialStep.Dash: return L("대시", "Dash");
                case TutorialStep.Pull: return L("뽑기", "Pull up");
                case TutorialStep.Throw: return L("던지기", "Throw");
                case TutorialStep.Slap: return L("따귀", "Slap");
                case TutorialStep.Health: return L("체력", "Health");
                case TutorialStep.PickUp: return L("줍기", "Pick up");
                case TutorialStep.Weapon: return L("무기", "Weapon");
                case TutorialStep.Snack: return L("간식", "Snack");
                default: return L("버리기", "Drop");
            }
        }

        public static string Tutorial => L("튜토리얼", "Tutorial");
        public static string TutorialSkip => L("건너뛰기", "Skip");
        public static string TutorialDone => L("끝!", "Done!");
        public static string TutorialMouse => L("마우스", "Mouse");
        public static string TutorialDrag => L("화면 끌기", "Drag");
        public static string TutorialLeftStick => L("왼쪽 스틱", "Left stick");
        public static string TutorialRightStick => L("오른쪽 스틱", "Right stick");
        public static string TutorialStickZone => L("스틱", "Stick");
        public static string TutorialProgressFormat => "{0} / {1}";

        /// <summary>The action button with the toy hammer in hand (story 076).</summary>
        public static string TouchSwing => L("휘두르기", "Swing");

        /// <summary>The action button beside the Ferris wheel with a ticket in the pouch (story 089): it gets on.</summary>
        public static string TouchBoard => L("타기", "Ride");

        /// <summary>Swings left in the toy hammer in hand.</summary>
        public static string HammerUsesFormat => L("뿅망치 {0}", "Hammer {0}");

        /// <summary>Shots left in the water gun in hand.</summary>
        public static string WaterShotsFormat => L("물대포 {0}", "Water {0}");

        /// <summary>The shells left in a tank in hand, on the HUD.</summary>
        public static string TankShotsFormat => L("포탄 {0}", "Shells {0}");

        /// <summary>The Ferris wheel ticket carried (story 087), on the HUD.</summary>
        public static string WheelTicket => L("탑승권", "Ticket");

        /// <summary>
        /// The comic word where a monster is hit (story 095), by what hit it. It is English on every screen, the way
        /// comic sound words are drawn (2026-12-04, "'퍽' 이란 효과음은 boom으로 바꿔라"): any other blow says
        /// "BOOM!" too.
        /// </summary>
        public static string HitWord(Gameplay.HitKind kind)
        {
            switch (kind)
            {
                case Gameplay.HitKind.Slap: return "SLAP!";
                case Gameplay.HitKind.Hammer: return "BONK!";
                case Gameplay.HitKind.Water: return "SPLASH!";
                case Gameplay.HitKind.Shell: return "BANG!";
                case Gameplay.HitKind.Wheel: return "THUD!";
                default: return "BOOM!";
            }
        }

        /// <summary>Rage (story 086), on the HUD by the raging monster's bar.</summary>
        public static string Rage => L("광폭화", "Rage");
        public static string TouchDrop => L("놓기", "Drop");
        public static string TouchSnack => L("간식", "Snack");
        public static string TouchRespawn => L("복귀", "Reset");
        public const string TouchPause = "II";

        // Moving the controller's parts about (story 036).
        public static string SettingTouchButtons => L("화면 버튼", "On-screen Buttons");
        public static string SettingTouchPlaces => L("버튼 위치", "Button Places");
        public static string TouchLayoutMove => L("옮기기", "Move");
        public static string TouchLayoutReset => L("기본값", "Defaults");
        public static string TouchLayoutDone => L("완료", "Done");

        public static string PlayerNamePlaceholder => L("이름", "Name");
        public static string OpenSettings => L("설정", "Settings");
        public static string SettingsTitle => L("설정", "Settings");
        public static string SettingColorAssist => L("색각 보정", "Colour Assist");
        public static string SettingReduceMotion => L("움직임 줄이기", "Reduce Motion");
        public static string SettingLanguage => L("언어", "Language");
        public static string LanguageName => L("한국어", "English");
        public static string SettingsPausedTitle => L("일시정지", "Paused");
        public static string SettingGeneral => L("일반", "General");
        public static string SettingKeys => L("키 설정", "Keys");
        public static string SettingTabDisplay => L("화면·소리", "Display & Sound");
        public static string LanguageKorean => "한국어";
        public static string LanguageEnglish => "English";
        public static string SettingSensitivity => L("마우스 감도", "Sensitivity");
        public static string SettingMasterVolume => L("전체 음량", "Master Volume");
        public static string SettingMusicVolume => L("음악 음량", "Music Volume");
        public static string SettingInvert => L("상하 반전", "Invert Look");
        public static string SettingAimShoulder => L("물총 어깨", "Aim Shoulder");
        public static string ShoulderLeft => L("왼쪽", "Left");
        public static string ShoulderRight => L("오른쪽", "Right");
        public static string SettingScreenMode => L("화면 모드", "Screen Mode");
        public static string ScreenWindowed => L("창 모드", "Windowed");
        public static string ScreenFullscreen => L("전체 화면", "Full Screen");
        public static string SettingQuality => L("그래픽 품질", "Graphics Quality");
        public static string QualityLow => L("하", "Low");
        public static string QualityMedium => L("중", "Medium");
        public static string QualityHigh => L("상", "High");
        public static string SettingVerticalSync => L("수직 동기", "V-Sync");
        public static string SettingBatterySaver => L("절전 30fps", "Battery Saver 30 fps");
        public static string SettingPerformance => L("성능 표시", "Show Stats");
        public static string PerfFormat => L("FPS {0}   {1}ms   드로 콜 {2}   삼각형 {3}k   메모리 {4}MB", "FPS {0}   {1}ms   draw calls {2}   tris {3}k   memory {4}MB");
        public static string SettingOn => L("켜짐", "On");
        public static string SettingOff => L("꺼짐", "Off");
        public static string SettingResetKeys => L("키 기본값", "Default Keys");
        public static string SettingLeaveMatch => L("메뉴로 나가기", "Leave to Menu");
        public static string SettingClose => L("닫기", "Close");
        public static string SettingPressKeyFormat => L("{0}\n새 키를 누르세요 (Esc 취소)", "{0}\nPress a new key (Esc to cancel)");
        public static string KeyForward => L("앞으로", "Forward");
        public static string KeyBack => L("뒤로", "Back");
        public static string KeyLeft => L("왼쪽", "Left");
        public static string KeyRight => L("오른쪽", "Right");
        public static string KeyAction => L("뽑기/던지기", "Grab / Throw");

        /// <summary>The slap's own key (story 097).</summary>
        public static string KeySlap => L("따귀", "Slap");
        public static string KeyDash => L("대시", "Dash");
        public static string KeyCancelGrab => L("놓기", "Drop");
        public static string KeyJump => L("점프", "Jump");

        /// <summary>Eat the snack in the pouch (story 075).</summary>
        public static string KeyEat => L("먹기", "Eat");

        /// <summary>What the snack in the pouch heals, in the HUD's snack slot. Its picture says it is a snack (story 127).</summary>
        public const string PouchSnackFormat = "+{0}";

        /// <summary>A control's name as the HUD writes it beside what the control does.</summary>
        public const string KeyCapFormat = "[{0}]";

        /// <summary>Before the sea rises, with the seconds left (story 103).</summary>
        public static string SeaRisingFormat => L("바다가 온다! {0}", "SEA RISING! {0}");

        public static string Win => L("승리!", "YOU WIN!");
        public static string Lose => L("패배...", "You lose...");
        public static string Draw => L("무승부", "Draw");
        public static string AchievementsTitle => L("도전 과제", "Achievements");
        public static string AchievementDone => L("달성", "Done");
        public static string AchievementLocked => L("미달성", "Not yet");
        public static string AchievementCountFormat => L("{0}/{1} 달성", "{0}/{1} unlocked");
        public const string AchievementProgressFormat = "{0}/{1}";
        public static string Rematch => L("다시 하기", "Rematch");

        /// <summary>The count to the next round of an open set, on the result screen (story 039).</summary>
        public static string NextRoundFormat => L("다음 판  {0}", "Next round  {0}");
        public static string SetRuleFormat => L("{0}판 선승", "First to {0}");
        public static string SetWon => L("세트 승리!", "Set won!");
        public static string SetLost => L("세트 패배", "Set lost");
        public const string SetSeparator = "      ";
        public static string StatThrows => L("던지기 명중", "Throws Landed");
        public static string StatSlaps => L("따귀 명중", "Slaps Landed");
        public static string StatDamage => L("준 피해", "Damage Dealt");
        public static string StatHitsHeader => L("명중", "Hits");
        public static string StatSlapsHeader => L("따귀", "Slaps");
        public static string StatDamageHeader => L("피해", "Damage");
        public static string ResultYouTag => L("나", "You");
        public const string StatFractionFormat = "{0}/{1}";
        public static string ToMenu => L("메뉴로", "Menu");
        public static string MainMenu => L("메인 메뉴", "Main menu");
        public static string RematchWaiting => L("상대의 선택을 기다리는 중...", "Waiting for your opponent...");
        public static string RematchOpponentReady => L("상대가 다시 하고 싶어 해요!", "Your opponent wants a rematch!");

        public static string NoticeStartFailed => L("게임을 시작하지 못했어요. 다시 시도해 주세요.", "The game could not start. Please try again.");
        public static string NoticeHostFailed => L("방을 만들지 못했어요.", "The room could not be opened.");
        public static string NoticeJoinFailed => L("접속하지 못했어요. 방이 닫혔을 수 있어요.", "Could not connect. The room may have closed.");
        public static string NoticeFindFailed => L("방 목록을 불러오지 못했어요.", "Could not load the room list.");
        public static string NoticeRoomGone => L("방이 닫혔거나 가득 찼어요.", "The room has closed or filled up.");
        public static string NoticeSameDevice => L("이미 이 기기로 들어와 있어요.", "This device is already in the match.");
        public static string NoticeRoomFull => L("방이 가득 찼거나 이미 게임 중이에요.", "The room is full or already playing.");
        /// <summary>Maps (story 080): the setting's label, the random choice, a map's name, and the notice for a room on another map.</summary>
        public static string MapLabel => L("맵", "Map");
        public static string MapRandom => L("무작위", "Random");

        public static string MapName(SkylineSquabble.Gameplay.MapDefinition map)
        {
            return map != null ? L(map.NameKo, map.NameEn) : L("도시", "City");
        }

        public static string MapChoiceName(SkylineSquabble.Gameplay.GameConfig config, int choice)
        {
            if (choice == SkylineSquabble.Gameplay.MapChoice.Random)
            {
                return MapRandom;
            }

            var maps = config.Maps;
            return MapName(maps != null && choice >= 0 && choice < maps.Length ? maps[choice] : null);
        }

        public static string NoticeMapMismatch => L("방의 맵을 불러오지 못했어요.", "The room's map could not be loaded.");

        public static string NoticeVersionMismatch => L("상대와 게임 버전이 달라요.", "Your game version differs from the host's.");
        public static string NoticeHostLeft => L("방이 닫혔어요.", "The room was closed.");
        public static string NoticeOpponentLeft => L("상대가 나갔어요.", "Your opponent left.");
        public static string NoticePlayerLeftFormat => L("{0} 님이 나갔어요.", "{0} left.");
    }
}
