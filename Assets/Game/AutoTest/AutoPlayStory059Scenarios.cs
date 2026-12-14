#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 059, the user's ask (2026-11-30): "지금 ui 스티커가 조금 기울어져 있다. 이거 수평으로 똑바로 하고
    /// 마우스 올릴 때만 기울게 해라". Every sticker stands level at rest, and every sticker button leans
    /// while it is pointed at and stands level again once the pointer leaves. The check of each screen
    /// rides along in the overlap scenario of story 054; this scenario points at buttons and shoots them.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far off level, in degrees, a sticker at rest may stand before it counts.</summary>
        const float LevelAllowance = 0.05f;

        int _tilts;

        /// <summary>
        /// Logs every dressed sticker on one screen drawn off level while nothing points at it, and every
        /// sticker button that would not lean when pointed at, and returns how many there are.
        /// </summary>
        int FindTilts(string label)
        {
            int found = 0;
            int looked = 0;
            foreach (StickerFace face in FindObjectsByType<StickerFace>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Image image = face.GetComponent<Image>();
                if (!face.Dressed || image.canvas == null || image.canvas.renderMode == RenderMode.WorldSpace)
                {
                    continue;
                }

                looked++;
                if (!Leaning(face.transform))
                {
                    Quaternion onCanvas = Quaternion.Inverse(image.canvas.transform.rotation) * face.transform.rotation;
                    float angle = Mathf.DeltaAngle(0f, onCanvas.eulerAngles.z);
                    if (Mathf.Abs(angle) > LevelAllowance)
                    {
                        found++;
                        Log("[tilt] " + label + ": " + PathOf(face.transform) + " stands " + angle.ToString("F2") + " degrees off level at rest");
                    }
                }

                // Buttons only: a text field (the profile's name) stays level while it is typed in.
                Button control = face.GetComponent<Button>();
                SignMotion motion = face.GetComponent<SignMotion>();
                if (control != null && control.interactable && (motion == null || motion.Lean <= 0f))
                {
                    found++;
                    Log("[tilt] " + label + ": " + PathOf(face.transform) + " does not lean when pointed at");
                }
            }

            Log("[tilt] " + label + ": " + found + " found among " + looked);
            return found;
        }

        /// <summary>True when the part, or something it stands on, is leaning because it is pointed at.</summary>
        static bool Leaning(Transform part)
        {
            for (Transform up = part; up != null; up = up.parent)
            {
                SignMotion motion = up.GetComponent<SignMotion>();
                if (motion != null && (motion.PointedAt || Mathf.Abs(motion.ShownLean) > 0.01f))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The home at rest, its play button pointed at, a settings button pointed at, and a lobby of four.</summary>
        IEnumerator StickerLevelScenario()
        {
            yield return WaitSeconds(1.5f);
            if (Flow.TitleShowing)
            {
                Flow.DismissTitle();
                yield return WaitSeconds(0.6f);
            }

            yield return WaitSeconds(0.5f);
            yield return new WaitForEndOfFrame();
            Check(FindTilts("home") == 0, "at rest every sticker on the home stands level");
            yield return Screenshot("01-home-rest");
            yield return PointAt(GameObject.Find("Btn_Play"), "02-home-play-pointed");

            // A button on a window's board leans too (it used to only swell).
            yield return ClickButton("Btn_HomeSettings");
            yield return WaitSeconds(0.6f);
            yield return new WaitForEndOfFrame();
            Check(FindTilts("settings") == 0, "at rest every sticker in the settings stands level");
            yield return PointAt(FirstButtonOn("SettingsPanel"), "03-settings-button-pointed");
            if (IsShown("Btn_CloseSettings"))
            {
                yield return ClickButton("Btn_CloseSettings");
                yield return WaitSeconds(0.4f);
            }

            // The lobby's seat cards were drawn leaning one way and another.
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "the lobby");
            yield return WaitSeconds(0.8f);
            yield return new WaitForEndOfFrame();
            Check(FindTilts("lobby") == 0, "the lobby's seat cards stand level");
            yield return Screenshot("04-lobby-rest");
            yield return PointAt(GameObject.Find("Btn_Ready"), "05-lobby-ready-pointed");
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "back at the menu");
        }

        /// <summary>The first button standing straight on the named board, or null.</summary>
        static GameObject FirstButtonOn(string boardName)
        {
            GameObject board = GameObject.Find(boardName);
            if (board == null)
            {
                return null;
            }

            foreach (Transform child in board.transform)
            {
                if (child.gameObject.activeInHierarchy && child.GetComponent<Button>() != null && child.GetComponent<SignMotion>() != null)
                {
                    return child.gameObject;
                }
            }

            return null;
        }

        /// <summary>Points at a button as the mouse would, shoots it leaning, then takes the pointer away and checks it stands level.</summary>
        IEnumerator PointAt(GameObject target, string shot)
        {
            if (target == null)
            {
                Fail("nothing to point at for " + shot);
                yield break;
            }

            SignMotion motion = target.GetComponent<SignMotion>();
            var pointer = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerEnterHandler);
            yield return WaitSeconds(0.5f);
            string shown = motion != null ? motion.ShownLean.ToString("F2") : "no motion";
            Check(motion != null && motion.Lean > 0.5f && Mathf.Abs(motion.ShownLean - motion.Lean) < 0.05f, target.name + " leans while pointed at: " + shown);
            yield return Screenshot(shot);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerExitHandler);
            yield return WaitSeconds(0.5f);
            Check(motion != null && Mathf.Abs(motion.ShownLean) < 0.01f, target.name + " stands level again once the pointer leaves");
        }
    }
}
#endif
