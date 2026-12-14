using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The way back (story-036-touch-fixes-and-outline.md). A phone's Back button reaches the game as
    /// the Escape key. Everywhere but the menu it already does what Esc does on a PC: closes the
    /// window on top, pauses a round, leaves a waiting room. On the menu there was nothing behind it
    /// and Back did nothing; on the on-screen controller it now asks whether to quit.
    /// </summary>
    public sealed partial class GameUI
    {
        GameObject _quitConfirm;
        InputAction _back;

        /// <summary>True while the game is asking whether to quit.</summary>
        public bool QuitConfirmOpen => _quitConfirm != null && _quitConfirm.activeSelf;

        void BuildQuitConfirm()
        {
            // An action hears a press that happens before the first frame is drawn; asking the
            // keyboard each frame can miss the first Back after a cold start.
            _back = new InputAction("Back", InputActionType.Button, "<Keyboard>/escape");
            _back.Enable();

            _quitConfirm = CreateScreen("QuitConfirm", Scrim);
            Transform card = CreateNoticeCard(_quitConfirm, "QuitCard", new Vector2(860f, 360f), out Text line);
            line.text = Strings.QuitConfirm;
            CreateButton(card, "Btn_QuitYes", Strings.QuitGame, Tone.Danger, new Vector2(-190f, -92f), new Vector2(340f, 84f), Flow.QuitGame);
            CreateButton(card, "Btn_QuitNo", Strings.Cancel, Tone.Secondary, new Vector2(190f, -92f), new Vector2(340f, 84f), CloseQuitConfirm);
            _quitConfirm.SetActive(false);
        }

        void ReleaseBack()
        {
            _back?.Dispose();
            _back = null;
        }

        /// <summary>True on the frame Back (or Esc) went down.</summary>
        bool BackPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return (_back != null && _back.WasPressedThisFrame()) || (keyboard != null && keyboard.escapeKey.wasPressedThisFrame);
        }

        void OpenQuitConfirm()
        {
            _quitConfirm.SetActive(true);
            Audio.Play(AudioDirector.Cue.UiOpen);
        }

        void CloseQuitConfirm()
        {
            _quitConfirm.SetActive(false);
            Audio.Play(AudioDirector.Cue.UiClose);
        }
    }
}
