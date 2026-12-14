#if AUTOTEST
using System;
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Cue = SkylineSquabble.Presentation.AudioDirector.Cue;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 126: the map's introduction before a match's first round. "map-intro" plays a set alone and looks at the
    /// turn round the city, the Ferris wheel's card, the countdown after them, and the rounds that have none;
    /// "map-intro-skip" pauses it and skips it with a key; "map-intro-still" is the same with motion reduced;
    /// "map-intro-host" and "map-intro-client" are a room of two, where nobody skips and both count together;
    /// "map-intro-turn" takes the turn's pictures on the way round ("turn", degrees), for choosing how far it goes.
    /// Every other scenario runs without the introduction unless it is run with "intro=on".
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string MapIntroTag = "[map-intro] ";

        /// <summary>The part of the introduction that must still be to come when the loading screen has lifted.</summary>
        const float MapIntroSeenShare = 0.7f;

        /// <summary>How far the turn's camera may be off its circle, in metres, and off its bearing, in degrees.</summary>
        const float MapIntroCircleMetres = 1f;
        const float MapIntroBearingDegrees = 15f;

        /// <summary>How far a camera that should stand still may move, in metres.</summary>
        const float MapIntroStillMetres = 0.05f;

        /// <summary>How near to the time its clock said the introduction must last, and the count after it, in seconds.</summary>
        const float MapIntroClockSeconds = 0.6f;

        /// <summary>How far a screen's clock may be from the host's word, in seconds: its lead, and a frame.</summary>
        const float MapIntroClockLead = 0.15f;

        /// <summary>The film bars' share of the screen's height.</summary>
        const float MapIntroBarShare = 0.1f;

        /// <summary>How far out of the axle the wheel's own body ends, for looking whether anything else is in the way.</summary>
        const float MapIntroWheelClear = 4f;

        /// <summary>How long after the pause closes the next press is made: longer than the moment in which the introduction takes none.</summary>
        const float MapIntroAfterPauseSeconds = 0.6f;

        /// <summary>How far round the turn each picture of "map-intro" and of "map-intro-turn" is taken.</summary>
        static readonly float[] MapIntroCityShots = { 0.3f, 0.6f, 0.9f };
        static readonly float[] MapIntroTurnShots = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 0.96f };

        void SelectStory126(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "map-intro": routine = MapIntroScenario(); break;
                case "map-intro-skip": routine = MapIntroSkipScenario(); break;
                case "map-intro-still": routine = MapIntroStillScenario(); break;
                case "map-intro-host": routine = MapIntroRoomScenario(true); break;
                case "map-intro-client": routine = MapIntroRoomScenario(false); break;
                case "map-intro-turn": routine = MapIntroTurnScenario(); break;
            }
        }

        /// <summary>True once a round is on this screen with nothing over it: its countdown, or already its fight.</summary>
        bool MapIntroRoundOnScreen => Flow != null && View != null && Flow.State == AppState.InSession && View.MatchShown
            && !AppSession.Current.Covered && !AppSession.Current.IsLoading
            && (Latest.MatchPhase == MatchPhase.Countdown || Latest.MatchPhase == MatchPhase.Fighting);

        /// <summary>True while this screen shows a round's countdown with no introduction before it.</summary>
        bool MapIntroPlainCount => View.MapIntroLeft <= 0f && Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer <= Flow.Config.CountdownSeconds + 0.01f
            && View.CameraRig.CurrentShot != GameCamera.Shot.Intro && !IsShown("MapIntroScreen");

        static float MapIntroBearing(Vector3 at)
        {
            return Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg;
        }

        static string MapIntroWords(string objectName)
        {
            GameObject found = GameObject.Find(objectName);
            Text text = found != null ? found.GetComponentInChildren<Text>() : null;
            return text != null ? text.text : null;
        }

        /// <summary>A set alone: the first round begins with the turn and the wheel; the next round, a rematch and nothing else do; a new match does again.</summary>
        IEnumerator MapIntroScenario()
        {
            yield return WaitSeconds(1.5f);
            AudioDirector audio = Flow.Audio;
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, "the first round is on the screen");
            if (!MapIntroRoundOnScreen)
            {
                yield break;
            }

            float clearedAt = Time.realtimeSinceStartup;
            GameConfig config = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            float total = MapIntro.Seconds(config, true);
            float leftWhenClear = sim.IntroLeft;
            int ticksBefore = audio.TimesPlayed(Cue.Tick);
            Log(MapIntroTag + "the screen cleared with " + leftWhenClear.ToString("F2") + " s of the introduction's " + total.ToString("F2") + " s to come");
            Check(total > 0f && leftWhenClear > total * MapIntroSeenShare, "the first round begins with the introduction, most of it still to come: " + leftWhenClear.ToString("F2") + " s of " + total.ToString("F2"));
            Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer > config.CountdownSeconds, "the round's clock holds the introduction before its count: " + Latest.PhaseTimer.ToString("F2") + " s");
            Check(View.MapIntroShot == MapIntroShot.City && View.CameraRig.CurrentShot == GameCamera.Shot.Intro, "the camera is on the turn round the city: " + View.MapIntroShot + ", " + View.CameraRig.CurrentShot);
            Check(IsShown("MapIntroScreen") && IsShown("MapIntro_BarTop") && IsShown("MapIntro_BarBottom"), "the film bars are up");
            Check(!IsShown("Hud") && !IsShown("Hud_Signal"), "the HUD and the count wait for the introduction");
            Check(!IsShown("MapIntro_NamePlate"), "the wheel's name waits for the wheel");
            Check(Flow.MapIntroSkippable && IsShown("MapIntro_SkipPlate"), "alone, the way to skip is shown");
            Check(ticksBefore == 0, "no count has been heard: " + ticksBefore);

            // The turn: round the middle at one height and one distance, always the same way, ending across the city
            // from the wheel.
            Transform eye = View.CameraRig.transform;
            float lowest = float.MaxValue;
            float highest = float.MinValue;
            float nearest = float.MaxValue;
            float farthest = float.MinValue;
            float turned = 0f;
            bool oneWay = true;
            int samples = 0;
            int shots = 0;
            float bearing = MapIntroBearing(eye.position);
            float cityLeft = leftWhenClear - config.MapIntroGimmickSeconds;
            float limit = Time.realtimeSinceStartup + total + 3f;
            while (View.MapIntroShot == MapIntroShot.City && Time.realtimeSinceStartup < limit)
            {
                Vector3 at = eye.position;
                float flat = new Vector2(at.x, at.z).magnitude;
                lowest = Mathf.Min(lowest, at.y);
                highest = Mathf.Max(highest, at.y);
                nearest = Mathf.Min(nearest, flat);
                farthest = Mathf.Max(farthest, flat);
                float now = MapIntroBearing(at);
                float step = Mathf.DeltaAngle(bearing, now);
                turned += step;
                oneWay &= step > -0.01f;
                bearing = now;
                samples++;
                if (shots < MapIntroCityShots.Length && MapIntro.CityProgress(View.MapIntroLeft, config, true) >= MapIntroCityShots[shots])
                {
                    shots++;
                    yield return Screenshot("01-city-" + shots);
                }
                else
                {
                    yield return null;
                }
            }

            float expected = config.MapIntroCitySeconds > 0f ? config.MapIntroTurnDegrees * Mathf.Clamp01(cityLeft / config.MapIntroCitySeconds) : 0f;
            float endsAt = MapIntro.CityEndDegrees(WheelState.HomeOf(config), true);
            Log(MapIntroTag + "the turn: " + samples + " frames, " + turned.ToString("F1") + " degrees for " + expected.ToString("F1") + ", height " + lowest.ToString("F2") + " to " + highest.ToString("F2")
                + ", distance " + nearest.ToString("F2") + " to " + farthest.ToString("F2") + ", ending at bearing " + bearing.ToString("F1") + " for " + endsAt.ToString("F1"));
            Check(samples > 30 && oneWay && Mathf.Abs(turned - expected) < MapIntroBearingDegrees, "the camera goes round one way, as far as its time gives: " + turned.ToString("F1") + " degrees for " + expected.ToString("F1"));
            Check(highest - lowest < MapIntroCircleMetres && Mathf.Abs(highest - config.MapIntroEyeHeight) < MapIntroCircleMetres, "it keeps its height: " + lowest.ToString("F2") + " to " + highest.ToString("F2"));
            Check(Mathf.Abs(nearest - config.MapIntroEyeDistance) < MapIntroCircleMetres && Mathf.Abs(farthest - config.MapIntroEyeDistance) < MapIntroCircleMetres,
                "it keeps its distance from the middle: " + nearest.ToString("F2") + " to " + farthest.ToString("F2"));
            Check(Mathf.Abs(Mathf.DeltaAngle(bearing, endsAt)) < MapIntroBearingDegrees, "the turn ends across the city from the wheel: bearing " + bearing.ToString("F1") + " for " + endsAt.ToString("F1"));
            Check(shots == MapIntroCityShots.Length, "the turn's pictures were taken: " + shots);

            // The wheel: in the middle of the picture, whole between the bars, nothing in the way, its name and line up.
            yield return WaitUntil(() => View.MapIntroShot == MapIntroShot.Gimmick, 2f, "the wheel's picture comes after the turn");
            yield return null;
            yield return null;
            Vector3 axle = View.City.WheelStandPosition;
            float firstDistance = Vector3.Distance(eye.position, axle);
            yield return WaitSeconds(0.5f);
            Camera lens = View.CameraRig.View;
            Vector3 seen = lens.WorldToViewportPoint(axle);
            Vector3 top = lens.WorldToViewportPoint(axle + (Vector3.up * config.WheelRadius));
            Vector3 bottom = lens.WorldToViewportPoint(axle + (Vector3.down * config.WheelRadius));
            Check(seen.z > 0f && seen.x > 0.35f && seen.x < 0.65f, "the wheel is in the middle of the picture: " + seen.ToString("F2"));
            Check(top.y < 1f - MapIntroBarShare && bottom.y > MapIntroBarShare, "the whole wheel is between the film bars: from " + bottom.y.ToString("F2") + " to " + top.y.ToString("F2") + " of the height");
            Vector3 toEye = (eye.position - axle).normalized;
            bool blocked = Physics.Linecast(axle + (toEye * (config.WheelRadius + MapIntroWheelClear)), eye.position, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Check(!blocked, "nothing stands between the camera and the wheel" + (blocked ? ": " + hit.collider.name : string.Empty));
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Intro && IsShown("MapIntro_NamePlate") && MapIntroWords("MapIntro_NamePlate") == Strings.WheelName,
                "the wheel's name is up: " + MapIntroWords("MapIntro_NamePlate"));
            Check(IsShown("MapIntro_Line") && MapIntroWords("MapIntro_Line") == Strings.WheelIntroLine, "and its one line: " + MapIntroWords("MapIntro_Line"));
            GameObject plate = GameObject.Find("MapIntro_NamePlate");
            if (plate != null)
            {
                var corners = new Vector3[4];
                ((RectTransform)plate.transform).GetWorldCorners(corners);
                float plateTop = RectTransformUtility.WorldToScreenPoint(null, corners[1]).y / Screen.height;
                Check(plateTop <= bottom.y + 0.01f, "the name is under the wheel, not on it: its top at " + plateTop.ToString("F2") + " of the height, the wheel's rim at " + bottom.y.ToString("F2"));
            }

            Check(!IsShown("Hud") && !IsShown("Hud_Signal") && audio.TimesPlayed(Cue.Tick) == ticksBefore, "still no HUD, and no count seen or heard");
            yield return Screenshot("02-wheel");
            yield return WaitUntil(() => View.MapIntroShot != MapIntroShot.Gimmick || View.MapIntroLeft < 0.15f, config.MapIntroGimmickSeconds + 2f, "the wheel's picture runs");
            float lastDistance = Vector3.Distance(eye.position, axle);
            Check(firstDistance > 0f && lastDistance < firstDistance - 1f, "the camera comes nearer the wheel meanwhile: " + firstDistance.ToString("F1") + " m to " + lastDistance.ToString("F1") + " m");

            // Then the count, whole, behind the monster.
            yield return WaitUntil(() => View.MapIntroLeft <= 0f, 2f, "the introduction ends");
            float lasted = Time.realtimeSinceStartup - clearedAt;
            Check(Mathf.Abs(lasted - leftWhenClear) < MapIntroClockSeconds, "it lasted as long as its clock said: " + lasted.ToString("F2") + " s for " + leftWhenClear.ToString("F2"));
            yield return null;
            yield return null;
            Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer > config.CountdownSeconds - MapIntroClockSeconds, "the whole count follows: " + Latest.MatchPhase + ", " + Latest.PhaseTimer.ToString("F2") + " s");
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson, "the view is behind the monster: " + View.CameraRig.CurrentShot);
            Check(!IsShown("MapIntroScreen") && IsShown("Hud") && IsShown("Hud_Signal") && MapIntroWords("Hud_Signal") == Mathf.CeilToInt(config.CountdownSeconds).ToString(),
                "the bars are gone and the HUD counts from " + Mathf.CeilToInt(config.CountdownSeconds) + ": " + MapIntroWords("Hud_Signal"));
            yield return Screenshot("03-count");
            yield return WaitUntil(() => IsFighting, config.CountdownSeconds + 2f, "the fight begins");
            Check(audio.TimesPlayed(Cue.Tick) - ticksBefore == Mathf.CeilToInt(config.CountdownSeconds), "the count was heard once for each of its seconds: " + (audio.TimesPlayed(Cue.Tick) - ticksBefore));
            yield return WaitSeconds(1f);

            // The set's next round has none.
            yield return MapEndRound();
            yield return MapWaitForRound(Time.realtimeSinceStartup, "next round: the round before it ended");
            Check(MapIntroPlainCount && Flow.Session.Simulation.IntroLeft <= 0f, "the second round has no introduction: " + Latest.PhaseTimer.ToString("F2") + " s on the clock, " + View.CameraRig.CurrentShot);
            yield return Screenshot("04-second-round");
            yield return WaitUntil(() => IsFighting, 15f, "the second round is on");
            yield return WaitSeconds(1f);

            // Nor has a rematch.
            yield return MapEndRound();
            yield return WaitSeconds(1.5f);
            Check(!NextRoundCounting, "the set is decided");
            yield return ClickButton("Btn_Rematch");
            yield return MapWaitForRound(Time.realtimeSinceStartup, "rematch: asked");
            Check(MapIntroPlainCount && Flow.Session.Simulation.IntroLeft <= 0f, "a rematch has no introduction: " + Latest.PhaseTimer.ToString("F2") + " s on the clock, " + View.CameraRig.CurrentShot);
            yield return WaitUntil(() => IsFighting, 15f, "the rematch is on");
            yield return WaitSeconds(1f);

            // A new match, begun from the menu, has it again.
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow != null && Flow.State == AppState.Menu && !AppSession.Current.IsLoading, 30f, "back at the menu");
            yield return WaitSeconds(1.5f);
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, "a new match's first round is on the screen");
            Check(Flow.Session != null && Flow.Session.Simulation.IntroLeft > total * MapIntroSeenShare && View.CameraRig.CurrentShot == GameCamera.Shot.Intro,
                "a new match begins with the introduction again: " + (Flow.Session != null ? Flow.Session.Simulation.IntroLeft.ToString("F2") : "no session") + " s to come");
            yield return WaitSeconds(0.5f);
        }

        /// <summary>Alone: Esc pauses the introduction as it pauses a round, and any other key ends it and starts the count.</summary>
        IEnumerator MapIntroSkipScenario()
        {
            yield return WaitSeconds(1.5f);
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, "the first round is on the screen");
            if (!MapIntroRoundOnScreen)
            {
                yield break;
            }

            GameConfig config = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            yield return WaitSeconds(0.6f);
            string wanted = Ui.TouchActive ? Strings.Skip : string.Format(Strings.SkipHintFormat, "Space");
            Check(sim.IntroLeft > 1f && IsShown("MapIntro_SkipPlate") && MapIntroWords("MapIntro_Skip") == wanted,
                "the introduction runs and says how to skip: " + sim.IntroLeft.ToString("F2") + " s to come, \"" + MapIntroWords("MapIntro_Skip") + "\"");
            yield return Screenshot("01-skip-plate");

            // Esc is the pause, as in a round.
            yield return PulseKey(Key.Escape);
            yield return WaitSeconds(0.3f);
            float heldAt = sim.IntroLeft;
            Check(Flow.IsPaused && heldAt > 0f, "Esc opens the pause and skips nothing: " + heldAt.ToString("F2") + " s still to come");
            Check(!IsShown("MapIntroScreen"), "the pause is over the city alone");
            yield return Screenshot("02-paused");
            yield return WaitSeconds(1f);
            Check(heldAt > 0f && Mathf.Abs(sim.IntroLeft - heldAt) < 0.01f && Mathf.Abs(View.MapIntroLeft - heldAt) < MapIntroClockLead,
                "the introduction waits while the game is paused: " + sim.IntroLeft.ToString("F2") + " s, on the screen " + View.MapIntroLeft.ToString("F2"));
            yield return PulseKey(Key.Escape);
            // A press right after the pause closes was meant for the pause: the introduction takes none for a moment.
            yield return WaitSeconds(MapIntroAfterPauseSeconds);
            Check(!Flow.IsPaused && sim.IntroLeft > 0f && IsShown("MapIntroScreen"), "it goes on when the pause closes: " + sim.IntroLeft.ToString("F2") + " s to come");

            // Any other key ends it: the count begins at once, whole.
            float before = sim.IntroLeft;
            float pressedAt = Time.realtimeSinceStartup;
            yield return PulseKey(Key.F);
            yield return WaitUntil(() => sim.IntroLeft <= 0f && View.MapIntroLeft <= 0f, 1f, "a key press ends the introduction");
            float ended = Time.realtimeSinceStartup - pressedAt;
            Check(before > 1f && ended < 0.5f, "it ended at the key, with " + before.ToString("F2") + " s still to come, " + ended.ToString("F2") + " s after the press");
            yield return null;
            yield return null;
            Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer > config.CountdownSeconds - MapIntroClockSeconds, "the whole count is left: " + Latest.PhaseTimer.ToString("F2") + " s");
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson && !IsShown("MapIntroScreen") && IsShown("Hud_Signal"), "the view is behind the monster and the HUD counts: " + View.CameraRig.CurrentShot);
            yield return Screenshot("03-count-after-skip");
            yield return WaitUntil(() => IsFighting, config.CountdownSeconds + 2f, "the fight begins");
            float took = Time.realtimeSinceStartup - pressedAt;
            Check(Mathf.Abs(took - config.CountdownSeconds) < MapIntroClockSeconds, "the fight began a count after the key: " + took.ToString("F2") + " s");
            yield return WaitSeconds(0.5f);
        }

        /// <summary>With motion reduced: the same two pictures and the same length, from cameras that stand still.</summary>
        IEnumerator MapIntroStillScenario()
        {
            yield return WaitSeconds(1.5f);
            Flow.Settings.ReduceMotion = true;
            Flow.Settings.Save();
            SignMotion.Reduced = true;
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, "the first round is on the screen");
            if (!MapIntroRoundOnScreen)
            {
                yield break;
            }

            GameConfig config = Flow.Config;
            float total = MapIntro.Seconds(config, true);
            Transform eye = View.CameraRig.transform;
            Vector3 first = eye.position;
            float moved = 0f;
            int samples = 0;
            bool shot = false;
            float limit = Time.realtimeSinceStartup + total + 3f;
            while (View.MapIntroShot == MapIntroShot.City && Time.realtimeSinceStartup < limit)
            {
                moved = Mathf.Max(moved, Vector3.Distance(eye.position, first));
                samples++;
                if (!shot && samples > 20)
                {
                    shot = true;
                    yield return Screenshot("still-01-city");
                }
                else
                {
                    yield return null;
                }
            }

            float endsAt = MapIntro.CityEndDegrees(WheelState.HomeOf(config), true);
            Check(samples > 30 && moved < MapIntroStillMetres, "with motion reduced the city is shown from one place: moved " + moved.ToString("F3") + " m over " + samples + " frames");
            Check(samples > 30 && Mathf.Abs(Mathf.DeltaAngle(MapIntroBearing(first), endsAt)) < MapIntroBearingDegrees, "the place the turn would end at: bearing " + MapIntroBearing(first).ToString("F1") + " for " + endsAt.ToString("F1"));

            yield return WaitUntil(() => View.MapIntroShot == MapIntroShot.Gimmick, 2f, "the wheel's picture comes");
            yield return null;
            yield return null;
            first = eye.position;
            moved = 0f;
            samples = 0;
            shot = false;
            while (View.MapIntroShot == MapIntroShot.Gimmick && Time.realtimeSinceStartup < limit)
            {
                moved = Mathf.Max(moved, Vector3.Distance(eye.position, first));
                samples++;
                if (!shot && samples > 30)
                {
                    shot = true;
                    Check(IsShown("MapIntro_NamePlate") && Mathf.Abs(GameObject.Find("MapIntro_Card").transform.localScale.x - 1f) < 0.001f, "the wheel's name is up, at its own size");
                    yield return Screenshot("still-02-wheel");
                }
                else
                {
                    yield return null;
                }
            }

            Check(samples > 30 && moved < MapIntroStillMetres, "and the wheel from one place: moved " + moved.ToString("F3") + " m over " + samples + " frames");
            yield return WaitUntil(() => View.MapIntroLeft <= 0f, 2f, "the introduction ends");
            yield return null;
            yield return null;
            Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer > config.CountdownSeconds - MapIntroClockSeconds && View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson,
                "the count follows, behind the monster: " + Latest.PhaseTimer.ToString("F2") + " s, " + View.CameraRig.CurrentShot);
            yield return WaitUntil(() => IsFighting, config.CountdownSeconds + 2f, "the fight begins");
            yield return WaitSeconds(0.5f);
        }

        /// <summary>A room of two: both see the introduction on the host's clock, a key skips nothing, and the round after it has none.</summary>
        IEnumerator MapIntroRoomScenario(bool hosts)
        {
            string who = hosts ? "host" : "client";
            yield return WaitSeconds(1.5f);
            if (hosts)
            {
                yield return ClickButton("Btn_Host");
                yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "the room is open");
                yield return WaitUntil(() => Flow.Session.PresentCount == 2, 60f, "two in the room");
                Flow.SetRoomSize(2);
                yield return WaitSeconds(0.5f);
            }
            else
            {
                yield return JoinByAddress();
                yield return WaitUntil(() => Flow.State == AppState.Lobby && Flow.Session != null && Flow.Session.LocalSlot >= 0, 30f, "in the room");
                yield return WaitSeconds(1f);
            }

            if (Flow.Session != null && !Flow.Session.LocalReady)
            {
                yield return ClickButton("Btn_Ready");
            }

            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, who + ": the first round is on the screen");
            if (!MapIntroRoundOnScreen)
            {
                yield break;
            }

            GameConfig config = Flow.Config;
            float total = MapIntro.Seconds(config, true);
            float leftWhenClear = View.MapIntroLeft;
            Check(total > 0f && leftWhenClear > total * MapIntroSeenShare, who + ": the introduction is on, most of it still to come: " + leftWhenClear.ToString("F2") + " s of " + total.ToString("F2"));
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Intro && IsShown("MapIntroScreen") && !IsShown("Hud"), who + ": the camera turns behind the film bars, with no HUD: " + View.CameraRig.CurrentShot);
            Check(!Flow.MapIntroSkippable && !IsShown("MapIntro_SkipPlate"), who + ": a room shows no way to skip");

            // This screen's clock runs with the host's word.
            float worst = 0f;
            float until = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < until)
            {
                worst = Mathf.Max(worst, Mathf.Abs(View.MapIntroLeft - MapIntro.Left(Latest.MatchPhase, Latest.PhaseTimer, config)));
                yield return null;
            }

            Check(worst <= MapIntroClockLead, who + ": its clock stays with the host's: off by " + worst.ToString("F3") + " s at most");
            float before = View.MapIntroLeft;
            yield return PulseKey(Key.F);
            yield return PulseKey(Key.Space);
            yield return WaitSeconds(0.3f);
            Check(View.MapIntroLeft > 0f && View.MapIntroLeft > before - 1f, who + ": a key press skips nothing: " + before.ToString("F2") + " s to come before it, " + View.MapIntroLeft.ToString("F2") + " after");
            yield return Screenshot(who + "-01-city");
            yield return WaitUntil(() => View.MapIntroShot == MapIntroShot.Gimmick, total + 2f, who + ": the wheel's picture comes");
            yield return WaitSeconds(0.5f);
            Check(IsShown("MapIntro_NamePlate") && MapIntroWords("MapIntro_NamePlate") == Strings.WheelName, who + ": the wheel's name is up");
            yield return Screenshot(who + "-02-wheel");
            yield return WaitUntil(() => View.MapIntroLeft <= 0f, total + 2f, who + ": the introduction ends");
            string countBegan = DateTime.UtcNow.ToString("HH:mm:ss.fff");
            yield return null;
            yield return null;
            Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer > config.CountdownSeconds - MapIntroClockSeconds, who + ": the count begins when it ends: " + Latest.MatchPhase + ", " + Latest.PhaseTimer.ToString("F2") + " s");
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson && IsShown("Hud_Signal"), who + ": behind its monster, the HUD counting");
            yield return WaitUntil(() => IsFighting, config.CountdownSeconds + 3f, who + ": the fight begins");
            Log(MapIntroTag + who + ": the count began at " + countBegan + " and the fight at " + DateTime.UtcNow.ToString("HH:mm:ss.fff") + " (UTC)");
            yield return Screenshot(who + "-03-fight");
            yield return WaitSeconds(1f);

            // The host ends the round; the set's next round has no introduction on either screen.
            if (hosts)
            {
                GameSimulation sim = Flow.Session.Simulation;
                for (int slot = 0; slot < sim.PlayerCount; slot++)
                {
                    if (slot != View.LocalSlot)
                    {
                        sim.Monsters[slot].Health = 0f;
                    }
                }
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 20f, who + ": the round ends");
            yield return WaitUntil(() => MapIntroRoundOnScreen && Latest.MatchPhase == MatchPhase.Countdown, 40f, who + ": the second round's count is on the screen");
            Check(MapIntroPlainCount, who + ": the second round has no introduction: " + Latest.PhaseTimer.ToString("F2") + " s on the clock, " + View.CameraRig.CurrentShot);
            yield return WaitUntil(() => IsFighting, 15f, who + ": the second round is on");
            yield return WaitSeconds(hosts ? 3f : 1.5f);
        }

        /// <summary>
        /// For choosing how far round the turn goes: the turn of "turn" degrees, a picture at every fifth of the way,
        /// then the wheel. The pictures are named for the turn, so two runs fill one folder.
        /// </summary>
        IEnumerator MapIntroTurnScenario()
        {
            float turn = PerfArg("--turn", 360f);
            string tag = "turn" + Mathf.RoundToInt(turn);
            yield return WaitSeconds(1.5f);
            Flow.Config.MapIntroTurnDegrees = turn;
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.StartSingle();
            yield return WaitUntil(() => MapIntroRoundOnScreen, 60f, "the first round is on the screen");
            if (!MapIntroRoundOnScreen)
            {
                yield break;
            }

            int taken = 0;
            float limit = Time.realtimeSinceStartup + MapIntro.Seconds(Flow.Config, true) + 3f;
            while (View.MapIntroShot == MapIntroShot.City && Time.realtimeSinceStartup < limit)
            {
                float progress = MapIntro.CityProgress(View.MapIntroLeft, Flow.Config, true);
                if (taken < MapIntroTurnShots.Length && progress >= MapIntroTurnShots[taken])
                {
                    taken++;
                    Log(MapIntroTag + tag + " picture " + taken + " at " + (progress * 100f).ToString("F0") + "% of the turn, bearing " + MapIntroBearing(View.CameraRig.transform.position).ToString("F0"));
                    yield return Screenshot(tag + "-" + taken);
                }
                else
                {
                    yield return null;
                }
            }

            Check(taken >= MapIntroTurnShots.Length - 1, "the turn's pictures were taken: " + taken + " of " + MapIntroTurnShots.Length);
            yield return WaitUntil(() => View.MapIntroShot == MapIntroShot.Gimmick, 2f, "the wheel's picture comes");
            yield return WaitSeconds(0.6f);
            yield return Screenshot(tag + "-wheel");
            yield return WaitUntil(() => IsFighting, MapIntro.Seconds(Flow.Config, true) + Flow.Config.CountdownSeconds + 3f, "the fight begins");
        }
    }
}
#endif
