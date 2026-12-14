using SkylineSquabble.App;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The title screen (story 049): the logo in the middle, the way to play under it, and under that
    /// the settings and the way out. It stands over the opening's last scene, the two monsters facing
    /// each other, going round (story 130): it comes up once a run, as the opening ends or is skipped,
    /// and stands before the menu until the player plays; the home screen's back arrow brings it back.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>A press that skipped the opening must not also pass the title, which comes up in that same frame.</summary>
        const float TitleGuardSeconds = 0.35f;

        /// <summary>
        /// Where the logo stands, how big and how tilted: on the title and, the same, at the end of the opening,
        /// so that it does not move when one takes over from the other (story 130).
        /// </summary>
        static readonly Vector2 LogoPlace = new Vector2(0f, 200f);
        static readonly Vector2 LogoSize = new Vector2(1140f, 441f);
        const float LogoTilt = 2f;

        GameObject _title;
        CanvasGroup _titleGroup;
        float _titleShownAt;

        /// <summary>
        /// True while the press that ended the film could still be down over the title, which is up in that same
        /// frame (story 130): the title's buttons let it by.
        /// </summary>
        bool TitleFollowsTheFilm => Flow.TitleSceneOn && Flow.Cutscene.LoopFromFilm && Time.unscaledTime - Flow.Cutscene.LoopBeganAt < TitleGuardSeconds;

        /// <summary>True while the title screen is up. For tests.</summary>
        public bool TitleOpen => _title != null && _title.activeSelf;

        void BuildTitle()
        {
            _title = CreateScreen("Title", Color.clear);
            _titleGroup = _title.AddComponent<CanvasGroup>();
            Image logo = CreateIcon(_title.transform, "Title_Logo", UiArt.Get("logo"), Center, LogoPlace, LogoSize, Color.white);
            logo.preserveAspect = true;
            logo.rectTransform.localRotation = Quaternion.Euler(0f, 0f, LogoTilt);

            CreatePictureButton(_title.transform, "Btn_Start", Tone.Primary, Strings.Play, 88, Center, new Vector2(0f, -150f), new Vector2(560f, 210f), Flow.DismissTitle, out Image _);
            // Story 054: low enough that play's sticker shadow does not reach them.
            CreatePlateButton(_title.transform, "Btn_Settings", "icon-settings", Strings.OpenSettings, 48, Center, new Vector2(-200f, -374f), new Vector2(370f, 140f), OpenSettings);
            CreatePlateButton(_title.transform, "Btn_TitleQuit", "icon-close", Strings.QuitGame, 48, Center, new Vector2(200f, -374f), new Vector2(370f, 140f), OpenQuitConfirm);
            _title.SetActive(false);
        }

        /// <summary>Enter, Space, or the pad's A or Start pass the title as well as a press of its button.</summary>
        void UpdateTitle()
        {
            if (_title == null || !_title.activeSelf || Time.unscaledTime - _titleShownAt < TitleGuardSeconds)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool pressed = (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
                || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
            if (pressed)
            {
                Audio.Play(SkylineSquabble.Presentation.AudioDirector.Cue.Click);
                Flow.DismissTitle();
            }
        }
    }
}
