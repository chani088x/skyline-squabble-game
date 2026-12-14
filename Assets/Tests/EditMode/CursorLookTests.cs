using System.IO;
using NUnit.Framework;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 129: the game's own cursor, a sticker arrow drawn in place of the system's cursor. It stands in
    /// wherever there is a free pointer to draw (not in play, not on the on-screen controller, not without a mouse
    /// or the focus), swells on something to press, is pushed in while held, springs back when let go, and with
    /// Reduce Motion never changes size. Its tip is the pointer.
    /// </summary>
    public sealed class CursorLookTests
    {
        static readonly Vector2 Window = new Vector2(1280f, 720f);
        static readonly Vector2 InTheWindow = new Vector2(640f, 360f);

        /// <summary>Just off each side of the window: left, right, below, above.</summary>
        static readonly Vector2[] OffTheWindow =
        {
            new Vector2(-1f, 360f), new Vector2(1281f, 360f), new Vector2(640f, -1f), new Vector2(640f, 721f),
        };

        const float Exact = 0.0001f;
        const float FrameSeconds = 1f / 60f;
        const float SettleSeconds = 1f;
        const float Settled = 0.001f;

        // The picture, as tools/draw_cursor.py draws it: how far out from the tip there is nothing drawn any more,
        // in parts of the picture, and the way the arrow points (up and a little to the left).
        const float PastTheTip = 0.03f;
        static readonly Vector2 TipPoints = new Vector2(-0.447f, -0.894f);
        const float Opaque = 0.9f;
        const float Clear = 0.1f;
        const float Dark = 0.4f;

        [Test]
        public void OnAMenuWithAMouse_ThePictureStandsInForTheSystemCursor()
        {
            Assert.IsTrue(CursorLook.ReplacesSystemCursor(locked: false, touch: false, hasMouse: true, focused: true, followFocus: true));
        }

        [Test]
        public void InPlay_TheCursorIsLocked_AndThereIsNoPicture()
        {
            Assert.IsFalse(CursorLook.ReplacesSystemCursor(locked: true, touch: false, hasMouse: true, focused: true, followFocus: true));
        }

        [Test]
        public void OnTheOnScreenController_ThereIsNoPicture()
        {
            Assert.IsFalse(CursorLook.ReplacesSystemCursor(locked: false, touch: true, hasMouse: true, focused: true, followFocus: true));
        }

        [Test]
        public void WithoutAMouse_ThereIsNoPicture()
        {
            Assert.IsFalse(CursorLook.ReplacesSystemCursor(locked: false, touch: false, hasMouse: false, focused: true, followFocus: true));
        }

        [Test]
        public void WhileAnotherWindowHasTheFocus_TheSystemCursorIsLeftAlone()
        {
            Assert.IsFalse(CursorLook.ReplacesSystemCursor(locked: false, touch: false, hasMouse: true, focused: false, followFocus: true));
        }

        [Test]
        public void ATestWindowWithoutTheFocus_StillDrawsThePicture()
        {
            Assert.IsTrue(CursorLook.ReplacesSystemCursor(locked: false, touch: false, hasMouse: true, focused: false, followFocus: false));
        }

        [Test]
        public void Shown_ThePointerInsideTheWindow_IsDrawn()
        {
            Assert.IsTrue(CursorLook.Shown(true, InTheWindow, Window.x, Window.y));
        }

        [Test]
        public void Shown_ThePointerOffTheWindow_IsNotDrawn([Values(0, 1, 2, 3)] int side)
        {
            Assert.IsFalse(CursorLook.Shown(true, OffTheWindow[side], Window.x, Window.y));
        }

        [Test]
        public void Shown_WhereTheSystemCursorIsKept_IsNotDrawn()
        {
            Assert.IsFalse(CursorLook.Shown(false, InTheWindow, Window.x, Window.y));
        }

        [Test]
        public void RestScale_OnNothing_IsItsOwnSize()
        {
            Assert.AreEqual(1f, CursorLook.RestScale(overControl: false, pressed: false, reducedMotion: false), Exact);
        }

        [Test]
        public void RestScale_OnSomethingToPress_IsALittleLarger()
        {
            float scale = CursorLook.RestScale(overControl: true, pressed: false, reducedMotion: false);

            Assert.AreEqual(CursorLook.OverControlScale, scale, Exact);
            Assert.Greater(scale, 1f);
        }

        [Test]
        public void RestScale_HeldDown_IsPushedIn([Values(false, true)] bool overControl)
        {
            float scale = CursorLook.RestScale(overControl, pressed: true, reducedMotion: false);

            Assert.AreEqual(CursorLook.PressedScale, scale, Exact);
            Assert.Less(scale, 1f);
        }

        [Test]
        public void RestScale_WithReduceMotion_NeverChangesSize([Values(false, true)] bool overControl, [Values(false, true)] bool pressed)
        {
            Assert.AreEqual(1f, CursorLook.RestScale(overControl, pressed, reducedMotion: true), Exact);
        }

        [Test]
        public void Bounce_OnceLetGo_RisesAndComesBackToNothing()
        {
            Assert.AreEqual(CursorLook.BounceRise, CursorLook.Bounce(CursorLook.BounceSeconds * 0.5f, false), Exact, "highest half way through");
            Assert.Greater(CursorLook.BounceRise, 0f);
            Assert.AreEqual(0f, CursorLook.Bounce(0f, false), Exact, "it starts from its size");
            Assert.AreEqual(0f, CursorLook.Bounce(CursorLook.BounceSeconds, false), Exact, "and ends at it");
            Assert.AreEqual(0f, CursorLook.Bounce(float.MaxValue, false), Exact, "nothing long after, or with no press before");
        }

        [Test]
        public void Bounce_WithReduceMotion_IsNone()
        {
            Assert.AreEqual(0f, CursorLook.Bounce(CursorLook.BounceSeconds * 0.5f, true), Exact);
        }

        [Test]
        public void Ease_AFrameOn_IsPartOfTheWayToTheNewSize()
        {
            float next = CursorLook.Ease(1f, CursorLook.OverControlScale, FrameSeconds, false);

            Assert.Greater(next, 1f);
            Assert.Less(next, CursorLook.OverControlScale);
        }

        [Test]
        public void Ease_GivenTime_GetsToTheNewSize()
        {
            float scale = 1f;
            for (float time = 0f; time < SettleSeconds; time += FrameSeconds)
            {
                scale = CursorLook.Ease(scale, CursorLook.PressedScale, FrameSeconds, false);
            }

            Assert.AreEqual(CursorLook.PressedScale, scale, Settled);
        }

        [Test]
        public void Ease_WithReduceMotion_IsThereAtOnce()
        {
            Assert.AreEqual(CursorLook.PressedScale, CursorLook.Ease(1f, CursorLook.PressedScale, FrameSeconds, true), Exact);
        }

        [Test]
        public void CanvasPoint_OnALargerScreen_IsThePointerInTheCanvasUnits()
        {
            const float TwiceAsLarge = 2f;
            Vector2 point = CursorLook.CanvasPoint(new Vector2(800f, 600f), TwiceAsLarge);

            Assert.AreEqual(400f, point.x, Exact);
            Assert.AreEqual(300f, point.y, Exact);
        }

        [Test]
        public void Pivot_IsTheTip_CountedFromTheBottom()
        {
            Assert.AreEqual(CursorLook.Tip.x, CursorLook.Pivot.x, Exact);
            Assert.AreEqual(1f - CursorLook.Tip.y, CursorLook.Pivot.y, Exact);
        }

        [Test]
        public void Pictures_AreInTheGame([Values(GameCursor.RestPicture, GameCursor.PressedPicture)] string picture)
        {
            Assert.IsNotNull(Resources.Load<Sprite>(UiArt.Folder + picture), picture);
        }

        [Test]
        public void Pictures_HaveSmallerCopies_ToBeDrawnSmallCleanly([Values(GameCursor.RestPicture, GameCursor.PressedPicture)] string picture)
        {
            Sprite sprite = Resources.Load<Sprite>(UiArt.Folder + picture);

            Assert.IsNotNull(sprite, picture);
            Assert.Greater(sprite.texture.mipmapCount, 1, "drawn at a fifth of its size, a picture without them breaks up");
            Assert.AreEqual(sprite.texture.width, sprite.texture.height, "a square picture");
        }

        [Test]
        public void Tip_IsTheOuterEndOfTheArrowsLine()
        {
            // The picture as it is on disk: the imported one cannot be read back.
            string path = "Assets/Resources/" + UiArt.Folder + GameCursor.RestPicture + ".png";
            Assert.IsTrue(File.Exists(path), path);
            var picture = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(picture.LoadImage(File.ReadAllBytes(path)));
                Color at = At(picture, CursorLook.Tip);
                Color past = At(picture, CursorLook.Tip + (TipPoints * PastTheTip));

                Assert.Greater(at.a, Opaque, "the tip is on the picture");
                Assert.Less(Mathf.Max(at.r, Mathf.Max(at.g, at.b)), Dark, "on the navy line, not the cream face");
                Assert.Less(past.a, Clear, "and there is nothing drawn past it");
            }
            finally
            {
                Object.DestroyImmediate(picture);
            }
        }

        /// <summary>The picture's colour at a point given in parts of the picture from its top left.</summary>
        static Color At(Texture2D picture, Vector2 fromTopLeft)
        {
            int x = Mathf.Clamp(Mathf.RoundToInt(fromTopLeft.x * picture.width), 0, picture.width - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt((1f - fromTopLeft.y) * picture.height), 0, picture.height - 1);
            return picture.GetPixel(x, y);
        }
    }
}
