#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cinemachine;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks the terrain around the city, its plants, the lookout, and the opening cutscene.</summary>
    public sealed partial class AutoPlayDriver
    {
        const float SeaLevel = -1.4f;

        IEnumerator TerrainScenario()
        {
            yield return WaitSeconds(1f);

            // The land round the city belongs to the map (story 118): the menu has none until one is loaded.
            Check(Terrain.activeTerrain == null, "the menu's scene holds no terrain");
            yield return ShowCityInMenu();
            Terrain terrain = Terrain.activeTerrain;
            Check(terrain != null && terrain.name == "OuterTerrain", "the scene has the outer terrain");
            if (terrain == null)
            {
                yield break;
            }

            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            float HeightAt(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + origin.y;

            Check(data.heightmapResolution == 513 && Mathf.Approximately(data.size.x, 1400f), "the terrain is a 513-sample heightmap 1400 m across: " + data.heightmapResolution);
            Check(HeightAt(0f, 0f) < SeaLevel - 5f && HeightAt(180f, -180f) < SeaLevel - 5f, "under the city the terrain stays below the sea: " + HeightAt(0f, 0f).ToString("F1"));
            GameObject lookout = GameObject.Find("Landmark_Lookout");
            Check(lookout != null, "the lookout is in the scene");
            Vector3 hill = lookout != null ? lookout.transform.position : Vector3.zero;
            float hillHeight = HeightAt(hill.x, hill.z);
            Check(hillHeight > SeaLevel + 25f, "the lookout's island rises well above the sea: " + hillHeight.ToString("F1") + " m");
            Check(HeightAt(0f, 650f) > SeaLevel + 20f, "the mainland has hills: " + HeightAt(0f, 650f).ToString("F1") + " m");
            Check(Mathf.Abs(HeightAt(0f, 492f) - 7.2f) < 1.5f, "the land is level where the bridge comes ashore: " + HeightAt(0f, 492f).ToString("F1") + " m");

            // Ground textures.
            Check(data.terrainLayers.Length == 4 && data.terrainLayers.All(layer => layer.diffuseTexture != null), "four ground textures are painted on: " + data.terrainLayers.Length);
            float[,,] weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            var totals = new float[4];
            for (int j = 0; j < data.alphamapHeight; j += 4)
            {
                for (int i = 0; i < data.alphamapWidth; i += 4)
                {
                    for (int layer = 0; layer < 4; layer++)
                    {
                        totals[layer] += weights[j, i, layer];
                    }
                }
            }

            Check(totals.All(total => total > 20f), "sand, grass, rock and meadow are all used: " + string.Join(", ", totals.Select(total => total.ToString("F0"))));
            int topI = Mathf.RoundToInt(((hill.x / data.size.x) + 0.5f) * (data.alphamapWidth - 1));
            int topJ = Mathf.RoundToInt(((hill.z / data.size.z) + 0.5f) * (data.alphamapHeight - 1));
            Check(weights[topJ, topI, 0] < 0.1f, "the hilltop is not sand: " + weights[topJ, topI, 0].ToString("F2"));

            // Trees.
            Check(data.treePrototypes.Length == 2 && data.treeInstanceCount > 300, "trees of two kinds are planted: " + data.treeInstanceCount);
            int wet = 0;
            int steep = 0;
            foreach (TreeInstance tree in data.treeInstances)
            {
                float height = data.GetInterpolatedHeight(tree.position.x, tree.position.z) + origin.y;
                wet += height < SeaLevel + 3.5f ? 1 : 0;
                steep += data.GetSteepness(tree.position.x, tree.position.z) > 25f ? 1 : 0;
            }

            Check(wet == 0 && steep == 0, "no tree stands in the water or on a cliff: " + wet + " wet, " + steep + " steep");

            // Grass and flowers.
            Check(data.detailPrototypes.Length == 2, "grass and flowers are set up as terrain details");
            int[,] grass = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 0);
            int[,] flowers = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 1);
            int grassCells = 0;
            int flowerCells = 0;
            foreach (int cell in grass)
            {
                grassCells += cell > 0 ? 1 : 0;
            }

            foreach (int cell in flowers)
            {
                flowerCells += cell > 0 ? 1 : 0;
            }

            Check(grassCells > 2000 && flowerCells > 50, "grass and flowers cover the green ground: " + grassCells + " and " + flowerCells + " cells");

            // The lookout stands on the hill and has its parts.
            if (lookout != null)
            {
                MeshFilter[] parts = lookout.GetComponentsInChildren<MeshFilter>();
                Check(parts.Length == 6 && parts.All(part => part.sharedMesh != null && part.sharedMesh.vertexCount > 7), "the lookout has its six modelled parts: " + parts.Length);
                Check(Mathf.Abs(hill.y - hillHeight) < 1.5f, "the lookout stands on the ground: " + (hill.y - hillHeight).ToString("F2") + " m off");
                Bounds bounds = lookout.GetComponentsInChildren<MeshRenderer>().Select(part => part.bounds).Aggregate((a, b) =>
                {
                    a.Encapsulate(b);
                    return a;
                });
                Check(bounds.size.y > 12f, "the lookout is a tower: " + bounds.size.y.ToString("F1") + " m tall");
            }

            yield return Screenshot("01-menu-with-terrain");

            // A close look: stand the menu camera on the island, facing the lookout over the grass.
            GameCamera rig = View.CameraRig;
            GameObject canvas = GameObject.Find("Canvas");
            canvas.SetActive(false);
            rig.Suspended = true;
            Transform eye = View.MainCamera.transform;
            Vector3 stand = hill + new Vector3(-27f, 0f, -21f);
            stand.y = HeightAt(stand.x, stand.z) + 7f;
            eye.SetPositionAndRotation(stand, Quaternion.LookRotation((hill + (Vector3.up * 7f)) - stand));
            rig.Sky.position = stand;
            yield return WaitSeconds(0.6f);
            yield return Screenshot("02-lookout-on-the-island");
            Vector3 shore = new Vector3(70f, 0f, 500f);
            shore.y = HeightAt(shore.x, shore.z) + 14f;
            eye.SetPositionAndRotation(shore, Quaternion.LookRotation(new Vector3(-0.35f, 0.08f, 1f)));
            rig.Sky.position = shore;
            yield return WaitSeconds(0.6f);
            yield return Screenshot("03-mainland-hills");
            rig.Suspended = false;
            canvas.SetActive(true);

            // The terrain must not cost the match its frame rate.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);
            int frames = 0;
            float worst = 0f;
            float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 4f)
            {
                frames++;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                yield return null;
            }

            float fps = frames / (Time.realtimeSinceStartup - started);
            Log("in a match with the terrain: " + fps.ToString("F0") + " fps, worst frame " + (worst * 1000f).ToString("F0") + " ms");
            Check(fps > 60f, "the match still runs fast with the terrain: " + fps.ToString("F0") + " fps");

            // For the record: what the trees, and what the whole terrain, cost. The round has its own map, loaded
            // for it (story 118): the land looked at above went with the one before.
            terrain = Terrain.activeTerrain;
            Check(terrain != null && terrain.name == "OuterTerrain", "the round's map has its own outer terrain");
            if (terrain == null)
            {
                yield break;
            }

            terrain.drawTreesAndFoliage = false;
            yield return WaitSeconds(0.5f);
            frames = 0;
            started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 2f)
            {
                frames++;
                yield return null;
            }

            float withoutTrees = frames / (Time.realtimeSinceStartup - started);
            terrain.enabled = false;
            yield return WaitSeconds(0.5f);
            frames = 0;
            started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 2f)
            {
                frames++;
                yield return null;
            }

            float withoutTerrain = frames / (Time.realtimeSinceStartup - started);
            Log("without trees and grass " + withoutTrees.ToString("F0") + " fps; without the terrain " + withoutTerrain.ToString("F0") + " fps");
            terrain.enabled = true;
            terrain.drawTreesAndFoliage = true;
        }

        /// <summary>The opening is played again from the settings window (story 037).</summary>
        IEnumerator WatchIntroFromSettings()
        {
            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_SettingsIntro") && GameObject.Find("Btn_SettingsIntro").GetComponent<UnityEngine.UI.Button>().interactable, "the settings offer the opening");
            yield return ClickButton("Btn_SettingsIntro");
        }

        IEnumerator CutsceneScenario()
        {
            yield return WaitSeconds(1f);
            CutsceneDirector cutscene = Flow.Cutscene;
            Check(cutscene != null && !cutscene.IsPlaying && cutscene.PlayCount == 0, "an automated run does not open with the cutscene unless asked");
            CinemachineBrain brain = View.MainCamera.GetComponent<CinemachineBrain>();
            Check(brain != null && !brain.enabled, "Cinemachine leaves the camera alone outside the cutscene");
            Check(FindObjectsByType<CinemachineVirtualCamera>(FindObjectsSortMode.None).Length == 3, "three virtual cameras are in the scene");
            Check(Mathf.Abs(cutscene.Duration - 14f) < 0.05f, "the timeline is fourteen seconds long: " + cutscene.Duration);
            Vector2 idle0 = View.Monsters[0].Position;

            yield return WatchIntroFromSettings();
            // The city it films is loaded for it first, behind the loading screen (story 118).
            Check(!View.HasMap, "the menu holds no city until the opening asks for one");
            // While the loading screen lifts, the picture behind it is the opening held on its first frame.
            string heldShot = null;
            bool heldOnAnotherShot = false;
            yield return WaitUntil(
                () =>
                {
                    if (cutscene.IsPlaying && cutscene.HeldForLoading && !AppSession.Current.ScreenHidden && brain.ActiveVirtualCamera != null)
                    {
                        heldOnAnotherShot |= brain.ActiveVirtualCamera.Name != "ShotA_Lookout";
                        heldShot = heldOnAnotherShot && heldShot != null && heldShot != "ShotA_Lookout" ? heldShot : brain.ActiveVirtualCamera.Name;
                    }

                    return cutscene.IsPlaying && !AppSession.Current.Covered;
                },
                30f,
                "the cutscene starts once its city is loaded");
            Check(heldShot != null && !heldOnAnotherShot, "the picture held while the loading screen lifts is the first shot's: " + (heldShot ?? "none seen"));
            Check(View.HasMap && Flow.Maps.Loaded == SkylineSquabble.Presentation.MapLoader.Show, "the city is there for the opening");
            Check(!IsShown("Btn_CloseSettings"), "the settings window closes for it");
            Check(brain.enabled && View.CameraRig.Suspended, "Cinemachine takes the camera for the cutscene");
            Check(!IsShown("Menu") && IsShown("CutsceneScreen") && IsShown("Cutscene_BarTop") && IsShown("Cutscene_Skip"), "the menu gives way to the film bars and the skip hint");

            var liveCameras = new List<string>();
            bool blended = false;
            bool titleEarly = false;
            bool titleGone = false;
            bool titleLate = false;
            float travelled = 0f;
            float roarMin = float.MaxValue;
            float roarMax = 0f;
            int framesInsideSomething = 0;
            bool bothInFrame = false;
            Vector3 lastEye = View.MainCamera.transform.position;
            var pictured = new HashSet<int>();
            float deadline = Time.realtimeSinceStartup + 20f;
            while (cutscene.IsPlaying && Time.realtimeSinceStartup < deadline)
            {
                float time = cutscene.Elapsed;
                string live = brain.ActiveVirtualCamera != null ? brain.ActiveVirtualCamera.Name : string.Empty;
                if (live.Length > 0 && (liveCameras.Count == 0 || liveCameras[liveCameras.Count - 1] != live))
                {
                    liveCameras.Add(live);
                }

                blended |= brain.IsBlending;
                titleEarly |= time > 1.2f && time < 4.4f && cutscene.TitleVisible && IsShown("Cutscene_Title");
                titleGone |= time > 5f && time < 12f && !cutscene.TitleVisible && !IsShown("Cutscene_Title");
                titleLate |= time > 12.6f && cutscene.TitleVisible;
                // Buildings have colliders, so a camera inside one overlaps it.
                Collider[] touching = Physics.OverlapSphere(View.MainCamera.transform.position, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (touching.Length > 0)
                {
                    if (framesInsideSomething == 0)
                    {
                        Log("camera inside " + touching[0].name + " at " + time.ToString("F2") + " s, position " + View.MainCamera.transform.position);
                    }

                    framesInsideSomething++;
                }
                if (time > 10.5f && time < 13f)
                {
                    Vector3 first = View.MainCamera.WorldToViewportPoint(View.Monsters[0].FacePoint);
                    Vector3 second = View.MainCamera.WorldToViewportPoint(View.Monsters[1].FacePoint);
                    bothInFrame |= first.z > 0f && second.z > 0f && first.x > 0.02f && first.x < 0.98f && second.x > 0.02f && second.x < 0.98f
                        && first.y > 0.15f && first.y < 0.85f && second.y > 0.15f && second.y < 0.85f;
                }

                travelled += (View.MainCamera.transform.position - lastEye).magnitude;
                lastEye = View.MainCamera.transform.position;
                if (time > 10f && time < 13.4f)
                {
                    float scale = View.Monsters[0].Body.localScale.x;
                    roarMin = Mathf.Min(roarMin, scale);
                    roarMax = Mathf.Max(roarMax, scale);
                }

                int shot = time < 3f ? 0 : time < 7f ? 1 : time < 11.4f ? 2 : 3;
                if (time > 2.2f && pictured.Add(shot) && shot > 0)
                {
                    yield return Screenshot(shot == 1 ? "04-cutscene-lookout" : shot == 2 ? "05-cutscene-flyover" : "06-cutscene-duel");
                }

                yield return null;
            }

            yield return null;
            Log("live cameras in order: " + string.Join(" > ", liveCameras) + "; camera travelled " + travelled.ToString("F0") + " m; roar scale " + roarMin.ToString("F2") + " to " + roarMax.ToString("F2"));
            CollectionAssertNames(new[] { "ShotA_Lookout", "ShotB_Flyover", "ShotC_Duel" }, liveCameras, "the Cinemachine track made each virtual camera live in turn");
            Check(blended, "the cameras blend into each other");
            Check(framesInsideSomething == 0, "the camera never passes through a building: " + framesInsideSomething + " frames inside one");
            Check(bothInFrame, "the last shot has both monsters in the picture");
            Check(travelled > 200f, "the animation tracks moved the cameras: " + travelled.ToString("F0") + " m");
            Check(titleEarly && titleGone && titleLate, "the title signals showed, hid and showed the title: " + titleEarly + "/" + titleGone + "/" + titleLate);
            Check(cutscene.SignalsReceived == 5, "all five timeline signals arrived: " + cutscene.SignalsReceived);
            Check(roarMax - roarMin > 0.08f, "the roar animation track moved the monsters: " + (roarMax - roarMin).ToString("F2"));
            Check(cutscene.FinishedCount == 1 && cutscene.SkippedCount == 0 && !cutscene.IsPlaying, "the cutscene ended by itself");
            // Story 130: its last scene stays, going round, as the title's; the city and the camera stay with it.
            Check(cutscene.Looping && brain.enabled && View.CameraRig.Suspended && View.HasMap, "its last scene goes on behind the title, the camera still Cinemachine's");
            yield return WaitSeconds(0.6f);
            Check(Ui.TitleOpen && !IsShown("Menu") && !IsShown("CutsceneScreen"), "the title is up over it, and the film's bars are gone");
            yield return Screenshot("06b-title-after-the-film");

            // Play: the camera and the monsters are given back, and the city goes (story 118).
            Flow.DismissTitle();
            yield return null;
            Check(!cutscene.Looping && !brain.enabled && !View.CameraRig.Suspended, "play hands the camera back");
            yield return WaitSeconds(0.3f);
            Check((View.Monsters[0].Position - idle0).magnitude < 0.5f, "the monsters are back where they wait");
            yield return WaitSeconds(0.5f);
            Check(IsShown("Menu") && !View.HasMap && View.CameraRig.CurrentShot == GameCamera.Shot.Stage, "the city is let go and the lobby's stage is behind the menu again: " + View.CameraRig.CurrentShot);

            // Play it again and skip.
            yield return WatchIntroFromSettings();
            yield return WaitUntil(() => cutscene.IsPlaying && !AppSession.Current.Covered, 30f, "the cutscene starts again");
            yield return WaitUntil(() => cutscene.Elapsed > 1.5f, 4f, "a second and a half in");
            Check((View.Monsters[0].Position - cutscene.StageFirst).magnitude < 0.5f, "the monsters stand on their marks for the cutscene");
            CheckStageClearOfTrees(cutscene);
            yield return PulseKey(Key.Escape);
            yield return null;
            Check(!cutscene.IsPlaying && cutscene.SkippedCount == 1 && cutscene.FinishedCount == 1, "Escape skips the cutscene at once");
            Check(cutscene.Looping && brain.enabled && Ui.TitleOpen && !IsShown("Menu"), "skipped, it goes straight to its last scene, with the title up");
            Check(!IsShown("Slider_Sensitivity"), "skipping does not open the settings window");
            yield return WaitSeconds(0.6f);
            Check(!IsShown("CutsceneScreen"), "and the film's bars are gone");
            yield return Screenshot("07-title-after-skip");

            // A match afterwards uses the game's own camera.
            Flow.AiCreated += ai => ai.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return WaitSeconds(1f);
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.ThirdPerson && !brain.enabled, "the match is shown by the game's chase camera");
            Vector3 toMonster = View.Monsters[View.LocalSlot].transform.position - View.MainCamera.transform.position;
            Check(toMonster.magnitude < 40f, "the camera is behind the player's monster: " + toMonster.magnitude.ToString("F0") + " m away");
            cutscene.Play();
            yield return null;
            Check(!cutscene.IsPlaying, "the cutscene cannot start during a match");
        }

        /// <summary>
        /// No tree stands in a monster on its mark, nor between the last shot's camera and either
        /// monster: the opening used to show both monsters hung on the plaza's trees.
        /// </summary>
        void CheckStageClearOfTrees(CutsceneDirector cutscene)
        {
            float clearance = (Flow.Config.MonsterRadius * 1.5f) + 1.5f;
            const float SightClearance = 2.5f;
            Vector2[] marks = { cutscene.StageFirst, cutscene.StageSecond };
            Vector2[] cameras = { new Vector2(-15f, -21.5f), new Vector2(0f, -21.5f), new Vector2(15f, -21.5f) };
            string offender = null;
            foreach (Vector2 tree in View.City.TreeSpots)
            {
                foreach (Vector2 mark in marks)
                {
                    if ((tree - mark).magnitude < clearance)
                    {
                        offender = "tree at " + tree + " stands in the monster at " + mark;
                    }

                    foreach (Vector2 eye in cameras)
                    {
                        Vector2 along = mark - eye;
                        float t = Mathf.Clamp01(Vector2.Dot(tree - eye, along) / along.sqrMagnitude);
                        if (t < 0.9f && (eye + (along * t) - tree).magnitude < SightClearance)
                        {
                            offender = "tree at " + tree + " stands between the camera at " + eye + " and the monster at " + mark;
                        }
                    }
                }
            }

            Check(offender == null, "the monsters stand clear of the plaza's trees" + (offender != null ? ": " + offender : string.Empty));
        }

        void CollectionAssertNames(string[] expected, List<string> actual, string label)
        {
            Check(expected.SequenceEqual(actual), label + ": " + string.Join(" > ", actual));
        }
    }
}
#endif
