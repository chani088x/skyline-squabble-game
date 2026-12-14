using SkylineSquabble.App;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Pieces every screen of story 050 shares, drawn the way draft 1 draws them: a monster's face on
    /// its colour disc, cream chips, the ribbon a title rides, ink tags. The plates, borders and
    /// lilac shadows are in <c>GameUI.Hub.cs</c>.
    /// </summary>
    public sealed partial class GameUI
    {
        static readonly string[] MonsterFaces = { "monster-mungchi", "monster-todol", "monster-joreumi", "monster-suyeomi" };

        /// <summary>The kit's discs in the players' colours (pink, green, yellow, blue), in <see cref="SkylineSquabble.Gameplay.PlayerColors"/> order.</summary>
        static readonly string[] ColourDiscs = { "round-pink", "round-green", "round-yellow", "round-blue" };

        /// <summary>
        /// A monster's face on a round disc of a player's colour. <paramref name="character"/> is the
        /// monster (0 Mungchi, 1 Todol, 2 Joreumi, 3 Suyeomi) and <paramref name="colour"/> the player's
        /// colour (0 pink, 1 green, 2 yellow, 3 blue). Returns the disc; repaint it with <see cref="SetMonsterFace"/>.
        /// </summary>
        Image CreateMonsterFace(Transform parent, string objectName, int character, int colour, Vector2 anchor, Vector2 position, float size)
        {
            Image disc = CreateIcon(parent, objectName, UiArt.Get(ColourDiscs[0]), anchor, position, new Vector2(size, size), Color.white);
            disc.preserveAspect = true;

            // The kit's disc carries its shadow down and right, so the face sits a little up and left.
            Image face = CreateIcon(disc.transform, "Face", UiArt.Get(MonsterFaces[0]), Center, new Vector2(-size * 0.02f, size * 0.05f), new Vector2(size * 0.74f, size * 0.74f), Color.white);
            face.preserveAspect = true;
            SetMonsterFace(disc, character, colour);
            return disc;
        }

        /// <summary>Repaints a face made by <see cref="CreateMonsterFace"/>.</summary>
        static void SetMonsterFace(Image disc, int character, int colour)
        {
            disc.sprite = UiArt.Get(ColourDiscs[Mathf.Clamp(colour, 0, ColourDiscs.Length - 1)]);
            disc.transform.Find("Face").GetComponent<Image>().sprite = UiArt.Get(MonsterFaces[Mathf.Clamp(character, 0, MonsterFaces.Length - 1)]);
        }

        /// <summary>
        /// A chip: a cream pill with an ink border and dark lettering, for one choice of a set or a
        /// small action. <see cref="SetChipOn"/> paints the chosen one ink with cream lettering.
        /// </summary>
        Button CreateChip(Transform parent, string objectName, string label, int labelSize, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            Image face = CreateStickerPlate(parent, objectName, anchor, position, size, StickerCream, PillRound(size.y));
            face.raycastTarget = true;
            Shadow drop = face.GetComponent<Shadow>();
            drop.effectDistance = StickerDrop * 0.6f;
            var button = face.gameObject.AddComponent<Button>();
            FinishStickerButton(button, face);
            WireButton(button, onClick);
            Text text = CreateText(face.transform, label, labelSize, StickerInk, Center, Vector2.zero, new Vector2(size.x - 36f, size.y - 8f), false);
            text.name = "Label";
            ShrinkToFit(text, size.x - 40f, 20);
            return button;
        }

        /// <summary>Marks a chip made by <see cref="CreateChip"/> as the chosen one of its set, or not: chosen is the UI's navy (story 052).</summary>
        static void SetChipOn(Button chip, bool on)
        {
            chip.GetComponent<Image>().color = on ? UiNavy : StickerCream;
            chip.transform.Find("Label").GetComponent<Text>().color = on ? StickerCream : StickerInk;
        }

        /// <summary>How tall a title plate is (story 052).</summary>
        const float TitlePlateHeight = 104f;

        /// <summary>
        /// A screen's title on a flat navy pill (story 052, in place of the glossy pink ribbon): no tilt,
        /// as wide as its words and no wider than <paramref name="maxWidth"/>. The plate is the title's
        /// parent, named <paramref name="objectName"/>. Returns the title.
        /// </summary>
        Text CreateTitlePlate(Transform parent, string objectName, string title, Vector2 anchor, Vector2 position, float maxWidth, Color face)
        {
            Image plate = CreatePlate(parent, objectName, anchor, position, new Vector2(maxWidth, TitlePlateHeight), face);
            SetRound(plate, PillRound(TitlePlateHeight));
            AddInkFrame(plate);
            AddDrop(plate);
            Text text = CreateText(plate.transform, title, 60, face == UiNavy ? StickerCream : StickerInk, Center, Vector2.zero, new Vector2(maxWidth - 80f, TitlePlateHeight - 16f), false);
            text.name = "Title";
            FitTitle(text, maxWidth);
            return text;
        }

        /// <summary>Makes a title's plate as wide as its words again, after they change.</summary>
        static void FitTitle(Text text, float maxWidth = 900f)
        {
            text.fontSize = 60;
            ShrinkToFit(text, maxWidth - 120f, 32);
            float width = Mathf.Clamp(text.preferredWidth + 120f, 320f, maxWidth);
            var plate = (RectTransform)text.transform.parent;
            plate.sizeDelta = new Vector2(width, TitlePlateHeight);
            text.rectTransform.sizeDelta = new Vector2(width - 60f, TitlePlateHeight - 16f);
        }

        /// <summary>
        /// A screen's title with no board under it (the result, the battle pass, the lobby). Where the
        /// ribbon stood before story 052, its plate now stands where the ribbon's words were.
        /// <paramref name="width"/> is the most the plate may take. Returns the title.
        /// </summary>
        Text CreateRibbon(Transform parent, string title, Vector2 anchor, Vector2 position, float width)
        {
            float oldHeight = width * (RibbonSize.y / RibbonSize.x);
            return CreateTitlePlate(parent, "Ribbon", title, anchor, position + new Vector2(0f, oldHeight * 0.16f), width, UiNavy);
        }

        /// <summary>A small navy tag with cream lettering: "나", "방장", "준비 중". Its width follows the words.</summary>
        Text CreateInkTag(Transform parent, string objectName, string label, int labelSize, Vector2 anchor, Vector2 position)
        {
            float height = labelSize * 1.5f;
            Image face = CreatePlate(parent, objectName, anchor, position, new Vector2(labelSize * 2f, height), UiNavy);
            face.pixelsPerUnitMultiplier = Mathf.Clamp(height / 60f, 0.35f, 1.2f);
            Text text = CreateText(face.transform, label, labelSize, StickerCream, Center, Vector2.zero, new Vector2(600f, height), false);
            text.name = "Label";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            face.rectTransform.sizeDelta = new Vector2(text.preferredWidth + (labelSize * 1.1f), height);
            return text;
        }

        /// <summary>
        /// A plate saying a thing is not in the game yet, in the middle of a screen: the shop and the
        /// battle pass (story 050, the user's choice: the screens are there, the systems are not).
        /// </summary>
        Text CreateComingSoon(Transform parent, Vector2 anchor, Vector2 position)
        {
            // A state, not a reward: on the UI's navy (story 052).
            Image face = CreateStickerPlate(parent, "Tag_ComingSoon", anchor, position, new Vector2(300f, 84f), UiNavy, PillRound(84f));
            return CreateText(face.transform, Strings.ComingSoon, 42, StickerCream, Center, Vector2.zero, new Vector2(270f, 70f), false);
        }
    }
}
