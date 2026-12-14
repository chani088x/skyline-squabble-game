using Unity.Netcode;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>Match state machine states. Transitions are listed in <see cref="MatchRules"/>.</summary>
    public enum MatchPhase : byte
    {
        Waiting = 0,
        Countdown = 1,
        Fighting = 2,
        Finished = 3
    }

    /// <summary>What a monster's body is committed to right now.</summary>
    public enum MonsterAction : byte
    {
        Free = 0,
        Grabbing = 1,
        Stunned = 2,
        Recovering = 3,

        /// <summary>Standing still to eat the snack from the pouch (story 075); a hit stops it.</summary>
        Eating = 4
    }

    /// <summary>What rises from the ground during a match (story 075). Weapons join in story S7.</summary>
    public enum GroundItemKind : byte
    {
        SnackSmall = 0,
        SnackMedium = 1,
        SnackLarge = 2,

        /// <summary>The squeaky toy hammer (story 076): swung from farther than a slap.</summary>
        Hammer = 3,

        /// <summary>The toy water gun (story 076): shot through the crosshair.</summary>
        WaterGun = 4,

        /// <summary>
        /// A Ferris wheel ticket (story 087): kept apart from the hand and the pouch, it lets its holder ride the
        /// wheel once before the finale.
        /// </summary>
        WheelTicket = 5
    }

    /// <summary>A thing lying on the ground to be picked up by walking over it (story 075).</summary>
    public sealed class GroundItem
    {
        /// <summary>How many kinds there are.</summary>
        public const byte KindCount = 6;

        /// <summary>How many of the kinds are snacks: the first ones.</summary>
        public const byte SnackKindCount = 3;

        public ushort Id;
        public GroundItemKind Kind;
        public Vector2 Position;

        /// <summary>True for the snacks, which go in the pouch; the rest goes in the hand.</summary>
        public static bool IsSnack(GroundItemKind kind)
        {
            return kind <= GroundItemKind.SnackLarge;
        }

        /// <summary>True for the weapons, which go in the hand (story 076).</summary>
        public static bool IsWeapon(GroundItemKind kind)
        {
            return kind == GroundItemKind.Hammer || kind == GroundItemKind.WaterGun;
        }

        /// <summary>True for the Ferris wheel ticket (story 087).</summary>
        public static bool IsTicket(GroundItemKind kind)
        {
            return kind == GroundItemKind.WheelTicket;
        }

        /// <summary>
        /// Which kind rises, by weight: the snacks' weights in order, then the weapons' (hammer, water gun).
        /// <paramref name="roll"/> is a number from 0 up to 1.
        /// </summary>
        public static GroundItemKind Choose(float[] snackWeights, float[] weaponWeights, double roll)
        {
            return Choose(snackWeights, weaponWeights, 0f, roll);
        }

        /// <summary>As <see cref="Choose(float[], float[], double)"/>, with the Ferris wheel ticket's weight last (story 087).</summary>
        public static GroundItemKind Choose(float[] snackWeights, float[] weaponWeights, float ticketWeight, double roll)
        {
            float total = 0f;
            for (int i = 0; i < KindCount; i++)
            {
                total += WeightOf(snackWeights, weaponWeights, ticketWeight, i);
            }

            float pick = (float)roll * total;
            for (int i = 0; i < KindCount; i++)
            {
                float weight = WeightOf(snackWeights, weaponWeights, ticketWeight, i);
                pick -= weight;
                if (weight > 0f && pick < 0f)
                {
                    return (GroundItemKind)i;
                }
            }

            return GroundItemKind.SnackSmall;
        }

        static float WeightOf(float[] snackWeights, float[] weaponWeights, float ticketWeight, int kind)
        {
            if (kind == (int)GroundItemKind.WheelTicket)
            {
                return Mathf.Max(0f, ticketWeight);
            }

            float[] weights = kind < SnackKindCount ? snackWeights : weaponWeights;
            int index = kind < SnackKindCount ? kind : kind - SnackKindCount;
            return weights != null && index < weights.Length ? Mathf.Max(0f, weights[index]) : 0f;
        }
    }

    /// <summary>Where a building currently is in its life cycle.</summary>
    public enum BuildingPhase : byte
    {
        Standing = 0,
        Held = 1,
        Flying = 2,
        Regrowing = 3
    }

    /// <summary>
    /// One tick of intent for a monster. Humans and the AI fill the same struct, which is what keeps
    /// single-player and online on one code path.
    /// </summary>
    public struct MonsterInput
    {
        /// <summary>World XZ direction, magnitude at most 1.</summary>
        public Vector2 Move;

        /// <summary>World XZ point the monster aims at.</summary>
        public Vector2 Aim;

        /// <summary>
        /// How high the aim point is, in metres (story 112): the point the crosshair rests on is (Aim.x, AimHeight,
        /// Aim.y). A water gun's stream flies straight from the gun toward it. 0 is on the ground.
        /// </summary>
        public float AimHeight;

        /// <summary>
        /// True on the tick the action button was pressed: it pulls up, throws, swings, squirts and fires; it never
        /// slaps (story 097).
        /// </summary>
        public bool Action;

        /// <summary>
        /// True on the tick the slap key was pressed (story 097): with the hand free it slaps the opponent in reach,
        /// or swings at the air.
        /// </summary>
        public bool Slap;

        /// <summary>True on the tick the dash button was pressed.</summary>
        public bool Dash;

        /// <summary>True on the tick the cancel button was pressed.</summary>
        public bool CancelGrab;

        /// <summary>True on the tick the jump button was pressed.</summary>
        public bool Jump;

        /// <summary>True while the jump button is down; letting go early makes a shorter jump.</summary>
        public bool JumpHeld;

        /// <summary>
        /// True while the action button is down: a building or a tank is only pulled up while it is held (story 084
        /// for towers, story 096 for everything).
        /// </summary>
        public bool ActionHeld;

        /// <summary>
        /// True when the view was last turned with a finger or a stick (story 096): the crosshair then counts as on a
        /// building or tank a little further off it (<see cref="GameConfig.GrabAimLeeway"/>).
        /// </summary>
        public bool AimLeeway;

        /// <summary>An item to use on this tick: 0 for none, otherwise the <see cref="ItemKind"/> plus one.</summary>
        public byte UseItem;

        /// <summary>
        /// True on the tick the board key (F) was pressed (story 089): with a ticket, beside the Ferris wheel on
        /// its stand, the monster gets on.
        /// </summary>
        public bool Board;
    }

    /// <summary>
    /// The rising sea (story 084, design/feature-plan-2026-12.md S11e): late in a timed match the water rises
    /// over the city in stages, leaving a dry circle that gets smaller. Outside it a monster loses health.
    /// </summary>
    public sealed class SeaState
    {
        /// <summary>True when this round has a rising sea (a timed match with the sea on).</summary>
        public bool Active;

        /// <summary>How many stages have begun; 0 while the whole city is dry.</summary>
        public int Stage;

        /// <summary>The dry circle now. Before the first stage it covers the whole arena.</summary>
        public Vector2 Center;
        public float Radius;

        /// <summary>Where the water stops next, while it is shown: the circle it is rising to, or the next one, shortly before.</summary>
        public bool NextShown;
        public Vector2 NextCenter;
        public float NextRadius;

        /// <summary>True on dry ground: always without a sea.</summary>
        public bool IsDry(Vector2 point)
        {
            return !Active || (point - Center).sqrMagnitude <= Radius * Radius;
        }

        /// <summary>True where the water will not reach next: dry now and inside the shown next circle, if any.</summary>
        public bool IsSafe(Vector2 point)
        {
            return IsDry(point) && (!Active || !NextShown || (point - NextCenter).sqrMagnitude <= NextRadius * NextRadius);
        }
    }

    /// <summary>Where the Ferris wheel is in its life (story 078).</summary>
    public enum WheelPhase : byte
    {
        /// <summary>On its stand in the park, turning slowly.</summary>
        OnStand = 0,

        /// <summary>Off its stand with a monster on top, steered by it.</summary>
        Ridden = 1,

        /// <summary>Rolling on alone after its rider got off.</summary>
        Rolling = 2,

        /// <summary>Broken or sunk; it stands on its stand again after a wait.</summary>
        Gone = 3
    }

    /// <summary>The Ferris wheel (story 078): it rolls along its own plane, on the ground.</summary>
    public sealed class WheelState
    {
        public WheelPhase Phase;

        /// <summary>Its stand, and the way its plane runs there.</summary>
        public Vector2 Home;
        public Vector2 HomePlane = Vector2.up;

        /// <summary>Where it touches the ground, and the way it rolls (a unit vector).</summary>
        public Vector2 Position;
        public Vector2 Heading = Vector2.up;

        /// <summary>The monster on top, or -1; the last one that was, whose hits these are.</summary>
        public int Rider = -1;
        public int LastRider = -1;

        /// <summary>What broke it, as its breaking says (story 122): the buildings or the monsters it hit, its time alone, or the blows on its rider.</summary>
        public const float BrokenByBuildings = 0f;
        public const float BrokenByAMonster = 1f;
        public const float BrokenByTime = 2f;
        public const float BrokenByABlow = 3f;

        /// <summary>Buildings it has flattened since it left its stand.</summary>
        public int Broken;

        /// <summary>What it can still take before it breaks (story 122): whole as it leaves its stand.</summary>
        public float Durability;

        /// <summary>What used the last of that up: one of the causes above.</summary>
        public float WornOutBy;

        /// <summary>By monster, the seconds before the wheel can hit it again (story 122).</summary>
        public float[] Rehit = System.Array.Empty<float>();

        /// <summary>Rolling alone: seconds before it breaks. Gone: seconds before it stands again.</summary>
        public float Seconds;

        /// <summary>Metres rolled since it left its stand; it turns by this over its radius.</summary>
        public float Rolled;

        public bool IsLoose => Phase == WheelPhase.Ridden || Phase == WheelPhase.Rolling;

        /// <summary>The wheel's right-hand side for a heading.</summary>
        public static Vector2 RightOf(Vector2 heading)
        {
            return new Vector2(heading.y, -heading.x);
        }

        /// <summary>
        /// The rider's stick on the wheel's own axes (2026-12-01: steered like a car, always forward): right on
        /// the stick is the wheel's right, whichever way the view looks. The rider's machine sends this as the move.
        /// </summary>
        public static Vector2 MoveOnWheel(Vector2 stick, Vector2 heading)
        {
            return (RightOf(heading) * stick.x) + (heading * stick.y);
        }

        /// <summary>
        /// How hard a move turns the wheel: its part across the heading, from -1 (left) to 1 (right). Its part
        /// along the heading does nothing: the wheel never speeds up, slows down or backs up.
        /// </summary>
        public static float SteerOf(Vector2 move, Vector2 heading)
        {
            return Mathf.Clamp(Vector2.Dot(move, RightOf(heading)), -1f, 1f);
        }

        /// <summary>
        /// The way the wheel leaves its stand (story 122): of the two ways along its plane, the one with more land
        /// ahead before the arena's edge, whichever way its rider faces. Only with as much land either way does the
        /// rider's facing decide, as it always did before.
        /// </summary>
        public static Vector2 DepartureOf(Vector2 home, Vector2 plane, Vector2 facing, float arenaHalfSize)
        {
            float ahead = LandAhead(home, plane, arenaHalfSize);
            float behind = LandAhead(home, -plane, arenaHalfSize);
            if (Mathf.Abs(ahead - behind) > SameLandMetres)
            {
                return ahead > behind ? plane : -plane;
            }

            return Vector2.Dot(facing, plane) >= 0f ? plane : -plane;
        }

        /// <summary>Two ways with land ahead this close to equal are the same.</summary>
        const float SameLandMetres = 0.01f;

        /// <summary>Metres from a point along a way to the edge of the square arena.</summary>
        static float LandAhead(Vector2 from, Vector2 way, float arenaHalfSize)
        {
            float metres = float.PositiveInfinity;
            if (Mathf.Abs(way.x) > 0.0001f)
            {
                metres = Mathf.Min(metres, ((way.x > 0f ? arenaHalfSize : -arenaHalfSize) - from.x) / way.x);
            }

            if (Mathf.Abs(way.y) > 0.0001f)
            {
                metres = Mathf.Min(metres, ((way.y > 0f ? arenaHalfSize : -arenaHalfSize) - from.y) / way.y);
            }

            return metres;
        }

        /// <summary>What the wheel can still take as a state carries it (story 122): 0 broken, 255 whole.</summary>
        public static byte DurabilityByte(float durability, float whole)
        {
            return whole > 0f ? (byte)Mathf.RoundToInt(Mathf.Clamp01(durability / whole) * byte.MaxValue) : (byte)0;
        }

        /// <summary>Where the wheel's stand is for this config (story 078): the city's park, or the compact arena's spot.</summary>
        public static Vector2 HomeOf(GameConfig config)
        {
            return config.UseCityLayout ? CityLayout.FerrisWheelCenter : config.CompactWheelHome;
        }

        /// <summary>The way the wheel's plane runs on its stand for this config.</summary>
        public static Vector2 PlaneOf(GameConfig config)
        {
            return config.UseCityLayout || !config.CompactWheelAlongX ? Vector2.up : Vector2.right;
        }

        /// <summary>
        /// True where a monster can get on the wheel standing on its stand (story 089): beside the stand, across
        /// its plane within the stand's half width plus the body and the board reach, and along it within the radius.
        /// The rules and the HUD both ask this.
        /// </summary>
        public static bool InBoardingReach(Vector2 position, Vector2 home, Vector2 plane, GameConfig config)
        {
            Vector2 offset = position - home;
            var across = new Vector2(-plane.y, plane.x);
            return Mathf.Abs(Vector2.Dot(offset, across)) <= config.WheelStandHalfWidth + config.MonsterRadius + config.WheelBoardReach
                && Mathf.Abs(Vector2.Dot(offset, plane)) <= config.WheelRadius;
        }
    }

    /// <summary>Authoritative state of one monster.</summary>
    public sealed class MonsterState
    {
        public const int NoBuilding = -1;

        /// <summary>No defence tank in hand or being pulled (story 074).</summary>
        public const int NoTank = -1;

        /// <summary>Nothing in the pouch (story 075).</summary>
        public const int NoItem = -1;

        public int Slot;
        public Vector2 Position;
        public Vector2 Velocity;
        public Vector2 Knockback;
        public Vector2 Facing = Vector2.up;
        public Vector2 DashDirection;
        public float Health;
        public MonsterAction Action;
        public float ActionTimer;
        public float GrabDuration;
        public int HeldBuilding = NoBuilding;
        public int GrabTarget = NoBuilding;

        /// <summary>The defence tank in hand, or <see cref="NoTank"/> (story 074). A monster holds a building or a tank, never both.</summary>
        public int HeldTank = NoTank;

        /// <summary>The defence tank being pulled up, or <see cref="NoTank"/>.</summary>
        public int GrabTank = NoTank;

        /// <summary>Shells left in the tank in hand.</summary>
        public int TankShots;

        /// <summary>Seconds until the tank in hand can fire again.</summary>
        public float ShotCooldown;

        /// <summary>The snack in the pouch, a <see cref="GroundItemKind"/>, or <see cref="NoItem"/> (story 075).</summary>
        public int Pouch = NoItem;

        /// <summary>The weapon in hand, a <see cref="GroundItemKind"/>, or <see cref="NoItem"/> (story 076). Never with a building or a tank.</summary>
        public int Weapon = NoItem;

        /// <summary>Swings or shots left in the weapon in hand.</summary>
        public int WeaponUses;

        /// <summary>
        /// Seconds the weapon or the tank in hand has been held (story 099); at <see cref="GameConfig.HandItemSeconds"/>
        /// it is gone, if its swings or shots have not run out first.
        /// </summary>
        public float HandSeconds;

        /// <summary>
        /// True while the monster rages (story 086, design/feature-plan-2026-12.md S11f; story 089): as long as it
        /// stands with its health at or below the rage line. Healed above it, or knocked down, the rage ends.
        /// </summary>
        public bool Raging;

        /// <summary>True while it carries a Ferris wheel ticket (stories 087, 089): the one way onto the wheel, used up by the ride.</summary>
        public bool HasWheelTicket;

        /// <summary>True while the monster rages.</summary>
        public bool IsRaging => Raging;

        /// <summary>True while on top of the Ferris wheel, steering it (story 078).</summary>
        public bool RidingWheel;
        public float DashTimer;
        public float DashCooldown;
        public float SlapCooldown;

        /// <summary>Feet above the ground, in metres; 0 when standing.</summary>
        public float Height;
        public float VerticalSpeed;
        public int AirJumpsUsed;
        public float JumpBufferTimer;
        public bool JumpCut;

        /// <summary>How many of each <see cref="ItemKind"/> the monster carries.</summary>
        public readonly int[] Items = new int[GameConfig.ItemKindCount];

        /// <summary>The last checkpoint device reached, or -1.</summary>
        public int Checkpoint = -1;

        public bool IsDashing => DashTimer > 0f;

        /// <summary>True from take-off until the feet touch down.</summary>
        public bool IsAirborne => Height > 0f || VerticalSpeed > 0f;

        /// <summary>How far along a grab is, from 0 to 1; 0 when not grabbing.</summary>
        public float GrabProgress => (GrabTarget != NoBuilding || GrabTank != NoTank || Action == MonsterAction.Eating) && GrabDuration > 0f ? Mathf.Clamp01(1f - (ActionTimer / GrabDuration)) : 0f;

        /// <summary>True while a building is in hand (a tank in hand is <see cref="IsHoldingTank"/>).</summary>
        public bool IsHolding => HeldBuilding != NoBuilding;

        public bool IsHoldingTank => HeldTank != NoTank;

        public bool IsHoldingWeapon => Weapon != NoItem;

        /// <summary>Nothing in the hand and nothing being pulled into it: a weapon can be picked up (story 076).</summary>
        public bool HandIsFree => !IsHolding && !IsHoldingTank && !IsHoldingWeapon && GrabTarget == NoBuilding && GrabTank == NoTank;
    }

    /// <summary>Authoritative state of one building slot.</summary>
    public sealed class BuildingState
    {
        public int Index;
        public Vector2 Position;
        public BuildingSize Size;
        public BuildingPhase Phase;
        public float RegrowTimer;
    }

    /// <summary>A building in flight. Its whole path follows from these values and <see cref="ThrowArc"/>.</summary>
    public sealed class ThrowState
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

        /// <summary>How high it ends (story 101): 0 on the ground, the height where it runs into a building.</summary>
        public float EndHeight;

        /// <summary>The building it runs into (story 101), or -1 when it comes down where it was aimed.</summary>
        public int Blocker = -1;

        public float Progress => Duration > 0f ? Mathf.Clamp01(Elapsed / Duration) : 1f;

        /// <summary>Where it is along its path at this progress.</summary>
        public Vector3 At(float progress)
        {
            return ThrowArc.Evaluate(Origin, Target, OriginHeight, EndHeight, ArcHeight, progress);
        }
    }

    /// <summary>
    /// What hit a monster (story 095). The <see cref="SimEventKind.MonsterHit"/> event carries it in Size, so the
    /// host's and every guest's screen show the same blow: its comic word, its shake and its face.
    /// </summary>
    public enum HitKind : byte
    {
        Other = 0,
        Slap = 1,
        Hammer = 2,
        Building = 3,
        Water = 4,
        Shell = 5,
        Wheel = 6
    }

    /// <summary>Things that happened during a tick, for presentation and replication.</summary>
    public enum SimEventKind : byte
    {
        PhaseChanged = 0,
        Dashed = 1,
        GrabStarted = 2,
        Grabbed = 3,
        GrabCancelled = 4,
        /// <summary>
        /// A building was thrown: Monster the thrower, Building it, ThrowId the flight, Size its class; A where it
        /// leaves on the ground plane and Value2 its height; B where it ends, Value4 how high (0 on the ground, up a
        /// building in its way, story 101); Value its flight in seconds; Value3 its arc's height.
        /// </summary>
        ThrowStarted = 5,

        /// <summary>
        /// A thrown building landed: ThrowId the flight, A where on the ground plane and Value2 how high (story 101),
        /// Other the monster hurt most or -1, Value the damage.
        /// </summary>
        ThrowLanded = 6,
        BuildingBroken = 7,
        BuildingRegrown = 8,
        /// <summary>
        /// A monster was hurt by a blow: Monster the one hit, Other who did it (or itself, for none), A where it
        /// stood, Value the damage, Value2 its health after, Size the <see cref="HitKind"/> (story 095).
        /// </summary>
        MonsterHit = 9,
        Slapped = 10,
        Jumped = 11,
        Landed = 12,
        HazardHit = 13,

        /// <summary>Building is the device; Value is 1 when it turned on or opened, 0 when off or shut, 2 when unlocked.</summary>
        DeviceChanged = 14,
        CheckpointReached = 15,

        /// <summary>Building is the device; Size is the <see cref="ItemKind"/>.</summary>
        PickupTaken = 16,
        ItemUsed = 17,

        /// <summary>
        /// A defence tank fired (story 073). Building is the tank; A the muzzle on the ground plane and
        /// Value2 its height; B where the shell ends and Value4 how high (story 101); Value its flight in seconds;
        /// Value3 its arc's height. Clients fly the shell themselves; only the host judges where it hurts.
        /// </summary>
        TankFired = 18,

        /// <summary>A tank caught sight of a monster: Building is the tank, Monster the one it is after, A where the tank is.</summary>
        TankAlert = 19,

        /// <summary>A tank was knocked flying: Building is the tank, A where; Other the monster that did it, or -1 (Monster is then 0).</summary>
        TankFlattened = 20,

        /// <summary>A monster pulled a tank up and holds it (story 074): Building is the tank, A where it stood.</summary>
        TankGrabbed = 21,

        /// <summary>A tank in hand fell apart (its last shell, a drop or a hit): Building is the tank, A where the monster stands.</summary>
        TankBroken = 22,

        /// <summary>
        /// A tank in hand fired (story 074). ThrowId is the shot; Building the tank; A the start on the ground
        /// plane and Value2 its height; B where it ends and Value4 how high (story 101); Value its flight in seconds;
        /// Value3 its arc's height.
        /// </summary>
        ShotFired = 23,

        /// <summary>A shot landed: ThrowId is the shot, A where and Value2 how high (story 101); Other the monster it hurt most, or -1; Value the damage.</summary>
        ShotLanded = 24,

        /// <summary>A thing rose from the ground (story 075): ThrowId is the item, Size its <see cref="GroundItemKind"/>, A where.</summary>
        ItemSpawned = 25,

        /// <summary>A monster picked a thing up: ThrowId is the item, Size its kind, A where.</summary>
        ItemPicked = 26,

        /// <summary>A monster finished eating the snack from its pouch: Size its kind, Value the health gained, Value2 the health after.</summary>
        SnackEaten = 27,

        /// <summary>
        /// A monster swung the weapon in hand (story 076): Size the weapon's kind, Other the monster it hit or
        /// -1, A where (the one hit, or in front of the swing), Value the damage.
        /// </summary>
        WeaponSwung = 28,

        /// <summary>
        /// A water gun fired: ThrowId is the shot, A the start on the ground plane and Value2 its height, B where
        /// it ends and Value4 how high (story 101), Value its flight in seconds, Value3 its arc's height.
        /// </summary>
        WaterFired = 29,

        /// <summary>
        /// A water shot landed: ThrowId is the shot, A where and Value2 how high (story 101), Other the monster it hit or
        /// -1, Value the damage; Value3 is 1 when it was spent in the air at its range (story 112).
        /// </summary>
        WaterLanded = 30,

        /// <summary>The weapon in hand wore out or was thrown away: Size its kind, A where the monster stands.</summary>
        WeaponBroken = 31,

        /// <summary>A monster got on the Ferris wheel and rode it off its stand (story 078): A where.</summary>
        WheelBoarded = 35,

        /// <summary>The rider got off (or fell off): A where the wheel is.</summary>
        WheelLeft = 36,

        /// <summary>The wheel broke: A where; Value why (0 the buildings it flattened, 1 a monster it hit, 2 its time ran out).</summary>
        WheelBroken = 37,

        /// <summary>The wheel rolled into the sea: A where.</summary>
        WheelSunk = 38,

        /// <summary>The wheel stands on its stand again: A where.</summary>
        WheelRestored = 39,

        /// <summary>
        /// A grab found only a tower in reach, by a monster not raging (stories 081, 083, 089): Building the tower,
        /// A where it stands. The tower only shudders.
        /// </summary>
        GrabRefused = 40,

        /// <summary>
        /// The sea began to rise to its next circle (story 084): Size the stage (1 for the first), A the circle's
        /// middle, Value its radius, Value2 the seconds it takes to get there.
        /// </summary>
        SeaRising = 41,

        // 42 was FinaleOpened (story 084); the finale went with story 089.

        /// <summary>A monster began to rage (story 086): A where it stands, Value its health then.</summary>
        RageStarted = 43,

        /// <summary>A monster's rage ended (healed above the line, or knocked down): A where it stands.</summary>
        RageEnded = 44,

        /// <summary>
        /// A slap with nobody in reach swung at the air (story 097): Monster the slapper, A where it stands. Its
        /// cooldown runs as after a slap that lands.
        /// </summary>
        SlapMissed = 45,

        /// <summary>
        /// What the sea took from a monster standing in it since the last such note (story 123): Monster the
        /// monster, A where it stands, Value the health lost, Value2 its health now. Told every
        /// <see cref="GameConfig.SeaHurtNoteSeconds"/> it stands there, and at once when the sea knocks it out.
        /// </summary>
        SeaHurt = 46
    }

    /// <summary>A shot in the air on a low arc like a small throw: a shell from a tank in hand (story 074) or a water shot (see <see cref="ShotSpec"/>).</summary>
    public sealed class ShotState
    {
        public ushort Id;
        public int Shooter;
        public int Tank;

        /// <summary>A water gun's shot (story 076) rather than a tank's shell.</summary>
        public bool Water;
        public Vector2 Origin;
        public Vector2 Target;
        public float OriginHeight;
        public float ArcHeight;
        public float Duration;
        public float Elapsed;

        /// <summary>How high it ends (story 101): 0 on the ground, the height where it runs into a building.</summary>
        public float EndHeight;

        /// <summary>The building it runs into (story 101), or -1 when it comes down where it was aimed.</summary>
        public int Blocker = -1;

        public float Progress => Duration > 0f ? Mathf.Clamp01(Elapsed / Duration) : 1f;

        /// <summary>Where it is along its path at 0..1 progress.</summary>
        public Vector3 At(float progress)
        {
            return ThrowArc.Evaluate(Origin, Target, OriginHeight, EndHeight, ArcHeight, progress);
        }
    }

    /// <summary>
    /// Where a water stream meets a monster's body (story 112): an upright cylinder around the monster's middle, from
    /// its feet to the top of its body.
    /// </summary>
    public static class StreamBodies
    {
        /// <summary>
        /// The first part of the way (0..1) from <paramref name="from"/> to <paramref name="to"/> that is inside the
        /// cylinder of <paramref name="radius"/> around <paramref name="center"/>, from <paramref name="bottom"/> up to
        /// <paramref name="top"/>. False when the way never is.
        /// </summary>
        public static bool Enters(Vector3 from, Vector3 to, Vector2 center, float radius, float bottom, float top, out float t)
        {
            t = 0f;
            float enter = 0f;
            float leave = 1f;

            // The height: between the bottom and the top.
            float rise = to.y - from.y;
            if (Mathf.Abs(rise) < 0.000001f)
            {
                if (from.y < bottom || from.y > top)
                {
                    return false;
                }
            }
            else
            {
                float first = (bottom - from.y) / rise;
                float second = (top - from.y) / rise;
                enter = Mathf.Max(enter, Mathf.Min(first, second));
                leave = Mathf.Min(leave, Mathf.Max(first, second));
            }

            // Across: within the radius of the middle.
            var start = new Vector2(from.x - center.x, from.z - center.y);
            var step = new Vector2(to.x - from.x, to.z - from.z);
            float a = step.sqrMagnitude;
            float c = start.sqrMagnitude - (radius * radius);
            if (a < 0.000001f)
            {
                if (c > 0f)
                {
                    return false;
                }
            }
            else
            {
                float b = 2f * Vector2.Dot(start, step);
                float discriminant = (b * b) - (4f * a * c);
                if (discriminant < 0f)
                {
                    return false;
                }

                float root = Mathf.Sqrt(discriminant);
                enter = Mathf.Max(enter, (-b - root) / (2f * a));
                leave = Mathf.Min(leave, (-b + root) / (2f * a));
            }

            if (enter > leave)
            {
                return false;
            }

            t = enter;
            return true;
        }
    }

    /// <summary>
    /// What makes one kind of shot (a tank's shell, story 074, or a water gun's shot, story 076): how far and high
    /// it flies, how long, and what it does where it lands. The rules fire and land both with these, and the AI
    /// leads its aim by the same flight time.
    /// </summary>
    public struct ShotSpec
    {
        public bool Water;
        public float Range;

        /// <summary>How high above the shooter's feet the shot starts.</summary>
        public float MuzzleHeight;
        public float ArcHeight;
        public float FlightBaseSeconds;
        public float FlightSecondsPerMeter;

        /// <summary>How near a body's edge has to be to where the shot lands to be hit.</summary>
        public float HitRadius;
        public float Damage;
        public float KnockbackSpeed;
        public float StunSeconds;
        public HitKind Hit;

        /// <summary>How long the shot is in the air going this far.</summary>
        public float FlightSeconds(float distance)
        {
            return FlightBaseSeconds + (FlightSecondsPerMeter * distance);
        }
    }

    /// <summary>
    /// Which defence tank a monster would pull up (story 074): one standing in reach, not knocked out, not
    /// hidden and in nobody's hands, with the crosshair on it (story 096: the aim point within the slack of its
    /// body), scored like a building (the aim point's distance plus a quarter of the monster's), so the rules can
    /// weigh it against the building it might take instead.
    /// </summary>
    public static class TankTargeting
    {
        /// <summary>The defence's alert state for a tank knocked out (its AlertState.Disabled).</summary>
        public const byte KnockedOut = 4;

        /// <summary>The tank to pull, or -1; <paramref name="score"/> is its score, lower is better.</summary>
        /// <param name="reach">How far past the monster's middle the grab reaches (its radius and grab reach).</param>
        /// <param name="halfLength">Half a tank's length: the grab reaches its nearest end.</param>
        /// <param name="slack">How far off the tank's body the aim point may be (story 096).</param>
        public static int Find(Vector2 monster, Vector2 aim, float reach, float slack, float halfLength, int count, System.Func<int, TankState> tankAt, System.Func<int, bool> taken, out float score)
        {
            int best = -1;
            score = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                TankState tank = tankAt(i);
                if (tank.Hidden || tank.Alert == KnockedOut || taken(i))
                {
                    continue;
                }

                var at = new Vector2(tank.Position.x, tank.Position.z);
                float distance = Mathf.Max(0f, (at - monster).magnitude - halfLength);
                if (distance > reach)
                {
                    continue;
                }

                float onTank = AimDistance(aim, at, halfLength);
                if (onTank > slack)
                {
                    continue;
                }

                float candidate = onTank + (distance * 0.25f);
                if (candidate < score)
                {
                    score = candidate;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>How far the aim point is from a tank's body.</summary>
        public static float AimDistance(Vector2 aim, Vector2 tank, float halfLength)
        {
            return Mathf.Max(0f, (aim - tank).magnitude - halfLength);
        }
    }

    /// <summary>
    /// One city defence tank as every machine draws it (story 073). The host's defence force drives the
    /// tanks with its own path finding and physics and writes their pose here each frame; the state the
    /// host sends carries it to the clients. The rules themselves do not move tanks.
    /// </summary>
    public struct TankState
    {
        /// <summary>The middle of the hull, in the world.</summary>
        public Vector3 Position;

        /// <summary>The hull's turn, in degrees: about the vertical, then its nose up and its side tilt (a flung tank tumbles).</summary>
        public float Yaw;
        public float Pitch;
        public float Roll;

        /// <summary>The turret's turn on the hull, in degrees.</summary>
        public float TurretYaw;

        /// <summary>What the tank is doing, as the defence's alert states number it (Disabled when flattened).</summary>
        public byte Alert;

        /// <summary>Not drawn: broken in a monster's hands and waiting to come back on its route (story 074).</summary>
        public bool Hidden;
    }

    /// <summary>Compact event record. Field meaning depends on <see cref="Kind"/>; see GameSimulation.</summary>
    public struct SimEvent : INetworkSerializable
    {
        public SimEventKind Kind;
        public sbyte Monster;
        public sbyte Other;
        public short Building;
        public ushort ThrowId;
        public byte Size;
        public Vector2 A;
        public Vector2 B;
        public float Value;
        public float Value2;
        public float Value3;

        /// <summary>For the start of a flight (story 101): the height where it ends, 0 on the ground.</summary>
        public float Value4;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Kind);
            serializer.SerializeValue(ref Monster);
            serializer.SerializeValue(ref Other);
            serializer.SerializeValue(ref Building);
            serializer.SerializeValue(ref ThrowId);
            serializer.SerializeValue(ref Size);
            serializer.SerializeValue(ref A);
            serializer.SerializeValue(ref B);
            serializer.SerializeValue(ref Value);
            serializer.SerializeValue(ref Value2);
            serializer.SerializeValue(ref Value3);
            serializer.SerializeValue(ref Value4);
        }
    }

    /// <summary>Shared ballistic path used by the rules and by the visuals.</summary>
    public static class ThrowArc
    {
        /// <summary>
        /// The arc height that makes a flight of this many seconds fall under this gravity (story 100). Along
        /// <see cref="Evaluate"/> the height is a parabola in time whose fall is 8 x arcHeight / seconds squared,
        /// whatever the launch height, so every throw given its arc from here falls the same.
        /// </summary>
        public static float HeightFor(float gravity, float seconds)
        {
            return gravity * seconds * seconds / 8f;
        }

        /// <summary>World position along the arc at 0..1 progress, for a flight that comes down on the ground.</summary>
        public static Vector3 Evaluate(Vector2 origin, Vector2 target, float originHeight, float arcHeight, float progress)
        {
            return Evaluate(origin, target, originHeight, 0f, arcHeight, progress);
        }

        /// <summary>
        /// World position along the arc at 0..1 progress, for a flight that ends this high: on the ground, or where it
        /// runs into a building (story 101).
        /// </summary>
        public static Vector3 Evaluate(Vector2 origin, Vector2 target, float originHeight, float endHeight, float arcHeight, float progress)
        {
            Vector2 ground = Vector2.Lerp(origin, target, progress);
            return new Vector3(ground.x, HeightAt(originHeight, endHeight, arcHeight, progress), ground.y);
        }

        /// <summary>The height along the arc at 0..1 progress.</summary>
        public static float HeightAt(float originHeight, float endHeight, float arcHeight, float progress)
        {
            return originHeight + ((endHeight - originHeight) * progress) + (arcHeight * 4f * progress * (1f - progress));
        }

        /// <summary>
        /// World position at 0..1 progress along the same arc drawn between two points in the air (a water drop
        /// from the gun's nozzle, a tank's shell): the straight line between them, raised by the arc.
        /// </summary>
        public static Vector3 Evaluate(Vector3 from, Vector3 to, float arcHeight, float progress)
        {
            return Vector3.Lerp(from, to, progress) + (Vector3.up * (arcHeight * 4f * progress * (1f - progress)));
        }

        /// <summary>Limits an aim point to a range from where it is thrown or shot, and to the arena.</summary>
        public static Vector2 ClampAim(GameConfig config, Vector2 from, Vector2 aim, float maxRange)
        {
            Vector2 target = from + Vector2.ClampMagnitude(aim - from, maxRange);
            float limit = config.ArenaHalfSize;
            target.x = Mathf.Clamp(target.x, -limit, limit);
            target.y = Mathf.Clamp(target.y, -limit, limit);
            return target;
        }
    }

    /// <summary>
    /// The whole path of a flight as the rules start it (story 101): a thrown building or a shot, along
    /// <see cref="ThrowArc"/>. A flight that runs into a standing building is cut short where it touches it.
    /// </summary>
    public struct FlightPath
    {
        public Vector2 Origin;
        public Vector2 Target;
        public float OriginHeight;

        /// <summary>How high it ends: 0 on the ground, the height where it runs into a building.</summary>
        public float EndHeight;
        public float ArcHeight;
        public float Duration;

        /// <summary>The building it runs into, or -1 when it comes down where it was aimed.</summary>
        public int Blocker;

        public bool Blocked => Blocker >= 0;

        /// <summary>Where it ends, in the world.</summary>
        public Vector3 End => new Vector3(Target.x, EndHeight, Target.y);

        /// <summary>A flight that comes down on the ground where it was aimed, not yet checked for buildings.</summary>
        public static FlightPath Open(Vector2 origin, Vector2 target, float originHeight, float endHeight, float arcHeight, float duration)
        {
            return new FlightPath
            {
                Origin = origin,
                Target = target,
                OriginHeight = originHeight,
                EndHeight = endHeight,
                ArcHeight = arcHeight,
                Duration = duration,
                Blocker = -1
            };
        }

        /// <summary>Where it is along its path at 0..1 progress.</summary>
        public Vector3 At(float progress)
        {
            return ThrowArc.Evaluate(Origin, Target, OriginHeight, EndHeight, ArcHeight, progress);
        }
    }

    /// <summary>
    /// What a flight runs into (story 101): the standing buildings, each a box of its footprint and height. A thrown
    /// building, a water shot or a shell that touches one stops there, at the wall or on the roof; one that goes over
    /// it goes on.
    /// </summary>
    public static class FlightBlocking
    {
        /// <summary>
        /// The first progress (0..1) at which the path is inside the box: the footprint square around
        /// <paramref name="center"/> of half size <paramref name="halfSize"/>, from the ground up to
        /// <paramref name="height"/>. False when it never is, or when it starts inside the footprint (a tank's muzzle
        /// against a wall: that building is not in its way).
        /// </summary>
        public static bool Contact(in FlightPath path, Vector2 center, float halfSize, float height, out float progress)
        {
            progress = 1f;
            if (Mathf.Abs(path.Origin.x - center.x) < halfSize && Mathf.Abs(path.Origin.y - center.y) < halfSize)
            {
                return false;
            }

            // Where the ground track is over the footprint: one slab along x, one along z.
            Vector2 along = path.Target - path.Origin;
            float enter = 0f;
            float leave = 1f;
            if (!Slab(path.Origin.x, along.x, center.x - halfSize, center.x + halfSize, ref enter, ref leave)
                || !Slab(path.Origin.y, along.y, center.y - halfSize, center.y + halfSize, ref enter, ref leave))
            {
                return false;
            }

            // Low enough as it comes over the footprint's edge: it runs into the wall.
            if (ThrowArc.HeightAt(path.OriginHeight, path.EndHeight, path.ArcHeight, enter) <= height)
            {
                progress = enter;
                return true;
            }

            // Over the roof's edge: it may still come down onto the roof before it is past the building.
            if (FirstDescentTo(in path, height, enter, out float down) && down <= leave)
            {
                progress = down;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The first standing building the path runs into and the progress where it does, or -1. Each box is made
        /// <paramref name="padding"/> larger all round but underneath: the size of what flies.
        /// </summary>
        public static int FirstBuilding(in FlightPath path, float padding, BuildingPlacement[] layout, GameConfig config, System.Func<int, bool> isStanding, out float progress)
        {
            int best = -1;
            progress = 1f;
            for (int i = 0; i < layout.Length; i++)
            {
                if (!isStanding(i))
                {
                    continue;
                }

                BuildingSpec spec = config.SpecOf(layout[i].Size);
                if (Contact(in path, layout[i].Position, spec.FootprintHalfSize + padding, spec.Height + padding, out float contact)
                    && (best < 0 || contact < progress))
                {
                    best = i;
                    progress = contact;
                }
            }

            return best;
        }

        /// <summary>
        /// The path as it really flies: cut short where it first runs into a standing building, or as it is when
        /// nothing is in its way.
        /// </summary>
        public static FlightPath Stop(in FlightPath path, float padding, BuildingPlacement[] layout, GameConfig config, System.Func<int, bool> isStanding)
        {
            int building = FirstBuilding(in path, padding, layout, config, isStanding, out float progress);
            return building >= 0 ? CutAt(in path, progress, building) : path;
        }

        /// <summary>
        /// The same flight ending at this progress, where it touched <paramref name="blocker"/>: the same arc, so it
        /// falls under the same gravity (story 100). Cut at e, it takes e of the time and its arc is e squared as high.
        /// </summary>
        public static FlightPath CutAt(in FlightPath path, float progress, int blocker)
        {
            float cut = Mathf.Clamp01(progress);
            Vector3 end = path.At(cut);
            return new FlightPath
            {
                Origin = path.Origin,
                Target = new Vector2(end.x, end.z),
                OriginHeight = path.OriginHeight,
                EndHeight = end.y,
                ArcHeight = path.ArcHeight * cut * cut,
                Duration = path.Duration * cut,
                Blocker = blocker
            };
        }

        /// <summary>
        /// Where a ray first meets a standing building's box, as the rules have it (story 101: the crosshair stops on
        /// one), within <paramref name="maxDistance"/>. False when it meets none. A box the ray starts in is not met.
        /// </summary>
        public static bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, BuildingPlacement[] layout, GameConfig config, System.Func<int, bool> isStanding, out float distance)
        {
            distance = maxDistance;
            bool found = false;
            for (int i = 0; i < layout.Length; i++)
            {
                if (!isStanding(i))
                {
                    continue;
                }

                BuildingSpec spec = config.SpecOf(layout[i].Size);
                float half = spec.FootprintHalfSize;
                float enter = 0f;
                float leave = distance;
                if (Slab(origin.x, direction.x, layout[i].Position.x - half, layout[i].Position.x + half, ref enter, ref leave)
                    && Slab(origin.y, direction.y, 0f, spec.Height, ref enter, ref leave)
                    && Slab(origin.z, direction.z, layout[i].Position.y - half, layout[i].Position.y + half, ref enter, ref leave)
                    && enter > 0f && enter < distance)
                {
                    distance = enter;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Narrows [enter, leave] to where start + t x step lies between low and high; false when that is empty.</summary>
        static bool Slab(float start, float step, float low, float high, ref float enter, ref float leave)
        {
            if (Mathf.Abs(step) < 0.000001f)
            {
                return start >= low && start <= high;
            }

            float first = (low - start) / step;
            float second = (high - start) / step;
            enter = Mathf.Max(enter, Mathf.Min(first, second));
            leave = Mathf.Min(leave, Mathf.Max(first, second));
            return enter <= leave;
        }

        /// <summary>
        /// The first progress after <paramref name="from"/> at which the path comes down to this height: the later
        /// root of HeightAt(p) = height, where the path is falling.
        /// </summary>
        static bool FirstDescentTo(in FlightPath path, float height, float from, out float progress)
        {
            // HeightAt(p) = h0 + (h1 - h0) p + 4A p (1 - p) = a p^2 + b p + c, here set equal to height.
            float a = -4f * path.ArcHeight;
            float b = (path.EndHeight - path.OriginHeight) + (4f * path.ArcHeight);
            float c = path.OriginHeight - height;
            progress = 1f;
            if (Mathf.Abs(a) < 0.000001f)
            {
                if (b >= 0f)
                {
                    return false;
                }

                progress = -c / b;
                return progress >= from;
            }

            float discriminant = (b * b) - (4f * a * c);
            if (discriminant < 0f)
            {
                return false;
            }

            float root = Mathf.Sqrt(discriminant);
            float low = (-b - root) / (2f * a);
            float high = (-b + root) / (2f * a);
            if (low > high)
            {
                (low, high) = (high, low);
            }

            // Of the two crossings, the first after from where the path is on its way down.
            if (low >= from && (2f * a * low) + b <= 0f)
            {
                progress = low;
                return true;
            }

            if (high >= from && (2f * a * high) + b <= 0f)
            {
                progress = high;
                return true;
            }

            return false;
        }
    }

    /// <summary>Chooses which building a monster's grab takes.</summary>
    public static class GrabTargeting
    {
        /// <summary>
        /// True when a monster can pull up a building of this size: a tower only while it rages (story 089; it took
        /// the power boost until story 083, then the finale), anything else always.
        /// </summary>
        public static bool CanLift(BuildingSize size, bool raging)
        {
            return size != BuildingSize.Huge || raging;
        }

        /// <summary>
        /// Among standing buildings within reach, returns the one the crosshair is on (story 096: the aim point within
        /// <paramref name="slack"/> of its footprint, which is where a wall or roof the crosshair touches stands), the
        /// nearest the aim point if it is on several. Returns -1 when the crosshair is on none in reach.
        /// </summary>
        public static int Find(Vector2 monster, Vector2 aim, float reach, float slack, BuildingPlacement[] layout, GameConfig config, System.Func<int, bool> isStanding)
        {
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < layout.Length; i++)
            {
                float halfSize = config.SpecOf(layout[i].Size).FootprintHalfSize;
                if (!IsInReach(monster, reach, in layout[i], config, out float distance) || !isStanding(i))
                {
                    continue;
                }

                float onBuilding = CollisionMath.DistanceToSquare(aim, layout[i].Position, halfSize);
                if (onBuilding > slack)
                {
                    continue;
                }

                float score = onBuilding + (distance * 0.25f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Lists every standing building within reach: all the ones a grab could take from here,
        /// whichever way the monster looks. The one <see cref="Find"/> returns is always among them.
        /// </summary>
        /// <param name="results">Emptied, then filled with the buildings' indices in layout order.</param>
        public static void FindAllInReach(Vector2 monster, float reach, BuildingPlacement[] layout, GameConfig config, System.Func<int, bool> isStanding, System.Collections.Generic.List<int> results)
        {
            results.Clear();
            for (int i = 0; i < layout.Length; i++)
            {
                if (IsInReach(monster, reach, in layout[i], config, out float _) && isStanding(i))
                {
                    results.Add(i);
                }
            }
        }

        /// <summary>A building's score as <see cref="Find"/> weighs it, to compare with a tank's (story 074).</summary>
        public static float Score(Vector2 monster, Vector2 aim, in BuildingPlacement building, GameConfig config)
        {
            float halfSize = config.SpecOf(building.Size).FootprintHalfSize;
            return CollisionMath.DistanceToSquare(aim, building.Position, halfSize) + (CollisionMath.DistanceToSquare(monster, building.Position, halfSize) * 0.25f);
        }

        static bool IsInReach(Vector2 monster, float reach, in BuildingPlacement building, GameConfig config, out float distance)
        {
            distance = CollisionMath.DistanceToSquare(monster, building.Position, config.SpecOf(building.Size).FootprintHalfSize);
            return distance <= reach;
        }

    }

    /// <summary>Circle-versus-box resolution for monster collisions on the ground plane.</summary>
    public static class CollisionMath
    {
        /// <summary>Returns the circle centre moved so the circle no longer overlaps the square.</summary>
        public static Vector2 PushOutOfSquare(Vector2 point, float radius, Vector2 center, float halfSize)
        {
            return PushOutOfBox(point, radius, center, new Vector2(halfSize, halfSize));
        }

        /// <summary>Returns the circle centre moved so the circle no longer overlaps the rectangle.</summary>
        public static Vector2 PushOutOfBox(Vector2 point, float radius, Vector2 center, Vector2 halfSize)
        {
            float dx = point.x - center.x;
            float dy = point.y - center.y;
            float clampedX = Mathf.Clamp(dx, -halfSize.x, halfSize.x);
            float clampedY = Mathf.Clamp(dy, -halfSize.y, halfSize.y);
            float edgeX = dx - clampedX;
            float edgeY = dy - clampedY;
            float squared = (edgeX * edgeX) + (edgeY * edgeY);
            if (squared >= radius * radius)
            {
                return point;
            }

            if (squared > 0.000001f)
            {
                float distance = Mathf.Sqrt(squared);
                float push = (radius - distance) / distance;
                return new Vector2(point.x + (edgeX * push), point.y + (edgeY * push));
            }

            float pushX = halfSize.x - Mathf.Abs(dx) + radius;
            float pushY = halfSize.y - Mathf.Abs(dy) + radius;
            return pushX < pushY
                ? new Vector2(point.x + (Mathf.Sign(dx) * pushX), point.y)
                : new Vector2(point.x, point.y + (Mathf.Sign(dy) * pushY));
        }

        /// <summary>Distance from a point to the edge of a rectangle; zero when inside.</summary>
        public static float DistanceToBox(Vector2 point, Vector2 center, Vector2 halfSize)
        {
            float dx = Mathf.Max(Mathf.Abs(point.x - center.x) - halfSize.x, 0f);
            float dy = Mathf.Max(Mathf.Abs(point.y - center.y) - halfSize.y, 0f);
            return Mathf.Sqrt((dx * dx) + (dy * dy));
        }

        /// <summary>Distance from a point to the edge of a square; zero when inside.</summary>
        public static float DistanceToSquare(Vector2 point, Vector2 center, float halfSize)
        {
            return DistanceToBox(point, center, new Vector2(halfSize, halfSize));
        }
    }
}
