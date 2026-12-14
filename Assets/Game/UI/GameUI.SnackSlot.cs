using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The snack slot of a match's HUD (story 127): one of the training ground's slots, with the picture of the snack
    /// in the pouch, what it heals and the control that eats it. With no snack the slot stays and its picture is
    /// pale. Where it stands and which picture it shows are <see cref="SnackSlot"/>'s.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>The slot's picture and words, measured from its middle as the training ground's slots are.</summary>
        static readonly Vector2 SnackIconPlace = new Vector2(-8f, 8f);
        static readonly Vector2 SnackIconSize = new Vector2(70f, 70f);
        static readonly Vector2 SnackHealPlace = new Vector2(19f, 33f);
        static readonly Vector2 SnackHealSize = new Vector2(58f, 30f);
        static readonly Vector2 SnackKeyPlace = new Vector2(0f, -38f);
        static readonly Vector2 SnackKeySize = new Vector2(100f, 30f);

        /// <summary>How much of the picture is left with no snack in the pouch.</summary>
        static readonly Color SnackPale = new Color(1f, 1f, 1f, 0.3f);

        GameObject _snackSlot;
        Image _snackIcon;
        Text _snackKey;
        int _snackShown = int.MinValue;
        string _snackKeyShown;

        void BuildSnackSlot()
        {
            bool touch = TouchActive;
            _snackSlot = new GameObject("Hud_SnackSlot", typeof(RectTransform));
            _snackSlot.transform.SetParent(_hud.transform, false);
            var side = new Vector2(SnackSlot.Side, SnackSlot.Side);
            Place((RectTransform)_snackSlot.transform, SnackSlot.AnchorOf(touch), SnackSlot.PlaceOf(touch), side);
            CreatePanel(_snackSlot.transform, "Hud_SnackSlotPlate", Center, Vector2.zero, side, Tone.Secondary);

            // A picture first, as in the training ground's slots: what it heals in its corner, the control under it.
            _snackIcon = CreateIcon(_snackSlot.transform, "Hud_SnackIcon", UiArt.Get(SnackSlot.PictureOf(MonsterState.NoItem)), Center, SnackIconPlace, SnackIconSize, SnackPale);
            _snackIcon.preserveAspect = true;
            _pouchLabel = CreateText(_snackSlot.transform, string.Format(Strings.PouchSnackFormat, 0), 26, StickerInk, Center, SnackHealPlace, SnackHealSize, false);
            _pouchLabel.name = "Hud_Pouch";
            FitToBox(_pouchLabel, 20);
            _snackKey = CreateText(_snackSlot.transform, string.Empty, 24, StickerInk, Center, SnackKeyPlace, SnackKeySize, false);
            _snackKey.name = "Hud_SnackKey";
            FitToBox(_snackKey, 14);
            _pouchLabel.gameObject.SetActive(false);
            _snackKey.gameObject.SetActive(false);
            _snackSlot.SetActive(false);
        }

        void UpdateSnackSlot(in MonsterSnapshot me)
        {
            // The training ground has three slots of its own; its tutorial hides them, and a snack picked up there is
            // in the pouch as in a match. Watching another monster, there is nothing of one's own to show.
            bool shown = (Training == null || Flow.TutorialScene) && !_watching;
            SetActive(_snackSlot, shown);
            if (!shown)
            {
                return;
            }

            bool held = me.Pouch != MonsterState.NoItem;
            if (me.Pouch != _snackShown)
            {
                _snackShown = me.Pouch;
                _snackIcon.sprite = UiArt.Get(SnackSlot.PictureOf(me.Pouch));
                _snackIcon.color = held ? Color.white : SnackPale;
            }

            SetActive(_pouchLabel.gameObject, held);
            SetActive(_snackKey.gameObject, held);
            if (!held)
            {
                return;
            }

            float[] heals = Flow.Config.SnackHeals;
            int heal = Mathf.RoundToInt(me.Pouch < heals.Length ? heals[me.Pouch] : 0f);
            string format = Strings.PouchSnackFormat;
            if (heal != _pouchShown || format != _pouchFormat)
            {
                _pouchShown = heal;
                _pouchFormat = format;
                _pouchLabel.text = string.Format(format, heal);
            }

            // The control changes with what is in the player's hands: a key, a pad's button, the controller's button.
            string key = string.Format(Strings.KeyCapFormat, Flow.LocalInput.UseItemLabel);
            if (key != _snackKeyShown)
            {
                _snackKeyShown = key;
                _snackKey.text = key;
            }
        }
    }
}
