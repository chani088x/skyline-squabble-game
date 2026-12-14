#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 129, the game's own cursor. <c>cursor</c>: on the home screen the sticker arrow is drawn in place of
    /// the system's cursor, its tip on the pointer wherever that goes; on a button it swells, held down it is the
    /// pressed picture drawn smaller, let go it springs back; with Reduce Motion only the picture changes. It is
    /// drawn over the loading screen, gone in play with the locked pointer, and back over the settings. With the
    /// on-screen controller (<c>touch=1</c>) no cursor is drawn and the system's is as it was.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>Where the pointer is put to see the cursor follow it, as parts of the window from its bottom left.</summary>
        static readonly Vector2[] CursorPlaces =
        {
            new Vector2(0.5f, 0.5f), new Vector2(0.2f, 0.8f), new Vector2(0.85f, 0.75f), new Vector2(0.15f, 0.25f), new Vector2(0.8f, 0.2f),
        };

        /// <summary>Places tried for one of the home screen with nothing to press under it.</summary>
        static readonly Vector2[] CursorOpenPlaces =
        {
            new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.5f), new Vector2(0.35f, 0.55f), new Vector2(0.65f, 0.55f), new Vector2(0.5f, 0.75f),
        };

        /// <summary>The button of the home screen the pointer is put on.</summary>
        const string CursorButton = "Btn_Settings";

        /// <summary>How near the arrow's tip is to the pointer, in pixels.</summary>
        const float CursorTipWithin = 1f;

        /// <summary>How near a size it has come to rest at is to the size it is meant to have.</summary>
        const float CursorScaleWithin = 0.02f;

        /// <summary>How near its size stays to one with Reduce Motion.</summary>
        const float CursorStill = 0.001f;

        /// <summary>How near its side on the screen is to what the screen's height makes it, in pixels.</summary>
        const float CursorSizeWithin = 0.5f;

        /// <summary>The height of the screen its size is given for.</summary>
        const float CursorScreenHeight = 1080f;
        const float CursorScreenWidth = 1920f;

        /// <summary>How long it is given to come to a new size, in seconds.</summary>
        const float CursorSettleSeconds = 0.5f;

        /// <summary>How long it is watched after the button is let go, in seconds, and what part of the spring's rise must be seen.</summary>
        const float CursorSpringWatched = 0.6f;
        const float CursorSpringSeen = 0.5f;

        /// <summary>A point well inside the arrow's cream face, as parts of the picture from its top left, and the face's colour.</summary>
        static readonly Vector2 CursorFacePoint = new Vector2(0.25f, 0.35f);
        static readonly Color CursorCream = new Color32(0xFB, 0xF8, 0xF3, 0xFF);
        const float CursorColourWithin = 0.06f;

        /// <summary>How long the loading screen and the match's start are waited for, in seconds.</summary>
        const float CursorLoadingWait = 8f;
        const float CursorMatchWait = 15f;

        void SelectStory129(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "cursor": routine = CursorScenario(); break;
            }
        }

        /// <summary>
        /// True when the player has a free pointer to see: the game's own cursor drawn in place of the system's or,
        /// with the on-screen controller, the system's own.
        /// </summary>
        bool FreePointerShown
        {
            get
            {
                GameCursor cursor = GameCursor.Current;
                if (cursor == null)
                {
                    return false;
                }

                return Ui.TouchActive ? Cursor.visible && !cursor.Shown : cursor.Shown && !Cursor.visible;
            }
        }

        static Vector2 WindowPoint(Vector2 parts)
        {
            return new Vector2(parts.x * Screen.width, parts.y * Screen.height);
        }

        /// <summary>Puts the pointer somewhere and waits until that is drawn: queued this frame, read the next, drawn after it.</summary>
        IEnumerator PutPointer(Vector2 screenPoint)
        {
            _mousePosition = screenPoint;
            yield return null;
            yield return null;
            yield return null;
        }

        float CursorTipOff(GameCursor cursor)
        {
            return (cursor.TipOnScreen - _mousePosition).magnitude;
        }

        /// <summary>Where the middle of the arrow's face is on the screen, as it is drawn now.</summary>
        static Vector2 CursorFaceOnScreen(GameCursor cursor)
        {
            var fromTip = new Vector2(CursorFacePoint.x - CursorLook.Tip.x, CursorLook.Tip.y - CursorFacePoint.y);
            return cursor.TipOnScreen + (fromTip * (cursor.SizeOnScreen * cursor.ShownScale));
        }

        static bool IsCursorCream(Color colour)
        {
            return Mathf.Abs(colour.r - CursorCream.r) < CursorColourWithin && Mathf.Abs(colour.g - CursorCream.g) < CursorColourWithin && Mathf.Abs(colour.b - CursorCream.b) < CursorColourWithin;
        }

        /// <summary>The colour of the finished frame at a point of the screen.</summary>
        IEnumerator ReadScreenAt(Vector2 point, System.Action<Color> got)
        {
            yield return new WaitForEndOfFrame();
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
            got(screen.GetPixel(Mathf.Clamp(Mathf.RoundToInt(point.x), 0, screen.width - 1), Mathf.Clamp(Mathf.RoundToInt(point.y), 0, screen.height - 1)));
            Destroy(screen);
        }

        /// <summary>Checks that the arrow's cream face is really on the finished frame where the cursor says it is drawn.</summary>
        IEnumerator CheckCursorOnTheFrame(GameCursor cursor, string what)
        {
            Color seen = Color.clear;
            yield return ReadScreenAt(CursorFaceOnScreen(cursor), colour => seen = colour);
            Check(cursor.Shown && IsCursorCream(seen), what + ", the arrow's cream face is on the frame: " + seen);
        }

        IEnumerator CursorScenario()
        {
            yield return WaitSeconds(1f);
            GameCursor cursor = GameCursor.Current;
            if (cursor == null)
            {
                Fail("the game has no cursor of its own");
                yield break;
            }

            if (Ui.TouchActive)
            {
                yield return PutPointer(WindowPoint(CursorPlaces[0]));
                yield return WaitSeconds(CursorSettleSeconds);
                Check(!cursor.Shown, "with the on-screen controller no cursor is drawn");
                Check(Cursor.visible && Cursor.lockState == CursorLockMode.None, "and the system's cursor is as it was, free and shown");
                yield return Screenshot("08-touch-no-cursor");
                yield break;
            }

            // At rest on an open place of the home screen.
            Vector2 open = WindowPoint(CursorOpenPlaces[0]);
            bool found = false;
            foreach (Vector2 place in CursorOpenPlaces)
            {
                yield return PutPointer(WindowPoint(place));
                if (!cursor.OverControl)
                {
                    open = _mousePosition;
                    found = true;
                    break;
                }
            }

            Check(found, "the home screen has an open place to rest the pointer on");
            yield return WaitSeconds(CursorSettleSeconds);
            Check(cursor.Shown, "on the home screen the game draws its own cursor");
            Check(!Cursor.visible && Cursor.lockState == CursorLockMode.None, "and the system's cursor is hidden under it, free to move");
            Check(Mathf.Abs(cursor.ShownScale - 1f) < CursorScaleWithin && !cursor.PressedShown, "at rest it is its own size, the picture at rest: " + cursor.ShownScale.ToString("F3"));
            float side = CursorLook.Size * Mathf.Min(Screen.width / CursorScreenWidth, Screen.height / CursorScreenHeight);
            Check(Mathf.Abs(cursor.SizeOnScreen - side) < CursorSizeWithin, "its size goes with the screen: " + cursor.SizeOnScreen.ToString("F1") + " px on a screen " + Screen.height + " high");
            Check(CursorTipOff(cursor) <= CursorTipWithin, "its tip is on the pointer: " + CursorTipOff(cursor).ToString("F2") + " px off");
            Vector2 face = CursorFaceOnScreen(cursor);
            yield return CheckCursorOnTheFrame(cursor, "at rest");
            yield return Screenshot("01-cursor-on-the-home-screen");

            // It follows the pointer, and it is the cursor that made that place cream.
            float worst = 0f;
            foreach (Vector2 place in CursorPlaces)
            {
                yield return PutPointer(WindowPoint(place));
                worst = Mathf.Max(worst, CursorTipOff(cursor));
            }

            Check(worst <= CursorTipWithin, "its tip is on the pointer wherever that goes: at most " + worst.ToString("F2") + " px off over " + CursorPlaces.Length + " places");
            Color without = Color.clear;
            yield return ReadScreenAt(face, colour => without = colour);
            Check(!IsCursorCream(without), "where it was, the screen is no longer the arrow's cream: " + without);

            int under = 0;
            int notUnder = 0;
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas != cursor.Canvas)
                {
                    under += canvas.sortingOrder < cursor.Canvas.sortingOrder ? 1 : 0;
                    notUnder += canvas.sortingOrder < cursor.Canvas.sortingOrder ? 0 : 1;
                }
            }

            Check(under > 0 && notUnder == 0, "its canvas is over every other: " + under + " under it, " + notUnder + " not");

            // On a button it swells; held down it is the pressed picture, smaller; let go it springs.
            GameObject button = MenuFind(CursorButton);
            if (button == null)
            {
                Fail("the home screen has no " + CursorButton + " to point at");
                yield break;
            }

            Vector2 onButton = RectTransformUtility.WorldToScreenPoint(null, button.GetComponent<RectTransform>().position);
            yield return PutPointer(onButton);
            yield return WaitSeconds(CursorSettleSeconds);
            Check(cursor.OverControl, "the pointer on the settings button is on something to press");
            Check(Mathf.Abs(cursor.ShownScale - CursorLook.OverControlScale) < CursorScaleWithin, "on a button the cursor swells: " + cursor.ShownScale.ToString("F3"));
            Check(CursorTipOff(cursor) <= CursorTipWithin, "and its tip stays on the pointer: " + CursorTipOff(cursor).ToString("F2") + " px off");
            yield return Screenshot("02-on-a-button-it-swells");

            _leftButton = true;
            yield return WaitSeconds(CursorSettleSeconds);
            Check(cursor.PressedShown, "held down it is the pressed picture");
            Check(Mathf.Abs(cursor.ShownScale - CursorLook.PressedScale) < CursorScaleWithin, "drawn smaller: " + cursor.ShownScale.ToString("F3"));
            yield return CheckCursorOnTheFrame(cursor, "held down");
            yield return Screenshot("03-held-down");

            // Let go off the button, so that nothing is pressed and only the spring is watched.
            yield return PutPointer(open);
            _leftButton = false;
            float highest = 0f;
            for (float watched = 0f; watched < CursorSpringWatched; watched += Time.unscaledDeltaTime)
            {
                yield return null;
                highest = Mathf.Max(highest, cursor.ShownScale);
            }

            Check(highest > 1f + (CursorLook.BounceRise * CursorSpringSeen), "let go it springs past its size: up to " + highest.ToString("F3"));
            Check(Mathf.Abs(cursor.ShownScale - 1f) < CursorScaleWithin && !cursor.PressedShown, "and comes to rest at its size, the picture at rest again: " + cursor.ShownScale.ToString("F3"));
            Check(GameObject.Find("Btn_CloseSettings") == null, "letting go off the button pressed nothing");

            // With Reduce Motion its size never changes: only the picture does.
            bool reducedBefore = SignMotion.Reduced;
            SignMotion.Reduced = true;
            yield return PutPointer(onButton);
            yield return WaitSeconds(CursorSettleSeconds);
            Check(cursor.OverControl && Mathf.Abs(cursor.ShownScale - 1f) < CursorStill, "with Reduce Motion it does not swell on a button: " + cursor.ShownScale.ToString("F3"));
            _leftButton = true;
            yield return WaitSeconds(CursorSettleSeconds);
            Check(cursor.PressedShown && Mathf.Abs(cursor.ShownScale - 1f) < CursorStill, "held down only the picture changes: " + cursor.ShownScale.ToString("F3"));
            yield return Screenshot("04-reduce-motion-held-down");
            yield return PutPointer(open);
            _leftButton = false;
            float furthest = 0f;
            for (float watched = 0f; watched < CursorSpringWatched; watched += Time.unscaledDeltaTime)
            {
                yield return null;
                furthest = Mathf.Max(furthest, Mathf.Abs(cursor.ShownScale - 1f));
            }

            Check(furthest < CursorStill && cursor.Shown && !cursor.PressedShown, "and let go there is no spring: at most " + furthest.ToString("F3") + " off its size");
            SignMotion.Reduced = reducedBefore;

            // Into a match: drawn over the loading screen, gone in play, back over the settings.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => AppSession.Current.ScreenHidden || IsFighting, CursorLoadingWait, "the loading screen before the match");
            if (AppSession.Current.ScreenHidden)
            {
                yield return PutPointer(WindowPoint(CursorPlaces[0]));
                Check(CursorTipOff(cursor) <= CursorTipWithin, "over the loading screen the cursor is on the pointer: " + CursorTipOff(cursor).ToString("F2") + " px off");
                yield return CheckCursorOnTheFrame(cursor, "over the loading screen");
                yield return Screenshot("05-over-the-loading-screen");
            }
            else
            {
                Fail("the match began with no loading screen to see the cursor over");
            }

            yield return WaitUntil(() => IsFighting, CursorMatchWait, CheckerPhaseFighting);
            yield return WaitSeconds(CursorSettleSeconds);
            Check(!cursor.Shown, "in play no cursor is drawn");
            Check(Cursor.lockState == CursorLockMode.Locked && !Cursor.visible, "the system's cursor is locked and hidden, as before");
            yield return Screenshot("06-in-play-no-cursor");

            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(CursorSettleSeconds);
            yield return PutPointer(WindowPoint(CursorPlaces[1]));
            Check(GameObject.Find("Btn_CloseSettings") != null && cursor.Shown && !Cursor.visible, "over the settings in a match the cursor is drawn again, in place of the system's");
            Check(CursorTipOff(cursor) <= CursorTipWithin, "on the pointer: " + CursorTipOff(cursor).ToString("F2") + " px off");
            yield return Screenshot("07-over-the-settings-in-a-match");
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(CursorSettleSeconds);
            Check(!cursor.Shown && Cursor.lockState == CursorLockMode.Locked, "and it is gone again when the settings close");
        }
    }
}
#endif
