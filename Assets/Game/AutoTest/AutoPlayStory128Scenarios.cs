#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 128: a park's pond is a round model with a bank of stones, lily pads and reeds, its water a part of
    /// its own that moves, and no tree stands on a pond. The pictures are taken with a camera of the scenario's
    /// own beside and over a pond, and then with the game's camera from a monster standing by it.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string PondBankMesh = "ParkPond";
        const string PondWaterMesh = "ParkPondWater";
        const string PondWaterChild = "Water";
        const string PondWaterShader = "SkylineSquabble/PondWater";

        const int PondPictureWidth = 1280;
        const int PondPictureHeight = 720;
        const float PondFieldOfView = 50f;

        // The trees stand round a pond, so the pictures are taken along the way out of it that they leave most
        // open, of this many ways round it, looking this far along each.
        const int PondWaysTried = 36;
        const float PondSightReach = 22f;

        // How far out along that way the scenario's camera stands and how high: once over the trees' tops, once
        // at a monster's eye. And what it looks at, from the pond's middle.
        const float PondBesideOut = 11f;
        const float PondBesideHeight = 8f;
        const float PondLowOut = 11.4f;
        const float PondLowHeight = 2.6f;
        static readonly Vector3 PondLookAt = new Vector3(0f, 0.3f, 0f);

        // Straight down on the water for the two pictures that are compared: nothing but the pond is in them.
        const float PondAboveHeight = 9f;
        const float PondAboveFieldOfView = 34f;

        // The water is seen to move when, a little later, this share of the picture or more has changed by more
        // than this much of a colour's range; and it is the water alone when less than this share has.
        const float PondWaitSeconds = 1.6f;
        const float PondChangedColour = 0.04f;
        const float PondLeastChanged = 0.01f;
        const float PondMostChanged = 0.6f;

        // The monsters stand this far from the pond for the camera's pictures. For the game's, the local one stands
        // this far out along the open way and this far to its side, so its own body does not hide the pond.
        const float PondMonstersAway = 60f;
        const float PondMonsterOut = 10f;
        const float PondMonsterAside = 4f;

        void SelectStory128(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "pond": routine = PondScenario(); break;
            }
        }

        IEnumerator PondScenario()
        {
            yield return StartPassiveSingle();
            Flow.Config.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            GameSimulation sim = Flow.Session.Simulation;

            Transform dressing = View.City.Dressing;
            PondMarker[] ponds = dressing != null ? dressing.GetComponentsInChildren<PondMarker>() : new PondMarker[0];
            Check(ponds.Length > 0, "the parks' ponds are marked in the city's dressing: " + ponds.Length);
            if (ponds.Length == 0)
            {
                yield return Screenshot("01-no-pond-found");
                yield break;
            }

            int models = 0;
            int waters = 0;
            int round = 0;
            foreach (PondMarker pond in ponds)
            {
                var filter = pond.GetComponent<MeshFilter>();
                Mesh bank = filter != null ? filter.sharedMesh : null;
                models += bank != null && bank.name == PondBankMesh ? 1 : 0;
                round += bank != null && Mathf.Abs((bank.bounds.size.x / bank.bounds.size.z) - 1f) < 0.05f && bank.bounds.extents.x <= CityDressingShapes.PondOuterRadius + 0.01f ? 1 : 0;
                Transform water = pond.transform.Find(PondWaterChild);
                var waterFilter = water != null ? water.GetComponent<MeshFilter>() : null;
                var waterRenderer = water != null ? water.GetComponent<MeshRenderer>() : null;
                waters += waterRenderer != null && waterRenderer.enabled && waterFilter != null && waterFilter.sharedMesh != null && waterFilter.sharedMesh.name == PondWaterMesh
                    && waterRenderer.sharedMaterial != null && waterRenderer.sharedMaterial.shader.name == PondWaterShader ? 1 : 0;
            }

            Check(models == ponds.Length, "every pond is the model: " + models + " of " + ponds.Length);
            Check(round == ponds.Length, "round, and no wider than the trees are kept clear of: " + round + " of " + ponds.Length);
            Check(waters == ponds.Length, "every pond has its water as a part of its own, drawn by the shader that moves it: " + waters + " of " + ponds.Length);

            IReadOnlyList<Vector2> trees = View.City.TreeSpots;
            var onPond = new List<string>();
            foreach (Vector2 tree in trees)
            {
                foreach (PondMarker pond in ponds)
                {
                    if (CityDressing.OnPond(tree, pond))
                    {
                        onPond.Add(tree.ToString("F1"));
                    }
                }
            }

            Check(trees.Count > 0 && onPond.Count == 0, "no tree of the " + trees.Count + " stands on a pond: " + onPond.Count + (onPond.Count > 0 ? " at " + string.Join(" ", onPond) : string.Empty));

            // The pond nearest the middle of the map, with the monsters out of the way.
            PondMarker shown = ponds[0];
            foreach (PondMarker pond in ponds)
            {
                shown = pond.Spot.sqrMagnitude < shown.Spot.sqrMagnitude ? pond : shown;
            }

            Vector2 way = Vector2.right;
            float open = -1f;
            for (int step = 0; step < PondWaysTried; step++)
            {
                float angle = step * 2f * Mathf.PI / PondWaysTried;
                var tried = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float clear = PondSightClear(shown.Spot, tried, trees);
                if (clear > open)
                {
                    open = clear;
                    way = tried;
                }
            }

            Log("the pond at " + shown.Spot.ToString("F0") + " is pictured from " + way.ToString("F2") + ", where the nearest tree stands " + open.ToString("F1") + " m aside of the line of sight");
            Vector3 middle = shown.transform.position;
            Vector2 away = shown.Spot + new Vector2(PondMonstersAway, PondMonstersAway);
            for (int slot = 0; slot < sim.Monsters.Length; slot++)
            {
                sim.Monsters[slot].Position = new Vector2(CityLayout.NearestRoad(away.x), CityLayout.NearestRoad(away.y) + (slot * 6f));
            }

            yield return WaitSeconds(0.6f);
            var target = new RenderTexture(PondPictureWidth, PondPictureHeight, 24);
            var cameraObject = new GameObject("PondCamera");
            Camera pondCamera = cameraObject.AddComponent<Camera>();
            pondCamera.fieldOfView = PondFieldOfView;
            pondCamera.farClipPlane = 2000f;
            pondCamera.targetTexture = target;
            pondCamera.enabled = false;

            var pictures = new List<Color32[]>();
            yield return PondPicture(pondCamera, target, middle + new Vector3(way.x * PondBesideOut, PondBesideHeight, way.y * PondBesideOut), middle + PondLookAt, Vector3.up, "01-pond", null);
            yield return PondPicture(pondCamera, target, middle + new Vector3(way.x * PondLowOut, PondLowHeight, way.y * PondLowOut), middle + PondLookAt, Vector3.up, "02-pond-from-the-ground", null);

            // Twice from straight above, a moment apart: what changed between them is the water.
            pondCamera.fieldOfView = PondAboveFieldOfView;
            Vector3 above = middle + (Vector3.up * PondAboveHeight);
            yield return PondPicture(pondCamera, target, above, middle, Vector3.forward, "03-water", pictures);
            yield return WaitSeconds(PondWaitSeconds);
            yield return PondPicture(pondCamera, target, above, middle, Vector3.forward, "04-water-a-moment-later", pictures);
            int changed = 0;
            for (int i = 0; i < pictures[0].Length; i++)
            {
                Color32 before = pictures[0][i];
                Color32 after = pictures[1][i];
                int most = Mathf.Max(Mathf.Abs(before.r - after.r), Mathf.Max(Mathf.Abs(before.g - after.g), Mathf.Abs(before.b - after.b)));
                changed += most > PondChangedColour * 255f ? 1 : 0;
            }

            float share = changed / (float)pictures[0].Length;
            Check(share >= PondLeastChanged && share <= PondMostChanged, "the water moves and nothing else in the picture does: " + (share * 100f).ToString("F1") + "% of it changed in " + PondWaitSeconds + " s");
            Object.Destroy(cameraObject);
            target.Release();

            // As a player meets it: the local monster out along the open way and to the side of it that has fewer
            // trees between the pond and the game's camera behind the monster, looking past the pond.
            var aside = new Vector2(-way.y, way.x);
            aside = PondSightClear(shown.Spot + (aside * PondMonsterAside), way, trees) >= PondSightClear(shown.Spot - (aside * PondMonsterAside), way, trees) ? aside : -aside;
            Vector2 beside = shown.Spot + (way * PondMonsterOut) + (aside * PondMonsterAside);
            SimMe.Position = beside;
            yield return StandInTheOpen(-way);
            SimMe.Position = beside;
            yield return WaitSeconds(0.8f);
            yield return Screenshot("05-in-the-game");
        }

        /// <summary>
        /// How near the nearest tree stands to the line of sight from <paramref name="from"/> out along
        /// <paramref name="way"/>, in metres.
        /// </summary>
        static float PondSightClear(Vector2 from, Vector2 way, IReadOnlyList<Vector2> trees)
        {
            float clear = float.MaxValue;
            foreach (Vector2 tree in trees)
            {
                Vector2 to = tree - from;
                float along = Mathf.Clamp(Vector2.Dot(to, way), 0f, PondSightReach);
                clear = Mathf.Min(clear, (to - (way * along)).magnitude);
            }

            return clear;
        }

        /// <summary>
        /// Takes a picture with the scenario's camera from <paramref name="from"/> looking at <paramref name="at"/>,
        /// and adds its pixels to <paramref name="keep"/> when that is given.
        /// </summary>
        IEnumerator PondPicture(Camera camera, RenderTexture target, Vector3 from, Vector3 at, Vector3 up, string name, List<Color32[]> keep)
        {
            camera.transform.position = from;
            camera.transform.LookAt(at, up);
            camera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(PondPictureWidth, PondPictureHeight, TextureFormat.RGB24, false);
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, PondPictureWidth, PondPictureHeight), 0, 0);
            RenderTexture.active = null;
            camera.enabled = false;
            picture.Apply();
            keep?.Add(picture.GetPixels32());
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = System.IO.Path.Combine(_evidenceDirectory, name + ".png");
                System.IO.File.WriteAllBytes(path, picture.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(picture);
        }
    }
}
#endif
