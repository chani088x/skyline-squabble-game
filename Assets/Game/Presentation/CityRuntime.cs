using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Turns a <see cref="CityLayout"/> into the visible world at startup: the buildings and the immovable
    /// structures from code, and the ground and street dressing from the scene's
    /// <see cref="CityDressing"/> prefab (story 061), all of it merged into a few meshes per area.
    /// </summary>
    public sealed class CityRuntime : MonoBehaviour
    {
        /// <summary>The city is merged into this many areas a side, from <see cref="ChunkOrigin"/> on, each this wide.</summary>
        public const int ChunksPerSide = 6;
        public const float ChunkOrigin = -220f;
        public const float ChunkSpan = 440f / ChunksPerSide;

        /// <summary>A dressing piece this wide or wider is left a mesh of its own (the ground, the coast) rather than merged into an area.</summary>
        const float MergeSpan = ChunkSpan * 1.5f;

        // A tower is drawn with its storeys' windows down to this share of the screen's height, then with its
        // far-away model (story 092 step 2); a liftable building switches at 0.12, but a tower is far taller.
        const float TowerNearScreenShare = 0.3f;
        const float TowerFarScreenShare = 0.001f;

        const float WheelRadius = 18f;
        const float WheelHeight = 24f;

        // The palette is shared with the home screen's stage (HomeStage), so the two look like one town.
        internal static readonly Color Road = Hex("9FA3B8");
        internal static readonly Color Paint = Hex("FFF6C9");
        internal static readonly Color Sidewalk = Hex("D9DCE6");
        internal static readonly Color Grass = Hex("A8E08A");
        internal static readonly Color ParkGrass = Hex("8FD67E");
        internal static readonly Color PlazaTile = Hex("F2E3C9");
        internal static readonly Color SeaColor = Hex("7CCBF2");
        internal static readonly Color LampPost = Hex("7A8099");
        internal static readonly Color Bulb = MeshBuilder.Emissive(Hex("FFE9A8"));
        internal static readonly Color Trunk = Hex("B98762");
        internal static readonly Color Leaf = Hex("6CCB86");
        internal static readonly Color LeafLight = Hex("82DB98");
        internal static readonly Color Concrete = Hex("C9CCD8");
        internal static readonly Color GlassDark = Hex("5D86B8");
        internal static readonly Color GlassLit = MeshBuilder.Emissive(Hex("FFE08A"));

        internal static readonly Color[] TowerColors = { Hex("B9C4F2"), Hex("F2C6D8"), Hex("C6EBDD"), Hex("F4E3B5"), Hex("D8C9F5") };
        internal static readonly Color[] ContainerColors = { Hex("FF8A7A"), Hex("8AA8FF"), Hex("FFD66B"), Hex("7FE0C3") };

        public GameConfig Config;
        public Material Toon;

        /// <summary>The Ferris wheel's stand and wheel, modelled in Blender (tools/blender/ferris_wheel.py, story 078).</summary>
        public Mesh FerrisStandMesh;
        public Mesh FerrisWheelMesh;

        /// <summary>The wheel's object: turning slowly on its stand, unless <see cref="WheelHeld"/>.</summary>
        public Transform WheelTransform => _wheel;

        /// <summary>Set while the wheel is off its stand and something else draws it (story 078).</summary>
        public bool WheelHeld { get; set; }

        /// <summary>Where the wheel's axle is on its stand, and how it is turned there.</summary>
        public Vector3 WheelStandPosition => new Vector3(CityLayout.FerrisWheelCenter.x, WheelHeight, CityLayout.FerrisWheelCenter.y);
        public Material ToonFlat;
        /// <summary>The scene's sky, when this city is part of that scene; none on a map loaded for a round (story 118).</summary>
        public MeshFilter SkyFilter;
        public TrafficSystem Traffic;
        public MonsterView[] Monsters;
        public BuildingView[] SmallPrefabs;
        public BuildingView[] MediumPrefabs;
        public BuildingView[] LargePrefabs;
        public Color[] BuildingTints;

        /// <summary>The pieces the downtown towers are stacked from (story 092 step 2, tools/blender/city_towers.py).</summary>
        public TowerModels Towers;

        /// <summary>
        /// The street pieces modelled in Blender (story 092 step 3, tools/blender/city_street.py): the driving cars'
        /// car (white, tinted per car), one container of a harbour stack (white walls, painted per container) and
        /// the plaza's fountain.
        /// </summary>
        public Mesh CarModel;
        public Mesh ContainerModel;
        public Mesh FountainModel;

        /// <summary>The size of <see cref="ContainerModel"/>: one place in a stack (city_street.py CONTAINER).</summary>
        public static readonly Vector3 ContainerModelSize = new Vector3(4.52f, 2.54f, 4.8f);

        /// <summary>
        /// The scene's instance of CityDressing.prefab (story 061): the ground, road paint, coast, lamps,
        /// trees, parked cars, ponds and traffic lights, placed by hand. Read and merged at startup.
        /// </summary>
        public Transform Dressing;

        /// <summary>
        /// Builds only the look of the city (story 053: the lobby is a copy of it, baked into its own scene):
        /// no traffic, balloons, Ferris wheel or sky, and nothing at all inside <see cref="ClearArea"/>.
        /// </summary>
        public bool LookOnly;

        /// <summary>With <see cref="LookOnly"/>: the ground (x, z) left empty of buildings, blockers and block dressing.</summary>
        public Rect ClearArea;

        bool Cleared(Vector2 point)
        {
            return LookOnly && ClearArea.Contains(point);
        }

        readonly MeshBuilder[,] _flat = new MeshBuilder[ChunksPerSide, ChunksPerSide];
        readonly MeshBuilder[,] _outlined = new MeshBuilder[ChunksPerSide, ChunksPerSide];
        readonly System.Collections.Generic.List<Vector3> _lampPositions = new System.Collections.Generic.List<Vector3>(700);
        readonly System.Collections.Generic.List<Vector3> _fountainPositions = new System.Collections.Generic.List<Vector3>(4);
        CityLayout _city;
        System.Random _random;
        Transform _wheel;

        // The towers that are huge buildings (story 081): their slot in the layout by where they stand.
        readonly System.Collections.Generic.Dictionary<Vector2, int> _towerSlots = new System.Collections.Generic.Dictionary<Vector2, int>(8);
        BuildingView[] _views;
        Transform _buildingRoot;

        // A tower's pieces, and each model read once per colour it is painted (story 092 steps 2 and 3).
        readonly System.Collections.Generic.List<TowerPiece> _towerPieces = new System.Collections.Generic.List<TowerPiece>(48);
        readonly System.Collections.Generic.Dictionary<(Mesh, Color), MeshBuilder.Source> _paintedSources = new System.Collections.Generic.Dictionary<(Mesh, Color), MeshBuilder.Source>(64);
        bool _warnedNoTowers;
        bool _warnedNoStreet;

        /// <summary>Where every street lamp's bulb is, for lighting them at night.</summary>
        public System.Collections.Generic.IReadOnlyList<Vector3> LampPositions => _lampPositions;

        readonly System.Collections.Generic.List<Vector2> _treeSpots = new System.Collections.Generic.List<Vector2>(256);

        /// <summary>Where every tree stands, on the ground plane.</summary>
        public System.Collections.Generic.IReadOnlyList<Vector2> TreeSpots => _treeSpots;

        /// <summary>Ground position of every fountain.</summary>
        public System.Collections.Generic.IReadOnlyList<Vector3> FountainPositions => _fountainPositions;

        /// <summary>The cars that drive the streets.</summary>
        public TrafficSystem TrafficSystem => Traffic;

        /// <summary>The tethered balloons.</summary>
        public BalloonField Balloons { get; private set; }

        readonly System.Collections.Generic.List<Vector3> _balloonAnchors = new System.Collections.Generic.List<Vector3>(16);

        void Update()
        {
            if (_wheel != null && !WheelHeld)
            {
                _wheel.Rotate(Vector3.right, Time.deltaTime * 7f, Space.Self);
            }
        }

        /// <summary>Builds the world and returns the buildings in layout order.</summary>
        public BuildingView[] Build()
        {
            _city = Config.City;
            _random = new System.Random(Config.CitySeed + 1);
            for (int z = 0; z < ChunksPerSide; z++)
            {
                for (int x = 0; x < ChunksPerSide; x++)
                {
                    _flat[x, z] = new MeshBuilder();
                    _outlined[x, z] = new MeshBuilder();
                }
            }

            BuildingView[] views = CreateBuildings();
            CreateFloorAndSea();

            // The dressing as the code laid it out before story 061, walked for the random numbers it took
            // (so the towers below keep their colours and windows) and for the balloons' spots; what is seen
            // of it comes from the prefab.
            CityDressingPlan plan = CityDressingPlan.Make(_city, Config.Course, Cleared, _random);
            _balloonAnchors.AddRange(plan.BalloonAnchors);
            UseDressing();

            foreach (StaticBlocker blocker in _city.Blockers)
            {
                if (!Cleared(blocker.Center) && !(LookOnly && blocker.Kind == BlockerKind.FerrisWheel))
                {
                    CreateBlocker(blocker);
                }
            }

            CreateHorizon();
            if (!LookOnly && Config.MapHasFerrisWheel)
            {
                CreateFerrisWheel();
            }

            FinishChunks();
            if (LookOnly)
            {
                return views;
            }

            CreateSky();

            var tints = new Material[CityDressingShapes.CarColors.Length];
            for (int i = 0; i < tints.Length; i++)
            {
                tints[i] = TintedCopy(Toon, CityDressingShapes.CarColors[i]);
            }

            Traffic.Spawn(CarMesh(), tints, Monsters, Config.CitySeed + 2, Config.Course);
            Balloons = gameObject.AddComponent<BalloonField>();
            Balloons.Create(_balloonAnchors, Toon, Monsters, Config.MonsterRadius);
            return views;
        }

        BuildingView[] CreateBuildings()
        {
            var tints = new Material[BuildingTints.Length];
            for (int i = 0; i < tints.Length; i++)
            {
                tints[i] = TintedCopy(Toon, BuildingTints[i]);
            }

            var root = new GameObject("Buildings").transform;
            root.SetParent(transform, false);
            _buildingRoot = root;
            BuildingPlacement[] layout = Config.BuildLayout();
            var views = new BuildingView[layout.Length];
            _views = views;
            for (int i = 0; i < layout.Length; i++)
            {
                BuildingPlacement placement = layout[i];
                if (Cleared(placement.Position))
                {
                    continue;
                }

                // A tower is drawn with the other blockers, in their order, which keeps the city's colours.
                if (placement.Size == BuildingSize.Huge)
                {
                    _towerSlots[placement.Position] = i;
                    continue;
                }

                BuildingView[] prefabs = placement.Size == BuildingSize.Small ? SmallPrefabs
                    : placement.Size == BuildingSize.Medium ? MediumPrefabs
                    : LargePrefabs;
                BuildingView view = Instantiate(prefabs[placement.Variant % prefabs.Length], root);
                view.Place(
                    new Vector3(placement.Position.x, 0f, placement.Position.y),
                    Quaternion.Euler(0f, placement.QuarterTurns * 90f, 0f),
                    tints[placement.TintIndex % tints.Length]);
                views[i] = view;
            }

            return views;
        }

        void CreateFloorAndSea()
        {
            // A solid floor for everything that falls: thrown cars, ragdolls, anything physics moves.
            var floor = new GameObject("GroundCollider", typeof(BoxCollider));
            floor.transform.SetParent(transform, false);
            floor.transform.position = new Vector3(0f, -1f, 0f);
            floor.GetComponent<BoxCollider>().size = new Vector3(6000f, 2f, 6000f);

            var sea = new MeshBuilder();
            sea.AddFlat(new Vector3(0f, -1.4f, 0f), 6000f, 6000f, SeaColor);
            AddChunkObject("Sea", sea, ToonFlat, ShadowCastingMode.Off);
        }

        /// <summary>
        /// Takes the dressing in (story 061). Its colliders and bodies go: it is only seen, and the rules and
        /// the network never know it. Pieces the lobby's cleared ground or a training course take over are
        /// hidden. Every other piece drawn with the toon materials is merged into its area's mesh, as the
        /// code's own dressing was, and switched off; a piece with another material stays as it is. The
        /// lamps and trees are counted from their markers.
        /// </summary>
        void UseDressing()
        {
            if (Dressing == null)
            {
                Debug.LogWarning("[CityRuntime] The city has no dressing: no ground, road paint, lamps or trees. Rebuild the project content to place CityDressing.prefab.");
                return;
            }

            foreach (Collider collider in Dressing.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
                Remove(collider);
            }

            foreach (Rigidbody body in Dressing.GetComponentsInChildren<Rigidbody>(true))
            {
                body.detectCollisions = false;
                Remove(body);
            }

            var hidden = new System.Collections.Generic.HashSet<GameObject>();
            var sources = new System.Collections.Generic.Dictionary<Mesh, MeshBuilder.Source>();
            foreach (MeshRenderer piece in Dressing.GetComponentsInChildren<MeshRenderer>())
            {
                if (!piece.enabled)
                {
                    continue;
                }

                Bounds bounds = CityDressing.PieceBounds(piece);
                if (HiddenHere(piece.transform, bounds))
                {
                    piece.enabled = false;
                    hidden.Add(piece.gameObject);
                    continue;
                }

                MeshBuilder area = MergeTarget(piece, bounds, out Mesh mesh);
                if (area == null)
                {
                    continue;
                }

                if (!sources.TryGetValue(mesh, out MeshBuilder.Source source))
                {
                    source = MeshBuilder.Source.Read(mesh);
                    sources.Add(mesh, source);
                }

                area.AddMesh(source, piece.localToWorldMatrix);
                piece.enabled = false;
            }

            foreach (LampMarker lamp in Dressing.GetComponentsInChildren<LampMarker>())
            {
                if (!Gone(lamp.gameObject, hidden))
                {
                    _lampPositions.Add(lamp.WorldLight);
                }
            }

            foreach (TreeMarker tree in Dressing.GetComponentsInChildren<TreeMarker>())
            {
                if (!Gone(tree.gameObject, hidden))
                {
                    _treeSpots.Add(tree.Spot);
                }
            }
        }

        /// <summary>
        /// True for a piece no bigger than a block that the lobby's cleared ground holds, or that stands in a
        /// block a training course takes over (unless it is kept, <see cref="KeepOnCourse"/>) or in the way of
        /// the course's fences and buildings.
        /// </summary>
        bool HiddenHere(Transform piece, Bounds bounds)
        {
            if (!CityDressing.BlockSized(bounds))
            {
                return false;
            }

            var middle = new Vector2(bounds.center.x, bounds.center.z);
            if (Cleared(middle))
            {
                return true;
            }

            CourseLayout course = Config.Course;
            if (course == null)
            {
                return false;
            }

            if (CityDressing.InClearedBlock(course, middle) && piece.GetComponentInParent<KeepOnCourse>() == null)
            {
                return true;
            }

            return CityDressing.Standing(bounds) && CityDressing.OverlapsCourse(Config, course, bounds);
        }

        /// <summary>A marker is gone with its piece; one on an object without a renderer goes by where it stands.</summary>
        bool Gone(GameObject marked, System.Collections.Generic.HashSet<GameObject> hidden)
        {
            if (hidden.Contains(marked))
            {
                return true;
            }

            return marked.GetComponent<Renderer>() == null && HiddenHere(marked.transform, new Bounds(marked.transform.position, Vector3.zero));
        }

        /// <summary>The area mesh a piece is merged into, or null to leave it as it is.</summary>
        MeshBuilder MergeTarget(MeshRenderer piece, Bounds bounds, out Mesh mesh)
        {
            mesh = null;
            var filter = piece.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || piece.sharedMaterials.Length != 1)
            {
                return null;
            }

            if (bounds.size.x > MergeSpan || bounds.size.z > MergeSpan)
            {
                return null;
            }

            mesh = filter.sharedMesh;
            Material material = piece.sharedMaterial;
            return material == ToonFlat ? FlatAt(bounds.center.x, bounds.center.z)
                : material == Toon ? OutlinedAt(bounds.center.x, bounds.center.z)
                : null;
        }

        static void Remove(Object part)
        {
            if (Application.isPlaying)
            {
                Destroy(part);
            }
            else
            {
                DestroyImmediate(part);
            }
        }

        /// <summary>The driving cars' mesh: the Blender car (story 092 step 3), or the old shape when it is missing.</summary>
        Mesh CarMesh()
        {
            if (HasStreetModels())
            {
                return CarModel;
            }

            var builder = new MeshBuilder();
            CityDressingShapes.Car(builder, Color.white);
            return builder.ToMesh("Car");
        }

        void CreateBlocker(StaticBlocker blocker)
        {
            // A tower that is a huge building (story 081) is a building of its own, lifted and thrown like one.
            if (!LookOnly && Config.IsHugeBuilding(in blocker) && _towerSlots.TryGetValue(blocker.Center, out int slot))
            {
                _views[slot] = CreateTower(blocker);
                return;
            }

            var solid = new GameObject("Blocker", typeof(BoxCollider));
            solid.transform.SetParent(transform, false);
            solid.transform.position = new Vector3(blocker.Center.x, blocker.Height * 0.5f, blocker.Center.y);
            var box = solid.GetComponent<BoxCollider>();
            box.size = new Vector3(blocker.HalfSize.x * 2f, blocker.Height, blocker.HalfSize.y * 2f);

            switch (blocker.Kind)
            {
                case BlockerKind.Skyscraper: AddSkyscraper(OutlinedAt(blocker.Center.x, blocker.Center.y), null, blocker, blocker.Center, blocker.HalfSize); break;
                case BlockerKind.Containers: AddContainers(blocker); break;
                case BlockerKind.Fountain: AddFountain(blocker); break;
            }
        }

        /// <summary>
        /// A tower as a building of its own (story 081): stacked from its Blender pieces at the huge class's square
        /// footprint the rules collide with (story 092 step 2), with its far-away model and its own hitbox.
        /// </summary>
        BuildingView CreateTower(StaticBlocker tower)
        {
            var near = new MeshBuilder();
            var far = new MeshBuilder();
            float half = Config.HugeSpec.FootprintHalfSize;
            AddSkyscraper(near, far, tower, Vector2.zero, new Vector2(half, half));
            var root = new GameObject("Tower");
            root.transform.SetParent(_buildingRoot, false);
            MeshRenderer body = TowerPart("Body", root.transform, near.ToMesh("Tower"));
            MeshRenderer low = TowerPart("Low", root.transform, far.ToMesh("Tower_LOD1"));

            // Far away the tower is drawn with flat windows and square corners.
            LODGroup lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[]
            {
                new LOD(TowerNearScreenShare, new Renderer[] { body }),
                new LOD(TowerFarScreenShare, new Renderer[] { low })
            });
            lod.RecalculateBounds();

            var hitbox = root.AddComponent<BoxCollider>();
            hitbox.center = new Vector3(0f, tower.Height * 0.5f, 0f);
            hitbox.size = new Vector3(half * 2f, tower.Height, half * 2f);

            var view = root.AddComponent<BuildingView>();
            view.Body = body;
            view.LowDetail = low;
            view.Hitbox = hitbox;
            view.Size = BuildingSize.Huge;
            view.Place(new Vector3(tower.Center.x, 0f, tower.Center.y), Quaternion.identity, Toon);
            return view;
        }

        static MeshRenderer TowerPart(string name, Transform parent, Mesh mesh)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.On;
            return renderer;
        }

        /// <summary>
        /// A tower stacked from its Blender pieces (story 092 step 2, <see cref="TowerStack"/>), its walls painted
        /// one of the towers' colours, standing at <paramref name="center"/> as wide as <paramref name="drawnHalf"/>
        /// each way (the pieces are made as wide as the huge class and scaled across, never up). Its far-away model
        /// goes into <paramref name="far"/> when given. Takes the city's random numbers as the code-made tower did:
        /// its colour, then its windows' share.
        /// </summary>
        void AddSkyscraper(MeshBuilder near, MeshBuilder far, StaticBlocker tower, Vector2 center, Vector2 drawnHalf)
        {
            int colour = _random.Next(TowerColors.Length);
            TowerStack.Stack(tower.Height, tower.Variant, tower.HalfSize, _random, _towerPieces);
            if (Towers == null || !Towers.IsComplete)
            {
                if (!_warnedNoTowers)
                {
                    _warnedNoTowers = true;
                    Debug.LogWarning("[CityRuntime] The city has no tower models: the towers are not drawn. Rebuild the project content (CityTowers.fbx, tools/blender/city_towers.py).");
                }

                return;
            }

            var across = new Vector3(drawnHalf.x / TowerStack.ModelHalf, 1f, drawnHalf.y / TowerStack.ModelHalf);
            foreach (TowerPiece piece in _towerPieces)
            {
                // The roof's machine room and mast keep their size; everything else is as wide as the tower.
                Vector3 scale = piece.Kind == TowerPieceKind.Roof ? Vector3.one : new Vector3(across.x, piece.Stretch, across.z);
                Matrix4x4 matrix = Matrix4x4.TRS(new Vector3(center.x, piece.Bottom, center.y), Quaternion.identity, scale);
                near.AddMesh(PaintedSource(Towers.MeshOf(piece, false), TowerColors[colour]), matrix);
                far?.AddMesh(PaintedSource(Towers.MeshOf(piece, true), TowerColors[colour]), matrix);
            }
        }

        /// <summary>A model read once per colour, its white walls painted <paramref name="colour"/>.</summary>
        MeshBuilder.Source PaintedSource(Mesh mesh, Color colour)
        {
            if (!_paintedSources.TryGetValue((mesh, colour), out MeshBuilder.Source source))
            {
                source = MeshBuilder.Source.Read(mesh).WithWhitePainted(colour);
                _paintedSources[(mesh, colour)] = source;
            }

            return source;
        }

        /// <summary>True when the street models are there; warns once when they are not.</summary>
        bool HasStreetModels()
        {
            if (CarModel != null && ContainerModel != null && FountainModel != null)
            {
                return true;
            }

            if (!_warnedNoStreet)
            {
                _warnedNoStreet = true;
                Debug.LogWarning("[CityRuntime] The city has no street models: the containers and the fountain are not drawn, the cars keep the old shape. Rebuild the project content (CityStreet.fbx, tools/blender/city_street.py).");
            }

            return false;
        }

        /// <summary>
        /// A harbour stack: three containers side by side on each layer, each the Blender container (story 092 step
        /// 3) painted one of the container colours. Every other one is turned round, so both faces of a stack show
        /// doors and ribbed ends. Takes one of the city's random numbers per container, as the code-made boxes did.
        /// </summary>
        void AddContainers(StaticBlocker stack)
        {
            MeshBuilder builder = OutlinedAt(stack.Center.x, stack.Center.y);
            const float Layer = 2.6f;
            const float Gap = 0.06f;
            int layers = Mathf.RoundToInt(stack.Height / Layer);
            float length = (stack.HalfSize.x * 2f) / 3f;
            var scale = new Vector3((length - 0.15f) / ContainerModelSize.x, (Layer - Gap) / ContainerModelSize.y, (stack.HalfSize.y * 2f) / ContainerModelSize.z);
            bool modelled = HasStreetModels();
            for (int layer = 0; layer < layers; layer++)
            {
                for (int k = 0; k < 3; k++)
                {
                    Color colour = ContainerColors[_random.Next(ContainerColors.Length)];
                    if (!modelled)
                    {
                        continue;
                    }

                    float x = stack.Center.x - stack.HalfSize.x + ((k + 0.5f) * length);
                    Quaternion turn = ((layer + k) % 2) == 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                    var bottom = new Vector3(x, (layer * Layer) + (Gap * 0.5f), stack.Center.y);
                    builder.AddMesh(PaintedSource(ContainerModel, colour), Matrix4x4.TRS(bottom, turn, scale));
                }
            }
        }

        /// <summary>The plaza's fountain, the Blender model (story 092 step 3), standing on the block's ground.</summary>
        void AddFountain(StaticBlocker fountain)
        {
            var ground = new Vector3(fountain.Center.x, 0.2f, fountain.Center.y);
            _fountainPositions.Add(ground);
            if (HasStreetModels())
            {
                OutlinedAt(fountain.Center.x, fountain.Center.y).AddMesh(MeshBuilder.Source.Read(FountainModel), Matrix4x4.Translate(ground));
            }
        }

        /// <summary>The far hills round the sea. Drawn last: it takes the city's random numbers after the towers.</summary>
        void CreateHorizon()
        {
            var horizon = new MeshBuilder();
            for (int k = 0; k < 18; k++)
            {
                float radians = k / 18f * Mathf.PI * 2f;
                float radius = Range(760f, 980f);
                horizon.AddCone(new Vector3(Mathf.Cos(radians) * radius, -2f, Mathf.Sin(radians) * radius), Range(120f, 230f), Range(90f, 210f), Hex("9DB8D0"), 9);
            }

            AddChunkObject("Horizon", horizon, ToonFlat, ShadowCastingMode.Off);
        }

        void CreateFerrisWheel()
        {
            Vector2 center = CityLayout.FerrisWheelCenter;
            if (FerrisStandMesh != null && FerrisWheelMesh != null)
            {
                // The Blender models (story 078): the stand stays in the park, the wheel can leave it.
                var standObject = new GameObject("FerrisStand");
                standObject.transform.SetParent(transform, false);
                standObject.transform.position = new Vector3(center.x, 0f, center.y);
                standObject.AddComponent<MeshFilter>().sharedMesh = FerrisStandMesh;
                standObject.AddComponent<MeshRenderer>().sharedMaterial = Toon;
                var modelled = new GameObject("FerrisWheel");
                modelled.transform.SetParent(transform, false);
                modelled.transform.position = WheelStandPosition;
                modelled.AddComponent<MeshFilter>().sharedMesh = FerrisWheelMesh;
                modelled.AddComponent<MeshRenderer>().sharedMaterial = Toon;
                _wheel = modelled.transform;
                return;
            }

            MeshBuilder supports = OutlinedAt(center.x, center.y);
            foreach (float z in new[] { -9f, 9f })
            {
                supports.Transform = Matrix4x4.TRS(new Vector3(center.x, WheelHeight * 0.5f, center.y + (z * 0.5f)), Quaternion.Euler(z > 0f ? 21f : -21f, 0f, 0f), Vector3.one);
                supports.AddBox(Vector3.zero, new Vector3(1.1f, WheelHeight * 1.08f, 1.1f), Hex("B58AFF"));
            }

            supports.Transform = Matrix4x4.identity;

            var wheelObject = new GameObject("FerrisWheel");
            wheelObject.transform.SetParent(transform, false);
            wheelObject.transform.position = new Vector3(center.x, WheelHeight, center.y);
            var wheel = new MeshBuilder();
            const int Spokes = 16;
            for (int k = 0; k < Spokes; k++)
            {
                float angle = k * 360f / Spokes;
                Quaternion spin = Quaternion.Euler(angle, 0f, 0f);
                wheel.Transform = Matrix4x4.TRS(spin * (Vector3.up * WheelRadius * 0.5f), spin, Vector3.one);
                wheel.AddBox(Vector3.zero, new Vector3(0.25f, WheelRadius, 0.25f), Hex("FFF8EC"));
                wheel.Transform = Matrix4x4.TRS(spin * (Vector3.up * WheelRadius), spin, Vector3.one);
                wheel.AddBox(Vector3.zero, new Vector3(0.5f, 0.5f, (WheelRadius * 2f * Mathf.PI / Spokes) + 0.3f), Hex("FF9EC4"));
                wheel.Transform = Matrix4x4.Translate(spin * (Vector3.up * (WheelRadius + 0.2f)));
                wheel.AddBox(Vector3.zero, new Vector3(2.2f, 2f, 2.2f), ContainerColors[k % ContainerColors.Length]);
            }

            wheel.Transform = Matrix4x4.identity;
            wheelObject.AddComponent<MeshFilter>().sharedMesh = wheel.ToMesh("FerrisWheel");
            wheelObject.AddComponent<MeshRenderer>().sharedMaterial = Toon;
            _wheel = wheelObject.transform;
        }

        /// <summary>
        /// The sky's dome goes on the scene's sky when the city has one in its own scene (the training ground); a map
        /// loaded for a round (story 118) leaves the sky to the scene it is loaded into.
        /// </summary>
        void CreateSky()
        {
            if (SkyFilter != null)
            {
                SkyFilter.sharedMesh = SkyMesh(Config.CitySeed);
            }
        }

        /// <summary>The sky's dome and its clouds, the same for a seed every time.</summary>
        public static Mesh SkyMesh(int citySeed)
        {
            var sky = new MeshBuilder();
            sky.AddGradientDome(1200f, Hex("6DB7F0"), Hex("D6F0FA"));
            var clouds = new System.Random(citySeed + 3);
            for (int k = 0; k < 26; k++)
            {
                double angle = clouds.NextDouble() * System.Math.PI * 2.0;
                float distance = 500f + ((float)clouds.NextDouble() * 500f);
                float height = 210f + ((float)clouds.NextDouble() * 170f);
                var center = new Vector3((float)System.Math.Cos(angle) * distance, height, (float)System.Math.Sin(angle) * distance);
                for (int puff = 0; puff < 4; puff++)
                {
                    var offset = new Vector3((puff - 1.5f) * 34f, (float)clouds.NextDouble() * 10f, (float)clouds.NextDouble() * 18f);
                    float radius = 20f + ((float)clouds.NextDouble() * 20f);
                    sky.AddSphere(center + offset, new Vector3(radius * 1.5f, radius * 0.7f, radius), Color.white, 10, 7);
                }
            }

            return sky.ToMesh("Sky");
        }

        void FinishChunks()
        {
            for (int z = 0; z < ChunksPerSide; z++)
            {
                for (int x = 0; x < ChunksPerSide; x++)
                {
                    AddChunkObject("Street_" + x + "_" + z, _flat[x, z], ToonFlat, ShadowCastingMode.On);
                    AddChunkObject("Dressing_" + x + "_" + z, _outlined[x, z], Toon, ShadowCastingMode.On);
                }
            }
        }

        void AddChunkObject(string objectName, MeshBuilder builder, Material material, ShadowCastingMode shadows)
        {
            if (builder.IsEmpty)
            {
                return;
            }

            var chunk = new GameObject(objectName);
            chunk.transform.SetParent(transform, false);
            chunk.AddComponent<MeshFilter>().sharedMesh = builder.ToMesh(objectName);
            var renderer = chunk.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
        }

        MeshBuilder FlatAt(float x, float z)
        {
            return _flat[ChunkIndex(x), ChunkIndex(z)];
        }

        MeshBuilder OutlinedAt(float x, float z)
        {
            return _outlined[ChunkIndex(x), ChunkIndex(z)];
        }

        static int ChunkIndex(float value)
        {
            return Mathf.Clamp(Mathf.FloorToInt((value - ChunkOrigin) / ChunkSpan), 0, ChunksPerSide - 1);
        }

        float Range(float min, float max)
        {
            return min + ((float)_random.NextDouble() * (max - min));
        }

        internal static Material TintedCopy(Material source, Color tint)
        {
            var material = new Material(source);
            material.SetColor("_Tint", tint);
            return material;
        }

        internal static Color Hex(string rgb)
        {
            ColorUtility.TryParseHtmlString("#" + rgb, out Color color);
            return color;
        }
    }
}
