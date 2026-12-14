using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Moves the settings window from tab to tab with the pad's shoulder buttons or Page Up and Page
    /// Down (story 050). It lives on the settings screen and only acts while that screen is the one
    /// on top and no key is being asked for.
    /// </summary>
    internal sealed class SettingsTabKeys : MonoBehaviour
    {
        /// <summary>True while the window may take the keys.</summary>
        internal System.Func<bool> Allowed;

        /// <summary>Called with -1 for the tab before, +1 for the one after.</summary>
        internal System.Action<int> Step;

        void Update()
        {
            if (Allowed == null || Step == null || !Allowed())
            {
                return;
            }

            int step = 0;
            Gamepad pad = Gamepad.current;
            if (pad != null)
            {
                step += pad.rightShoulder.wasPressedThisFrame ? 1 : 0;
                step -= pad.leftShoulder.wasPressedThisFrame ? 1 : 0;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                step += keyboard.pageDownKey.wasPressedThisFrame ? 1 : 0;
                step -= keyboard.pageUpKey.wasPressedThisFrame ? 1 : 0;
            }

            if (step != 0)
            {
                Step(step > 0 ? 1 : -1);
            }
        }
    }

    /// <summary>
    /// The settings window, drawn as draft 1 draws it (story 050): a ribbon, one cream plate with a row
    /// of tab chips on top and one setting to a row under them, and under the plate the opening, the
    /// credits and the way out. The tabs are General, Display and sound, and Keys (the on-screen
    /// buttons on a phone).
    /// </summary>
    public sealed partial class GameUI
    {
        const float SettingsBoardWidth = WindowWidth;
        const float SettingsBoardHeight = 800f;

        /// <summary>The plate's inner left edge, where every row's name starts.</summary>
        const float NameLeft = -608f;
        const float NameWidth = 330f;
        const float ControlLeft = -278f;
        const float RowFirst = 128f;
        const float RowStep = 96f;
        const int RowNameSize = 45;
        const int ChipLabelSize = 39;
        const float ChipHeight = 62f;
        const float TabY = 222f;
        const float TabWidth = 260f;
        const float TabGap = 18f;
        const float SliderWidth = 480f;
        const float SliderHeight = 60f;
        const float TrackHeight = 34f;
        const float ChoiceGap = 14f;
        const float FooterY = -482f;
        const float FooterStep = 322f;
        const float KeyColumnGap = 648f;
        const float KeyNameWidth = 300f;
        const float KeyChipWidth = 250f;
        const int KeyRowsPerColumn = 6;
        const int SettingsTabCount = 3;
        static readonly Vector2 ToggleSize = new Vector2(116f, 60f);
        static readonly Vector2 FooterChipSize = new Vector2(300f, 76f);

        static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

        // Built when asked for, not once: the labels depend on the language in use.
        static (RebindSlot Slot, string Label)[] KeyRows => new[]
        {
            (RebindSlot.Forward, Strings.KeyForward),
            (RebindSlot.Back, Strings.KeyBack),
            (RebindSlot.Left, Strings.KeyLeft),
            (RebindSlot.Right, Strings.KeyRight),
            (RebindSlot.Action, Strings.KeyAction),
            (RebindSlot.Slap, Strings.KeySlap),
            (RebindSlot.Jump, Strings.KeyJump),
            (RebindSlot.Dash, Strings.KeyDash),
            (RebindSlot.CancelGrab, Strings.KeyCancelGrab),
            (RebindSlot.Eat, Strings.KeyEat)
        };

        /// <summary>One choice among a few values, shown as a set of chips with the chosen one inked.</summary>
        sealed class ChoiceGroup
        {
            /// <summary>The chips, in the order of the values.</summary>
            public Button[] Chips;

            /// <summary>Which value is chosen now, read from the settings.</summary>
            public System.Func<int> Current;
        }

        readonly Text[] _keyLabels = new Text[LocalPlayerInput.SlotCount];
        readonly Button[] _keyButtons = new Button[LocalPlayerInput.SlotCount];
        Button _resetKeys;

        /// <summary>
        /// True while a match or the training ground is being played: the keys cannot be changed in
        /// the middle of a round, only from the menu.
        /// </summary>
        public bool KeysLocked => Flow.Session != null || Flow.State != AppState.Menu;
        readonly List<(Slider Slider, Text Value)> _sliderValues = new List<(Slider Slider, Text Value)>();
        readonly Dictionary<string, Image> _toggleFaces = new Dictionary<string, Image>();
        readonly Dictionary<string, string> _toggleTexts = new Dictionary<string, string>();
        readonly Dictionary<string, ChoiceGroup> _choices = new Dictionary<string, ChoiceGroup>();
        readonly Dictionary<string, int> _settingTabOf = new Dictionary<string, int>();
        readonly GameObject[] _settingsPages = new GameObject[SettingsTabCount];
        readonly Button[] _settingsTabChips = new Button[SettingsTabCount];
        int _settingsTab;
        int _buildTab;
        GameObject _settings;
        GameObject _rebindOverlay;
        GameObject _settingsToMenu;
        GameObject _settingsQuit;
        Button _settingsIntro;
        Button _settingsCredits;
        Slider _sensitivity;
        Slider _masterVolume;
        Slider _musicVolume;
        Text _settingsTitle;
        Text _rebindPrompt;
        int _rebindEndedFrame = -10;

        bool SettingsOpen => _settings.activeSelf;

        /// <summary>True on the frames right after a key was assigned, so Esc only cancels the assignment.</summary>
        bool RebindJustEnded => Time.frameCount <= _rebindEndedFrame + 1;

        static float RowY(int row)
        {
            return RowFirst - (row * RowStep);
        }

        void BuildSettings()
        {
            _settings = CreateScreen("Settings", Scrim);
            Transform parent = CreateBoard(_settings, "SettingsPanel", new Vector2(SettingsBoardWidth, SettingsBoardHeight), Strings.SettingsTitle, out _settingsTitle);

            // The tab chips, and one page of rows for each; only the open tab's page is shown.
            string[] tabNames = { Strings.SettingGeneral, Strings.SettingTabDisplay, TouchActive ? Strings.SettingTouchButtons : Strings.SettingKeys };
            for (int i = 0; i < SettingsTabCount; i++)
            {
                int tab = i;
                var page = new GameObject("SettingsTab_" + i, typeof(RectTransform));
                page.transform.SetParent(parent, false);
                Place(page.GetComponent<RectTransform>(), Center, Vector2.zero, new Vector2(SettingsBoardWidth, SettingsBoardHeight));
                _settingsPages[i] = page;
                float x = NameLeft + (TabWidth * 0.5f) + (i * (TabWidth + TabGap));
                _settingsTabChips[i] = CreateChip(parent, "Btn_SettingsTab" + i, tabNames[i], ChipLabelSize, Center, new Vector2(x, TabY), new Vector2(TabWidth, ChipHeight), () => ShowSettingsTab(tab));
            }

            GameSettings settings = Flow.Settings;

            // General: the look, the reading aids and the language.
            _buildTab = 0;
            Transform general = _settingsPages[0].transform;
            _sensitivity = CreateSlider(general, "Slider_Sensitivity", Strings.SettingSensitivity, RowY(0), GameSettings.MinSensitivity, GameSettings.MaxSensitivity, settings.MouseSensitivity, OnSensitivityChanged);
            CreateToggleRow(general, "Btn_InvertLook", Strings.SettingInvert, RowY(1), OnInvertPressed);

            // Which shoulder the water gun's view comes in over (story 124); the left is the one it was made with.
            CreateChoiceRow(general, "Btn_AimShoulder", Strings.SettingAimShoulder, RowY(2), new[] { Strings.ShoulderLeft, Strings.ShoulderRight }, new[] { 180f, 180f }, OnAimShoulderChosen, () => Flow.Settings.AimShoulderRight ? 1 : 0);

            // The text size row is gone (2026-11-29): every text is drawn large (GameUI.Access.cs).
            CreateToggleRow(general, "Btn_ColorAssist", Strings.SettingColorAssist, RowY(3), OnColorAssistPressed);
            CreateToggleRow(general, "Btn_ReduceMotion", Strings.SettingReduceMotion, RowY(4), OnReduceMotionPressed);
            CreateChoiceRow(general, "Btn_SettingsLanguage", Strings.SettingLanguage, RowY(5), new[] { Strings.LanguageKorean, Strings.LanguageEnglish }, new[] { 220f, 220f }, OnLanguageChosen, () => Strings.Language == GameLanguage.English ? 1 : 0);

            // Display and sound.
            _buildTab = 1;
            Transform display = _settingsPages[1].transform;
            int row = 0;
            _masterVolume = CreateSlider(display, "Slider_Master", Strings.SettingMasterVolume, RowY(row++), 0f, 1f, settings.MasterVolume, OnMasterVolumeChanged);
            _musicVolume = CreateSlider(display, "Slider_Music", Strings.SettingMusicVolume, RowY(row++), 0f, 1f, settings.MusicVolume, OnMusicVolumeChanged);

            // A phone has no window to choose a mode for, so that row is simply not there and the rest close up.
            if (!TouchActive)
            {
                CreateChoiceRow(display, "Btn_ScreenMode", Strings.SettingScreenMode, RowY(row++), new[] { Strings.ScreenWindowed, Strings.ScreenFullscreen }, new[] { 200f, 230f }, OnScreenModeChosen, () => (int)Flow.Settings.ScreenMode);
            }

            CreateChoiceRow(display, "Btn_Quality", Strings.SettingQuality, RowY(row++), new[] { Strings.QualityLow, Strings.QualityMedium, Strings.QualityHigh }, new[] { 160f, 200f, 160f }, OnQualityChosen, () => Mathf.Clamp(Flow.Settings.Quality, 0, GraphicsQuality.LevelCount - 1));

            // A phone has no V-Sync to choose; its row is the battery saver there.
            CreateToggleRow(display, "Btn_VSync", TouchActive ? Strings.SettingBatterySaver : Strings.SettingVerticalSync, RowY(row++), OnVerticalSyncPressed);
            CreateToggleRow(display, "Btn_Perf", Strings.SettingPerformance, RowY(row), OnPerformancePressed);

            // Keys; on the on-screen controller there are none to assign, and the page is where its buttons are moved from.
            _buildTab = 2;
            Transform keys = _settingsPages[2].transform;
            if (TouchActive)
            {
                CreateSettingName(keys, Strings.SettingTouchPlaces, RowY(0));
                Own("Btn_TouchLayout");
                CreateChip(keys, "Btn_TouchLayout", Strings.TouchLayoutMove, ChipLabelSize, Center, new Vector2(ControlLeft + 110f, RowY(0)), new Vector2(220f, ChipHeight), OpenTouchLayout);
            }
            else
            {
                // Two columns of six: the ten keys, and the reset at the foot of the second (story 097 added the slap).
                for (int i = 0; i < KeyRows.Length; i++)
                {
                    RebindSlot slot = KeyRows[i].Slot;
                    string label = KeyRows[i].Label;
                    float left = NameLeft + (i < KeyRowsPerColumn ? 0f : KeyColumnGap);
                    float y = RowY(i % KeyRowsPerColumn);
                    // A little narrower than its column, so a long name shrinks before it reaches the key.
                    CreateSettingName(keys, label, y, left, KeyNameWidth - 20f);
                    Own("Btn_Key_" + slot);
                    Button button = CreateChip(keys, "Btn_Key_" + slot, string.Empty, ChipLabelSize, Center, new Vector2(left + KeyNameWidth + (KeyChipWidth * 0.5f), y), new Vector2(KeyChipWidth, ChipHeight), () => BeginRebind(slot, label));
                    _keyLabels[(int)slot] = button.transform.Find("Label").GetComponent<Text>();
                    _keyButtons[(int)slot] = button;
                    FitToBox(_keyLabels[(int)slot], 20);
                }

                Own("Btn_ResetKeys");
                _resetKeys = CreateChip(keys, "Btn_ResetKeys", Strings.SettingResetKeys, ChipLabelSize, Center, new Vector2(NameLeft + KeyColumnGap + KeyNameWidth + (KeyChipWidth * 0.5f), RowY(KeyRowsPerColumn - 1)), new Vector2(KeyChipWidth, ChipHeight), OnResetPressed);
            }

            // Under the plate: the opening, the credits, and the way out, which is out of the match during
            // one and out of the game on the menu.
            _settingsIntro = CreateChip(parent, "Btn_SettingsIntro", Strings.WatchIntro, ChipLabelSize, Center, new Vector2(-FooterStep, FooterY), FooterChipSize, OnSettingsIntroPressed);
            _settingsCredits = CreateChip(parent, "Btn_SettingsCredits", Strings.CreditsTitle, ChipLabelSize, Center, new Vector2(0f, FooterY), FooterChipSize, OpenCreditsFromSettings);
            _settingsToMenu = CreateChip(parent, "Btn_SettingsToMenu", Strings.SettingLeaveMatch, ChipLabelSize, Center, new Vector2(FooterStep, FooterY), FooterChipSize, OnLeaveMatchPressed).gameObject;
            _settingsQuit = CreateChip(parent, "Btn_SettingsQuit", Strings.QuitGame, ChipLabelSize, Center, new Vector2(FooterStep, FooterY), FooterChipSize, Flow.QuitGame).gameObject;

            // Story 049: closing is the back arrow at the screen's top left.
            CreateBackArrow(_settings, "Btn_CloseSettings", CloseSettings);

            var tabKeys = _settings.AddComponent<SettingsTabKeys>();
            tabKeys.Allowed = SettingsTabKeysAllowed;
            tabKeys.Step = StepSettingsTab;
            ShowSettingsTab(0);

            _rebindOverlay = CreateScreen("RebindOverlay", new Color(0f, 0f, 0f, 0.6f));
            _rebindOverlay.transform.SetParent(_settings.transform, false);
            CreateNoticeCard(_rebindOverlay, "RebindCard", new Vector2(900f, 320f), out _rebindPrompt);
            _rebindPrompt.rectTransform.anchoredPosition = new Vector2(0f, -22f);
            _rebindPrompt.rectTransform.sizeDelta = new Vector2(820f, 200f);
            _rebindPrompt.fontSize = 46;
            _rebindPrompt.resizeTextMaxSize = 46;
            _rebindOverlay.SetActive(false);
            _settings.SetActive(false);
        }

        /// <summary>Notes that the control being built lives on the tab being built.</summary>
        void Own(string objectName)
        {
            _settingTabOf[objectName] = _buildTab;
        }

        /// <summary>Shows one tab's rows and inks its chip; the other tabs' rows are hidden.</summary>
        void ShowSettingsTab(int tab)
        {
            _settingsTab = Mathf.Clamp(tab, 0, SettingsTabCount - 1);
            for (int i = 0; i < SettingsTabCount; i++)
            {
                _settingsPages[i].SetActive(i == _settingsTab);
                SetChipOn(_settingsTabChips[i], i == _settingsTab);
            }
        }

        /// <summary>The shoulder buttons: one tab on or back, the highlight (when there is one) going to that tab's chip.</summary>
        void StepSettingsTab(int step)
        {
            int tab = (_settingsTab + step + SettingsTabCount) % SettingsTabCount;
            ShowSettingsTab(tab);
            EventSystem events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null)
            {
                events.SetSelectedGameObject(_settingsTabChips[tab].gameObject);
            }
        }

        /// <summary>The window takes the tab keys only while it is on top and no key is being asked for.</summary>
        bool SettingsTabKeysAllowed()
        {
            var group = _settings.GetComponent<CanvasGroup>();
            return _settings.activeInHierarchy && (group == null || group.interactable) && !_rebindOverlay.activeSelf && !Flow.LocalInput.IsRebinding;
        }

        /// <summary>The name of a row, at the left of the plate in the draft's large lettering.</summary>
        Text CreateSettingName(Transform parent, string content, float y, float left = NameLeft, float width = NameWidth)
        {
            Text name = CreateText(parent, content, RowNameSize, StickerInk, Center, new Vector2(left + (width * 0.5f), y), new Vector2(width, 64f), false, TextAnchor.MiddleLeft);
            FitToBox(name, 28);
            return name;
        }

        /// <summary>
        /// A row with an on/off at the right of the name, drawn in code (story 052): a pill track, navy
        /// when on and pale when off, with a cream knob at its end.
        /// </summary>
        Button CreateToggleRow(Transform parent, string objectName, string label, float y, UnityAction pressed)
        {
            CreateSettingName(parent, label, y);
            Own(objectName);
            Button toggle = CreatePictureButton(parent, objectName, Tone.Secondary, string.Empty, 0, Center, new Vector2(ControlLeft + (ToggleSize.x * 0.5f), y), ToggleSize, pressed, out Image face);
            float knob = ToggleSize.y - 16f;
            Image dot = CreateIcon(toggle.transform, "Knob", _circle, Center, new Vector2(-(ToggleSize.x - ToggleSize.y) * 0.5f, 0f), new Vector2(knob, knob), StickerInk);
            Image knobFace = CreateIcon(dot.transform, "Face", _circle, Center, Vector2.zero, new Vector2(knob - (LineWidth * 2f), knob - (LineWidth * 2f)), StickerCream);
            StickerFace.Dress(dot, "slider-knob", knobFace.gameObject);
            _toggleFaces[objectName] = face;
            _toggleTexts[objectName] = string.Empty;
            return toggle;
        }

        /// <summary>A row with a few values to choose from: a set of chips, the chosen one inked.</summary>
        void CreateChoiceRow(Transform parent, string groupName, string label, float y, string[] labels, float[] widths, UnityAction<int> chosen, System.Func<int> current)
        {
            CreateSettingName(parent, label, y);
            Own(groupName);
            float total = ChoiceGap * (labels.Length - 1);
            foreach (float width in widths)
            {
                total += width;
            }

            // The group has an object of its own, as wide as its chips, so a row can be found and measured by its name.
            var groupObject = new GameObject(groupName, typeof(RectTransform));
            groupObject.transform.SetParent(parent, false);
            Place(groupObject.GetComponent<RectTransform>(), Center, new Vector2(ControlLeft + (total * 0.5f), y), new Vector2(total, ChipHeight));
            var group = new ChoiceGroup { Chips = new Button[labels.Length], Current = current };
            float x = -total * 0.5f;
            for (int i = 0; i < labels.Length; i++)
            {
                int value = i;
                group.Chips[i] = CreateChip(groupObject.transform, groupName + "_" + i, labels[i], ChipLabelSize, Center, new Vector2(x + (widths[i] * 0.5f), 0f), new Vector2(widths[i], ChipHeight), () => chosen(value));
                x += widths[i] + ChoiceGap;
            }

            _choices[groupName] = group;
        }

        /// <summary>Inks the chip of the value chosen now in each set.</summary>
        void ShowChoices()
        {
            foreach (ChoiceGroup group in _choices.Values)
            {
                int chosen = group.Current();
                for (int i = 0; i < group.Chips.Length; i++)
                {
                    SetChipOn(group.Chips[i], i == chosen);
                }
            }
        }

        /// <summary>A plate with an arrow on it instead of a word: one step back or one step on.</summary>
        Button CreateArrowButton(Transform parent, string objectName, Vector2 position, Vector2 size, float clockwiseDegrees, UnityAction pressed)
        {
            Button button = CreateButton(parent, objectName, string.Empty, Tone.Secondary, position, size, pressed);
            Image arrow = CreateArrow(button.transform, Center, Vector2.zero, Mathf.Min(size.x, size.y) * 0.62f, clockwiseDegrees, StickerInk);
            button.GetComponent<SignMotion>().AddLegend(arrow);
            return button;
        }

        /// <summary>Turns a toggle on or off (navy track, knob at the right; or pale, knob at the left) and notes in words which it is, for a check to read.</summary>
        void ShowToggle(string objectName, bool on, string onText, string offText)
        {
            Image face = _toggleFaces[objectName];
            face.color = on ? UiNavy : ToggleOff;
            float reach = (ToggleSize.x - ToggleSize.y) * 0.5f;
            ((RectTransform)face.transform.Find("Knob")).anchoredPosition = new Vector2(on ? reach : -reach, 0f);
            _toggleTexts[objectName] = on ? onText : offText;
        }

        /// <summary>A toggle's track while it is off: pale, so on and off differ by more than where the knob is.</summary>
        static readonly Color ToggleOff = new Color32(0xD9, 0xD6, 0xE4, 0xFF);

        void OpenSettings()
        {
            RefreshSettings();
            _settingsToMenu.SetActive(Flow.State != AppState.Menu);
            _settingsQuit.SetActive(Flow.State == AppState.Menu);

            // In the first-run tutorial (story 079) leaving is skipping it; on a keyboard or a pad this is the way.
            bool tutorial = Flow.Tutorial != null && Flow.Tutorial.Active;
            _settingsToMenu.GetComponentInChildren<Text>().text = tutorial ? Strings.TutorialSkip : Strings.SettingLeaveMatch;
            ShowSettingsTab(0);
            _settings.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
            Flow.SetSettingsOpen(true);
            _settingsTitle.text = Flow.IsPaused ? Strings.SettingsPausedTitle : Strings.SettingsTitle;
            FitTitle(_settingsTitle, BoardTitleWidth);
        }

        void CloseSettings()
        {
            Flow.Settings.Save();
            _settings.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
            Flow.SetSettingsOpen(false);
        }

        void OnLeaveMatchPressed()
        {
            CloseSettings();
            if (Flow.Tutorial != null && Flow.Tutorial.Active)
            {
                Flow.Tutorial.Skip();
                return;
            }

            Flow.ReturnToMenu();
        }

        void RefreshSettings()
        {
            GameSettings settings = Flow.Settings;
            _sensitivity.SetValueWithoutNotify(settings.MouseSensitivity);
            _masterVolume.SetValueWithoutNotify(settings.MasterVolume);
            _musicVolume.SetValueWithoutNotify(settings.MusicVolume);
            UpdateSliderValues();
            ShowToggle("Btn_InvertLook", settings.InvertLook, Strings.SettingOn, Strings.SettingOff);
            ShowToggle("Btn_VSync", TouchActive ? settings.BatterySaver : settings.VerticalSync, Strings.SettingOn, Strings.SettingOff);
            ShowToggle("Btn_Perf", settings.ShowPerformance, Strings.SettingOn, Strings.SettingOff);
            ShowToggle("Btn_ColorAssist", settings.ColorAssist, Strings.SettingOn, Strings.SettingOff);
            ShowToggle("Btn_ReduceMotion", settings.ReduceMotion, Strings.SettingOn, Strings.SettingOff);
            ShowChoices();

            // Changing language loads the menu again, which a match in progress would not survive; the
            // opening and the credits take the screen from the menu, so they wait for it too.
            bool onMenu = Flow.State == AppState.Menu;
            foreach (Button chip in _choices["Btn_SettingsLanguage"].Chips)
            {
                chip.interactable = onMenu;
            }

            _settingsIntro.interactable = onMenu && Flow.Cutscene != null;
            _settingsCredits.interactable = onMenu;
            bool keysOpen = !KeysLocked;
            for (int i = 0; i < KeyRows.Length && !TouchActive; i++)
            {
                _keyLabels[(int)KeyRows[i].Slot].text = Flow.LocalInput.KeyLabel(KeyRows[i].Slot);
                _keyButtons[(int)KeyRows[i].Slot].interactable = keysOpen;
            }

            if (_resetKeys != null)
            {
                _resetKeys.interactable = keysOpen;
            }
        }

        void UpdateSliderValues()
        {
            foreach ((Slider slider, Text value) in _sliderValues)
            {
                value.text = Mathf.RoundToInt(slider.normalizedValue * 100f).ToString();
            }
        }

        void OnSensitivityChanged(float value)
        {
            Flow.Settings.MouseSensitivity = value;
            Flow.ApplySettings();
        }

        void OnMasterVolumeChanged(float value)
        {
            Flow.Settings.MasterVolume = value;
            Flow.ApplySettings();
        }

        void OnMusicVolumeChanged(float value)
        {
            Flow.Settings.MusicVolume = value;
            Flow.ApplySettings();
        }

        void OnInvertPressed()
        {
            Flow.Settings.InvertLook = !Flow.Settings.InvertLook;
            Flow.ApplySettings();
            RefreshSettings();
        }

        /// <summary>A shoulder chip for the water gun's view (story 124): 0 left, 1 right.</summary>
        void OnAimShoulderChosen(int side)
        {
            bool right = side == 1;
            if (Flow.Settings.AimShoulderRight == right)
            {
                return;
            }

            Flow.Settings.AimShoulderRight = right;
            ApplyAndStore();
        }

        /// <summary>A graphics quality chip: 0 low, 1 medium, 2 high.</summary>
        void OnQualityChosen(int level)
        {
            if (Flow.Settings.Quality == level)
            {
                return;
            }

            Flow.Settings.Quality = level;
            ApplyAndStore();
        }

        void OnVerticalSyncPressed()
        {
            if (TouchActive)
            {
                Flow.Settings.BatterySaver = !Flow.Settings.BatterySaver;
            }
            else
            {
                Flow.Settings.VerticalSync = !Flow.Settings.VerticalSync;
            }

            ApplyAndStore();
        }

        void OnPerformancePressed()
        {
            Flow.Settings.ShowPerformance = !Flow.Settings.ShowPerformance;
            ApplyAndStore();
        }

        void OnColorAssistPressed()
        {
            Flow.Settings.ColorAssist = !Flow.Settings.ColorAssist;
            ApplyPlayerColors();
            ApplyAndStore();
        }

        void OnReduceMotionPressed()
        {
            Flow.Settings.ReduceMotion = !Flow.Settings.ReduceMotion;
            SignMotion.Reduced = Flow.Settings.ReduceMotion;
            ApplyAndStore();
        }

        /// <summary>A language chip: 0 Korean, 1 English. The one in use does nothing when pressed.</summary>
        void OnLanguageChosen(int language)
        {
            if ((int)Strings.Language == language)
            {
                return;
            }

            OnSettingsLanguagePressed();
        }

        void OnSettingsLanguagePressed()
        {
            if (Flow.State != AppState.Menu)
            {
                return;
            }

            CloseSettings();
            Flow.ToggleLanguage();
        }

        void OnSettingsIntroPressed()
        {
            if (Flow.State != AppState.Menu || Flow.Cutscene == null)
            {
                return;
            }

            CloseSettings();
            Flow.PlayIntro();
        }

        void ApplyAndStore()
        {
            Flow.ApplySettings();
            Flow.Settings.Save();
            RefreshSettings();
        }

        /// <summary>A way of sitting on the screen: 0 window, 1 full screen.</summary>
        void OnScreenModeChosen(int mode)
        {
            GameSettings settings = Flow.Settings;
            if ((int)settings.ScreenMode == mode)
            {
                return;
            }

            settings.ScreenMode = (ScreenMode)Mathf.Clamp(mode, 0, GameSettings.ScreenModeCount - 1);
            settings.Save();
            Flow.ApplyDisplay();
            RefreshSettings();
        }

        void OnResetPressed()
        {
            if (KeysLocked)
            {
                return;
            }

            Flow.LocalInput.ResetBindings();
            StoreBindings();
        }

        void BeginRebind(RebindSlot slot, string label)
        {
            if (KeysLocked)
            {
                return;
            }

            _rebindPrompt.text = string.Format(Strings.SettingPressKeyFormat, label);
            _rebindOverlay.SetActive(true);
            Flow.LocalInput.StartRebind(slot, OnRebindFinished);
        }

        void OnRebindFinished()
        {
            _rebindEndedFrame = Time.frameCount;
            _rebindOverlay.SetActive(false);
            StoreBindings();
        }

        void StoreBindings()
        {
            Flow.Settings.Bindings = Flow.LocalInput.SaveBindings();
            Flow.Settings.Save();
            RefreshSettings();
        }

        /// <summary>
        /// A slider row: a thick cream track with an ink border, a pink sticker of a fill (story 124) and a
        /// round cream knob, with the number beside it.
        /// </summary>
        Slider CreateSlider(Transform parent, string objectName, string label, float y, float min, float max, float value, UnityAction<float> changed)
        {
            CreateSettingName(parent, label, y);
            Own(objectName);

            var root = new GameObject(objectName, typeof(RectTransform), typeof(Slider));
            root.transform.SetParent(parent, false);
            Place(root.GetComponent<RectTransform>(), Center, new Vector2(ControlLeft + (SliderWidth * 0.5f), y), new Vector2(SliderWidth, SliderHeight));
            float trackInset = (SliderHeight - TrackHeight) * 0.5f;

            var backgroundObject = new GameObject("Background", typeof(RectTransform), typeof(Image));
            backgroundObject.transform.SetParent(root.transform, false);
            Stretch(backgroundObject.GetComponent<RectTransform>(), 0f, trackInset);
            var background = backgroundObject.GetComponent<Image>();
            background.sprite = _rounded;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 0.5f;
            background.color = StickerCream;
            AddInkFrame(background);
            StickerFace.Dress(background, "slider-track");

            // The fill is a sticker like the track and the knob (story 124): a pink pill with the ink line round it
            // and a lighter top, drawn as high as its picture is made for. That is the track's height, so its line
            // lies on the track's.
            float fillInset = (TrackHeight - SliderFill.Height) * 0.5f;
            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(root.transform, false);
            Stretch(fillArea.GetComponent<RectTransform>(), fillInset, trackInset + fillInset);
            var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(fillArea.transform, false);
            var fill = fillObject.GetComponent<Image>();
            fill.sprite = SliderFillSprite();
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = SliderFill.Texture / SliderFill.Height;
            fill.color = UiWhite;
            fill.raycastTarget = false;
            RectTransform fillRect = fillObject.GetComponent<RectTransform>();
            fillRect.sizeDelta = Vector2.zero;

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(root.transform, false);
            Stretch(handleArea.GetComponent<RectTransform>(), SliderHeight * 0.5f, 0f);
            var handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleObject.transform.SetParent(handleArea.transform, false);
            var handle = handleObject.GetComponent<Image>();
            handle.sprite = _outlinedDot;
            handle.color = StickerCream;
            AddDrop(handle, 0.5f);
            StickerFace.Dress(handle, "slider-knob");
            RectTransform handleRect = handleObject.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(SliderHeight, 0f);

            Text valueLabel = CreateText(parent, string.Empty, RowNameSize, StickerInk, Center, new Vector2(ControlLeft + SliderWidth + 30f + 50f, y), new Vector2(100f, 64f), false, TextAnchor.MiddleLeft);

            var slider = root.GetComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(changed);
            slider.onValueChanged.AddListener(_ => UpdateSliderValues());
            _sliderValues.Add((slider, valueLabel));
            return slider;
        }

        static Sprite _sliderFill;

        /// <summary>
        /// The picture of a slider's fill (story 124), worked out by <see cref="SliderFill"/>: the pill's two round
        /// ends in a square, cut in nine so they keep their shape at any length.
        /// </summary>
        static Sprite SliderFillSprite()
        {
            if (_sliderFill == null)
            {
                float half = SliderFill.Texture * 0.5f;
                _sliderFill = Bake(SliderFill.Texture, SliderFill.Texture, 4, half - 1f, point => SliderFill.ColourOf(SliderFill.PartAt(new Vector2((point.x - half) / half, (point.y - half) / half))));
                _sliderFill.name = "SliderFill";
            }

            return _sliderFill;
        }

        static void Stretch(RectTransform rect, float horizontalInset, float verticalInset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontalInset, verticalInset);
            rect.offsetMax = new Vector2(-horizontalInset, -verticalInset);
        }

