using SkylineSquabble.App;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The customise window: the monster to play (2026-11-28 improvements, phase 3), hat and victory
    /// dance, with a live preview. Colour is not chosen here: it tells players apart in a game.
    /// </summary>
    public sealed partial class GameUI
    {
        GameObject _customize;
        Text _characterLabel;
        Text _hatLabel;
        Text _danceLabel;

        bool CustomizeOpen => _customize.activeSelf;

        void BuildCustomize()
        {
            _customize = CreateScreen("Customize", Scrim);
            Transform card = CreateBoard(_customize, "CustomizeCard", new Vector2(WindowWidth, 740f), Strings.CustomizeTitle, out Text _);

            CreatePanel(card, "PreviewFrame", Center, new Vector2(-330f, -58f), new Vector2(500f, 500f), Tone.Chrome);

            // The monster is filmed alone on its podium, from the front (the city's buildings could stand in
            // front of it, or turn it to its back): a sky and a floor of the lobby's colours behind it.
            CreateBlock(card, "Customize_Sky", Center, new Vector2(-330f, -58f), new Vector2(468f, 468f), new Color32(0xBF, 0xE3, 0xF7, 0xFF));
            CreateBlock(card, "Customize_Floor", Center, new Vector2(-330f, -58f - 164f), new Vector2(468f, 140f), new Color32(0xE6, 0xDF, 0xF4, 0xFF));

            var previewObject = new GameObject("Customize_Preview", typeof(RectTransform), typeof(RawImage));
            previewObject.transform.SetParent(card, false);
            Place(previewObject.GetComponent<RectTransform>(), Center, new Vector2(-330f, -58f), new Vector2(468f, 468f));
            var preview = previewObject.GetComponent<RawImage>();
            preview.texture = View.Preview.Texture;
            preview.raycastTarget = false;

            _characterLabel = CreateChoiceRow(card, Strings.LookCharacter, "Character", 110f, () => StepLook(3, -1), () => StepLook(3, 1));
            _hatLabel = CreateChoiceRow(card, Strings.LookHat, "Hat", 0f, () => StepLook(1, -1), () => StepLook(1, 1));
            _danceLabel = CreateChoiceRow(card, Strings.LookDance, "Dance", -110f, () => StepLook(2, -1), () => StepLook(2, 1));
            CreateBackArrow(_customize, "Btn_CloseCustomize", CloseCustomize);
            _customize.SetActive(false);
        }

        /// <summary>One thing to choose: its name, and a white plate showing the choice between two arrows.</summary>
        Text CreateChoiceRow(Transform parent, string label, string key, float y, UnityEngine.Events.UnityAction previous, UnityEngine.Events.UnityAction next, float x = 0f)
        {
            CreateText(parent, label, 34, StickerInk, Center, new Vector2(60f + x, y), new Vector2(180f, 60f), false, TextAnchor.MiddleLeft);
            CreateArrowButton(parent, "Btn_" + key + "Prev", new Vector2(210f + x, y), new Vector2(70f, 70f), 270f, previous);
            CreateArrowButton(parent, "Btn_" + key + "Next", new Vector2(530f + x, y), new Vector2(70f, 70f), 90f, next);
            CreatePanel(parent, "Plate_" + key, Center, new Vector2(370f + x, y), new Vector2(232f, 70f), Tone.Secondary);
            Text value = CreateText(parent, string.Empty, 34, StickerInk, Center, new Vector2(370f + x, y), new Vector2(208f, 56f), false);
            value.name = "Label_" + key;
            FitToBox(value, 22);
            return value;
        }

        void OpenCustomize()
        {
            RefreshCustomize();
            _customize.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
            View.Preview.Show(true);
            View.SetPreviewing(true);
        }

        void CloseCustomize()
        {
            Flow.Settings.Save();
            _customize.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
            View.Preview.Show(false);
            View.SetPreviewing(false);
        }

        void StepLook(int part, int direction)
        {
            GameSettings settings = Flow.Settings;
            if (part == 0)
            {
                settings.LookTint = Wrap(settings.LookTint + direction, NetProtocol.LookTintCount);
            }
            else if (part == 1)
            {
                settings.LookHat = Wrap(settings.LookHat + direction, NetProtocol.LookHatCount);
            }
            else if (part == 3)
            {
                settings.LookCharacter = Wrap(settings.LookCharacter + direction, NetProtocol.LookCharacterCount);
            }
            else
            {
                settings.LookDance = Wrap(settings.LookDance + direction, NetProtocol.LookDanceCount);
            }

            settings.Save();
            View.SetMenuLook(settings.PackedLook);
            RefreshCustomize();

            // Home wears the chosen monster's colour (story 049).
            RefreshHubTheme();
        }

        static int Wrap(int value, int count)
        {
            return ((value % count) + count) % count;
        }

        void RefreshCustomize()
        {
            GameSettings settings = Flow.Settings;
            _characterLabel.text = Strings.CharacterNames[Mathf.Clamp(settings.LookCharacter, 0, Strings.CharacterNames.Length - 1)];

            _hatLabel.text = Strings.HatNames[Mathf.Clamp(settings.LookHat, 0, Strings.HatNames.Length - 1)];
            _danceLabel.text = Strings.DanceNames[Mathf.Clamp(settings.LookDance, 0, Strings.DanceNames.Length - 1)];
        }
    }
}
