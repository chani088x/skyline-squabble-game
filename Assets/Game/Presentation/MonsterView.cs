using System;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws a monster from replicated state. An Animator runs the body: a directional locomotion blend
    /// tree, full-body states and an upper-body layer for the arms. On top of that, simple IK turns the
    /// eyes and makes the arms reach for a building, and a ragdoll takes over when the monster is beaten.
    /// </summary>
    public sealed class MonsterView : MonoBehaviour
    {
        public const string MoveXParameter = "MoveX";
        public const string MoveYParameter = "MoveY";
        public const string DashingParameter = "Dashing";
        public const string GrabbingParameter = "Grabbing";
        public const string CarryingParameter = "Carrying";
        public const string StunnedParameter = "Stunned";
        public const string CelebratingParameter = "Celebrating";
        public const string AirborneParameter = "Airborne";
        public const string StyleParameter = "Style";
        public const string ThrowParameter = "Throw";
        public const string SlapParameter = "Slap";
        public const string HammerParameter = "Hammer";
        public const string ShootParameter = "Shoot";
        public const string HitParameter = "Hit";
        public const string HitFromBehindParameter = "HitFromBehind";
        public const string HitReactingParameter = "HitReacting";

        public const string LocomotionState = "Locomotion";
        public const string DashState = "Dash";
        public const string HeaveState = "Heave";
        public const string StunnedState = "Stunned";
        public const string AirborneState = "Airborne";
        public const string CelebrateStatePrefix = "Celebrate";
        public const string UpperLayerName = "UpperBody";
        public const string ArmsFreeState = "ArmsFree";
        public const string ArmsGrabState = "ArmsGrab";
        public const string ArmsCarryState = "ArmsCarry";

        // Story 095: the blow taken, on the body's own layer, so arms holding something keep holding it.
        public const string HitFrontState = "HitFront";
        public const string HitBackState = "HitBack";

        // Story 095: the monster's own blows, over the body and both arms.
        public const string ActionLayerName = "Action";
        public const string ActionNoneState = "ActionNone";
        public const string SlapState = "Slap";
        public const string HammerState = "HammerSwing";
        public const string ThrowState = "Throw";
        public const string TankShotState = "TankShot";

        public const string FootstepEvent = "OnFootstep";
        public const string ThrowReleaseEvent = "OnThrowRelease";
        public const string SlapImpactEvent = "OnSlapImpact";

        public const int DanceCount = 3;

        const float TurnSharpness = 16f;
        const float WalkReferenceSpeed = 9f;
        const float MoveDamping = 0.09f;
        const float HitSeconds = 0.32f;
        const float BlinkSeconds = 0.13f;
        const float MaxEyeTurnDegrees = 26f;
        const float ReachBlendPerSecond = 6f;
        const float ReachStrength = 0.85f;
        const float MinimumFootstepGap = 0.14f;
        const float AirborneHeight = 0.05f;
        const float LandSeconds = 0.26f;
        const float LandSquash = 0.24f;
        const float ArmLayerRisePerSecond = 20f;
        const float ArmLayerFallPerSecond = 9f;
        // The blow's snap and most of its way back play before a stun, dash or heave may take the body over;
        // the clip itself is 0.42 s.
        const float HitReactSeconds = 0.34f;
        const float ActionFadeSeconds = 0.08f;
        const float CarryHeight = 4.3f;
        const float CarryFollowPerSecond = 7f;
        const float WeaponHoldBlendPerSecond = 8f;

        static readonly int FlashId = Shader.PropertyToID("_Flash");
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int BodyHueId = Shader.PropertyToID("_BodyHue");
        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");

        // Rage (story 086): the body is tinted red and glows a little, pulsing; the outline turns red. The eyes
        // stay as they are (story 094: squeezed and slanted they looked crushed). A tint, not a glow alone: added
        // red washed a green monster out to pale yellow.
        static readonly Color RageTint = new Color(1f, 0.62f, 0.58f, 1f);
        static readonly Color RageGlow = new Color(0.4f, 0.04f, 0.03f, 1f);
        static readonly Color RageOutline = new Color(0.92f, 0.1f, 0.08f, 1f);
        const float RagePulseSpeed = 7f;
        const float RagePulseLow = 0.55f;
        static readonly int MoveXId = Animator.StringToHash(MoveXParameter);
        static readonly int MoveYId = Animator.StringToHash(MoveYParameter);
        static readonly int DashingId = Animator.StringToHash(DashingParameter);
        static readonly int GrabbingId = Animator.StringToHash(GrabbingParameter);
        static readonly int CarryingId = Animator.StringToHash(CarryingParameter);
        static readonly int StunnedId = Animator.StringToHash(StunnedParameter);
        static readonly int CelebratingId = Animator.StringToHash(CelebratingParameter);
        static readonly int AirborneId = Animator.StringToHash(AirborneParameter);
        static readonly int StyleId = Animator.StringToHash(StyleParameter);
        static readonly int ThrowId = Animator.StringToHash(ThrowParameter);
        static readonly int SlapId = Animator.StringToHash(SlapParameter);
        static readonly int HammerId = Animator.StringToHash(HammerParameter);
        static readonly int ShootId = Animator.StringToHash(ShootParameter);
        static readonly int HitId = Animator.StringToHash(HitParameter);
        static readonly int HitFromBehindId = Animator.StringToHash(HitFromBehindParameter);
        static readonly int HitReactingId = Animator.StringToHash(HitReactingParameter);
        static readonly int ActionNoneHash = Animator.StringToHash(ActionNoneState);

        /// <summary>Which monster this is: 0 Mungchi, 1 Todol, 2 Joreumi, 3 Suyeomi. Set when the prefab is made.</summary>
        public int Character;

        /// <summary>The colour the monster's skin was modelled in; a player's colour replaces it.</summary>
        public Color Skin = Color.white;

        public Animator Animator;
        public MonsterRagdoll Ragdoll;
        public Transform Body;
        public Transform ArmLeft;
        public Transform ArmRight;
        public Transform FootLeft;
        public Transform FootRight;
        public Transform HatSocket;
        public GameObject[] Hats;
        public Transform[] Eyes;

        /// <summary>The X each eye shows for a moment after a light blow (story 095), one per eye, made with the prefab.</summary>
        public GameObject[] HitCrosses;

        /// <summary>The swirl each eye shows after a heavy blow or a knockout, one per eye.</summary>
        public GameObject[] HitSwirls;

        [Tooltip("Seconds the eyes show their X after a light blow.")]
        public float HitFaceSeconds = 0.7f;
        [Tooltip("Seconds the eyes show their swirl after a heavy blow.")]
        public float DizzyFaceSeconds = 1.1f;
        [Tooltip("Seconds the eyes show their swirl after the blow that ends the round.")]
        public float KnockoutFaceSeconds = 2.4f;
        [Tooltip("How fast the swirls turn, in degrees a second.")]
        public float SwirlDegreesPerSecond = 540f;

        [Tooltip("Seconds a slap's lunge at a far monster takes, out and back (story 109).")]
        public float SlapLungeSeconds = 0.3f;
        [Tooltip("The part of a slap's lunge spent darting out, 0 to 1; the rest springs back.")]
        public float SlapLungeOut = 0.25f;

        public Renderer[] Renderers;
        public SphereCollider Hitbox;

        Vector2 _lastPosition;
        bool _hasPosition;
        bool _isLocal;
        bool _celebrating;
        float _hitTimer;
        bool _hitStaggers;
        float _blinkTimer;
        float _nextBlink = 2f;
        float _lastFootstep;
        float _landTimer;
        float _landWeight;
        Vector3 _hitAway = Vector3.back;
        Vector3 _lookTarget;
        bool _hasLookTarget;
        Vector3 _reachTarget;
        bool _reaching;
        Vector3 _lunge;
        float _lungeTimer;
        bool _holdingWeapon;
        Quaternion _weaponArmTurn = Quaternion.identity;
        bool _weaponInLeftArm;
        float _weaponHoldBlend;
        bool _stunnedShown;
        int _upperLayer = -1;
        int _armsFreeHash;
        float _hitReactTimer;
        bool _actionStarting;
        int _actionLayer = -1;
        bool _handsBusy;
        float _carryFollow;
        Color _tint = Color.white;
        Vector4 _bodyHue;
        MaterialPropertyBlock _block;
        bool _raging;
        HitFace _hitFace;
        float _hitFaceTimer;
        float _swirlTurn;
        Renderer[] _eyeRenderers;
        bool _outlineRead;
        Color _outline;

        /// <summary>The face the eyes show after a blow, or None (story 095). For tests.</summary>
        public HitFace HitFaceShown => _hitFaceTimer > 0f ? _hitFace : HitFace.None;

        /// <summary>True while the monster is drawn raging (story 086). For tests.</summary>
        public bool ShownRaging => _raging;

        /// <summary>Current ground position.</summary>
        public Vector2 Position { get; private set; }

        /// <summary>How far the feet are above the ground.</summary>
        public float Height { get; private set; }

        /// <summary>How many landings have been shown.</summary>
        public int LandCount { get; private set; }

        /// <summary>Raised each time a foot comes down, by an animation event in the walk clips.</summary>
        public event Action<MonsterView> Stepped;

        /// <summary>Raised when the throw animation lets go, by an animation event.</summary>
        public event Action<MonsterView> ThrowReleased;

        /// <summary>Raised when the slap animation connects, by an animation event.</summary>
        public event Action<MonsterView> SlapLanded;

        /// <summary>How many footstep events the walk animation has fired.</summary>
        public int FootstepCount { get; private set; }

        /// <summary>How many throw-release events have fired.</summary>
        public int ThrowReleaseCount { get; private set; }

        /// <summary>How many slap-impact events have fired.</summary>
        public int SlapImpactCount { get; private set; }

        /// <summary>How strongly the arms are being pulled towards the reach target, 0 to 1.</summary>
        public float ReachWeight { get; private set; }

        /// <summary>How far the eyes are turned away from straight ahead, in degrees.</summary>
        public float EyeTurnDegrees { get; private set; }

        /// <summary>The player's colour the body is painted in (see PlayerColors).</summary>
        public int TintIndex { get; private set; }

        /// <summary>True when the body is painted in the colour-blind set of player colours.</summary>
        public bool AssistedColours { get; private set; }

        /// <summary>What the body is painted with now: hue, saturation scale, brightness scale, on.</summary>
        public Vector4 BodyHue => _bodyHue;

        /// <summary>The chosen hat; 0 means none.</summary>
        public int HatIndex { get; private set; }

        /// <summary>The chosen victory dance.</summary>
        public int DanceIndex { get; private set; }

        /// <summary>Where a carried building rests while the body is at rest.</summary>
        public Vector3 CarryPoint => transform.position + (Vector3.up * (CarryHeight * transform.localScale.y));

        /// <summary>
        /// How much a carried building rides on the body, 0 to 1. It does while the monster dances,
        /// so a winner holding a building hops, spins and sways with it.
        /// </summary>
        public float CarryFollow => _carryFollow;

        /// <summary>Where a carried building is drawn and how it is turned, after the body's pose this frame.</summary>
        public void GetCarryPose(out Vector3 position, out Quaternion rotation)
        {
            CarryPoseOn(Body, CarryPoint, transform.rotation, _carryFollow, out position, out rotation);
        }

        /// <summary>
        /// Takes a point and turn held at rest through the body's pose: a follow of 0 leaves them where
        /// they are, 1 moves and turns them as the body has moved and turned against its parent. The
        /// body's rest is unmoved, unturned and unscaled there (MonsterModels puts it there).
        /// </summary>
        public static void CarryPoseOn(Transform body, Vector3 restPoint, Quaternion restTurn, float follow, out Vector3 position, out Quaternion rotation)
        {
            position = restPoint;
            rotation = restTurn;
            Transform parent = body.parent;
            if (follow <= 0f || parent == null)
            {
                return;
            }

            Vector3 onBody = body.TransformPoint(parent.InverseTransformPoint(restPoint));
            Quaternion turned = body.rotation * Quaternion.Inverse(parent.rotation) * restTurn;
            float weight = Mathf.Clamp01(follow);
            position = Vector3.Lerp(restPoint, onBody, weight);
            rotation = Quaternion.Slerp(restTurn, turned, weight);
        }

        /// <summary>A point at the height of the face, for others to look at.</summary>
        public Vector3 FacePoint => transform.position + (Vector3.up * (2.6f * transform.localScale.y));

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            ApplyLook(Character, 0, 0);
        }

        /// <summary>Sets how large the monster is drawn.</summary>
        public void SetScale(float scale)
        {
            transform.localScale = new Vector3(scale, scale, scale);
        }

        /// <summary>Marks whether this is the monster the local player controls.</summary>
        public void SetLocalPlayer(bool isLocal)
        {
            _isLocal = isLocal;
            Hitbox.enabled = HasAimBody;
        }

        /// <summary>
        /// Marks whether the camera rides behind this monster while the local one is down (story 114). Like the local
        /// one's, its aim body is then put away, so the view's own reach for open air never meets it.
        /// </summary>
        public void SetFilmed(bool filmed)
        {
            if (filmed == _filmed)
            {
                return;
            }

            _filmed = filmed;
            Hitbox.enabled = HasAimBody;
        }

        bool _filmed;

        /// <summary>Whether the aim body is out: not on the monster the camera rides behind, nor on one lying beaten.</summary>
        bool HasAimBody => !_isLocal && !_filmed && !Ragdoll.Active;

        /// <summary>Applies a player's colour, a hat (0 for none) and a victory dance.</summary>
        public void ApplyLook(int colour, int hat, int dance, bool assistedColours = false)
        {
            TintIndex = Mathf.Clamp(colour, 0, PlayerColors.Count - 1);
            AssistedColours = assistedColours;
            HatIndex = Mathf.Clamp(hat, 0, Hats.Length);
            DanceIndex = Mathf.Clamp(dance, 0, DanceCount - 1);
            _bodyHue = PlayerColors.BodyHue(TintIndex, assistedColours, Skin);
            for (int i = 0; i < Hats.Length; i++)
            {
                Hats[i].SetActive(i + 1 == HatIndex);
            }

            Animator.SetInteger(StyleId, DanceIndex);
            PushMaterialValues(0f);
        }

        /// <summary>Plays the hit reaction; the direction is where the blow pushes the monster.</summary>
        /// <param name="stagger">False for a hit that hurts without stunning: the body flashes but keeps doing what it was doing.</param>
        public void PlayHit(Vector3 away, bool stagger = true)
        {
            _hitTimer = HitSeconds;
            _hitStaggers = stagger;
            if (away.sqrMagnitude > 0.001f)
            {
                _hitAway = away.normalized;
            }

            // Story 095: a staggering blow snaps the body away from it, back for one from the front, forward
            // for one from behind (pushed the way it faces).
            if (stagger && !_celebrating && !Ragdoll.Active)
            {
                Animator.SetBool(HitFromBehindId, IsPushedForward(_hitAway, transform.forward));
                Animator.SetTrigger(HitId);
                _hitReactTimer = HitReactSeconds;
                HitReactionCount++;
            }
        }

        /// <summary>True when a blow pushing the monster along <paramref name="away"/> came from behind it.</summary>
        public static bool IsPushedForward(Vector3 away, Vector3 facing)
        {
            return Vector3.Dot(new Vector3(away.x, 0f, away.z), new Vector3(facing.x, 0f, facing.z)) > 0f;
        }

        /// <summary>How many hit reactions have started. For tests.</summary>
        public int HitReactionCount { get; private set; }

        /// <summary>True while the hands pull something up or hold it: a ranged blow then does not stagger (story 098).</summary>
        public bool HandsBusy => _handsBusy;

        /// <summary>
        /// Turns the eyes into marks for a moment (story 095): each eye is hidden and its X or its spinning swirl
        /// shown where it was, then the eyes come back. Longer for a heavy blow, longest for a knockout.
        /// </summary>
        public void ShowHitFace(HitFace face, bool knockout)
        {
            if (face == HitFace.None)
            {
                return;
            }

            _hitFace = face;
            _hitFaceTimer = knockout ? KnockoutFaceSeconds : face == HitFace.Swirl ? DizzyFaceSeconds : HitFaceSeconds;
        }

        /// <summary>Squashes the body as it touches down; weight is 0 for a hop and 1 for a long fall.</summary>
        public void PlayLand(float weight)
        {
            _landTimer = LandSeconds;
            _landWeight = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(weight));
            LandCount++;
        }

        /// <summary>Starts the throw: the arms whip the building forward and the body lunges (story 095).</summary>
        public void PlayThrow()
        {
            StartAction(ThrowId);
        }

        /// <summary>Starts the slap: the right arm sweeps across the front and the body turns into it (story 095).</summary>
        public void PlaySlap()
        {
            StartAction(SlapId);
        }

        /// <summary>
        /// Turns the body at once to face a point (story 121): a monster that slaps another is seen facing it as the
        /// hand lands. The body otherwise turns smoothly after where the monster faces, so one that turned and
        /// slapped within a moment was seen slapping with its back to its foe.
        /// </summary>
        public void FaceAtOnce(Vector3 target)
        {
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f || Ragdoll.Active)
            {
                return;
            }

            transform.rotation = Quaternion.LookRotation(toTarget.normalized);
        }

        /// <summary>
        /// Lunges at a slapped monster farther away than <paramref name="reach"/> (story 109: a slap reaches farther
        /// in front than the arm does): the body darts out by the difference and springs back, so the hand gets
        /// there. The feet and the camera stay. A nearer one needs none.
        /// </summary>
        public void LungeAt(Vector3 target, float reach)
        {
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f;
            float beyond = toTarget.magnitude - reach;
            if (beyond <= MinimumLunge)
            {
                return;
            }

            _lunge = toTarget.normalized * beyond;
            _lungeTimer = SlapLungeSeconds;
            LungeCount++;
        }

        const float MinimumLunge = 0.05f;

        /// <summary>How many slaps have lunged. For tests.</summary>
        public int LungeCount { get; private set; }

        /// <summary>How far the body is lunged out this frame, in metres. For tests.</summary>
        public float LungeShown { get; private set; }

        /// <summary>Starts a swing of the hammer: up over the head and down in front (story 095).</summary>
        public void PlayHammer()
        {
            StartAction(HammerId);
        }

        /// <summary>A shot from the tank held overhead kicks the arms and the body back (story 095).</summary>
        public void PlayShoot()
        {
            StartAction(ShootId);
        }

        void StartAction(int trigger)
        {
            Animator.SetTrigger(trigger);
            _actionStarting = true;
            ActionCount++;
        }

        /// <summary>How many of the monster's own blows have started. For tests.</summary>
        public int ActionCount { get; private set; }

        /// <summary>
        /// Gives the Action layer its weight (story 095): full while one of the monster's own blows plays, easing
        /// out over its last moment, none otherwise. Each clip ends in the pose of what comes after it, so the
        /// layer can let go there. Call once a frame, before the Animator updates.
        /// </summary>
        public void DriveAction()
        {
            if (_actionLayer < 0)
            {
                _actionLayer = Animator.GetLayerIndex(ActionLayerName);
                if (_actionLayer < 0)
                {
                    return;
                }
            }

            AnimatorStateInfo state = Animator.IsInTransition(_actionLayer)
                ? Animator.GetNextAnimatorStateInfo(_actionLayer)
                : Animator.GetCurrentAnimatorStateInfo(_actionLayer);
            // The blow just asked for enters in this frame's Animator update, so it is drawn at once.
            float weight = 0f;
            if (_actionStarting)
            {
                _actionStarting = false;
                weight = 1f;
            }
            else if (state.shortNameHash != ActionNoneHash)
            {
                float left = (1f - Mathf.Clamp01(state.normalizedTime)) * state.length;
                weight = Mathf.Clamp01(left / ActionFadeSeconds);
            }

            ActionLayerWeight = weight;
            Animator.SetLayerWeight(_actionLayer, weight);
        }

        /// <summary>How much the Action layer holds the body and the arms, 0 to 1.</summary>
        public float ActionLayerWeight { get; private set; }

        /// <summary>
        /// Gives the arms to the upper-body layer while it has something to do with them (pulling or
        /// carrying; a throw or a slap is the Action layer's, story 095) and back to the body's own animation when it has not, so empty
        /// hands hang and swing with the walk. Call once a frame, before the Animator updates.
        /// </summary>
        public void DriveArms(bool grabbing, bool carrying, float deltaTime)
        {
            if (_upperLayer < 0)
            {
                _upperLayer = Animator.GetLayerIndex(UpperLayerName);
                _armsFreeHash = Animator.StringToHash(ArmsFreeState);
            }

            bool resting = Animator.GetCurrentAnimatorStateInfo(_upperLayer).shortNameHash == _armsFreeHash && !Animator.IsInTransition(_upperLayer);
            bool busy = grabbing || carrying || !resting;
            ArmLayerWeight = Mathf.MoveTowards(ArmLayerWeight, busy ? 1f : 0f, deltaTime * (busy ? ArmLayerRisePerSecond : ArmLayerFallPerSecond));
            Animator.SetLayerWeight(_upperLayer, ArmLayerWeight);
        }

        /// <summary>How much the upper-body layer holds the arms, 0 to 1.</summary>
        public float ArmLayerWeight { get; private set; }

        /// <summary>Sets whether this monster is doing the winning dance.</summary>
        public void SetCelebrating(bool celebrating)
        {
            _celebrating = celebrating;
        }

        /// <summary>Gives the eyes something to look at.</summary>
        public void SetLookTarget(Vector3 point)
        {
            _lookTarget = point;
            _hasLookTarget = true;
        }

        /// <summary>Makes the arms reach for a point, or lets them go.</summary>
        public void SetReachTarget(bool reaching, Vector3 point)
        {
            _reaching = reaching;
            if (reaching)
            {
                _reachTarget = point;
            }
        }

        /// <summary>
        /// Holds the right arm out along a direction in the body's space while a weapon is in hand (story 093),
        /// or lets it hang again. The arm gives way while the upper-body layer or a reach has it, and while the
        /// monster staggers or dances.
        /// </summary>
        /// <param name="leftArm">The weapon is drawn in the left hand (story 124), so that arm is the one held out.</param>
        public void SetWeaponHold(bool holding, Vector3 directionInBody, bool leftArm = false)
        {
            _holdingWeapon = holding;
            if (holding && directionInBody.sqrMagnitude > 0.0001f)
            {
                // The arm hangs along its local -Y (see AimArm), so this turn points it along the direction.
                _weaponArmTurn = Quaternion.FromToRotation(Vector3.down, directionInBody.normalized);
                _weaponInLeftArm = leftArm && ArmLeft != null;
            }
        }

        /// <summary>How much the right arm is held out for a weapon this frame, 0 to 1.</summary>
        public float WeaponHoldWeight { get; private set; }

        /// <summary>
        /// How much the hand grips the weapon as when held out, 0 to 1: the same as <see cref="WeaponHoldWeight"/>,
        /// except that one of the monster's own blows (story 095) moves the arm and the weapon with it.
        /// </summary>
        public float WeaponGripWeight { get; private set; }

        /// <summary>
        /// The turn, in the right arm's own space, that leaves something in the hand turned as given in the
        /// body's space while the arm is held fully out for a weapon.
        /// </summary>
        public Quaternion InHeldOutArm(Quaternion inBody)
        {
            return Quaternion.Inverse(_weaponArmTurn) * inBody;
        }

        /// <summary>Applies a state and drives the animation.</summary>
        public void Render(in MonsterSnapshot state, float deltaTime)
        {
            Position = state.Position;
            Height = state.Height;
            Vector2 velocity = Vector2.zero;
            if (_hasPosition && deltaTime > 0f)
            {
                velocity = (state.Position - _lastPosition) / deltaTime;
            }

            _lastPosition = state.Position;
            _hasPosition = true;

            // A ragdoll falls by physics; moving its root as well would drag it around.
            var world = new Vector3(state.Position.x, state.Height, state.Position.y);
            if (!Ragdoll.Active)
            {
                transform.position = world;
            }

            if (state.Facing.sqrMagnitude > 0.001f)
            {
                Quaternion goal = Quaternion.LookRotation(new Vector3(state.Facing.x, 0f, state.Facing.y));
                transform.rotation = Quaternion.Slerp(transform.rotation, goal, 1f - Mathf.Exp(-TurnSharpness * deltaTime));
            }

            bool beaten = state.Health <= 0f;
            if (beaten && !Ragdoll.Active)
            {
                Ragdoll.Activate((_hitAway * 13f) + (Vector3.up * 11f));
                Hitbox.enabled = false;
            }
            else if (!beaten && Ragdoll.Active)
            {
                Ragdoll.Restore();
                transform.position = world;
                Hitbox.enabled = !_isLocal && !_filmed;
                Animator.SetInteger(StyleId, DanceIndex);
            }

            if (!Ragdoll.Active)
            {
                Vector3 local = transform.InverseTransformDirection(new Vector3(velocity.x, 0f, velocity.y));
                Vector2 move = Vector2.ClampMagnitude(new Vector2(local.x, local.z) / WalkReferenceSpeed, 1f);
                Animator.SetFloat(MoveXId, move.x, MoveDamping, deltaTime);
                Animator.SetFloat(MoveYId, move.y, MoveDamping, deltaTime);
                Animator.SetBool(DashingId, state.Dashing);
                // A defence tank is pulled up and carried as a building is (story 074).
                bool grabbing = state.Grabbing != MonsterState.NoBuilding || state.GrabTank != MonsterState.NoTank;
                bool carrying = state.Held != MonsterState.NoBuilding || state.HeldTank != MonsterState.NoTank;
                Animator.SetBool(GrabbingId, grabbing);
                Animator.SetBool(CarryingId, carrying);
                _handsBusy = grabbing || carrying;
                DriveArms(grabbing, carrying, deltaTime);
                DriveAction();
                _hitReactTimer = Mathf.Max(0f, _hitReactTimer - deltaTime);
                Animator.SetBool(HitReactingId, _hitReactTimer > 0f);
                _stunnedShown = state.Action == (byte)MonsterAction.Stunned || (_hitTimer > 0f && _hitStaggers);
                Animator.SetBool(StunnedId, _stunnedShown);
                Animator.SetBool(CelebratingId, _celebrating);
                Animator.SetBool(AirborneId, state.Height > AirborneHeight);
            }

            // Eased in and out so the building does not jump when the dance starts or stops.
            _carryFollow = Mathf.MoveTowards(_carryFollow, _celebrating && !Ragdoll.Active ? 1f : 0f, deltaTime * CarryFollowPerSecond);

            bool wasRaging = _raging;
            _raging = state.Raging && !beaten;
            UpdateBlink(deltaTime);
            UpdateHitFace(deltaTime);
            UpdateFlash(deltaTime);
            if (_raging || wasRaging)
            {
                // The pulse moves every frame; the flash's own push only runs while a hit flashes.
                PushMaterialValues(Mathf.Clamp01(_hitTimer / HitSeconds));
            }
        }

        /// <summary>After the Animator has posed the body: aim the eyes and pull the arms to their target.</summary>
        void LateUpdate()
        {
            if (Ragdoll.Active)
            {
                ReachWeight = 0f;
                WeaponHoldWeight = 0f;
                WeaponGripWeight = 0f;
                _weaponHoldBlend = 0f;
                return;
            }

            if (_landTimer > 0f)
            {
                // Procedural, on top of whatever clip is playing: a quick squash that springs back.
                _landTimer -= Time.deltaTime;
                float squash = Mathf.Sin(Mathf.Clamp01(_landTimer / LandSeconds) * Mathf.PI) * LandSquash * _landWeight;
                Body.localScale = Vector3.Scale(Body.localScale, new Vector3(1f + (squash * 0.6f), 1f - squash, 1f + (squash * 0.6f)));
            }

            // A slap's lunge (story 109), on top of the clip's pose like the squash: out fast, back easing.
            LungeShown = 0f;
            if (_lungeTimer > 0f)
            {
                _lungeTimer = Mathf.Max(0f, _lungeTimer - Time.deltaTime);
                float t = 1f - (_lungeTimer / SlapLungeSeconds);
                float out01 = t < SlapLungeOut ? Mathf.Sin(t / SlapLungeOut * Mathf.PI * 0.5f) : 1f - Mathf.SmoothStep(0f, 1f, (t - SlapLungeOut) / (1f - SlapLungeOut));
                Body.localPosition += Body.parent.InverseTransformVector(_lunge * out01);
                LungeShown = _lunge.magnitude * out01;
            }

            float turned = 0f;
            foreach (Transform eye in Eyes)
            {
                Quaternion goal = Quaternion.identity;
                if (_hasLookTarget)
                {
                    Vector3 toTarget = Body.InverseTransformPoint(_lookTarget) - eye.localPosition;
                    if (toTarget.sqrMagnitude > 0.01f)
                    {
                        goal = Quaternion.RotateTowards(Quaternion.identity, Quaternion.LookRotation(toTarget.normalized, Vector3.up), MaxEyeTurnDegrees);
                    }
                }

                eye.localRotation = Quaternion.Slerp(eye.localRotation, goal, 1f - Mathf.Exp(-12f * Time.deltaTime));
                turned = Mathf.Max(turned, Quaternion.Angle(Quaternion.identity, eye.localRotation));
            }

            EyeTurnDegrees = turned;
            ReachWeight = Mathf.MoveTowards(ReachWeight, _reaching ? 1f : 0f, Time.deltaTime * ReachBlendPerSecond);
            if (ReachWeight > 0.001f)
            {
                AimArm(ArmLeft);
                AimArm(ArmRight);
            }

            // A weapon in hand is held out in front (story 093); the walk keeps swinging the other arm.
            bool holdOut = _holdingWeapon && !_reaching && !_stunnedShown && !_celebrating;
            _weaponHoldBlend = Mathf.MoveTowards(_weaponHoldBlend, holdOut ? 1f : 0f, Time.deltaTime * WeaponHoldBlendPerSecond);
            WeaponGripWeight = _weaponHoldBlend * (1f - ArmLayerWeight) * (1f - ReachWeight);
            WeaponHoldWeight = WeaponGripWeight * (1f - ActionLayerWeight);
            // A gun in the left hand (story 124) stays held out through the monster's own blows, which are the right arm's.
            Transform weaponArm = _weaponInLeftArm ? ArmLeft : ArmRight;
            float heldOut = _weaponInLeftArm ? WeaponGripWeight : WeaponHoldWeight;
            if (heldOut > 0.001f)
            {
                weaponArm.localRotation = Quaternion.Slerp(weaponArm.localRotation, _weaponArmTurn, heldOut);
            }
        }

        /// <summary>One-bone IK: the arm hangs along its local -Y, so turn that axis towards the target.</summary>
        void AimArm(Transform arm)
        {
            Vector3 toTarget = Body.InverseTransformPoint(_reachTarget) - arm.localPosition;
            if (toTarget.sqrMagnitude < 0.01f)
            {
                return;
            }

            Quaternion aim = Quaternion.FromToRotation(Vector3.down, toTarget.normalized);
            arm.localRotation = Quaternion.Slerp(arm.localRotation, aim, ReachWeight * ReachStrength);
        }

        // Animation events, called by the Animator from the generated clips.

        void OnFootstep(AnimationEvent animationEvent)
        {
            // Blended walk clips each fire the event; only the dominant one counts, and not too often.
            if (animationEvent.animatorClipInfo.weight < 0.4f || Time.time - _lastFootstep < MinimumFootstepGap)
            {
                return;
            }

            _lastFootstep = Time.time;
            FootstepCount++;
            Stepped?.Invoke(this);
        }

        void OnThrowRelease()
        {
            ThrowReleaseCount++;
            ThrowReleased?.Invoke(this);
        }

        void OnSlapImpact()
        {
            SlapImpactCount++;
            SlapLanded?.Invoke(this);
        }

        void UpdateBlink(float deltaTime)
        {
            _nextBlink -= deltaTime;
            if (_nextBlink <= 0f)
            {
                _nextBlink = UnityEngine.Random.Range(1.6f, 4.2f);
                _blinkTimer = BlinkSeconds;
            }

            float eyeHeight = 1f;
            if (_blinkTimer > 0f)
            {
                _blinkTimer -= deltaTime;
                eyeHeight = 0.12f;
            }

            foreach (Transform eye in Eyes)
            {
                eye.localScale = new Vector3(1f, eyeHeight, 1f);
            }
        }

        /// <summary>Shows each eye or, for a moment after a blow, its mark instead; the swirls spin.</summary>
        void UpdateHitFace(float deltaTime)
        {
            if (_hitFaceTimer <= 0f && _hitFace == HitFace.None)
            {
                return;
            }

            _hitFaceTimer = Mathf.Max(0f, _hitFaceTimer - deltaTime);
            HitFace shown = HitFaceShown;
            if (shown == HitFace.None)
            {
                _hitFace = HitFace.None;
            }

            if (_eyeRenderers == null)
            {
                _eyeRenderers = new Renderer[Eyes.Length];
                for (int i = 0; i < Eyes.Length; i++)
                {
                    _eyeRenderers[i] = Eyes[i].GetComponent<Renderer>();
                }
            }

            _swirlTurn = Mathf.Repeat(_swirlTurn + (SwirlDegreesPerSecond * deltaTime), 360f);
            for (int i = 0; i < Eyes.Length; i++)
            {
                if (_eyeRenderers[i] != null)
                {
                    _eyeRenderers[i].enabled = shown == HitFace.None;
                }

                if (shown != HitFace.None)
                {
                    // Not blinking: the marks are on the eyes and would be squashed with them.
                    Eyes[i].localScale = Vector3.one;
                }

                SetMark(HitCrosses, i, shown == HitFace.Cross, 0f);
                SetMark(HitSwirls, i, shown == HitFace.Swirl, -_swirlTurn);
            }
        }

        static void SetMark(GameObject[] marks, int eye, bool shown, float turn)
        {
            if (marks == null || eye >= marks.Length || marks[eye] == null)
            {
                return;
            }

            if (marks[eye].activeSelf != shown)
            {
                marks[eye].SetActive(shown);
            }

            if (shown)
            {
                marks[eye].transform.localRotation = Quaternion.AngleAxis(turn, Vector3.forward);
            }
        }

        void UpdateFlash(float deltaTime)
        {
            if (_hitTimer < -0.01f)
            {
                return;
            }

            _hitTimer -= deltaTime;
            PushMaterialValues(Mathf.Clamp01(_hitTimer / HitSeconds));
        }

        void PushMaterialValues(float flash)
        {
            if (!_outlineRead && Renderers.Length > 0 && Renderers[0] != null && Renderers[0].sharedMaterial != null)
            {
                Material material = Renderers[0].sharedMaterial;
                _outline = material.HasProperty(OutlineColorId) ? material.GetColor(OutlineColorId) : Color.black;
                _outlineRead = true;
            }

            float pulse = _raging ? Mathf.Lerp(RagePulseLow, 1f, (Mathf.Sin(Time.time * RagePulseSpeed) * 0.5f) + 0.5f) : 0f;
            _block.SetFloat(FlashId, flash);
            _block.SetColor(TintId, _tint * Color.Lerp(Color.white, RageTint, pulse));
            _block.SetVector(BodyHueId, _bodyHue);
            _block.SetColor(GlowId, RageGlow * pulse);
            _block.SetColor(OutlineColorId, _raging ? RageOutline : _outline);
            foreach (Renderer part in Renderers)
            {
                part.SetPropertyBlock(_block);
            }
        }
    }
}
