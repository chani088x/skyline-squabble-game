#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 054, the user's ask (2026-11-29): "ui 어긋나거나 겹치는 부분들 전부 간격조정하거나 수정해라". Goes
    /// through every screen and finds what of the sticker-dressed UI runs into what: two plates over each
    /// other, a plate's white border over a neighbour, words over a plate they are not on, words over words.
    /// Each screen is shot as it is checked.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far two things may run into each other, in screen pixels at 1280x720, before it counts.</summary>
        const float OverlapAllowance = 3f;

        int _overlaps;

        IEnumerator UiOverlapScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1.5f);
            _overlaps = 0;

            // At four window shapes: the narrowest the game is built for, a 16:10 one, full HD and a phone's long 20:9.
            foreach ((int wide, int high) in new[] { (1280, 800), (1920, 1080), (1600, 720), (1280, 720) })
            {
                yield return SetWindow(wide, high);
                yield return OverlapShot("home-" + wide + "x" + high);
            }

            yield return ShowTitleAndWait();
            yield return WaitSeconds(0.6f);
            yield return OverlapShot("title");
            Flow.DismissTitle();
            yield return WaitSeconds(0.6f);

            // The room list a battle opens.
            Ui.SelectModeForTesting(MenuMode.Versus3);
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "the room list");
            yield return WaitSeconds(0.5f);
            yield return OverlapShot("rooms");
            yield return ClickButton("Btn_CloseRooms");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 5f, "back at the menu");
            Ui.SelectModeForTesting(MenuMode.Solo);
            yield return WaitSeconds(0.5f);
            yield return OverlapShot("home");

            foreach ((string open, string close, string label) in new[]
            {
                ("Btn_Profile", "Btn_CloseProfile", "profile"),
                ("Btn_Shop", "Btn_CloseShop", "shop"),
                ("Btn_BattlePass", "Btn_CloseBattlePass", "battle-pass"),
                ("Btn_Achievements", "Btn_CloseAchievements", "achievements"),
                ("Btn_Customize", "Btn_CloseCustomize", "customise"),
            })
            {
                yield return WaitUntil(() => IsShown(open), 5f, label + "'s way in");
                yield return ClickButton(open);
                yield return WaitSeconds(0.8f);
                yield return OverlapShot(label);
                yield return ClickButton(close);
                yield return WaitSeconds(0.8f);
            }

            yield return ClickButton("Btn_ModeChip");
            yield return WaitSeconds(0.6f);
            yield return OverlapShot("modes");
            yield return ClickButton("Btn_ModesBack");
            yield return WaitSeconds(0.4f);

            yield return ClickButton("Btn_HomeSettings");
            yield return WaitSeconds(0.5f);
            for (int tab = 0; tab < 3; tab++)
            {
                yield return ClickButton("Btn_SettingsTab" + tab);
                yield return WaitSeconds(0.3f);
                yield return OverlapShot("settings-tab" + tab);
            }

            yield return ClickButton("Btn_SettingsCredits");
            yield return WaitSeconds(0.6f);
            yield return OverlapShot("credits");
            yield return ClickButton("Btn_CloseCredits");
            yield return WaitSeconds(0.4f);
            if (IsShown("Btn_CloseSettings"))
            {
                yield return ClickButton("Btn_CloseSettings");
                yield return WaitSeconds(0.4f);
            }

            if (Flow.TitleShowing)
            {
                yield return OverlapShot("title");
                Flow.DismissTitle();
                yield return WaitSeconds(0.4f);
            }

            yield return ClickButton("Btn_SoloSetup");
            yield return WaitSeconds(0.5f);
            yield return OverlapShot("solo-setup");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.4f);

            // A match: the HUD, the pause window, the result between rounds, the decided set and its window.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, "fighting");
            yield return WaitSeconds(1f);
            yield return OverlapShot("hud");
            yield return SetWindow(1600, 720);
            yield return OverlapShot("hud-1600x720");
            yield return SetWindow(1280, 720);
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.5f);
            yield return OverlapShot("pause");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.5f);

            HoldResults(ResultHoldSeconds);
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won");
            yield return WaitSeconds(1f);
            yield return OverlapShot("result-next-round");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "second round");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set won");
            yield return WaitSeconds(1f);
            yield return OverlapShot("result-set");
            yield return ClickButton("Btn_ResultDetails");
            yield return WaitSeconds(0.5f);
            yield return OverlapShot("result-window");
            CheckClearOfName("Result_StatName" + View.LocalSlot, "Result_You" + View.LocalSlot, 10f, "the result's \"me\" tag stands after the name");

            // The training ground, and its HUD.
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && !Flow.Launcher.IsBusy, 8f, "back at the menu");
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Btn_Training");
            yield return WaitUntil(() => Flow != null && Flow.TrainingScene && IsFighting, 30f, "the training ground");
            yield return WaitSeconds(1.5f);
            yield return OverlapShot("training");

            Check(_overlaps == 0, "no screen has things running into each other: " + _overlaps);
            Check(_seams == 0, "no sticker is worn on a plate too small for its ends (2026-11-29): " + _seams);
            Check(_tilts == 0, "every sticker stands level at rest and every sticker button leans when pointed at (story 059): " + _tilts);
        }

        int _seams;

        IEnumerator OverlapShot(string label)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            _overlaps += FindOverlaps(label);
            _seams += FindSeams(label);
            _tilts += FindTilts(label);
            yield return Screenshot("ov-" + label);
        }

        /// <summary>
        /// Logs every dressed plate on one screen whose sticker's two ends meet with no middle between them
        /// (the user, 2026-11-29: the customise window's arrows and the mode page's dots showed a step down
        /// their middle), and returns how many there are.
        /// </summary>
        int FindSeams(string label)
        {
            int found = 0;
            int dressed = 0;
            foreach (StickerFace face in FindObjectsByType<StickerFace>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!face.Dressed)
                {
                    continue;
                }

                dressed++;
                if (face.Seamed)
                {
                    found++;
                    Rect rect = ((RectTransform)face.transform).rect;
                    Log("[seam] " + label + ": " + PathOf(face.transform) + " wears " + face.PieceName + " at " + rect.width.ToString("F0") + "x" + rect.height.ToString("F0"));
                }
            }

            Log("[seam] " + label + ": " + found + " found among " + dressed);
            return found;
        }

        /// <summary>A drawn thing that may run into another: a dressed plate (its outline's box and its sticker's) or a line of words.</summary>
        struct Drawn
        {
            public Transform Owner;
            public Transform Screen;
            public Rect Solid;
            public Rect Outer;
            public bool Words;
            public string Name;
        }

        /// <summary>Logs every pair on one screen that runs into each other, and returns how many there are.</summary>
        int FindOverlaps(string label)
        {
            var drawn = new List<Drawn>();
            var corners = new Vector3[4];
            foreach (StickerFace face in FindObjectsByType<StickerFace>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                Image image = face.GetComponent<Image>();
                if (!face.Dressed || image.canvas == null || image.canvas.renderMode == RenderMode.WorldSpace || image.color.a < 0.1f)
                {
                    continue;
                }

                Rect solid = ScreenBox(face.transform as RectTransform, corners);
                Transform sticker = face.transform.Find("Sticker");
                Rect outer = sticker != null ? ScreenBox(sticker as RectTransform, corners) : solid;
                drawn.Add(new Drawn { Owner = face.transform, Screen = ScreenOf(face.transform), Solid = solid, Outer = outer, Name = face.name });
            }

            foreach (Text text in FindObjectsByType<Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (text.canvas == null || text.canvas.renderMode == RenderMode.WorldSpace || text.color.a < 0.1f || string.IsNullOrEmpty(text.text) || text.GetComponentInParent<Mask>() != null)
                {
                    continue;
                }

                // Words written on a dressed plate of their own are that plate's: whether it runs into
                // something is judged with the plate; only words standing on their own, or running off their
                // plate, are judged by themselves.
                StickerFace own = text.GetComponentInParent<StickerFace>();
                if (WordsBox(text, out Rect words)
                    && (own == null || !own.Dressed || !Contains(ScreenBox(own.transform as RectTransform, corners), words)))
                {
                    drawn.Add(new Drawn { Owner = text.transform, Screen = ScreenOf(text.transform), Solid = words, Outer = words, Words = true, Name = text.name + " '" + text.text.Replace("\n", " ") + "'" });
                }
            }

            int found = 0;
            for (int i = 0; i < drawn.Count; i++)
            {
                for (int j = i + 1; j < drawn.Count; j++)
                {
                    Drawn a = drawn[i];
                    Drawn b = drawn[j];
                    if (a.Screen != b.Screen || a.Owner.IsChildOf(b.Owner) || b.Owner.IsChildOf(a.Owner) || MeantToCross(a.Owner, b.Owner))
                    {
                        continue;
                    }

                    // One laid wholly on the other (a window's contents on its panel, a label on its plate) is
                    // meant; what counts is two that cross each other's edges, or stand so close that one's
                    // white border runs onto the other.
                    string kind = null;
                    bool laidOn = Contains(a.Solid, b.Solid) || Contains(b.Solid, a.Solid);
                    if (!a.Words && !b.Words)
                    {
                        kind = laidOn ? null
                            : Runs(a.Solid, b.Solid) ? "plates across each other"
                            : Runs(a.Outer, b.Solid) || Runs(b.Outer, a.Solid) ? "a white border over a neighbour" : null;
                    }
                    else if (a.Words && b.Words)
                    {
                        kind = Runs(a.Solid, b.Solid) ? "words over words" : null;
                    }
                    else
                    {
                        kind = !laidOn && Runs(a.Solid, b.Solid) ? "words across a plate's edge" : null;
                    }

                    if (kind != null)
                    {
                        found++;
                        Log("[ov] " + label + ": " + kind + ": " + PathOf(a.Owner) + " <-> " + PathOf(b.Owner) + " (" + a.Name + " / " + b.Name + ")");
                    }
                }
            }

            Log("[ov] " + label + ": " + found + " found among " + drawn.Count);
            return found;
        }

        /// <summary>
        /// Two that cross on purpose: a window's title plate standing on its plate's top edge (story 052),
        /// and a slider's knob on its track.
        /// </summary>
        static bool MeantToCross(Transform a, Transform b)
        {
            bool titleOnPlate = (a.name == "Header" && b.name == "Plate") || (a.name == "Plate" && b.name == "Header");
            bool knobOnTrack = ((a.name == "Handle" && b.name == "Background") || (a.name == "Background" && b.name == "Handle"))
                && a.GetComponentInParent<Slider>() == b.GetComponentInParent<Slider>();
            return (titleOnPlate && a.parent == b.parent) || knobOnTrack;
        }

        /// <summary>True when <paramref name="inner"/> lies wholly within <paramref name="outer"/>, give or take the allowance.</summary>
        static bool Contains(Rect outer, Rect inner)
        {
            float allowance = OverlapAllowance * Screen.height / 720f;
            return inner.xMin >= outer.xMin - allowance && inner.xMax <= outer.xMax + allowance && inner.yMin >= outer.yMin - allowance && inner.yMax <= outer.yMax + allowance;
        }

        static bool Runs(Rect a, Rect b)
        {
            float wide = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float high = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            float allowance = OverlapAllowance * Screen.height / 720f;
            return wide > allowance && high > allowance;
        }

        static Rect ScreenBox(RectTransform rect, Vector3[] corners)
        {
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        /// <summary>Where the letters of a text are drawn, on the screen.</summary>
        static bool WordsBox(Text text, out Rect box)
        {
            IList<UIVertex> verts = text.cachedTextGenerator.verts;
            box = default;
            if (verts.Count == 0)
            {
                return false;
            }

            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            float unitsPerPixel = 1f / Mathf.Max(0.0001f, text.pixelsPerUnit);
            int visible = Mathf.Min(verts.Count, text.cachedTextGenerator.characterCountVisible * 4);
            for (int k = 0; k < visible; k++)
            {
                Vector3 world = text.rectTransform.TransformPoint(verts[k].position * unitsPerPixel);
                min = Vector2.Min(min, world);
                max = Vector2.Max(max, world);
            }

            box = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return box.width > 1f && box.height > 1f;
        }

        /// <summary>The screen (the canvas's child) a part of the UI is on.</summary>
        static Transform ScreenOf(Transform part)
        {
            Transform screen = part;
            while (screen.parent != null && screen.parent.GetComponent<Canvas>() == null)
            {
                screen = screen.parent;
            }

            return screen;
        }

        static string PathOf(Transform part)
        {
            string path = part.name;
            for (Transform up = part.parent; up != null && up.GetComponent<Canvas>() == null; up = up.parent)
            {
                path = up.name + "/" + path;
            }

            return path;
        }
    }
}
#endif
