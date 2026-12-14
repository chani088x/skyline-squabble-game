using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// How a game against the AI is played (2026-11-28 improvements, phases 4 and 5): how many
    /// monsters (two to four, the AI playing all but the player's), how well the AI plays, and the
    /// rules. The white plate at the end of the "alone" line says the choice and opens this board;
    /// the line itself starts a game with it.
    /// </summary>
    public sealed partial class GameUI
    {
        GameObject _soloSetup;
        Text _soloPlayersLabel;
        Text _soloDifficultyLabel;
        Text _soloRuleLabel;
        Text _soloMapLabel;

        bool SoloSetupOpen => _soloSetup != null && _soloSetup.activeSelf;

        void BuildSoloSetup()
        {
            _soloSetup = CreateScreen("SoloSetup", Scrim);
            Transform card = CreateBoard(_soloSetup, "SoloSetupCard", new Vector2(1000f, 620f), Strings.PlaySingle, out Text _, dialog: true);
            const float x = -330f;
            _soloPlayersLabel = CreateChoiceRow(card, Strings.LobbyPlayers, "SoloPlayers", 120f, () => StepSolo(0, -1), () => StepSolo(0, 1), x);
            _soloDifficultyLabel = CreateChoiceRow(card, Strings.SoloDifficulty, "Difficulty", 10f, () => StepSolo(1, -1), () => StepSolo(1, 1), x);

            // The map (story 080): one of the maps, or any at random.
            _soloMapLabel = CreateChoiceRow(card, Strings.MapLabel, "SoloMap", -100f, () => StepMap(-1), () => StepMap(1), x);
            // The rules row (an item game) waits for its design (user, 2026-11-28): it is not built yet.
            CreateButton(card, "Btn_CloseSoloSetup", Strings.SettingClose, Tone.Secondary, new Vector2(-210f, -220f), new Vector2(340f, 84f), CloseSoloSetup);
            CreateButton(card, "Btn_SoloStart", Strings.Select, Tone.Primary, new Vector2(210f, -220f), new Vector2(340f, 84f), StartFromSoloSetup);
            _soloSetup.SetActive(false);
        }

        void OpenSoloSetup()
        {
            RefreshSoloSetup();
            RefreshMapChoice();
            _soloSetup.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseSoloSetup()
        {
            Flow.Settings.Save();
            _soloSetup.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
            RefreshDifficulty();
        }

        void StartFromSoloSetup()
        {
            Flow.Settings.Save();
            _soloSetup.SetActive(false);
            RefreshDifficulty();
            Flow.StartSingle();
        }

        /// <summary>Steps the map choice, the solo set-up's and the room's alike (story 080).</summary>
        void StepMap(int direction)
        {
            Flow.Settings.MapChoice = MapChoice.Step(Flow.Settings.MapChoice, Flow.Config.MapCount, direction);
            Flow.Settings.Save();
            RefreshMapChoice();
            Audio.Play(AudioDirector.Cue.UiToggle);
        }

        void RefreshMapChoice()
        {
            string name = Strings.MapChoiceName(Flow.Config, Flow.Settings.MapChoice);
            if (_soloMapLabel != null)
            {
                _soloMapLabel.text = name;
            }

            if (_roomMapLabel != null)
            {
                _roomMapLabel.text = name;
            }
        }

        void StepSolo(int part, int direction)
        {
            GameSettings settings = Flow.Settings;
            if (part == 0)
            {
                int span = NetProtocol.MaxPlayers - GameSimulation.MonsterCount + 1;
                settings.SoloPlayers = GameSimulation.MonsterCount + Wrap(settings.SoloPlayers - GameSimulation.MonsterCount + direction, span);
            }
            else if (part == 1)
            {
                settings.Difficulty = Wrap(settings.Difficulty + direction, GameConfig.DifficultyCount);
            }
            else
            {
                settings.ItemRule = !settings.ItemRule;
            }

            settings.Save();
            RefreshSoloSetup();
            RefreshDifficulty();
        }

        void RefreshSoloSetup()
        {
            GameSettings settings = Flow.Settings;
            _soloPlayersLabel.text = string.Format(Strings.LobbyPlayersFormat, settings.SoloPlayers);
            _soloDifficultyLabel.text = DifficultyName(settings.Difficulty);
            if (_soloRuleLabel != null)
            {
                _soloRuleLabel.text = settings.ItemRule ? Strings.RuleItems : Strings.RuleStandard;
            }
        }

        static string DifficultyName(int level)
        {
            return level <= 0 ? Strings.DifficultyEasy : level == 1 ? Strings.DifficultyNormal : Strings.DifficultyHard;
        }
    }
}
