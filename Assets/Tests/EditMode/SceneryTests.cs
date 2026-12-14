using System.Linq;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Timeline;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The land around the city, the ProBuilder lookout and the opening timeline
    /// (story-025-scenery-and-cutscene.md). The asset checks read what the project builder last made.
    /// </summary>
    public sealed class SceneryTests
    {
        const string TerrainPath = "Assets/Game/Generated/Terrain/OuterTerrain.asset";

        static float AboveSea(float x, float z)
        {
            return TerrainBuilder.HeightAt(x, z) - TerrainBuilder.SeaLevel;
        }

        [Test]
        public void Land_StaysUnderTheSeaAroundTheCity()
        {
            foreach (Vector2 point in new[] { Vector2.zero, new Vector2(150f, 150f), new Vector2(-240f, 0f), new Vector2(0f, -248f), new Vector2(230f, 230f) })
            {
                Assert.Less(AboveSea(point.x, point.y), -5f, "the terrain must not show at " + point);
            }
        }

        [Test]
        public void Land_RisesIntoIslandsAndTheMainland()
        {
            Vector2 lookout = TerrainBuilder.LookoutSpot;
            Assert.Greater(AboveSea(lookout.x, lookout.y), 25f, "the lookout island has a hill");
            Assert.Greater(AboveSea(0f, 650f), 20f, "the mainland has hills");
            Assert.Less(AboveSea(620f, -620f), 0f, "open sea stays sea");
        }

        [Test]
        public void Land_IsLevelWhereTheBridgeComesAshore()
        {
            Assert.AreEqual(7.2f, TerrainBuilder.HeightAt(0f, 492f), 1.5f);
        }

        [Test]
        public void Land_FitsInsideTheTerrainsHeightRange()
        {
            float lowest = float.MaxValue;
            float highest = float.MinValue;
            for (float z = -690f; z <= 690f; z += 23f)
            {
                for (float x = -690f; x <= 690f; x += 23f)
                {
                    float height = TerrainBuilder.HeightAt(x, z);
                    lowest = Mathf.Min(lowest, height);
                    highest = Mathf.Max(highest, height);
                }
            }

            Assert.GreaterOrEqual(lowest, TerrainBuilder.BaseY);
            Assert.LessOrEqual(highest, TerrainBuilder.BaseY + TerrainBuilder.HeightRange);
        }

        static TerrainData LoadTerrain()
        {
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
            Assert.IsNotNull(data, "run the project builder first: no terrain asset at " + TerrainPath);
            return data;
        }

        [Test]
        public void TerrainAsset_IsSculptedFromTheHeightFormula()
        {
            TerrainData data = LoadTerrain();
            Assert.AreEqual(513, data.heightmapResolution);
            Assert.AreEqual(new Vector3(TerrainBuilder.Size, TerrainBuilder.HeightRange, TerrainBuilder.Size), data.size);
            foreach (Vector2 point in new[] { TerrainBuilder.LookoutSpot, new Vector2(0f, 600f), new Vector2(500f, 70f), Vector2.zero })
            {
                float u = (point.x / TerrainBuilder.Size) + 0.5f;
                float v = (point.y / TerrainBuilder.Size) + 0.5f;
                float stored = TerrainBuilder.BaseY + data.GetInterpolatedHeight(u, v);
                Assert.AreEqual(TerrainBuilder.HeightAt(point.x, point.y), stored, 1.5f, "height at " + point);
            }
        }

        [Test]
        public void TerrainAsset_IsPaintedWithFourGroundLayers()
        {
            TerrainData data = LoadTerrain();
            Assert.AreEqual(4, data.terrainLayers.Length);
            Assert.IsTrue(data.terrainLayers.All(layer => layer != null && layer.diffuseTexture != null), "every layer has a texture");

            float[,,] weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            var totals = new float[4];
            for (int j = 0; j < data.alphamapHeight; j += 4)
            {
                for (int i = 0; i < data.alphamapWidth; i += 4)
                {
                    float sum = 0f;
                    for (int layer = 0; layer < 4; layer++)
                    {
                        totals[layer] += weights[j, i, layer];
                        sum += weights[j, i, layer];
                    }

                    Assert.AreEqual(1f, sum, 0.02f, "weights add up to one");
                }
            }

            Assert.IsTrue(totals.All(total => total > 20f), "all four layers are used: " + string.Join(", ", totals));

            // Under the sea it is all sand.
            Assert.Greater(weights[data.alphamapHeight / 2, data.alphamapWidth / 2, TerrainBuilder.SandLayer], 0.95f);
        }

        [Test]
        public void TerrainAsset_HasTreesOnlyOnDryGentleGround()
        {
            TerrainData data = LoadTerrain();
            Assert.AreEqual(2, data.treePrototypes.Length);
            Assert.IsTrue(data.treePrototypes.All(prototype => prototype.prefab != null));
            Assert.Greater(data.treeInstanceCount, 300);
            Assert.IsTrue(data.treeInstances.Any(tree => tree.prototypeIndex == 0) && data.treeInstances.Any(tree => tree.prototypeIndex == 1), "both kinds of tree are used");
            foreach (TreeInstance tree in data.treeInstances)
            {
                float above = TerrainBuilder.BaseY + data.GetInterpolatedHeight(tree.position.x, tree.position.z) - TerrainBuilder.SeaLevel;
                Assert.Greater(above, 3.5f, "no tree stands in the water");
                Assert.Less(data.GetSteepness(tree.position.x, tree.position.z), 25f, "no tree stands on a cliff");
            }
        }

        [Test]
        public void TerrainAsset_HasGrassAndFlowersOnGreenGroundOnly()
        {
            TerrainData data = LoadTerrain();
            Assert.AreEqual(2, data.detailPrototypes.Length);
            Assert.IsFalse(data.detailPrototypes[0].usePrototypeMesh, "grass is drawn from a texture");
            Assert.IsTrue(data.detailPrototypes[1].usePrototypeMesh, "flowers are small meshes");
            int[,] grass = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 0);
            int[,] flowers = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 1);
            int grassCells = 0;
            int flowerCells = 0;
            for (int j = 0; j < data.detailHeight; j++)
            {
                for (int i = 0; i < data.detailWidth; i++)
                {
                    if (grass[j, i] == 0 && flowers[j, i] == 0)
                    {
                        continue;
                    }

                    grassCells += grass[j, i] > 0 ? 1 : 0;
                    flowerCells += flowers[j, i] > 0 ? 1 : 0;
                    float u = i / (float)(data.detailWidth - 1);
                    float v = j / (float)(data.detailHeight - 1);
                    float above = TerrainBuilder.BaseY + data.GetInterpolatedHeight(u, v) - TerrainBuilder.SeaLevel;
                    Assert.Greater(above, 1f, "nothing grows under water");
                }
            }

            Assert.Greater(grassCells, 2000, "grass cells");
            Assert.Greater(flowerCells, 50, "flower cells");
        }

        [Test]
        public void Lookout_IsModelledFromProBuilderShapes()
        {
            // Act
            GameObject lookout = LandmarkBuilder.Build(null);

            try
            {
                // Assert
                ProBuilderMesh[] parts = lookout.GetComponentsInChildren<ProBuilderMesh>();
                CollectionAssert.AreEquivalent(new[] { "Terrace", "Tower", "Roof", "Stairs", "Arch", "Door" }, parts.Select(part => part.name).ToArray());
                foreach (ProBuilderMesh part in parts)
                {
                    Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
                    Assert.IsNotNull(mesh, part.name + " has a mesh");
                    Assert.Greater(mesh.vertexCount, 7, part.name + " has geometry");
                    Assert.AreEqual(mesh.vertexCount, mesh.colors.Length, part.name + " is painted with vertex colours");
                }

                // The tower's top was extruded and widened into a deck: wider at the top than the shaft.
                ProBuilderMesh tower = parts.First(part => part.name == "Tower");
                float top = tower.positions.Max(position => position.y);
                float shaft = tower.positions.Where(position => position.y < 0f).Max(position => new Vector2(position.x, position.z).magnitude);
                float deck = tower.positions.Where(position => position.y > top - 0.01f).Max(position => new Vector2(position.x, position.z).magnitude);
                Assert.AreEqual(2.6f, shaft, 0.05f, "the shaft keeps its radius");
                Assert.Greater(deck, shaft * 1.6f, "the deck overhangs the shaft");
                Assert.Greater(top, LandmarkBuilder.TowerHeight * 0.5f + 1f, "the extrusions made the tower taller");
                Assert.Greater(tower.faceCount, 30, "extruding added faces");

                Bounds bounds = lookout.GetComponentsInChildren<MeshRenderer>().Select(renderer => renderer.bounds).Aggregate((a, b) =>
                {
                    a.Encapsulate(b);
                    return a;
                });
                Assert.Greater(bounds.size.y, LandmarkBuilder.TerraceHeight + LandmarkBuilder.TowerHeight + 2f, "terrace, tower and roof stack up");
                Assert.AreEqual(0f, bounds.min.y, 0.05f, "the lookout stands on its base");
            }
            finally
            {
                Object.DestroyImmediate(lookout);
            }
        }

        [Test]
        public void OpeningTimeline_HasBlendedShotsCameraMovesRoarsAndSignals()
        {
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(CutsceneBuilder.TimelinePath);
            Assert.IsNotNull(timeline, "run the project builder first: no timeline at " + CutsceneBuilder.TimelinePath);
            Assert.AreEqual(CutsceneBuilder.Length, timeline.duration, 0.01);

            CinemachineTrack cameras = timeline.GetOutputTracks().OfType<CinemachineTrack>().Single();
            TimelineClip[] shots = cameras.GetClips().OrderBy(clip => clip.start).ToArray();
            Assert.AreEqual(CutsceneBuilder.ShotCount, shots.Length);
            Assert.IsTrue(shots.All(shot => shot.asset is CinemachineShot));
            for (int i = 1; i < shots.Length; i++)
            {
                Assert.Less(shots[i].start, shots[i - 1].end, "shot " + i + " overlaps the one before, which makes a blend");
            }

            AnimationTrack[] animated = timeline.GetOutputTracks().OfType<AnimationTrack>().ToArray();
            Assert.AreEqual(CutsceneBuilder.ShotCount + 2, animated.Length, "one move per camera and one roar per monster");
            Assert.IsTrue(animated.All(track => track.GetClips().Count() == 1 && track.GetClips().First().animationClip != null));

            SignalTrack signals = timeline.GetOutputTracks().OfType<SignalTrack>().Single();
            SignalEmitter[] emitters = signals.GetMarkers().OfType<SignalEmitter>().ToArray();
            Assert.AreEqual(CutsceneBuilder.SignalCount, emitters.Length);
            Assert.IsTrue(emitters.All(emitter => emitter.asset != null && emitter.time < CutsceneBuilder.Length));
            Assert.AreEqual(3, emitters.Select(emitter => emitter.asset).Distinct().Count(), "three different signals are used");
        }

        /// <summary>How long the film's last shot runs, in seconds.</summary>
        const float DuelSeconds = 5.2f;

        /// <summary>The step of time a camera's speed is read over, in seconds, and the speed that counts as at rest, in metres a second.</summary>
        const float SpeedStep = 0.01f;
        const float AtRest = 0.05f;

        /// <summary>How far the loop's camera may get from where it rests, in metres: it drifts a little, and only a little.</summary>
        const float DriftLeast = 0.3f;
        const float DriftMost = 2f;

        /// <summary>The fastest the loop's camera may go anywhere in its round, in metres a second.</summary>
        const float DriftSpeedMost = 1f;

        /// <summary>How long before the loop comes round the monsters are breathing again, their roar done, in seconds.</summary>
        const double BreathBeforeRound = 1.0;

        const string RoarTrack = "Roar_";

        [Test]
        public void LoopTimeline_AsItStands_KeepsTheLastShotLiveAndRoarsEveryRound()
        {
            TimelineAsset loop = AssetDatabase.LoadAssetAtPath<TimelineAsset>(CutsceneBuilder.LoopTimelinePath);
            Assert.IsNotNull(loop, "run the project builder first: no timeline at " + CutsceneBuilder.LoopTimelinePath);
            Assert.AreEqual(CutsceneBuilder.LoopLength, loop.duration, 0.01);

            TimelineClip shot = loop.GetOutputTracks().OfType<CinemachineTrack>().Single().GetClips().Single();
            Assert.IsTrue(shot.asset is CinemachineShot);
            Assert.AreEqual(0d, shot.start, 0.001, "the last shot's camera is live from the loop's start");
            Assert.AreEqual(CutsceneBuilder.LoopLength, shot.end, 0.001, "to its end");

            AnimationTrack[] animated = loop.GetOutputTracks().OfType<AnimationTrack>().ToArray();
            Assert.AreEqual(3, animated.Length, "the camera's drift and one roar per monster");
            Assert.IsTrue(animated.All(track => track.GetClips().Count() == 1 && track.GetClips().First().animationClip != null));
            AnimationTrack[] roars = animated.Where(track => track.name.StartsWith(RoarTrack, System.StringComparison.Ordinal)).ToArray();
            Assert.AreEqual(2, roars.Length);
            foreach (AnimationTrack roar in roars)
            {
                TimelineClip clip = roar.GetClips().First();
                Assert.Greater(clip.start, BreathBeforeRound, "the monsters breathe before they roar");
                Assert.Less(clip.end, CutsceneBuilder.LoopLength - BreathBeforeRound, "and are breathing again when the loop comes round");
            }

            SignalEmitter[] emitters = loop.GetOutputTracks().OfType<SignalTrack>().Single().GetMarkers().OfType<SignalEmitter>().ToArray();
            Assert.AreEqual(CutsceneBuilder.LoopSignalCount, emitters.Length);
            Assert.IsTrue(emitters.All(emitter => emitter.asset != null && !emitter.emitOnce && emitter.time < CutsceneBuilder.LoopLength), "the stomps come every round, not once");
        }

        [Test]
        public void LoopCamera_WhereTheLoopComesRound_RestsWhereTheFilmStops()
        {
            Vector3 filmEnd = CutsceneBuilder.DuelCamera(1f);
            Assert.Less((CutsceneBuilder.LoopCamera(0f) - filmEnd).magnitude, 0.001f, "the loop starts where the film stops");
            Assert.Less((CutsceneBuilder.LoopCamera(1f) - filmEnd).magnitude, 0.001f, "and ends there");

            float filmSpeed = (filmEnd - CutsceneBuilder.DuelCamera(1f - (SpeedStep / DuelSeconds))).magnitude / SpeedStep;
            Assert.Less(filmSpeed, AtRest, "the film's camera has come to rest at its end");

            float loopSeconds = (float)CutsceneBuilder.LoopLength;
            float step = SpeedStep / loopSeconds;
            float startSpeed = (CutsceneBuilder.LoopCamera(step) - CutsceneBuilder.LoopCamera(0f)).magnitude / SpeedStep;
            float endSpeed = (CutsceneBuilder.LoopCamera(1f) - CutsceneBuilder.LoopCamera(1f - step)).magnitude / SpeedStep;
            Assert.Less(startSpeed, AtRest, "the loop's camera starts from rest");
            Assert.Less(endSpeed, AtRest, "and is at rest again where it comes round");

            float farthest = 0f;
            float fastest = 0f;
            for (float phase = 0f; phase < 1f; phase += step)
            {
                farthest = Mathf.Max(farthest, (CutsceneBuilder.LoopCamera(phase) - filmEnd).magnitude);
                fastest = Mathf.Max(fastest, (CutsceneBuilder.LoopCamera(phase + step) - CutsceneBuilder.LoopCamera(phase)).magnitude / SpeedStep);
            }

            Assert.That(farthest, Is.InRange(DriftLeast, DriftMost), "the camera drifts a little, and only a little");
            Assert.Less(fastest, DriftSpeedMost, "and slowly all the way round");
        }

        [Test]
        public void DuelClips_AsBuilt_MeetAtRest()
        {
            AnimationClip film = AssetDatabase.LoadAssetAtPath<AnimationClip>(CutsceneBuilder.DuelMovePath);
            AnimationClip sway = AssetDatabase.LoadAssetAtPath<AnimationClip>(CutsceneBuilder.DuelSwayPath);
            Assert.IsNotNull(film, "run the project builder first: no clip at " + CutsceneBuilder.DuelMovePath);
            Assert.IsNotNull(sway, "run the project builder first: no clip at " + CutsceneBuilder.DuelSwayPath);

            EditorCurveBinding[] moved = AnimationUtility.GetCurveBindings(film);
            Assert.AreEqual(3, moved.Length, "the film's clip moves the camera along three axes");
            foreach (EditorCurveBinding binding in moved)
            {
                AnimationCurve filmCurve = AnimationUtility.GetEditorCurve(film, binding);
                AnimationCurve swayCurve = AnimationUtility.GetEditorCurve(sway, binding);
                Assert.IsNotNull(swayCurve, "the loop's clip moves the same thing: " + binding.path + " " + binding.propertyName);
                Keyframe filmLast = filmCurve[filmCurve.length - 1];
                Keyframe swayFirst = swayCurve[0];
                Keyframe swayLast = swayCurve[swayCurve.length - 1];
                Assert.AreEqual(filmLast.value, swayFirst.value, 0.001f, binding.propertyName + ": the loop starts where the film stops");
                Assert.AreEqual(swayFirst.value, swayLast.value, 0.001f, binding.propertyName + ": and ends where it starts");
                Assert.AreEqual(0f, filmLast.inTangent, 0.001f, binding.propertyName + ": the film's clip arrives at rest");
                Assert.AreEqual(0f, swayFirst.outTangent, 0.001f, binding.propertyName + ": the loop's clip leaves from rest");
                Assert.AreEqual(0f, swayLast.inTangent, 0.001f, binding.propertyName + ": and comes back to rest");
            }
        }
    }
}
