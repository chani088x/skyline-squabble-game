using System;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>Building weight classes (design/game-brief.md, Core loop).</summary>
    public enum BuildingSize : byte
    {
        Small = 0,
        Medium = 1,
        Large = 2,

        /// <summary>A downtown tower (story 081): pulled up only in the finale, never broken by a blast.</summary>
        Huge = 3
    }

    /// <summary>One rise of the sea (story 084): when it begins, how long it takes, the dry circle it leaves.</summary>
    [Serializable]
    public struct SeaStage
    {
        /// <summary>Seconds left in the match when the water begins to rise.</summary>
        public float StartsAt;

        /// <summary>Seconds the water takes to reach the new circle.</summary>
        public float Seconds;

        /// <summary>The dry circle's radius afterwards, in metres.</summary>
        public float Radius;
    }

    /// <summary>Tuning for one building weight class.</summary>
    [Serializable]
    public struct BuildingSpec
    {
        public float GrabSeconds;
        public float CarrySpeedMultiplier;
        public float Damage;
        public float BlastRadius;
        public float MaxRange;
        public float FootprintHalfSize;
        public float Height;
        public float FlightBaseSeconds;
        public float FlightSecondsPerMeter;

        /// <summary>
        /// How long a building of this class is in the air thrown this far. How high it goes follows from this and
        /// the one gravity every thrown building falls under (story 100, <see cref="GameConfig.ThrowGravity"/>).
        /// </summary>
        public float FlightSeconds(float distance)
        {
            return FlightBaseSeconds + (FlightSecondsPerMeter * distance);
        }
    }

    /// <summary>One building slot in the world.</summary>
    [Serializable]
    public struct BuildingPlacement
    {
        public Vector2 Position;
        public BuildingSize Size;
        public byte Variant;
        public byte QuarterTurns;
        public byte TintIndex;

        public BuildingPlacement(float x, float z, BuildingSize size)
        {
            Position = new Vector2(x, z);
            Size = size;
            Variant = 0;
            QuarterTurns = 0;
            TintIndex = 0;
        }
    }

    /// <summary>Tuning for the single-player opponent (MVP feature 4).</summary>
    [Serializable]
    public struct AiProfile
    {
        public float ReactionSeconds;
        public float DodgeChance;
        public float AimErrorRadius;
        public float ThrowDelaySeconds;
        public float LeadFactor;
        public float RetargetSeconds;
        public float DodgeDashChance;
        public float ThreatMargin;
        public float DistanceWeight;
        public float SmallBuildingScore;
        public float MediumBuildingScore;
        public float LargeBuildingScore;
        public float PreferredRangeFactor;
        public float StuckSeconds;
        public float StuckDistance;
        public float SidestepSeconds;
        public float DodgeJumpChance;
        public float DodgeJumpLeadSeconds;
    }

    /// <summary>
    /// Every gameplay number in the game. Lives in a ScriptableObject asset so balance can change
    /// without code changes. Field initialisers are the shipped defaults.
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "Skyline Squabble/Game Config")]
    public sealed class GameConfig : ScriptableObject
    {
        [Header("Match")]
        public float CountdownSeconds = 3f;
        public float MatchSeconds = 150f;
        public float MaxHealth = 100f;

        /// <summary>Rounds a monster must win to take the set; the score starts again after that.</summary>
        public int RoundsToWinSet = 2;

        /// <summary>
        /// Seconds the result of a round stays up before the next round of the same set begins by
        /// itself. A round that decides the set waits for a rematch instead. Story 039.
        /// </summary>
        public float NextRoundDelaySeconds = 5f;

        /// <summary>
        /// The longest the host waits, before a round, for every machine to load the map (story 118). After it the
        /// round begins without whoever is still loading; they join it when they are done.
        /// </summary>
        public float MapLoadWaitSeconds = 20f;

        /// <summary>
        /// The map's introduction before a match's first round (story 126), which that round's countdown is longer
        /// by; see <see cref="MapIntro"/>. This is how long the camera first stands still where its turn begins, in
        /// seconds: the loading screen lifts meanwhile, so the whole turn is seen.
        /// </summary>
        public float MapIntroLeadSeconds = 0.8f;

        /// <summary>How long the camera then turns round the city, in seconds.</summary>
        public float MapIntroCitySeconds = 3f;

        /// <summary>How far round the city that turn goes, in degrees: 360 is once round.</summary>
        public float MapIntroTurnDegrees = 360f;

        /// <summary>How long the map's Ferris wheel is shown after the turn, with its name, in seconds. A map without one shows none.</summary>
        public float MapIntroGimmickSeconds = 2.5f;

        /// <summary>The turn's circle: how far from the middle of the map the camera goes round, in metres.</summary>
        public float MapIntroEyeDistance = 175f;

        /// <summary>How high the turning camera is, in metres.</summary>
        public float MapIntroEyeHeight = 72f;

        /// <summary>How high above the middle of the map the turning camera looks, in metres.</summary>
        public float MapIntroLookHeight = 22f;

        /// <summary>The wheel's picture: how far from the wheel's axle the camera stands, in metres.</summary>
        public float MapIntroGimmickDistance = 95f;

        /// <summary>How far above the axle that camera is, in metres.</summary>
        public float MapIntroGimmickLift = 8f;

        /// <summary>The share of its distance the camera comes nearer while the wheel is shown.</summary>
        public float MapIntroGimmickPush = 0.1f;

        /// <summary>
        /// An online round shorter than this does not go on the record or towards achievements, nor
        /// does one in which the opponent never acted (SEC-007).
        /// </summary>
        public float OnlineCreditMinimumSeconds = 15f;

        /// <summary>The most one online round may add to any one achievement count.</summary>
        public int RoundCountCap = 30;

        [Header("World")]
        public bool UseCityLayout = true;
        public int CitySeed = 20261110;
        public float ArenaHalfSize = 196f;
        public Vector2 SpawnPoint = new Vector2(-60f, -60f);
        public float SpawnMinSeparation = 90f;
        public float SpawnMaxSeparation = 220f;

        [Header("Movement")]
        public float MonsterScale = 2f;
        public float MonsterRadius = 3f;
        public float MoveSpeed = 14f;
        public float Acceleration = 90f;
        public float DashSpeed = 42f;
        public float DashSeconds = 0.18f;
        public float DashCooldownSeconds = 1.3f;

        [Header("Jump")]
        public float JumpSpeed = 30f;
        public float AirJumpSpeed = 26f;
        public float JumpGravity = 70f;
        public float JumpCutFactor = 0.45f;
        public int MaxAirJumps = 1;
        public float AirAcceleration = 45f;
        public float JumpBufferSeconds = 0.12f;
        public float BlastDodgeHeight = 3.5f;
        [Tooltip("How much higher or lower than the slapper a monster may be and still be slapped, in metres (story 109: 8, was 4).")]
        public float SlapReachHeight = 8f;

        [Header("Course: devices, extra buildings and fences laid over the city; none in a normal match")]
        public CourseLayout Course;
        public bool Endless;
        public bool TrainingDummy;
        public float DummyRegenPerSecond = 8f;
        public float StartHealth;
        public float DoorPassableAt = 0.9f;
        public float DoorKeyReach = 1.5f;
        public float DeviceTriggerMaxHeight = 0.6f;
        public float SnackHeal = 25f;

        public const int ItemKindCount = 3;

        [Header("Things on the ground (story 075): snacks rise during a match")]
        [Tooltip("Off on the training ground.")]
        public bool GroundItems = true;

        [Tooltip("Seconds of fighting before the first thing rises.")]
        public float GroundItemFirstSeconds = 10f;

        public float GroundItemIntervalSeconds = 8f;
        public int GroundItemMax = 6;

        [Tooltip("How far a new thing rises from every other thing and every monster.")]
        public float GroundItemSpacing = 8f;

        [Tooltip("In the city, the share of tries that look at the open ground of a plaza or park rather than along a road.")]
        public float GroundItemOpenGroundShare = 0.25f;

        [Tooltip("A monster picks a thing up when its body reaches this far round it.")]
        public float GroundItemRadius = 1.5f;

        [Tooltip("Only near the ground: a monster jumping over a thing leaves it.")]
        public float GroundItemPickupMaxHeight = 2f;

        [Tooltip("Health a small, a middle and a large snack give.")]
        public float[] SnackHeals = { 12f, 20f, 35f };

        [Tooltip("How often a small, a middle and a large snack rise, compared with each other.")]
        public float[] SnackWeights = { 5f, 3.5f, 1.5f };


        [Tooltip("Seconds the monster stands still to eat a snack.")]
        public float SnackEatSeconds = 0.8f;

        [Tooltip("How near a snack has to be for the computer opponent to go for it.")]
        public float AiSnackSeekRange = 20f;

        [Tooltip("The computer opponent eats below this share of its health, when the opponent is far enough.")]
        public float AiEatBelowHealthShare = 0.5f;

        public float AiEatSafeDistance = 25f;

        [Tooltip("Story 121 (\"NPC가 뒤에 있는 나를 때림. 고개를 안 돌렸음\"): how long the computer opponent must have had its opponent in front of where it faces before it slaps, in seconds. The drawn body takes about this long to turn.")]
        public float AiSlapTurnSeconds = 0.2f;

        [Header("Weapons (story 076): toys that rise with the snacks and are held in the hand")]
        [Tooltip("How often a hammer and a water gun rise, against the snacks' weights.")]
        public float[] WeaponWeights = { 2.5f, 2.5f };

        [Header("Ferris wheel ticket (story 087): rises with the snacks, one ride before the finale")]
        [Tooltip("How often a ticket rises, against the snacks' and weapons' weights; only while the wheel stands, before the finale, and with no other ticket in play.")]
        public float WheelTicketWeight = 1.2f;

        [Tooltip("Story 099: a weapon or a tank in hand is gone this many seconds after it was taken, if its swings or shots last that long. Things on the ground do not run out.")]
        public float HandItemSeconds = 15f;

        [Tooltip("Swings in a hammer, hit or miss; the last one breaks it.")]
        public int HammerUses = 4;

        public float HammerDamage = 14f;

        [Tooltip("How far from the middle of the body a swing reaches, in metres (a slap's reach is SlapRange).")]
        public float HammerRange = 12f;

        [Tooltip("How far above or below a swing reaches, in metres.")]
        public float HammerReachHeight = 4f;

        public float HammerCooldownSeconds = 0.6f;
        public float HammerStunSeconds = 0.3f;
        public float HammerKnockbackSpeed = 26f;

        [Tooltip("Shots in a water gun; firing the last breaks it.")]
        public int WaterShots = 8;

        [Tooltip("Story 098: 6 then; a fleeing player wore the chaser down from afar.")]
        public float WaterDamage = 4f;

        public float WaterIntervalSeconds = 0.35f;

        [Tooltip("Story 098: 50 m then.")]
        public float WaterRange = 35f;

        [Tooltip("A monster whose body's edge is this near where a shot lands is hit, unless it is high in the air.")]
        public float WaterHitRadius = 1.5f;

        public float WaterFlightBaseSeconds = 0.08f;
        public float WaterFlightSecondsPerMeter = 0.006f;
        [Tooltip("Story 112: 0, the stream flies straight along the crosshair (was 1.2, a low arc to the aim point on the ground).")]
        public float WaterArcHeight = 0f;

        [Tooltip("A water hit barely stops the monster; it is pushed a little.")]
        public float WaterStunSeconds = 0.05f;

        public float WaterKnockbackSpeed = 6f;

        [Tooltip("How high above the feet a water shot starts, in metres (where the gun is held; it only changes how the shot is drawn).")]
        public float WaterMuzzleHeight = 5f;

        [Tooltip("Story 112: how tall a monster's body is to a water stream, from its feet, in metres.")]
        public float WaterBodyHeight = 8f;

        [Tooltip("Story 112: how far off a body's edge a stream still splashes on it, in metres: the stream's own thickness.")]
        public float WaterStreamRadius = 1f;

        [Tooltip("How near a weapon has to be for the computer opponent with an empty hand to go for it.")]
        public float AiWeaponSeekRange = 30f;

        [Header("Huge buildings (story 081): the downtown towers, lifted only in the finale")]
        [Tooltip("The downtown towers are buildings: pulled up in the finale, flattened by the rolling Ferris wheel. Off: immovable blockers, as before.")]
        public bool HugeBuildings = true;

        [Tooltip("A tower's weight class. Its pull is held the whole time (story 084) and long so a hit can stop it; it lands slow and high so it can be dodged.")]
        public BuildingSpec HugeSpec = new BuildingSpec
        {
            GrabSeconds = 2.5f, CarrySpeedMultiplier = 0.45f, Damage = 45f, BlastRadius = 16f,
            MaxRange = 30f, FootprintHalfSize = 7f, Height = 40f,
            FlightBaseSeconds = 0.653f, FlightSecondsPerMeter = 0.0204f
        };

        [Tooltip("Seconds before a tower stands in its slot again (a plain building takes the regrow time above).")]
        public float HugeRegrowSeconds = 60f;

        [Tooltip("How much more the computer opponent wants a tower than a large building in the finale, in metres of detour.")]
        public float AiHugeBuildingScore = 40f;

        [Header("Ferris wheel (story 078): ridden off its stand in the finale, rolling through the city")]
        [Tooltip("Off on the training ground.")]
        public bool FerrisWheel = true;

        [Tooltip("On the compact test arena, which has no park: where its stand is, and whether its plane runs along x (else along z).")]
        public Vector2 CompactWheelHome = Vector2.zero;
        public bool CompactWheelAlongX;

        [Tooltip("Its radius, in metres; a rolling wheel's axle is this high.")]
        public float WheelRadius = 18f;

        [Tooltip("Half its stand's width across its plane, in metres: a monster this near (plus its body) can get on.")]
        public float WheelStandHalfWidth = 3.5f;

        [Tooltip("Half the rolling wheel's thickness, in metres: what it touches across its plane.")]
        public float WheelHalfThickness = 2f;

        [Tooltip("What it touches along its plane, as a share of its radius either side of where it stands on the ground.")]
        public float WheelReachFactor = 0.8f;

        [Tooltip("How far past touching the stand a monster can still get on with its board key (F), in metres.")]
        public float WheelBoardReach = 2f;

        [Tooltip("Where the rider stands: on top of the wheel.")]
        public float WheelRideHeight = 36f;

        [Tooltip("Its speed, against a monster's running speed; and how fast the move input turns it.")]
        public float WheelSpeedFactor = 1.8f;
        public float WheelTurnDegreesPerSecond = 90f;

        public float WheelMonsterDamage = 35f;
        public float WheelKnockbackSpeed = 30f;
        public float WheelStunSeconds = 0.6f;

        [Tooltip("What it can take on one ride before it breaks (story 122), and what each building it flattens and each monster it hits takes off that.")]
        public float WheelDurability = 100f;
        public float WheelBuildingWear = 17f;
        public float WheelMonsterWear = 50f;

        [Tooltip("A blow on its rider takes the blow's damage times this off the wheel; the rider stays on, unpushed and unstunned.")]
        public float WheelRiderHitWearFactor = 2f;

        [Tooltip("Seconds before it can hit the same monster again.")]
        public float WheelRehitSeconds = 1.5f;

        [Tooltip("Seconds it rolls on alone after its rider gets off, before it breaks.")]
        public float WheelRollSeconds = 6f;

        [Tooltip("Seconds after it breaks or sinks before it stands on its stand again.")]
        public float WheelRespawnSeconds = 45f;

        [Header("Rising sea, the world border (story 084): the dry ground shrinks late in a timed match")]
        [Tooltip("Off: no sea rises (the training ground has no clock, so none rises there anyway).")]
        public bool SeaZone = true;

        [Tooltip("The stages, in order: the seconds left when each begins, how long the water takes to rise, and the dry circle's radius it leaves (metres). Story 110 (\"자기장 속도 약간 줄이게\"): each rise takes a fifth longer than story 084's (20, 15, 15 s); the third begins when the second is done, and the last is done well before the end.")]
        public SeaStage[] SeaStages =
        {
            new SeaStage { StartsAt = 90f, Seconds = 24f, Radius = 110f },
            new SeaStage { StartsAt = 60f, Seconds = 18f, Radius = 60f },
            new SeaStage { StartsAt = 42f, Seconds = 18f, Radius = 30f }
        };

        [Tooltip("Seconds before a stage begins that its circle is shown.")]
        public float SeaWarnSeconds = 10f;

        [Tooltip("Health lost each second in the water; no stun and no push.")]
        public float SeaDamagePerSecond = 4f;

        [Tooltip("Seconds between the notes of what the sea took from a monster standing in it; the screen shows each as a number (story 123).")]
        public float SeaHurtNoteSeconds = 1f;

        [Tooltip("The last circle is around the Ferris wheel or a tower; its middle may be this far from it, in metres.")]
        public float SeaFinalOffset = 8f;

        [Tooltip("How far into the dry circle the computer opponent heads when the water comes, in metres.")]
        public float AiSeaMargin = 12f;

        [Tooltip("With a ticket the computer opponent goes for the Ferris wheel on its stand within this many metres.")]
        public float AiWheelSeekRange = 60f;

        [Header("Rage (stories 086, 089): at low health a monster hits harder, runs and pulls faster, and can pull up a tower")]
        [Tooltip("Off on the training ground.")]
        public bool Rage = true;

        [Tooltip("A monster rages while its health is at or below this; healed above it, the rage ends.")]
        public float RageHealth = 30f;

        [Tooltip("Damage of its throws, slaps, weapons and tank shots, against the usual (not the Ferris wheel's).")]
        public float RageDamageFactor = 1.4f;

        [Tooltip("Its running and dashing speed, against the usual (story 110: 1.35 and the dash too; was 1.2, running only).")]
        public float RageMoveFactor = 1.35f;

        [Tooltip("How much faster it pulls up a building, a tower or a tank.")]
        public float RageGrabSpeedFactor = 1.5f;

        [Header("First-run tutorial (story 079)")]
        [Tooltip("How far the monster walks to pass the moving step, and how far the view turns (all turns added up) to pass the looking step.")]
        public float TutorialMoveMetres = 12f;
        public float TutorialLookDegrees = 90f;

        [Tooltip("Seconds a step that only points at the HUD is shown, and the pause after a done step.")]
        public float TutorialShowSeconds = 2.5f;
        public float TutorialPauseSeconds = 0.8f;

        [Tooltip("How far away the tutorial puts a thing to pick up, and the opponent to slap.")]
        public float TutorialItemMetres = 10f;
        public float TutorialFoeMetres = 6f;

        [Tooltip("The weapon step brings the opponent this near, within the hammer's reach; the snack step leaves the monster this share of its health, so it can eat.")]
        public float TutorialWeaponFoeMetres = 9f;
        public float TutorialSnackHealthShare = 0.7f;

        [Header("Grabbed tanks (story 074): pulled up like a building, five shells through the crosshair")]
        [Tooltip("Seconds to pull a defence tank up.")]
        public float TankGrabSeconds = 0.4f;

        [Tooltip("Half a tank's length, in metres: the grab reaches its nearest end.")]
        public float TankHalfLength = 2.5f;

        [Tooltip("Shells in a tank; firing the last breaks it in hand.")]
        public int TankShots = 5;

        public float TankShotIntervalSeconds = 0.6f;
        [Tooltip("Story 098: 3 then.")]
        public float TankShotDamage = 1f;

        [Tooltip("A monster whose body's edge is this near where a shell lands is hurt, unless it is high in the air.")]
        public float TankShotBlastRadius = 4f;

        [Tooltip("Story 098: 70 m then.")]
        public float TankShotRange = 50f;
        public float TankShotFlightBaseSeconds = 0.3f;
        public float TankShotFlightSecondsPerMeter = 0.012f;
        public float TankShotArcHeight = 4f;
        public float TankShotStunSeconds = 0f;
        public float TankShotKnockbackSpeed = 8f;

        [Tooltip("Walking and dashing speed while a tank is in hand.")]
        public float TankCarrySpeedMultiplier = 0.85f;

        [Tooltip("How near a tank has to be for the computer opponent to go and pull it up rather than a building.")]
        public float AiTankSeekRange = 30f;

        [Header("Grab and melee")]
        public float GrabReach = 4f;

        [Tooltip("Story 096: a building or tank is pulled up only when the crosshair is on it; how far off its body the aim point may be with a mouse (the wall the crosshair touches is the body's edge).")]
        public float GrabAimSlack = 0.3f;

        [Tooltip("Story 096: the same, aimed with a finger or a stick, which point less finely.")]
        public float GrabAimLeeway = 1.5f;

        public float ThrowRecoverySeconds = 0.18f;
        [Tooltip("How far a slap reaches without the body lunging, between the middles of the two bodies, in metres. Story 121: only in front of the monster (SlapFrontHalfAngle); until then a slap also reached this far to the sides and behind.")]
        public float SlapRange = 8.5f;

        [Tooltip("Story 109 (\"따귀를 에임 상관없이 몬스터 앞에 있으면 무조건 맞게 해\"): in front of the monster, within SlapFrontHalfAngle either side of where it faces (the crosshair's way), a slap reaches this far instead, between the middles of the two bodies, in metres, wherever the aim point is.")]
        public float SlapFrontRange = 11f;

        [Tooltip("Story 109: how far either side of where the monster faces counts as in front of it for a slap, in degrees.")]
        public float SlapFrontHalfAngle = 60f;
        public float SlapDamage = 7f;
        public float SlapCooldownSeconds = 0.7f;
        public float SlapKnockbackSpeed = 24f;
        public float SlapStunSeconds = 0.25f;

        [Header("Impact")]
        public float HitStunSeconds = 0.4f;
        public float BlastKnockbackSpeed = 30f;
        public float KnockbackDecay = 60f;
        public float BlastEdgeDamageFactor = 0.5f;
        public float BlastBuildingRadiusFactor = 0.65f;
        public float DirectHitRadius = 3.5f;
        public float DirectHitMaxHeight = 9f;
        public float DirectHitMinProgress = 0.3f;

        [Header("Attacks blocked by buildings (story 101)")]
        [Tooltip("How much bigger than its box a standing building is to a thrown building: the body of what flies, in metres. Less than a monster's radius, so a throw never starts inside one.")]
        public float ThrowBlockPadding = 1.5f;

        [Tooltip("The same for a shell (from a tank in hand or a patrol tank) and a water shot.")]
        public float ShotBlockPadding = 0.5f;

        [Tooltip("A slap or a hammer misses when a standing building is in the way of the line between the two monsters this high above their feet, in metres.")]
        public float StrikeLineHeight = 3f;

        [Tooltip("The largest building a shell breaks when it runs into it; a bigger one, or a tower, stands.")]
        public BuildingSize ShellBreakMaxSize = BuildingSize.Small;

        [Tooltip("Story 100: the one gravity every thrown building falls under, in m/s\u00b2. Raised from 60 to 90 so buildings come down sooner: the flight times were cut by \u221a(60/90) with it, so every throw goes as high as before (a small building thrown 60 m, 1.15 s); each class's flight time stays its own, and how high it goes follows.")]
        public float ThrowGravity = 90f;
        public float CarryHeight = 11f;
        public float RegrowSeconds = 30f;

        [Header("Buildings: Small, Medium, Large")]
        public BuildingSpec[] Specs =
        {
            new BuildingSpec
            {
                GrabSeconds = 0.25f, CarrySpeedMultiplier = 0.92f, Damage = 12f, BlastRadius = 6.5f,
                MaxRange = 60f, FootprintHalfSize = 3f, Height = 6.5f,
                FlightBaseSeconds = 0.367f, FlightSecondsPerMeter = 0.0131f
            },
            new BuildingSpec
            {
                GrabSeconds = 0.5f, CarrySpeedMultiplier = 0.78f, Damage = 22f, BlastRadius = 8.5f,
                MaxRange = 50f, FootprintHalfSize = 4f, Height = 13f,
                FlightBaseSeconds = 0.408f, FlightSecondsPerMeter = 0.0147f
            },
            new BuildingSpec
            {
                GrabSeconds = 0.9f, CarrySpeedMultiplier = 0.6f, Damage = 36f, BlastRadius = 11.5f,
                MaxRange = 40f, FootprintHalfSize = 5f, Height = 24f,
                FlightBaseSeconds = 0.449f, FlightSecondsPerMeter = 0.0163f
            }
        };

        [Header("Compact test arena (half; the other half is point-mirrored)")]
        public BuildingPlacement[] HalfLayout =
        {
            new BuildingPlacement(-22.5f, 22.5f, BuildingSize.Small),
            new BuildingPlacement(-13.5f, 22.5f, BuildingSize.Medium),
            new BuildingPlacement(-4.5f, 22.5f, BuildingSize.Small),
            new BuildingPlacement(4.5f, 22.5f, BuildingSize.Large),
            new BuildingPlacement(-22.5f, 13.5f, BuildingSize.Medium),
            new BuildingPlacement(-4.5f, 13.5f, BuildingSize.Large),
            new BuildingPlacement(13.5f, 13.5f, BuildingSize.Small),
            new BuildingPlacement(-22.5f, 4.5f, BuildingSize.Small),
            new BuildingPlacement(-13.5f, 4.5f, BuildingSize.Large),
            new BuildingPlacement(13.5f, 4.5f, BuildingSize.Medium),
            new BuildingPlacement(22.5f, 4.5f, BuildingSize.Small)
        };

        [Header("AI opponent")]
        public AiProfile Ai = new AiProfile
        {
            ReactionSeconds = 0.4f,
            DodgeChance = 0.6f,
            AimErrorRadius = 4.1f,
            ThrowDelaySeconds = 1f,
            LeadFactor = 0.6f,
            RetargetSeconds = 1.5f,
            DodgeDashChance = 0.35f,
            ThreatMargin = 1.2f,
            DistanceWeight = 1f,
            SmallBuildingScore = 6f,
            MediumBuildingScore = 5f,
            LargeBuildingScore = 1.5f,
            PreferredRangeFactor = 0.8f,
            StuckSeconds = 0.7f,
            StuckDistance = 0.6f,
            SidestepSeconds = 0.5f,
            DodgeJumpChance = 0.4f,
            DodgeJumpLeadSeconds = 0.42f
        };

        public const int DifficultyCount = 3;
        public const int DefaultDifficulty = 1;

        /// <summary>
        /// Opponent tuning for a difficulty: 0 easy, 1 normal, 2 hard. Hard is <see cref="Ai"/> as tuned;
        /// the lower levels react later, dodge less, aim worse and wait longer between throws.
        /// </summary>
        public AiProfile AiFor(int difficulty)
        {
            AiProfile profile = Ai;
            if (difficulty <= 0)
            {
                profile.ReactionSeconds = 0.9f;
                profile.DodgeChance = 0.2f;
                profile.DodgeDashChance = 0.1f;
                profile.AimErrorRadius = 9f;
                profile.ThrowDelaySeconds = 2.6f;
                profile.LeadFactor = 0.1f;
                profile.DodgeJumpChance = 0.05f;
            }
            else if (difficulty == 1)
            {
                profile.ReactionSeconds = 0.6f;
                profile.DodgeChance = 0.42f;
                profile.DodgeDashChance = 0.22f;
                profile.AimErrorRadius = 6.2f;
                profile.ThrowDelaySeconds = 1.6f;
                profile.LeadFactor = 0.35f;
                profile.DodgeJumpChance = 0.2f;
            }

            return profile;
        }

        [NonSerialized] CityLayout _city;
        [NonSerialized] int _activeMap;

        [Header("Online random match (story 088): four players, the best machine hosts through Unity Relay")]
        [Tooltip("How many players a random match waits for.")]
        public int QuickMatchPlayers = 4;

        [Tooltip("Seconds between reads of the match's lobby (Lobby rate limits: keep it at 2 or more).")]
        public float LobbyPollSeconds = 2f;

        [Tooltip("Seconds between the lobby owner's keep-alive calls; Lobby drops a lobby not kept alive for 30 s.")]
        public float LobbyHeartbeatSeconds = 15f;

        [Tooltip("Seconds between looks, while a lobby is not full, for a fuller open lobby to move to (ties: the older), so players who opened lobbies at the same moment meet.")]
        public float LobbyMergeSeconds = 6f;

        [Tooltip("Seconds between reads of the online room list (story 090; Lobby rate limits: keep it at 2 or more).")]
        public float RoomListSeconds = 3f;

        [Tooltip("Longest a game closed while in an online lobby waits for the services to let it go (story 090), so its seat is not left taken.")]
        public float QuitLeaveSeconds = 3f;

        [Tooltip("How a machine's cores, memory and kind make its hosting score; the highest of the four hosts.")]
        public DeviceScoreWeights HostScoreWeights = DeviceScoreWeights.Default;

        [Header("Maps (story 080)")]
        [Tooltip("The maps a game can be played on, in a fixed order the room's announcement names them by. Empty: the city from CitySeed.")]
        public MapDefinition[] Maps = Array.Empty<MapDefinition>();

        /// <summary>The map the world is built from now: an index into <see cref="Maps"/>.</summary>
        public int ActiveMapIndex => Maps != null && Maps.Length > 0 ? Mathf.Clamp(_activeMap, 0, Maps.Length - 1) : 0;

        /// <summary>The map the world is built from now, or null when there are none (the city from CitySeed).</summary>
        public MapDefinition ActiveMap => Maps != null && Maps.Length > 0 ? Maps[ActiveMapIndex] : null;

        /// <summary>How many maps there are to choose from (one at least: the city).</summary>
        public int MapCount => Maps != null && Maps.Length > 0 ? Maps.Length : 1;

        /// <summary>Whether the active map has the park's Ferris wheel (story 078).</summary>
        public bool MapHasFerrisWheel => ActiveMap == null || ActiveMap.FerrisWheel;

        /// <summary>Makes a map the one the next world is built from; the layout is made again from it.</summary>
        public void SelectMap(int index)
        {
            int clamped = Mathf.Clamp(index, 0, MapCount - 1);
            if (clamped != _activeMap)
            {
                _activeMap = clamped;
                _city = null;
            }
        }

        /// <summary>The generated city, or null when running the compact test arena.</summary>
        public CityLayout City
        {
            get
            {
                if (!UseCityLayout)
                {
                    return null;
                }

                // Each layout kind is made by its generator; the city's from the active map's seed.
                return _city ??= new CityLayout(ActiveMap != null ? ActiveMap.Seed : CitySeed);
            }
        }

        /// <summary>How many weight classes there are, the towers' included.</summary>
        public const int BuildingSizeCount = 4;

        /// <summary>Tuning for a weight class.</summary>
        public BuildingSpec SpecOf(BuildingSize size)
        {
            return size == BuildingSize.Huge ? HugeSpec : Specs[(int)size];
        }

        /// <summary>A shell fired from a tank in hand (story 074), from the values above.</summary>
        public ShotSpec ShellShot => new ShotSpec
        {
            Water = false,
            Range = TankShotRange,
            MuzzleHeight = CarryHeight,
            ArcHeight = TankShotArcHeight,
            FlightBaseSeconds = TankShotFlightBaseSeconds,
            FlightSecondsPerMeter = TankShotFlightSecondsPerMeter,
            HitRadius = TankShotBlastRadius,
            Damage = TankShotDamage,
            KnockbackSpeed = TankShotKnockbackSpeed,
            StunSeconds = TankShotStunSeconds,
            Hit = HitKind.Shell
        };

        /// <summary>A water gun's shot (story 076), from the values above.</summary>
        public ShotSpec WaterShot => new ShotSpec
        {
            Water = true,
            Range = WaterRange,
            MuzzleHeight = WaterMuzzleHeight,
            ArcHeight = WaterArcHeight,
            FlightBaseSeconds = WaterFlightBaseSeconds,
            FlightSecondsPerMeter = WaterFlightSecondsPerMeter,
            HitRadius = WaterHitRadius,
            Damage = WaterDamage,
            KnockbackSpeed = WaterKnockbackSpeed,
            StunSeconds = WaterStunSeconds,
            Hit = HitKind.Water
        };

        /// <summary>Every liftable building in the world.</summary>
        public BuildingPlacement[] BuildLayout()
        {
            BuildingPlacement[] world = BuildWorldLayout();
            BuildingPlacement[] course = Course != null ? Course.ExtraBuildings : Array.Empty<BuildingPlacement>();
            BuildingPlacement[] huge = BuildHugeLayout();
            if (course.Length == 0 && huge.Length == 0)
            {
                return world;
            }

            // Course buildings come after the world's and the towers after both, so every other building keeps its index.
            var combined = new BuildingPlacement[world.Length + course.Length + huge.Length];
            world.CopyTo(combined, 0);
            course.CopyTo(combined, world.Length);
            huge.CopyTo(combined, world.Length + course.Length);
            return combined;
        }

        /// <summary>The city's towers as huge buildings (story 081), each where its tower stands; none when they are blockers.</summary>
        BuildingPlacement[] BuildHugeLayout()
        {
            CityLayout city = City;
            if (!HugeBuildings || city == null)
            {
                return Array.Empty<BuildingPlacement>();
            }

            var towers = new System.Collections.Generic.List<BuildingPlacement>(8);
            foreach (StaticBlocker blocker in city.Blockers)
            {
                if (blocker.Kind == BlockerKind.Skyscraper)
                {
                    towers.Add(new BuildingPlacement(blocker.Center.x, blocker.Center.y, BuildingSize.Huge) { Variant = blocker.Variant });
                }
            }

            return towers.ToArray();
        }

        BuildingPlacement[] BuildWorldLayout()
        {
            CityLayout city = City;
            if (city != null)
            {
                return city.Buildings;
            }

            var layout = new BuildingPlacement[HalfLayout.Length * 2];
            for (int i = 0; i < HalfLayout.Length; i++)
            {
                layout[i] = HalfLayout[i];
                layout[i + HalfLayout.Length] = new BuildingPlacement(
                    -HalfLayout[i].Position.x, -HalfLayout[i].Position.y, HalfLayout[i].Size);
            }

            return layout;
        }

        /// <summary>Immovable structures monsters collide with.</summary>
        public StaticBlocker[] BuildBlockers()
        {
            CityLayout city = City;
            StaticBlocker[] fixedBlockers = city != null ? city.Blockers : Array.Empty<StaticBlocker>();
            if (Course == null || Course.Fences.Length == 0)
            {
                return fixedBlockers;
            }

            var combined = new StaticBlocker[fixedBlockers.Length + Course.Fences.Length];
            fixedBlockers.CopyTo(combined, 0);
            Course.Fences.CopyTo(combined, fixedBlockers.Length);
            return combined;
        }

        /// <summary>
        /// The blockers the rules collide with: <see cref="BuildBlockers"/> less the towers while they are huge
        /// buildings (story 081), which collide as buildings and can leave their slot.
        /// </summary>
        public StaticBlocker[] BuildSolidBlockers()
        {
            StaticBlocker[] all = BuildBlockers();
            if (!HugeBuildings || City == null)
            {
                return all;
            }

            return Array.FindAll(all, blocker => blocker.Kind != BlockerKind.Skyscraper);
        }

        /// <summary>True when this blocker is drawn and collides as a huge building instead (story 081).</summary>
        public bool IsHugeBuilding(in StaticBlocker blocker)
        {
            return HugeBuildings && blocker.Kind == BlockerKind.Skyscraper;
        }

        /// <summary>The course's devices, or none.</summary>
        public DeviceSpec[] BuildDevices()
        {
            return Course != null ? Course.Devices : Array.Empty<DeviceSpec>();
        }

        /// <summary>Spawn point for a slot; slot 1 is the point mirror of slot 0.</summary>
        public Vector2 SpawnOf(int slot)
        {
            return slot == 0 ? SpawnPoint : -SpawnPoint;
        }
    }
}
