using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The first-run tutorial's screen (story 079): a card under the clock with the step's short name, how far
    /// along it is, and the control for this device (keys as keycaps on a keyboard, the pad's coloured buttons,
    /// a name tag on a touch screen); an arrow over the HUD part, the touch button or the thing on the ground the
    /// step is about; a skip button. The everyday screen explains nothing (the UI principles); this is the one
    /// place that names things, in short tags only.
    /// The card stays cream (story 125): what shows a step done is its control, green while it is used and all of it
    /// green once the step is done, or a green check beside the name on a card with no control.
    /// </summary>
    public sealed partial class GameUI
    {
        const int TutorialGlyphSlots = 4;

        // The arrow over a thing on the ground (story 125), in the canvas's units: how far over the thing's top it
        // sits, how far inside the screen's edge it stays when the thing is off the screen, and how far it bobs.
        const float ItemArrowLift = 70f;
        const float ItemArrowMargin = 110f;
        const float ItemArrowBob = 10f;
        const float ItemArrowClearance = 56f;

        // The check beside the name of a card with no control: its size, and its gap from the name.
        const float TutorialCheckSize = 56f;
        const float TutorialCheckGap = 22f;
        const float TutorialNameHeight = 38f;

        /// <summary>Where the name stands on a card that shows no control: in the card's middle.</summary>
        const float TutorialNameAloneHeight = 0f;

        static readonly Color PadA = new Color32(0x5B, 0xC2, 0x6B, 0xFF);
        static readonly Color PadB = new Color32(0xF2, 0x5C, 0x5C, 0xFF);
        static readonly Color PadX = new Color32(0x4F, 0x8F, 0xF2, 0xFF);
        static readonly Color PadY = new Color32(0xF2, 0xC1, 0x4E, 0xFF);
        static readonly Color PadGrey = new Color32(0x8C, 0x8A, 0xA0, 0xFF);

        enum GlyphShape
        {
            Key,
            PadButton,
            Pill
        }

        /// <summary>What lights a glyph: the control of a function held down, a stick pushed to move, the view being turned.</summary>
        enum GlyphUse
        {
            Slot,
            Stick,
            Turn
        }

        RectTransform _tutorialRoot;
        Image _tutorialCard;
        Text _tutorialName;
        Text _tutorialProgress;
        Image _tutorialArrow;
        Image _tutorialCheck;
        GameObject _tutorialSkip;
        readonly Image[] _tutorialGlyphs = new Image[TutorialGlyphSlots];
        readonly Text[] _tutorialGlyphTexts = new Text[TutorialGlyphSlots];
        readonly Dictionary<string, RectTransform> _tutorialTargets = new Dictionary<string, RectTransform>();
        readonly List<(string label, GlyphShape shape, Color colour, GlyphUse use, RebindSlot slot)> _glyphScratch = new List<(string, GlyphShape, Color, GlyphUse, RebindSlot)>(4);
        readonly float[] _glyphWidths = new float[TutorialGlyphSlots];
        static readonly RebindSlot[] MoveKeys = { RebindSlot.Forward, RebindSlot.Left, RebindSlot.Back, RebindSlot.Right };

        // Which glyphs are lit and since when, for the card they belong to (a step's index; the last card is one past them).
        readonly bool[] _glyphLit = new bool[TutorialGlyphSlots];
        readonly float[] _glyphLitAt = new float[TutorialGlyphSlots];
        int _glyphCard = -1;
        float _checkShownAt = -1f;
        float _tutorialNameHeight = TutorialNameHeight;

        // The card's count as shown, and the health bar's name for the seat it was looked up for.
        int _tutorialProgressShown = -1;
        int _tutorialProgressCount = -1;
        string _tutorialProgressFormat;
        int _healthTargetSlot = -1;
        string _healthTargetName;

        /// <summary>The card's step name as shown, or empty when the tutorial is not on the screen. For tests.</summary>
        public string TutorialCardText => _tutorialRoot != null && _tutorialRoot.gameObject.activeSelf ? _tutorialName.text : string.Empty;

        /// <summary>The card's "step / steps" as shown. For tests.</summary>
        public string TutorialProgressText => _tutorialProgress != null ? _tutorialProgress.text : string.Empty;

        /// <summary>The card's own colour. For tests.</summary>
        public Color TutorialCardColour => _tutorialCard != null ? _tutorialCard.color : Color.clear;

        /// <summary>The glyphs the card shows now, joined with spaces. For tests.</summary>
        public string TutorialGlyphText => JoinGlyphs(false);

        /// <summary>The glyphs lit green now, joined with spaces. For tests.</summary>
        public string TutorialLitText => JoinGlyphs(true);

        /// <summary>True while the check beside the card's name shows. For tests.</summary>
        public bool TutorialCheckShown => _tutorialCheck != null && _tutorialCheck.gameObject.activeInHierarchy;

        /// <summary>The part the arrow points at, or null. For tests.</summary>
        public RectTransform TutorialPointedAt { get; private set; }

        /// <summary>True while the arrow is for a thing on the ground, and then whether it sits over the thing itself (not at the screen's edge). For tests.</summary>
        public bool TutorialItemPointed { get; private set; }
        public bool TutorialArrowOnItem { get; private set; }

        /// <summary>Where the arrow is, from the screen's middle in the canvas's units, and its turn (0 points up, 180 down). For tests.</summary>
        public Vector2 TutorialArrowAt => _tutorialArrow != null ? _tutorialArrow.rectTransform.anchoredPosition : Vector2.zero;
        public float TutorialArrowDegrees { get; private set; }

        string JoinGlyphs(bool litOnly)
        {
            var shown = new List<string>(TutorialGlyphSlots);
            for (int i = 0; i < TutorialGlyphSlots; i++)
            {
                if (_tutorialGlyphs[i] != null && _tutorialGlyphs[i].gameObject.activeInHierarchy && (!litOnly || _glyphLit[i]))
                {
                    shown.Add(_tutorialGlyphTexts[i].text);
                }
            }

            return string.Join(" ", shown);
        }

        void BuildTutorial()
        {
            var rootObject = new GameObject("Tutorial", typeof(RectTransform));
            rootObject.transform.SetParent(_hud.transform, false);
            _tutorialRoot = rootObject.GetComponent<RectTransform>();
            _tutorialRoot.anchorMin = Vector2.zero;
            _tutorialRoot.anchorMax = Vector2.one;
            _tutorialRoot.offsetMin = Vector2.zero;
            _tutorialRoot.offsetMax = Vector2.zero;

            _tutorialCard = CreateStickerPlate(_tutorialRoot, "Tutorial_Card", Center, new Vector2(0f, 228f), new Vector2(620f, 190f), StickerCream, 1f);
            _tutorialName = CreateText(_tutorialCard.transform, string.Empty, 64, StickerInk, Center, new Vector2(0f, TutorialNameHeight), new Vector2(560f, 84f), false);
            _tutorialName.name = "Tutorial_Name";
            FitToBox(_tutorialName, 34);
            _tutorialProgress = CreateText(_tutorialCard.transform, string.Empty, 26, StickerMuted, Center, new Vector2(250f, 68f), new Vector2(100f, 34f), false);
            _tutorialProgress.name = "Tutorial_Progress";
            for (int i = 0; i < TutorialGlyphSlots; i++)
            {
                _tutorialGlyphs[i] = CreateStickerPlate(_tutorialCard.transform, "Tutorial_Glyph" + i, Center, new Vector2(0f, -42f), new Vector2(80f, 72f), StickerCream, 0.5f);
                _tutorialGlyphTexts[i] = CreateText(_tutorialGlyphs[i].transform, string.Empty, 34, StickerInk, Center, Vector2.zero, new Vector2(240f, 60f), false);
                _tutorialGlyphTexts[i].raycastTarget = false;
                _tutorialGlyphs[i].gameObject.SetActive(false);
            }

            // The check of a card with no control (story 125): the task list's check circle, always ticked, in the
            // green the keys light in.
            Image checkFace = CreateCheck(_tutorialCard.transform, Center, new Vector2(0f, TutorialNameHeight), TutorialCheckSize);
            checkFace.color = BrightGreen;
            checkFace.transform.Find("Tick").GetComponent<Image>().enabled = true;
            _tutorialCheck = checkFace.transform.parent.GetComponent<Image>();
            _tutorialCheck.name = "Tutorial_Check";
            _tutorialCheck.raycastTarget = false;
            _tutorialCheck.gameObject.SetActive(false);

            _tutorialArrow = CreateIcon(_tutorialRoot, "Tutorial_Arrow", CreateArrowSprite(128), Center, Vector2.zero, new Vector2(96f, 96f), BrightYellow);
            _tutorialArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, TutorialPointer.Down);
            _tutorialArrow.raycastTarget = false;
            _tutorialArrow.gameObject.SetActive(false);

            // On a touch screen it is tapped here; with a locked mouse or a pad, pausing offers it.
            Button skip = CreateButton(_tutorialRoot, "Btn_TutorialSkip", Strings.TutorialSkip, Tone.Secondary, new Vector2(800f, 250f), new Vector2(220f, 76f), () => Flow.Tutorial?.Skip());
            skip.GetComponent<SignMotion>().SwapFace = null;
            _tutorialSkip = skip.gameObject;
            _tutorialRoot.gameObject.SetActive(false);
        }

        void UpdateTutorial()
        {
            if (_tutorialRoot == null)
            {
                return;
            }

            TutorialDirector tutorial = Flow.Tutorial;
            bool shown = tutorial != null && tutorial.Active && Flow.State == AppState.InSession && View.HasSnapshot
                && View.Latest.MatchPhase == SkylineSquabble.Gameplay.MatchPhase.Fighting && tutorial.Progress != null;
            SetActive(_tutorialRoot.gameObject, shown);
            if (!shown)
            {
                _glyphCard = -1;
                return;
            }

            SetActive(_tutorialSkip, Flow.LocalInput.TouchMode);

            // Over the touch controls, which are made after it: the arrow must not go under a button.
            if (_tutorialRoot.GetSiblingIndex() != _tutorialRoot.parent.childCount - 1)
            {
                _tutorialRoot.SetAsLastSibling();
            }

            TutorialProgress progress = tutorial.Progress;
            int count = TutorialProgress.Order.Length;
            bool last = tutorial.Ending || progress.Finished;

            // A new card starts with nothing lit, so what is held as it comes up lights (and pops) afresh.
            int card = last ? count : progress.Index;
            if (card != _glyphCard)
            {
                _glyphCard = card;
                System.Array.Clear(_glyphLit, 0, _glyphLit.Length);
                _checkShownAt = -1f;
            }

            if (last)
            {
                _tutorialName.text = Strings.TutorialDone;
                ShowTutorialProgress(count, count);
                _glyphScratch.Clear();
                ShowGlyphs(false);
                ShowTutorialCheck(true);
                PointAt(null);
                return;
            }

            TutorialStep step = progress.Current;
            _tutorialName.text = Strings.TutorialStepName(step);
            ShowTutorialProgress(progress.Index + 1, count);
            GlyphsFor(TutorialProgress.ControlOf(step));
            ShowGlyphs(progress.Done);
            ShowTutorialCheck(progress.Done && TutorialProgress.ShowsCheck(step));
            if (tutorial.TryGetPointedItem(out GroundItem item))
            {
                PointAtItem(item);
            }
            else
            {
                PointAt(progress.Done ? null : TargetOf(step));
            }
        }

        /// <summary>The card's "step / steps", made again only when a number or the words change.</summary>
        void ShowTutorialProgress(int step, int count)
        {
            string format = Strings.TutorialProgressFormat;
            if (step != _tutorialProgressShown || count != _tutorialProgressCount || format != _tutorialProgressFormat)
            {
                _tutorialProgressShown = step;
                _tutorialProgressCount = count;
                _tutorialProgressFormat = format;
                _tutorialProgress.text = string.Format(format, step, count);
            }
        }

        /// <summary>The control for this device, as the card shows it, and what lights each of its pictures.</summary>
        void GlyphsFor(TutorialControl control)
        {
            _glyphScratch.Clear();
            LocalPlayerInput input = Flow.LocalInput;
            if (control == TutorialControl.None)
            {
                return;
            }

            GlyphUse use = control == TutorialControl.Move ? GlyphUse.Stick : control == TutorialControl.Look ? GlyphUse.Turn : GlyphUse.Slot;
            RebindSlot slot = SlotOf(control);
            if (input.TouchMode)
            {
                string tag = control == TutorialControl.Move ? Strings.TutorialStickZone
                    : control == TutorialControl.Look ? Strings.TutorialDrag
                    : input.PromptLabel(slot);
                _glyphScratch.Add((tag, GlyphShape.Pill, StickerCream, use, slot));
                return;
            }

            if (input.UsingGamepad)
            {
                switch (control)
                {
                    case TutorialControl.Move: _glyphScratch.Add((Strings.TutorialLeftStick, GlyphShape.Pill, StickerCream, use, slot)); break;
                    case TutorialControl.Look: _glyphScratch.Add((Strings.TutorialRightStick, GlyphShape.Pill, StickerCream, use, slot)); break;
                    case TutorialControl.Jump: _glyphScratch.Add((Strings.PadJump, GlyphShape.PadButton, PadA, use, slot)); break;
                    case TutorialControl.Dash: _glyphScratch.Add((Strings.PadDash, GlyphShape.PadButton, PadX, use, slot)); break;
                    case TutorialControl.Drop: _glyphScratch.Add((Strings.PadCancel, GlyphShape.PadButton, PadB, use, slot)); break;
                    case TutorialControl.Action: _glyphScratch.Add((Strings.PadAction, GlyphShape.PadButton, PadGrey, use, slot)); break;
                    case TutorialControl.Slap: _glyphScratch.Add((Strings.PadSlap, GlyphShape.Pill, PadGrey, use, slot)); break;
                    default: _glyphScratch.Add((Strings.PadUseItem, GlyphShape.Pill, PadY, use, slot)); break;
                }

                return;
            }

            switch (control)
            {
                case TutorialControl.Move:
                    // On a keyboard each of the four keys lights by itself.
                    foreach (RebindSlot way in MoveKeys)
                    {
                        _glyphScratch.Add((input.KeyLabel(way), GlyphShape.Key, StickerCream, GlyphUse.Slot, way));
                    }

                    break;

                case TutorialControl.Look:
                    _glyphScratch.Add((Strings.TutorialMouse, GlyphShape.Pill, StickerCream, use, slot));
                    break;

                default:
                    _glyphScratch.Add((input.KeyLabel(slot), GlyphShape.Key, StickerCream, use, slot));
                    break;
            }
        }

        static RebindSlot SlotOf(TutorialControl control)
        {
            switch (control)
            {
                case TutorialControl.Jump: return RebindSlot.Jump;
                case TutorialControl.Dash: return RebindSlot.Dash;
                case TutorialControl.Eat: return RebindSlot.Eat;
                case TutorialControl.Drop: return RebindSlot.CancelGrab;
                case TutorialControl.Slap: return RebindSlot.Slap;
                default: return RebindSlot.Action;
            }
        }

        /// <summary>True while the player uses what a glyph stands for.</summary>
        bool GlyphInUse(GlyphUse use, RebindSlot slot)
        {
            LocalPlayerInput input = Flow.LocalInput;
            switch (use)
            {
                case GlyphUse.Stick: return input.StickPushed;
                case GlyphUse.Turn: return input.Turning;
                default: return input.Holding(slot);
            }
        }

        /// <summary>
        /// Lays the glyphs out in a row across the card: keycaps square, buttons round, tags as wide as their words.
        /// A glyph is green while its control is used, and all of them once the step is done (story 125); the moment
        /// one lights it is a little bigger (<see cref="TutorialGlow"/>).
        /// </summary>
        void ShowGlyphs(bool done)
        {
            const float Gap = 14f;

            // A card with no control to show has its name in the middle, not over an empty half.
            float nameHeight = _glyphScratch.Count > 0 ? TutorialNameHeight : TutorialNameAloneHeight;
            if (!Mathf.Approximately(_tutorialNameHeight, nameHeight))
            {
                _tutorialNameHeight = nameHeight;
                _tutorialName.rectTransform.anchoredPosition = new Vector2(0f, nameHeight);
            }

            float total = 0f;
            float[] widths = _glyphWidths;
            for (int i = 0; i < _glyphScratch.Count && i < TutorialGlyphSlots; i++)
            {
                (string label, GlyphShape shape, Color _, GlyphUse _, RebindSlot _) = _glyphScratch[i];
                widths[i] = shape == GlyphShape.PadButton ? (label.Length > 1 ? 96f : 72f)
                    : Mathf.Max(72f, 30f + (label.Length * (shape == GlyphShape.Pill ? 30f : 22f)));
                total += widths[i] + (i > 0 ? Gap : 0f);
            }

            float x = -total * 0.5f;
            float now = Time.unscaledTime;
            bool still = Flow.Settings.ReduceMotion;
            for (int i = 0; i < TutorialGlyphSlots; i++)
            {
                bool used = i < _glyphScratch.Count;
                SetActive(_tutorialGlyphs[i].gameObject, used);
                if (!used)
                {
                    _glyphLit[i] = false;
                    continue;
                }

                (string label, GlyphShape shape, Color colour, GlyphUse use, RebindSlot slot) = _glyphScratch[i];
                bool lit = done || GlyphInUse(use, slot);
                if (lit && !_glyphLit[i])
                {
                    _glyphLitAt[i] = now;
                }

                _glyphLit[i] = lit;
                RectTransform rect = _tutorialGlyphs[i].rectTransform;
                rect.sizeDelta = new Vector2(widths[i], 72f);
                rect.anchoredPosition = new Vector2(x + (widths[i] * 0.5f), -42f);
                float scale = lit ? TutorialGlow.Scale(now - _glyphLitAt[i], still) : 1f;
                rect.localScale = new Vector3(scale, scale, 1f);
                _tutorialGlyphs[i].color = lit ? BrightGreen : colour;
                _tutorialGlyphs[i].pixelsPerUnitMultiplier = shape == GlyphShape.PadButton && label.Length == 1 ? 0.3f : 0.5f;
                _tutorialGlyphTexts[i].text = label;
                _tutorialGlyphTexts[i].color = shape == GlyphShape.PadButton && !lit ? Color.white : StickerInk;
                x += widths[i] + Gap;
            }
        }

        /// <summary>The check right of the card's name, for a done step that has no control to light; it comes up like a key lighting.</summary>
        void ShowTutorialCheck(bool shown)
        {
            SetActive(_tutorialCheck.gameObject, shown);
            if (!shown)
            {
                _checkShownAt = -1f;
                return;
            }

            if (_checkShownAt < 0f)
            {
                _checkShownAt = Time.unscaledTime;
            }

            RectTransform rect = _tutorialCheck.rectTransform;
            rect.anchoredPosition = new Vector2((DrawnWidth(_tutorialName) * 0.5f) + TutorialCheckGap + (TutorialCheckSize * 0.5f), _tutorialNameHeight);
            float scale = TutorialGlow.Scale(Time.unscaledTime - _checkShownAt, Flow.Settings.ReduceMotion);
            rect.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>What the arrow points at for a step: the HUD part, or on a touch screen the button.</summary>
        RectTransform TargetOf(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Health:
                {
                    if (_healthTargetSlot != View.LocalSlot)
                    {
                        _healthTargetSlot = View.LocalSlot;
                        _healthTargetName = "Hud_Health" + View.LocalSlot;
                    }

                    RectTransform fill = Target(_healthTargetName);
                    return fill != null && fill.parent != null && fill.parent.parent != null ? (RectTransform)fill.parent.parent : fill;
                }
            }

            if (!Flow.LocalInput.TouchMode)
            {
                return null;
            }

            switch (TutorialProgress.ControlOf(step))
            {
                case TutorialControl.Move: return Target("Touch_StickBase");
                case TutorialControl.Jump: return Target("Touch_Jump");
                case TutorialControl.Dash: return Target("Touch_Dash");
                case TutorialControl.Eat: return Target("Touch_Snack");
                case TutorialControl.Drop: return Target("Touch_Cancel");
                case TutorialControl.Action: return Target("Touch_Action");
                case TutorialControl.Slap: return Target("Touch_Slap");
                default: return null;
            }
        }

        RectTransform Target(string objectName)
        {
            if (!_tutorialTargets.TryGetValue(objectName, out RectTransform found) || found == null)
            {
                found = FindDeep(transform, objectName) as RectTransform;
                _tutorialTargets[objectName] = found;
            }

            return found;
        }

        /// <summary>The arrow bobs just above the part, pointing down at it.</summary>
        void PointAt(RectTransform target)
        {
            bool shown = target != null && target.gameObject.activeInHierarchy;
            TutorialPointedAt = shown ? target : null;
            TutorialItemPointed = false;
            TutorialArrowOnItem = false;
            SetActive(_tutorialArrow.gameObject, shown);
            if (!shown)
            {
                return;
            }

            Vector3 local = _tutorialRoot.InverseTransformPoint(target.TransformPoint(target.rect.center));
            float half = target.rect.height * 0.5f * target.lossyScale.y / Mathf.Max(0.0001f, _tutorialRoot.lossyScale.y);
            float bob = Flow.Settings.ReduceMotion ? 0f : Mathf.Sin(Time.unscaledTime * 5f) * 10f;

            // Above the part, pointing down; under it, pointing up, when there is no room above (the top of the HUD).
            bool above = local.y + half + 120f < _tutorialRoot.rect.height * 0.5f;
            TutorialArrowDegrees = above ? TutorialPointer.Down : 0f;
            _tutorialArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, TutorialArrowDegrees);
            _tutorialArrow.rectTransform.anchoredPosition = new Vector2(local.x, above ? local.y + half + 62f + bob : local.y - half - 62f - bob);
        }

        /// <summary>
        /// The arrow for a thing on the ground (story 125): over its bubble pointing down while it is on the screen,
        /// and at the screen's edge on its side, pointing out, when it is off the screen or behind the view
        /// (<see cref="TutorialPointer"/>). Over a thing it keeps off the card, which is where a thing straight ahead
        /// is seen: there it comes down onto the thing's bubble. It bobs back along the way it points.
        /// </summary>
        void PointAtItem(GroundItem item)
        {
            TutorialPointedAt = null;
            TutorialItemPointed = true;
            SetActive(_tutorialArrow.gameObject, true);
            if (View.GroundItems == null || !View.GroundItems.TryGetTop(item.Id, out Vector3 top))
            {
                // Not drawn yet: where it will float.
                top = new Vector3(item.Position.x, 0f, item.Position.y);
            }

            Vector3 seen = View.MainCamera.WorldToViewportPoint(top);
            TutorialArrowOnItem = TutorialPointer.Place(seen, _tutorialRoot.rect.size, ItemArrowMargin, ItemArrowLift, out Vector2 at, out float degrees);
            float bob = Flow.Settings.ReduceMotion ? 0f : (Mathf.Sin(Time.unscaledTime * 5f) + 1f) * 0.5f * ItemArrowBob;
            if (TutorialArrowOnItem)
            {
                // The bob lifts the arrow, so the room for it is kept under the card as well.
                RectTransform card = _tutorialCard.rectTransform;
                var cardBox = new Rect(card.anchoredPosition - (card.sizeDelta * 0.5f), card.sizeDelta);
                at = TutorialPointer.KeepUnder(at, cardBox, ItemArrowClearance + ItemArrowBob);
            }

            TutorialArrowDegrees = degrees;
            _tutorialArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, degrees);
            _tutorialArrow.rectTransform.anchoredPosition = at - (TutorialPointer.Pointing(degrees) * bob);
        }
    }
}
