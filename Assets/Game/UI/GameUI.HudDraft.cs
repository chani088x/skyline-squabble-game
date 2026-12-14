using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The battle HUD and the result screen in draft 1's sticker grammar (story 050): a monster's
    /// face on its colour disc with a cream pill bar, a round clock, and one cream table for the result,
    /// which since story 051 is in the result's own window (GameUI.ResultDetails.cs).
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>One player's status on the HUD: the face on its colour, the name, the bar and the number.</summary>
        sealed class HudRow
        {
            public GameObject Root;
            public RectTransform Box;
            public Image Face;
            public Image Fill;
            public Image Chip;
            public Text Name;
            public Text Hp;
            public Image NamePlate;
            public Image HpPlate;
            public Image RagePlate;
            public Text RageText;
            public readonly Image[] Stars = new Image[MaxSetPips];
            public Vector2 StarStart;
            public float NameWidth;
            public float StarStep;
            public int Character = -1;
            public int Colour = -1;

            // What the name and the number say now, and the canvas scale their plates were fitted at:
            // the words are made, and the plates fitted, only when one of these changes.
            public string NameShown;
            public string TagShown;
            public int HpShown = int.MinValue;
            public float FitScale;
        }

        // Every seat has both rows built and one of them shown: the big one at the top left is the
        // player at this screen, whichever seat they have; the others stack small at the top right.
        readonly HudRow[] _bigRows = new HudRow[NetProtocol.MaxPlayers];
        readonly HudRow[] _smallRows = new HudRow[NetProtocol.MaxPlayers];

        const float SmallRowStep = 102f;
        static readonly Vector2 BigRowOrigin = new Vector2(36f, -24f);
        static readonly Vector2 SmallRowOrigin = new Vector2(-600f, -21f);

        Image _resultPlate;
        Image _resultSpark;
        readonly Image[] _resultRules = new Image[NetProtocol.MaxPlayers];
        readonly Text[] _resultHeads = new Text[3];
        readonly RectTransform[] _resultRows = new RectTransform[NetProtocol.MaxPlayers];
        readonly Text[] _resultRanks = new Text[NetProtocol.MaxPlayers];
        readonly Image[] _resultFaces = new Image[NetProtocol.MaxPlayers];
        readonly Image[] _resultCrowns = new Image[NetProtocol.MaxPlayers];
        readonly Image[] _resultTags = new Image[NetProtocol.MaxPlayers];
        readonly Image[][] _resultStars = { new Image[MaxSetPips], new Image[MaxSetPips], new Image[MaxSetPips], new Image[MaxSetPips] };

        // The table's top, under the window's ribbon (story 051).
        /// <summary>
        /// The highest the ranking's top edge goes: a little under the window's title (2026-11-29). Below
        /// that, the ranking and the experience under it stand in the middle of the screen together.
        /// </summary>
        const float ResultBlocksHighest = 345f;

        /// <summary>Where the ranking's top edge is, set with the number of players in it.</summary>
        float _resultPlateTop = ResultBlocksHighest;

        /// <summary>The round score and the set's rule, as the result screen worked it out. For tests: it is no longer shown (2026-11-29).</summary>
        public string ResultScoreLine { get; private set; } = string.Empty;

        // What the score line was last made from: it is made again only when one of these changes.
        readonly string[] _scoreNames = new string[NetProtocol.MaxPlayers];
        readonly int[] _scoreWins = new int[NetProtocol.MaxPlayers];
        int _scoreCount = -1;
        int _scoreSetWinner;
        int _scoreRounds;
        int _scoreLocal;
        GameLanguage _scoreLanguage;
        string _scoreLine = string.Empty;

        /// <summary>One line of the table as it is shown now: its words are made again only when one of these changes.</summary>
        sealed class ResultLineShown
        {
            public int Rank = -1;
            public int Character = -1;
            public int Colour = -1;
            public int Hits = -1;
            public int Throws = -1;
            public int Slaps = -1;
            public int Damage = int.MinValue;
        }

        readonly ResultLineShown[] _resultShown = new ResultLineShown[NetProtocol.MaxPlayers];
        readonly int[] _resultOrder = new int[NetProtocol.MaxPlayers];
        const float ResultRowStep = 103f;
        static readonly float[] ResultColumnX = { 170f, 300f, 430f };

        /// <summary>Where the result's one thing at its foot stands: "결과 보기", or between rounds the count to the next.</summary>
        static readonly Vector2 ResultFootAt = new Vector2(0f, -403f);

        /// <summary>A pill bar: cream, ink border, lilac shadow, filled in a colour; the chip is the white piece left behind by a hit.</summary>
        Image CreateStickerBar(Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Color color, string fillName, out Image chip)
        {
            Image back = CreateStickerPlate(parent, "Bar", anchor, position, size, StickerCream, Mathf.Clamp(size.y / 80f, 0.35f, 1.4f));
            StickerFace.Dress(back, "bar-track");
            float inset = size.y >= 40f ? 7f : 5f;
            var areaObject = new GameObject("Area", typeof(RectTransform));
            areaObject.transform.SetParent(back.transform, false);
            Stretch(areaObject.GetComponent<RectTransform>(), inset, inset);
            chip = CreateFill(areaObject.transform, "Chip", UiWhite);
            chip.enabled = false;
            return CreateFill(areaObject.transform, fillName, color);
        }

        /// <summary>A round cream disc with the one line round it and a thin shadow. Returns the ring.</summary>
        Image CreateStickerDisc(Transform parent, string objectName, Vector2 anchor, Vector2 position, float size)
        {
            Image rim = CreateIcon(parent, objectName, _circle, anchor, position, new Vector2(size, size), StickerInk);
            AddDrop(rim, size >= 150f ? 1f : 0.8f);
            Image face = CreateIcon(rim.transform, "Face", _circle, Center, Vector2.zero, new Vector2(size - (LineWidth * 2f), size - (LineWidth * 2f)), StickerCream);
            StickerFace.Dress(rim, "disc-cream", face.gameObject);
            return rim;
        }

        /// <summary>Builds both rows of every seat. None is shown until a round says who is where.</summary>
        void BuildHudRows()
        {
            for (int slot = 0; slot < NetProtocol.MaxPlayers; slot++)
            {
                _bigRows[slot] = BuildHudRow(slot, true);
                _smallRows[slot] = BuildHudRow(slot, false);
            }
        }

        /// <summary>
        /// One player's status: face disc, name, bar, number. The big one stands at the top left; the
        /// small ones stack at the top right, moved to their place in the stack each frame.
        /// </summary>
        HudRow BuildHudRow(int slot, bool big)
        {
            var row = new HudRow();
            row.Root = new GameObject("Hud_Player" + slot, typeof(RectTransform));
            row.Root.transform.SetParent(_hud.transform, false);
            row.Box = row.Root.GetComponent<RectTransform>();
            Stretch(row.Box, 0f, 0f);
            Transform parent = row.Root.transform;
            Vector2 anchor = big ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            Vector2 origin = big ? BigRowOrigin : SmallRowOrigin;

            float face = big ? 144f : 87f;
            Vector2 facePos = big ? new Vector2(72f, -72f) : new Vector2(43.5f, -43.5f);
            Vector2 namePos = big ? new Vector2(405f, -40f) : new Vector2(267f, -26f);
            // The big bar ends short of the clock in the middle; the small rows keep the number on the bar's line.
            Vector2 nameBox = big ? new Vector2(480f, 62f) : new Vector2(240f, 48f);
            Vector2 barPos = big ? new Vector2(405f, -100f) : new Vector2(222f, -64.5f);
            Vector2 barSize = big ? new Vector2(480f, 54f) : new Vector2(240f, 30f);
            Vector2 hpPos = big ? new Vector2(735f, -100f) : new Vector2(396f, -62f);
            Vector2 hpBox = big ? new Vector2(150f, 90f) : new Vector2(88f, 48f);
            if (!big)
            {
                namePos = new Vector2(222f, -26f);
            }

            row.Face = CreateMonsterFace(parent, "Hud_Face" + slot, 0, slot, anchor, origin + facePos, face);
            row.Fill = CreateStickerBar(parent, anchor, origin + barPos, barSize, PlayerColor(slot), "Hud_Health" + slot, out row.Chip);

            row.Name = CreateStickerText(parent, string.Empty, big ? 42 : 33, anchor, origin + namePos, nameBox);
            row.Name.alignment = TextAnchor.MiddleLeft;
            row.Name.name = "Hud_Name" + slot;
            FitToBox(row.Name, 20);
            row.Hp = CreateStickerText(parent, string.Empty, big ? 63 : 34, anchor, origin + hpPos, hpBox);
            row.Hp.alignment = TextAnchor.MiddleLeft;
            row.Hp.name = "Hud_Hp" + slot;
            FitToBox(row.Hp, 28);

            // A star for each round of the set won, after the name (draft 1). Placed when shown.
            float star = big ? 40f : 28f;
            row.StarStart = origin + namePos + new Vector2((-nameBox.x * 0.5f) + (star * 0.75f), 0f);
            row.NameWidth = nameBox.x;
            row.StarStep = star + 3f;
            for (int i = 0; i < MaxSetPips; i++)
            {
                row.Stars[i] = CreateIcon(parent, "Hud_SetPip" + slot + "_" + i, UiArt.Get("icon-star"), anchor, row.StarStart, new Vector2(star, star), Color.white);
                row.Stars[i].gameObject.SetActive(false);
            }

            // Rage (story 086): a red pill, under the big bar with its seconds, on the face of a small row.
            Vector2 ragePos = big ? new Vector2(265f, -160f) : new Vector2(43.5f, -84f);
            Vector2 rageSize = big ? new Vector2(210f, 54f) : new Vector2(96f, 30f);
            row.RagePlate = CreateStickerPlate(parent, "Hud_RagePlate" + slot, anchor, origin + ragePos, rageSize, BrightRed, PillRound(rageSize.y));
            row.RageText = CreateText(row.RagePlate.transform, Strings.Rage, big ? 32 : 19, StickerCream, Center, new Vector2(0f, 1f), rageSize - new Vector2(10f, 6f), false);
            row.RageText.name = "Hud_Rage" + slot;
            FitToBox(row.RageText, 14);
            row.RagePlate.gameObject.SetActive(false);

            // Unseen: the place the words are fitted to, kept for the screens that measure it.
            row.NamePlate = CreatePlate(parent, "Hud_NamePlate" + slot, anchor, origin + namePos, nameBox, Color.clear);
            row.HpPlate = CreatePlate(parent, "Hud_HpPlate" + slot, anchor, origin + hpPos, hpBox, Color.clear);
            row.Root.SetActive(false);
            return row;
        }

        /// <summary>
        /// Shows each player's row and fills it: the big one for the player at this screen, a small
        /// one in the stack for every other, in the order of their seats.
        /// </summary>
        void UpdateHudRows(in Snapshot snapshot)
        {
            int count = snapshot.MonsterCount;
            int local = View.LocalSlot;
            float maxHealth = Flow.Config.MaxHealth;
            float scale = _root.lossyScale.x;
            int place = 0;
            for (int slot = 0; slot < NetProtocol.MaxPlayers; slot++)
            {
                bool shown = slot < count;
                bool big = slot == local;
                SetActive(_bigRows[slot].Root, shown && big);
                SetActive(_smallRows[slot].Root, shown && !big);
                if (!shown)
                {
                    continue;
                }

                HudRow row = big ? _bigRows[slot] : _smallRows[slot];
                if (!big)
                {
                    row.Box.anchoredPosition = new Vector2(0f, -place * SmallRowStep);
                    place++;
                }

                MonsterSnapshot monster = snapshot.Monster(slot);
                UpdateHealthBar(slot, row.Fill, row.Chip, monster.Health / maxHealth);
                row.Fill.color = PlayerColor(slot);
                bool refit = scale != row.FitScale;
                row.FitScale = scale;
                string name = Flow.DisplayName(slot);
                string tag = big ? Strings.YouTag : string.Empty;
                if (refit || name != row.NameShown || tag != row.TagShown)
                {
                    row.NameShown = name;
                    row.TagShown = tag;
                    row.Name.text = name + tag;
                    FitPlate(row.NamePlate, row.Name, 36f, 10f);
                }

                int hp = Mathf.CeilToInt(monster.Health);
                if (refit || hp != row.HpShown)
                {
                    row.HpShown = hp;
                    row.Hp.text = hp.ToString();
                    FitPlate(row.HpPlate, row.Hp, 40f, 6f);
                }

                // The training ground has no rounds to win.
                int won = Training == null && Flow.Session != null ? Mathf.Min(Flow.Session.Wins(slot), MaxSetPips) : 0;
                float nameEnd = Mathf.Min(DrawnWidth(row.Name), row.NameWidth);
                for (int i = 0; i < MaxSetPips; i++)
                {
                    SetActive(row.Stars[i].gameObject, i < won);
                    if (i < won)
                    {
                        row.Stars[i].rectTransform.anchoredPosition = row.StarStart + new Vector2(nameEnd + (i * row.StarStep), 0f);
                    }
                }

                bool raging = monster.Raging && monster.Health > 0f && snapshot.MatchPhase == MatchPhase.Fighting;
                SetActive(row.RagePlate.gameObject, raging);
                if (raging)
                {
                    // No seconds: it lasts while the health stays low (story 089).
                    row.RageText.text = Strings.Rage;
                }

                int character = View.Monsters[slot].Character;
                int colour = View.ColourOf(slot);
                if (row.Character != character || row.Colour != colour)
                {
                    row.Character = character;
                    row.Colour = colour;
                    SetMonsterFace(row.Face, character, colour);
                }
            }
        }

        /// <summary>
        /// Has every row fit its plates to its words again at the next update: they may have been fitted while the
        /// HUD was put away, as it is on a round's first frame.
        /// </summary>
        void ForgetHudFits()
        {
            for (int slot = 0; slot < NetProtocol.MaxPlayers; slot++)
            {
                _bigRows[slot].FitScale = 0f;
                _smallRows[slot].FitScale = 0f;
            }
        }

        /// <summary>What the HUD says about a seat's rage, or nothing while it does not rage. For tests.</summary>
        public string RageShown(int slot)
        {
            HudRow row = slot == View.LocalSlot ? _bigRows[slot] : _smallRows[slot];
            return row != null && row.RagePlate.gameObject.activeInHierarchy ? row.RageText.text : string.Empty;
        }

        void BuildResult()
        {
            _result = CreateScreen("Result", ResultScrim);
            _resultTitle = CreateRibbon(_result.transform, string.Empty, Center, new Vector2(0f, 366f), 840f);
            _resultSign = _resultTitle.transform.parent.GetComponent<Image>();
            _resultSign.name = "Result_Sign";
            _resultTitle.name = "Result_Title";
            _resultSpark = CreateIcon(_result.transform, "Result_Spark", UiArt.Get("spark"), Center, new Vector2(463f, 444f), new Vector2(105f, 105f), Color.white);

            // Story 051: the middle is left to the winner; the ranking and the experience are in a window
            // of their own (GameUI.ResultDetails.cs). Story 053, the user's call: the foot holds one thing.
            // Between rounds of an open set, the count to the next round on the main action's pink; once
            // the set has its winner, "결과 보기", whose window holds the main menu and the rematch.
            _resultDetailsButton = CreatePlateButton(_result.transform, "Btn_ResultDetails", "icon-trophy", Strings.ResultDetails, 50, Center, ResultFootAt, new Vector2(420f, 184f), OpenResultDetails);
            _nextRoundPlate = CreateStickerPlate(_result.transform, "Result_NextRound", Center, ResultFootAt, new Vector2(460f, 184f), UiPink, PillRound(184f));
            _nextRound = CreateStickerText(_nextRoundPlate.transform, string.Empty, 60, Center, new Vector2(0f, 2f), new Vector2(384f, 140f));
            _nextRound.name = "Result_NextRoundText";
            FitToBox(_nextRound, 28);
            _nextRoundPlate.gameObject.SetActive(false);
            BuildResultDetails();
        }

        /// <summary>The ranking: one cream table, the column heads along its top, a line per player.</summary>
        void BuildResultTable(Transform parent)
        {
            _resultPlate = CreateStickerPlate(parent, "Result_Plate", Center, Vector2.zero, new Vector2(1080f, 500f), StickerCream, 0.5f);
            for (int rule = 0; rule < _resultRules.Length; rule++)
            {
                _resultRules[rule] = CreateBlock(parent, "Rule", Center, Vector2.zero, new Vector2(990f, 4f), StickerRim);
            }

            string[] heads = { Strings.StatHitsHeader, Strings.StatSlapsHeader, Strings.StatDamageHeader };
            for (int head = 0; head < heads.Length; head++)
            {
                _resultHeads[head] = CreateText(parent, heads[head], 33, StickerMuted, Center, new Vector2(ResultColumnX[head], 0f), new Vector2(110f, 48f), false, TextAnchor.MiddleRight);
                _resultHeads[head].name = "Result_Head" + head;
                FitToBox(_resultHeads[head], 22);
            }

            for (int slot = 0; slot < NetProtocol.MaxPlayers; slot++)
            {
                BuildResultRow(parent, slot);
            }
        }

        /// <summary>One player's line of the table: rank, face, name, the "me" tag, stars, and the numbers. Placed by rank when shown.</summary>
        void BuildResultRow(Transform parent, int slot)
        {
            var groupObject = new GameObject("Result_StatsGroup" + slot, typeof(RectTransform));
            groupObject.transform.SetParent(parent, false);
            Stretch(groupObject.GetComponent<RectTransform>(), 0f, 0f);
            _statGroups[slot] = groupObject;
            _resultShown[slot] = new ResultLineShown();

            Image row = CreatePlate(groupObject.transform, "Result_Stats" + slot, Center, Vector2.zero, new Vector2(990f, 93f), Color.clear);
            _resultRows[slot] = row.rectTransform;
            Transform at = row.transform;
            _resultRanks[slot] = CreateText(at, string.Empty, 54, StickerInk, Center, new Vector2(-462f, 0f), new Vector2(66f, 80f), false);
            _resultRanks[slot].name = "Result_Rank" + slot;
            _resultFaces[slot] = CreateMonsterFace(at, "Result_Face" + slot, 0, slot, Center, new Vector2(-377f, 0f), 87f);
            _statChips[slot] = CreateIcon(at, "Result_StatChip" + slot, _outlinedDot, Center, new Vector2(-345f, -30f), new Vector2(30f, 30f), PlayerColor(slot));
            _resultCrowns[slot] = CreateIcon(at, "Result_Crown" + slot, UiArt.Get("icon-crown"), Center, new Vector2(-376f, 46f), new Vector2(60f, 60f), Color.white);
            _resultCrowns[slot].rectTransform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            _statNames[slot] = CreateText(at, string.Empty, 48, StickerInk, Center, new Vector2(-114f, 0f), new Vector2(420f, 70f), false, TextAnchor.MiddleLeft);
            _statNames[slot].name = "Result_StatName" + slot;
            FitToBox(_statNames[slot], 24);
            Text tag = CreateInkTag(at, "Result_You" + slot, Strings.ResultYouTag, 30, Center, Vector2.zero);
            _resultTags[slot] = tag.transform.parent.GetComponent<Image>();
            for (int star = 0; star < MaxSetPips; star++)
            {
                _resultStars[slot][star] = CreateIcon(at, "Result_Star" + slot + "_" + star, UiArt.Get("icon-star"), Center, Vector2.zero, new Vector2(42f, 42f), Color.white);
            }

            for (int column = 0; column < 3; column++)
            {
                _statValues[slot][column] = CreateText(at, string.Empty, 45, StickerInk, Center, new Vector2(ResultColumnX[column], 0f), new Vector2(110f, 70f), false, TextAnchor.MiddleRight);
                _statValues[slot][column].name = "Result_Stat" + slot + "_" + column;
                FitToBox(_statValues[slot][column], 26);
            }
        }

        /// <summary>Fills the table, one row per player in finishing order: the winner, then the most health left.</summary>
        void RefreshResultTable(in Snapshot snapshot, int count, string score)
        {
            ResultScoreLine = score;

            float height = 21f + 67f + 10f + (count * 93f) + ((count - 1) * 10f) + 18f;
            _resultPlateTop = Mathf.Min(ResultBlocksHighest, (height + ExperienceGap + ExperiencePlateHeight) * 0.5f);
            _resultPlate.rectTransform.sizeDelta = new Vector2(1080f, height);
            _resultPlate.rectTransform.anchoredPosition = new Vector2(0f, _resultPlateTop - (height * 0.5f));
            float headerY = _resultPlateTop - 54.5f;
            for (int head = 0; head < _resultHeads.Length; head++)
            {
                _resultHeads[head].rectTransform.anchoredPosition = new Vector2(ResultColumnX[head], headerY);
            }

            for (int rule = 0; rule < _resultRules.Length; rule++)
            {
                SetActive(_resultRules[rule].gameObject, rule < count);
                _resultRules[rule].rectTransform.anchoredPosition = new Vector2(0f, rule == 0 ? _resultPlateTop - 93f : _resultPlateTop - 196f - (ResultRowStep * (rule - 1)));
            }

            ShowStatPlates(count);
            int[] order = _resultOrder;
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
            }

            for (int i = 1; i < count; i++)
            {
                for (int j = i; j > 0 && ResultBefore(in snapshot, order[j], order[j - 1]); j--)
                {
                    (order[j], order[j - 1]) = (order[j - 1], order[j]);
                }
            }

            for (int rank = 0; rank < count; rank++)
            {
                int slot = order[rank];
                MatchStatLine line = View.Stats.Of(slot);
                ResultLineShown shown = _resultShown[slot];
                _resultRows[slot].anchoredPosition = new Vector2(0f, _resultPlateTop - 144.5f - (ResultRowStep * rank));
                if (shown.Rank != rank)
                {
                    shown.Rank = rank;
                    _resultRanks[slot].text = (rank + 1).ToString();
                }

                int character = View.Monsters[slot].Character;
                int colour = View.ColourOf(slot);
                if (shown.Character != character || shown.Colour != colour)
                {
                    shown.Character = character;
                    shown.Colour = colour;
                    SetMonsterFace(_resultFaces[slot], character, colour);
                }

                _statChips[slot].color = PlayerColor(slot);
                SetActive(_resultCrowns[slot].gameObject, snapshot.Winner == slot);
                _statNames[slot].text = Flow.DisplayName(slot);

                float x = -324f + Mathf.Min(DrawnWidth(_statNames[slot]), 420f) + 14f;
                bool mine = slot == View.LocalSlot;
                SetActive(_resultTags[slot].gameObject, mine);
                if (mine)
                {
                    float width = _resultTags[slot].rectTransform.sizeDelta.x;
                    _resultTags[slot].rectTransform.anchoredPosition = new Vector2(x + (width * 0.5f), 0f);
                    x += width + 12f;
                }

                int won = Flow.Session != null ? Mathf.Min(Flow.Session.Wins(slot), MaxSetPips) : 0;
                for (int star = 0; star < MaxSetPips; star++)
                {
                    SetActive(_resultStars[slot][star].gameObject, star < won);
                    _resultStars[slot][star].rectTransform.anchoredPosition = new Vector2(x + 21f + (star * 46f), 0f);
                }

                if (shown.Hits != line.ThrowHits || shown.Throws != line.Throws)
                {
                    shown.Hits = line.ThrowHits;
                    shown.Throws = line.Throws;
                    _statValues[slot][0].text = string.Format(Strings.StatFractionFormat, line.ThrowHits, line.Throws);
                }

                if (shown.Slaps != line.Slaps)
                {
                    shown.Slaps = line.Slaps;
                    _statValues[slot][1].text = line.Slaps.ToString();
                }

                int damage = Mathf.RoundToInt(line.Damage);
                if (shown.Damage != damage)
                {
                    shown.Damage = damage;
                    _statValues[slot][2].text = damage.ToString();
                }
            }
        }

        /// <summary>True when the score line would read differently from the one last made; remembers what it is made from now.</summary>
        bool ScoreLineChanged(int count, int setWinner)
        {
            bool changed = count != _scoreCount || setWinner != _scoreSetWinner || Flow.Config.RoundsToWinSet != _scoreRounds
                || View.LocalSlot != _scoreLocal || Strings.Language != _scoreLanguage;
            _scoreCount = count;
            _scoreSetWinner = setWinner;
            _scoreRounds = Flow.Config.RoundsToWinSet;
            _scoreLocal = View.LocalSlot;
            _scoreLanguage = Strings.Language;
            for (int slot = 0; slot < count; slot++)
            {
                string name = Flow.DisplayName(slot);
                int wins = Flow.Session.Wins(slot);
                if (name != _scoreNames[slot] || wins != _scoreWins[slot])
                {
                    changed = true;
                    _scoreNames[slot] = name;
                    _scoreWins[slot] = wins;
                }
            }

            return changed;
        }

        bool ResultBefore(in Snapshot snapshot, int a, int b)
        {
            if (snapshot.Winner == a || snapshot.Winner == b)
            {
                return snapshot.Winner == a;
            }

            float healthA = snapshot.Monster(a).Health;
            float healthB = snapshot.Monster(b).Health;
            if (!Mathf.Approximately(healthA, healthB))
            {
                return healthA > healthB;
            }

            return View.Stats.Of(a).Damage > View.Stats.Of(b).Damage;
        }
    }
}
