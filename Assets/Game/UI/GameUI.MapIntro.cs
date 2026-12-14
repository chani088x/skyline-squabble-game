using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// What the map's introduction (story 126) puts over the picture before a match's first round: film bars, the
    /// Ferris wheel's name and its one line while the wheel is shown, and, in a game alone, how to skip.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>Where the wheel's card stands over the bottom of the screen, and its two plates on it.</summary>
        const float MapIntroCardY = 236f;
        const float MapIntroNameY = 50f;
        const float MapIntroLineY = -46f;
        const float MapIntroNameWidth = 560f;
        const float MapIntroLineHeight = 68f;
        const float MapIntroLineWidth = 760f;
        const float MapIntroLineMargin = 88f;
        const float MapIntroLineLeast = 320f;

        /// <summary>The card comes in a little large and settles, as the word to go does.</summary>
        const float MapIntroPop = 0.25f;
        const float MapIntroPopRate = 14f;

        /// <summary>A press this soon after the introduction came up does not skip it: it was meant for the screen before.</summary>
        const float MapIntroSkipGuardSeconds = 0.35f;

        GameObject _mapIntro;
        GameObject _mapIntroCard;
        GameObject _mapIntroSkipPlate;
        GameObject _mapIntroSkip;
        float _mapIntroAge;
        float _mapIntroCardAge;

        /// <summary>True while the map's introduction is on this screen: the HUD waits for the countdown after it.</summary>
        public bool MapIntroShowing => Flow.State == AppState.InSession && View.MatchShown && View.MapIntroLeft > 0f;

        void BuildMapIntro()
        {
            _mapIntro = CreateScreen("MapIntroScreen", Color.clear);
            foreach (float edge in new[] { 0f, 1f })
            {
                var bar = new GameObject(edge > 0.5f ? "MapIntro_BarTop" : "MapIntro_BarBottom", typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(_mapIntro.transform, false);
                var rect = (RectTransform)bar.transform;
                rect.anchorMin = new Vector2(0f, edge);
                rect.anchorMax = new Vector2(1f, edge);
                rect.pivot = new Vector2(0.5f, edge);
                rect.sizeDelta = new Vector2(0f, FilmBarHeight);
                bar.GetComponent<Image>().color = Color.black;
                bar.GetComponent<Image>().raycastTarget = false;
            }

            // The wheel's card: its name on the navy pill every title stands on, and its one line on a cream plate
            // as wide as the words.
            var card = new GameObject("MapIntro_Card", typeof(RectTransform));
            card.transform.SetParent(_mapIntro.transform, false);
            var cardRect = (RectTransform)card.transform;
            cardRect.anchorMin = new Vector2(0.5f, 0f);
            cardRect.anchorMax = new Vector2(0.5f, 0f);
            cardRect.anchoredPosition = new Vector2(0f, MapIntroCardY);
            cardRect.sizeDelta = Vector2.zero;
            _mapIntroCard = card;
            CreateTitlePlate(card.transform, "MapIntro_NamePlate", Strings.WheelName, Center, new Vector2(0f, MapIntroNameY), MapIntroNameWidth, UiNavy);
            Image linePlate = CreateStickerPlate(card.transform, "MapIntro_LinePlate", Center, new Vector2(0f, MapIntroLineY), new Vector2(MapIntroLineWidth, MapIntroLineHeight), StickerCream, PillRound(MapIntroLineHeight));
            Text line = CreateText(card.transform, Strings.WheelIntroLine, 36, StickerInk, Center, new Vector2(0f, MapIntroLineY + 1f), new Vector2(MapIntroLineWidth - MapIntroLineMargin, MapIntroLineHeight - 12f), false);
            line.name = "MapIntro_Line";
            float lineWidth = Mathf.Clamp(line.preferredWidth + MapIntroLineMargin, MapIntroLineLeast, MapIntroLineWidth);
            linePlate.rectTransform.sizeDelta = new Vector2(lineWidth, MapIntroLineHeight);
            line.rectTransform.sizeDelta = new Vector2(lineWidth - (MapIntroLineMargin * 0.5f), MapIntroLineHeight - 12f);
            FitToBox(line, 22);
            card.SetActive(false);

            // Where the opening's own way to skip stands. On a phone there is no key to name: a tap skips.
            _mapIntroSkipPlate = CreatePanel(_mapIntro.transform, "MapIntro_SkipPlate", new Vector2(1f, 0f), new Vector2(-170f, 54f), new Vector2(260f, 52f), Tone.Secondary).gameObject;
            string skipLine = TouchActive ? Strings.Skip : string.Format(Strings.SkipHintFormat, "Space");
            Text skip = CreateText(_mapIntro.transform, skipLine, 28, StickerInk, new Vector2(1f, 0f), new Vector2(-170f, 54f), new Vector2(236f, 40f), false);
            skip.name = "MapIntro_Skip";
            FitToBox(skip, 20);
            _mapIntroSkip = skip.gameObject;
            _mapIntro.SetActive(false);
        }

        void UpdateMapIntro()
        {
            // The pause is over the city alone, as it is in a round.
            if (!MapIntroShowing || SettingsOpen)
            {
                SetActive(_mapIntro, false);
                _mapIntroAge = 0f;
                _mapIntroCardAge = 0f;
                return;
            }

            SetActive(_mapIntro, true);
            _mapIntroAge += Time.unscaledDeltaTime;
            bool wheel = View.MapIntroShot == MapIntroShot.Gimmick;
            SetActive(_mapIntroCard, wheel);
            _mapIntroCardAge = wheel ? _mapIntroCardAge + Time.unscaledDeltaTime : 0f;
            float pop = SignMotion.Reduced ? 1f : 1f + (MapIntroPop * Mathf.Exp(-_mapIntroCardAge * MapIntroPopRate));
            _mapIntroCard.transform.localScale = new Vector3(pop, pop, 1f);

            // In a room nobody skips: everyone sees the same length and the count begins together.
            bool skippable = Flow.MapIntroSkippable;
            SetActive(_mapIntroSkipPlate, skippable);
            SetActive(_mapIntroSkip, skippable);
            if (skippable && _mapIntroAge >= MapIntroSkipGuardSeconds && !AppSession.Current.Covered && MapIntroSkipPressed())
            {
                Flow.SkipMapIntro();
            }
        }

        /// <summary>Any key but Esc, which is the pause; a click; a tap; one of a pad's four face buttons.</summary>
        static bool MapIntroSkipPressed()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            Touchscreen touch = Touchscreen.current;
            Gamepad pad = Gamepad.current;
            return (keyboard != null && keyboard.anyKey.wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame)
                || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
                || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame));
        }
    }
}
