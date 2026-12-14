using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Sculpts the land around the city as a Unity Terrain: the mainland the bridge leads to and the
    /// islands in the bay. Heights come from a formula, so the same land is produced every time; the
    /// ground is then painted by height and steepness, and planted with trees, grass and flowers where
    /// the ground allows. Everything is saved as assets under Generated/Terrain.
    /// </summary>
    public static class TerrainBuilder
    {
        public const float Size = 1400f;
        public const float HeightRange = 170f;
        public const float BaseY = -12f;
        public const float SeaLevel = -1.4f;
        public const int SandLayer = 0;
        public const int GrassLayer = 1;
        public const int RockLayer = 2;
        public const int MeadowLayer = 3;

        const string Dir = "Assets/Game/Generated/Terrain";
        const int HeightResolution = 513;
        const int AlphaResolution = 512;
        const int DetailResolution = 512;
        const float SeaFloor = -10f;
        const float CityClear = 250f;
        const float CityBlend = 70f;
        const float TreeSpacing = 9f;
        const float MaxTreeSteepness = 24f;
        const float MaxGrassSteepness = 30f;
        const int MaxTrees = 1500;

        struct Island
        {
            public Vector2 Center;
            public float Radius;
            public float Peak;
        }

        static readonly Island[] Islands =
        {
            new Island { Center = new Vector2(-430f, -390f), Radius = 150f, Peak = 58f },
            new Island { Center = new Vector2(500f, 70f), Radius = 115f, Peak = 36f },
            new Island { Center = new Vector2(340f, -440f), Radius = 70f, Peak = 22f }
        };

        /// <summary>The top of the highest island, where the lookout stands.</summary>
        public static Vector2 LookoutSpot => Islands[0].Center;

        /// <summary>Height of the land above the world origin at a ground point, in metres.</summary>
        public static float HeightAt(float x, float z)
        {
            float land = Mainland(x, z);
            foreach (Island island in Islands)
            {
                land = Mathf.Max(land, IslandHeight(in island, x, z));
            }

            // The city stands on its own slab; the terrain stays under the sea around it.
            float fromCity = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float keep = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((fromCity - CityClear) / CityBlend));
            return Mathf.Lerp(SeaFloor, land, keep);
        }

        static float Mainland(float x, float z)
        {
            float shore = 468f + (26f * (Noise(x * 0.004f, 3.1f) - 0.5f) * 2f);
            float inland = z - shore;
            float height;
            if (inland < 0f)
            {
                height = Mathf.Lerp(SeaLevel - 0.6f, SeaFloor, Mathf.Clamp01(-inland / 45f));
            }
            else
            {
                float beach = 2.6f * Mathf.Clamp01(inland / 28f);
                float hills = 118f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((inland - 22f) / 190f)) * (0.5f + (0.5f * Fbm(x * 0.006f, z * 0.006f)));
                height = SeaLevel + 0.4f + beach + hills;
            }

            // A level shelf where the bridge comes ashore.
            float shelf = Mathf.Exp(-((x * x) / (46f * 46f))) * Mathf.Exp(-(((z - 492f) * (z - 492f)) / (30f * 30f)));
            return Mathf.Lerp(height, 7.2f, Mathf.Clamp01(shelf * 1.6f));
        }

        static float IslandHeight(in Island island, float x, float z)
        {
            float distance = (new Vector2(x, z) - island.Center).magnitude / island.Radius;
            distance *= 0.85f + (0.3f * Noise((x * 0.01f) + island.Peak, z * 0.01f));
            if (distance >= 1f)
            {
                return Mathf.Lerp(SeaLevel - 0.6f, SeaFloor, Mathf.Clamp01((distance - 1f) * 3f));
            }

            float dome = (1f - (distance * distance)) * (1f - (distance * distance));
            float rough = 0.62f + (0.38f * Fbm(x * 0.012f, z * 0.012f));
            return SeaLevel + 0.4f + (2.2f * Mathf.Clamp01((1f - distance) * 6f)) + (island.Peak * dome * rough);
        }

        static float Noise(float x, float y)
        {
            return Mathf.PerlinNoise(x + 1000.5f, y + 1000.5f);
        }

        static float Fbm(float x, float y)
        {
            return (Noise(x, y) * 0.55f) + (Noise(x * 2.1f, y * 2.1f) * 0.3f) + (Noise(x * 4.3f, y * 4.3f) * 0.15f);
        }

        /// <summary>Creates or refreshes the terrain data and everything it uses.</summary>
        public static TerrainData BuildData(Material treeMaterial)
        {
            if (!AssetDatabase.IsValidFolder(Dir))
            {
                AssetDatabase.CreateFolder("Assets/Game/Generated", "Terrain");
            }

            string path = Dir + "/OuterTerrain.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, path);
            }

            data.heightmapResolution = HeightResolution;
            data.size = new Vector3(Size, HeightRange, Size);
            Sculpt(data);
            Paint(data);
            Plant(data, treeMaterial);
            EditorUtility.SetDirty(data);
            return data;
        }

        /// <summary>Puts the terrain in the open scene.</summary>
        public static Terrain AddToScene(TerrainData data)
        {
            var terrainObject = new GameObject("OuterTerrain") { layer = 2 };
            terrainObject.transform.position = new Vector3(-Size * 0.5f, BaseY, -Size * 0.5f);
            Terrain terrain = terrainObject.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.materialTemplate = TerrainMaterial();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 8f;
            terrain.basemapDistance = 900f;
            terrain.treeDistance = 2000f;
            terrain.treeBillboardDistance = 2000f;
            terrain.treeCrossFadeLength = 0f;
            terrain.detailObjectDistance = 160f;
            terrain.detailObjectDensity = 1f;
            terrain.shadowCastingMode = ShadowCastingMode.Off;
            terrain.allowAutoConnect = false;

            // In play the trees are drawn as merged patches, not one by one by the terrain.
            terrainObject.AddComponent<SkylineSquabble.Presentation.TerrainTrees>();
            return terrain;
        }

        static Material TerrainMaterial()
        {
            string path = Dir + "/OuterTerrain.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            return material;
        }

        // ---- heights

        static void Sculpt(TerrainData data)
        {
            int resolution = data.heightmapResolution;
            var heights = new float[resolution, resolution];
            for (int j = 0; j < resolution; j++)
            {
                float z = ((j / (float)(resolution - 1)) - 0.5f) * Size;
                for (int i = 0; i < resolution; i++)
                {
                    float x = ((i / (float)(resolution - 1)) - 0.5f) * Size;
                    heights[j, i] = Mathf.Clamp01((HeightAt(x, z) - BaseY) / HeightRange);
                }
            }

            data.SetHeights(0, 0, heights);
        }

        // ---- ground textures

        static void Paint(TerrainData data)
        {
            data.terrainLayers = new[]
            {
                Layer("Sand", new Color32(0xF2, 0xDD, 0xA8, 0xFF), 0.05f, 14f),
                Layer("Grass", new Color32(0x8C, 0xCB, 0x6A, 0xFF), 0.09f, 12f),
                Layer("Rock", new Color32(0x9A, 0x96, 0xA6, 0xFF), 0.12f, 18f),
                Layer("Meadow", new Color32(0xB6, 0xDD, 0x7A, 0xFF), 0.07f, 12f)
            };
            data.alphamapResolution = AlphaResolution;
            int resolution = data.alphamapResolution;
            var weights = new float[resolution, resolution, 4];
            for (int j = 0; j < resolution; j++)
            {
                float v = j / (float)(resolution - 1);
                for (int i = 0; i < resolution; i++)
                {
                    float u = i / (float)(resolution - 1);
                    GroundWeights(data, u, v, out float sand, out float grass, out float rock, out float meadow);
                    weights[j, i, SandLayer] = sand;
                    weights[j, i, GrassLayer] = grass;
                    weights[j, i, RockLayer] = rock;
                    weights[j, i, MeadowLayer] = meadow;
                }
            }

            data.SetAlphamaps(0, 0, weights);
        }

        /// <summary>Which ground shows at a point: sand by the water, rock where it is steep, grass and meadow elsewhere.</summary>
        static void GroundWeights(TerrainData data, float u, float v, out float sand, out float grass, out float rock, out float meadow)
        {
            float above = BaseY + (data.GetInterpolatedHeight(u, v)) - SeaLevel;
            float steepness = data.GetSteepness(u, v);
            sand = Mathf.Clamp01(1f - ((above - 1.2f) / 3.2f));
            rock = (1f - sand) * Mathf.Clamp01((steepness - 27f) / 12f);
            float green = Mathf.Max(0f, 1f - sand - rock);
            // Meadow comes in patches: none below 0.45 of the noise, all above 0.65.
            float flowery = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.65f, Noise(u * 37f, v * 37f)));
            meadow = green * flowery;
            grass = green - meadow;
        }

        static TerrainLayer Layer(string name, Color32 color, float variation, float tile)
        {
            string texturePath = Dir + "/Ground" + name + ".asset";
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null)
            {
                texture = new Texture2D(128, 128, TextureFormat.RGB24, true) { name = "Ground" + name, wrapMode = TextureWrapMode.Repeat };
                AssetDatabase.CreateAsset(texture, texturePath);
            }

            var random = new System.Random(name.Length * 977);
            var pixels = new Color32[128 * 128];
            for (int i = 0; i < pixels.Length; i++)
            {
                // Soft speckle: a flat colour reads as plastic, a little noise reads as ground.
                float shade = 1f + (((float)random.NextDouble() - 0.5f) * 2f * variation);
                pixels[i] = new Color32(
                    (byte)Mathf.Clamp(color.r * shade, 0f, 255f),
                    (byte)Mathf.Clamp(color.g * shade, 0f, 255f),
                    (byte)Mathf.Clamp(color.b * shade, 0f, 255f),
                    255);
            }

            texture.SetPixels32(pixels);
            texture.Apply(true);
            EditorUtility.SetDirty(texture);

            string layerPath = Dir + "/Layer" + name + ".terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, layerPath);
            }

            layer.diffuseTexture = texture;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = 0f;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        // ---- trees, grass and flowers

        static void Plant(TerrainData data, Material treeMaterial)
        {
            data.treePrototypes = new[]
            {
                new TreePrototype { prefab = TreePrefab("TerrainTree_Pine", ArtFactory.BuildPineTree(), treeMaterial) },
                new TreePrototype { prefab = TreePrefab("TerrainTree_Round", ArtFactory.BuildRoundTree(), treeMaterial) }
            };

            var random = new System.Random(20261112);
            var trees = new List<TreeInstance>(MaxTrees);
            for (float z = -Size * 0.5f; z < Size * 0.5f && trees.Count < MaxTrees; z += TreeSpacing)
            {
                for (float x = -Size * 0.5f; x < Size * 0.5f && trees.Count < MaxTrees; x += TreeSpacing)
                {
                    float px = x + ((float)random.NextDouble() * TreeSpacing);
                    float pz = z + ((float)random.NextDouble() * TreeSpacing);
                    float pick = (float)random.NextDouble();
                    float size = 0.8f + ((float)random.NextDouble() * 0.7f);
                    float turn = (float)random.NextDouble() * Mathf.PI * 2f;
                    float u = (px / Size) + 0.5f;
                    float v = (pz / Size) + 0.5f;
                    if (u <= 0f || u >= 1f || v <= 0f || v >= 1f || !CanGrowTree(data, u, v, px, pz))
                    {
                        continue;
                    }

                    // Pines take the high ground, round trees the low.
                    float above = BaseY + data.GetInterpolatedHeight(u, v) - SeaLevel;
                    trees.Add(new TreeInstance
                    {
                        position = new Vector3(u, 0f, v),
                        prototypeIndex = pick < Mathf.Clamp01(above / 45f) ? 0 : 1,
                        widthScale = size,
                        heightScale = size * (0.9f + ((float)random.NextDouble() * 0.3f)),
                        rotation = turn,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }

            data.SetTreeInstances(trees.ToArray(), true);

            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = GrassTexture(),
                    usePrototypeMesh = false,
                    renderMode = DetailRenderMode.GrassBillboard,
                    minWidth = 1.1f,
                    maxWidth = 1.9f,
                    minHeight = 0.8f,
                    maxHeight = 1.5f,
                    healthyColor = new Color(0.5f, 0.8f, 0.38f),
                    dryColor = new Color(0.64f, 0.84f, 0.42f),
                    noiseSpread = 0.3f
                },
                new DetailPrototype
                {
                    prototype = FlowerPrefab(treeMaterial),
                    usePrototypeMesh = true,
                    renderMode = DetailRenderMode.VertexLit,
                    useInstancing = true,
                    minWidth = 0.9f,
                    maxWidth = 1.5f,
                    minHeight = 0.9f,
                    maxHeight = 1.5f,
                    healthyColor = Color.white,
                    dryColor = Color.white,
                    noiseSpread = 0.4f
                }
            };
            data.SetDetailResolution(DetailResolution, 16);
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            var grass = new int[DetailResolution, DetailResolution];
            var flowers = new int[DetailResolution, DetailResolution];
            float[,,] ground = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            for (int j = 0; j < DetailResolution; j++)
            {
                float v = j / (float)(DetailResolution - 1);
                int aj = Mathf.Min(data.alphamapHeight - 1, Mathf.RoundToInt(v * (data.alphamapHeight - 1)));
                for (int i = 0; i < DetailResolution; i++)
                {
                    float u = i / (float)(DetailResolution - 1);
                    int ai = Mathf.Min(data.alphamapWidth - 1, Mathf.RoundToInt(u * (data.alphamapWidth - 1)));
                    float green = ground[aj, ai, GrassLayer] + ground[aj, ai, MeadowLayer];
                    if (green < 0.6f || data.GetSteepness(u, v) > MaxGrassSteepness)
                    {
                        continue;
                    }

                    grass[j, i] = ground[aj, ai, GrassLayer] > 0.5f ? 2 : 1;
                    flowers[j, i] = ground[aj, ai, MeadowLayer] > 0.7f && ((i * 7) + (j * 13)) % 5 == 0 ? 1 : 0;
                }
            }

            data.SetDetailLayer(0, 0, 0, grass);
            data.SetDetailLayer(0, 0, 1, flowers);
            data.wavingGrassAmount = 0.35f;
            data.wavingGrassSpeed = 0.5f;
            data.wavingGrassStrength = 0.5f;
            data.wavingGrassTint = new Color(0.75f, 0.85f, 0.55f);
        }

        /// <summary>Trees grow on dry, gentle ground, in clumps.</summary>
        static bool CanGrowTree(TerrainData data, float u, float v, float x, float z)
        {
            float above = BaseY + data.GetInterpolatedHeight(u, v) - SeaLevel;
            if (above < 4f || data.GetSteepness(u, v) > MaxTreeSteepness)
            {
                return false;
            }

            // Keep the lookout's hilltop and the bridge's landing clear.
            if ((new Vector2(x, z) - LookoutSpot).magnitude < 22f || (Mathf.Abs(x) < 40f && z < 540f))
            {
                return false;
            }

            return Fbm(x * 0.011f, z * 0.011f) > 0.47f;
        }

        static GameObject TreePrefab(string name, Mesh mesh, Material material)
        {
            string meshPath = Dir + "/" + name + "Mesh.asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(mesh, meshPath);
                saved = mesh;
            }
            else
            {
                EditorUtility.CopySerialized(mesh, saved);
            }

            var tree = new GameObject(name);
            tree.AddComponent<MeshFilter>().sharedMesh = saved;
            MeshRenderer renderer = tree.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            string path = Dir + "/" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(tree, path);
            Object.DestroyImmediate(tree);
            return prefab;
        }

        static GameObject FlowerPrefab(Material material)
        {
            return TreePrefab("TerrainFlower", ArtFactory.BuildFlowerClump(), material);
        }

        /// <summary>A few blades of grass on a clear background.</summary>
        static Texture2D GrassTexture()
        {
            const int size = 128;
            string path = Dir + "/GrassBlades.asset";
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "GrassBlades", wrapMode = TextureWrapMode.Clamp };
                AssetDatabase.CreateAsset(texture, path);
            }

            if (texture.width != size || texture.height != size)
            {
                texture.Reinitialize(size, size, TextureFormat.RGBA32, true);
            }

            var pixels = new Color32[size * size];
            float[] roots = { 14f, 36f, 60f, 84f, 108f };
            float[] leans = { -10f, 8f, -4f, 12f, -8f };
            float[] tops = { 100f, 122f, 88f, 116f, 94f };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte alpha = 0;
                    for (int blade = 0; blade < roots.Length; blade++)
                    {
                        float t = y / tops[blade];
                        float centre = roots[blade] + (leans[blade] * t * t);
                        float half = Mathf.Lerp(7.5f, 0.8f, t);
                        if (t <= 1f && Mathf.Abs(x - centre) <= half)
                        {
                            alpha = 255;
                        }
                    }

                    byte light = (byte)Mathf.Lerp(170f, 255f, y / (float)size);
                    pixels[(y * size) + x] = new Color32(light, light, light, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true);
            EditorUtility.SetDirty(texture);
            return texture;
        }
    }
}
