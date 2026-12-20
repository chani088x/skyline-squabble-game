using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The news helicopter and the towers' big screens (story 132), from what our teammate made (a helicopter that goes
    /// round a target, its camera drawing into a texture). While a match is on screen the helicopter goes round
    /// the middle of the monsters still up, above the tallest tower, its camera pod looking at them; every downtown
    /// tower carries two big screens that show the camera's picture.
    ///
    /// Only a look: the rules know nothing of it and nothing is sent for it; each screen flies its own from the
    /// state it draws. The camera draws a small picture a few times a second (fewer and smaller at a lower graphics
    /// quality), without shadows, and leaves out the helicopter and the screens themselves.
    /// </summary>
    public sealed class NewsHelicopterView : MonoBehaviour
    {
        const int Seats = 4;

        // The feed draws on its first frame: this long "waited" is past any picture's time.
        const float Soon = 1000f;
        const float FullTurn = 360f;

        static readonly int PictureId = Shader.PropertyToID("_BaseMap");

        // What a screen shows before its first picture: the casing's dark plate.
        static readonly Color NoPicture = new Color(0.02f, 0.02f, 0.05f, 1f);

        public GameView View;
        public GraphicsQuality Quality;
        public NewsHelicopter HelicopterPrefab;
        public BroadcastScreen ScreenPrefab;

        [Tooltip("The screens' material (BroadcastScreen.shader). Each scene plays its picture on a copy of it.")]
        public Material ScreenMaterial;

        [Header("The round (our teammate's, flown above this city)")]
        [Tooltip("How far outside the monster furthest from the middle it goes round. our teammate's was 40 m round one target, at 20 m up.")]
        public float OrbitRadius = 100f;

        [Tooltip("Its round is never wider than this, however far apart the monsters are.")]
        public float WidestRound = 260f;

        [Tooltip("How quickly its round widens and narrows as the monsters part and meet.")]
        public float RoundSharpness = 1.2f;

        [Tooltip("How fast it goes round, in degrees a second (our teammate's).")]
        public float OrbitDegreesPerSecond = 10f;

        [Tooltip("How far above the tallest tower it flies.")]
        public float Clearance = 18f;

        [Tooltip("It never flies lower than this, whatever the city.")]
        public float LowestFlight = 60f;

        [Tooltip("How quickly the middle of its round follows the monsters.")]
        public float MiddleSharpness = 1.2f;

        [Tooltip("How quickly its camera turns after them (our teammate's smoothness).")]
        public float LookSharpness = 3f;

        [Tooltip("How far above the ground its camera looks (our teammate's).")]
        public float LookAtHeight = 5f;

        public float MainRotorTurnsPerSecond = 3.5f;
        public float TailRotorTurnsPerSecond = 6f;

        [Header("The camera")]
        [Tooltip("Its angle of view when one monster is left, and with the fight spread over the city.")]
        public float NarrowestView = 14f;
        public float WidestView = 54f;

        [Tooltip("The ground kept in view round the farthest monster, in metres.")]
        public float ViewMargin = 16f;

        [Tooltip("How quickly it zooms.")]
        public float ZoomSharpness = 1.5f;

        [Header("The feed, by graphics quality (low, medium, high)")]
        [Tooltip("How many pictures a second the camera draws.")]
        public float[] PicturesPerSecond = { 6f, 10f, 15f };

        [Tooltip("How many rows of pixels a picture has; it is 16 to 9.")]
        public int[] PictureRows = { 144, 216, 288 };

        [Header("The screens")]
        [Tooltip("How far up a tower its screens hang, as a share of its height.")]
        public float ScreenHeightShare = 0.72f;

        [Tooltip("How far off the wall a screen's casing hangs.")]
        public float ScreenOff = 0.15f;

        readonly List<BroadcastScreen> _screens = new List<BroadcastScreen>(16);
        readonly Dictionary<Vector2, BuildingView> _towers = new Dictionary<Vector2, BuildingView>(8);
        readonly Vector2[] _places = new Vector2[Seats];
        readonly float[] _health = new float[Seats];
        NewsHelicopter _helicopter;
        RenderTexture _feed;
        Material _picture;
        CityRuntime _hungIn;
        bool _subscribed;
        bool _fresh;
        Vector2 _wanted;
        Vector2 _middle;
        Vector2 _aim;
        float _reach;
        float _radius;
        float _angle;
        float _altitude;
        float _zoom;
        float _waited;

        /// <summary>True while the helicopter is up: a match is on screen on a map with towers to hang screens on.</summary>
        public bool Flying { get; private set; }

        /// <summary>The helicopter, once it has flown; hidden while it is not up.</summary>
        public NewsHelicopter Helicopter => _helicopter;

        /// <summary>The middle of its round on the ground (x and z): gliding after the middle of the monsters still up.</summary>
        public Vector2 Middle => _middle;

        /// <summary>How far from the middle it is going round now.</summary>
        public float Radius => _radius;

        /// <summary>How high it flies over this map.</summary>
        public float Altitude => _altitude;

        /// <summary>The picture its camera draws, shown by every screen; none before it has flown.</summary>
        public RenderTexture Feed => _feed;

        /// <summary>How many pictures its camera has drawn since it last took off.</summary>
        public int Pictures { get; private set; }

        /// <summary>The screens hung on this map's towers.</summary>
        public IReadOnlyList<BroadcastScreen> Screens => _screens;

        void LateUpdate()
        {
            if (!_subscribed && View != null)
            {
                View.MapChanged += OnMapChanged;
                _subscribed = true;
            }

            CityRuntime city = View != null && View.HasMap ? View.City : null;
            if (city != _hungIn)
            {
                TakeScreensDown();
                _hungIn = city;
                if (city != null)
                {
                    HangScreens(city);
                }
            }

            // A tower pulled up, thrown or broken takes its screens with it: they are its children, and hide with it.
            foreach (BroadcastScreen screen in _screens)
            {
                if (screen != null && screen.Tower != null)
                {
                    screen.Show(screen.Tower.Body.enabled);
                }
            }

            bool flying = city != null && _screens.Count > 0 && View.MatchShown && HelicopterPrefab != null;
            if (flying != Flying)
            {
                if (flying)
                {
                    TakeOff();
                }
                else
                {
                    Land();
                }
            }

            if (!Flying)
            {
                return;
            }

            Fly(Time.deltaTime);
            Film(Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            if (_subscribed && View != null)
            {
                View.MapChanged -= OnMapChanged;
            }

            if (_helicopter != null)
            {
                _helicopter.Feed.enabled = false;
            }

            ReleaseFeed();
            if (_picture != null)
            {
                Destroy(_picture);
            }
        }

        /// <summary>The map came or went (story 118): its screens went with it, and a new map's are hung afresh.</summary>
        void OnMapChanged()
        {
            TakeScreensDown();
            _hungIn = null;
        }

        void TakeScreensDown()
        {
            foreach (BroadcastScreen screen in _screens)
            {
                if (screen != null)
                {
                    Destroy(screen.gameObject);
                }
            }

            _screens.Clear();
        }

        /// <summary>
        /// Hangs two screens on every tower of the map, on the wall that looks away from the middle of the map and
        /// on the one opposite, and works out how high the helicopter flies over it.
        /// </summary>
        void HangScreens(CityRuntime city)
        {
            GameConfig config = city.Config;
            if (ScreenPrefab == null || config == null)
            {
                return;
            }

            // The towers that are buildings of their own (story 081), by where they stand.
            _towers.Clear();
            BuildingPlacement[] layout = View.Layout;
            for (int i = 0; i < layout.Length; i++)
            {
                BuildingView building = layout[i].Size == BuildingSize.Huge ? View.BuildingAt(i) : null;
                if (building != null)
                {
                    _towers[layout[i].Position] = building;
                }
            }

            float tallest = 0f;
            foreach (StaticBlocker blocker in config.City.Blockers)
            {
                if (blocker.Kind != BlockerKind.Skyscraper)
                {
                    continue;
                }

                tallest = Mathf.Max(tallest, blocker.Height);
                _towers.TryGetValue(blocker.Center, out BuildingView tower);
                Vector2 half = tower != null ? new Vector2(tower.Hitbox.size.x, tower.Hitbox.size.z) * 0.5f : blocker.HalfSize;
                Vector2 outward = NewsBroadcast.Outward(blocker.Center);
                Hang(city, tower, blocker, half, outward);
                Hang(city, tower, blocker, half, -outward);
            }

            _towers.Clear();
            _altitude = NewsBroadcast.Altitude(tallest, Clearance, LowestFlight);
        }

        /// <summary>
        /// One screen on the wall of a tower that looks along <paramref name="facing"/>: on the tier its height
        /// falls in, as far out as that tier's wall (each tier is narrower than the one below), shrunk to fit it.
        /// </summary>
        void Hang(CityRuntime city, BuildingView tower, StaticBlocker blocker, Vector2 half, Vector2 facing)
        {
            Transform parent = tower != null ? tower.transform : city.transform;
            Vector3 foot = tower != null ? Vector3.zero : new Vector3(blocker.Center.x, 0f, blocker.Center.y);
            BroadcastScreen screen = Instantiate(ScreenPrefab, parent);
            float wanted = blocker.Height * ScreenHeightShare;
            int tier = NewsBroadcast.ScreenTier(blocker.Height, Mathf.Min(1 + blocker.Variant, TowerStack.MaxTiers), wanted, out float bottom, out float top);
            float narrower = Mathf.Pow(TowerStack.TierShrink, tier);
            bool alongX = Mathf.Abs(facing.x) > Mathf.Abs(facing.y);
            float wall = (alongX ? half.x : half.y) * narrower;
            float across = (alongX ? half.y : half.x) * narrower;
            float scale = NewsBroadcast.ScreenScale(across, top - bottom);
            screen.transform.localPosition = foot + NewsBroadcast.ScreenPlace(wall, bottom, top, scale, facing, wanted, ScreenOff);
            screen.transform.localRotation = Quaternion.LookRotation(new Vector3(facing.x, 0f, facing.y), Vector3.up);
            screen.transform.localScale = new Vector3(scale, scale, scale);
            SetLayer(screen.transform, NewsBroadcast.Layer);
            screen.Tower = tower;
            if (_picture != null)
            {
                screen.Play(_picture);
            }

            _screens.Add(screen);
        }

        static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
            {
                SetLayer(root.GetChild(i), layer);
            }
        }

        void TakeOff()
        {
            Flying = true;
            if (_helicopter == null)
            {
                _helicopter = Instantiate(HelicopterPrefab, transform);
                SetLayer(_helicopter.transform, NewsBroadcast.Layer);
            }

            _helicopter.gameObject.SetActive(true);
            if (_picture == null)
            {
                _picture = new Material(ScreenMaterial) { name = "NewsPicture" };
            }

            foreach (BroadcastScreen screen in _screens)
            {
                screen.Play(_picture);
            }

            // The picture has the game's own sky behind it, and everything the game's camera draws but the
            // helicopter and the screens.
            Camera feed = _helicopter.Feed;
            Camera main = View.MainCamera;
            if (main != null)
            {
                feed.clearFlags = main.clearFlags;
                feed.backgroundColor = main.backgroundColor;
                feed.cullingMask = main.cullingMask & ~(1 << NewsBroadcast.Layer);
            }

            feed.enabled = false;
            _fresh = true;
            _waited = Soon;
            Pictures = 0;
        }

        void Land()
        {
            Flying = false;
            if (_helicopter != null)
            {
                _helicopter.Feed.enabled = false;
                _helicopter.gameObject.SetActive(false);
            }
        }

        /// <summary>Flies the round: the helicopter level with its nose to the fight, its pod looking down at it.</summary>
        void Fly(float deltaTime)
        {
            Snapshot frame = View.DrawnFrame;
            int count = Mathf.Min(frame.Count, Seats);
            for (int i = 0; i < count; i++)
            {
                MonsterSnapshot monster = frame.Monster(i);
                _places[i] = monster.Position;
                _health[i] = monster.Health;
            }

            // With nobody left up it keeps going round where the last of them was.
            if (NewsBroadcast.Middle(_places, _health, count, out Vector2 middle, out float reach))
            {
                _wanted = middle;
                _reach = reach;
            }

            // The round stays outside the monster furthest out, so none of them is ever under the helicopter.
            float round = NewsBroadcast.Round(_reach, OrbitRadius, WidestRound);
            if (_fresh)
            {
                _middle = _wanted;
                _aim = _wanted;
                _radius = round;
            }
            else
            {
                _middle = NewsBroadcast.Follow(_middle, _wanted, MiddleSharpness, deltaTime);
                _aim = NewsBroadcast.Follow(_aim, _wanted, LookSharpness, deltaTime);
                _radius = NewsBroadcast.Follow(_radius, round, RoundSharpness, deltaTime);
            }

            _angle = NewsBroadcast.Turn(_angle, OrbitDegreesPerSecond, deltaTime);
            Vector3 place = NewsBroadcast.Place(_middle, _angle, _radius, _altitude);
            var level = new Vector3(_middle.x - place.x, 0f, _middle.y - place.z);
            Transform body = _helicopter.transform;
            body.SetPositionAndRotation(place, level.sqrMagnitude > 0.01f ? Quaternion.LookRotation(level, Vector3.up) : body.rotation);
            _helicopter.Spin(MainRotorTurnsPerSecond * FullTurn * deltaTime, TailRotorTurnsPerSecond * FullTurn * deltaTime);

            Transform pod = _helicopter.Pod;
            Vector3 toFight = new Vector3(_aim.x, LookAtHeight, _aim.y) - pod.position;
            pod.rotation = Quaternion.LookRotation(toFight, Vector3.up);
            float wanted = NewsBroadcast.Zoom(_reach, toFight.magnitude, ViewMargin, NarrowestView, WidestView);
            _zoom = _fresh ? wanted : NewsBroadcast.Follow(_zoom, wanted, ZoomSharpness, deltaTime);
            _helicopter.Feed.fieldOfView = _zoom;
            _fresh = false;
        }

        /// <summary>Switches the camera on for the frames it draws a picture, at the graphics quality's rate and size.</summary>
        void Film(float deltaTime)
        {
            int level = Mathf.Clamp(Quality != null ? Quality.Level : GraphicsQuality.DefaultLevel, 0, GraphicsQuality.LevelCount - 1);
            EnsureFeed(PictureRows[Mathf.Min(level, PictureRows.Length - 1)]);
            bool due = NewsBroadcast.FeedDue(ref _waited, deltaTime, PicturesPerSecond[Mathf.Min(level, PicturesPerSecond.Length - 1)]);
            _helicopter.Feed.enabled = due;
            Pictures += due ? 1 : 0;
        }

        /// <summary>The picture, made at the size wanted; made again when the graphics quality changed it.</summary>
        void EnsureFeed(int rows)
        {
            if (_feed != null && _feed.height == rows)
            {
                return;
            }

            _helicopter.Feed.enabled = false;
            ReleaseFeed();
            int wide = Mathf.RoundToInt(rows * NewsBroadcast.ScreenWide / NewsBroadcast.ScreenHigh);
            _feed = new RenderTexture(wide, rows, 24, RenderTextureFormat.ARGB32)
            {
                name = "NewsFeed",
                antiAliasing = 1,
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _feed.Create();
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = _feed;
            GL.Clear(true, true, NoPicture);
            RenderTexture.active = before;
            _helicopter.Feed.targetTexture = _feed;
            _picture.SetTexture(PictureId, _feed);
            _waited = Soon;
        }

        void ReleaseFeed()
        {
            if (_feed == null)
            {
                return;
            }

            if (_helicopter != null && _helicopter.Feed.targetTexture == _feed)
            {
                _helicopter.Feed.targetTexture = null;
            }

            _feed.Release();
            Destroy(_feed);
            _feed = null;
        }
    }
}
