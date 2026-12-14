#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Presentation;
using Unity.Profiling;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 061: the city's ground and dressing moved from code into a prefab the team edits by hand.
    /// The same places are shot from the same camera before and after, by day and at night, at high and
    /// phone quality, in the match city, the training city and the lobby, with what moves (traffic,
    /// balloons, the wheel, the monsters) hidden; each shot logs the frame's draw counts. The two runs are
    /// compared with tools/compare_captures.py. The checks here hold in both runs.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>The dressing prefab's instance in the scene, by name (story 061); absent before it.</summary>
        const string DressingName = "CityDressing";

        /// <summary>Where the city is shot from, and what the camera looks at.</summary>
        static readonly (string Name, Vector3 Eye, Vector3 Target)[] CityShots =
        {
            ("01-overview", new Vector3(0f, 300f, -330f), Vector3.zero),
            ("02-opening", new Vector3(0f, 6f, -30f), new Vector3(0f, 3f, 0f)),
            ("03-fountain-plaza", new Vector3(25f, 30f, -35f), Vector3.zero),
            ("04-park", new Vector3(-90f, 25f, -95f), new Vector3(-120f, 0f, -60f)),
            ("05-harbor", new Vector3(110f, 30f, -60f), new Vector3(150f, 0f, -20f)),
            ("06-downtown", new Vector3(-10f, 25f, -10f), new Vector3(30f, 5f, 30f)),
            ("07-residential", new Vector3(-130f, 22f, 70f), new Vector3(-100f, 0f, 100f)),
            ("08-coast", new Vector3(-20f, 30f, -140f), new Vector3(-20f, 0f, -195f)),
        };

        /// <summary>The training course, shot the same way.</summary>
        static readonly (string Name, Vector3 Eye, Vector3 Target)[] TrainingShots =
        {
            ("20-training-course", new Vector3(100f, 45f, 5f), new Vector3(100f, 0f, 60f)),
            ("21-training-overview", new Vector3(100f, 140f, -60f), new Vector3(100f, 0f, 60f)),
        };

        IEnumerator CityDressingScenario()
        {
            yield return WaitSeconds(1.5f);
            if (Flow.TitleShowing)
            {
                Flow.DismissTitle();
                yield return WaitSeconds(0.6f);
            }

            yield return WaitUntil(() => View.HomeStageSettled, 10f, "the home camera on the lobby");
            List<Canvas> canvases = HideScreenCanvases();
            yield return WaitSeconds(0.4f);
            yield return DressingShot("00-lobby", false);
            ShowCanvases(canvases);

            // The menu holds no city (story 118): the pictures below are of one, so it is asked for.
            yield return ShowCityInMenu();
            ReportDressing("match city");
            EnvironmentDirector sky = View.Environment;
            int quality = Flow.Graphics.Level;
            canvases = HideScreenCanvases();
            View.CameraRig.Suspended = true;
            var hidden = new List<Renderer>();
            HideMovingAndLobby(hidden);

            sky.SetForTesting(12f, true);
            foreach ((string name, Vector3 eye, Vector3 target) in CityShots)
            {
                yield return PoseAndShoot(name, eye, target, 0.8f);
            }

            // At night the lamp lights gather round the camera, so each shot waits for them to settle.
            sky.SetForTesting(22f, true);
            yield return PoseAndShoot("09-night-residential", CityShots[6].Eye, CityShots[6].Target, 2.5f);
            yield return PoseAndShoot("10-night-plaza", CityShots[2].Eye, CityShots[2].Target, 2.5f);

            // The phone's quality.
            Flow.Graphics.Apply(0, false);
            sky.SetForTesting(12f, true);
            yield return PoseAndShoot("11-overview-low", CityShots[0].Eye, CityShots[0].Target, 1f);
            yield return PoseAndShoot("12-residential-low", CityShots[6].Eye, CityShots[6].Target, 1f);
            Flow.Graphics.Apply(quality, false);

            ShowRenderers(hidden);
            View.CameraRig.Suspended = false;
            ShowCanvases(canvases);

            // The training city: a course clears four blocks of their trees and lays fences and buildings.
            yield return EnterTraining("Btn_Training");
            ReportDressing("training city");
            sky = View.Environment;

            // Training is a match, so its sky is the match's clear ten o'clock (story 115).
            sky.SettleForTesting();
            canvases = HideScreenCanvases();
            View.CameraRig.Suspended = true;
            hidden.Clear();
            HideMovingAndLobby(hidden);
            foreach ((string name, Vector3 eye, Vector3 target) in TrainingShots)
            {
                yield return PoseAndShoot(name, eye, target, 1f);
            }

            ShowRenderers(hidden);
            View.CameraRig.Suspended = false;
            ShowCanvases(canvases);
        }

        IEnumerator PoseAndShoot(string name, Vector3 eye, Vector3 target, float settleSeconds)
        {
            Transform camera = View.MainCamera.transform;
            camera.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            if (View.CameraRig.Sky != null)
            {
                View.CameraRig.Sky.position = eye;
            }

            yield return WaitSeconds(settleSeconds);
            yield return DressingShot(name, true);
        }

        /// <summary>Frames the draw counts are averaged over: a single frame's counts swing by half between runs.</summary>
        const int MeasuredFrames = 12;

        /// <summary>
        /// Shoots with time held still, so nothing moves between the two runs, and logs the draw counts: the
        /// frame's (averaged, with the preview cameras off for the count, as they draw only on
        /// some frames), and the city's own renderers the camera sees with their triangles, which do not
        /// swing at all.
        /// </summary>
        IEnumerator DressingShot(string name, bool holdTime)
        {
            var others = new List<Camera>();
            foreach (Camera other in Camera.allCameras)
            {
                if (other != View.MainCamera && other.enabled)
                {
                    other.enabled = false;
                    others.Add(other);
                }
            }

            float scale = Time.timeScale;
            if (holdTime)
            {
                Time.timeScale = 0f;
            }

            for (int frame = 0; frame < 4; frame++)
            {
                yield return null;
            }

            using ProfilerRecorder batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", MeasuredFrames);
            using ProfilerRecorder setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", MeasuredFrames);
            using ProfilerRecorder draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", MeasuredFrames);
            using ProfilerRecorder triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", MeasuredFrames);
            for (int frame = 0; frame < MeasuredFrames + 1; frame++)
            {
                yield return null;
            }

            CitySeen(out int cityRenderers, out long cityTriangles);
            Log("[dressing-metrics] " + name + " batches=" + Mean(batches) + " setpass=" + Mean(setPass) + " draws=" + Mean(draws) + " triangles=" + Mean(triangles)
                + " city-renderers=" + cityRenderers + " city-triangles=" + cityTriangles + " valid=" + batches.Valid);
            foreach (Camera other in others)
            {
                other.enabled = true;
            }

            yield return Screenshot(name);
            Time.timeScale = scale;
        }

        static long Mean(ProfilerRecorder recorder)
        {
            int count = recorder.Count;
            if (count == 0)
            {
                return -1;
            }

            long sum = 0;
            for (int i = 0; i < count; i++)
            {
                sum += recorder.GetSample(i).Value;
            }

            return sum / count;
        }

        /// <summary>The city's renderers (ground, dressing, structures, buildings) that are on and in the camera's view, and their triangles.</summary>
        void CitySeen(out int renderers, out long triangles)
        {
            Plane[] view = GeometryUtility.CalculateFrustumPlanes(View.MainCamera);
            renderers = 0;
            triangles = 0;
            if (View.City == null)
            {
                // The menu holds no city (story 118): the lobby's picture has none of one in it.
                return;
            }

            foreach (MeshRenderer renderer in View.City.GetComponentsInChildren<MeshRenderer>())
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (renderer.enabled && filter != null && filter.sharedMesh != null && GeometryUtility.TestPlanesAABB(view, renderer.bounds))
                {
                    renderers++;
                    Mesh mesh = filter.sharedMesh;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        triangles += (long)mesh.GetIndexCount(sub) / 3;
                    }
                }
            }
        }

        /// <summary>What the city's dressing is made of, and that none of it can be touched.</summary>
        void ReportDressing(string label)
        {
            CityRuntime city = View.City;
            Log("[dressing] " + label + ": " + city.LampPositions.Count + " lamps, " + city.TreeSpots.Count + " trees, " + city.FountainPositions.Count + " fountains");
            Check(city.LampPositions.Count > 0 && city.TreeSpots.Count > 0, label + ": the city knows its lamps and trees");
            GameObject dressing = GameObject.Find(DressingName);
            if (dressing == null)
            {
                Log("[dressing] " + label + ": no dressing prefab in the scene (built in code)");
                return;
            }

            Collider[] colliders = dressing.GetComponentsInChildren<Collider>(true);
            Rigidbody[] bodies = dressing.GetComponentsInChildren<Rigidbody>(true);
            Check(colliders.Length == 0 && bodies.Length == 0, label + ": the dressing has no colliders or bodies in the game: " + colliders.Length + " colliders, " + bodies.Length + " bodies");
        }

        List<Canvas> HideScreenCanvases()
        {
            var hidden = new List<Canvas>();
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace && canvas.enabled)
                {
                    canvas.enabled = false;
                    hidden.Add(canvas);
                }
            }

            return hidden;
        }

        static void ShowCanvases(List<Canvas> canvases)
        {
            foreach (Canvas canvas in canvases)
            {
                canvas.enabled = true;
            }
        }

        /// <summary>Hides what moves (cars, balloons, the wheel, the monsters, particles) and the lobby high over the city.</summary>
        void HideMovingAndLobby(List<Renderer> hidden)
        {
            var moving = new HashSet<string> { "Car", "Balloon", "BalloonRope", "FerrisWheel" };
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                bool hide = moving.Contains(renderer.gameObject.name)
                    || renderer is ParticleSystemRenderer
                    || renderer.GetComponentInParent<MonsterView>() != null
                    || (View.Stage != null && renderer.transform.IsChildOf(View.Stage.transform))
                    || renderer.gameObject.scene.name == LobbySign.SceneName;
                if (hide && renderer.enabled)
                {
                    renderer.enabled = false;
                    hidden.Add(renderer);
                }
            }
        }

        static void ShowRenderers(List<Renderer> hidden)
        {
            foreach (Renderer renderer in hidden)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }
        }
    }
}
#endif
