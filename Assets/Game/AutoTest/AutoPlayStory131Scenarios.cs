#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 131, the aim of a held building or tank passes the standing buildings. <c>aim-past</c>: a building in
    /// hand and the crosshair on a low building, the aim is the ground behind it, the ring lies there and the dots
    /// run all the way; thrown, the building flies over the low one and lands on that ground, and the low one
    /// stands. <c>aim-past-tank</c>: a tank in hand and the crosshair on a building's wall, the aim is where the
    /// crosshair's line comes down past the wall, and the shell still bursts on the building. A thrown building
    /// that a wall does stop is <c>throw-aim</c>'s (story 101).
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far before a low building's wall the monster's body stands, in metres: each is tried.</summary>
        static readonly float[] AimPastGaps = { 16f, 12f, 9f, 6f };

        // How far behind the low building's middle the aim is put, in metres: from, to and in steps of.
        const float AimPastBehindFrom = 9f;
        const float AimPastBehindTo = 28f;
        const float AimPastBehindStep = 1f;

        /// <summary>How far past the nearest spot a throw clears the low building from the aim is put, for room, in metres.</summary>
        const float AimPastRoom = 1f;

        /// <summary>How far past the reach of the landing's blast the low building is kept, in metres.</summary>
        const float AimPastBlastRoom = 1f;

        /// <summary>How long the view is given to turn to a spot before the crosshair's line is read, in seconds.</summary>
        const float AimPastTurnSeconds = 1.2f;

        /// <summary>How near the aim, the ring and the landing are to the spot they are checked against, in metres.</summary>
        const float AimPastWithin = 1.5f;

        /// <summary>How near a point is to a building's walls to count as on them, in metres.</summary>
        const float AimPastOnWall = 0.1f;

        /// <summary>The most places the view is turned to before the test gives up.</summary>
        const int AimPastTries = 14;

        /// <summary>How far through its flight the building is pictured over the low one.</summary>
        const float AimPastMidFlight = 0.45f;

        /// <summary>How far behind the monster the opponent is kept, out of the way, in metres.</summary>
        const float AimPastFoeBehind = 60f;

        /// <summary>How far off the line from the monster to the spot the other buildings stand, for an open lane, in metres.</summary>
        const float AimPastLaneRoom = 5f;

        /// <summary>How far under the low building's roof the crosshair's line is reckoned to pass to count as surely on it, in metres.</summary>
        const float AimPastUnderRoof = 1.5f;

        // The picture from the side: how high it looks at over the way's middle, how far off the way the eye stands
        // (in lengths of the way) and how high above what it looks at, and its lens.
        const float SidePictureLookHeight = 6f;
        const float SidePictureBack = 1.1f;
        const float SidePictureUp = 16f;
        const float SidePictureFieldOfView = 40f;

        /// <summary>A place to stand before a low building and the spot behind it to aim at.</summary>
        struct AimPastSpot
        {
            public int Low;
            public Vector2 Stand;
            public Vector2 Spot;

            /// <summary>How high over the far wall's foot the crosshair's line is reckoned to pass, in metres.</summary>
            public float LineHeight;

            /// <summary>True when no other building stands along the way from the monster to the spot: a clear picture.</summary>
            public bool OpenLane;
        }

        void SelectStory131(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "aim-past": routine = AimPastScenario(); break;
                case "aim-past-tank": routine = AimPastTankScenario(); break;
            }
        }

        /// <summary>
        /// The crosshair's line as the game's aim takes it (<see cref="SkylineSquabble.Input.LocalPlayerInput.Sample"/>):
        /// from the camera, the follow distance along the way the view looks. False when it does not come down to the
        /// ground; <paramref name="ground"/> is where it does and <paramref name="length"/> how far along.
        /// </summary>
        bool CrosshairLine(out Vector3 origin, out Vector3 direction, out Vector2 ground, out float length)
        {
            direction = Quaternion.Euler(-Flow.LocalInput.Pitch, Flow.LocalInput.Yaw, 0f) * Vector3.forward;
            origin = View.MainCamera.transform.position + (direction * View.CameraRig.CurrentFollowDistance);
            ground = Vector2.zero;
            length = 0f;
            if (direction.y >= -0.0001f)
            {
                return false;
            }

            length = origin.y / -direction.y;
            Vector3 point = origin + (direction * length);
            ground = new Vector2(point.x, point.z);
            return true;
        }

        /// <summary>
        /// True when the crosshair's line meets this building, as the rules have it, before any other and before the
        /// ground. <paramref name="ground"/> is where the line comes down behind it.
        /// </summary>
        bool CrosshairOn(int building, out Vector2 ground)
        {
            if (!CrosshairLine(out Vector3 origin, out Vector3 direction, out ground, out float length)
                || !FlightBlocking.Raycast(origin, direction, length, Layout, Flow.Config, View.IsStanding, out float wall))
            {
                return false;
            }

            Vector3 met = origin + (direction * wall);
            return CollisionMath.DistanceToSquare(new Vector2(met.x, met.z), Layout[building].Position, SpecAt(building).FootprintHalfSize) < AimPastOnWall;
        }

        /// <summary>
        /// True while a building stands as the rules have it. The view goes by the events it was sent, so a building
        /// these tests put straight into a hand still stands for it.
        /// </summary>
        bool StandsInTheRules(int building)
        {
            return Flow.Session.Simulation.Buildings[building].Phase == BuildingPhase.Standing;
        }

        /// <summary>True when a building of this size thrown from a place at a spot flies there with nothing in its way.</summary>
        bool ThrowClears(Vector2 from, Vector2 spot, BuildingSize thrown)
        {
            FlightPath plan = ShotRules.PlanThrow(Flow.Config, Layout, StandsInTheRules, from, 0f, thrown, spot);
            return !plan.Blocked && (plan.Target - spot).magnitude < AimPastOnWall;
        }

        /// <summary>True when no standing building but one is within <see cref="AimPastLaneRoom"/> of the way between two points.</summary>
        bool LaneIsOpen(Vector2 from, Vector2 to, int except)
        {
            Vector2 way = to - from;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (i == except || !StandsInTheRules(i))
                {
                    continue;
                }

                float along = Mathf.Clamp01(Vector2.Dot(Layout[i].Position - from, way) / way.sqrMagnitude);
                float off = (Layout[i].Position - (from + (way * along))).magnitude;
                if (off < SpecAt(i).FootprintHalfSize + AimPastLaneRoom)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How far from a low building's middle a landing leaves it standing, for a thrown building of this size.</summary>
        float AimPastKeep(BuildingSize thrown)
        {
            GameConfig game = Flow.Config;
            return (game.SpecOf(thrown).BlastRadius * game.BlastBuildingRadiusFactor) + game.SpecOf(BuildingSize.Small).FootprintHalfSize + AimPastBlastRoom;
        }

        /// <summary>
        /// Places to stand before a low building, each with the nearest spot behind it that a throw from there reaches
        /// over it, as the rules plan the flight, landing too far off to break it. First come the ones with no other
        /// building along the way, for a clear picture; then the ones whose line from the carrying camera's height
        /// to the spot passes under the building's roof at its far wall, where the crosshair rests on the building;
        /// then the ones nearest the middle of the map.
        /// </summary>
        List<AimPastSpot> AimPastSpots(BuildingSize thrown)
        {
            GameConfig game = Flow.Config;
            BuildingSpec low = game.SpecOf(BuildingSize.Small);
            float eye = View.CameraRig.CarryPivotHeight;
            float nearest = Mathf.Max(AimPastBehindFrom, AimPastKeep(thrown));
            Vector2[] sides = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            var spots = new List<AimPastSpot>();
            foreach (float gap in AimPastGaps)
            {
                float toMiddle = low.FootprintHalfSize + game.MonsterRadius + gap;
                for (int i = 0; i < Layout.Length; i++)
                {
                    if (Layout[i].Size != BuildingSize.Small || !StandsInTheRules(i))
                    {
                        continue;
                    }

                    foreach (Vector2 side in sides)
                    {
                        Vector2 stand = Layout[i].Position - (side * toMiddle);
                        if (!IsOpenGround(stand, i) || !InArena(stand))
                        {
                            continue;
                        }

                        for (float behind = nearest; behind <= AimPastBehindTo; behind += AimPastBehindStep)
                        {
                            Vector2 spot = Layout[i].Position + (side * (behind + AimPastRoom));
                            if (!InArena(spot))
                            {
                                break;
                            }

                            if (ThrowClears(stand, Layout[i].Position + (side * behind), thrown) && ThrowClears(stand, spot, thrown))
                            {
                                float toSpot = toMiddle + behind + AimPastRoom;
                                spots.Add(new AimPastSpot
                                {
                                    Low = i,
                                    Stand = stand,
                                    Spot = spot,
                                    LineHeight = eye * (1f - ((toMiddle + low.FootprintHalfSize) / toSpot)),
                                    OpenLane = LaneIsOpen(stand, spot, i)
                                });
                                break;
                            }
                        }
                    }
                }
            }

            float roof = low.Height - AimPastUnderRoof;
            spots.Sort((a, b) =>
            {
                int order = b.OpenLane.CompareTo(a.OpenLane);
                order = order != 0 ? order : (a.LineHeight >= roof).CompareTo(b.LineHeight >= roof);
                return order != 0 ? order : a.Stand.sqrMagnitude.CompareTo(b.Stand.sqrMagnitude);
            });
            return spots;
        }

        /// <summary>
        /// A picture from the side of the way between two points on the ground, from over the roofs, with what stands
        /// between the eye and that way hidden for it. The game's own view is from behind the monster, where what
        /// lands behind a building is not seen.
        /// </summary>
        IEnumerator PictureFromTheSide(Vector2 from, Vector2 to, string name)
        {
            if (string.IsNullOrEmpty(_evidenceDirectory))
            {
                yield break;
            }

            var start = new Vector3(from.x, 0f, from.y);
            var end = new Vector3(to.x, 0f, to.y);
            Vector3 along = end - start;
            Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
            Vector3 middle = (start + end) * 0.5f;
            Vector3 lookAt = middle + (Vector3.up * SidePictureLookHeight);
            var cameraObject = new GameObject("SidePictureCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(GravityPictureWidth, GravityPictureHeight, 24);
            camera.targetTexture = target;
            camera.fieldOfView = SidePictureFieldOfView;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 600f;
            camera.transform.position = lookAt + (side * (along.magnitude * SidePictureBack)) + (Vector3.up * SidePictureUp);
            camera.transform.LookAt(lookAt);
            HideInTheWayOf(camera.transform.position, new List<Vector3> { start + (Vector3.up * 4f), middle + (Vector3.up * 2f), end + Vector3.up });
            camera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(GravityPictureWidth, GravityPictureHeight, TextureFormat.RGB24, false);
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, GravityPictureWidth, GravityPictureHeight), 0, 0);
            RenderTexture.active = null;
            picture.Apply();
            camera.enabled = false;
            ShowWhatWasHidden();
            string path = System.IO.Path.Combine(_evidenceDirectory, name + ".png").Replace(System.IO.Path.DirectorySeparatorChar, '/');
            System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
            Log("screenshot " + path);
            Object.Destroy(picture);
            Object.Destroy(cameraObject);
            target.Release();
        }

        /// <summary>Keeps the local monster at a place, facing a way, and the opponent at another, for some seconds.</summary>
        IEnumerator HoldAiming(Vector2 mine, Vector2 ahead, Vector2 theirs, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do
            {
                Place(View.LocalSlot, mine, ahead);
                Place(1 - View.LocalSlot, theirs, ahead);
                yield return null;
            }
            while (Time.realtimeSinceStartup < until);
        }

        /// <summary>A point kept inside the arena, off its edge.</summary>
        Vector2 InsideArena(Vector2 point)
        {
            float edge = Flow.Config.ArenaHalfSize - 20f;
            return new Vector2(Mathf.Clamp(point.x, -edge, edge), Mathf.Clamp(point.y, -edge, edge));
        }

        /// <summary>The ring and the dots of the aim's preview against where the aim is, within the thing's range.</summary>
        void CheckAimPreview(Vector2 aim, float range, string what)
        {
            Vector2 target = ThrowArc.ClampAim(Flow.Config, SimMe.Position, aim, range);
            Vector3 ring = View.AimRingPlace;
            float off = (new Vector2(ring.x, ring.z) - target).magnitude;
            Check(View.AimRingShown && off < AimPastWithin, what + ": the ring lies where the aim is, " + off.ToString("F1") + " m from it");
            Check(View.AimDotsShown == View.AimDotCount, what + ": the dots run all the way to the ring, " + View.AimDotsShown + " of " + View.AimDotCount);
        }

        IEnumerator AimPastScenario()
        {
            yield return StartPassiveSingle();
            SetUpBlocked();
            GameSimulation sim = Flow.Session.Simulation;
            int held = NearestStanding(BuildingSize.Small);
            BuildingSize thrown = Layout[held].Size;
            sim.Buildings[held].Phase = BuildingPhase.Held;
            SimMe.HeldBuilding = held;
            yield return WaitUntil(() => Me.Held == held, 2f, "the building in hand");

            // A low building the crosshair rests on, with ground behind it that a throw reaches over it. Which they
            // are depends on where the camera stands, so each place is looked at through the game's own view.
            List<AimPastSpot> spots = AimPastSpots(thrown);
            Log("[aim-past] " + spots.Count + " places from which a throw clears a low building");
            int low = -1;
            Vector2 stand = Vector2.zero;
            Vector2 ground = Vector2.zero;
            for (int i = 0; i < spots.Count && i < AimPastTries && low < 0; i++)
            {
                AimPastSpot spot = spots[i];
                Vector2 ahead = (spot.Spot - spot.Stand).normalized;
                AimAt(spot.Spot);
                yield return HoldAiming(spot.Stand, ahead, InsideArena(spot.Stand - (ahead * AimPastFoeBehind)), AimPastTurnSeconds);
                bool onIt = CrosshairOn(spot.Low, out Vector2 down);
                bool clears = onIt && ThrowClears(spot.Stand, down, thrown) && (down - Layout[spot.Low].Position).magnitude >= AimPastKeep(thrown);
                Log("[aim-past] building " + spot.Low + " from " + spot.Stand.ToString("F1") + " at " + spot.Spot.ToString("F1") + (spot.OpenLane ? ", an open lane" : string.Empty)
                    + ": the crosshair is " + (onIt ? "on it" : "not on it")
                    + (onIt ? ", coming down at " + down.ToString("F1") + ", and a throw there " + (clears ? "clears it" : "does not clear it") : string.Empty));
                if (clears)
                {
                    low = spot.Low;
                    stand = spot.Stand;
                    ground = down;
                }
            }

            if (low < 0)
            {
                Fail("no low building the crosshair rests on with ground behind it that a throw reaches over it");
                yield break;
            }

            // The aim, the ring and the dots: on the ground behind the building, not on it.
            Vector2 aim = Flow.LocalInput.LastAim;
            float offBuilding = CollisionMath.DistanceToSquare(aim, Layout[low].Position, SpecAt(low).FootprintHalfSize);
            Check(Flow.LocalInput.AimPastBuildings, "with a building in hand the aim passes the city");
            Check((aim - ground).magnitude < AimPastWithin, "the crosshair on a low building, the aim is the ground behind it: " + (aim - ground).magnitude.ToString("F1")
                + " m from where the crosshair's line comes down, " + offBuilding.ToString("F1") + " m off the building");
            CheckAimPreview(ground, Flow.Config.SpecOf(thrown).MaxRange, "over a low building");
            yield return Screenshot("01-aim-past-a-low-building");
            yield return PictureFromTheSide(stand, ground, "01b-aim-past-it-from-the-side");

            // Thrown, it flies over the low building and lands on that ground.
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => _blockedStarts > starts, 2f, "the building leaves the hand");
            Check(_blockedStarts > starts && _blockedStart.Kind == SimEventKind.ThrowStarted && (_blockedStart.B - ground).magnitude < AimPastWithin && _blockedStart.Value4 < 0.05f,
                "the throw is to end on that ground: " + (_blockedStart.B - ground).magnitude.ToString("F1") + " m from it, " + _blockedStart.Value4.ToString("F2") + " m up");
            while (_blockedLandings == landings && Time.realtimeSinceStartup < _blockedStartedAt + (_blockedStart.Value * AimPastMidFlight))
            {
                yield return null;
            }

            yield return PictureFromTheSide(stand, ground, "02-over-the-low-building-from-the-side");
            yield return WaitUntil(() => _blockedLandings > landings, 4f, "the throw lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return PictureFromTheSide(stand, ground, "03-landed-behind-it-from-the-side");
            yield return Screenshot("03b-landed-behind-it");
            Check(_blockedLandings > landings && _blockedLanding.Kind == SimEventKind.ThrowLanded && (_blockedLanding.A - ground).magnitude < AimPastWithin && _blockedLanding.Value2 < 0.05f,
                "it lands on the ground that was aimed at: " + (_blockedLanding.A - ground).magnitude.ToString("F1") + " m from it, " + _blockedLanding.Value2.ToString("F2") + " m up");
            yield return WaitSeconds(0.3f);
            Check(View.IsStanding(low) && StandsInTheRules(low), "the low building it flew over stands");
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }

        /// <summary>
        /// A tank in hand follows the same aim (story 131): the crosshair on a medium building's wall, the aim is
        /// where the crosshair's line comes down past the wall, not the wall, and the shell bursts on the building
        /// as before (story 101).
        /// </summary>
        IEnumerator AimPastTankScenario()
        {
            yield return StartDefenceMatch();
            SetUpBlocked();
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            int medium = BuildingBetween(BuildingSize.Medium, BlockedStandGap, BlockedBehindGap, out Vector2 stand, out Vector2 beyond);
            if (medium < 0)
            {
                Fail("no medium building with open ground on two sides");
                yield break;
            }

            // A tank beside the player to pull up.
            Vector2 ahead = (beyond - stand).normalized;
            var right = new Vector2(ahead.y, -ahead.x);
            Vector2 tankSpot = IsOpenGround(stand + (right * TankBeside), medium) ? stand + (right * TankBeside) : stand - (right * TankBeside);
            tank.PlaceForTesting(tankSpot, 0f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return HoldBoth(stand, beyond, 0.3f);
            AimAt(tank.Position);
            yield return HoldBoth(stand, beyond, 0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldTank == tank.Id, 3f, "pulled the tank up");
            Check(SimMe.HeldTank == tank.Id, "a tank in hand to fire");

            // The crosshair on the wall, the opponent behind the building.
            AimAtWall(medium);
            yield return HoldBoth(stand, beyond, 1.2f);
            bool onIt = CrosshairOn(medium, out Vector2 ground);
            Vector2 aim = Flow.LocalInput.LastAim;
            float offBuilding = CollisionMath.DistanceToSquare(aim, Layout[medium].Position, SpecAt(medium).FootprintHalfSize);
            Check(onIt, "the crosshair is on the building's wall");
            Check(Flow.LocalInput.AimPastBuildings, "with a tank in hand the aim passes the city");
            Check(onIt && (aim - ground).magnitude < AimPastWithin, "the aim goes on through the wall to where the crosshair's line comes down: "
                + (aim - ground).magnitude.ToString("F1") + " m from there, " + offBuilding.ToString("F1") + " m off the building's walls");
            CheckAimPreview(ground, Flow.Config.TankShotRange, "with a tank");
            yield return Screenshot("04-tank-aim-past-a-building");

            // The shell still bursts on the building, which stands.
            yield return ShellInto(medium, false, "05-shell-still-bursts-on-the-building");
            View.EventRaised -= RecordBlocked;
            _lookTarget = null;
        }
    }
}
#endif