#if AUTOTEST
        /// <summary>Test builds only: opens the settings tab that holds a control, as a player would by pressing its chip. Nothing happens when the settings are not open or the name is not a setting's.</summary>
        public void ShowSettingsTabOf(string controlName)
        {
            if (_settings != null && _settings.activeSelf && _settingTabOf.TryGetValue(controlName, out int tab) && tab != _settingsTab)
            {
                ShowSettingsTab(tab);
            }
        }

        /// <summary>
        /// Test builds only: the control a press on <paramref name="controlName"/> should land on. A set of
        /// chips (quality, screen mode, text size, language) is named as a whole; pressing it means the
        /// chip of the next value, the way the row used to be one button that stepped on.
        /// </summary>
        public string SettingsPressTarget(string controlName)
        {
            ShowSettingsTabOf(controlName);
            if (_choices.TryGetValue(controlName, out ChoiceGroup group))
            {
                return controlName + "_" + ((group.Current() + 1) % group.Chips.Length);
            }

            return controlName;
        }

        /// <summary>Test builds only: what a setting reads, in words (the chosen chip's label, a toggle's on or off), or null for a control that is not such a row.</summary>
        public string SettingValueText(string controlName)
        {
            if (_choices.TryGetValue(controlName, out ChoiceGroup group))
            {
                return group.Chips[group.Current()].transform.Find("Label").GetComponent<Text>().text;
            }

            return _toggleTexts.TryGetValue(controlName, out string text) ? text : null;
        }

        /// <summary>Test builds only: whether a set of chips can be pressed now (null when the name is not a set).</summary>
        public bool? SettingChoiceInteractable(string controlName)
        {
            return _choices.TryGetValue(controlName, out ChoiceGroup group) ? group.Chips[0].interactable : (bool?)null;
        }
#endif
    }
}
