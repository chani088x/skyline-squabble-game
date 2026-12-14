using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// How the game sits on a PC's screen. A phone has one way only and is not asked. There were three, a
    /// borderless window between these two; full screen became that borderless window (2026-11-30), so the
    /// two were the same and the user had the borderless one taken out. A saved 1 or 2 (borderless, the old
    /// full screen) both read as full screen.
    /// </summary>
    public enum ScreenMode
    {
        /// <summary>A window with a frame, which can be moved and resized.</summary>
        Windowed = 0,

        /// <summary>A window without a frame that covers the whole desktop (never exclusive full screen).</summary>
        Fullscreen = 1
    }

    /// <summary>Per-machine preferences, kept between runs.</summary>
    public sealed class GameSettings
    {
#if AUTOTEST
        const string Prefix = "autotest.";
#else
        const string Prefix = "";
#endif
        const string NameKey = Prefix + "playerName";
        const string SensitivityKey = Prefix + "mouseSensitivity";
        const string InvertKey = Prefix + "invertLook";
        const string AimShoulderKey = Prefix + "aimShoulderRight";
        const string MasterKey = Prefix + "masterVolume";
        const string MusicKey = Prefix + "musicVolume";
        const string BindingsKey = Prefix + "bindings";
        const string ScreenModeKey = Prefix + "screenMode";

        // What "full screen" was saved under before there were three modes. Read once, to carry the choice over.
        const string OldFullscreenKey = Prefix + "fullscreen";
        const string QualityKey = Prefix + "quality";
        const string VerticalSyncKey = Prefix + "verticalSync";
        const string BatterySaverKey = Prefix + "batterySaver";
        const string PerformanceKey = Prefix + "showPerformance";
        const string DifficultyKey = Prefix + "difficulty";
        const string SoloPlayersKey = Prefix + "soloPlayers";
        const string RoomSizeKey = Prefix + "roomSize";
        const string MenuModeKey = Prefix + "menuMode";
        const string ItemRuleKey = Prefix + "itemRule";
        const string LookKey = Prefix + "look";
        const string WinsKey = Prefix + "wins";
        const string LossesKey = Prefix + "losses";
        const string DrawsKey = Prefix + "draws";
        const string ZoomKey = Prefix + "cameraZoom";
        const string LanguageKey = Prefix + "language";
        const string LargeTextKey = Prefix + "largeText";
        const string ColorAssistKey = Prefix + "colorAssist";
        const string ReduceMotionKey = Prefix + "reduceMotion";
        const string TouchLayoutKey = Prefix + "touchLayout";
        const string RecordSealKey = Prefix + "recordSeal";
        const string ExperienceKey = Prefix + "experience";
        const string ExperienceSealKey = Prefix + "experienceSeal";
        const string TutorialSeenKey = Prefix + "tutorialSeen";
        const string MapChoiceKey = Prefix + "mapChoice";

        public const float MinSensitivity = 0.03f;
        public const float MaxSensitivity = 0.4f;
        public const float DefaultSensitivity = 0.14f;

        public string PlayerName = string.Empty;
        public float MouseSensitivity = DefaultSensitivity;
        public bool InvertLook;

        /// <summary>The water gun's view comes in over the right shoulder instead of the left (story 124).</summary>
        public bool AimShoulderRight;

        public float MasterVolume = 1f;
        public float MusicVolume = 1f;
        public string Bindings = string.Empty;

        /// <summary>Where the player has put the parts of the on-screen controller, as TouchLayout saves it; empty for the game's own places.</summary>
        public string TouchLayout = string.Empty;

        /// <summary>Window, borderless window or full screen. There is no size to choose: a window is resized by its edge.</summary>
        public ScreenMode ScreenMode = ScreenMode.Windowed;

        /// <summary>How many screen modes there are to step through.</summary>
        public const int ScreenModeCount = 2;

        /// <summary>The frame sizes a window is given when the game leaves a full-screen mode, smallest first.</summary>
        static readonly Vector2Int[] WindowSizes =
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080),
            new Vector2Int(2560, 1440)
        };

        /// <summary>
        /// The size for a window on a desktop of the given size: the largest of the usual sizes that
        /// still leaves the desktop showing round it, and the smallest of them on a desktop too small
        /// for any.
        /// </summary>
        public static Vector2Int WindowSizeFor(int desktopWidth, int desktopHeight)
        {
            Vector2Int best = WindowSizes[0];
            foreach (Vector2Int size in WindowSizes)
            {
                if (size.x < desktopWidth && size.y < desktopHeight)
                {
                    best = size;
                }
            }

            return best;
        }

        /// <summary>
        /// The quality a new player starts on: high on a PC, low on a phone, whose speed is not known
        /// until the game has run on it. The player can raise it in the settings.
        /// </summary>
        public static int DefaultQuality => Application.isMobilePlatform ? 0 : 2;

        /// <summary>Graphics quality, 0 (low) to 2 (high).</summary>
        public int Quality = DefaultQuality;
        public bool VerticalSync;

        /// <summary>On a phone: draw 30 frames a second instead of 60, for a cooler phone and a longer battery.</summary>
        public bool BatterySaver;
        public bool ShowPerformance;

        /// <summary>Chase camera distance multiplier; 1 is the default distance.</summary>
        public float CameraZoom = 1f;

        public GameLanguage Language = GameLanguage.Korean;

        /// <summary>Marks the two players in orange and blue, which stay apart for the common kinds of colour blindness.</summary>
        public bool ColorAssist;

        /// <summary>Signs change state at once instead of leaning, settling and draining.</summary>
        public bool ReduceMotion;

        /// <summary>
        /// The saved language, or for a first run the system's: Korean on a Korean system, English
        /// anywhere else. Automated runs always start in Korean so their text checks are stable.
        /// </summary>
        public static GameLanguage LoadLanguage()
        {
#if AUTOTEST
            GameLanguage fallback = GameLanguage.Korean;
#else
            GameLanguage fallback = DefaultLanguage(Application.systemLanguage);
#endif
            int saved = PlayerPrefs.GetInt(LanguageKey, (int)fallback);
            return saved == (int)GameLanguage.English ? GameLanguage.English : GameLanguage.Korean;
        }

        /// <summary>The language a first run starts in: Korean on a Korean system, English on any other.</summary>
        public static GameLanguage DefaultLanguage(SystemLanguage system)
        {
            return system == SystemLanguage.Korean ? GameLanguage.Korean : GameLanguage.English;
        }

        /// <summary>Single-player opponent strength: 0 easy, 1 normal, 2 hard.</summary>
        public int Difficulty = 1;

        /// <summary>How many play a game against the AI, the player included: 2 to 4 (2026-11-28 improvements, phase 4).</summary>
        public int SoloPlayers = 2;

        /// <summary>How many seats a room opened here has: 2 to 4.</summary>
        public int RoomSize = 4;

        /// <summary>
        /// The mode the home screen's play button starts (story 049), as its place on the mode cards:
        /// 0 to 2 a battle of 2 to 4 players on the local network, 3 alone against the AI, 4 training, 5 a random
        /// match of four online (story 088).
        /// </summary>
        public int MenuMode = DefaultMenuMode;

        /// <summary>Alone against the AI: the one mode that needs nobody else.</summary>
        public const int DefaultMenuMode = 3;

        /// <summary>How many modes there are to choose from.</summary>
        public const int MenuModeCount = 6;

        /// <summary>Items and special buildings in a game against the AI (phase 5).</summary>
        public bool ItemRule;

        /// <summary>The chosen colour (see PlayerColors), hat, victory dance and monster.</summary>
        public int LookTint;
        public int LookHat;
        public int LookDance;
        public int LookCharacter;

        /// <summary>The look as one number, as it is sent and stored.</summary>
        public int PackedLook => SkylineSquabble.Networking.NetProtocol.PackLook(LookTint, LookHat, LookDance, LookCharacter);

        /// <summary>Lifetime record across all finished matches.</summary>
        public int Wins;
        public int Losses;
        public int Draws;

        /// <summary>All the experience earned (story 051, <see cref="SkylineSquabble.Gameplay.PlayerExperience"/>).</summary>
        public int Experience;

        /// <summary>True once the first-run tutorial has been played through or skipped (story 079).</summary>
        public bool TutorialSeen;

        /// <summary>The map chosen for solo games and rooms this player opens: a map's index, or <see cref="SkylineSquabble.Gameplay.MapChoice.Random"/> (story 080).</summary>
        public int MapChoice;

        /// <summary>No record goes above this, so a count read from disk cannot overflow when it is added to.</summary>
        public const int MaxRecord = 999999;

        const int MaxBindingsLength = 2048;
        const int MaxTouchLayoutLength = 256;
        const float SmallestZoom = 0.2f;
        const float LargestZoom = 3f;

        /// <summary>
        /// Brings every value into a range the game can use (SEC-014). Preferences are kept where
        /// anyone can edit them; a volume of 50 or a difficulty of 99 must not get any further.
        /// </summary>
        public void Sanitize()
        {
            PlayerName = SkylineSquabble.Networking.NetProtocol.SanitizeName(PlayerName);
            MouseSensitivity = InRange(MouseSensitivity, MinSensitivity, MaxSensitivity, DefaultSensitivity);
            MasterVolume = InRange(MasterVolume, 0f, 1f, 1f);
            MusicVolume = InRange(MusicVolume, 0f, 1f, 1f);
            CameraZoom = InRange(CameraZoom, SmallestZoom, LargestZoom, 1f);
            Bindings = Bindings == null || Bindings.Length > MaxBindingsLength ? string.Empty : Bindings;
            TouchLayout = TouchLayout == null || TouchLayout.Length > MaxTouchLayoutLength ? string.Empty : TouchLayout;
            ScreenMode = (ScreenMode)Mathf.Clamp((int)ScreenMode, 0, ScreenModeCount - 1);
            Quality = Mathf.Clamp(Quality, 0, SkylineSquabble.Presentation.GraphicsQuality.LevelCount - 1);
            Difficulty = Mathf.Clamp(Difficulty, 0, SkylineSquabble.Gameplay.GameConfig.DifficultyCount - 1);
            SoloPlayers = Mathf.Clamp(SoloPlayers, 2, SkylineSquabble.Networking.NetProtocol.MaxPlayers);
            RoomSize = Mathf.Clamp(RoomSize, 2, SkylineSquabble.Networking.NetProtocol.MaxPlayers);
            MenuMode = MenuMode >= 0 && MenuMode < MenuModeCount ? MenuMode : DefaultMenuMode;
            LookTint = Mathf.Clamp(LookTint, 0, SkylineSquabble.Networking.NetProtocol.LookTintCount - 1);
            LookHat = Mathf.Clamp(LookHat, 0, SkylineSquabble.Networking.NetProtocol.LookHatCount - 1);
            LookDance = Mathf.Clamp(LookDance, 0, SkylineSquabble.Networking.NetProtocol.LookDanceCount - 1);
            LookCharacter = Mathf.Clamp(LookCharacter, 0, SkylineSquabble.Networking.NetProtocol.LookCharacterCount - 1);
            Wins = Mathf.Clamp(Wins, 0, MaxRecord);
            Losses = Mathf.Clamp(Losses, 0, MaxRecord);
            Draws = Mathf.Clamp(Draws, 0, MaxRecord);
            Experience = SkylineSquabble.Gameplay.PlayerExperience.Clamp(Experience);
        }

        static float InRange(float value, float minimum, float maximum, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, minimum, maximum);
        }

        /// <summary>Reads saved preferences, using defaults for anything not saved yet.</summary>
        public static GameSettings Load()
        {
            var settings = new GameSettings
            {
                PlayerName = PlayerPrefs.GetString(NameKey, string.Empty),
                MouseSensitivity = PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity),
                InvertLook = PlayerPrefs.GetInt(InvertKey, 0) != 0,
                AimShoulderRight = PlayerPrefs.GetInt(AimShoulderKey, 0) != 0,
                MasterVolume = PlayerPrefs.GetFloat(MasterKey, 1f),
                MusicVolume = PlayerPrefs.GetFloat(MusicKey, 1f),
                Bindings = PlayerPrefs.GetString(BindingsKey, string.Empty),
                ScreenMode = (ScreenMode)Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, PlayerPrefs.GetInt(OldFullscreenKey, 0) != 0 ? (int)ScreenMode.Fullscreen : (int)ScreenMode.Windowed), 0, ScreenModeCount - 1),
                Quality = PlayerPrefs.GetInt(QualityKey, DefaultQuality),
                VerticalSync = PlayerPrefs.GetInt(VerticalSyncKey, 0) != 0,
                BatterySaver = PlayerPrefs.GetInt(BatterySaverKey, 0) != 0,
                ShowPerformance = PlayerPrefs.GetInt(PerformanceKey, 0) != 0,
                Difficulty = PlayerPrefs.GetInt(DifficultyKey, 1),
                SoloPlayers = PlayerPrefs.GetInt(SoloPlayersKey, 2),
                RoomSize = PlayerPrefs.GetInt(RoomSizeKey, 4),
                MenuMode = PlayerPrefs.GetInt(MenuModeKey, DefaultMenuMode),
                ItemRule = PlayerPrefs.GetInt(ItemRuleKey, 0) != 0,
                LookTint = PlayerPrefs.GetInt(LookKey, 0) & 0xFF,
                LookHat = (PlayerPrefs.GetInt(LookKey, 0) >> 8) & 0xFF,
                LookDance = (PlayerPrefs.GetInt(LookKey, 0) >> 16) & 0xFF,
                LookCharacter = (PlayerPrefs.GetInt(LookKey, 0) >> 24) & 0xFF,
                Wins = PlayerPrefs.GetInt(WinsKey, 0),
                Losses = PlayerPrefs.GetInt(LossesKey, 0),
                Draws = PlayerPrefs.GetInt(DrawsKey, 0),
                Experience = PlayerPrefs.GetInt(ExperienceKey, 0),
                CameraZoom = PlayerPrefs.GetFloat(ZoomKey, 1f),
                Language = LoadLanguage(),
                ColorAssist = PlayerPrefs.GetInt(ColorAssistKey, 0) != 0,
                ReduceMotion = PlayerPrefs.GetInt(ReduceMotionKey, 0) != 0,
                TouchLayout = PlayerPrefs.GetString(TouchLayoutKey, string.Empty),
                TutorialSeen = PlayerPrefs.GetInt(TutorialSeenKey, 0) != 0,
                MapChoice = Mathf.Clamp(PlayerPrefs.GetInt(MapChoiceKey, 0), SkylineSquabble.Gameplay.MapChoice.Random, 255)
            };

            // The record is sealed like the save file (SEC-001): numbers typed into the registry do
            // not match the seal, and the record starts again. One from before seals existed is kept.
            string seal = PlayerPrefs.GetString(RecordSealKey, string.Empty);
            bool intact = seal == SaveCodec.RecordSeal(InstallSecret.Key, settings.Wins, settings.Losses, settings.Draws);
            if (!intact && (seal.Length > 0 || InstallSecret.RecordWasSealed))
            {
                settings.Wins = 0;
                settings.Losses = 0;
                settings.Draws = 0;
            }

            // Experience has its own seal: there was none before story 051, so anything unsealed is nothing.
            if (PlayerPrefs.GetString(ExperienceSealKey, string.Empty) != SaveCodec.ExperienceSeal(InstallSecret.Key, settings.Experience))
            {
                settings.Experience = 0;
            }

            settings.Sanitize();
            return settings;
        }

