#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 048: a winner holding a building dances with it, and a building coming down shakes
    /// the camera, by its size and how far away it falls.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The hop lifts the body 1.1 in the monster's own units (monsters.py celebrate_hop).
        const float DanceHopHeight = 1.1f;
        const float DanceMeasureSeconds = 1.3f;

        // While the building eases onto the body it may move no faster than the dance itself moves it.
        // The hop is quickest where it pushes off the ground, so this is measured, not guessed.
        const float DanceEaseAllowance = 1.25f;

        /// <summary>How fast, in units a second, the transform moves at most over the given time.</summary>
        static IEnumerator FastestMove(Transform moving, float seconds, System.Action<float> fastest)
        {
            yield return new WaitForEndOfFrame();
            Vector3 last = moving.position;
            float highest = 0f;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                if (Time.deltaTime > 0f)
                {
                    highest = Mathf.Max(highest, (moving.position - last).magnitude / Time.deltaTime);
                }

                last = moving.position;
            }

            fastest(highest);
        }

        /// <summary>Takes a picture with the result plates hidden for the frame, so what they cover shows.</summary>
        IEnumerator ScreenshotUnderResult(string name)
        {
            // Every screen already has a group (GameUI.Navigation), so its alpha is borrowed and put back.
            GameObject result = GameObject.Find("Result");
            CanvasGroup group = result != null ? result.GetComponent<CanvasGroup>() : null;
            if (group == null)
            {
                Fail("the result screen has no group to hide it by");
                yield break;
            }

            float alpha = group.alpha;
            group.alpha = 0f;
            yield return Screenshot(name);
            group.alpha = alpha;
        }

        IEnumerator PickUpNearest(BuildingSize size)
        {
            int target = NearestStanding(size);
            yield return WalkUntil(() => Layout[target].Position, () => EdgeDistance(target) <= Reach - 0.2f, 18f, size + " building");
            AimAt(Layout[target].Position);
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding, 4f, "lifted");
        }

        IEnumerator PeakShake(float seconds, System.Action<float> peak)
        {
            float highest = 0f;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                highest = Mathf.Max(highest, View.CameraRig.ShakeAngle);
            }

            peak(highest);
        }

        /// <summary>The winner keeps the building it holds, and it hops with the body through the dance.</summary>
        IEnumerator WinnerCarryScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.Settings.LookDance = 0;
            yield return StartSingleAndFight();
            yield return PickUpNearest(BuildingSize.Medium);
            int held = Me.Held;
            if (held == MonsterState.NoBuilding)
            {
                Fail("nothing to hold");
                yield break;
            }

            MonsterView me = MyView;
            Transform building = View.BuildingAt(held).transform;
            yield return WaitSeconds(0.4f);
            Check(me.CarryFollow == 0f, "while fighting the building is carried as before");
            Check(me.DanceIndex == 0, "the winner will hop");

            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            Check(Me.Held == held && Latest.Winner == View.LocalSlot, "the winner still holds the building");

            // From the end of the match on: the building eases onto the body without jumping.
            float easing = 0f;
            yield return FastestMove(building, 0.6f, value => easing = value);
            Check(me.CarryFollow >= 1f, "the building rides on the dancing body: follow " + me.CarryFollow.ToString("F2"));

            // A whole hop cycle: how fast and how far it goes up and down, and whether it stays where the hands are.
            // The result counts down to the next round, so this is one pass.
            yield return new WaitForEndOfFrame();
            Vector3 onBody = me.Body.InverseTransformPoint(building.position);
            Vector3 last = building.position;
            float dancing = 0f;
            float low = float.MaxValue;
            float high = float.MinValue;
            float offBody = 0f;
            float end = Time.realtimeSinceStartup + DanceMeasureSeconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                if (Time.deltaTime > 0f)
                {
                    dancing = Mathf.Max(dancing, (building.position - last).magnitude / Time.deltaTime);
                }

                last = building.position;
                low = Mathf.Min(low, building.position.y);
                high = Mathf.Max(high, building.position.y);
                offBody = Mathf.Max(offBody, (me.Body.InverseTransformPoint(building.position) - onBody).magnitude);
            }

            Log("fastest while easing on " + easing.ToString("F1") + ", while dancing " + dancing.ToString("F1") + " a second");
            Check(easing <= dancing * DanceEaseAllowance, "the building does not jump when the dance starts");
            float hop = DanceHopHeight * me.transform.localScale.y;
            Log("building height " + low.ToString("F2") + " to " + high.ToString("F2") + ", the hop " + hop.ToString("F2") + ", off the body " + offBody.ToString("F3"));
            Check(high - low > hop, "the building goes up and down with the hop: " + (high - low).ToString("F2"));
            Check(offBody < 0.05f, "the building stays in the hands through the dance: " + offBody.ToString("F3"));
            Check(me.Animator.GetCurrentAnimatorStateInfo(0).IsName(MonsterView.CelebrateStatePrefix + "0"), "the winner hops");

            float range = high - low;
            yield return WaitUntil(() => building.position.y > high - (range * 0.08f), 2f, "the top of a hop");
            yield return Screenshot("01-winner-dance-building-up");
            yield return WaitUntil(() => building.position.y < low + (range * 0.08f), 2f, "the bottom of a hop");
            yield return Screenshot("02-winner-dance-building-down");

            // The result plates cover the top of the picture; these two show what is behind them.
            yield return WaitUntil(() => building.position.y > high - (range * 0.08f), 2f, "the top of a hop");
            yield return ScreenshotUnderResult("03-without-plates-building-up");
            yield return WaitUntil(() => building.position.y < low + (range * 0.08f), 2f, "the bottom of a hop");
            yield return ScreenshotUnderResult("04-without-plates-building-down");
        }

        static float ViewHeading(Transform view)
        {
            Vector3 forward = view.forward;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>The lowest screen height, in pixels from the bottom, that the result's top plates cover.</summary>
        static float ResultPlatesBottom()
        {
            float bottom = float.MaxValue;
            var corners = new Vector3[4];
            foreach (string name in new[] { "Result_Sign", "Result_Plate" })
            {
                GameObject plate = GameObject.Find(name);
                if (plate != null)
                {
                    plate.GetComponent<RectTransform>().GetWorldCorners(corners);
                    bottom = Mathf.Min(bottom, corners[0].y);
                }
            }

            return bottom;
        }

        /// <summary>Where the top of a building is drawn, in screen pixels from the bottom.</summary>
        float ScreenTopOf(BuildingView building)
        {
            Bounds bounds = building.Body.bounds;
            Vector3 top = bounds.center + (Vector3.up * bounds.extents.y);
            return View.MainCamera.WorldToScreenPoint(top).y;
        }

        /// <summary>Holds the left button on a point and drags by so many pixels a frame; the caller lets go.</summary>
        IEnumerator DragMouse(Vector2 from, Vector2 perFrame, int frames)
        {
            _mousePosition = from;
            yield return null;
            yield return null;
            _leftButton = true;
            yield return null;
            yield return null;
            for (int i = 0; i < frames; i++)
            {
                _lookBurst = perFrame;
                yield return null;
            }

            yield return null;
            yield return null;
        }

        /// <summary>The compass directions the winner view is tried in, and how many free ones in a row it takes to turn it fifty degrees with its sway.</summary>
        const int WinnerViewSectors = 16;
        const int WinnerViewSectorsNeeded = 7;

        /// <summary>How wide a way the winner view is given, in metres: wider than the camera itself.</summary>
        const float WinnerViewWidth = 1f;

        /// <summary>
        /// The road crossing whose winner view has the most compass directions in a row with nothing in the way, the
        /// nearest of them to the local monster; the middle of those directions, in degrees from north, and how many
        /// they are.
        /// </summary>
        Vector2 WinnerViewRoom(out float azimuth, out int sectors)
        {
            GameCamera rig = View.CameraRig;
            float rise = rig.OutroHeight - rig.OutroLookHeight;
            float reach = new Vector2(rig.OutroOrbitRadius, rise).magnitude;
            float edge = Flow.Config.ArenaHalfSize - 10f;
            Vector2 me = Me.Position;
            Vector2 best = me;
            azimuth = 0f;
            sectors = -1;
            var free = new bool[WinnerViewSectors];
            for (float x = -CityLayout.RingRoad; x <= CityLayout.RingRoad; x += CityLayout.Pitch)
            {
                for (float y = -CityLayout.RingRoad; y <= CityLayout.RingRoad; y += CityLayout.Pitch)
                {
                    var spot = new Vector2(CityLayout.NearestRoad(x), CityLayout.NearestRoad(y));
                    if (Mathf.Abs(spot.x) >= edge || Mathf.Abs(spot.y) >= edge)
                    {
                        continue;
                    }

                    var look = new Vector3(spot.x, rig.OutroLookHeight, spot.y);
                    for (int i = 0; i < WinnerViewSectors; i++)
                    {
                        float radians = i * 2f * Mathf.PI / WinnerViewSectors;
                        Vector3 direction = new Vector3(Mathf.Sin(radians) * rig.OutroOrbitRadius, rise, Mathf.Cos(radians) * rig.OutroOrbitRadius).normalized;
                        free[i] = !Physics.SphereCast(look, WinnerViewWidth, direction, out RaycastHit _, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    }

                    // The longest run of free directions, round the compass.
                    int run = 0;
                    int longest = 0;
                    int longestEnd = 0;
                    for (int i = 0; i < WinnerViewSectors * 2 && longest < WinnerViewSectors; i++)
                    {
                        run = free[i % WinnerViewSectors] ? run + 1 : 0;
                        if (run > longest)
                        {
                            longest = Mathf.Min(run, WinnerViewSectors);
                            longestEnd = i;
                        }
                    }

                    if (longest > sectors || (longest == sectors && (spot - me).sqrMagnitude < (best - me).sqrMagnitude))
                    {
                        sectors = longest;
                        best = spot;
                        azimuth = Mathf.Repeat((longestEnd - ((longest - 1) * 0.5f)) * 360f / WinnerViewSectors, 360f);
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// The player drags the winner view round the winner and up, until the building held overhead
        /// shows below the result plates; and a press that starts on a result button still presses it.
        /// </summary>
        IEnumerator WinnerDragScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            Flow.Settings.LookDance = 0;
            yield return StartSingleAndFight();
            yield return PickUpNearest(BuildingSize.Medium);
            int held = Me.Held;
            if (held == MonsterState.NoBuilding)
            {
                Fail("nothing to hold");
                yield break;
            }

            // The winner view circles the winner at a distance and comes in at once when a building is in its way,
            // which lifts the held building up the picture. Where the monster happens to stand comes with its random
            // spawn: the view is looked at from a crossing with open sides enough to turn it, the camera in the
            // middle of them.
            Vector2 room = WinnerViewRoom(out float roomAzimuth, out int roomSectors);
            Log("winner view: " + roomSectors + " of " + WinnerViewSectors + " directions in a row are free at " + room + ", their middle at " + roomAzimuth.ToString("F0") + " degrees");
            Check(roomSectors >= WinnerViewSectorsNeeded, "a crossing with room to turn the winner view was found: " + roomSectors + " directions in a row");
            Flow.Session.Simulation.Monsters[View.LocalSlot].Position = room;
            float roomRadians = roomAzimuth * Mathf.Deg2Rad;
            yield return StandInTheOpen(-new Vector2(Mathf.Sin(roomRadians), Mathf.Cos(roomRadians)));

            // The mouse is the player's from here on: nothing steers it towards a target.
            _lookTarget = null;
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");

            // The result stays up while the view is dragged about.
            Flow.Session.Simulation.ScheduleNextRound(60f);
            yield return WaitSeconds(1f);
            GameCamera rig = View.CameraRig;
            Transform view = View.MainCamera.transform;
            BuildingView building = View.BuildingAt(held);
            float platesBottom = ResultPlatesBottom();
            Check(!rig.OutroTurnedByPlayer, "the winner view sways by itself until it is dragged");
            Log("before dragging: building top at " + ScreenTopOf(building).ToString("F0") + " px, plates down to " + platesBottom.ToString("F0") + " px");
            yield return Screenshot("05-winner-view-before-drag");

            // Right, on the picture between the panels and above the buttons.
            var onPicture = new Vector2(Screen.width * 0.5f, Screen.height * 0.42f);
            const int Frames = 12;
            const float Step = 20f;
            float before = ViewHeading(view);
            yield return DragMouse(onPicture, new Vector2(Step, 0f), Frames);
            _leftButton = false;
            yield return null;
            yield return null;
            float expected = LocalPlayerInput.OrbitTurn(new Vector2(Step * Frames, 0f), Screen.height, Flow.LocalInput.TouchDegreesPerScreenHeight * Flow.LocalInput.MouseSensitivity / GameSettings.DefaultSensitivity, false).x;
            float turned = Mathf.DeltaAngle(before, ViewHeading(view));
            Check(rig.OutroTurnedByPlayer && Mathf.Abs(turned - expected) < 4f, "dragging right turns the winner view right: " + turned.ToString("F1") + " for " + expected.ToString("F1") + " degrees");

            // Up, as far as it goes.
            float up = Flow.LocalInput.InvertLook ? -15f : 15f;
            yield return DragMouse(onPicture, new Vector2(0f, up), Frames);
            _leftButton = false;
            yield return null;
            yield return null;
            Check(rig.OutroLookUp >= rig.OutroMaxLookUp - 0.01f, "dragging up looks up, as far as the limit: " + rig.OutroLookUp.ToString("F1"));

            // Through a whole hop the building stays clear of the plates.
            float highestTop = float.MinValue;
            float end = Time.realtimeSinceStartup + DanceMeasureSeconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return new WaitForEndOfFrame();
                highestTop = Mathf.Max(highestTop, ScreenTopOf(building));
            }

            Check(highestTop < platesBottom, "looking up, the held building shows below the result plates: top " + highestTop.ToString("F0") + " px, plates " + platesBottom.ToString("F0") + " px");
            yield return WaitUntil(() => building.transform.position.y > 10f, 2f, "the top of a hop");
            yield return Screenshot("06-winner-view-dragged-building-up");
            yield return WaitUntil(() => building.transform.position.y < 8f, 2f, "the bottom of a hop");
            yield return Screenshot("07-winner-view-dragged-building-down");

            // A press that starts on a button presses the button and does not turn the view. Between
            // rounds the result has no button, only the count (story 053): the set is won first, and its
            // result's one button, "결과 보기", is pressed. A short drag stops the new view's sway first.
            Flow.Session.Simulation.ScheduleNextRound(0.1f);
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set won");
            yield return WaitSeconds(1f);
            yield return DragMouse(onPicture, new Vector2(Step, 0f), 2);
            _leftButton = false;
            yield return null;
            yield return null;
            float atButton = ViewHeading(view);
            GameObject details = GameObject.Find("Btn_ResultDetails");
            if (details == null)
            {
                Fail("the decided set's result has no 결과 보기 button");
                yield break;
            }

            yield return DragMouse(RectTransformUtility.WorldToScreenPoint(null, details.GetComponent<RectTransform>().position), new Vector2(Step, 0f), 6);
            Check(Mathf.Abs(Mathf.DeltaAngle(atButton, ViewHeading(view))) < 0.5f, "a press on a button does not turn the view");
            _leftButton = false;
            yield return WaitUntil(() => Ui.ResultDetailsOpen, 3f, "the result's window");
            Check(Ui.ResultDetailsOpen, "and the button still works: the result's window opens");
        }

        /// <summary>A thrown building landing and a building let go of both shake the camera visibly.</summary>
        IEnumerator FallingShakeScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            yield return PickUpNearest(BuildingSize.Large);
            int held = Me.Held;
            if (held == MonsterState.NoBuilding)
            {
                Fail("nothing to throw");
                yield break;
            }

            Vector2 landedAt = Vector2.zero;
            bool landed = false;
            View.EventRaised += simEvent =>
            {
                if (simEvent.Kind == SimEventKind.ThrowLanded)
                {
                    landedAt = simEvent.A;
                    landed = true;
                }
            };

            // Thrown ahead, away from the other monster, so the shake is the building's alone.
            AimAt(Me.Position + (ViewForward * (SpecAt(held).MaxRange * 0.7f)));
            yield return WaitSeconds(0.5f);
            yield return WaitUntil(() => View.CameraRig.Shake <= 0f, 2f, "a still camera");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => landed, 6f, "the landing");
            float distance = (View.MainCamera.transform.position - new Vector3(landedAt.x, 0.3f, landedAt.y)).magnitude;

            // Measured before the picture: saving one takes long enough for the shake to die down.
            float landingPeak = 0f;
            yield return PeakShake(0.4f, value => landingPeak = value);
            yield return Screenshot("03-large-landing-shake");
            Log("camera to landing " + distance.ToString("F1") + ", peak shake " + landingPeak.ToString("F2") + " degrees");
            Check(landingPeak > 1.2f, "a large building landing shakes the camera: " + landingPeak.ToString("F2") + " degrees");

            yield return WaitSeconds(1f);
            yield return PickUpNearest(BuildingSize.Medium);
            Check(Me.Held != MonsterState.NoBuilding, "holding another building");
            yield return WaitUntil(() => View.CameraRig.Shake <= 0f, 2f, "a still camera");
            yield return PulseKey(Key.Q);
            float dropPeak = 0f;
            yield return PeakShake(0.4f, value => dropPeak = value);
            Check(Me.Held == MonsterState.NoBuilding, "Q lets go of the building");
            Log("peak shake after letting go " + dropPeak.ToString("F2") + " degrees");
            Check(dropPeak > 0.5f, "a building falling from the hands shakes the camera: " + dropPeak.ToString("F2") + " degrees");
        }
    }
}
#endif
