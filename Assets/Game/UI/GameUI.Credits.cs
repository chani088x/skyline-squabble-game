using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>The credits screen and the version number on the menu (story 030).</summary>
    public sealed partial class GameUI
    {
        const float CreditsRowSpacing = 62f;

        GameObject _credits;
        bool _creditsFromSettings;

        bool CreditsOpen => _credits.activeSelf;

        void BuildCredits()
        {
            // The version, small in the title screen's corner (story 049).
            Text version = CreateText(_title.transform, string.Format(Strings.VersionFormat, Application.version), 28, StickerCream, new Vector2(1f, 0f), new Vector2(-110f, 40f), new Vector2(200f, 44f), true);
            version.name = "Menu_Version";
            FitToBox(version, 20);

            _credits = CreateScreen("Credits", Scrim);
            Transform card = CreateBoard(_credits, "CreditsCard", new Vector2(WindowWidth, 760f), Strings.CreditsTitle, out Text _);
            CreateText(card, Strings.Title, 46, StickerInk, Center, new Vector2(0f, 214f), new Vector2(1000f, 60f), false).name = "Credits_Game";
            CreateText(card, string.Format(Strings.VersionFormat, Application.version), 28, StickerMuted, Center, new Vector2(0f, 166f), new Vector2(400f, 44f), false).name = "Credits_Version";
            CreateBlock(card, "Rule", Center, new Vector2(0f, 130f), new Vector2(980f, 3f), StickerTint);

            (string Label, string Value)[] rows =
            {
                (Strings.CreditsMadeBy, Application.companyName),
                (Strings.CreditsSound, Strings.CreditsSoundValue),
                (Strings.CreditsMusic, Strings.CreditsMusicValue),
                (Strings.CreditsEngine, Strings.CreditsEngineValue),
                (Strings.CreditsFont, Strings.CreditsFontValue)
            };
            for (int i = 0; i < rows.Length; i++)
            {
                float y = 82f - (i * CreditsRowSpacing);
                CreateText(card, rows[i].Label, 30, StickerMuted, Center, new Vector2(-330f, y), new Vector2(300f, 48f), false, TextAnchor.MiddleLeft);
                Text value = CreateText(card, rows[i].Value, 30, StickerInk, Center, new Vector2(150f, y), new Vector2(620f, 48f), false, TextAnchor.MiddleLeft);
                value.name = "Credits_Value" + i;
                FitToBox(value, 22);
            }

            Text notice = CreateText(card, Strings.CreditsNotice, 24, StickerMuted, Center, new Vector2(0f, -232f), new Vector2(1000f, 40f), false);
            notice.name = "Credits_Notice";
            FitToBox(notice, 18);
            CreateBackArrow(_credits, "Btn_CloseCredits", CloseCredits);
            _credits.SetActive(false);
        }

        /// <summary>
        /// Opened from the settings window, which steps aside while the credits are up and comes back
        /// when they close.
        /// </summary>
        void OpenCreditsFromSettings()
        {
            if (Flow.State != AppState.Menu)
            {
                return;
            }

            _creditsFromSettings = true;
            CloseSettings();
            _credits.SetActive(true);
        }

        void CloseCredits()
        {
            _credits.SetActive(false);
            if (_creditsFromSettings)
            {
                _creditsFromSettings = false;
                OpenSettings();
                return;
            }

            Audio.Play(AudioDirector.Cue.UiClose);
        }
    }
}
