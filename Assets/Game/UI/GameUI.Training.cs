using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The training ground's screens: the quest tracker, the inventory, short notices, the finish
    /// screen, and the menu buttons that lead there. Everything shown is read from the training
    /// director and the save; the UI changes nothing itself.
    /// </summary>
    public sealed partial class GameUI
    {
        const int ObjectiveLines = 3;
        const float ToastSeconds = 2.4f;

        /// <summary>Set in the training scene only; null in a normal match.</summary>
        public TrainingDirector Training;

        static readonly Color SlotEmpty = new Color(0.082f, 0.075f, 0.122f, 0.3f);

        Button _trainingNewButton;
        GameObject _questPanel;
        Text _questStage;
        Text _questTitle;
        Text _questHint;
        readonly Text[] _objectives = new Text[ObjectiveLines];
        readonly Image[] _objectiveChecks = new Image[ObjectiveLines];
        readonly GameObject[] _objectiveRows = new GameObject[ObjectiveLines];

        /// <summary>True when the circle beside an objective is checked: the objective is met. For tests.</summary>
        public bool ObjectiveLit(int line)
        {
            return IsChecked(_objectiveChecks[line]);
        }
        GameObject _inventory;
        readonly Text[] _itemCounts = new Text[GameConfig.ItemKindCount];
        readonly Text[] _itemNames = new Text[GameConfig.ItemKindCount];
        readonly Image[] _itemIcons = new Image[GameConfig.ItemKindCount];
        Text _toast;
        Text _inventoryKeys;
        Image _toastPlate;
        Image _questHintPlate;
        Image _inventoryKeysPlate;
        Image _trainingTimePlate;
        float _toastTimer;
        GameObject _trainingDone;
        Text _trainingTime;

        // What the quest tracker, the inventory and the finish screen were last made from: their words are made
        // again only when one of these changes.
        string _questStageFormat;
        int _questStageShown;
        int _questStageCount;
        string _hintSource;
        string _hintJump;
        string _hintDash;
        string _hintAction;
        string _hintUseItem;
        string _hintExpanded;
        readonly string[] _objectiveTasks = new string[ObjectiveLines];
        readonly int[] _objectiveHave = new int[ObjectiveLines];
        readonly int[] _objectiveNeeded = new int[ObjectiveLines];
        string _inventoryKeysFormat;
        string _inventoryKeysUse;
        string _inventoryKeysRespawn;
        readonly int[] _itemCountShown = new int[GameConfig.ItemKindCount];
        string _trainingTimeFormat;
        int _trainingTimeElapsed;
        int _trainingTimeBest;

        /// <summary>
        /// The training card's line (story 049): the step a run in progress stands at, or that it is
        /// done; with a run in progress, a button beside it starts over.
        /// </summary>
        void RefreshTrainingMenu()
        {
            SaveData profile = AppSession.Current.Profile;
            bool saved = profile.TrainingStarted;
            SetActive(_trainingNewButton.gameObject, saved);
            _trainingMeta.text = saved ? string.Format(Strings.TrainingStageFormat, profile.Stage + 1)
                : profile.TrainingCompleted ? Strings.TrainingDoneTag
                : string.Empty;
            _trainingMeta.rectTransform.anchoredPosition = new Vector2(saved ? -90f : 0f, _trainingMeta.rectTransform.anchoredPosition.y);
        }

        void BuildTraining()
        {
            if (Training == null)
            {
                return;
            }

            // The clock here counts up in minutes and seconds, which is longer than a round's countdown.
            _timer.fontSize = 52;

            // The task in hand, under the player's health bar: a navy panel of the UI's own frame, with
            // how far along the course is on a cream tag at its head.
            _questPanel = new GameObject("Quest_Panel", typeof(RectTransform));
            _questPanel.transform.SetParent(_hud.transform, false);
            Place((RectTransform)_questPanel.transform, new Vector2(0f, 1f), new Vector2(330f, -292f), new Vector2(560f, 220f));
            CreatePanel(_questPanel.transform, "Quest_Plate", Center, Vector2.zero, new Vector2(560f, 220f), Tone.Chrome);
            CreatePanel(_questPanel.transform, "Quest_StagePlate", Center, new Vector2(-182f, 74f), new Vector2(164f, 46f), Tone.Secondary);
            _questStage = CreateText(_questPanel.transform, string.Empty, 28, StickerInk, Center, new Vector2(-182f, 74f), new Vector2(148f, 38f), false);
            _questStage.name = "Quest_Stage";
            FitToBox(_questStage, 22);
            _questTitle = CreateText(_questPanel.transform, string.Empty, 34, UiWhite, Center, new Vector2(0f, 30f), new Vector2(508f, 46f), false, TextAnchor.MiddleLeft);
            _questTitle.name = "Quest_Title";
            for (int i = 0; i < ObjectiveLines; i++)
            {
                // A circle for each objective: checked when it is met.
                var rowObject = new GameObject("Quest_Row" + i, typeof(RectTransform));
                rowObject.transform.SetParent(_questPanel.transform, false);
                Place((RectTransform)rowObject.transform, Center, new Vector2(0f, -10f - (i * 36f)), new Vector2(508f, 36f));
                _objectiveRows[i] = rowObject;
                _objectiveChecks[i] = CreateCheck(rowObject.transform, new Vector2(0f, 0.5f), new Vector2(14f, 0f), 30f);
                _objectives[i] = CreateText(rowObject.transform, string.Empty, 28, UiWhite, Center, new Vector2(20f, 0f), new Vector2(468f, 36f), false, TextAnchor.MiddleLeft);
                _objectives[i].name = "Quest_Objective" + i;
            }

            _questHintPlate = CreatePanel(_hud.transform, "Quest_HintPlate", new Vector2(0f, 1f), new Vector2(330f, -438f), new Vector2(400f, 48f), Tone.Secondary);
            _questHint = CreateText(_hud.transform, string.Empty, 28, StickerInk, new Vector2(0f, 1f), new Vector2(329f, -438f), new Vector2(522f, 38f), false, TextAnchor.MiddleLeft);
            _questHint.name = "Quest_Hint";

            // What is carried, bottom right: three cream stickers, pale until there is one to use.
            _inventory = new GameObject("Inventory", typeof(RectTransform));
            _inventory.transform.SetParent(_hud.transform, false);
            Place((RectTransform)_inventory.transform, new Vector2(1f, 0f), new Vector2(-230f, 120f), new Vector2(380f, 150f));
            for (int item = 0; item < GameConfig.ItemKindCount; item++)
            {
                float x = (item - 1) * 122f;
                CreatePanel(_inventory.transform, "Inv_Slot" + item, Center, new Vector2(x, 0f), new Vector2(112f, 112f), Tone.Secondary);

                // A picture first, so the slot reads at a glance; the name under it, the count in its corner.
                _itemIcons[item] = CreateIcon(_inventory.transform, "Inv_Icon" + item, CreateItemSprite((ItemKind)item), Center, new Vector2(x, 16f), new Vector2(52f, 52f), StickerInk);
                _itemNames[item] = CreateText(_inventory.transform, Strings.ItemNames[item], 26, StickerInk, Center, new Vector2(x, -34f), new Vector2(98f, 32f), false);
                _itemNames[item].name = "Inv_Name" + item;
                FitToBox(_itemNames[item], 20);
                _itemCounts[item] = CreateText(_inventory.transform, string.Empty, 28, StickerInk, Center, new Vector2(x + 28f, 34f), new Vector2(52f, 36f), false);
                _itemCounts[item].name = "Inv_Count" + item;
                _itemCountShown[item] = -1;
            }

            _inventoryKeysPlate = CreatePanel(_inventory.transform, "Inv_KeysPlate", Center, new Vector2(0f, 90f), new Vector2(360f, 44f), Tone.Secondary);
            _inventoryKeys = CreateText(_inventory.transform, string.Empty, 26, StickerInk, Center, new Vector2(-10f, 90f), new Vector2(440f, 34f), false);
            _inventoryKeys.name = "Inv_Keys";

            // Notices.
            // Under the round timer and its sticker shadow (story 054).
            _toastPlate = CreatePanel(_hud.transform, "Toast_Plate", new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(500f, 64f), Tone.Secondary);
            _toast = CreateText(_hud.transform, string.Empty, 36, StickerInk, new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(1200f, 52f), false);
            _toast.name = "Toast";
            _toastPlate.gameObject.SetActive(false);

            // Finish screen.
            _trainingDone = CreateScreen("TrainingDone", ResultScrim);
            // Story 050: the same ribbon as a round's result.
            Text doneText = CreateRibbon(_trainingDone.transform, Strings.TrainingComplete, Center, new Vector2(0f, 350f), 840f);
            doneText.transform.parent.name = "Training_DoneSign";

            // Done, like a won round: on the reward's yellow (story 052).
            doneText.transform.parent.GetComponent<Image>().color = CharacterTheme.RingYellow;
            doneText.color = StickerInk;
            _trainingTimePlate = CreatePanel(_trainingDone.transform, "Training_TimePlate", Center, new Vector2(0f, 180f), new Vector2(700f, 76f), Tone.Secondary);
            _trainingTime = CreateText(_trainingDone.transform, string.Empty, 42, StickerInk, Center, new Vector2(0f, 180f), new Vector2(1400f, 60f), false);
            _trainingTime.name = "Training_Time";
            // And the same two buttons: the way to the menu on the left, going again on the green pill.
            CreatePlateButton(_trainingDone.transform, "Btn_TrainingToMenu", "icon-home", Strings.ToMenu, 54, Center, new Vector2(-253f, -403f), new Vector2(435f, 200f), Flow.ReturnToMenu);
            CreatePictureButton(_trainingDone.transform, "Btn_TrainingAgain", Tone.Primary, Strings.TrainingAgain, 60, Center, new Vector2(240f, -403f), new Vector2(460f, 184f), Flow.RestartTraining, out Image _);
            _trainingDone.SetActive(false);

            Training.Toast.Raised += ShowToast;
            Training.QuestAdvanced.Raised += OnQuestAdvanced;
            Training.ItemPickedUp.Raised += OnItemPickedUp;
        }

        void ReleaseTraining()
        {
            if (Training == null)
            {
                return;
            }

            Training.Toast.Raised -= ShowToast;
            Training.QuestAdvanced.Raised -= OnQuestAdvanced;
            Training.ItemPickedUp.Raised -= OnItemPickedUp;
        }

        void ShowToast(string message)
        {
            if (_toast == null)
            {
                return;
            }

            _toast.text = message;
            _toastTimer = ToastSeconds;
        }

        void OnQuestAdvanced(int stage)
        {
            if (stage > 0)
            {
                Audio.Play(AudioDirector.Cue.Go, 0.7f);
            }
        }

        void OnItemPickedUp(int item)
        {
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        /// <summary>
        /// Replaces {Jump}, {Dash} and {Action} in a hint with the keys the player has set. The hint is made again
        /// only when it or one of the keys' names changes.
        /// </summary>
        string ExpandKeys(string text)
        {
            string jump = Flow.LocalInput.PromptLabel(Input.RebindSlot.Jump);
            string dash = Flow.LocalInput.PromptLabel(Input.RebindSlot.Dash);
            string action = Flow.LocalInput.PromptLabel(Input.RebindSlot.Action);
            string useItem = Flow.LocalInput.UseItemLabel;
            if (text != _hintSource || jump != _hintJump || dash != _hintDash || action != _hintAction || useItem != _hintUseItem)
            {
                _hintSource = text;
                _hintJump = jump;
                _hintDash = dash;
                _hintAction = action;
                _hintUseItem = useItem;
                _hintExpanded = text
                    .Replace("{Jump}", "[" + jump + "]")
                    .Replace("{Dash}", "[" + dash + "]")
                    .Replace("{Action}", "[" + action + "]")
                    .Replace("{UseItem}", "[" + useItem + "]");
            }

            return _hintExpanded;
        }

        static string FormatTime(float seconds)
        {
            int whole = WholeSeconds(seconds);
            return (whole / 60) + ":" + (whole % 60).ToString("00");
        }

        /// <summary>The whole seconds <see cref="FormatTime"/> shows for a time.</summary>
        static int WholeSeconds(float seconds)
        {
            return Mathf.FloorToInt(Mathf.Max(0f, seconds));
        }

        /// <summary>The touch button back to the last checkpoint, on the training ground only.</summary>
        GameObject _touchRespawn;

        void UpdateTraining()
        {
            if (Training == null)
            {
                return;
            }

            // The first-run tutorial on this ground (story 079) has no course: nothing carried, no checkpoints.
            SetActive(_inventory, !Flow.TutorialScene);
            if (_touchRespawn != null)
            {
                SetActive(_touchRespawn, !Flow.TutorialScene);
            }

            QuestTracker tracker = Training.Tracker;
            QuestDefinition quest = tracker != null ? tracker.Current : null;
            SetActive(_questPanel, quest != null);
            SetActive(_questHint.gameObject, quest != null);
            if (quest == null)
            {
                SetActive(_questHintPlate.gameObject, false);
            }

            if (quest != null)
            {
                string stageFormat = Strings.QuestStageFormat;
                if (tracker.Stage + 1 != _questStageShown || tracker.StageCount != _questStageCount || stageFormat != _questStageFormat)
                {
                    _questStageShown = tracker.Stage + 1;
                    _questStageCount = tracker.StageCount;
                    _questStageFormat = stageFormat;
                    _questStage.text = string.Format(stageFormat, tracker.Stage + 1, tracker.StageCount);
                }

                _questTitle.text = Strings.Pick(quest.Title, quest.TitleEnglish);
                _questHint.text = ExpandKeys(Strings.Pick(quest.Hint, quest.HintEnglish));
                FitPlate(_questHintPlate, _questHint, 36f, 10f);
                for (int i = 0; i < ObjectiveLines; i++)
                {
                    bool used = i < quest.Objectives.Length;
                    SetActive(_objectiveRows[i], used);
                    if (!used)
                    {
                        continue;
                    }

                    QuestObjective objective = quest.Objectives[i];
                    int needed = Mathf.Max(1, objective.Count);
                    int have = tracker.CountOf(i);
                    string task = Strings.Pick(objective.Text, objective.TextEnglish);
                    if (task != _objectiveTasks[i] || have != _objectiveHave[i] || needed != _objectiveNeeded[i])
                    {
                        _objectiveTasks[i] = task;
                        _objectiveHave[i] = have;
                        _objectiveNeeded[i] = needed;
                        _objectives[i].text = needed > 1 ? string.Format(Strings.QuestObjectiveFormat, task, have, needed) : task;
                    }

                    SetCheck(_objectiveChecks[i], have >= needed);
                }
            }

            string keysFormat = Strings.TrainingHintKeysFormat;
            string useItem = Flow.LocalInput.UseItemLabel;
            string respawn = Flow.LocalInput.RespawnLabel;
            if (keysFormat != _inventoryKeysFormat || useItem != _inventoryKeysUse || respawn != _inventoryKeysRespawn)
            {
                _inventoryKeysFormat = keysFormat;
                _inventoryKeysUse = useItem;
                _inventoryKeysRespawn = respawn;
                _inventoryKeys.text = string.Format(keysFormat, useItem, respawn);
            }

            FitPlate(_inventoryKeysPlate, _inventoryKeys, 32f, 8f);
            for (int item = 0; item < GameConfig.ItemKindCount; item++)
            {
                int count = Training.ItemCount((ItemKind)item);
                if (count != _itemCountShown[item])
                {
                    _itemCountShown[item] = count;
                    _itemCounts[item].text = count > 0 ? string.Format(Strings.ItemCountFormat, count) : string.Empty;
                }

                _itemNames[item].color = count > 0 ? StickerInk : SlotEmpty;
                _itemIcons[item].color = count > 0 ? StickerInk : SlotEmpty;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
            }

            // The finish screen has the middle of the view to itself.
            bool toastShown = _toastTimer > 0f && !Training.IsComplete;
            SetActive(_toast.gameObject, toastShown);
            if (toastShown)
            {
                FitPlate(_toastPlate, _toast, 56f, 18f);
            }
            else
            {
                SetActive(_toastPlate.gameObject, false);
            }

            SetActive(_trainingDone, Training.IsComplete);
            if (Training.IsComplete)
            {
                SaveData profile = AppSession.Current.Profile;
                string timeFormat = Strings.TrainingTimeFormat;
                int elapsed = WholeSeconds(Training.ElapsedSeconds);
                int best = WholeSeconds(profile.BestSeconds);
                if (timeFormat != _trainingTimeFormat || elapsed != _trainingTimeElapsed || best != _trainingTimeBest)
                {
                    _trainingTimeFormat = timeFormat;
                    _trainingTimeElapsed = elapsed;
                    _trainingTimeBest = best;
                    _trainingTime.text = string.Format(timeFormat, FormatTime(Training.ElapsedSeconds), FormatTime(profile.BestSeconds));
                }

                FitPlate(_trainingTimePlate, _trainingTime, 64f, 20f);
            }
        }
    }
}
