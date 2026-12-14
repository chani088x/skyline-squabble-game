using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The profile window (story 050, canvas board V2Profile), opened from the home screen's top left:
    /// the player's name (changed here), their monster, their record, and how far the achievements and
    /// the training have got. It only shows what the settings and the save hold.
    /// </summary>
    public sealed partial class GameUI
    {
        GameObject _profile;
        Image _profileStage;
        Image _profileMonster;
        Text _profileLook;
        Text _profileNameCount;
        Text _profileAchievements;
        RectTransform _profileAchievementsFill;
        Text _profileTraining;
        Text _profileBest;
        readonly Text[] _profileRecord = new Text[4];

        const float ProfileBarWidth = 300f;

        bool ProfileOpen => _profile.activeSelf;

        void BuildProfile()
        {
            _profile = CreateScreen("Profile", Scrim);
            Transform card = CreateBoard(_profile, "ProfileCard", new Vector2(WindowWidth, 800f), Strings.Profile, out Text _);

            // Left: the monster on its own colour and what it wears (the button to change it is gone: the
            // user, 2026-11-29; the dress-up shop is on the home screen).
            _profileStage = CreateStickerPlate(card, "Profile_Stage", Center, new Vector2(-385f, 10f), new Vector2(430f, 400f), CharacterTheme.LightOf(0), 0.5f);
            _profileMonster = CreateMonsterFace(_profileStage.transform, "Profile_Monster", 0, 0, Center, new Vector2(0f, 6f), 330f);
            _profileLook = CreateText(card, string.Empty, 30, StickerMuted, Center, new Vector2(-385f, -226f), new Vector2(440f, 44f), false);
            _profileLook.name = "Profile_Look";
            ShrinkToFit(_profileLook, 436f, 20);

            // Right, from the top: the name, the record, the achievements and the training.
            // The name's label stands on the field's line, left of it: above it, it stood under the title (2026-11-29).
            CreateText(card, Strings.PlayerNamePlaceholder, 34, StickerInk, Center, new Vector2(-95f, 186f), new Vector2(120f, 50f), false, TextAnchor.MiddleLeft);
            _playerName = CreateInputField(card, "Field_PlayerName", Strings.PlayerNamePlaceholder, Flow.Settings.PlayerName, NetProtocol.MaxNameLength, Center, new Vector2(230f, 186f), new Vector2(480f, 92f));
            _playerName.onValueChanged.AddListener(OnProfileNameChanged);
            Image nameFace = _playerName.GetComponent<Image>();
            nameFace.color = StickerCream;
            SetRound(nameFace, 0.45f);
            AddInkFrame(nameFace);
            _profileNameCount = CreateText(card, string.Empty, 30, StickerMuted, Center, new Vector2(530f, 186f), new Vector2(100f, 50f), false);
            _profileNameCount.name = "Profile_NameCount";

            Image record = CreatePlate(card, "Profile_Record", Center, new Vector2(230f, 20f), new Vector2(720f, 190f), StickerTint);
            record.pixelsPerUnitMultiplier = 0.6f;
            CreateText(record.transform, Strings.RecordTitle, 30, StickerInk, Center, new Vector2(-270f, 62f), new Vector2(160f, 44f), false, TextAnchor.MiddleLeft);
            string[] names = { Strings.RecordWins, Strings.RecordLosses, Strings.RecordDraws, Strings.RecordRate };
            for (int i = 0; i < names.Length; i++)
            {
                float x = -258f + (i * 172f);
                _profileRecord[i] = CreateText(record.transform, "0", 64, StickerInk, Center, new Vector2(x, -4f), new Vector2(170f, 76f), false);
                _profileRecord[i].name = "Record_" + i;
                Text label = CreateText(record.transform, names[i], 26, StickerMuted, Center, new Vector2(x, -62f), new Vector2(170f, 36f), false);
                ShrinkToFit(label, 166f, 18);
            }

            // The achievements are a button: it opens their window.
            Image goals = CreatePlate(card, "Btn_ProfileAchievements", Center, new Vector2(46f, -216f), new Vector2(352f, 230f), StickerTint);
            goals.pixelsPerUnitMultiplier = 0.6f;
            goals.raycastTarget = true;
            var goalsButton = goals.gameObject.AddComponent<Button>();
            FinishStickerButton(goalsButton, goals);
            WireButton(goalsButton, AchievementsFromProfile);
            Text goalsTitle = CreateText(goals.transform, Strings.AchievementsTitle, 30, StickerInk, Center, new Vector2(-50f, 56f), new Vector2(220f, 44f), false, TextAnchor.MiddleLeft);
            ShrinkToFit(goalsTitle, 216f, 20);
            _profileAchievements = CreateText(goals.transform, string.Empty, 40, StickerInk, Center, new Vector2(110f, 56f), new Vector2(110f, 50f), false, TextAnchor.MiddleRight);
            _profileAchievements.name = "Profile_Achievements";
            Image track = CreatePlate(goals.transform, "Track", Center, new Vector2(0f, -40f), new Vector2(ProfileBarWidth, 22f), StickerRim);
            track.pixelsPerUnitMultiplier = 3f;
            Image fill = CreatePlate(track.transform, "Fill", new Vector2(0f, 0.5f), Vector2.zero, new Vector2(ProfileBarWidth, 22f), StickerInk);
            fill.pixelsPerUnitMultiplier = 3f;
            _profileAchievementsFill = fill.rectTransform;
            _profileAchievementsFill.pivot = new Vector2(0f, 0.5f);
            _profileAchievementsFill.anchoredPosition = Vector2.zero;

            Image training = CreatePlate(card, "Profile_Training", Center, new Vector2(414f, -216f), new Vector2(352f, 230f), StickerTint);
            training.pixelsPerUnitMultiplier = 0.6f;
            Text trainingTitle = CreateText(training.transform, Strings.ProfileTraining, 30, StickerInk, Center, new Vector2(-50f, 56f), new Vector2(220f, 44f), false, TextAnchor.MiddleLeft);
            ShrinkToFit(trainingTitle, 216f, 20);
            _profileTraining = CreateText(training.transform, string.Empty, 40, StickerInk, Center, new Vector2(110f, 56f), new Vector2(120f, 50f), false, TextAnchor.MiddleRight);
            _profileTraining.name = "Profile_Training";
            ShrinkToFit(_profileTraining, 116f, 22);
            _profileBest = CreateText(training.transform, string.Empty, 26, StickerMuted, Center, new Vector2(0f, -40f), new Vector2(320f, 40f), false, TextAnchor.MiddleLeft);
            _profileBest.name = "Profile_Best";
            ShrinkToFit(_profileBest, 316f, 18);

            CreateBackArrow(_profile, "Btn_CloseProfile", CloseProfile);
            _profile.SetActive(false);
        }

        void OpenProfile()
        {
            RefreshProfile();
            _profile.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseProfile()
        {
            Flow.Settings.Save();
            _profile.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
            RefreshHubTheme();
        }

        void AchievementsFromProfile()
        {
            CloseProfile();
            OpenAchievements();
        }

        void OnProfileNameChanged(string value)
        {
            OnPlayerNameChanged(value);
            _profileNameCount.text = string.Format(Strings.ProfileNameCountFormat, value.Length, NetProtocol.MaxNameLength);
        }

#if AUTOTEST
        /// <summary>Opens or closes the profile window without a press, for a check about what is in it.</summary>
        public void ShowProfileForTesting(bool open)
        {
            if (open && !ProfileOpen)
            {
                OpenProfile();
            }
            else if (!open && ProfileOpen)
            {
                CloseProfile();
            }

            RefreshScreens();
        }
#endif

        /// <summary>Fills the profile window from the settings, the achievements and the save.</summary>
        void RefreshProfile()
        {
            GameSettings settings = Flow.Settings;
            int character = CharacterTheme.Clamp(settings.LookCharacter);
            _profileStage.color = CharacterTheme.LightOf(character);
            SetMonsterFace(_profileMonster, character, PlayerColors.OwnColourOf(character));
            string hat = Strings.HatNames[Mathf.Clamp(settings.LookHat, 0, Strings.HatNames.Length - 1)];
            string dance = Strings.DanceNames[Mathf.Clamp(settings.LookDance, 0, Strings.DanceNames.Length - 1)];
            _profileLook.text = string.Format(Strings.ProfileLookFormat, Strings.CharacterNames[character], hat, dance);

            if (_playerName.text != settings.PlayerName)
            {
                _playerName.SetTextWithoutNotify(settings.PlayerName);
            }

            _profileNameCount.text = string.Format(Strings.ProfileNameCountFormat, settings.PlayerName.Length, NetProtocol.MaxNameLength);

            int played = settings.Wins + settings.Losses + settings.Draws;
            _profileRecord[0].text = settings.Wins.ToString();
            _profileRecord[1].text = settings.Losses.ToString();
            _profileRecord[2].text = settings.Draws.ToString();
            _profileRecord[3].text = (played > 0 ? Mathf.RoundToInt(100f * settings.Wins / played) : 0) + "%";

            AchievementTracker tracker = AppSession.Current.Achievements;
            int total = Mathf.Max(1, tracker.Definitions.Count);
            _profileAchievements.text = tracker.UnlockedCount + "/" + tracker.Definitions.Count;
            _profileAchievementsFill.sizeDelta = new Vector2(ProfileBarWidth * tracker.UnlockedCount / total, 22f);

            SaveData save = AppSession.Current.Profile;
            _profileTraining.text = save.TrainingCompleted ? Strings.ProfileTrainingDone : Strings.ProfileTrainingNotYet;
            _profileBest.text = save.TrainingCompleted && save.BestSeconds > 0f ? string.Format(Strings.ProfileBestFormat, FormatTime(save.BestSeconds)) : string.Empty;
        }
    }
}
