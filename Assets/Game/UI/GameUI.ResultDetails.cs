using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The result's window (story 051, the user's ask: "결과 보기 창 만들고 거기에 경험치하고 순위하고
    /// 넣어라"): the ranking table, and under it the experience the round brought and the level it
    /// fills. The result screen itself leaves its middle to the winner and opens this from its
    /// "결과 보기" button.
    /// </summary>
    public sealed partial class GameUI
    {
        const float ExperiencePlateHeight = 230f;
        const float ExperienceGap = 24f;

        /// <summary>The space between the parts of the experience breakdown: layout, not words, so not in <see cref="Strings"/>.</summary>
        const string BreakdownSeparator = "   ";
        static readonly Vector2 ExperienceBarSize = new Vector2(660f, 44f);

        GameObject _resultDetails;
        bool _resultDetailsOpen;
        Button _resultDetailsButton;

        /// <summary>Where the window's two ways on stand, left and right of its foot, clear of the tables in the middle.</summary>
        static readonly Vector2 ResultWayAt = new Vector2(750f, -430f);
        static readonly Vector2 ResultWaySize = new Vector2(360f, 150f);
        Image _experiencePlate;
        Text _experienceEarned;
        Text _experienceLines;
        Text _experienceLevel;
        Text _experienceNumbers;
        Image _experienceFill;
        GameObject _experienceLevelUp;

        bool _experienceCounted;
        bool _experienceWon;
        int _experienceHits;
        int _experienceSlaps;
        int _experienceGained;
        int _experienceBefore;

        // How many rounds' experience has been recorded, and the record, total and language the plate's words were
        // made for: they are made again only when one of these changes.
        int _experienceRecords;
        int _experienceRecordsShown = -1;
        int _experienceTotalShown;
        GameLanguage _experienceLanguageShown;

        /// <summary>True while the result's window is open.</summary>
        public bool ResultDetailsOpen => _resultDetails != null && _resultDetails.activeSelf;

        /// <summary>The experience the last finished round brought. For tests.</summary>
        public int ExperienceGained => _experienceGained;

        void BuildResultDetails()
        {
            _resultDetails = CreateScreen("ResultDetails", Scrim);
            Transform screen = _resultDetails.transform;
            Text title = CreateTitlePlate(screen, "Ribbon", Strings.ResultDetailsTitle, new Vector2(0.5f, 1f), new Vector2(0f, PageTitleY), 640f, UiNavy);
            title.name = "ResultDetails_Title";
            BuildResultTable(screen);

            // The experience: what the round brought and for what, then the level and the bar to the next.
            _experiencePlate = CreateStickerPlate(screen, "Result_Experience", Center, Vector2.zero, new Vector2(1080f, ExperiencePlateHeight), StickerCream, 0.5f);
            Transform plate = _experiencePlate.transform;
            Text word = CreateText(plate, Strings.ExperienceWord, 40, StickerMuted, Center, new Vector2(-430f, 62f), new Vector2(150f, 56f), false, TextAnchor.MiddleLeft);
            FitToBox(word, 24);
            // Navy lettering: white sticker words would barely show on the cream plate.
            _experienceEarned = CreateText(plate, string.Empty, 64, StickerInk, Center, new Vector2(-230f, 64f), new Vector2(240f, 84f), false);
            _experienceEarned.alignment = TextAnchor.MiddleLeft;
            _experienceEarned.name = "Result_ExperienceEarned";
            Text levelUp = CreateInkTag(plate, "Result_LevelUp", Strings.LevelUp, 32, Center, new Vector2(400f, 62f));
            _experienceLevelUp = levelUp.transform.parent.gameObject;

            _experienceLines = CreateText(plate, string.Empty, 32, StickerMuted, Center, new Vector2(0f, 4f), new Vector2(1000f, 48f), false, TextAnchor.MiddleLeft);
            _experienceLines.name = "Result_ExperienceLines";
            FitToBox(_experienceLines, 20);

            _experienceLevel = CreateText(plate, string.Empty, 40, StickerInk, Center, new Vector2(-420f, -60f), new Vector2(170f, 56f), false, TextAnchor.MiddleLeft);
            _experienceLevel.name = "Result_Level";
            FitToBox(_experienceLevel, 24);
            _experienceFill = CreateStickerBar(plate, Center, new Vector2(10f, -60f), ExperienceBarSize, CharacterTheme.RingYellow, "Result_ExperienceFill", out Image _);
            _experienceNumbers = CreateText(plate, string.Empty, 32, StickerInk, Center, new Vector2(430f, -60f), new Vector2(150f, 50f), false, TextAnchor.MiddleRight);
            _experienceNumbers.name = "Result_ExperienceNumbers";
            FitToBox(_experienceNumbers, 20);

            // Story 053, the user's call: the result's ways on are in this window, the main menu at the left of
            // its foot and the rematch at the right, what the others chose above it. The tables keep the middle.
            CreatePlateButton(screen, "Btn_ToMenu", "icon-home", Strings.MainMenu, 46, Center, new Vector2(-ResultWayAt.x, ResultWayAt.y), ResultWaySize, Flow.ReturnToMenu);
            _rematchButton = CreatePictureButton(screen, "Btn_Rematch", Tone.Primary, Strings.Rematch, 56, Center, ResultWayAt, ResultWaySize, Flow.RequestRematch, out Image _);
            float statusY = ResultWayAt.y + (ResultWaySize.y * 0.5f) + 44f;
            _rematchPlate = CreateStickerPlate(screen, "Result_RematchPlate", Center, new Vector2(ResultWayAt.x, statusY), new Vector2(ResultWaySize.x, 60f), StickerCream, 0.6f);
            _rematchStatus = CreateText(screen, string.Empty, 30, StickerInk, Center, new Vector2(ResultWayAt.x, statusY), new Vector2(ResultWaySize.x - 30f, 50f), false);
            _rematchStatus.name = "Result_RematchStatus";
            FitToBox(_rematchStatus, 16);

            CreateBackArrow(_resultDetails, "Btn_CloseResultDetails", CloseResultDetails);
            _resultDetails.SetActive(false);
        }

        void OpenResultDetails()
        {
            _resultDetailsOpen = true;
            SetActive(_resultDetails, true);
            ShowResultTitle();
            RefreshExperience();
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        /// <summary>
        /// The result screen's title and its spark stand where the window's title does: they are put
        /// away while the window is open, so the two titles never show one under the other.
        /// </summary>
        void ShowResultTitle()
        {
            SetActive(_resultSign.gameObject, !_resultDetailsOpen);
            SetActive(_resultSpark.gameObject, !_resultDetailsOpen && _resultWon);
        }

        void CloseResultDetails()
        {
            _resultDetailsOpen = false;
            SetActive(_resultDetails, false);
            ShowResultTitle();
            Audio.Play(AudioDirector.Cue.UiClose);
        }

        /// <summary>
        /// Adds what a finished round brought to the saved total, once, as the record is kept: playing,
        /// winning, and each hit and slap of this screen's player. A round that does not count for the
        /// record (SEC-007) brings nothing. The caller saves.
        /// </summary>
        void RecordExperience(in Snapshot snapshot, bool counted)
        {
            MatchStatLine mine = View.Stats.Of(View.LocalSlot);
            _experienceCounted = counted;
            _experienceWon = snapshot.Winner == View.LocalSlot;

            // Online the counts are the host's word, so each is taken up to the round's cap, as the achievements
            // are (SEC-007; security review 2026-12-05, finding 3). The plate shows what was counted.
            int most = Flow.RoundCountLimit;
            _experienceHits = Mathf.Min(mine.ThrowHits, most);
            _experienceSlaps = Mathf.Min(mine.Slaps, most);
            _experienceBefore = Flow.Settings.Experience;
            _experienceGained = counted ? PlayerExperience.Earned(_experienceWon, _experienceHits, _experienceSlaps, most) : 0;
            Flow.Settings.Experience = PlayerExperience.Add(_experienceBefore, _experienceGained);
            _experienceRecords++;
        }

        /// <summary>Fills the experience plate and stands it under the table, whose height follows the number of players.</summary>
        void RefreshExperience()
        {
            if (_experiencePlate == null)
            {
                return;
            }

            RectTransform table = _resultPlate.rectTransform;
            float tableBottom = table.anchoredPosition.y - (table.sizeDelta.y * 0.5f);
            _experiencePlate.rectTransform.anchoredPosition = new Vector2(0f, tableBottom - ExperienceGap - (ExperiencePlateHeight * 0.5f));

            int total = Flow.Settings.Experience;
            int level = PlayerExperience.LevelOf(total);
            int into = PlayerExperience.IntoLevel(total);
            if (_experienceRecords != _experienceRecordsShown || total != _experienceTotalShown || Strings.Language != _experienceLanguageShown)
            {
                _experienceRecordsShown = _experienceRecords;
                _experienceTotalShown = total;
                _experienceLanguageShown = Strings.Language;
                _experienceEarned.text = string.Format(Strings.ExperienceEarnedFormat, _experienceGained);
                _experienceLines.text = ExperienceLines();
                _experienceLevel.text = string.Format(Strings.LevelFormat, level);
                _experienceNumbers.text = string.Format(Strings.ExperienceProgressFormat, into, PlayerExperience.PerLevel);
            }

            SetBar(_experienceFill, into / (float)PlayerExperience.PerLevel, false);
            SetActive(_experienceLevelUp, level > PlayerExperience.LevelOf(_experienceBefore));
        }

        /// <summary>What the round's experience was for, in a line: playing, a win, the hits and the slaps that landed.</summary>
        string ExperienceLines()
        {
            if (!_experienceCounted)
            {
                return Strings.ExperienceNotCounted;
            }

            var parts = new List<string> { string.Format(Strings.ExperiencePlayingFormat, PlayerExperience.ForPlaying) };
            if (_experienceWon)
            {
                parts.Add(string.Format(Strings.ExperienceWinFormat, PlayerExperience.ForWinning));
            }

            if (_experienceHits > 0)
            {
                parts.Add(string.Format(Strings.ExperienceHitsFormat, _experienceHits, _experienceHits * PlayerExperience.PerHit));
            }

            if (_experienceSlaps > 0)
            {
                parts.Add(string.Format(Strings.ExperienceSlapsFormat, _experienceSlaps, _experienceSlaps * PlayerExperience.PerSlap));
            }

            return string.Join(BreakdownSeparator, parts);
        }

#if AUTOTEST
        readonly HashSet<string> _resultDetailNames = new HashSet<string>();
        readonly HashSet<string> _resultScreenNames = new HashSet<string>();

        /// <summary>
        /// Test builds only: while a result is up, opens its window for something in it (the table, the
        /// experience) and shuts it for something on the result screen itself (its buttons), as a player
        /// would press "결과 보기" or the back arrow first.
        /// </summary>
        public void ShowResultDetailsOf(string objectName)
        {
            if (_resultDetails == null || !_result.activeSelf)
            {
                return;
            }

            if (_resultDetailNames.Count == 0)
            {
                foreach (Transform part in _resultDetails.GetComponentsInChildren<Transform>(true))
                {
                    _resultDetailNames.Add(part.name);
                }

                foreach (Transform part in _result.GetComponentsInChildren<Transform>(true))
                {
                    _resultScreenNames.Add(part.name);
                }
            }

            if (_resultDetailNames.Contains(objectName) && !_resultScreenNames.Contains(objectName) && !_resultDetailsOpen)
            {
                _resultDetailsOpen = true;
                SetActive(_resultDetails, true);
                ShowResultTitle();
                RefreshExperience();
            }
            else if (_resultScreenNames.Contains(objectName) && !_resultDetailNames.Contains(objectName) && _resultDetailsOpen)
            {
                _resultDetailsOpen = false;
                SetActive(_resultDetails, false);
                ShowResultTitle();
            }
        }
#endif
    }
}
