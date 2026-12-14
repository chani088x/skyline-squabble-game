using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The achievements: a list screen opened from the menu, and a notice that slides in at the side
    /// the moment one is reached. Story 028. The counting itself is done elsewhere; this only shows it.
    /// </summary>
    public sealed partial class GameUI
    {
        const float AchievementToastSeconds = 3.2f;
        const float AchievementRowSpacing = 64f;

        /// <summary>Where the first row stands: under the title plate and its shadow, inside the plate (story 054).</summary>
        const float AchievementFirstRow = 160f;
        const float ToastLead = 96f;
        const float ToastTail = 34f;
        const float ToastNarrowest = 240f;
        const float ToastWidest = 460f;
        const float ToastMargin = 20f;

        GameObject _achievements;
        Text _achievementCount;
        Text[] _achievementNames;
        Text[] _achievementProgress;
        GameObject _achievementToast;
        Text _achievementToastTitle;
        Image[] _achievementRows;
        readonly Queue<AchievementDefinition> _achievementQueue = new Queue<AchievementDefinition>();
        float _achievementToastTimer;

        bool AchievementsOpen => _achievements.activeSelf;

        /// <summary>How many unlock notices have been put on screen. For tests.</summary>
        public int AchievementToastsShown { get; private set; }

        void BuildAchievements()
        {
            IReadOnlyList<AchievementDefinition> definitions = AppSession.Current.Achievements.Definitions;
            // The button that opens them is on the home screen (story 049).
            // The plate is as tall as its rows (story 050).
            _achievements = CreateScreen("Achievements", Scrim);
            Transform card = CreateBoard(_achievements, "AchievementsCard", new Vector2(WindowWidth, 660f), Strings.AchievementsTitle, out Text _);
            // The count sits at the plate's top right, over the rows (the title is on the ribbon now).
            _achievementCount = CreateText(card, string.Empty, 28, StickerMuted, Center, new Vector2(510f, 274f), new Vector2(300f, 36f), false, TextAnchor.MiddleRight);
            _achievementCount.name = "Achievements_Count";

            _achievementNames = new Text[definitions.Count];
            _achievementProgress = new Text[definitions.Count];
            _achievementRows = new Image[definitions.Count];
            for (int i = 0; i < definitions.Count; i++)
            {
                AchievementDefinition definition = definitions[i];
                float y = AchievementFirstRow - (i * AchievementRowSpacing);
                _achievementRows[i] = CreatePlate(card, "Achievement_Row" + i, Center, new Vector2(0f, y), new Vector2(1360f, 56f), StickerTint);
                _achievementRows[i].pixelsPerUnitMultiplier = 1.6f;
                _achievementNames[i] = CreateText(card, Strings.Pick(definition.Title, definition.TitleEnglish), 32, StickerInk, Center, new Vector2(-490f, y), new Vector2(340f, 46f), false, TextAnchor.MiddleLeft);
                _achievementNames[i].name = "Achievement_Name" + i;
                Text description = CreateText(card, Strings.Pick(definition.Description, definition.DescriptionEnglish), 26, StickerMuted, Center, new Vector2(40f, y), new Vector2(620f, 42f), false, TextAnchor.MiddleLeft);
                description.name = "Achievement_Description" + i;
                _achievementProgress[i] = CreateText(card, string.Empty, 30, StickerInk, Center, new Vector2(575f, y), new Vector2(170f, 46f), false, TextAnchor.MiddleRight);
                _achievementProgress[i].name = "Achievement_Progress" + i;
            }

            CreateBackArrow(_achievements, "Btn_CloseAchievements", CloseAchievements);
            _achievements.SetActive(false);

            // The notice sits above every screen, at the side where neither the fight nor the result is.
            Image toast = CreatePanel(_root, "Achievement_Toast", new Vector2(1f, 0.5f), new Vector2(-214f, 170f), new Vector2(396f, 92f), Tone.Chrome);
            toast.raycastTarget = false;
            _achievementToast = toast.gameObject;

            // Brown already says what kind of sign this is; the trophy says the rest.
            CreateIcon(toast.transform, "Trophy", CreateItemSprite(ItemKind.Trophy), new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(54f, 54f), UiWhite);
            _achievementToastTitle = CreateText(toast.transform, string.Empty, 36, UiWhite, Center, Vector2.zero, new Vector2(340f, 50f), false, TextAnchor.MiddleLeft);
            _achievementToastTitle.name = "Achievement_ToastTitle";
            _achievementToastTitle.raycastTarget = false;
            RectTransform line = _achievementToastTitle.rectTransform;
            line.anchorMin = Vector2.zero;
            line.anchorMax = Vector2.one;
            line.offsetMin = new Vector2(ToastLead, 10f);
            line.offsetMax = new Vector2(-ToastTail, -10f);
            FitToBox(_achievementToastTitle, 24);
            _achievementToast.SetActive(false);

            AppSession.Current.AchievementUnlocked += OnAchievementUnlocked;
        }

        void ReleaseAchievements()
        {
            if (AppSession.Exists)
            {
                AppSession.Current.AchievementUnlocked -= OnAchievementUnlocked;
            }
        }

        void OnAchievementUnlocked(AchievementDefinition definition)
        {
            _achievementQueue.Enqueue(definition);
        }

        void OpenAchievements()
        {
            RefreshAchievements();
            _achievements.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseAchievements()
        {
            _achievements.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
        }

        void RefreshAchievements()
        {
            AchievementTracker tracker = AppSession.Current.Achievements;
            IReadOnlyList<AchievementDefinition> definitions = tracker.Definitions;
            _achievementCount.text = string.Format(Strings.AchievementCountFormat, tracker.UnlockedCount, definitions.Count);
            Transform card = _achievementCount.transform.parent;
            for (int i = 0; i < _achievementNames.Length && i < definitions.Count; i++)
            {
                AchievementDefinition definition = definitions[i];
                bool unlocked = tracker.IsUnlocked(definition);
                // One reached is a navy row, as its notice is (story 052); one still ahead is a pale row.
                _achievementRows[i].color = unlocked ? UiNavy : StickerTint;
                _achievementNames[i].color = unlocked ? UiWhite : StickerInk;
                _achievementProgress[i].color = unlocked ? UiWhite : StickerMuted;
                card.Find("Achievement_Description" + i).GetComponent<Text>().color = unlocked ? new Color(1f, 1f, 1f, 0.86f) : StickerMuted;
                // A count is shown only where there is something to count: "0/1" says nothing "not yet" does not.
                _achievementProgress[i].text = unlocked ? Strings.AchievementDone
                    : definition.Target <= 1 ? Strings.AchievementLocked
                    : string.Format(Strings.AchievementProgressFormat, tracker.Progress(definition), definition.Target);
            }
        }

        /// <summary>Shows the waiting unlock notices one after another.</summary>
        void UpdateAchievementToast()
        {
            if (_achievementToastTimer > 0f)
            {
                _achievementToastTimer -= Time.unscaledDeltaTime;
                if (_achievementToastTimer <= 0f)
                {
                    _achievementToast.SetActive(false);
                }
            }

            if (_achievementToastTimer <= 0f && _achievementQueue.Count > 0)
            {
                AchievementDefinition definition = _achievementQueue.Dequeue();
                _achievementToastTitle.text = Strings.Pick(definition.Title, definition.TitleEnglish);

                // The sign is as wide as its line, and keeps its right edge where it was.
                float width = Mathf.Clamp(_achievementToastTitle.preferredWidth + ToastLead + ToastTail, ToastNarrowest, ToastWidest);
                var sign = (RectTransform)_achievementToast.transform;
                sign.sizeDelta = new Vector2(width, sign.sizeDelta.y);
                sign.anchoredPosition = new Vector2(-ToastMargin - (width * 0.5f), sign.anchoredPosition.y);
                _achievementToast.transform.SetAsLastSibling();
                _achievementToast.SetActive(true);
                _achievementToastTimer = AchievementToastSeconds;
                AchievementToastsShown++;
                Audio.Play(AudioDirector.Cue.Regrow, 0.8f);
            }
        }
    }
}
