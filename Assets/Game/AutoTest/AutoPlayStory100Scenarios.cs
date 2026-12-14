#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 100 ("건물에 중력 적용해라"): a small building thrown a short way and the full way. Each throw is drawn
    /// falling under the one gravity, lands where it was aimed, and is in the air its class's flight time. A side
    /// picture shows both paths.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // On open ground the crosshair reaches no nearer than about 20 m (the camera looks down 38 degrees at most).
        const float GravityShortThrow = 24f;
        const float GravityFitSlack = 0.06f;
        const float GravityAimSlack = 2.5f;

        // Aiming at a spot: the view is given this many frames to come round to the point it was told to look at
        // before what the aim misses by is read; that much of the miss is then taken off the point, which is never
        // moved more than this far from the spot; and the aim is on the spot when it is found there this many
        // times running.
        const int GravityAimSettleFrames = 12;
        const float GravityAimCorrection = 0.8f;
        const float GravityAimReach = 8f;
        const int GravityAimSteady = 3;
        const int GravityPictureWidth = 1280;
        const int GravityPictureHeight = 720;

        SimEvent _gravityThrow;
        SimEvent _gravityLanding;
        int _gravityThrows;
        int _gravityLandings;

        void RecordGravityThrow(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.ThrowStarted && simEvent.Monster == View.LocalSlot)
            {
                _gravityThrow = simEvent;
                _gravityThrows++;
            }
            else if (simEvent.Kind == SimEventKind.ThrowLanded && simEvent.Monster == View.LocalSlot)
            {
                _gravityLanding = simEvent;
                _gravityLandings++;
            }
        }

        IEnumerator ThrowGravityScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            View.EventRaised += RecordGravityThrow;
            BuildingSpec small = game.SpecOf(BuildingSize.Small);
            var paths = new List<List<Vector3>>();
            float[] distances = { GravityShortThrow, small.MaxRange - 2f };
            foreach (float distance in distances)
            {
                List<Vector3> path = null;
                yield return ThrowAndWatch(distance, small, drawn => path = drawn);
                if (path != null)
                {
                    paths.Add(path);
                }
            }

            View.EventRaised -= RecordGravityThrow;
            if (paths.Count == distances.Length)
            {
                yield return PicturePaths(paths);
            }
        }

        /// <summary>
        /// Picks up the nearest small building, stands on a road and throws it this far along it; records where the
        /// building is drawn every frame of its flight and checks how it falls and where it lands.
        /// </summary>
        IEnumerator ThrowAndWatch(float distance, BuildingSpec spec, System.Action<List<Vector3>> drawn)
        {
            int building = NearestStanding(BuildingSize.Small);
            yield return GrabBuilding(building);
            Check(Me.Held == building, distance + " m: a small building in hand");
            if (Me.Held != building)
            {
                yield break;
            }

            yield return StandInTheOpen();
            Vector2 ahead = Ahead();
            Vector2 aim = SimMe.Position + (ahead * distance);
            float lookHeight = _lookHeight;
            _lookHeight = 0f;
            yield return AimOnSpot(aim, GravityAimSlack * 0.5f, 3f);
            int throws = _gravityThrows;
            int landings = _gravityLandings;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => _gravityThrows > throws, 2f, distance + " m: thrown");
            if (_gravityThrows == throws)
            {
                _lookHeight = lookHeight;
                yield break;
            }

            // Where the drawn building is, every frame until it lands.
            Transform drawnBuilding = View.BuildingAt(building).transform;
            var times = new List<float>();
            var path = new List<Vector3>();
            float start = Time.time;
            while (_gravityLandings == landings && Time.time - start < 5f)
            {
                yield return null;
                if (_gravityLandings == landings)
                {
                    times.Add(Time.time - start);
                    path.Add(drawnBuilding.position);
                }
            }

            _lookHeight = lookHeight;
            SimEvent thrown = _gravityThrow;
            SimEvent landed = _gravityLanding;
            float thrownDistance = (thrown.B - thrown.A).magnitude;
            float fall = FitFall(times, path);
            Log("[gravity] " + distance.ToString("F0") + " m: aimed at " + aim + ", thrown to " + thrown.B + " (" + thrownDistance.ToString("F1") + " m), in the air "
                + thrown.Value.ToString("F2") + " s (class " + spec.FlightSeconds(thrownDistance).ToString("F2") + " s), arc " + thrown.Value3.ToString("F1")
                + " m, drawn falling " + fall.ToString("F1") + " m/s2 over " + path.Count + " frames, landed at " + landed.A);
            Check((thrown.B - aim).magnitude <= GravityAimSlack, distance + " m: thrown to where it was aimed: " + thrown.B + " for " + aim);
            Check(_gravityLandings > landings && (landed.A - thrown.B).magnitude < 0.1f, distance + " m: it landed where it was thrown: " + landed.A);
            Check(Mathf.Abs(thrown.Value - spec.FlightSeconds(thrownDistance)) < 0.01f, distance + " m: in the air its class's time: " + thrown.Value.ToString("F2") + " s");
            Check(Mathf.Abs(thrown.Value3 - ThrowArc.HeightFor(Flow.Config.ThrowGravity, thrown.Value)) < 0.01f, distance + " m: its arc falls under the one gravity: " + thrown.Value3.ToString("F2") + " m");
            Check(path.Count >= 8 && Mathf.Abs(fall - Flow.Config.ThrowGravity) <= Flow.Config.ThrowGravity * GravityFitSlack,
                distance + " m: the drawn building falls at " + fall.ToString("F1") + " m/s2 (the one gravity " + Flow.Config.ThrowGravity.ToString("F0") + ")");
            drawn(path);
            yield return WaitSeconds(0.8f);
        }

        /// <summary>
        /// Turns the view until the game's own aim point is on a spot: the look is steered from the camera, which
        /// does not stand on the crosshair's line, so the point looked at is moved by what the aim still misses by.
        /// </summary>
        IEnumerator AimOnSpot(Vector2 spot, float within, float seconds)
        {
            Vector2 offset = Vector2.zero;
            int steady = 0;
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until && steady < GravityAimSteady)
            {
                AimAt(spot + offset);

                // Read while the view was still turning, the miss was that of the turn and not of the point: taken
                // off every frame it ran the point away behind the camera and the view round with it.
                for (int frame = 0; frame < GravityAimSettleFrames; frame++)
                {
                    yield return null;
                }

                Vector2 miss = Flow.LocalInput.LastAim - spot;
                if (miss.magnitude <= within)
                {
                    steady++;
                    continue;
                }

                steady = 0;
                offset = Vector2.ClampMagnitude(offset - (miss * GravityAimCorrection), GravityAimReach);
            }

            Log("[gravity] aim " + (Flow.LocalInput.LastAim - spot).magnitude.ToString("F1") + " m from " + spot + ", me " + SimMe.Position + ", looking at " + (spot + offset));
        }

        /// <summary>The fall of a path, from the least-squares parabola through its heights over time.</summary>
        static float FitFall(List<float> times, List<Vector3> path)
        {
            // y = a + b t + c t^2, solved from the normal equations; the fall is -2c.
            double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0, y0 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < times.Count; i++)
            {
                double t = times[i];
                double y = path[i].y;
                s0 += 1; s1 += t; s2 += t * t; s3 += t * t * t; s4 += t * t * t * t;
                y0 += y; y1 += y * t; y2 += y * t * t;
            }

            double determinant = (s0 * ((s2 * s4) - (s3 * s3))) - (s1 * ((s1 * s4) - (s3 * s2))) + (s2 * ((s1 * s3) - (s2 * s2)));
            if (System.Math.Abs(determinant) < 1e-9)
            {
                return 0f;
            }

            double c = ((s0 * ((s2 * y2) - (s3 * y1))) - (s1 * ((s1 * y2) - (s3 * y0))) + (s2 * ((s1 * y1) - (s2 * y0)))) / determinant;
            return (float)(-2.0 * c);
        }

        /// <summary>
        /// Both paths as drawn, a line each (short yellow, long pink), pictured from the side of the longer one with
        /// whatever stands in the way hidden for the picture.
        /// </summary>
        IEnumerator PicturePaths(List<List<Vector3>> paths)
        {
            var lines = new List<GameObject>();
            Color[] colours = { new Color(1f, 0.86f, 0.2f), new Color(1f, 0.4f, 0.7f) };
            List<Vector3> longest = paths[paths.Count - 1];
            Vector3 from = longest[0];
            Vector3 to = longest[longest.Count - 1];
            for (int p = 0; p < paths.Count; p++)
            {
                // Each throw left from its own crossing; both are drawn from where the long one left, so they compare.
                Vector3 offset = from - paths[p][0];
                offset.y = 0f;
                var lineObject = new GameObject("GravityPath" + p);
                var line = lineObject.AddComponent<LineRenderer>();
                line.sharedMaterial = Force.LineMaterial;
                line.useWorldSpace = true;
                line.widthMultiplier = 0.7f;
                line.startColor = colours[p % colours.Length];
                line.endColor = colours[p % colours.Length];
                line.positionCount = paths[p].Count;
                for (int i = 0; i < paths[p].Count; i++)
                {
                    line.SetPosition(i, paths[p][i] + offset);
                }

                lines.Add(lineObject);
            }

            Vector3 along = to - from;
            along.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
            Vector3 middle = ((from + to) * 0.5f) + (Vector3.up * 8f);
            var cameraObject = new GameObject("GravityCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(GravityPictureWidth, GravityPictureHeight, 24);
            camera.targetTexture = target;
            camera.fieldOfView = 40f;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = 600f;
            camera.transform.position = middle + (side * (along.magnitude * 1.25f)) + (Vector3.up * 4f);
            camera.transform.LookAt(middle);

            var points = new List<Vector3>();
            foreach (List<Vector3> path in paths)
            {
                for (int i = 0; i < path.Count; i += 3)
                {
                    points.Add(path[i] + new Vector3(from.x - path[0].x, 0f, from.z - path[0].z));
                }
            }

            HideInTheWayOf(camera.transform.position, points);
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
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = System.IO.Path.Combine(_evidenceDirectory, "01-short-and-long-throw.png");
                System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(picture);
            Object.Destroy(cameraObject);
            target.Release();
            foreach (GameObject line in lines)
            {
                Object.Destroy(line);
            }
        }

        /// <summary>Hides, for a picture, what stands between the eye and any of these points.</summary>
        void HideInTheWayOf(Vector3 eye, List<Vector3> points)
        {
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || renderer is LineRenderer || renderer.bounds.size.y < 1f || renderer.GetComponentInParent<MonsterView>() != null)
                {
                    continue;
                }

                foreach (Vector3 point in points)
                {
                    var ray = new Ray(eye, point - eye);
                    if (renderer.bounds.IntersectRay(ray, out float along) && along < (point - eye).magnitude - 1f)
                    {
                        renderer.enabled = false;
                        _hiddenForPicture.Add(renderer);
                        break;
                    }
                }
            }

            Log("[gravity] hid " + _hiddenForPicture.Count + " things in the camera's way");
        }
    }
}
#endif
