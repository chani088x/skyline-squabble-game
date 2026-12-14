#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 079: the first-run tutorial. From cleared preferences, the first play is the tutorial, on the
    /// training ground against its dummy (the user, 2026-12-01): each of its twelve steps shows its card and
    /// passes when done (here, on a keyboard), it ends on the menu marked as seen with the settings as they
    /// were and the training run untouched, and the next play is the chosen mode. It can be skipped.
    /// The cards for a keyboard, a pad and a touch screen, and in English, are pictured.
    /// Story 125 (the feedback session's 2026-12-07 item 9): the card stays cream; a key is green while it is held
    /// and all of a card's keys once its step is done; a card with no key shows a check when done; picking up shows
    /// no key but an arrow over the hammer, and the snack's step an arrow at the snack until it is in the pouch;
    /// the tank's step is gone, and with it the training ground's defence force.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The card's own colour, cream, done or not.
        static readonly Color TutorialCream = new Color32(0xFB, 0xF8, 0xF3, 0xFF);

        // The arrow over a thing on the ground, in the canvas's units: how far inside the screen's edge it stays, how
        // far over the thing it sits with its bob, and how near the thing's place across the screen it must be.
        const float TutorialArrowMargin = 110f;
        const float TutorialArrowOver = 100f;
        const float TutorialArrowUnder = 140f;
        const float TutorialArrowAcross = 25f;
        const float TutorialArrowHalf = 48f;
        const float TutorialEdgeSlack = 14f;

        /// <summary>How far past the snack the monster is put so the snack is behind the camera that follows it.</summary>
        const float SnackLeftBehindMetres = 30f;

        // A turn of the view too small to pass the look step, and a stick pushed part of the way.
        const float TutorialSmallTurn = 6f;
        const float TutorialStickPush = 0.6f;
        const int TutorialSteps = 12;

        TutorialDirector Tutor => Flow.Tutorial;

        bool TutorialCardIsCream => NearColour(Ui.TutorialCardColour, TutorialCream);

        IEnumerator WaitForStep(TutorialStep step, float seconds)
        {
            yield return WaitUntil(() => Tutor.Active && !Tutor.Progress.Finished && Tutor.Progress.Current == step && !Tutor.Progress.Done, seconds, "the tutorial's step " + step);

            // The card is drawn in the frame after the step begins.
            yield return WaitSeconds(0.15f);
        }

        /// <summary>Waits until a step is done and its card shows it; the next card comes a moment later.</summary>
        IEnumerator WaitForStepDone(TutorialStep step, float seconds)
        {
            yield return WaitUntil(() => Tutor.Active && !Tutor.Progress.Finished && Tutor.Progress.Current == step && Tutor.Progress.Done, seconds, "the tutorial's step " + step + " is done");
            yield return null;
            yield return null;
        }

        IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        IEnumerator StartTutorialFromTheMenu()
        {
            yield return WaitSeconds(1.5f);
            Check(!Flow.Settings.TutorialSeen, "a first run has not seen the tutorial");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the loading screen comes up");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && Flow.TrainingScene, 40f, "the training ground is loaded");
            yield return WaitUntil(() => IsFighting && Tutor.Active, 15f, "the tutorial match is on");
            yield return WaitSeconds(0.6f);
        }

        /// <summary>Waits for the main scene's menu after the tutorial has left the training ground.</summary>
        IEnumerator BackOnTheMainMenu()
        {
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && !Flow.TrainingScene && Flow.State == AppState.Menu, 40f, "back on the menu");
        }

        /// <summary>
        /// The arrow for a thing on the ground (story 125): over the thing pointing down while it is on the screen,
        /// clear of the card; at the screen's edge on the thing's side when it is not.
        /// </summary>
        void CheckItemArrow(GroundItem item, string what)
        {
            GameObject root = GameObject.Find("Tutorial");
            Vector2 size = root != null ? ((RectTransform)root.transform).rect.size : new Vector2(1920f, 1080f);
            var reach = new Vector2((size.x * 0.5f) - TutorialArrowMargin, (size.y * 0.5f) - TutorialArrowMargin);
            MeshRenderer bubble = View.GroundItems.BubbleOf(item.Id);
            Vector3 top = bubble != null ? new Vector3(bubble.bounds.center.x, bubble.bounds.max.y, bubble.bounds.center.z) : new Vector3(item.Position.x, 0f, item.Position.y);
            Camera camera = View.MainCamera;
            Vector3 seen = camera.WorldToViewportPoint(top);
            var on = new Vector2((seen.x - 0.5f) * size.x, (seen.y - 0.5f) * size.y);
            bool visible = seen.z > 0f && Mathf.Abs(on.x) <= reach.x && Mathf.Abs(on.y) <= reach.y;
            Vector2 arrow = Ui.TutorialArrowAt;
            float degrees = Ui.TutorialArrowDegrees;
            Vector3 fromCamera = camera.transform.InverseTransformPoint(top);
            Log("[tutorial] arrow for " + what + ": the thing is seen at " + on.ToString("F0") + (visible ? " on the screen" : seen.z > 0f ? " off the screen" : " behind the view") + " (" + fromCamera.ToString("F1")
                + " from the camera); the arrow " + (Ui.TutorialItemPointed ? "is up" : "is not up") + " at " + arrow.ToString("F0") + " turned " + degrees.ToString("F0") + (Ui.TutorialArrowOnItem ? ", over the thing" : ", at the edge"));
            Check(Ui.TutorialItemPointed && IsShown("Tutorial_Arrow") && Ui.TutorialPointedAt == null, "an arrow is up for " + what);
            if (visible)
            {
                Check(Ui.TutorialArrowOnItem && Mathf.Abs(Mathf.DeltaAngle(degrees, 180f)) < 0.5f, "it points down at " + what + ": turned " + degrees.ToString("F0"));
                Check(Mathf.Abs(arrow.x - on.x) < TutorialArrowAcross && arrow.y > on.y - TutorialArrowUnder && arrow.y < on.y + TutorialArrowOver,
                    "it sits over " + what + ": " + arrow.ToString("F0") + " for " + on.ToString("F0"));
                RectTransform card = (RectTransform)GameObject.Find("Tutorial_Card").transform;
                float cardBottom = card.anchoredPosition.y - (card.sizeDelta.y * 0.5f);
                bool beside = Mathf.Abs(arrow.x) >= (card.sizeDelta.x * 0.5f) + TutorialArrowHalf;
                Check(beside || arrow.y <= cardBottom - TutorialArrowHalf || arrow.y >= card.anchoredPosition.y + (card.sizeDelta.y * 0.5f) + TutorialArrowHalf,
                    "and it is not drawn over the card: " + arrow.ToString("F0") + ", the card's bottom at " + cardBottom.ToString("F0"));
            }
            else
            {
                bool atEdge = Mathf.Abs(Mathf.Abs(arrow.x) - reach.x) < TutorialEdgeSlack || Mathf.Abs(Mathf.Abs(arrow.y) - reach.y) < TutorialEdgeSlack;
                Check(!Ui.TutorialArrowOnItem && atEdge, "off the screen, it sits at the screen's edge: " + arrow.ToString("F0"));
                Check(Mathf.Abs(fromCamera.x) < 1f || Mathf.Abs(arrow.x) < 1f || (arrow.x > 0f) == (fromCamera.x > 0f), "on the side " + what + " is on: " + arrow.x.ToString("F0") + " for " + fromCamera.x.ToString("F1"));
            }
        }

        IEnumerator TutorialScenario()
        {
            yield return StartTutorialFromTheMenu();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            LocalPlayerInput input = Flow.LocalInput;
            Check(Tutor.Active && game.Endless && !game.GroundItems, "the first play is the tutorial: no clock, nothing random on the ground");
            Check(Flow.TrainingScene && Flow.TutorialScene && Flow.Training.Tracker == null && Flow.Session.DisplayName(1 - View.LocalSlot) == Strings.DummyName,
                "it is played on the training ground, against its dummy, without the course's quests");
            Check(Flow.Defence == null, "the training ground has no defence force");
            Check(!IsShown("Inventory") && !IsShown("Quest_Panel"), "the course's pieces of the HUD are not shown");
            Check(Ui.TutorialCardText == Strings.TutorialStepName(TutorialStep.Move) && Ui.TutorialGlyphText == "W A S D", "the first card: " + Ui.TutorialCardText + " " + Ui.TutorialGlyphText);
            Check(TutorialProgress.Order.Length == TutorialSteps && Ui.TutorialProgressText == "1 / " + TutorialSteps, "it is the first of twelve: " + Ui.TutorialProgressText);
            Check(TutorialCardIsCream && Ui.TutorialLitText.Length == 0 && !Ui.TutorialCheckShown, "the card is cream, with no key lit: '" + Ui.TutorialLitText + "'");
            yield return Screenshot("01-move");

            // A key is green while it is held, each of the four by itself: left and right together move nothing.
            SetKey(Key.A, true);
            SetKey(Key.D, true);
            yield return Frames(4);
            Check(Ui.TutorialLitText == "A D" && !Tutor.Progress.Done, "the keys held are lit, and only those: '" + Ui.TutorialLitText + "'");
            Check(TutorialCardIsCream, "and the card is still cream: " + Ui.TutorialCardColour);
            yield return Screenshot("01b-keys-held-are-green");
            SetKey(Key.A, false);
            SetKey(Key.D, false);
            yield return Frames(4);
            Check(Ui.TutorialLitText.Length == 0, "let go, they are cream again: '" + Ui.TutorialLitText + "'");

            // Move, look, jump, dash.
            yield return StandInTheOpen();
            SetKey(Key.W, true);
            yield return WaitForStep(TutorialStep.Look, 6f);
            SetKey(Key.W, false);
            Check(Ui.TutorialGlyphText == Strings.TutorialMouse, "the look card shows the mouse: " + Ui.TutorialGlyphText);
            yield return WaitSeconds(0.5f);
            Check(Ui.TutorialLitText.Length == 0, "with the view still, the mouse is not lit: '" + Ui.TutorialLitText + "'");
            _lookBurst = new Vector2(TutorialSmallTurn, 0f) / input.MouseSensitivity;
            yield return Frames(3);
            Check(Ui.TutorialLitText == Strings.TutorialMouse && !Tutor.Progress.Done, "while the view turns the mouse is lit: '" + Ui.TutorialLitText + "'");
            yield return WaitSeconds(0.6f);
            Check(Ui.TutorialLitText.Length == 0 && !Tutor.Progress.Done, "and a moment after the turn it is not: '" + Ui.TutorialLitText + "'");
            _lookBurst = new Vector2(130f, 0f) / input.MouseSensitivity;
            yield return WaitForStep(TutorialStep.Jump, 4f);
            yield return Screenshot("02-jump");
            yield return PulseKey(Key.Space);
            yield return WaitForStepDone(TutorialStep.Jump, 3f);
            Check(Ui.TutorialLitText == Ui.TutorialGlyphText && Ui.TutorialLitText.Length > 0, "the step done, its key is green: '" + Ui.TutorialLitText + "'");
            Check(TutorialCardIsCream && !Ui.TutorialCheckShown, "the card stays cream, and a card with a key has no check: " + Ui.TutorialCardColour);
            yield return Screenshot("02b-jump-done-key-green");
            yield return WaitForStep(TutorialStep.Dash, 4f);
            Check(Ui.TutorialLitText.Length == 0, "the next card starts with nothing lit: '" + Ui.TutorialLitText + "'");
            yield return PulseKey(Key.LeftShift);

            // Pull a building up, throw it, slap the opponent the tutorial brings near.
            yield return WaitForStep(TutorialStep.Pull, 4f);
            Check(Ui.TutorialGlyphText == input.KeyLabel(RebindSlot.Action), "the pull card shows the action key: " + Ui.TutorialGlyphText);
            int building = NearestStandingBuilding(sim, SimMe.Position);
            bool pulled = false;
            yield return PullBuilding(building, ok => pulled = ok);
            yield return WaitForStep(TutorialStep.Throw, 4f);
            AimAt(SimMe.Position + new Vector2(0f, 30f));
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return WaitForStep(TutorialStep.Slap, 5f);
            Check(Ui.TutorialGlyphText == input.KeyLabel(RebindSlot.Slap), "the slap card shows the slap key: " + Ui.TutorialGlyphText);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.5f);
            yield return PulseSlap();

            // The HUD: the arrow at the health bar; there is no map to point at any more (story 103). Looked at, it
            // is done with a check beside its name: it has no key to light.
            yield return WaitForStep(TutorialStep.Health, 5f);
            yield return WaitSeconds(0.4f);
            Check(Ui.TutorialPointedAt != null && !Ui.TutorialItemPointed, "the arrow points at the health bar");
            Check(Ui.TutorialGlyphText.Length == 0 && !Ui.TutorialCheckShown, "the health card has no key, and no check yet");
            yield return Screenshot("03-health");
            yield return WaitForStepDone(TutorialStep.Health, 5f);
            Check(Ui.TutorialCheckShown && TutorialCardIsCream, "done, a check shows beside its name and the card stays cream: " + Ui.TutorialCardColour);
            yield return Screenshot("04-health-done-check");

            // Pick the hammer up: no key on the card, an arrow over the hammer instead.
            yield return WaitForStep(TutorialStep.PickUp, 5f);
            Check(sim.GroundItems.Count == 1 && sim.GroundItems[0].Kind == GroundItemKind.Hammer, "a hammer lies near");
            AimAt(sim.GroundItems[0].Position);
            yield return WaitSeconds(0.9f);
            Check(Ui.TutorialGlyphText.Length == 0 && !Ui.TutorialCheckShown, "the pick-up card shows no key: '" + Ui.TutorialGlyphText + "'");
            CheckItemArrow(sim.GroundItems[0], "the hammer");
            Check(Ui.TutorialArrowOnItem, "looked at, the hammer is on the screen and the arrow over it");
            yield return Screenshot("05-pick-up");
            SimMe.Position = sim.GroundItems[0].Position;
            yield return WaitForStepDone(TutorialStep.PickUp, 4f);
            Check(Ui.TutorialCheckShown && !Ui.TutorialItemPointed && TutorialCardIsCream, "picked up: a check, the arrow gone, the card cream");
            yield return Screenshot("05c-pick-up-done-check");

            // Swing it, eat a snack, throw the hammer away.
            yield return WaitForStep(TutorialStep.Weapon, 4f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return WaitForStep(TutorialStep.Snack, 4f);
            Check(sim.GroundItems.Count == 1 && GroundItem.IsSnack(sim.GroundItems[0].Kind) && SimMe.Health < game.MaxHealth, "a snack lies near, and the monster can eat");

            // The snack lies behind the monster. Where it lies, the camera, which follows farther back, still has it in
            // front. So the monster walks on past where the camera can see it: with the view kept the same way the
            // snack is behind the view, and the arrow is at the screen's edge on its side.
            Check(Ui.TutorialGlyphText == input.KeyLabel(RebindSlot.Eat), "the snack card shows the eat key: " + Ui.TutorialGlyphText);
            CheckItemArrow(sim.GroundItems[0], "the snack");
            yield return Screenshot("06-snack");
            Vector2 snack = sim.GroundItems[0].Position;
            Vector2 onward = (SimMe.Position - snack).normalized;
            SimMe.Position = snack + (onward * SnackLeftBehindMetres);
            AimAt(snack + (onward * (SnackLeftBehindMetres * 2f)));
            yield return WaitSeconds(0.9f);
            CheckItemArrow(sim.GroundItems[0], "the snack left behind");
            Check(!Ui.TutorialArrowOnItem, "the snack is behind the view and the arrow at the edge");
            yield return Screenshot("06b-snack-arrow-at-the-edge");
            _lookTarget = null;
            SetKey(Key.E, true);
            yield return Frames(4);
            Check(Ui.TutorialLitText == Ui.TutorialGlyphText && !Tutor.Progress.Done, "the eat key held with nothing to eat is lit, and the step is not done: '" + Ui.TutorialLitText + "'");
            SetKey(Key.E, false);
            yield return Frames(4);
            Check(Ui.TutorialLitText.Length == 0, "and cream again when let go: '" + Ui.TutorialLitText + "'");
            SimMe.Position = sim.GroundItems[0].Position;
            yield return WaitUntil(() => SimMe.Pouch != MonsterState.NoItem, 2f, "the snack is in the pouch");
            yield return Frames(3);
            Check(!Ui.TutorialItemPointed && !IsShown("Tutorial_Arrow"), "with the snack in the pouch the arrow is gone");
            yield return PulseKey(Key.E);
            yield return WaitForStepDone(TutorialStep.Snack, 3f);
            Check(Ui.TutorialLitText == Ui.TutorialGlyphText && Ui.TutorialLitText.Length > 0, "eaten, the eat key is green: '" + Ui.TutorialLitText + "'");
            yield return WaitForStep(TutorialStep.Drop, 4f);
            Check(Ui.TutorialProgressText == TutorialSteps + " / " + TutorialSteps, "throwing the weapon away is the last step: " + Ui.TutorialProgressText);
            yield return PulseKey(Key.Q);

            // That was the last step: there is no tank to grab any more (story 125).
            yield return WaitUntil(() => Tutor.Ending || !Tutor.Active, 6f, "the tutorial ends after the weapon is thrown away");
            yield return WaitSeconds(0.3f);
            Check(sim.TankCount == 0 && Flow.Defence == null, "no tank came, and there is no defence force to send one");
            Check(Ui.TutorialCardText == Strings.TutorialDone && Ui.TutorialGlyphText.Length == 0, "the last card: " + Ui.TutorialCardText + " " + Ui.TutorialGlyphText);
            Check(Ui.TutorialCheckShown && TutorialCardIsCream, "it is cream too, with a check: " + Ui.TutorialCardColour);
            yield return Screenshot("08-done");
            yield return BackOnTheMainMenu();
            Check(Flow.State == AppState.Menu && Flow.Settings.TutorialSeen && !Tutor.Active, "the tutorial ends on the menu, marked as seen");
            Check(game.Endless && !game.GroundItems, "the training ground's settings are as they were");
            GameConfig match = Flow.Config;
            Check(!match.Endless && match.GroundItems, "the match's settings are untouched");
            Check(!AppSession.Current.Profile.TrainingStarted && AppSession.Current.Profile.Stage == 0, "the tutorial saves no training run");
            _lookTarget = null;

            // The next play is the chosen mode.
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            Check(!Tutor.Active && Ui.TutorialCardText.Length == 0, "the next play is a plain solo match");
        }

        static int NearestStandingBuilding(GameSimulation sim, Vector2 from)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            foreach (BuildingState building in sim.Buildings)
            {
                float distance = (building.Position - from).sqrMagnitude;
                if (building.Phase == BuildingPhase.Standing && distance < bestDistance)
                {
                    best = building.Index;
                    bestDistance = distance;
                }
            }

            return best;
        }

        IEnumerator TutorialSkipScenario()
        {
            yield return StartTutorialFromTheMenu();
            if (Flow.LocalInput.TouchMode)
            {
                yield return ClickButton("Btn_TutorialSkip");
            }
            else
            {
                Check(!IsShown("Btn_TutorialSkip"), "with a locked mouse the skip is not a button on the HUD");
                yield return PulseKey(Key.Escape);
                yield return WaitSeconds(0.5f);
                Check(ButtonText("Btn_SettingsToMenu") == Strings.TutorialSkip, "pausing offers to skip: " + ButtonText("Btn_SettingsToMenu"));
                yield return Screenshot("09-pause-offers-skip");
                yield return ClickButton("Btn_SettingsToMenu");
            }

            yield return BackOnTheMainMenu();
            GameConfig game = Flow.Config;
            Check(Flow.Settings.TutorialSeen && !Tutor.Active && !game.Endless && game.GroundItems, "skipping marks the tutorial seen, back on the main menu");
            yield return Screenshot((Flow.LocalInput.TouchMode ? "touch-" : string.Empty) + "10-after-skip");
        }

        /// <summary>The cards on this device; on a keyboard also with a pad and in English.</summary>
        IEnumerator TutorialLookScenario()
        {
            yield return StartTutorialFromTheMenu();
            LocalPlayerInput input = Flow.LocalInput;
            GameSimulation sim = Flow.Session.Simulation;
            bool touch = input.TouchMode;
            string prefix = touch ? "touch-" : "keys-";
            yield return Screenshot(prefix + "01-move");
            if (touch)
            {
                Check(Ui.TutorialPointedAt != null, "on a touch screen the arrow points at the stick");
            }

            foreach (TutorialStep step in new[] { TutorialStep.Jump, TutorialStep.Pull, TutorialStep.PickUp, TutorialStep.Snack, TutorialStep.Drop })
            {
                Tutor.JumpToForTesting(step);
                yield return WaitSeconds(step == TutorialStep.PickUp || step == TutorialStep.Snack ? 0.9f : 0.4f);
                Log("[tutorial] " + prefix + step + ": " + Ui.TutorialCardText + " | " + Ui.TutorialGlyphText + (Ui.TutorialPointedAt != null ? " -> " + Ui.TutorialPointedAt.name : Ui.TutorialItemPointed ? " -> a thing on the ground" : string.Empty));
                if (step == TutorialStep.PickUp || step == TutorialStep.Snack)
                {
                    // The first such thing on the ground is the one the arrow is for.
                    GroundItem wanted = null;
                    foreach (GroundItem lying in sim.GroundItems)
                    {
                        if (step == TutorialStep.Snack ? GroundItem.IsSnack(lying.Kind) : GroundItem.IsWeapon(lying.Kind))
                        {
                            wanted = wanted ?? lying;
                        }
                    }

                    Check(wanted != null, "the " + step + " step has its thing on the ground");
                    if (wanted != null)
                    {
                        CheckItemArrow(wanted, "the " + step + " step's thing");
                    }

                    Check(step != TutorialStep.PickUp || Ui.TutorialGlyphText.Length == 0, "the pick-up card shows no control: '" + Ui.TutorialGlyphText + "'");
                }
                else if (touch && step != TutorialStep.Drop)
                {
                    Check(Ui.TutorialPointedAt != null, "on a touch screen the arrow points at the " + step + " button");
                }

                yield return Screenshot(prefix + "02-" + step.ToString().ToLowerInvariant());
            }

            if (touch)
            {
                // A tag lights while its on-screen control is used: the snack button with nothing to eat, a drag of
                // the view, the stick.
                Tutor.JumpToForTesting(TutorialStep.Snack);
                yield return WaitSeconds(0.3f);
                Check(Ui.TutorialLitText.Length == 0, "on a touch screen no tag is lit to begin with: '" + Ui.TutorialLitText + "'");
                input.Touch.SetButton(TouchButton.UseItem, true);
                yield return Frames(4);
                Check(Ui.TutorialLitText == Ui.TutorialGlyphText && Ui.TutorialLitText.Length > 0 && !Tutor.Progress.Done, "the snack button held, its tag is lit: '" + Ui.TutorialLitText + "'");
                yield return Screenshot("touch-03-button-held-is-green");
                input.Touch.SetButton(TouchButton.UseItem, false);
                yield return Frames(4);
                Check(Ui.TutorialLitText.Length == 0, "and not when let go: '" + Ui.TutorialLitText + "'");

                Tutor.JumpToForTesting(TutorialStep.Look);
                yield return WaitSeconds(0.5f);
                Check(Ui.TutorialGlyphText == Strings.TutorialDrag && Ui.TutorialLitText.Length == 0, "the look card's tag, not lit: " + Ui.TutorialGlyphText + " '" + Ui.TutorialLitText + "'");
                input.Touch.AddLook(new Vector2(0.03f, 0f));
                yield return Frames(3);
                Check(Ui.TutorialLitText == Strings.TutorialDrag && !Tutor.Progress.Done, "while a finger drags the view its tag is lit: '" + Ui.TutorialLitText + "'");
                yield return WaitSeconds(0.6f);
                Check(Ui.TutorialLitText.Length == 0, "and a moment after it is not: '" + Ui.TutorialLitText + "'");

                Tutor.JumpToForTesting(TutorialStep.Move);
                yield return WaitSeconds(0.3f);
                input.Touch.SetMove(new Vector2(0f, TutorialStickPush));
                yield return Frames(4);
                Check(Ui.TutorialLitText == Strings.TutorialStickZone, "the stick pushed, its tag is lit: '" + Ui.TutorialLitText + "'");
                input.Touch.SetMove(Vector2.zero);
                yield break;
            }

            // A pad: its own buttons.
            Tutor.JumpToForTesting(TutorialStep.Jump);
            _padState.leftStick = new Vector2(0f, 0.6f);
            SendPad();
            yield return WaitSeconds(0.2f);
            _padState.leftStick = Vector2.zero;
            SendPad();
            yield return WaitSeconds(0.3f);
            Check(input.UsingGamepad && Ui.TutorialGlyphText == Strings.PadJump, "with a pad, the jump card shows its button: " + Ui.TutorialGlyphText);
            Check(Ui.TutorialLitText.Length == 0, "not lit while it is not pressed: '" + Ui.TutorialLitText + "'");
            yield return Screenshot("pad-01-jump");
            Tutor.JumpToForTesting(TutorialStep.Pull);
            yield return WaitSeconds(0.3f);
            Check(Ui.TutorialGlyphText == Strings.PadAction, "with a pad, the pull card shows its trigger: " + Ui.TutorialGlyphText);
            yield return Screenshot("pad-02-pull");

            // A pad's button is green while it is held (the snack button, with nothing to eat), and a stick's tag
            // while the stick is pushed.
            Tutor.JumpToForTesting(TutorialStep.Snack);
            yield return WaitSeconds(0.3f);
            _padState = _padState.WithButton(GamepadButton.DpadLeft, true);
            SendPad();
            yield return Frames(4);
            Check(Ui.TutorialGlyphText == Strings.PadUseItem && Ui.TutorialLitText == Strings.PadUseItem && !Tutor.Progress.Done, "the pad's snack button held is lit: '" + Ui.TutorialLitText + "'");
            yield return Screenshot("pad-03-button-held-is-green");
            _padState = _padState.WithButton(GamepadButton.DpadLeft, false);
            SendPad();
            yield return Frames(4);
            Check(Ui.TutorialLitText.Length == 0, "and not when let go: '" + Ui.TutorialLitText + "'");

            Tutor.JumpToForTesting(TutorialStep.Look);
            yield return WaitSeconds(0.5f);
            Check(Ui.TutorialGlyphText == Strings.TutorialRightStick && Ui.TutorialLitText.Length == 0, "the look card's stick, not lit: " + Ui.TutorialGlyphText + " '" + Ui.TutorialLitText + "'");
            _padState.rightStick = new Vector2(TutorialStickPush, 0f);
            SendPad();
            yield return Frames(4);
            Check(Ui.TutorialLitText == Strings.TutorialRightStick && !Tutor.Progress.Done, "the right stick pushed, its tag is lit: '" + Ui.TutorialLitText + "'");
            _padState.rightStick = Vector2.zero;
            SendPad();
            yield return WaitSeconds(0.6f);
            Check(Ui.TutorialLitText.Length == 0, "and a moment after it is let go it is not: '" + Ui.TutorialLitText + "'");

            Tutor.JumpToForTesting(TutorialStep.Move);
            yield return WaitSeconds(0.3f);
            _padState.leftStick = new Vector2(0f, TutorialStickPush);
            SendPad();
            yield return Frames(4);
            Check(Ui.TutorialGlyphText == Strings.TutorialLeftStick && Ui.TutorialLitText == Strings.TutorialLeftStick, "the left stick pushed, its tag is lit: '" + Ui.TutorialLitText + "'");
            _padState.leftStick = Vector2.zero;
            SendPad();
            yield return WaitSeconds(0.3f);

            // English.
            Strings.Language = GameLanguage.English;
            Tutor.JumpToForTesting(TutorialStep.Drop);
            yield return WaitSeconds(0.4f);
            Check(Ui.TutorialCardText == "Drop", "in English: " + Ui.TutorialCardText);
            yield return Screenshot("en-01-drop");
            Strings.Language = GameLanguage.Korean;
        }
    }
}
#endif
