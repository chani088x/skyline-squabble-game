using SkylineSquabble.App;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// What the opening cutscene puts over the picture: film bars, the title, and how to skip. When its last
    /// scene stays on as the title's (story 130), the bars slide off and the picture fills the screen.
    /// </summary>
    public sealed partial class GameUI
    {
        const float FilmBarHeight = 108f;

        /// <summary>How long the film bars take to slide off when the film gives way to the title, in seconds.</summary>
        const float FilmBarLiftSeconds = 0.35f;

        GameObject _cutscene;
        GameObject _cutsceneTitle;
        GameObject _cutsceneSkipPlate;
        GameObject _cutsceneSkip;

        /// <summary>The bars, bottom then top.</summary>
        readonly RectTransform[] _filmBars = new RectTransform[2];

        void BuildCutscene()
        {
            if (Flow.Cutscene == null)
            {
                return;
            }

            _cutscene = CreateScreen("CutsceneScreen", Color.clear);
            for (int i = 0; i < _filmBars.Length; i++)
            {
                float edge = i;
                var bar = new GameObject(i == 1 ? "Cutscene_BarTop" : "Cutscene_BarBottom", typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(_cutscene.transform, false);
                var rect = (RectTransform)bar.transform;
                rect.anchorMin = new Vector2(0f, edge);
                rect.anchorMax = new Vector2(1f, edge);
                rect.pivot = new Vector2(0.5f, edge);
                rect.sizeDelta = new Vector2(0f, FilmBarHeight);
                bar.GetComponent<Image>().color = Color.black;
                bar.GetComponent<Image>().raycastTarget = false;
                _filmBars[i] = rect;
            }

            // The title arrives as the logo (story 049), where the title screen's stands (story 130).
            Image logo = CreateIcon(_cutscene.transform, "Cutscene_Title", UiArt.Get("logo"), Center, LogoPlace, LogoSize, Color.white);
            logo.preserveAspect = true;
            logo.rectTransform.localRotation = Quaternion.Euler(0f, 0f, LogoTilt);
            _cutsceneTitle = logo.gameObject;
            _cutsceneSkipPlate = CreatePanel(_cutscene.transform, "Cutscene_SkipPlate", new Vector2(1f, 0f), new Vector2(-170f, 54f), new Vector2(260f, 52f), Tone.Secondary).gameObject;
            // On a phone there is no key to name: a tap or Back skips.
            string skipLine = TouchActive ? Strings.Skip : string.Format(Strings.SkipHintFormat, "Esc");
            Text skip = CreateText(_cutscene.transform, skipLine, 28, StickerInk, new Vector2(1f, 0f), new Vector2(-170f, 54f), new Vector2(236f, 40f), false);
            skip.name = "Cutscene_Skip";
            FitToBox(skip, 20);
            _cutsceneSkip = skip.gameObject;
            _cutscene.SetActive(false);
        }

        void UpdateCutscene()
        {
            if (_cutscene == null)
            {
                return;
            }

            // The film's last scene stays as the title's (story 130): the bars slide off the picture, and the skip
            // line and the film's logo go at once, the title's logo standing where the film's stood.
            bool film = Flow.CutscenePlaying;
            bool lifting = !film && Flow.TitleSceneOn && Flow.Cutscene.LoopFromFilm && !SignMotion.Reduced;
            float lifted = film ? 0f : lifting ? Mathf.Clamp01((Time.unscaledTime - Flow.Cutscene.LoopBeganAt) / FilmBarLiftSeconds) : 1f;
            SetActive(_cutscene, film || lifted < 1f);
            SetActive(_cutsceneTitle, film && Flow.Cutscene.TitleVisible);
            SetActive(_cutsceneSkipPlate, film);
            SetActive(_cutsceneSkip, film);
            float off = lifted * lifted * FilmBarHeight;
            _filmBars[0].anchoredPosition = new Vector2(0f, -off);
            _filmBars[1].anchoredPosition = new Vector2(0f, off);
        }
    }
}