#if AUTOTEST
        /// <summary>Forgets the saved test preferences, so each scenario starts from the defaults.</summary>
        public static void ClearForTesting()
        {
            foreach (string key in new[] { NameKey, SensitivityKey, InvertKey, AimShoulderKey, MasterKey, MusicKey, BindingsKey, ScreenModeKey, OldFullscreenKey, QualityKey, VerticalSyncKey, BatterySaverKey, PerformanceKey, DifficultyKey, SoloPlayersKey, RoomSizeKey, MenuModeKey, ItemRuleKey, LookKey, WinsKey, LossesKey, DrawsKey, ZoomKey, LanguageKey, LargeTextKey, ColorAssistKey, ReduceMotionKey, TouchLayoutKey, RecordSealKey, ExperienceKey, ExperienceSealKey, TutorialSeenKey, MapChoiceKey })
            {
                PlayerPrefs.DeleteKey(key);
            }

            InstallSecret.ClearForTesting();

            PlayerPrefs.Save();
        }
#endif

        /// <summary>Writes preferences to disk.</summary>
        public void Save()
        {
            PlayerPrefs.SetString(NameKey, PlayerName ?? string.Empty);
            PlayerPrefs.SetFloat(SensitivityKey, MouseSensitivity);
            PlayerPrefs.SetInt(InvertKey, InvertLook ? 1 : 0);
            PlayerPrefs.SetInt(AimShoulderKey, AimShoulderRight ? 1 : 0);
            PlayerPrefs.SetFloat(MasterKey, MasterVolume);
            PlayerPrefs.SetFloat(MusicKey, MusicVolume);
            PlayerPrefs.SetString(BindingsKey, Bindings ?? string.Empty);
            PlayerPrefs.SetInt(ScreenModeKey, (int)ScreenMode);
            PlayerPrefs.SetInt(QualityKey, Quality);
            PlayerPrefs.SetInt(VerticalSyncKey, VerticalSync ? 1 : 0);
            PlayerPrefs.SetInt(BatterySaverKey, BatterySaver ? 1 : 0);
            PlayerPrefs.SetInt(PerformanceKey, ShowPerformance ? 1 : 0);
            PlayerPrefs.SetInt(DifficultyKey, Difficulty);
            PlayerPrefs.SetInt(SoloPlayersKey, SoloPlayers);
            PlayerPrefs.SetInt(RoomSizeKey, RoomSize);
            PlayerPrefs.SetInt(MenuModeKey, MenuMode);
            PlayerPrefs.SetInt(ItemRuleKey, ItemRule ? 1 : 0);
            PlayerPrefs.SetInt(LookKey, PackedLook);
            PlayerPrefs.SetInt(WinsKey, Wins);
            PlayerPrefs.SetInt(LossesKey, Losses);
            PlayerPrefs.SetInt(DrawsKey, Draws);
            PlayerPrefs.SetFloat(ZoomKey, CameraZoom);
            PlayerPrefs.SetInt(LanguageKey, (int)Language);
            // Large text is no longer an option (2026-11-29): every text is drawn large. The old key is let go.
            PlayerPrefs.DeleteKey(LargeTextKey);
            PlayerPrefs.SetInt(ColorAssistKey, ColorAssist ? 1 : 0);
            PlayerPrefs.SetInt(ReduceMotionKey, ReduceMotion ? 1 : 0);
            PlayerPrefs.SetString(TouchLayoutKey, TouchLayout ?? string.Empty);
            PlayerPrefs.SetInt(TutorialSeenKey, TutorialSeen ? 1 : 0);
            PlayerPrefs.SetInt(MapChoiceKey, MapChoice);
            PlayerPrefs.SetString(RecordSealKey, SaveCodec.RecordSeal(InstallSecret.Key, Wins, Losses, Draws));
            PlayerPrefs.SetInt(ExperienceKey, Experience);
            PlayerPrefs.SetString(ExperienceSealKey, SaveCodec.ExperienceSeal(InstallSecret.Key, Experience));
            InstallSecret.RecordWasSealed = true;
            PlayerPrefs.Save();
        }
    }
}
