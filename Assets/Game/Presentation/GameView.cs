using System;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws whatever the current state is, on the host and on clients alike. Holds no rules: it only
    /// reads snapshots and events.
    /// </summary>
    public sealed class GameView : MonoBehaviour
    {
        /// <summary>How far past the newest state a late one may be guessed at, in seconds, before the picture waits.</summary>
        const double MaximumExtrapolationSeconds = 0.12;
        const int BufferCapacity = 32;
        const float TumbleDegreesPerSecond = 220f;
        const int TrajectoryDots = 14;
        const float PhysicsGravity = -25f;
        const float MaximumReachHeight = 8f;

        static readonly int ColorId = Shader.PropertyToID("_Color");

        // A tower (story 081) is drawn smaller still in hand, so it stays above the head without filling the view,
        // and lands at less than a building's full size.
        static readonly float[] CarryScale = { 0.7f, 0.46f, 0.28f, 0.3f };
        static readonly float[] LandScale = { 0.7f, 0.7f, 0.7f, 0.5f };

        public GameConfig Config;
        public Camera MainCamera;
        public GameCamera CameraRig;
        /// <summary>
        /// The map's world: part of the scene on the training ground; in the menu's scene none until a round's map is
        /// loaded and given with <see cref="AttachMap"/>, and none again once it is let go (story 118).
        /// </summary>
        public CityRuntime City;

        /// <summary>The flat toon material, for the home stage's shadow stand-ins: the stage needs no city to borrow it from.</summary>
        public Material ToonFlat;
        public PreviewCamera Preview;
        public EnvironmentDirector Environment;
        public LocalPlayerInput LocalInput;
        public MonsterView[] Monsters;

        [Header("Markers")]
        public MeshRenderer RingPrefab;

        /// <summary>The things lying on the ground (story 075).</summary>
        public GroundItemsView GroundItems;

        /// <summary>The weapons in the monsters' hands and their shots (story 076).</summary>
        public HeldWeaponsView HeldWeapons;

        /// <summary>The Ferris wheel when it is off its stand (story 078).</summary>
        public FerrisWheelView Wheel;

        /// <summary>The news helicopter and the towers' big screens (story 132).</summary>
        public NewsHelicopterView News;

        /// <summary>The rising sea, the world border (story 084).</summary>
        public SeaView Sea;

        public MeshRenderer DotPrefab;

        /// <summary>
        /// What the aim's ring and dots are drawn with (story 131): seen through what stands before them, fainter
        /// there, as the aim passes the standing buildings. The prefabs' own material when unset.
        /// </summary>
        public Material AimMaterial;
        public Color LocalThreatColor = new Color(1f, 0.35f, 0.3f, 0.75f);
        public Color OwnThrowColor = new Color(1f, 0.85f, 0.35f, 0.6f);
        public Color AimColor = new Color(1f, 1f, 1f, 0.75f);
        public Color TrajectoryColor = new Color(1f, 1f, 1f, 0.38f);

        struct TimedSnapshot
        {
            /// <summary>The host's clock when the state was taken.</summary>
            public double Time;

            /// <summary>This machine's clock when it arrived.</summary>
            public double Arrival;
            public Snapshot Value;
        }

        sealed class ActiveThrow
        {
            public ushort Id;
            public int Thrower;
            public int Building;
            public BuildingSize Size;
            public Vector2 Origin;
            public Vector2 Target;
            public float OriginHeight;
            public float ArcHeight;
            public float Duration;
            public float Elapsed;

            /// <summary>How high it ends: 0 on the ground, up a building in its way (story 101).</summary>
            public float EndHeight;
            public MeshRenderer Marker;

            /// <summary>True for a client's own throw shown at the press (story 117), until the host's word of it comes.</summary>
            public bool Foreseen;

            /// <summary>When a foreseen throw the host has not spoken of is taken back, in unscaled seconds.</summary>
            public float ForeseenUntil;
        }

        readonly List<TimedSnapshot> _buffer = new List<TimedSnapshot>(BufferCapacity);
        readonly SnapshotClock _clock = new SnapshotClock(1d / NetProtocol.SendRateHz);

        /// <summary>Client only: how far behind the host's newest state the picture is drawn, in seconds.</summary>
        public double DrawDelay => _clock.Delay;

        /// <summary>Client only: how unevenly states arrive, in seconds.</summary>
        public double ArrivalJitter => _clock.Jitter;

        /// <summary>Client only: frames drawn while no state was new enough, so the picture stood still.</summary>
        public int StarvedFrames { get; private set; }
        readonly List<ActiveThrow> _throws = new List<ActiveThrow>(8);
        readonly Stack<MeshRenderer> _freeMarkers = new Stack<MeshRenderer>();
        readonly MeshRenderer[] _trajectory = new MeshRenderer[TrajectoryDots];

        MeshRenderer _aimRing;
        MaterialPropertyBlock _block;
        BuildingPlacement[] _layout;
        StaticBlocker[] _blockers;
        BuildingView[] _buildings;
        bool[] _standing;
        int[] _carrierOf;
        Snapshot _latest;
        bool _hasSnapshot;
        bool _isAuthority;
        bool _hasPrediction;
        bool _awaitingFacing;
        float _hitStop;
        bool _holding;
        Vector2 _predicted;
        int _highlighted = -1;
        readonly List<int> _marked = new List<int>(8);
        /// <summary>The most monsters drawn at once: a full room.</summary>
        public const int MaxSlots = NetProtocol.MaxPlayers;

        readonly int[] _looks = { -1, -1, -1, -1 };
        readonly int[] _preferred = new int[MaxSlots];
        readonly int[] _colours = new int[MaxSlots];
        readonly MonsterSnapshot[] _held = new MonsterSnapshot[MaxSlots];
        int _menuLook;
        bool _previewing;
        bool _assistedColours;

        /// <summary>The look the second monster wears between games: Todol in green, as it was modelled.</summary>
        public static readonly int IdleOpponentLook = NetProtocol.PackLook(1, 0, 0, 1);

        /// <summary>The monster prefabs a slot can be drawn with, by character. Set when the scene is made.</summary>
        public MonsterView[] CharacterPrefabs;

        /// <summary>
        /// Raised when a slot's monster is drawn by a new object because its player chose another
        /// monster: the slot, the old view (about to be destroyed) and the new one.
        /// </summary>
        public event Action<int, MonsterView, MonsterView> MonsterReplaced;

        /// <summary>The player's colour each slot is drawn in, after clashes are settled (see PlayerColors).</summary>
        public int ColourOf(int slot)
        {
            return _colours[slot];
        }

        /// <summary>
        /// Applies a packed look (colour, hat, dance, monster) to a slot. A different monster swaps
        /// the slot's drawing for that monster; every slot's colour is then settled again, so no two
        /// players wear the same one (2026-11-28 improvements, phase 3).
        /// </summary>
        public void SetLook(int slot, int packed)
        {
            if (_looks[slot] == packed)
            {
                return;
            }

            _looks[slot] = packed;
            ApplyLooks();
        }

        /// <summary>
        /// Forgets the look of a seat past the first two that nobody holds now, so it asks for no
        /// colour (story 047): a player who left a room of four, or the last game's third monster,
        /// must not keep its colour from someone playing now.
        /// </summary>
        public void ClearLook(int slot)
        {
            if (slot < GameSimulation.MonsterCount || _looks[slot] < 0)
            {
                return;
            }

            _looks[slot] = -1;
            ApplyLooks();
        }

        /// <summary>Paints the players' colours from the colour-blind set, or the plain one.</summary>
        public void SetAssistedColours(bool assisted)
        {
            if (_assistedColours == assisted)
            {
                return;
            }

            _assistedColours = assisted;
            ApplyLooks();
        }

        /// <summary>Raised after the slots' colours or monsters change, for the screens that wear them.</summary>
        public event Action LooksChanged;

        void ApplyLooks()
        {
            // Each monster asks for its own colour; a second of the same monster gets the next free one.
            // A slot nobody plays (no look, past the two that stand in the city between games) asks for
            // none: with four monsters every colour is some monster's own (story 047), and a hidden
            // Joreumi in slot 2 would otherwise keep yellow from a second Todol in a game of two.
            for (int slot = 0; slot < _looks.Length; slot++)
            {
                bool unplayed = _looks[slot] < 0 && slot >= GameSimulation.MonsterCount;
                int look = _looks[slot] >= 0 ? _looks[slot] : (slot == 0 ? 0 : slot == 1 ? IdleOpponentLook : NetProtocol.PackLook(0, 0, 0, slot % NetProtocol.LookCharacterCount));
                _preferred[slot] = unplayed ? PlayerColors.None : PlayerColors.OwnColourOf(NetProtocol.CharacterOf(look));
            }

            PlayerColors.Assign(_preferred, _colours);
            for (int slot = 0; slot < _looks.Length; slot++)
            {
                int look = _looks[slot] >= 0 ? _looks[slot] : (slot == 0 ? 0 : slot == 1 ? IdleOpponentLook : NetProtocol.PackLook(slot, 0, 0, slot % NetProtocol.LookCharacterCount));
                NetProtocol.UnpackLook(look, out int _, out int hat, out int dance, out int character);
                if (Monsters[slot].Character != character)
                {
                    ReplaceMonster(slot, character);
                }

                Monsters[slot].ApplyLook(_colours[slot], hat, dance, _assistedColours);
            }

            LooksChanged?.Invoke();
        }

        /// <summary>Draws a slot with another monster: a new object from that monster's prefab takes the old one's place.</summary>
        void ReplaceMonster(int slot, int character)
        {
            if (CharacterPrefabs == null || character < 0 || character >= CharacterPrefabs.Length || CharacterPrefabs[character] == null)
            {
                return;
            }

            MonsterView old = Monsters[slot];
            MonsterView fresh = Instantiate(CharacterPrefabs[character], old.transform.parent);
            fresh.name = old.name;
            fresh.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
            fresh.SetScale(Config.MonsterScale);
            fresh.SetLocalPlayer(InSession && slot == LocalSlot);
            fresh.gameObject.SetActive(old.gameObject.activeSelf);

            // The array is shared with the city (traffic, balloons), which see the new one at once.
            Monsters[slot] = fresh;
            if (Preview != null && Preview.Target == old)
            {
                Preview.Target = fresh;
            }

            int aimIndex = LocalInput.AimBodies.IndexOf(old.Hitbox);
            if (aimIndex >= 0)
            {
                LocalInput.AimBodies[aimIndex] = fresh.Hitbox;
            }

            MonsterReplaced?.Invoke(slot, old, fresh);
            Destroy(old.gameObject);
        }

        /// <summary>
        /// The look the first monster wears on the menu: the local player's choice. The second monster
        /// on the menu is the other one, so the two in the city are never the same monster.
        /// </summary>
        public void SetMenuLook(int packed)
        {
            _menuLook = packed;
            if (!InSession)
            {
                SetLook(0, packed);
                SetLook(1, IdleLookBeside(packed));
            }
        }

        /// <summary>The monster that stands opposite the player's between games: whichever the player is not.</summary>
        static int IdleLookBeside(int menuLook)
        {
            int other = NetProtocol.CharacterOf(menuLook) == 1 ? 0 : 1;
            return NetProtocol.PackLook(0, 0, 0, other);
        }

        /// <summary>While true, the first monster dances so the player can see their choice.</summary>
        public void SetPreviewing(bool previewing)
        {
            _previewing = previewing;
        }

        float _emoteUntil;

        /// <summary>
        /// The home screen's emote (story 049): the player's monster dances its victory dance for a
        /// moment, on its podium. Only between games.
        /// </summary>
        public void PlayEmote(float seconds)
        {
            _emoteUntil = Time.unscaledTime + seconds;
        }

        /// <summary>True while an emote is playing.</summary>
        public bool Emoting => !InSession && Time.unscaledTime < _emoteUntil;

        /// <summary>Marks one building as the grab target and clears every other mark; -1 for none.</summary>
        public void HighlightBuilding(int building)
        {
            MarkBuildings(null, building);
        }

        /// <summary>
        /// Outlines the buildings the local player could pull up from where they stand, and marks the
        /// one a grab would take right now more strongly. Every building not named loses its mark.
        /// </summary>
        /// <param name="inReach">The buildings within reach, or null for none.</param>
        /// <param name="target">The building a grab would take, or -1.</param>
        public void MarkBuildings(IReadOnlyList<int> inReach, int target)
        {
            if (!HasMap)
            {
                return;
            }

            int count = inReach != null ? inReach.Count : 0;
            if (target == _highlighted && SameMarks(inReach, count, target))
            {
                return;
            }

            foreach (int building in _marked)
            {
                _buildings[building].SetMark(BuildingMark.None);
            }

            _marked.Clear();
            for (int i = 0; i < count; i++)
            {
                if (inReach[i] != target)
                {
                    _buildings[inReach[i]].SetMark(BuildingMark.InReach);
                    _marked.Add(inReach[i]);
                }
            }

            _highlighted = target;
            if (target >= 0)
            {
                _buildings[target].SetMark(BuildingMark.Target);
                _marked.Add(target);
            }
        }

        /// <summary>True when the buildings asked for are exactly the ones already marked.</summary>
        bool SameMarks(IReadOnlyList<int> inReach, int count, int target)
        {
            int wanted = 0;
            for (int i = 0; i < count; i++)
            {
                if (inReach[i] == target)
                {
                    continue;
                }

                wanted++;
                if (_buildings[inReach[i]].Mark != BuildingMark.InReach)
                {
                    return false;
                }
            }

            return _marked.Count == wanted + (target >= 0 ? 1 : 0);
        }

        /// <summary>Raised for every gameplay event, for audio, effects and UI.</summary>
        public event Action<SimEvent> EventRaised;

        /// <summary>Landing speeds that count as a hop and as a heavy fall, for how hard the body squashes.</summary>
        public float LightLandingSpeed = 8f;
        public float HeavyLandingSpeed = 34f;

        /// <summary>True between session start and end.</summary>
        public bool InSession { get; private set; }

        /// <summary>The slot this machine controls.</summary>
        public int LocalSlot { get; private set; }

        /// <summary>The most recently received state.</summary>
        public Snapshot Latest => _latest;

        /// <summary>
        /// The moment drawn this frame: on a client, blended between the states the host sent. The city
        /// defence's tanks are drawn from it on a client (story 073).
        /// </summary>
        public Snapshot DrawnFrame { get; private set; }

        /// <summary>True once at least one state has arrived for this session.</summary>
        public bool HasSnapshot => _hasSnapshot;

        /// <summary>Ground position of the local monster as drawn.</summary>
        public Vector2 LocalMonsterPosition => Monsters[LocalSlot].Position;

        /// <summary>Story 114: whom the view follows once the local monster is down in a game of three or four.</summary>
        public Spectating Spectate { get; } = new Spectating();

        /// <summary>The monster the view follows: the local one, or the one watched while it is down (story 114).</summary>
        public int CameraSlot => Spectate.Active ? Spectate.Watched : LocalSlot;

        /// <summary>Number of buildings currently in the air, as drawn.</summary>
        public int ActiveThrowCount => _throws.Count;

        /// <summary>What each monster has done in the round so far, counted from the events shown here.</summary>
        public MatchStats Stats { get; } = new MatchStats();

        /// <summary>True while the monsters are held still for a moment after a hit.</summary>
        public bool HitStopActive => _hitStop > 0f;

        /// <summary>How many hit stops have been started. For tests.</summary>
        public int HitStopsPlayed { get; private set; }

        /// <summary>The length asked for by the latest hit stop, in seconds. For tests.</summary>
        public float LastHitStopSeconds { get; private set; }

        /// <summary>The arena's building slots.</summary>
        public BuildingPlacement[] Layout => _layout;

        /// <summary>The drawn object of a building; none while no map is loaded.</summary>
        public BuildingView BuildingAt(int building)
        {
            return building >= 0 && building < _buildings.Length ? _buildings[building] : null;
        }

        /// <summary>True while a map's world is there to draw a round in (story 118).</summary>
        public bool HasMap { get; private set; }

        /// <summary>True while a round is on this screen: a session, its state, and the map it is played on.</summary>
        public bool MatchShown => InSession && _hasSnapshot && HasMap;

        /// <summary>How much of the map's introduction (story 126) is left on this screen, in seconds; 0 when none is on.</summary>
        public float MapIntroLeft => _mapIntroLeft;

        /// <summary>The introduction's picture on this screen now.</summary>
        public MapIntroShot MapIntroShot => MapIntro.ShotAt(_mapIntroLeft, Config, IntroShowsWheel);

        /// <summary>How far this screen's clock for the introduction may run from the host's word, in seconds.</summary>
        const float MapIntroLead = 0.1f;

        /// <summary>How far past the wheel's rim its own body is taken to end, when looking for a side to film it from, in metres.</summary>
        const float WheelClearMetres = 4f;

        float _mapIntroLeft;
        int _introSide = -1;
        readonly Vector2[] _introSides = new Vector2[MapIntro.SideCount];

        /// <summary>True on a map whose Ferris wheel is there to show.</summary>
        bool IntroShowsWheel => _hasSnapshot && _latest.Wheel != WheelPhase.Gone;

        /// <summary>
        /// The map's introduction (story 126), while this screen's clock says it runs: the turn round the city, then
        /// the Ferris wheel from the first of its sides with nothing in the way. With motion reduced both are stills.
        /// </summary>
        /// <returns>True while the introduction has the camera.</returns>
        bool ShowMapIntro(float deltaTime)
        {
            if (_mapIntroLeft <= 0f || City == null)
            {
                _introSide = -1;
                return false;
            }

            bool wheel = IntroShowsWheel;
            bool still = SkylineSquabble.UI.SignMotion.Reduced;
            Vector2 home = WheelState.HomeOf(Config);
            if (MapIntro.ShotAt(_mapIntroLeft, Config, wheel) == MapIntroShot.City)
            {
                float turned = still ? 1f : MapIntro.CityProgress(_mapIntroLeft, Config, wheel);
                Vector3 eye = MapIntro.CityEye(turned, MapIntro.CityEndDegrees(home, wheel), Config);
                CameraRig.ShowIntro(eye, new Vector3(0f, Config.MapIntroLookHeight, 0f), CameraRig.IntroCityFov, deltaTime);
                return true;
            }

            var axle = new Vector3(home.x, City.WheelStandPosition.y, home.y);
            if (_introSide < 0)
            {
                MapIntro.GimmickSides(home, WheelState.PlaneOf(Config), _introSides);
                _introSide = GameCamera.ClearestSide(axle, _introSides, Config.WheelRadius + WheelClearMetres, Config.MapIntroGimmickDistance, Config.MapIntroGimmickLift);
            }

            float shown = still ? 0f : MapIntro.GimmickProgress(_mapIntroLeft, Config);
            CameraRig.ShowIntro(MapIntro.GimmickEye(axle, _introSides[_introSide], shown, Config), axle + (Vector3.down * CameraRig.IntroGimmickLookDrop), CameraRig.IntroGimmickFov, deltaTime);
            return true;
        }

        /// <summary>Raised when a map has been attached or let go; <see cref="City"/> is the new one, or null.</summary>
        public event Action MapChanged;

        /// <summary>
        /// Takes a map's world in (story 118): builds it, and draws its buildings from now on. Every building stands,
        /// as at the start of a round.
        /// </summary>
        public void AttachMap(CityRuntime city)
        {
            if (HasMap)
            {
                DetachMap();
            }

            City = city;

            // One array of monsters for the whole scene: a slot redrawn with another monster is seen by the city too.
            city.Monsters = Monsters;
            _buildings = city.Build();
            HasMap = true;
            ForgetBuildingsDrawn();
            MapChanged?.Invoke();
        }

        /// <summary>Lets the map go (story 118): nothing of it is drawn or asked after until another is attached.</summary>
        public void DetachMap()
        {
            if (!HasMap)
            {
                return;
            }

            ForgetBuildingsDrawn();
            HasMap = false;
            _buildings = NoBuildings;
            City = null;
            MapChanged?.Invoke();
        }

        static readonly BuildingView[] NoBuildings = new BuildingView[0];

        /// <summary>No building is marked, carried or in flight: what was drawn of them belonged to the map before.</summary>
        void ForgetBuildingsDrawn()
        {
            ClearThrows();
            _marked.Clear();
            _highlighted = -1;
            if (_carrierOf != null)
            {
                System.Array.Fill(_carrierOf, -1);
            }
        }

        /// <summary>True while a building stands in its slot.</summary>
        public bool IsStanding(int building)
        {
            return _standing[building];
        }

        /// <summary>True while the ring of the aim's preview is drawn. For tests.</summary>
        public bool AimRingShown => _aimRing != null && _aimRing.gameObject.activeSelf;

        /// <summary>Where the ring of the aim's preview lies. For tests.</summary>
        public Vector3 AimRingPlace => _aimRing.transform.position;

        /// <summary>How many dots the line of the aim's preview has. For tests.</summary>
        public int AimDotCount => TrajectoryDots;

        /// <summary>How many of the dots of the aim's preview are drawn. For tests.</summary>
        public int AimDotsShown
        {
            get
            {
                int shown = 0;
                foreach (MeshRenderer dot in _trajectory)
                {
                    shown += dot != null && dot.gameObject.activeSelf ? 1 : 0;
                }

                return shown;
            }
        }

        void Awake()
        {
            // Stronger than Earth gravity, so thrown cars and beaten monsters fall with weight at this scale.
            Physics.gravity = new Vector3(0f, PhysicsGravity, 0f);
            _block = new MaterialPropertyBlock();
            _layout = Config.BuildLayout();
            _blockers = Config.BuildSolidBlockers();

            // A full room has four monsters; the scene holds two, and the others are made here, hidden
            // until a game of three or four needs them.
            if (Monsters.Length < MaxSlots && CharacterPrefabs != null && CharacterPrefabs.Length > 0)
            {
                var all = new MonsterView[MaxSlots];
                Monsters.CopyTo(all, 0);
                for (int slot = Monsters.Length; slot < MaxSlots; slot++)
                {
                    MonsterView extra = Instantiate(CharacterPrefabs[slot % CharacterPrefabs.Length], Monsters[0].transform.parent);
                    extra.name = "Monster_" + slot;
                    extra.gameObject.SetActive(false);
                    all[slot] = extra;
                }

                Monsters = all;
            }

            foreach (MonsterView monster in Monsters)
            {
                monster.SetScale(Config.MonsterScale);
            }

            _standing = new bool[_layout.Length];
            _carrierOf = new int[_layout.Length];
            System.Array.Fill(_carrierOf, -1);
            SetAllStanding();
            _buildings = NoBuildings;
            if (City != null)
            {
                // The training ground's city is part of its scene.
                AttachMap(City);
            }
            else if (CameraRig.Sky != null && CameraRig.Sky.TryGetComponent(out MeshFilter sky) && sky.sharedMesh == null)
            {
                // The menu's scene has no city (story 118): its sky is made here, and a round's map leaves it alone.
                sky.sharedMesh = CityRuntime.SkyMesh(Config.CitySeed);
            }

            _latest = CreateIdleSnapshot();

            _aimRing = Instantiate(RingPrefab, transform);
            _aimRing.gameObject.SetActive(false);
            for (int i = 0; i < _trajectory.Length; i++)
            {
                _trajectory[i] = Instantiate(DotPrefab, transform);
                _trajectory[i].gameObject.SetActive(false);
            }

            if (AimMaterial != null)
            {
                _aimRing.sharedMaterial = AimMaterial;
                foreach (MeshRenderer dot in _trajectory)
                {
                    dot.sharedMaterial = AimMaterial;
                }
            }
        }

        /// <summary>Prepares drawing for a new session.</summary>
        public void BeginSession(int localSlot, bool isAuthority)
        {
            LocalSlot = localSlot;
            _isAuthority = isAuthority;
            InSession = true;
            EndHitStop();
            Stats.Reset();
            _hasSnapshot = false;
            _hasPrediction = false;
            _buffer.Clear();
            _clock.Reset();
            StarvedFrames = 0;
            ClearThrows();
            SetAllStanding();
            _latest = CreateIdleSnapshot();
            _awaitingFacing = true;
            Spectate.Forget();
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                Monsters[slot].SetLocalPlayer(slot == localSlot);
            }

            // A throw's aim passes the rest of the city but stops on the other monsters and, as the rules have them,
            // on standing buildings (story 101).
            LocalInput.StandingBuildingRay = RaycastStandingBuildings;
            LocalInput.AimBodies.Clear();
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                if (slot != localSlot && Monsters[slot].Hitbox != null)
                {
                    LocalInput.AimBodies.Add(Monsters[slot].Hitbox);
                }
            }
        }

        /// <summary>
        /// The seat this machine plays moved (a room closes up its empty seats when a game starts):
        /// the drawing follows it.
        /// </summary>
        public void MoveLocalSlot(int localSlot)
        {
            LocalSlot = localSlot;
            _hasPrediction = false;
            Spectate.Forget();
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                Monsters[slot].SetLocalPlayer(slot == localSlot);
            }

            LocalInput.AimBodies.Clear();
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                if (slot != localSlot && Monsters[slot].Hitbox != null)
                {
                    LocalInput.AimBodies.Add(Monsters[slot].Hitbox);
                }
            }
        }

        /// <summary>A room back in its lobby: nothing of the last game is drawn, and the city waits as between games.</summary>
        public void ReturnToLobby()
        {
            EndHitStop();
            _hasSnapshot = false;
            _hasPrediction = false;
            _buffer.Clear();
            _clock.Reset();
            ClearThrows();
            SetAllStanding();
            _latest = CreateIdleSnapshot();
            foreach (MonsterView monster in Monsters)
            {
                monster.SetCelebrating(false);
            }
        }

        /// <summary>Returns to the idle city.</summary>
        public void EndSession()
        {
            InSession = false;
            LocalInput.AimPastBuildings = false;
            LocalInput.RideHeading = Vector2.zero;
            LocalInput.AimBodies.Clear();
            EndHitStop();
            _hasSnapshot = false;
            _hasPrediction = false;
            _buffer.Clear();
            _clock.Reset();
            StarvedFrames = 0;
            ClearThrows();
            SetAllStanding();
            _latest = CreateIdleSnapshot();
            foreach (MonsterView monster in Monsters)
            {
                monster.SetCelebrating(false);
                monster.SetLocalPlayer(false);
            }

            _aimRing.gameObject.SetActive(false);
            HideTrajectory();
            SetLook(0, _menuLook);
            SetLook(1, IdleLookBeside(_menuLook));
        }

        /// <summary>Host path: the state is exact, so no interpolation delay.</summary>
        public void ApplyAuthoritativeSnapshot(in Snapshot snapshot)
        {
            // A session that is being torn down can still send a last state after the menu is back.
            // Taken, it left the menu showing the end of the match: a beaten monster lying where it
            // fell, which is what the dress-up window then filmed (story 031).
            if (!InSession)
            {
                return;
            }

            _latest = snapshot;
            _hasSnapshot = true;
            TakeHandTime(in snapshot);
        }

        /// <summary>Client path: buffers for interpolation and drops stale or reordered packets.</summary>
        public void ApplyRemoteSnapshot(in Snapshot snapshot)
        {
            if (!InSession || (_hasSnapshot && snapshot.Sequence <= _latest.Sequence))
            {
                return;
            }

            _latest = snapshot;
            _hasSnapshot = true;
            TakeHandTime(in snapshot);
            if (_buffer.Count == BufferCapacity)
            {
                _buffer.RemoveAt(0);
            }

            double now = Time.unscaledTimeAsDouble;
            _clock.Observe(snapshot.HostTime, now);
            _buffer.Add(new TimedSnapshot { Time = snapshot.HostTime, Arrival = now, Value = snapshot });
        }

        /// <summary>Stands the two monsters facing each other for a cutscene. Only outside a session.</summary>
        public void PoseForCutscene(Vector2 first, Vector2 second)
        {
            if (InSession)
            {
                return;
            }

            _latest = CreateIdleSnapshot();
            _latest.Monster0.Position = first;
            _latest.Monster0.Facing = (second - first).normalized;
            _latest.Monster1.Position = second;
            _latest.Monster1.Facing = (first - second).normalized;
        }

        /// <summary>Puts the monsters back where they wait between sessions.</summary>
        public void RestoreIdlePose()
        {
            if (!InSession)
            {
                _latest = CreateIdleSnapshot();
            }
        }

        /// <summary>Client path: nothing of the local monster is foreseen now (a countdown, a ride on the wheel): it is drawn as the others are.</summary>
        public void ClearPredictedLocal()
        {
            _hasPrediction = false;
            _pull = null;
            _dash = null;
            _throw = null;
        }

        /// <summary>
        /// Client path: the local monster's own pull as this machine foresees it (story 117), and the moment of the
        /// prediction's clock this frame is drawn for. The ring round the crosshair and the building coming up are
        /// drawn from it, every frame; the host's word of the pull came a round trip late, thirty times a second.
        /// </summary>
        public void SetPredictedPull(PullForecast pull, double now)
        {
            _pull = pull;
            _pullNow = now;
        }

        PullForecast _pull;
        double _pullNow;

        /// <summary>
        /// Client path: the local monster's own dash as this machine foresees it (story 117): its cooldown on this
        /// machine's clock, every frame, and the dash drawn for as long as it lasts here.
        /// </summary>
        public void SetPredictedDash(DashForecast dash, double now)
        {
            _dash = dash;
            _dashNow = now;
        }

        DashForecast _dash;
        double _dashNow;

        /// <summary>
        /// Client path: the local monster's own throw as this machine foresees it (story 117): the building out of
        /// its hand from the press, and the throw's recovery on this machine's clock.
        /// </summary>
        public void SetPredictedThrow(ThrowForecast thrown, double now)
        {
            _throw = thrown;
            _throwNow = now;
        }

        ThrowForecast _throw;
        double _throwNow;

        /// <summary>Puts what this machine foresees of its own monster's throw, dash and pull into a state from the host.</summary>
        void Foresee(ref MonsterSnapshot mine)
        {
            _throw?.Apply(ref mine, _throwNow);
            if (_dash != null)
            {
                _dash.Apply(ref mine, _predictedDashing, _dashNow);
            }
            else
            {
                mine.Dashing |= _predictedDashing;
            }

            _pull?.Apply(ref mine, _pullNow);
        }

        readonly HandClock _hand = new HandClock();

        /// <summary>
        /// How long the local monster has held the weapon or tank in its hand, in seconds, on this machine's own
        /// clock (story 117): the HUD's time ring reads it. The host's count comes in tenths of a second.
        /// </summary>
        public float LocalHandSeconds => _hand.Seconds;

        void TakeHandTime(in Snapshot snapshot)
        {
            if (LocalSlot < 0 || LocalSlot >= DrawnCount(in snapshot))
            {
                _hand.Take(false, 0f);
                return;
            }

            MonsterSnapshot mine = snapshot.Monster(LocalSlot);
            _hand.Take(mine.HeldTank != MonsterState.NoTank || mine.Weapon != MonsterState.NoItem, mine.HandSeconds);
        }

        /// <summary>
        /// The newest state from the host with what this machine foresees of its own monster's pull and dash put in
        /// (story 117): the HUD reads this. On the host, and with nothing foreseen, it is the newest state.
        /// </summary>
        public Snapshot LatestForeseen
        {
            get
            {
                if ((_pull == null && _dash == null && _throw == null) || !_hasPrediction || _isAuthority || LocalSlot >= DrawnCount(in _latest))
                {
                    return _latest;
                }

                Snapshot shown = _latest;
                MonsterSnapshot mine = shown.Monster(LocalSlot);
                Foresee(ref mine);
                shown.SetMonster(LocalSlot, in mine);
                return shown;
            }
        }

        /// <summary>
        /// Client path: the local monster as this machine foresees it (story 105): where it is, the way it
        /// faces, how high it has jumped and whether it is dashing. Drawn at once: waiting for the host to send
        /// them back showed a turn or a jump a round trip and the drawing delay late.
        /// </summary>
        public void SetPredictedLocal(Vector2 position, Vector2 facing, float height, bool dashing)
        {
            _predicted = position;
            _predictedFacing = facing;
            _predictedHeight = height;
            _predictedDashing = dashing;
            _hasPrediction = true;
        }

        Vector2 _predictedFacing;
        float _predictedHeight;
        bool _predictedDashing;

        /// <summary>How long the host's word on something already shown here is waited for, in seconds; after that it is shown as new.</summary>
        const float ForeseenSeconds = 1f;

        int _foreseenJumps;
        int _foreseenLandings;
        int _foreseenSlaps;
        int _foreseenPulls;
        int _foreseenPullEnds;
        int _foreseenHammers;
        int _foreseenDashes;
        float _foreseenHammerUntil;
        float _foreseenDashUntil;
        float _foreseenJumpUntil;
        float _foreseenLandingUntil;
        float _foreseenSlapUntil;
        float _foreseenPullUntil;
        float _foreseenPullEndUntil;

        /// <summary>
        /// Client path: true while the end of a pull has been shown here (the key let go, or the pull rolled back) and
        /// the host's own word of it is still awaited: that word, when it comes, is of this end and no new one.
        /// </summary>
        public bool AwaitsForeseenPullEnd => _foreseenPullEnds > 0 && Time.unscaledTime <= _foreseenPullEndUntil;

        /// <summary>
        /// Client path: a jump or a landing of the local monster that this machine foresaw, or its dash, or the start
        /// or the end of its pull (story 117). It is shown and heard now; the host's own word of it, when it comes, is
        /// not shown a second time.
        /// </summary>
        public void ApplyForeseenEvent(SimEvent simEvent)
        {
            if (!InSession || simEvent.Monster != LocalSlot)
            {
                return;
            }

            float until = Time.unscaledTime + ForeseenSeconds;
            if (simEvent.Kind == SimEventKind.Jumped)
            {
                _foreseenJumps = Time.unscaledTime > _foreseenJumpUntil ? 1 : _foreseenJumps + 1;
                _foreseenJumpUntil = until;
            }
            else if (simEvent.Kind == SimEventKind.Landed)
            {
                _foreseenLandings = Time.unscaledTime > _foreseenLandingUntil ? 1 : _foreseenLandings + 1;
                _foreseenLandingUntil = until;
                Monsters[LocalSlot].PlayLand(Mathf.InverseLerp(LightLandingSpeed, HeavyLandingSpeed, simEvent.Value));
            }
            else if (simEvent.Kind == SimEventKind.GrabStarted)
            {
                _foreseenPulls = Time.unscaledTime > _foreseenPullUntil ? 1 : _foreseenPulls + 1;
                _foreseenPullUntil = until;
            }
            else if (simEvent.Kind == SimEventKind.GrabCancelled)
            {
                _foreseenPullEnds = Time.unscaledTime > _foreseenPullEndUntil ? 1 : _foreseenPullEnds + 1;
                _foreseenPullEndUntil = until;
            }
            else if (simEvent.Kind == SimEventKind.Dashed)
            {
                _foreseenDashes = Time.unscaledTime > _foreseenDashUntil ? 1 : _foreseenDashes + 1;
                _foreseenDashUntil = until;
            }
            else
            {
                return;
            }

            EventRaised?.Invoke(simEvent);
        }

        /// <summary>Client path: the local monster's arm swings at the press of the slap; the host's word of the slap does not start it again.</summary>
        public void ForeseeSlap()
        {
            if (!InSession)
            {
                return;
            }

            _foreseenSlaps = Time.unscaledTime > _foreseenSlapUntil ? 1 : _foreseenSlaps + 1;
            _foreseenSlapUntil = Time.unscaledTime + ForeseenSeconds;
            Monsters[LocalSlot].PlaySlap();
        }

        /// <summary>
        /// Client path: the hammer swings at the press (story 117); whether it hit, its bonk and the wear are the
        /// host's to say. The host's word of the swing does not swing it a second time.
        /// </summary>
        public void ForeseeHammer()
        {
            if (!InSession)
            {
                return;
            }

            _foreseenHammers = Time.unscaledTime > _foreseenHammerUntil ? 1 : _foreseenHammers + 1;
            _foreseenHammerUntil = Time.unscaledTime + ForeseenSeconds;
            Monsters[LocalSlot].PlayHammer();
        }

        /// <summary>
        /// Client path: the water gun squirts at the press (story 117), along the path the rules will give it from
        /// where this machine has its monster. What it hits is the host's to say.
        /// </summary>
        /// <param name="lead">How long the host's word of the shot takes to come, in seconds: the stream is drawn that much longer, so it ends where and when the host's splash does.</param>
        public void ForeseeWater(in FlightPath path, float lead)
        {
            if (InSession && HeldWeapons != null)
            {
                HeldWeapons.ForeseeWater(LocalSlot, in path, lead);
            }
        }

        /// <summary>
        /// Client path: the building in hand is thrown at the press (story 117): it leaves the hand and flies along
        /// the path the rules will give it from where this machine has its monster, and the throw is seen and heard
        /// now. The host's word of the throw then gives this flight its name and its end; where it lands and what it
        /// hits are the host's to say.
        /// </summary>
        /// <param name="lead">How long the host's word of the throw takes to come, in seconds: the flight is drawn that much longer, so it comes down when the host's landing does.</param>
        public void ForeseeThrow(int building, BuildingSize size, in FlightPath path, float lead)
        {
            if (!InSession || building < 0 || building >= _buildings.Length || IsFlying(building))
            {
                return;
            }

            var simEvent = new SimEvent
            {
                Kind = SimEventKind.ThrowStarted,
                Monster = (sbyte)LocalSlot,
                Other = -1,
                Building = (short)building,
                Size = (byte)size,
                A = path.Origin,
                B = path.Target,
                Value = path.Duration + Mathf.Max(0f, lead),
                Value2 = path.OriginHeight,
                Value3 = path.ArcHeight,
                Value4 = path.EndHeight
            };
            ActiveThrow flight = AddThrow(in simEvent);
            flight.Foreseen = true;
            flight.ForeseenUntil = Time.unscaledTime + ForeseenSeconds;
            ForeseenThrows++;
            Monsters[LocalSlot].PlayThrow();
            EventRaised?.Invoke(simEvent);
        }

        /// <summary>How many throws were shown at the press. For tests and measuring.</summary>
        public int ForeseenThrows { get; private set; }

        /// <summary>How many of them the host's word then named. For tests and measuring.</summary>
        public int ForeseenThrowsNamed { get; private set; }

        /// <summary>Client path: the host did not throw what was thrown here: the flight shown is taken back.</summary>
        public void ForgetForeseenThrow()
        {
            for (int i = _throws.Count - 1; i >= 0; i--)
            {
                if (_throws[i].Foreseen)
                {
                    Release(_throws[i]);
                    _throws.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// The host's word of a throw already flying here: the flight takes its name, by which its landing is told,
        /// and its end. It goes on from where it is drawn and comes down when the host's does.
        /// </summary>
        bool NameForeseenThrow(in SimEvent simEvent)
        {
            foreach (ActiveThrow flight in _throws)
            {
                if (!flight.Foreseen || flight.Building != simEvent.Building)
                {
                    continue;
                }

                float done = flight.Duration > 0f ? Mathf.Clamp01(flight.Elapsed / flight.Duration) : 1f;
                flight.Foreseen = false;
                flight.Id = simEvent.ThrowId;
                flight.Target = simEvent.B;
                flight.ArcHeight = simEvent.Value3;
                flight.EndHeight = simEvent.Value4;
                flight.Duration = simEvent.Value / Mathf.Max(0.05f, 1f - done);
                flight.Elapsed = done * flight.Duration;
                flight.Marker.transform.position = new Vector3(simEvent.B.x, 0.2f, simEvent.B.y);
                ForeseenThrowsNamed++;
                return true;
            }

            return false;
        }

        /// <summary>Client path: the host disagreed with what was foreseen, so whatever it says next is shown.</summary>
        public void ForgetForeseen()
        {
            _foreseenJumps = 0;
            _foreseenLandings = 0;
        }

        /// <summary>Client path: the host never started the pull foreseen here, so its word of the next one is shown.</summary>
        public void ForgetForeseenPull()
        {
            _foreseenPulls = 0;
        }

        /// <summary>True, once, when the host's word of something is of what this machine has already shown.</summary>
        static bool TakeForeseen(ref int count, float until)
        {
            if (count <= 0 || Time.unscaledTime > until)
            {
                count = 0;
                return false;
            }

            count--;
            return true;
        }

        /// <summary>Applies the static part of the movement rules to a predicted position.</summary>
        public void ResolveLocalCollisions(ref Vector2 position)
        {
            _isStandingAt ??= IsStanding;
            bool wheelOnStand = !HasSnapshot || _latest.Wheel == WheelPhase.OnStand;
            position = MovementRules.PushOutOfSolids(Config, position, _layout, _isStandingAt, _blockers, wheelOnStand);
            position = MovementRules.ClampToArena(Config, position);
        }

        System.Func<int, bool> _isStandingAt;

        /// <summary>Where a ray first meets a standing building's box as the rules have it (story 101), within the distance.</summary>
        bool RaycastStandingBuildings(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
        {
            _isStandingAt ??= IsStanding;
            distance = maxDistance;
            return _layout != null && FlightBlocking.Raycast(origin, direction, maxDistance, _layout, Config, _isStandingAt, out distance);
        }

        /// <summary>Applies one gameplay event to the drawn world.</summary>
        public void ApplyEvent(SimEvent simEvent)
        {
            // Like a late state, a late event belongs to a match that is already over here.
            if (!InSession)
            {
                return;
            }

            // What a client foresaw of its own monster has been shown already (ApplyForeseenEvent, ForeseeSlap).
            bool mine = !_isAuthority && _hasPrediction && simEvent.Monster == LocalSlot;
            if (mine && ((simEvent.Kind == SimEventKind.Jumped && TakeForeseen(ref _foreseenJumps, _foreseenJumpUntil))
                || (simEvent.Kind == SimEventKind.Landed && TakeForeseen(ref _foreseenLandings, _foreseenLandingUntil))
                || (simEvent.Kind == SimEventKind.Dashed && TakeForeseen(ref _foreseenDashes, _foreseenDashUntil))
                || (simEvent.Kind == SimEventKind.GrabStarted && TakeForeseen(ref _foreseenPulls, _foreseenPullUntil))
                || (simEvent.Kind == SimEventKind.GrabCancelled && TakeForeseen(ref _foreseenPullEnds, _foreseenPullEndUntil))))
            {
                return;
            }

            if (mine && simEvent.Kind == SimEventKind.ThrowStarted && NameForeseenThrow(in simEvent))
            {
                return;
            }

            switch (simEvent.Kind)
            {
                case SimEventKind.ThrowStarted:
                    // A machine still loading the map (story 118) has no building to fly.
                    if (HasMap)
                    {
                        AddThrow(in simEvent);
                    }

                    Monsters[simEvent.Monster].PlayThrow();
                    break;

                case SimEventKind.Slapped:
                    if (!mine || !TakeForeseen(ref _foreseenSlaps, _foreseenSlapUntil))
                    {
                        Monsters[simEvent.Monster].PlaySlap();
                    }

                    // The body faces the one slapped as the hand lands (story 121), and one that lands beyond the
                    // arm's reach lunges at it (story 109).
                    if (simEvent.Other >= 0 && simEvent.Other < Monsters.Length)
                    {
                        Monsters[simEvent.Monster].FaceAtOnce(Monsters[simEvent.Other].transform.position);
                        Monsters[simEvent.Monster].LungeAt(Monsters[simEvent.Other].transform.position, Config.SlapRange);
                    }

                    break;

                // A slap at nobody swings at the air (story 097).
                case SimEventKind.SlapMissed:
                    if (simEvent.Monster >= 0 && simEvent.Monster < Monsters.Length && (!mine || !TakeForeseen(ref _foreseenSlaps, _foreseenSlapUntil)))
                    {
                        Monsters[simEvent.Monster].PlaySlap();
                    }

                    break;

                // The hammer goes up over the head and comes down in front (story 095).
                case SimEventKind.WeaponSwung:
                    if (simEvent.Monster >= 0 && simEvent.Monster < Monsters.Length && (!mine || !TakeForeseen(ref _foreseenHammers, _foreseenHammerUntil)))
                    {
                        Monsters[simEvent.Monster].PlayHammer();
                    }

                    break;

                // A shot from the tank held overhead kicks the arms back (story 095).
                case SimEventKind.ShotFired:
                    if (simEvent.Monster >= 0 && simEvent.Monster < Monsters.Length)
                    {
                        Monsters[simEvent.Monster].PlayShoot();
                    }

                    break;

                case SimEventKind.ThrowLanded:
                    RemoveThrow(simEvent.ThrowId);
                    break;

                case SimEventKind.Grabbed:
                case SimEventKind.BuildingBroken:
                    _standing[simEvent.Building] = false;
                    break;

                case SimEventKind.BuildingRegrown:
                    _standing[simEvent.Building] = true;
                    break;

                // A tower too heavy for the grab only shudders (story 081).
                case SimEventKind.GrabRefused:
                    if (BuildingAt(simEvent.Building) != null)
                    {
                        _buildings[simEvent.Building].Shudder();
                    }

                    break;

                case SimEventKind.HazardHit:
                {
                    Spectate.NoteHit(simEvent.Monster, Spectating.Nobody, simEvent.Value2, LocalSlot);
                    Vector3 at = Monsters[simEvent.Monster].transform.position;
                    Monsters[simEvent.Monster].PlayHit(at - new Vector3(simEvent.B.x, at.y, simEvent.B.y), false);
                    break;
                }

                case SimEventKind.Landed:
                    Monsters[simEvent.Monster].PlayLand(Mathf.InverseLerp(LightLandingSpeed, HeavyLandingSpeed, simEvent.Value));
                    break;

                case SimEventKind.MonsterHit:
                {
                    // Who knocks the local monster out is the first one the view follows after (story 114).
                    Spectate.NoteHit(simEvent.Monster, simEvent.Other, simEvent.Value2, LocalSlot);

                    // Knocked away from whoever did it; a hit from nobody (the world) pushes it back.
                    MonsterView hurt = Monsters[simEvent.Monster];
                    Vector3 from = simEvent.Other >= 0 && simEvent.Other < Monsters.Length && simEvent.Other != simEvent.Monster
                        ? Monsters[simEvent.Other].transform.position
                        : hurt.transform.position + hurt.transform.forward;
                    // Water or a shell on hands that pull or hold only flashes: the hands keep at it (stories 095, 098).
                    HitKind kind = (HitKind)simEvent.Size;
                    hurt.PlayHit(hurt.transform.position - from, !((kind == HitKind.Water || kind == HitKind.Shell) && hurt.HandsBusy));

                    // Story 095: the eyes turn into an X, or a swirl for a heavy blow or a knockout.
                    hurt.ShowHitFace(HitFeel.FaceFor(kind, simEvent.Value2 <= 0f), simEvent.Value2 <= 0f);
                    break;
                }

                case SimEventKind.PhaseChanged:
                    if ((MatchPhase)simEvent.Value == MatchPhase.Countdown)
                    {
                        ClearThrows();
                        SetAllStanding();
                        _awaitingFacing = true;
                    }

                    break;
            }

            Stats.Handle(in simEvent);
            EventRaised?.Invoke(simEvent);
        }

        /// <summary>
        /// Holds both monsters still for a moment so a hit can be felt. Only the picture stops: the
        /// match itself keeps running, so an online opponent is never slowed down by it.
        /// </summary>
        public void HitStop(float seconds)
        {
            if (seconds <= 0f || !InSession)
            {
                return;
            }

            _hitStop = Mathf.Max(_hitStop, seconds);
            LastHitStopSeconds = seconds;
            HitStopsPlayed++;
        }

        void EndHitStop()
        {
            _hitStop = 0f;
            if (_holding)
            {
                _holding = false;
                foreach (MonsterView monster in Monsters)
                {
                    monster.Animator.speed = 1f;
                }
            }
        }

        /// <summary>
        /// False in a scene with no home screen (the training scene): the lobby is not loaded ahead
        /// there (story 053).
        /// </summary>
        public bool HasHome { get; set; } = true;

        void Update()
        {
            float deltaTime = Time.deltaTime;
            if (_homeStage == null && Preview != null && HomeStage.LobbyBaked && HasHome)
            {
                // The lobby takes a moment to load: it starts as soon as the game does.
                PrepareHomeStage();
                _homeStage.Prepare();
            }

            _hand.Advance(deltaTime);
            Snapshot frame = CurrentFrame();
            DrawnFrame = frame;
            int count = DrawnCount(in frame);
            ShowSlots(count);
            if (_hasPrediction && !_isAuthority && LocalSlot < DrawnCount(in _latest))
            {
                // A client's own monster is drawn from the host's newest state, not from the moment a little behind
                // it that the others are drawn at: what its own presses did shows that much sooner. Where it is,
                // the way it faces and its jump are this machine's own, foreseen (2026-12-06).
                MonsterSnapshot mine = _latest.Monster(LocalSlot);
                mine.Position = _predicted;
                mine.Facing = _predictedFacing;
                mine.Height = _predictedHeight;

                // Its dash and its pull too (story 117): the cooldown runs and the gauge fills on this machine's clock.
                Foresee(ref mine);

                frame.SetMonster(LocalSlot, in mine);
            }

            if (_awaitingFacing && InSession && _hasSnapshot && _latest.MatchPhase == MatchPhase.Countdown)
            {
                _awaitingFacing = false;
                int foe = NearestFoe(in _latest, LocalSlot);
                Vector2 toOpponent = foe >= 0 ? _latest.Monster(foe).Position - _latest.Monster(LocalSlot).Position : Vector2.up;
                LocalInput.ResetLook(Mathf.Atan2(toOpponent.x, toOpponent.y) * Mathf.Rad2Deg);
            }

            if (!InSession || frame.MatchPhase != MatchPhase.Fighting)
            {
                HighlightBuilding(-1);
            }

            // With a building or tank in hand the crosshair aims past the city to the ground, stopping only on the other
            // monsters and on standing buildings (story 101).
            LocalInput.AimPastBuildings = InSession && (frame.Monster(LocalSlot).Held != MonsterState.NoBuilding || frame.Monster(LocalSlot).HeldTank != MonsterState.NoTank);

            // With the water gun the crosshair's point is where the stream goes, high or low (story 112).
            LocalInput.AimStraight = InSession && frame.Monster(LocalSlot).Weapon == (int)GroundItemKind.WaterGun;

            // On the Ferris wheel the stick steers it like a car, on its own axes (2026-12-01).
            bool riding = InSession && frame.Wheel == WheelPhase.Ridden && frame.WheelRider == LocalSlot;
            LocalInput.RideHeading = riding ? new Vector2(Mathf.Cos(frame.WheelHeading), Mathf.Sin(frame.WheelHeading)) : Vector2.zero;

            float monsterDelta = deltaTime;
            if (_hitStop > 0f)
            {
                _hitStop -= Time.unscaledDeltaTime;
                if (!_holding)
                {
                    _holding = true;
                    for (int slot = 0; slot < count; slot++)
                    {
                        _held[slot] = frame.Monster(slot);
                    }

                    foreach (MonsterView monster in Monsters)
                    {
                        monster.Animator.speed = 0f;
                    }
                }

                // The monsters are drawn where they were when the hit landed.
                for (int slot = 0; slot < count; slot++)
                {
                    frame.SetMonster(slot, in _held[slot]);
                }

                monsterDelta = 0f;
            }
            else if (_holding)
            {
                EndHitStop();
            }

            bool finished = frame.MatchPhase == MatchPhase.Finished;
            for (int slot = 0; slot < count; slot++)
            {
                MonsterSnapshot state = frame.Monster(slot);
                Monsters[slot].Render(state, monsterDelta);
                Monsters[slot].SetCelebrating((finished && frame.Winner == slot) || (slot == 0 && (_previewing || Emoting) && !InSession));
                int watched = NearestFoe(in frame, slot);
                Monsters[slot].SetLookTarget(Monsters[watched >= 0 ? watched : (slot + 1) % count].FacePoint);
                UpdateReach(slot, state.Grabbing);
                if (state.GrabTank != MonsterState.NoTank && state.GrabTank < frame.TankCount)
                {
                    // Pulling a defence tank up (story 074): the arms reach for it.
                    Monsters[slot].SetReachTarget(true, frame.Tank(state.GrabTank).ToState().Position + Vector3.up);
                }
            }

            UpdateSpectating(in frame);
            UpdateAimTargets(in frame);

            UpdateCamera(in frame, deltaTime);
            UpdateThrows(deltaTime);
            UpdateBuildings(in frame, deltaTime);
            UpdateAimPreview(in frame);
        }

        /// <summary>
        /// Story 114: down in a game of three or four, the view follows another monster and the player's presses step
        /// through the standing ones. The monster followed has no aim body while the camera rides behind it, as the
        /// local one has none.
        /// </summary>
        void UpdateSpectating(in Snapshot frame)
        {
            int step = LocalInput.ConsumeWatchStep();
            if (InSession && _hasSnapshot)
            {
                Spectate.Update(in frame, LocalSlot, step);
            }
            else
            {
                Spectate.Forget();
            }

            LocalInput.Spectating = Spectate.Active;
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                Monsters[slot].SetFilmed(slot == Spectate.Watched);
            }
        }

        void UpdateReach(int slot, int grabbing)
        {
            if (grabbing == MonsterState.NoBuilding)
            {
                Monsters[slot].SetReachTarget(false, Vector3.zero);
                return;
            }

            Vector2 at = _layout[grabbing].Position;
            float height = Mathf.Min(Config.SpecOf(_layout[grabbing].Size).Height * 0.7f, MaximumReachHeight);
            Monsters[slot].SetReachTarget(true, new Vector3(at.x, height, at.y));
        }

        /// <summary>
        /// The opponents the aim assist may help with (story 072, which took lock-on away): each one
        /// standing, with the middle of its body, how wide it is, and whether a standing building or a
        /// structure stands between the camera and it. The nearest standing one is also the one the
        /// screen's marker and the map's red dot are about.
        /// </summary>
        void UpdateAimTargets(in Snapshot frame)
        {
            _foeSlot = NearestFoe(in frame, LocalSlot);
            List<AimTarget> targets = LocalInput.AimTargets;
            targets.Clear();
            if (!InSession || !_hasSnapshot || frame.MatchPhase != MatchPhase.Fighting || Spectate.Active)
            {
                return;
            }

            Vector3 eye = MainCamera.transform.position;
            int count = DrawnCount(in frame);
            for (int slot = 0; slot < count; slot++)
            {
                SphereCollider body = Monsters[slot].Hitbox;
                if (slot == LocalSlot || frame.Monster(slot).Health <= 0f || body == null || !body.enabled)
                {
                    continue;
                }

                Bounds bounds = body.bounds;
                targets.Add(new AimTarget { Slot = slot, Center = bounds.center, Radius = bounds.extents.x, Seen = InSight(eye, bounds.center, bounds.extents.x) });
            }
        }

        static readonly RaycastHit[] SightHits = new RaycastHit[16];

        /// <summary>True when nothing but monsters stands between the camera and a body: a building or a structure in the way hides it.</summary>
        static bool InSight(Vector3 eye, Vector3 center, float radius)
        {
            Vector3 toCenter = center - eye;
            float distance = toCenter.magnitude - radius;
            if (distance <= 0f)
            {
                return true;
            }

            int hits = Physics.RaycastNonAlloc(eye, toCenter.normalized, SightHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (SightHits[i].collider.GetComponentInParent<MonsterView>() == null)
                {
                    return false;
                }
            }

            return true;
        }

        int _foeSlot = -1;

        /// <summary>The opponent the screen's marker and the map's red dot are about: the nearest standing, or -1 when none stands.</summary>
        public int FoeSlot => _foeSlot;

        /// <summary>How many monsters a state holds: two between games and in a duel, up to four in a room.</summary>
        static int DrawnCount(in Snapshot frame)
        {
            return frame.MonsterCount;
        }

        /// <summary>How many monsters are drawn now. For tests and the screens.</summary>
        public int ShownCount => DrawnCount(in _latest);

        int _shownSlots = -1;

        /// <summary>Shows the monsters in play and hides the rest.</summary>
        void ShowSlots(int count)
        {
            if (count == _shownSlots)
            {
                return;
            }

            _shownSlots = count;
            for (int slot = 0; slot < Monsters.Length; slot++)
            {
                if (Monsters[slot].gameObject.activeSelf != slot < count)
                {
                    Monsters[slot].gameObject.SetActive(slot < count);
                }
            }
        }

        /// <summary>The standing monster nearest a slot's, other than itself, or -1 when none stands.</summary>
        public static int NearestFoe(in Snapshot frame, int slot)
        {
            int count = DrawnCount(in frame);
            Vector2 from = frame.Monster(slot).Position;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int other = 0; other < count; other++)
            {
                MonsterSnapshot state = frame.Monster(other);
                if (other == slot || state.Health <= 0f)
                {
                    continue;
                }

                float distance = (state.Position - from).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = other;
                }
            }

            return best;
        }

        HomeStage _homeStage;

        /// <summary>
        /// Set by the screens while no round is on screen (story 050; story 118: behind every screen outside a
        /// round, not the home page alone): the camera then films the home stage, where the picture of the monster
        /// on its podium stands.
        /// </summary>
        public bool HomeStageShown { get; set; }

        /// <summary>How much of the screen's height the picture of the monster on its podium covers, in the middle of it.</summary>
        public float HomeStagePictureShare { get; set; } = 0.7f;

        /// <summary>The home stage, once it has been shown. For tests.</summary>
        public HomeStage Stage => _homeStage;

        /// <summary>The shop the home camera has turned to (story 053), or none: set by the screens while a shop's window is open.</summary>
        public LobbyShop HomeFocus { get; set; }

        Vector3 _stagePosition;
        Quaternion _stageRotation = Quaternion.identity;
        float _stageFieldOfView = 50f;
        bool _stageCameraSet;

        /// <summary>True when the home camera has arrived where it is going (the square, or a shop): the signs can then be pressed where they are seen.</summary>
        public bool HomeStageSettled { get; private set; }

        /// <summary>Makes the home stage object, once.</summary>
        void PrepareHomeStage()
        {
            if (_homeStage == null)
            {
                _homeStage = new GameObject("HomeStage").AddComponent<HomeStage>();
                _homeStage.City = City;
                _homeStage.ToonFlat = ToonFlat;
                _homeStage.Preview = Preview;
                _homeStage.MonsterScale = Config.MonsterScale;
            }
        }

        /// <summary>Films the home stage, building it the first time; or puts it away and circles the city.</summary>
        void ShowHomeStage(bool show, float deltaTime)
        {
            if (!show)
            {
                if (_homeStage != null)
                {
                    _homeStage.Show(false);
                }

                // The street lamps' real lights go back to the city's lamps (story 060).
                if (Environment != null)
                {
                    Environment.SetLampOverride(null, Vector3.zero);
                }

                _stageCameraSet = false;
                HomeStageSettled = false;
                if (Preview != null)
                {
                    Preview.FilmAs(null, Vector3.zero);
                }

                // Only where the scene holds a city (the training ground, before its round is on): the menu's has none
                // to circle (story 118), and its camera stays where it was until the stage or a round takes it.
                if ((!InSession || !_hasSnapshot) && HasMap)
                {
                    CameraRig.ShowAttract(deltaTime);
                }

                return;
            }

            PrepareHomeStage();
            _homeStage.Show(true);

            // While the lobby shows, its street lamps take the real lights, lit round the monster's spot
            // (story 060); the city's own are far below, out of sight.
            if (Environment != null)
            {
                Environment.SetLampOverride(_homeStage.LobbyLamps, HomeStage.Origin);
            }

            float back = HomeStage.LobbyBaked ? HomeStage.LobbyCameraBack : 1f;
            HomeStage.CameraPose(Config.MonsterScale, _homeStage.PodiumDepth, Preview.PictureFieldOfView, HomeStagePictureShare, out Vector3 position, out Quaternion rotation, out float fieldOfView, back);
            if (HomeFocus != LobbyShop.None && _homeStage.ShopView(HomeFocus, Config.MonsterScale, out Vector3 shopPosition, out Quaternion shopRotation))
            {
                position = shopPosition;
                rotation = shopRotation;
                fieldOfView = HomeStage.ShopViewFieldOfView;
            }

            // The camera swings between the square and a shop (story 053); with reduced motion, or the
            // first time the stage shows, it is there at once.
            if (!_stageCameraSet || SkylineSquabble.UI.SignMotion.Reduced)
            {
                _stagePosition = position;
                _stageRotation = rotation;
                _stageFieldOfView = fieldOfView;
                _stageCameraSet = true;
            }
            else
            {
                float follow = 1f - Mathf.Exp(-deltaTime * 6f);
                _stagePosition = Vector3.Lerp(_stagePosition, position, follow);
                _stageRotation = Quaternion.Slerp(_stageRotation, rotation, follow);
                _stageFieldOfView = Mathf.Lerp(_stageFieldOfView, fieldOfView, follow);
                if (Vector3.Distance(_stagePosition, position) < 0.05f && Quaternion.Angle(_stageRotation, rotation) < 0.3f)
                {
                    _stagePosition = position;
                    _stageRotation = rotation;
                    _stageFieldOfView = fieldOfView;
                }
            }

            HomeStageSettled = _stagePosition == position && _stageRotation == rotation;

            CameraRig.ShowStage(_stagePosition, _stageRotation, _stageFieldOfView, deltaTime);

            // The monster and its podium are filmed from where the camera now stands (story 053), so
            // they stay on their spot in the lobby while it swings to a shop and back. While the dress-up
            // window is open they are filmed from the front into its own picture instead.
            Preview.FilmAs(_previewing ? null : CameraRig.View, HomeStage.Origin + (Vector3.up * (_homeStage.PodiumDepth * Config.MonsterScale)));
        }

        void UpdateCamera(in Snapshot frame, float deltaTime)
        {
            float zoomSteps = LocalInput.ConsumeZoom();
            bool outro = InSession && _hasSnapshot && frame.MatchPhase == MatchPhase.Finished;

            // The map's introduction (story 126) runs on the host's clock, whose word comes in steps: this screen's
            // own clock runs between them, so the camera moves evenly.
            _mapIntroLeft = MatchShown ? MapIntro.Follow(_mapIntroLeft, MapIntro.Left(_latest.MatchPhase, _latest.PhaseTimer, Config), deltaTime, MapIntroLead) : 0f;

            // The player can turn the winner view by dragging it, to look the dancer over (story 048).
            Vector2 turn = LocalInput.ReadOrbit(outro);
            // A round whose map is still loading (story 118) is not on screen yet: the stage stays behind the
            // loading screen until it is.
            if (!MatchShown)
            {
                ShowHomeStage(HomeStageShown && Preview != null, deltaTime);
                return;
            }

            ShowHomeStage(false, deltaTime);

            if (ShowMapIntro(deltaTime))
            {
                return;
            }

            if (outro)
            {
                int focus = frame.Winner >= 0 ? frame.Winner : LocalSlot;
                CameraRig.ShowOutro(Monsters[focus].transform.position, turn, zoomSteps, deltaTime);
                return;
            }

            // Down in a game of three or four, the view rides behind the monster watched, as it would behind its own
            // (story 114): what that one holds sets the distance and the shoulder.
            int followed = CameraSlot;
            MonsterSnapshot state = frame.Monster(followed);
            CameraRig.AdjustZoom(zoomSteps);
            bool carryingTower = state.Held >= 0 && state.Held < _layout.Length && _layout[state.Held].Size == BuildingSize.Huge;
            CameraRig.ShowThirdPerson(Monsters[followed].transform.position, LocalInput.Yaw, LocalInput.Pitch, state.Held != MonsterState.NoBuilding || state.HeldTank != MonsterState.NoTank, state.Dashing, deltaTime, carryingTower,
                state.Weapon == (int)GroundItemKind.WaterGun);
        }

        static void CopyMonsters(ref Snapshot target, in Snapshot source)
        {
            for (int slot = 0; slot < DrawnCount(in source); slot++)
            {
                target.SetMonster(slot, source.Monster(slot));
            }
        }

        Snapshot CurrentFrame()
        {
            if (_isAuthority || _buffer.Count == 0 || !InSession)
            {
                return _latest;
            }

#if AUTOTEST
            if (ArrivalDrawingForTesting)
            {
                return ArrivalFrameForTesting();
            }
#endif
            // Drawn on the host's clock, a little behind its newest state (see SnapshotClock).
            double renderTime = _clock.Advance(Time.unscaledTimeAsDouble);
            if (_buffer.Count == 1 || renderTime <= _buffer[0].Time)
            {
                Snapshot earliest = _latest;
                Snapshot first = _buffer[0].Value;
                CopyMonsters(ref earliest, in first);
                Snapshot.CopyTanks(ref earliest, in first);
                return earliest;
            }

            TimedSnapshot last = _buffer[_buffer.Count - 1];
            if (renderTime > last.Time)
            {
                // The next state is late: carry the monsters on the way they were going, briefly.
                TimedSnapshot before = _buffer[_buffer.Count - 2];
                if (renderTime > last.Time + MaximumExtrapolationSeconds)
                {
                    StarvedFrames++;
                }

                float past = SnapshotClock.Blend(before.Time, last.Time, renderTime, MaximumExtrapolationSeconds) - 1f;
                Snapshot ahead = _latest;
                for (int slot = 0; slot < DrawnCount(in last.Value); slot++)
                {
                    ahead.SetMonster(slot, MonsterSnapshot.Extrapolate(before.Value.Monster(slot), last.Value.Monster(slot), past));
                }

                // A tank waits at the newest state rather than guess: it may have been flattened.
                Snapshot.CopyTanks(ref ahead, last.Value);
                return ahead;
            }

            for (int i = _buffer.Count - 1; i > 0; i--)
            {
                TimedSnapshot older = _buffer[i - 1];
                TimedSnapshot newer = _buffer[i];
                if (renderTime >= older.Time)
                {
                    float t = Mathf.Clamp01(SnapshotClock.Blend(older.Time, newer.Time, renderTime, 0d));
                    Snapshot blended = _latest;
                    for (int slot = 0; slot < DrawnCount(in newer.Value); slot++)
                    {
                        blended.SetMonster(slot, MonsterSnapshot.Lerp(older.Value.Monster(slot), newer.Value.Monster(slot), t));
                    }

                    Snapshot.BlendTanks(ref blended, older.Value, newer.Value, t);
                    Snapshot.BlendWheel(ref blended, older.Value, newer.Value, t);
                    return blended;
                }
            }

            return _latest;
        }

#if AUTOTEST
        /// <summary>
        /// Test builds only: draws the way clients did before the host's clock was sent, by arrival
        /// time and 0.1 s behind, so a test can show the stutter that way had and this one has not.
        /// </summary>
        public bool ArrivalDrawingForTesting { get; set; }

        /// <summary>True while this building is drawn in flight.</summary>
        public bool IsFlyingForTesting(int building)
        {
            return IsFlying(building);
        }

        Snapshot ArrivalFrameForTesting()
        {
            double renderTime = Time.unscaledTimeAsDouble - 0.1;
            if (_buffer.Count == 1 || renderTime <= _buffer[0].Arrival)
            {
                Snapshot earliest = _latest;
                Snapshot first = _buffer[0].Value;
                CopyMonsters(ref earliest, in first);
                Snapshot.CopyTanks(ref earliest, in first);
                return earliest;
            }

            for (int i = _buffer.Count - 1; i > 0; i--)
            {
                TimedSnapshot older = _buffer[i - 1];
                TimedSnapshot newer = _buffer[i];
                if (renderTime >= older.Arrival)
                {
                    float t = Mathf.Clamp01((float)((renderTime - older.Arrival) / Math.Max(newer.Arrival - older.Arrival, 0.0001)));
                    Snapshot blended = _latest;
                    for (int slot = 0; slot < DrawnCount(in newer.Value); slot++)
                    {
                        blended.SetMonster(slot, MonsterSnapshot.Lerp(older.Value.Monster(slot), newer.Value.Monster(slot), t));
                    }

                    Snapshot.BlendTanks(ref blended, older.Value, newer.Value, t);
                    Snapshot.BlendWheel(ref blended, older.Value, newer.Value, t);
                    return blended;
                }
            }

            return _latest;
        }
#endif

        void UpdateBuildings(in Snapshot frame, float deltaTime)
        {
            for (int i = 0; i < _buildings.Length; i++)
            {
                BuildingView view = _buildings[i];
                int holder = -1;
                float progress = -1f;
                for (int slot = 0; slot < DrawnCount(in frame); slot++)
                {
                    MonsterSnapshot state = frame.Monster(slot);
                    if (state.Held == i)
                    {
                        holder = slot;
                    }
                    else if (state.Grabbing == i && progress < 0f)
                    {
                        progress = state.GrabProgress;
                    }
                }

                _carrierOf[i] = holder;
                if (holder >= 0)
                {
                    ShowHeld(view, holder, _layout[i].Size);
                }
                else if (IsFlying(i))
                {
                    // Positioned by UpdateThrows.
                }
                else if (_standing[i] || progress >= 0f)
                {
                    // One a monster is still drawn pulling stays up to its hand, though the host's word that it is
                    // taken is in already (story 117): that word comes at once and the others are drawn a moment
                    // behind, so the building was gone from the screen for that moment before it was in the hand.
                    view.ShowStanding(progress, deltaTime);
                }
                else
                {
                    view.Hide();
                }
            }
        }

        void ShowHeld(BuildingView view, int holder, BuildingSize size)
        {
            Monsters[holder].GetCarryPose(out Vector3 position, out Quaternion rotation);
            view.ShowCarried(position, rotation, CarryScale[(int)size]);
        }

        /// <summary>
        /// A building that rides on a dancing body is placed again once the Animator has posed that body,
        /// so it moves with the arms in the same frame instead of one behind.
        /// </summary>
        void LateUpdate()
        {
            if (_carrierOf == null)
            {
                return;
            }

            for (int i = 0; i < _carrierOf.Length; i++)
            {
                int holder = _carrierOf[i];
                if (holder >= 0 && Monsters[holder].CarryFollow > 0f)
                {
                    ShowHeld(_buildings[i], holder, _layout[i].Size);
                }
            }
        }

        bool IsFlying(int building)
        {
            foreach (ActiveThrow flight in _throws)
            {
                if (flight.Building == building)
                {
                    return true;
                }
            }

            return false;
        }

        void UpdateThrows(float deltaTime)
        {
            for (int i = _throws.Count - 1; i >= 0; i--)
            {
                // A throw shown at the press that the host never spoke of did not happen (story 117).
                if (_throws[i].Foreseen && Time.unscaledTime > _throws[i].ForeseenUntil)
                {
                    Release(_throws[i]);
                    _throws.RemoveAt(i);
                }
            }

            foreach (ActiveThrow flight in _throws)
            {
                flight.Elapsed += deltaTime;
                float progress = flight.Duration > 0f ? Mathf.Clamp01(flight.Elapsed / flight.Duration) : 1f;
                Vector3 position = ThrowArc.Evaluate(flight.Origin, flight.Target, flight.OriginHeight, flight.EndHeight, flight.ArcHeight, progress);
                float tumble = flight.Elapsed * TumbleDegreesPerSecond;
                float scale = Mathf.Lerp(CarryScale[(int)flight.Size], LandScale[(int)flight.Size], progress);
                _buildings[flight.Building].ShowCarried(position, Quaternion.Euler(tumble, tumble * 0.6f, 0f), scale);

                float pulse = 1f + (Mathf.Sin(Time.time * 18f) * 0.05f);
                float radius = Config.SpecOf(flight.Size).BlastRadius * pulse;
                flight.Marker.transform.localScale = new Vector3(radius, 1f, radius);
            }
        }

        void UpdateAimPreview(in Snapshot frame)
        {
            MonsterSnapshot local = frame.Monster(LocalSlot);
            bool tank = local.HeldTank != MonsterState.NoTank;
            bool show = InSession && frame.MatchPhase == MatchPhase.Fighting && (local.Held != MonsterState.NoBuilding || tank) && !Spectate.Active;
            _aimRing.gameObject.SetActive(show);
            if (!show)
            {
                HideTrajectory();
                return;
            }

            // A tank in hand fires its shells on a lower arc, within its own range and blast (story 074).
            float range = tank ? Config.TankShotRange : Config.SpecOf(_layout[local.Held].Size).MaxRange;
            float blast = tank ? Config.TankShotBlastRadius : Config.SpecOf(_layout[local.Held].Size).BlastRadius;
            Vector2 target = ThrowArc.ClampAim(Config, local.Position, LocalInput.LastAim, range);

            // A building's arc follows from the one gravity and its flight time, as the rules give it (story 100).
            float arc = tank ? Config.TankShotArcHeight
                : ThrowArc.HeightFor(Config.ThrowGravity, Config.SpecOf(_layout[local.Held].Size).FlightSeconds((target - local.Position).magnitude));

            // The ring lies where the aim is and the dots run all the way to it, through any building between
            // (story 131): the aim passes the standing buildings, and the ground behind one can be picked out. What
            // is thrown still stops at the first building in its way (story 101); that building is not marked.
            float originHeight = (tank ? Config.ShellShot.MuzzleHeight : Config.CarryHeight) + local.Height;
            FlightPath path = FlightPath.Open(local.Position, target, originHeight, 0f, arc, 1f);
            Vector3 end = path.End;
            _aimRing.transform.position = new Vector3(end.x, 0.22f, end.z);
            _aimRing.transform.localScale = new Vector3(blast, 1f, blast);
            SetColor(_aimRing, AimColor);

            Vector3 eye = MainCamera.transform.position;
            for (int i = 0; i < _trajectory.Length; i++)
            {
                float progress = 0.22f + (0.74f * i / (_trajectory.Length - 1f));
                Vector3 point = path.At(progress);
                float size = 1f + ((point - eye).magnitude * 0.04f);
                _trajectory[i].gameObject.SetActive(true);
                _trajectory[i].transform.position = point;
                _trajectory[i].transform.localScale = new Vector3(size, size, size);
                SetColor(_trajectory[i], TrajectoryColor);
            }
        }

        void HideTrajectory()
        {
            foreach (MeshRenderer dot in _trajectory)
            {
                dot.gameObject.SetActive(false);
            }
        }

        ActiveThrow AddThrow(in SimEvent simEvent)
        {
            MeshRenderer marker = _freeMarkers.Count > 0 ? _freeMarkers.Pop() : Instantiate(RingPrefab, transform);
            marker.gameObject.SetActive(true);
            marker.transform.position = new Vector3(simEvent.B.x, 0.2f, simEvent.B.y);
            SetColor(marker, simEvent.Monster == LocalSlot ? OwnThrowColor : LocalThreatColor);

            var flight = new ActiveThrow
            {
                Id = simEvent.ThrowId,
                Thrower = simEvent.Monster,
                Building = simEvent.Building,
                Size = (BuildingSize)simEvent.Size,
                Origin = simEvent.A,
                Target = simEvent.B,
                Duration = simEvent.Value,
                OriginHeight = simEvent.Value2,
                ArcHeight = simEvent.Value3,
                EndHeight = simEvent.Value4,
                Marker = marker
            };
            _throws.Add(flight);
            return flight;
        }

        void RemoveThrow(ushort throwId)
        {
            for (int i = _throws.Count - 1; i >= 0; i--)
            {
                // A flight shown at the press has no name until the host gives it one (story 117).
                if (_throws[i].Id == throwId && !_throws[i].Foreseen)
                {
                    Release(_throws[i]);
                    _throws.RemoveAt(i);
                    return;
                }
            }
        }

        void ClearThrows()
        {
            foreach (ActiveThrow flight in _throws)
            {
                Release(flight);
            }

            _throws.Clear();
        }

        void Release(ActiveThrow flight)
        {
            flight.Marker.gameObject.SetActive(false);
            _freeMarkers.Push(flight.Marker);
        }

        void SetColor(MeshRenderer target, Color color)
        {
            _block.SetColor(ColorId, color);
            target.SetPropertyBlock(_block);
        }

        void SetAllStanding()
        {
            for (int i = 0; i < _standing.Length; i++)
            {
                _standing[i] = true;
            }
        }

        Snapshot CreateIdleSnapshot()
        {
            return new Snapshot
            {
                Phase = (byte)MatchPhase.Waiting,
                PhaseTimer = 0f,
                Winner = MatchRules.Undecided,
                Count = 2,
                Monster0 = CreateIdleMonster(0),
                Monster1 = CreateIdleMonster(1)
            };
        }

        MonsterSnapshot CreateIdleMonster(int slot)
        {
            Vector2 spawn = Config.SpawnOf(slot);
            return new MonsterSnapshot
            {
                Position = spawn,
                Facing = (-spawn).normalized,
                Health = Config.MaxHealth,
                Held = MonsterState.NoBuilding,
                Grabbing = MonsterState.NoBuilding
            };
        }
    }
}
