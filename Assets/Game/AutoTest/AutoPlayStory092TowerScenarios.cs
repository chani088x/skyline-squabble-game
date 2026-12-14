#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 092 step 2, the downtown towers: every tower is stacked from the Blender pieces (CityTowers.fbx) with a
    /// far-away model and an LOD group, painted one of the towers' colours, as tall as the city made it; the pictures
    /// show a tower whole and its lobby by day (story 115), and the city with near and far towers. The triangles
    /// drawn for the towers are logged next to what the code-made towers had.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The tower pictures are taken with a camera of the scenario's own, up in the air on the open side of a
        // tower (a tower stands at a corner of its block, buildings on its other sides): whole from a distance as
        // far as the tower is high, its lobby close, and from far enough that it wears its far-away model.
        const int TowerPictureWidth = 1280;
        const int TowerPictureHeight = 720;
        const float TowerFieldOfView = 50f;
        const float WholeTowerDistance = 1.6f;
        const float WholeTowerCameraHeight = 0.4f;
        const float WholeTowerLookHeight = 0.5f;
        const float LobbyCameraDistance = 15f;
        const float LobbyCameraHeight = 3f;
        const float FarTowerDistance = 300f;
        const float FarTowerCameraHeight = 60f;

        // The monsters stand this far behind the tower for its pictures, out of the way.
        const float MonstersBehind = 70f;
        const float MonstersApart = 20f;

        // How far along a direction from a tower the ground is checked for standing buildings, and how wide.
        const float OpenSideLength = 45f;
        const float OpenSideWidth = 12f;

        IEnumerator CityTowersScenario()
        {
            yield return StartPassiveSingle();
            Flow.Config.GroundItemMax = 0;
            CheckTowerModels();
            int tower = TowerToPicture(out Vector2 open, out float height);
            Check(tower >= 0, "a tower stands to be pictured");

            var target = new RenderTexture(TowerPictureWidth, TowerPictureHeight, 24);
            var cameraObject = new GameObject("TowerCamera");
            Camera towerCamera = cameraObject.AddComponent<Camera>();
            towerCamera.fieldOfView = TowerFieldOfView;
            towerCamera.farClipPlane = 2000f;
            towerCamera.targetTexture = target;
            towerCamera.enabled = false;

            View.Environment.SettleForTesting();
            yield return StandInTheOpen();
            yield return WaitSeconds(0.6f);
            LogDrawnTowerTriangles("day city");
            yield return Screenshot("01-day-city");
            if (tower < 0)
            {
                Object.Destroy(cameraObject);
                target.Release();
                yield break;
            }

            // The monsters out of the pictures: behind the tower, on the other side from the camera.
            GameSimulation sim = Flow.Session.Simulation;
            Vector2 behind = Layout[tower].Position - (open * MonstersBehind);
            for (int slot = 0; slot < sim.Monsters.Length; slot++)
            {
                sim.Monsters[slot].Position = behind + (new Vector2(open.y, -open.x) * (slot * MonstersApart));
            }

            yield return WaitSeconds(0.6f);
            Vector3 foot = new Vector3(Layout[tower].Position.x, 0f, Layout[tower].Position.y);
            Vector3 outward = new Vector3(open.x, 0f, open.y);
            float half = Flow.Config.HugeSpec.FootprintHalfSize;
            Vector3 middle = foot + (Vector3.up * (height * WholeTowerLookHeight));
            yield return TowerPicture(towerCamera, target, foot + (outward * (half + (height * WholeTowerDistance))) + (Vector3.up * (height * WholeTowerCameraHeight)), middle,
                "02-day-tower");
            Vector3 lobby = foot + (outward * half) + (Vector3.up * LobbyCameraHeight);
            yield return TowerPicture(towerCamera, target, lobby + (outward * LobbyCameraDistance), lobby, "03-day-lobby");
            yield return TowerPicture(towerCamera, target, foot + (outward * FarTowerDistance) + (Vector3.up * FarTowerCameraHeight), middle,
                "04-day-far-tower");

            Object.Destroy(cameraObject);
            target.Release();
        }

        /// <summary>Takes a picture with the scenario's camera from <paramref name="from"/> looking at <paramref name="at"/>.</summary>
        IEnumerator TowerPicture(Camera camera, RenderTexture target, Vector3 from, Vector3 at, string name)
        {
            camera.transform.position = from;
            camera.transform.LookAt(at);
            camera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(TowerPictureWidth, TowerPictureHeight, TextureFormat.RGB24, false);
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, TowerPictureWidth, TowerPictureHeight), 0, 0);
            RenderTexture.active = null;
            camera.enabled = false;
            picture.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = System.IO.Path.Combine(_evidenceDirectory, name + ".png");
                System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(picture);
        }

        /// <summary>
        /// Every tower wears the stacked Blender pieces: a near and a far-away model in an LOD group, white walls
        /// painted a tower colour, the lit windows of the storeys, as tall as the city made it.
        /// </summary>
        void CheckTowerModels()
        {
            int towers = 0;
            int wearing = 0;
            string first = null;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != BuildingSize.Huge)
                {
                    continue;
                }

                towers++;
                BuildingView view = View.BuildingAt(i);
                Mesh body = MeshOf(view.Body);
                Mesh low = MeshOf(view.LowDetail);
                LODGroup lod = view.GetComponent<LODGroup>();
                float height = TowerHeightAt(Layout[i].Position);
                bool stacked = body != null && low != null && body != low && body.name == "Tower" && low.name == "Tower_LOD1"
                    && lod != null && lod.lodCount == 2
                    && body.bounds.max.y >= height && low.bounds.max.y >= height
                    && WearsATowerColour(body) && WearsATowerColour(low)
                    && System.Array.Exists(body.colors32, colour => colour.a == 0) && System.Array.Exists(low.colors32, colour => colour.a == 0);
                wearing += stacked ? 1 : 0;
                if (!stacked && first == null)
                {
                    first = "tower " + i + " (" + height.ToString("F1") + " m): " + (body != null ? body.name + " " + body.bounds.max.y.ToString("F1") + " m" : "no body")
                        + " / " + (low != null ? low.name : "no far model") + ", LOD group " + (lod != null ? lod.lodCount.ToString() : "none");
                }
            }

            Check(towers > 0 && wearing == towers, "every tower is stacked from the Blender pieces with its far-away model: " + wearing + " of " + towers + (first != null ? "; " + first : string.Empty));
        }

        /// <summary>True when most of a mesh's day colours are one tower colour (its walls), none of them left white.</summary>
        static bool WearsATowerColour(Mesh mesh)
        {
            Color32[] colours = mesh.colors32;
            int white = 0;
            var counts = new int[CityRuntime.TowerColors.Length];
            foreach (Color32 colour in colours)
            {
                white += colour.r >= 250 && colour.g >= 250 && colour.b >= 250 && colour.a == 255 ? 1 : 0;
                for (int c = 0; c < counts.Length; c++)
                {
                    Color32 tower = CityRuntime.TowerColors[c];
                    counts[c] += colour.r == tower.r && colour.g == tower.g && colour.b == tower.b ? 1 : 0;
                }
            }

            int painted = 0;
            foreach (int count in counts)
            {
                painted = Mathf.Max(painted, count);
            }

            return white == 0 && painted > 0;
        }

        /// <summary>The height the city gave the tower standing at <paramref name="foot"/>.</summary>
        float TowerHeightAt(Vector2 foot)
        {
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind == BlockerKind.Skyscraper && blocker.Center == foot)
                {
                    return blocker.Height;
                }
            }

            return 0f;
        }

        /// <summary>
        /// The standing tower nearest the local monster and the direction (of eight) from it with the fewest standing
        /// buildings on the ground for a way out, away from the Ferris wheel; -1 when no tower stands.
        /// </summary>
        int TowerToPicture(out Vector2 open, out float height)
        {
            GameConfig game = Flow.Config;
            int best = -1;
            float bestDistance = float.MaxValue;
            open = Vector2.up;
            height = 0f;
            for (int i = 0; i < Layout.Length; i++)
            {
                float away = (Layout[i].Position - SimMe.Position).sqrMagnitude;
                if (Layout[i].Size == BuildingSize.Huge && View.IsStanding(i) && away < bestDistance)
                {
                    best = i;
                    bestDistance = away;
                }
            }

            if (best < 0)
            {
                return -1;
            }

            height = TowerHeightAt(Layout[best].Position);
            int fewest = int.MaxValue;
            for (int turn = 0; turn < 8; turn++)
            {
                float angle = turn * 45f * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                int standing = 0;
                for (int other = 0; other < Layout.Length; other++)
                {
                    Vector2 offset = Layout[other].Position - Layout[best].Position;
                    float along = Vector2.Dot(offset, direction);
                    float aside = Mathf.Abs((offset.x * direction.y) - (offset.y * direction.x));
                    standing += other != best && View.IsStanding(other) && along > 0f && along < OpenSideLength && aside < OpenSideWidth ? 1 : 0;
                }

                Vector2 spot = Layout[best].Position + (direction * OpenSideLength);
                standing += Vector2.Distance(spot, Flow.Session.Simulation.Wheel.Position) < game.WheelRadius + OpenSideWidth ? 100 : 0;
                if (standing < fewest)
                {
                    fewest = standing;
                    open = direction;
                }
            }

            return best;
        }

        /// <summary>Logs the towers' triangles drawn just now, near and far, and what the code-made towers had.</summary>
        void LogDrawnTowerTriangles(string label)
        {
            int nearDrawn = 0;
            int farDrawn = 0;
            int nearTowers = 0;
            int farTowers = 0;
            int stacked = 0;
            int stackedFar = 0;
            int codeMade = 0;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != BuildingSize.Huge)
                {
                    continue;
                }

                BuildingView view = View.BuildingAt(i);
                int near = Triangles(MeshOf(view.Body));
                int far = Triangles(MeshOf(view.LowDetail));
                stacked += near;
                stackedFar += far;
                codeMade += CodeMadeTowerTriangles(Layout[i].Position);
                if (view.Body.isVisible)
                {
                    nearDrawn += near;
                    nearTowers++;
                }

                if (view.LowDetail.isVisible)
                {
                    farDrawn += far;
                    farTowers++;
                }
            }

            Log("[city] " + label + ": tower triangles drawn " + (nearDrawn + farDrawn) + " (" + nearTowers + " near " + nearDrawn + ", " + farTowers + " far " + farDrawn
                + "); all towers near " + stacked + ", far " + stackedFar + ", code-made " + codeMade);
        }

        static int Triangles(Mesh mesh)
        {
            return mesh != null ? (int)(mesh.GetIndexCount(0) / 3) : 0;
        }

        /// <summary>
        /// The triangles of the code-made tower standing at <paramref name="foot"/> (CityRuntime.AddSkyscraper and
        /// AddWindowGrid before story 092 step 2), drawn again with the same parts to count them.
        /// </summary>
        int CodeMadeTowerTriangles(Vector2 foot)
        {
            StaticBlocker tower = default;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind == BlockerKind.Skyscraper && blocker.Center == foot)
                {
                    tower = blocker;
                }
            }

            var builder = new MeshBuilder();
            int tiers = 1 + tower.Variant;
            float bottom = 0f;
            float remaining = tower.Height;
            Vector2 half = tower.HalfSize;
            for (int tier = 0; tier < tiers; tier++)
            {
                float height = tier == tiers - 1 ? remaining : remaining * 0.62f;
                builder.AddBox(new Vector3(0f, bottom + (height * 0.5f), 0f), new Vector3(half.x * 2f, height, half.y * 2f), Color.white);
                for (float y = bottom + 2.2f; y < bottom + height - 1f; y += 2.8f)
                {
                    for (float x = -half.x + 1.4f; x <= half.x - 1.2f; x += 2.5f)
                    {
                        builder.AddPanel(new Vector3(x, y, half.y + 0.04f), Vector3.forward, Vector3.up, 1.6f, 1.8f, Color.white);
                        builder.AddPanel(new Vector3(x, y, -half.y - 0.04f), Vector3.back, Vector3.up, 1.6f, 1.8f, Color.white);
                    }

                    for (float z = -half.y + 1.4f; z <= half.y - 1.2f; z += 2.5f)
                    {
                        builder.AddPanel(new Vector3(half.x + 0.04f, y, z), Vector3.right, Vector3.up, 1.6f, 1.8f, Color.white);
                        builder.AddPanel(new Vector3(-half.x - 0.04f, y, z), Vector3.left, Vector3.up, 1.6f, 1.8f, Color.white);
                    }
                }

                bottom += height;
                remaining -= height;
                half *= 0.72f;
            }

            builder.AddBox(new Vector3(0f, bottom + 0.3f, 0f), new Vector3(half.x * 2.6f, 0.6f, half.y * 2.6f), Color.white);
            builder.AddCylinder(new Vector3(0f, bottom + 0.6f, 0f), 0.22f, 7f, Color.white);
            builder.AddSphere(new Vector3(0f, bottom + 7.7f, 0f), Vector3.one * 0.55f, Color.white, 8, 6);
            Mesh mesh = builder.ToMesh("CodeMadeTower");
            int triangles = Triangles(mesh);
            Object.Destroy(mesh);
            return triangles;
        }
    }
}
#endif
