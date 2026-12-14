using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The home screen's stage (story 050): a wide flat lawn high above the city, a round plaza where
    /// the podium stands, a street behind it and rows of buildings behind that. The podium and the
    /// monster are not built here: the preview films them alone (<see cref="PreviewCamera.Cutout"/>)
    /// and the home screen lays that picture over the middle of this view. So that the two stand on
    /// this ground, the main camera takes the place the preview camera takes to the monster and opens
    /// its lens just so much wider (<see cref="CameraPose"/>). Shadow-only stand-ins for the podium and
    /// the monster put their shadows on the plaza. Built the first time the home screen asks for it.
    ///
    /// Story 053: when the player carries the baked lobby (the city copied round the small park's street,
    /// the street as drafted in Blender on the ground cleared there, its four shops; see <c>LobbyBaker</c>),
    /// that scene is loaded instead and stands here; only the
    /// shadow stand-ins are still built in code. The shops' signs are drawn from a picture mapped by their
    /// UV (<see cref="LobbySignPictures"/>), the one of the language in use.
    /// </summary>
    public sealed class HomeStage : MonoBehaviour
    {
        /// <summary>Where the podium's foot stands: high above the city, so nothing of it shows past the lawn.</summary>
        public static readonly Vector3 Origin = new Vector3(0f, 400f, 0f);

        const int Seed = 5021;
        const float GroundHalf = 1200f;
        const float GroundTile = 100f;
        const float PlazaRadius = 18f;
        const float PlazaRim = 1.4f;
        const float RoadZ = -32f;
        const float RoadWidth = 11f;
        const float WalkWidth = 4f;
        const float RoadLength = 900f;

        /// <summary>Where the fronts of the first row of buildings stand: a strip of lawn back from the street.</summary>
        const float RowFront = RoadZ - (RoadWidth * 0.5f) - WalkWidth - 9f;

        /// <summary>How far the podium model's foot is below its top, for a monster of scale one, when the model is not at hand (tools/blender/podium.py).</summary>
        const float PodiumDepthFallback = 1.4f;

        // The monster's stand-in for its shadow, for a monster of scale one: an egg on the podium's top.
        static readonly Vector3 MonsterShadowRadii = new Vector3(1.7f, 2f, 1.5f);
        const float MonsterShadowHeight = 2f;

        void OnLobbyLoaded()
        {
            if (this == null)
            {
                return;
            }

            foreach (GameObject root in SceneManager.GetSceneByName(LobbySign.SceneName).GetRootGameObjects())
            {
                if (root.name == LobbySign.RootName)
                {
                    _lobby = root;
                }
            }

            if (_lobby == null)
            {
                return;
            }

            // The signs' material is copied, so the picture can be swapped for the language without touching the asset.
            _pictures = _lobby.GetComponent<LobbySignPictures>();
            if (_pictures != null && _pictures.Signs != null)
            {
                _signMaterial = new Material(_pictures.Signs) { name = _pictures.Signs.name + " (shown)" };
                foreach (MeshRenderer part in _lobby.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] materials = part.sharedMaterials;
                    bool drawn = false;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] == _pictures.Signs)
                        {
                            materials[i] = _signMaterial;
                            drawn = true;
                        }
                    }

                    if (drawn)
                    {
                        part.sharedMaterials = materials;
                        SignsDrawn++;
                    }
                }
            }

            // A shop's sign has its name in its picture; what is still lettered here is the battle pass
            // tower's levels (and every sign of a lobby baked before the pictures).
            foreach (LobbySign sign in _lobby.GetComponentsInChildren<LobbySign>(true))
            {
                _markers.Add(sign);
                if (sign.Shop == LobbyShop.None || _signMaterial == null)
                {
                    _lettering.Add(new KeyValuePair<LobbySign, Text>(sign, CreateLettering(sign)));
                }
            }

            // What lights up at night (story 060), baked with the lobby.
            _night = _lobby.GetComponent<LobbyNight>();

            _lobby.SetActive(gameObject.activeSelf);
            Letter();
        }

        /// <summary>The words on a sign: a world-space canvas on its marker, in the game's lettering, the sign's navy.</summary>
        static Text CreateLettering(LobbySign sign)
        {
            var canvasObject = new GameObject("Lettering", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(sign.transform, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var area = (RectTransform)canvasObject.transform;
            area.sizeDelta = new Vector2(sign.Room, sign.Size * 1.5f) * LetteringPixelsPerMetre;
            area.localScale = Vector3.one / LetteringPixelsPerMetre;

            var wordsObject = new GameObject("Words", typeof(RectTransform), typeof(Text));
            wordsObject.transform.SetParent(area, false);
            var box = (RectTransform)wordsObject.transform;
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = Vector2.zero;
            box.offsetMax = Vector2.zero;
            Text words = wordsObject.GetComponent<Text>();
            words.font = UiFont.Get();
            int size = Mathf.Clamp(Mathf.RoundToInt(sign.Size * LetteringPixelsPerMetre), 8, 300);
            words.fontSize = size;
            words.resizeTextForBestFit = true;
            words.resizeTextMinSize = Mathf.Max(8, size / 3);
            words.resizeTextMaxSize = size;
            words.alignment = TextAnchor.MiddleCenter;
            words.color = LetteringInk;
            words.supportRichText = false;
            words.raycastTarget = false;
            return words;
        }

        /// <summary>Letters every sign in the language in use (it may have changed since the last time).</summary>
        void Letter()
        {
            if (_signMaterial != null)
            {
                Texture2D picture = _pictures.PictureFor(SkylineSquabble.App.Strings.Language);
                if (_signMaterial.GetTexture(BaseMapId) != picture)
                {
                    _signMaterial.SetTexture(BaseMapId, picture);
                }
            }

            foreach (KeyValuePair<LobbySign, Text> pair in _lettering)
            {
                string words = pair.Key.Words;
                if (pair.Value.text != words)
                {
                    pair.Value.text = words;
                }
            }
        }

        static readonly Color PlazaRing = CityRuntime.Hex("E4DCEF");
        static readonly Color Hill = CityRuntime.Hex("9DB8D0");

        /// <summary>
        /// A city to copy the look of, for the stage made from code where no lobby scene is in the build. The menu's
        /// scene has none (story 118): there the stage is the lobby scene, or nothing but the shadows.
        /// </summary>
        public CityRuntime City;

        /// <summary>The flat toon material the shadow stand-ins are drawn with.</summary>
        public Material ToonFlat;
        public PreviewCamera Preview;
        public float MonsterScale = 2f;

        bool _built;
        System.Random _random;
        Material[] _tints;

        const string LobbyScenePath = "Assets/Game/Scenes/" + LobbySign.SceneName + ".unity";
        const float LetteringPixelsPerMetre = 100f;
        static readonly Color LetteringInk = CityRuntime.Hex("2B2A4C");
        GameObject _lobby;
        readonly List<KeyValuePair<LobbySign, Text>> _lettering = new List<KeyValuePair<LobbySign, Text>>();
        readonly List<LobbySign> _markers = new List<LobbySign>();
        LobbySignPictures _pictures;
        Material _signMaterial;
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

        /// <summary>How many of the lobby's buildings have their sign drawn from the signs' picture. For tests.</summary>
        public int SignsDrawn { get; private set; }

        LobbyNight _night;

        /// <summary>What lights the lobby up at night, once it has loaded (story 060); null before, or for a lobby baked without it.</summary>
        public LobbyNight Night => _night;

        /// <summary>The lobby's street lamps in the world, for the environment's real lights; null before the lobby has loaded.</summary>
        public IReadOnlyList<Vector3> LobbyLamps => _night != null ? _night.LampPositions : null;

        /// <summary>The signs' pictures the lobby was baked with, once it has loaded. For tests.</summary>
        public LobbySignPictures Pictures => _pictures;

        /// <summary>The picture the signs show now. For tests.</summary>
        public Texture SignPicture => _signMaterial != null ? _signMaterial.GetTexture(BaseMapId) : null;

        /// <summary>
        /// How much further back the camera stands in the lobby than the preview stands to the monster
        /// (story 053): the draft's 35 m against 26. The monster's picture is laid that much smaller, so the
        /// lens stays the same and the shops round the square come into view.
        /// </summary>
        public const float LobbyCameraBack = 35f / 26f;

        /// <summary>The lens of the camera turned to a shop.</summary>
        public const float ShopViewFieldOfView = 50f;

        /// <summary>True when the player carries the baked lobby scene (story 053).</summary>
        public static bool LobbyBaked => SceneUtility.GetBuildIndexByScenePath(LobbyScenePath) >= 0;

        /// <summary>The lobby scene's root, once it has loaded; null while the old stage is in use.</summary>
        public GameObject Lobby => _lobby;

        /// <summary>How far the podium's foot is below the monster's feet, for a monster of scale one: the podium model's height.</summary>
        public float PodiumDepth
        {
            get
            {
                Mesh podium = PodiumMesh;
                return podium != null && podium.bounds.min.y < -0.01f ? -podium.bounds.min.y : PodiumDepthFallback;
            }
        }

        Mesh PodiumMesh
        {
            get
            {
                MeshFilter filter = Preview != null && Preview.Podium != null ? Preview.Podium.GetComponent<MeshFilter>() : null;
                return filter != null ? filter.sharedMesh : null;
            }
        }

        /// <summary>
        /// The lens the main camera needs so that a picture taken with a lens of
        /// <paramref name="pictureFieldOfView"/> degrees, laid over the middle of the screen at
        /// <paramref name="pictureShare"/> of its height, covers the angle it was taken with.
        /// </summary>
        public static float FieldOfViewFor(float pictureFieldOfView, float pictureShare)
        {
            float half = Mathf.Tan(pictureFieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Clamp(pictureShare, 0.05f, 1f);
            return 2f * Mathf.Atan(half) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Where the main camera stands for the stage, how it turns and how wide it sees: the preview
        /// camera's place in front of a monster of <paramref name="scale"/> standing on the podium
        /// whose foot is at <see cref="Origin"/>, facing +Z, with the lens of <see cref="FieldOfViewFor"/>.
        /// </summary>
        public static void CameraPose(float scale, float podiumDepth, float pictureFieldOfView, float pictureShare, out Vector3 position, out Quaternion rotation, out float fieldOfView, float back = 1f)
        {
            Vector3 feet = Origin + (Vector3.up * (podiumDepth * scale));
            Vector3 focus = feet + (Vector3.up * (PreviewCamera.CutoutFocusPerScale * scale));
            position = focus + (((Vector3.forward * PreviewCamera.CutoutDistancePerScale) + (Vector3.up * PreviewCamera.CutoutRisePerScale)) * (scale * back));
            rotation = Quaternion.LookRotation(focus - position);

            // From further back the monster looks smaller by the same share as its picture is laid smaller.
            fieldOfView = FieldOfViewFor(pictureFieldOfView, pictureShare * back);
        }

        /// <summary>The sign of a shop in the lobby, once the lobby has loaded.</summary>
        public LobbySign SignOf(LobbyShop shop)
        {
            foreach (LobbySign sign in _markers)
            {
                if (sign != null && sign.Shop == shop)
                {
                    return sign;
                }
            }

            return null;
        }

        /// <summary>
        /// Where the camera stands to look at a shop (story 053): across the square from it, a little
        /// toward the home camera's side, looking at its sign. A shop past the monster is seen from above
        /// the monster's head, so the monster does not fill the view. False before the lobby has loaded.
        /// </summary>
        public bool ShopView(LobbyShop shop, float scale, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            LobbySign sign = SignOf(shop);
            if (sign == null)
            {
                return false;
            }

            Vector3 board = sign.BoardCentre;
            float side = board.x > Origin.x ? 1f : -1f;
            bool past = board.z < Origin.z;
            position = past
                ? new Vector3(Origin.x - (side * 8f), Origin.y + (6.6f * scale), board.z + 4f)
                : new Vector3(Origin.x - (side * 9f), board.y + 0.5f, board.z + 6f);
            rotation = Quaternion.LookRotation((board + (Vector3.down * 1.6f)) - position);
            return true;
        }

        /// <summary>Builds the stage (and starts loading the lobby) before it is first shown, so it is ready then.</summary>
        public void Prepare()
        {
            if (!_built)
            {
                Build();
                gameObject.SetActive(false);
            }
        }

        /// <summary>Builds the stage the first time it is shown, and shows or hides it.</summary>
        public void Show(bool show)
        {
            if (show && !_built)
            {
                Build();
            }

            if (gameObject.activeSelf != show)
            {
                gameObject.SetActive(show);
            }

            if (_lobby != null)
            {
                if (_lobby.activeSelf != show)
                {
                    _lobby.SetActive(show);
                }

                if (show)
                {
                    Letter();
                }
            }
        }

        void Build()
        {
            _built = true;
            transform.SetPositionAndRotation(Origin, Quaternion.identity);
            if (ToonFlat == null && City != null)
            {
                ToonFlat = City.ToonFlat;
            }

            if (LobbyBaked)
            {
                BuildShadowStandIns();
                SceneManager.LoadSceneAsync(LobbySign.SceneName, LoadSceneMode.Additive).completed += _ => OnLobbyLoaded();
                return;
            }

            if (City == null)
            {
                Debug.LogWarning("[HomeStage] No lobby scene is in the build and there is no city to copy a stage from: the menu has no backdrop. Rebuild the project content.");
                BuildShadowStandIns();
                return;
            }

            _random = new System.Random(Seed);
            _tints = new Material[City.BuildingTints.Length];
            for (int i = 0; i < _tints.Length; i++)
            {
                _tints[i] = CityRuntime.TintedCopy(City.Toon, City.BuildingTints[i]);
            }

            var flat = new MeshBuilder();
            var dressing = new MeshBuilder();
            var towers = new MeshBuilder();
            BuildGround();
            BuildPlaza(flat);
            BuildStreet(flat, dressing);
            BuildRows(towers);
            BuildTrees(dressing);
            BuildHills();
            AddPart("StageFlat", flat, City.ToonFlat, ShadowCastingMode.On);
            AddPart("StageDressing", dressing, City.Toon, ShadowCastingMode.On);
            AddPart("StageTowers", towers, City.Toon, ShadowCastingMode.On);
            BuildShadowStandIns();
        }

        /// <summary>The lawn, in tiles: the toon shader works its fog out at the corners, and one huge square would fog wrongly.</summary>
        void BuildGround()
        {
            var ground = new MeshBuilder();
            for (float x = -GroundHalf + (GroundTile * 0.5f); x < GroundHalf; x += GroundTile)
            {
                for (float z = -GroundHalf + (GroundTile * 0.5f); z < GroundHalf; z += GroundTile)
                {
                    ground.AddFlat(new Vector3(x, 0f, z), GroundTile, GroundTile, CityRuntime.Grass);
                }
            }

            AddPart("StageGround", ground, City.ToonFlat, ShadowCastingMode.Off);
        }

        /// <summary>The round plaza the podium stands in the middle of, a path from it to the street.</summary>
        void BuildPlaza(MeshBuilder flat)
        {
            flat.AddCylinder(Vector3.zero, PlazaRadius + PlazaRim, 0.06f, CityRuntime.Sidewalk, 64);
            flat.AddCylinder(Vector3.zero, PlazaRadius, 0.12f, CityRuntime.PlazaTile, 64);
            flat.Transform = Matrix4x4.Translate(new Vector3(0f, 0.15f, 0f));
            flat.AddRing(PlazaRadius * 0.52f, (PlazaRadius * 0.52f) + 1.1f, PlazaRing, 64);
            flat.Transform = Matrix4x4.identity;

            float walkFrom = -PlazaRadius;
            float walkTo = RoadZ + (RoadWidth * 0.5f);
            flat.AddFlat(new Vector3(0f, 0.1f, (walkFrom + walkTo) * 0.5f), 6f, walkFrom - walkTo, CityRuntime.Sidewalk);
        }

        /// <summary>A street across behind the plaza: pavements, the road, its lane marks and a crossing, lamps on the near side.</summary>
        void BuildStreet(MeshBuilder flat, MeshBuilder dressing)
        {
            flat.AddFlat(new Vector3(0f, 0.03f, RoadZ), RoadLength, RoadWidth, CityRuntime.Road);
            float near = RoadZ + (RoadWidth * 0.5f) + (WalkWidth * 0.5f);
            float far = RoadZ - (RoadWidth * 0.5f) - (WalkWidth * 0.5f);
            flat.AddFlat(new Vector3(0f, 0.14f, near), RoadLength, WalkWidth, CityRuntime.Sidewalk);
            flat.AddFlat(new Vector3(0f, 0.14f, far), RoadLength, WalkWidth, CityRuntime.Sidewalk);

            for (float x = -RoadLength * 0.5f; x <= RoadLength * 0.5f; x += 8f)
            {
                if (Mathf.Abs(x) > 6f)
                {
                    flat.AddFlat(new Vector3(x, 0.07f, RoadZ), 3.6f, 0.3f, CityRuntime.Paint);
                }
            }

            for (int stripe = -3; stripe <= 3; stripe++)
            {
                flat.AddFlat(new Vector3(stripe * 1.3f, 0.07f, RoadZ), 0.7f, RoadWidth - 2f, CityRuntime.Paint);
            }

            for (float x = 14f; x <= 120f; x += 20f)
            {
                AddLamp(dressing, new Vector2(x, near - 1f));
                AddLamp(dressing, new Vector2(-x, near - 1f));
            }
        }

        /// <summary>
        /// Three rows of buildings behind the street: the city's own buildings in front, taller ones
        /// behind them, and towers at the back for a skyline.
        /// </summary>
        void BuildRows(MeshBuilder towers)
        {
            // The camera stands low, so anything tall soon reaches the top of the screen: the rows are
            // spaced out, the low ones in front, so there is sky between the roofs.
            var root = new GameObject("StageBuildings").transform;
            root.SetParent(transform, false);
            FillRow(root, towers, RowFront, 120f, 3f, 8f, new[] { 0.4f, 0.45f, 0.15f, 0f }, 0f, 0f);
            FillRow(root, towers, RowFront - 32f, 160f, 6f, 14f, new[] { 0f, 0.3f, 0.45f, 0.25f }, 22f, 32f);
            FillRow(root, towers, RowFront - 75f, 220f, 10f, 24f, new[] { 0f, 0f, 0.2f, 0.8f }, 28f, 44f);
        }

        /// <summary>
        /// One row of buildings whose fronts stand along <paramref name="front"/>, from one end to the
        /// other. <paramref name="odds"/> are the chances of a small, medium and large building of the
        /// city's and of a tower between <paramref name="towerLow"/> and <paramref name="towerHigh"/> high.
        /// </summary>
        void FillRow(Transform root, MeshBuilder towers, float front, float halfLength, float gapLow, float gapHigh, float[] odds, float towerLow, float towerHigh)
        {
            float x = -halfLength;
            while (x < halfLength)
            {
                float roll = Range(0f, 1f);
                int kind = 0;
                while (kind < odds.Length - 1 && roll > odds[kind])
                {
                    roll -= odds[kind];
                    kind++;
                }

                float half = kind < 3 ? City.Config.SpecOf((BuildingSize)kind).FootprintHalfSize : Range(5.5f, 9f);
                x += half;
                float z = front - half - Range(0f, 2.5f);
                if (kind < 3)
                {
                    PlaceBuilding((BuildingSize)kind, root, new Vector3(x, 0f, z));
                }
                else
                {
                    AddTower(towers, new Vector2(x, z), new Vector2(half, half * Range(0.75f, 1f)), Range(towerLow, towerHigh));
                }

                x += half + Range(gapLow, gapHigh);
            }
        }

        /// <summary>A building of the city's, turned and tinted at random, with nothing left in it that takes part in a game.</summary>
        void PlaceBuilding(BuildingSize size, Transform root, Vector3 local)
        {
            BuildingView[] prefabs = size == BuildingSize.Small ? City.SmallPrefabs : size == BuildingSize.Medium ? City.MediumPrefabs : City.LargePrefabs;
            BuildingView view = Instantiate(prefabs[_random.Next(prefabs.Length)], root);
            view.name = "StageBuilding_" + size;
            view.Place(Origin + local, Quaternion.Euler(0f, _random.Next(4) * 90f, 0f), _tints[_random.Next(_tints.Length)]);
            if (view.Hitbox != null)
            {
                Destroy(view.Hitbox);
            }

            Destroy(view);
        }

        /// <summary>A tower in tiers with a grid of windows, as the city's tallest are drawn.</summary>
        void AddTower(MeshBuilder builder, Vector2 center, Vector2 half, float height)
        {
            Color wall = CityRuntime.TowerColors[_random.Next(CityRuntime.TowerColors.Length)];
            int tiers = 1 + _random.Next(3);
            float bottom = 0f;
            float remaining = height;
            for (int tier = 0; tier < tiers; tier++)
            {
                float tall = tier == tiers - 1 ? remaining : remaining * 0.62f;
                builder.AddBox(new Vector3(center.x, bottom + (tall * 0.5f), center.y), new Vector3(half.x * 2f, tall, half.y * 2f), wall);
                AddWindows(builder, center, half, bottom + 2.2f, bottom + tall - 1f);
                bottom += tall;
                remaining -= tall;
                half *= 0.72f;
            }

            builder.AddBox(new Vector3(center.x, bottom + 0.3f, center.y), new Vector3(half.x * 2.6f, 0.6f, half.y * 2.6f), CityRuntime.Concrete);
            builder.AddCylinder(new Vector3(center.x, bottom + 0.6f, center.y), 0.22f, 6f, CityRuntime.LampPost);
            builder.AddSphere(new Vector3(center.x, bottom + 6.7f, center.y), Vector3.one * 0.55f, CityRuntime.Hex("FF6F91"), 8, 6);
        }

        /// <summary>Windows on the front and the sides of a tower; its back faces away from the camera.</summary>
        void AddWindows(MeshBuilder builder, Vector2 center, Vector2 half, float from, float to)
        {
            for (float y = from; y < to; y += 2.8f)
            {
                for (float x = -half.x + 1.4f; x <= half.x - 1.2f; x += 2.5f)
                {
                    builder.AddPanel(new Vector3(center.x + x, y, center.y + half.y + 0.04f), Vector3.forward, Vector3.up, 1.6f, 1.8f, Glass());
                }

                for (float z = -half.y + 1.4f; z <= half.y - 1.2f; z += 2.5f)
                {
                    builder.AddPanel(new Vector3(center.x + half.x + 0.04f, y, center.y + z), Vector3.right, Vector3.up, 1.6f, 1.8f, Glass());
                    builder.AddPanel(new Vector3(center.x - half.x - 0.04f, y, center.y + z), Vector3.left, Vector3.up, 1.6f, 1.8f, Glass());
                }
            }
        }

        Color Glass()
        {
            return _random.NextDouble() < 0.34 ? CityRuntime.GlassLit : CityRuntime.GlassDark;
        }

        /// <summary>Trees on the lawn either side of the plaza, and a few along the street.</summary>
        void BuildTrees(MeshBuilder dressing)
        {
            for (int k = 0; k < 18; k++)
            {
                float side = k % 2 == 0 ? 1f : -1f;
                AddTree(dressing, new Vector2(side * Range(PlazaRadius + 5f, PlazaRadius + 26f), Range(-17f, 10f)), Range(1.1f, 1.8f));
            }

            float near = RoadZ + (RoadWidth * 0.5f) + (WalkWidth * 0.5f);
            for (float x = 24f; x <= 140f; x += 20f)
            {
                AddTree(dressing, new Vector2(x, near + 0.5f), Range(1f, 1.4f));
                AddTree(dressing, new Vector2(-x, near + 0.5f), Range(1f, 1.4f));
            }

            // On the lawn between the street and the first row.
            float lawn = (RowFront + RoadZ - (RoadWidth * 0.5f) - WalkWidth) * 0.5f;
            for (float x = -130f; x <= 130f; x += Range(9f, 16f))
            {
                AddTree(dressing, new Vector2(x, lawn + Range(-2f, 2f)), Range(1.1f, 1.7f));
            }
        }

        static void AddTree(MeshBuilder builder, Vector2 at, float scale)
        {
            var ground = new Vector3(at.x, 0f, at.y);
            builder.AddCylinder(ground, 0.24f * scale, 1.3f * scale, CityRuntime.Trunk, 6);
            builder.AddSphere(ground + (Vector3.up * 2.4f * scale), new Vector3(1.3f, 1.4f, 1.3f) * scale, CityRuntime.Leaf, 8, 6);
            builder.AddSphere(ground + (new Vector3(0.4f, 3.2f, 0.2f) * scale), Vector3.one * (0.78f * scale), CityRuntime.LeafLight, 8, 6);
        }

        static void AddLamp(MeshBuilder builder, Vector2 at)
        {
            builder.AddBox(new Vector3(at.x, 1.8f, at.y), new Vector3(0.16f, 3.6f, 0.16f), CityRuntime.LampPost);
            builder.AddBox(new Vector3(at.x, 3.55f, at.y - 0.5f), new Vector3(0.12f, 0.12f, 1.12f), CityRuntime.LampPost);
            builder.AddBox(new Vector3(at.x, 3.42f, at.y - 1f), new Vector3(0.42f, 0.2f, 0.42f), CityRuntime.Bulb);
        }

        /// <summary>Far hills behind the town, half lost in the haze, so the skyline does not end on a bare line.</summary>
        void BuildHills()
        {
            var hills = new MeshBuilder();
            for (int k = 0; k < 14; k++)
            {
                float x = Range(-900f, 900f);
                float z = -Range(480f, 900f);
                hills.AddCone(new Vector3(x, -2f, z), Range(110f, 220f), Range(60f, 150f), Hill, 9);
            }

            AddPart("StageHills", hills, City.ToonFlat, ShadowCastingMode.Off);
        }

        /// <summary>
        /// The podium and the monster as shadow casters only: they are drawn in the preview's picture,
        /// so here they only put their shadows on the plaza.
        /// </summary>
        void BuildShadowStandIns()
        {
            float scale = MonsterScale;
            float depth = PodiumDepth;
            Mesh podium = PodiumMesh;
            if (podium != null)
            {
                var podiumObject = new GameObject("PodiumShadow");
                podiumObject.transform.SetParent(transform, false);
                podiumObject.transform.localPosition = Vector3.up * (depth * scale);
                podiumObject.transform.localScale = Vector3.one * scale;
                podiumObject.AddComponent<MeshFilter>().sharedMesh = podium;
                MeshRenderer podiumRenderer = podiumObject.AddComponent<MeshRenderer>();
                podiumRenderer.sharedMaterial = ToonFlat;
                podiumRenderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }

            var body = new MeshBuilder();
            body.AddSphere(Vector3.up * ((depth + MonsterShadowHeight) * scale), MonsterShadowRadii * scale, Color.white, 12, 8);
            MeshRenderer bodyRenderer = AddPart("MonsterShadow", body, ToonFlat, ShadowCastingMode.ShadowsOnly);
            bodyRenderer.receiveShadows = false;
        }

        MeshRenderer AddPart(string objectName, MeshBuilder builder, Material material, ShadowCastingMode shadows)
        {
            var part = new GameObject(objectName);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = builder.ToMesh(objectName);
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            return renderer;
        }

        float Range(float min, float max)
        {
            return min + ((float)_random.NextDouble() * (max - min));
        }
    }
}
