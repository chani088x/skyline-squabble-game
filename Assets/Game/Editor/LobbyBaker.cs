using System;
using System.Collections.Generic;
using System.IO;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Bakes the lobby (story 053): the city copied into a scene of its own round the street between the
    /// two blocks of the small park, looking along it toward downtown (the user's call, 2026-11-29: the
    /// third candidate place turned 90 degrees so the city's buildings stand behind). On the ground cleared
    /// there stands the street as drafted in Blender, all but exactly (<c>tools/blender/lobby_street.py</c>:
    /// its ground, trees, lamps, dressing and nearby houses in LobbyStreet.fbx, the four shops each in its
    /// own FBX), the monster's podium spot in the middle. Only the look is kept: no traffic, no colliders,
    /// no scripts but the sign markers. The scene sits where the home stage stands
    /// (<see cref="HomeStage.Origin"/>), high above the real city.
    ///
    /// "Rebuild Project Content" does not touch the scene: what is changed in it by hand stays until it
    /// is baked again.
    /// </summary>
    public static class LobbyBaker
    {
        /// <summary>The baked scene.</summary>
        public const string ScenePath = "Assets/Game/Scenes/" + LobbySign.SceneName + ".unity";

        // The city is in its map's scene (story 118), not in the menu's.
        const string MainScenePath = ProjectBuilder.CityMapScenePath;
        const string Folder = "Assets/Game/Lobby";
        const string MeshesDir = Folder + "/Meshes";
        const string MaterialsDir = Folder + "/Materials";
        const string ShopsJson = PodiumModel.Folder + "/LobbyShops.json";

        /// <summary>
        /// The signs' pictures in Korean and in English, drawn by tools/blender/lobby_sign_pictures.py, mapped
        /// by each sign's UV 0 (the user's call: "간판은 uv로 그려라", not from the sticker kit).
        /// </summary>
        const string SignsPictureKorean = PodiumModel.Folder + "/LobbySigns.ko.png";
        const string SignsPictureEnglish = PodiumModel.Folder + "/LobbySigns.en.png";

        /// <summary>
        /// How high the street's ground and the shops stand over the copied city's: over its road (0.03)
        /// and road paint (0.07), which run on under the street's lawn.
        /// </summary>
        const float StreetHeight = 0.11f;

        /// <summary>The street drafted round the shops (tools/blender/lobby_street.py --fbx), the monster at its origin.</summary>
        const string StreetModel = PodiumModel.Folder + "/LobbyStreet.fbx";

        /// <summary>Where the monster stands in the city (x, z): on the road between the small park's two blocks.</summary>
        public static readonly Vector2 Spot = new Vector2(-120f, -60f);

        /// <summary>
        /// How the copied city is turned round the spot, in degrees about the vertical: the street's far end,
        /// the way the home camera looks, is the city's +x, toward downtown.
        /// </summary>
        public const float CityTurn = -90f;

        /// <summary>
        /// The ground the copied city leaves empty for the drafted street, in metres from the spot: along
        /// the street from behind the camera to the next crossing, across it to the edges of the blocks on
        /// either side (lobby_street.py's EXPORT_ALONG and EXPORT_ACROSS).
        /// </summary>
        const float AlongNear = -44f;
        const float AlongFar = 64f;
        const float Across = 45f;

        /// <summary>The ground (x, z, in the city) the lobby's copy leaves empty: six blocks and the roads between them.</summary>
        public static readonly Rect ClearArea = Rect.MinMaxRect(Spot.x + AlongNear, Spot.y - Across, Spot.x + AlongFar, Spot.y + Across);

        // Story 060, the lobby at night. The colours are lobby_street.py's: its lamps' heads (BULB); the
        // shop's and the dress-up's display and round windows (GLASS_SHOP, GLASS), and the battle pass
        // tower's and the hall's arched doors and starred windows.
        const string BulbCode = "FFE9A8";
        static readonly string[] WindowCodes = { "CFE6F7", "5D86B8", "8AA8FF", "6E86E0" };


        /// <summary>
        /// The neon the signs' lettering would shine in at night: none. The user, 2026-11-30, after seeing it in
        /// pink: "간판에 흰색 부분이 빛나게 해줘. 글자는 안빛나도됨".
        /// </summary>
        static readonly Color SignNeon = Color.black;

        /// <summary>
        /// How brightly the white of the signs' boards is lit from behind at full night: past white (with the
        /// night's shade taken off it is about 1.5 times its day colour), so the bloom gives it a glow; the
        /// navy lettering stays dark on it.
        /// </summary>
        const float SignBacklight = 1.3f;

        /// <summary>The bulbs round a sign: how far apart at most, how big, how far out of its face and round its edge.</summary>
        const float BulbSpacing = 0.6f;
        const float BulbRadius = 0.11f;
        const float BulbOut = 0.08f;
        const float BulbMargin = 0.14f;
        const int BulbGroupCount = 3;

        /// <summary>A bulb's own colour, lit or not (lobby_street.py's BULB), and what the bright group adds at full night.</summary>
        static readonly Color BulbFace = new Color32(0xFF, 0xE9, 0xA8, 0xFF);
        static readonly Color BulbGlow = new Color(1f, 0.8f, 0.42f) * 2.2f;

        /// <summary>The pools of light on the street: under a lamp (across), and before a sign, in its white board's light (wider than it by the margin, this deep, this far out).</summary>
        const float LampPoolSize = 10f;
        const float SignPoolMargin = 2f;
        const float SignPoolDepth = 7f;
        const float SignPoolOut = 3.4f;
        const int PoolCells = 10;
        const float PoolLift = 0.05f;
        const float PoolStrength = 0.55f;
        static readonly Color LampPoolColour = new Color32(0xFF, 0xD9, 0xA0, 0xFF);
        static readonly Color SignPoolColour = new Color(1f, 0.96f, 0.88f, 0.6f);

        [Serializable]
        sealed class ShopsFile
        {
            public ShopInfo[] shops = new ShopInfo[0];
        }

        [Serializable]
        sealed class ShopInfo
        {
            public string name = string.Empty;
            public float scale = 1f;
            public float width;
            public float depth;
            public float top;
            public SignInfo sign = new SignInfo();
            public NumberInfo[] numbers = new NumberInfo[0];
            public float[] root = new float[2];
            public float[] front = new float[2];
        }

        [Serializable]
        sealed class SignInfo
        {
            public float width;
            public float height;
            public float centre_z;
            public float face;
            public float text_x;
            public float text_room;
            public float text_size;
        }

        [Serializable]
        sealed class NumberInfo
        {
            public string text = string.Empty;
            public float x;
            public float z;
            public float face;
            public float size;
        }

        /// <summary>Bakes the lobby scene from the city in the main scene and the exported shops. Also run in batch mode.</summary>
        [MenuItem("Skyline Squabble/Bake Lobby Scene")]
        public static void Bake()
        {
            ShopsFile shops = JsonUtility.FromJson<ShopsFile>(File.ReadAllText(ShopsJson));
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            CityRuntime source = Object.FindFirstObjectByType<CityRuntime>();
            if (source == null)
            {
                throw new InvalidOperationException("No city in " + MainScenePath + ". Rebuild the project content first.");
            }

            Scene lobby = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(lobby);
            ResetFolder(MeshesDir);
            ResetFolder(MaterialsDir);

            // Built at the world's origin, as the city is (some of it is placed by world position), then moved.
            var root = new GameObject(LobbySign.RootName);
            var cityObject = new GameObject("City");
            cityObject.transform.SetParent(root.transform, false);
            CityRuntime copy = cityObject.AddComponent<CityRuntime>();
            copy.Config = source.Config;
            copy.Toon = source.Toon;
            copy.ToonFlat = source.ToonFlat;
            copy.SmallPrefabs = source.SmallPrefabs;
            copy.MediumPrefabs = source.MediumPrefabs;
            copy.LargePrefabs = source.LargePrefabs;
            copy.BuildingTints = source.BuildingTints;
            copy.Towers = source.Towers;
            copy.CarModel = source.CarModel;
            copy.ContainerModel = source.ContainerModel;
            copy.FountainModel = source.FountainModel;
            copy.LookOnly = true;
            copy.ClearArea = ClearArea;

            // The team's dressing prefab (story 061), copied as the main scene has it: the build merges it and
            // switches off what it merged or what stands on the cleared ground, which then goes.
            if (source.Dressing != null)
            {
                GameObject dressing = Object.Instantiate(source.Dressing.gameObject, cityObject.transform);
                dressing.name = source.Dressing.name;
                copy.Dressing = dressing.transform;
            }

            copy.Build();
            Object.DestroyImmediate(copy);
            DropSwitchedOff(cityObject);
            StripToLook(cityObject);

            // The city turned and moved so that the spot is the lobby's origin and the street runs away
            // from the camera (+z here, before the whole lobby is turned half round below).
            Quaternion turn = Quaternion.Euler(0f, CityTurn, 0f);
            cityObject.transform.localRotation = turn;
            cityObject.transform.localPosition = -(turn * new Vector3(Spot.x, 0f, Spot.y));

            GameObject street = PlaceStreet(root.transform, source.Toon);
            List<Vector3> lampHeads = LightLampHeads(street);
            Material signs = SignMaterial(source.Toon);
            foreach (ShopInfo shop in shops.shops)
            {
                PlaceShop(root.transform, shop, source.Toon, signs);
            }

            // The night (story 060): the bulbs round the signs, the pools of light on the street, and what
            // lights them as the night comes on.
            var night = root.AddComponent<LobbyNight>();
            night.LampHeads = lampHeads.ToArray();
            night.BulbGroups = PlaceBulbs(root.transform, source.Toon);
            night.BulbColour = BulbGlow;
            PlacePools(root.transform, street, lampHeads);

            // The home stage lays the picture of the language in use on the signs.
            if (signs != null)
            {
                var pictures = root.AddComponent<LobbySignPictures>();
                pictures.Signs = signs;
                pictures.Korean = AssetDatabase.LoadAssetAtPath<Texture2D>(SignsPictureKorean);
                pictures.English = AssetDatabase.LoadAssetAtPath<Texture2D>(SignsPictureEnglish);
            }

            SaveGeneratedAssets(root);
            // The home camera stands on the monster's +Z side looking toward -Z (HomeStage.CameraPose); the
            // draft has the camera on the -Z side, so the lobby is turned half round about the plaza.
            root.transform.SetPositionAndRotation(HomeStage.Origin, Quaternion.Euler(0f, 180f, 0f));
            EditorSceneManager.SaveScene(lobby, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LobbyBaker] Baked " + ScenePath + ": " + Count<MeshRenderer>(root) + " renderers, " + shops.shops.Length + " shops.");
        }

        static int Count<T>(GameObject root) where T : Component
        {
            return root.GetComponentsInChildren<T>(true).Length;
        }

        /// <summary>Takes away everything but the look: scripts, colliders, bodies, and the objects left empty.</summary>
        static void StripToLook(GameObject city)
        {
            foreach (MonoBehaviour behaviour in city.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.DestroyImmediate(behaviour);
            }

            foreach (Rigidbody body in city.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.DestroyImmediate(body);
            }

            foreach (Collider collider in city.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }

            // Over again until none is left: a group whose parts all went is empty in its turn.
            var empty = new List<GameObject>();
            do
            {
                empty.Clear();
                foreach (Transform part in city.GetComponentsInChildren<Transform>(true))
                {
                    if (part.gameObject != city && part.childCount == 0 && part.GetComponents<Component>().Length == 1)
                    {
                        empty.Add(part.gameObject);
                    }
                }

                foreach (GameObject part in empty)
                {
                    Object.DestroyImmediate(part);
                }
            }
            while (empty.Count > 0);
        }

        /// <summary>Takes away the dressing pieces the city's build merged or hid: their renderers are switched off.</summary>
        static void DropSwitchedOff(GameObject city)
        {
            foreach (MeshRenderer renderer in city.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled)
                {
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    Object.DestroyImmediate(renderer);
                    if (filter != null)
                    {
                        Object.DestroyImmediate(filter);
                    }
                }
            }
        }

        /// <summary>
        /// The street as drafted: its lawn, paving and plaza, its trees, lamps, flower beds, benches, balloon
        /// cart, toy car and bunting, and the houses near it, in one mesh drawn like the shops.
        /// </summary>
        static GameObject PlaceStreet(Transform root, Material toon)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(StreetModel);
            MeshFilter filter = model != null ? model.GetComponentInChildren<MeshFilter>(true) : null;
            if (filter == null || filter.sharedMesh == null)
            {
                throw new InvalidOperationException("No street model at " + StreetModel + ". Export it with tools/blender/lobby_street.py --fbx.");
            }

            Mesh mesh = MonsterModels.Prepare(filter.sharedMesh, "LobbyStreet");

            // Drafted with the street running away from the camera; most of it lies ahead of the monster.
            GameObject street = AddPart(root, "Street", mesh, toon, new Vector3(0f, StreetHeight, 0f));
            if (mesh.bounds.center.z < 0f)
            {
                street.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            return street;
        }

        static GameObject AddPart(Transform parent, string name, Mesh mesh, Material material, Vector3 position)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            return part;
        }

        /// <summary>
        /// A shop where the Blender draft put it, turned so its front faces the way it did there, with a
        /// marker for its sign's lettering (and the battle pass tower's levels).
        /// </summary>
        /// <summary>
        /// The toon material with the signs' picture laid over the vertex colours (story 053: "간판은 uv로
        /// 그려라"), lettered in Korean as baked. Null when the pictures have not been drawn yet.
        /// </summary>
        static Material SignMaterial(Material toon)
        {
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(SignsPictureKorean);
            if (picture == null)
            {
                return null;
            }

            var material = new Material(toon) { name = "LobbySigns" };
            material.SetTexture("_BaseMap", picture);
            material.SetFloat("_UseBaseMap", 1f);
            material.EnableKeyword("_BASE_MAP_ON");

            // At night the lettering shines in neon and the board is lit from behind (story 060).
            material.SetColor("_SignNeon", SignNeon);
            material.SetFloat("_SignBacklight", SignBacklight);
            return material;
        }

        static Color32 Code(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color colour);
            return colour;
        }

        static bool Near(Color32 a, Color32 b)
        {
            return Mathf.Abs(a.r - b.r) <= 3 && Mathf.Abs(a.g - b.g) <= 3 && Mathf.Abs(a.b - b.b) <= 3;
        }

        /// <summary>
        /// Marks the vertices of <paramref name="codes"/>' colours self-lit (alpha 0: the toon shader makes them
        /// glow as strongly as the night is), and adds their places to <paramref name="found"/> if it is given.
        /// Returns how many were marked.
        /// </summary>
        static int MarkSelfLit(Mesh mesh, string[] codes, List<Vector3> found)
        {
            Color32[] colours = mesh.colors32;
            Vector3[] vertices = mesh.vertices;
            var wanted = new Color32[codes.Length];
            for (int i = 0; i < codes.Length; i++)
            {
                wanted[i] = Code(codes[i]);
            }

            int marked = 0;
            for (int v = 0; v < colours.Length; v++)
            {
                foreach (Color32 colour in wanted)
                {
                    if (Near(colours[v], colour))
                    {
                        colours[v].a = 0;
                        marked++;
                        found?.Add(vertices[v]);
                        break;
                    }
                }
            }

            mesh.colors32 = colours;
            return marked;
        }

        /// <summary>
        /// Lights the street lamps' heads at night (story 060) and returns where each head is, in the lobby
        /// root's space: the middles of the clumps of the heads' vertices.
        /// </summary>
        static List<Vector3> LightLampHeads(GameObject street)
        {
            Mesh mesh = street.GetComponent<MeshFilter>().sharedMesh;
            var vertices = new List<Vector3>();
            int marked = MarkSelfLit(mesh, new[] { BulbCode }, vertices);
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] = (street.transform.localRotation * vertices[i]) + street.transform.localPosition;
            }

            List<Vector3> heads = LobbyNight.Clumps(vertices, 1.2f);
            if (heads.Count == 0)
            {
                throw new InvalidOperationException("No lamp heads (colour " + BulbCode + ") in " + StreetModel + ": the lobby's lamps would not light.");
            }

            Debug.Log("[LobbyBaker] " + heads.Count + " lamp heads (" + marked + " vertices) lit at night.");
            return heads;
        }

        /// <summary>
        /// The bulbs round each shop's sign (story 060), dealt round in turn into <see cref="BulbGroupCount"/>
        /// groups, one mesh each, so the lobby can light the groups one after another.
        /// </summary>
        static Renderer[] PlaceBulbs(Transform root, Material toon)
        {
            var groups = new MeshBuilder[BulbGroupCount];
            for (int g = 0; g < groups.Length; g++)
            {
                groups[g] = new MeshBuilder();
            }

            int count = 0;
            foreach (LobbySign sign in root.GetComponentsInChildren<LobbySign>(true))
            {
                if (sign.Shop == LobbyShop.None)
                {
                    continue;
                }

                // The board as drawn: its marker's size has a quarter metre round it, to press.
                Vector2 board = sign.BoardSize - (Vector2.one * 0.5f);
                List<Vector2> places = LobbyNight.BulbPlaces(board.x + (BulbMargin * 2f), board.y + (BulbMargin * 2f), BulbSpacing);
                for (int k = 0; k < places.Count; k++)
                {
                    // The marker faces into the sign: out of its face is -z.
                    Vector3 local = new Vector3(sign.BoardOffset + places[k].x, places[k].y, -BulbOut);
                    Vector3 at = root.InverseTransformPoint(sign.transform.TransformPoint(local));
                    groups[k % groups.Length].AddSphere(at, Vector3.one * BulbRadius, BulbFace, 8, 6);
                    count++;
                }
            }

            var material = new Material(toon) { name = "LobbyBulbs" };
            material.SetFloat("_OutlineWidth", 0.8f);
            var renderers = new Renderer[groups.Length];
            for (int g = 0; g < groups.Length; g++)
            {
                GameObject part = AddPart(root, "SignBulbs_" + g, groups[g].ToMesh("SignBulbs_" + g), material, Vector3.zero);
                MeshRenderer renderer = part.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderers[g] = renderer;
            }

            Debug.Log("[LobbyBaker] " + count + " bulbs round the signs, in " + groups.Length + " groups.");
            return renderers;
        }

        /// <summary>
        /// The pools of light on the street at night (story 060): a round one under each lamp, and one in the
        /// white of the signs' boards before each shop's sign. Each is a grid laid on the street's own ground (found by casting
        /// down onto the street from a little above it), so it follows the kerbs, and is drawn in GroundGlow.
        /// </summary>
        static void PlacePools(Transform root, GameObject street, List<Vector3> lampHeads)
        {
            var collider = street.AddComponent<MeshCollider>();
            collider.sharedMesh = street.GetComponent<MeshFilter>().sharedMesh;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colours = new List<Color>();
            var triangles = new List<int>();
            foreach (Vector3 head in lampHeads)
            {
                AddPool(collider, new Vector3(head.x, StreetHeight, head.z), Vector3.right, Vector3.forward, LampPoolSize, LampPoolSize, LampPoolColour, vertices, uvs, colours, triangles);
            }

            int signs = 0;
            foreach (LobbySign sign in root.GetComponentsInChildren<LobbySign>(true))
            {
                if (sign.Shop == LobbyShop.None)
                {
                    continue;
                }

                Vector3 board = root.InverseTransformPoint(sign.BoardCentre);
                Vector3 outward = root.InverseTransformDirection(-sign.transform.forward);
                outward.y = 0f;
                outward.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
                Vector3 middle = new Vector3(board.x, StreetHeight, board.z) + (outward * SignPoolOut);
                AddPool(collider, middle, side, outward, sign.BoardSize.x + SignPoolMargin, SignPoolDepth, SignPoolColour, vertices, uvs, colours, triangles);
                signs++;
            }

            Object.DestroyImmediate(collider);
            var mesh = new Mesh { name = "NightPools" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            var material = new Material(Shader.Find("SkylineSquabble/GroundGlow")) { name = "LobbyGroundGlow" };
            material.SetFloat("_Strength", PoolStrength);
            GameObject part = AddPart(root, "NightPools", mesh, material, Vector3.zero);
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Debug.Log("[LobbyBaker] " + lampHeads.Count + " lamp pools and " + signs + " sign pools on the street.");
        }

        /// <summary>One pool: a grid <paramref name="width"/> along <paramref name="across"/> by <paramref name="depth"/> along <paramref name="along"/>, each point set on the street's ground.</summary>
        static void AddPool(MeshCollider ground, Vector3 middle, Vector3 across, Vector3 along, float width, float depth, Color colour, List<Vector3> vertices, List<Vector2> uvs, List<Color> colours, List<int> triangles)
        {
            int first = vertices.Count;
            for (int row = 0; row <= PoolCells; row++)
            {
                for (int column = 0; column <= PoolCells; column++)
                {
                    float u = column / (float)PoolCells;
                    float v = row / (float)PoolCells;
                    Vector3 point = middle + (across * ((u - 0.5f) * width)) + (along * ((v - 0.5f) * depth));

                    // Down from a little above the street onto it: kerbs and paving, not trees or lamps.
                    var ray = new Ray(new Vector3(point.x, StreetHeight + 0.6f, point.z), Vector3.down);
                    float height = ground.Raycast(ray, out RaycastHit hit, 2f) ? hit.point.y : StreetHeight;
                    vertices.Add(new Vector3(point.x, height + PoolLift, point.z));
                    uvs.Add(new Vector2(u, v));
                    colours.Add(colour);
                }
            }

            int stride = PoolCells + 1;
            for (int row = 0; row < PoolCells; row++)
            {
                for (int column = 0; column < PoolCells; column++)
                {
                    int a = first + (row * stride) + column;
                    triangles.Add(a);
                    triangles.Add(a + stride);
                    triangles.Add(a + 1);
                    triangles.Add(a + 1);
                    triangles.Add(a + stride);
                    triangles.Add(a + stride + 1);
                }
            }
        }

        /// <summary>The part of a shop's mesh that is its sign: the one whose UV 0 is spread over the picture.</summary>
        static int SignPart(Mesh mesh)
        {
            var uv = new List<Vector2>();
            mesh.GetUVs(0, uv);
            int best = -1;
            float widest = 0f;
            for (int part = 0; part < mesh.subMeshCount && uv.Count > 0; part++)
            {
                var low = new Vector2(float.MaxValue, float.MaxValue);
                var high = new Vector2(float.MinValue, float.MinValue);
                foreach (int index in mesh.GetTriangles(part))
                {
                    low = Vector2.Min(low, uv[index]);
                    high = Vector2.Max(high, uv[index]);
                }

                float spread = (high - low).sqrMagnitude;
                if (spread > widest)
                {
                    widest = spread;
                    best = part;
                }
            }

            return best;
        }

        static void PlaceShop(Transform root, ShopInfo shop, Material toon, Material signs)
        {
            string path = PodiumModel.Folder + "/Lobby" + shop.name + ".fbx";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            MeshFilter filter = model != null ? model.GetComponentInChildren<MeshFilter>(true) : null;
            if (filter == null || filter.sharedMesh == null)
            {
                throw new InvalidOperationException("No shop model at " + path + ". Export it with tools/blender/lobby_street.py --fbx.");
            }

            Mesh mesh = MonsterModels.Prepare(filter.sharedMesh, "Lobby" + shop.name, null, true);

            // Its windows are lit at night (story 060).
            int windows = MarkSelfLit(mesh, WindowCodes, null);
            Debug.Log("[LobbyBaker] " + shop.name + ": " + windows + " window vertices lit at night.");

            // The model's front is the side its body does not lie on: the origin is the middle of the front.
            bool frontIsMinusZ = mesh.bounds.center.z > 0f;
            var front = new Vector3(shop.front[0], 0f, shop.front[1]);
            GameObject building = AddPart(root, "Shop_" + shop.name, mesh, toon, new Vector3(shop.root[0], StreetHeight, shop.root[1]));

            // The sign is a part of its own, drawn from the signs' picture by its UV 0.
            if (mesh.subMeshCount > 1)
            {
                int signPart = SignPart(mesh);
                if (signs == null || signPart < 0)
                {
                    throw new InvalidOperationException("Lobby" + shop.name + " has a sign part but there is no picture at " + SignsPictureKorean + ". Draw it with tools/blender/lobby_sign_pictures.py.");
                }

                var materials = new Material[mesh.subMeshCount];
                for (int part = 0; part < materials.Length; part++)
                {
                    materials[part] = part == signPart ? signs : toon;
                }

                building.GetComponent<MeshRenderer>().sharedMaterials = materials;
            }
            building.transform.localRotation = Quaternion.LookRotation(frontIsMinusZ ? -front : front, Vector3.up);

            // In the model's frame: the right of someone facing its front, and out from the front toward them.
            Vector3 right = frontIsMinusZ ? Vector3.right : Vector3.left;
            Vector3 outward = frontIsMinusZ ? Vector3.back : Vector3.forward;

            // The draft scales a shop's whole object (the hall by 1.3) and writes its sign's measures scaled,
            // but the model is exported at its own size: the measures are taken back to the model's (story 060:
            // the hall's bulbs and pressed board stood 1.3 times too big and 2 m too high).
            float k = 1f / Mathf.Max(0.01f, shop.scale);
            SignInfo sign = shop.sign;
            AddSign(building.transform, "Sign_" + shop.name, LobbySign.FromName(shop.name), string.Empty,
                ((right * sign.text_x) + (Vector3.up * sign.centre_z) + (outward * sign.face)) * k + (outward * 0.03f), outward, sign.text_size * k, sign.text_room * k,
                -sign.text_x * k, new Vector2((sign.width * k) + 0.5f, (sign.height * k) + 0.5f));
            foreach (NumberInfo number in shop.numbers)
            {
                AddSign(building.transform, "Level_" + number.text, LobbyShop.None, number.text,
                    ((right * number.x) + (Vector3.up * number.z) + (outward * number.face)) * k + (outward * 0.03f), outward, number.size * k, number.size * 3f * k,
                    0f, new Vector2(number.size * 2.4f * k, number.size * 1.4f * k));
            }
        }

        static void AddSign(Transform building, string name, LobbyShop shop, string words, Vector3 position, Vector3 outward, float size, float room, float boardOffset, Vector2 boardSize)
        {
            var marker = new GameObject(name);
            marker.transform.SetParent(building, false);
            marker.transform.localPosition = position;
            marker.transform.localRotation = Quaternion.LookRotation(-outward, Vector3.up);
            LobbySign sign = marker.AddComponent<LobbySign>();
            sign.Shop = shop;
            sign.Fixed = words;
            sign.Size = size;
            sign.Room = room;
            sign.BoardOffset = boardOffset;
            sign.BoardSize = boardSize;
        }

        /// <summary>Saves the meshes and materials the bake made in memory, so the scene can keep them.</summary>
        static void SaveGeneratedAssets(GameObject root)
        {
            int next = 0;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh != null && !AssetDatabase.Contains(mesh))
                {
                    AssetDatabase.CreateAsset(mesh, MeshesDir + "/" + Safe(filter.gameObject.name) + "_" + next++ + ".asset");
                }
            }

            next = 0;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null && !AssetDatabase.Contains(material))
                    {
                        AssetDatabase.CreateAsset(material, MaterialsDir + "/" + Safe(material.name) + "_" + next++ + ".mat");
                    }
                }
            }
        }

        static string Safe(string name)
        {
            foreach (char bad in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(bad, '_');
            }

            return name.Replace(' ', '_');
        }

        static void ResetFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.DeleteAsset(path);
            }

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(parent).Replace('\\', '/'), Path.GetFileName(parent));
            }

            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
