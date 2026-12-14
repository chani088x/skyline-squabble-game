using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Four shots: a slow orbit over the city on the menu, the home screen's stage (story 050), a
    /// chase view behind the monster during a match, and an orbit around the winner afterwards. Shot
    /// changes blend, except to and from the stage, which cut; shake applies to all. The chase view
    /// can be zoomed in and out.
    /// </summary>
    public sealed class GameCamera : MonoBehaviour
    {
        /// <summary>The camera's current shot.</summary>
        public enum Shot
        {
            Attract,
            ThirdPerson,
            Outro,
            Stage,

            /// <summary>The map's introduction before a match's first round (story 126).</summary>
            Intro
        }

        const float BlendSeconds = 0.55f;
        const float CollisionRadius = 0.7f;
        const float MinimumFollowDistance = 0.5f;
        const float OutroSwayDegrees = 9f;
        const int OutroDirections = 16;

        public Camera View;
        public Transform Sky;
        public float ThirdPersonFov = 62f;
        public float DashFovBoost = 9f;
        public float AttractFov = 52f;
        public float OutroFov = 46f;

        /// <summary>The map's introduction (story 126): the lens while the camera turns round the city.</summary>
        public float IntroCityFov = 52f;

        /// <summary>The lens on the Ferris wheel.</summary>
        public float IntroGimmickFov = 46f;

        /// <summary>How far under the wheel's axle that camera looks, in metres: the wheel stands in the upper part, over its name.</summary>
        public float IntroGimmickLookDrop = 6f;
        public float ShakeDecay = 2.8f;
        public float ShakeDegrees = 2.2f;

        [Header("Chase view")]
        public float PivotHeight = 9.5f;
        public float FollowDistance = 17f;
        public float CarryPivotHeight = 15.5f;
        public float CarryFollowDistance = 26f;
        public float CarrySideOffset = 4f;

        [Tooltip("With a tower in hand (story 081) the view stands this many times farther back and higher, so the tower does not fill it.")]
        public float TowerCarryFactor = 1.45f;

        [Header("Shoulder view (story 112)")]
        [Tooltip("With the water gun in hand the view comes in over the monster's shoulder: its pivot this high over the feet, in metres.")]
        public float AimPivotHeight = 7f;

        [Tooltip("How far behind its pivot the shoulder view stands, in metres (before the zoom).")]
        public float AimFollowDistance = 9f;

        [Tooltip("How far to the side of the monster the shoulder view's pivot is, in metres: to the left, or to the right when the player has chosen that shoulder (story 124). The monster stands on the other side of the crosshair, and the gun in its far hand farther out, clear of it.")]
        public float AimSideOffset = 5f;

        [Tooltip("How fast the shoulder view crosses to the other shoulder when the side is changed with the gun in hand (story 124), in crossings per second.")]
        public float AimSideSpeed = 3f;

        [Tooltip("How fast the view moves into the shoulder view and back, in parts of the way per second.")]
        public float AimBlendSpeed = 3f;

        [Tooltip("Looking up in the shoulder view, the view tilts where it stands; off, it swings down behind the monster as the plain view does, into the street's trees.")]
        public bool AimLevelLookUp = true;

        [Header("Zoom")]
        public float MinZoomFactor = 0.55f;
        public float MaxZoomFactor = 1.7f;
        public float ZoomStep = 0.115f;
        public float ZoomSharpness = 10f;
        public float HeightSharpness = 9f;

        [Header("Winner view")]
        public float OutroOrbitRadius = 27f;
        public float OutroHeight = 11f;
        public float OutroLookHeight = 5.4f;

        [Tooltip("How far up the player can turn the winner view, in degrees: enough to bring a building held overhead below the result plates (16 does at the top of a hop), not so far that the winner leaves the picture.")]
        public float OutroMaxLookUp = 18f;
        [Tooltip("How far down the player can turn the winner view, in degrees.")]
        public float OutroMaxLookDown = 10f;

        Shot _shot = Shot.Attract;
        float _blend = 1f;
        float _shake;
        float _orbit;
        float _outroAzimuth;
        float _outroTime;
        float _outroLookUp;
        float _outroZoom = 1f;
        bool _outroTurned;
        float _fov;
        float _carry;
        float _distance;
        float _tower;
        float _aim;

        // Which side of the monster the shoulder view is on as drawn: -1 left, 1 right (story 124).
        float _aimSide = -1f;
        float _zoom = 1f;
        float _zoomShown = 1f;
        float _followHeight;
        Vector3 _fromPosition;
        Quaternion _fromRotation;
        float _fromFov;

        /// <summary>While true this rig leaves the camera alone; a cutscene is driving it.</summary>
        public bool Suspended { get; set; }

        /// <summary>Current shake trauma, 0 to 1.</summary>
        public float Shake => _shake;

        /// <summary>How far, in degrees, the shake could turn the camera on the last frame it was drawn.</summary>
        public float ShakeAngle { get; private set; }

        /// <summary>The active shot.</summary>
        public Shot CurrentShot => _shot;

        /// <summary>Current distance from the view pivot to the camera.</summary>
        public float CurrentFollowDistance => _distance;

        /// <summary>Chase distance multiplier chosen by the player; below 1 is closer.</summary>
        public float ZoomFactor
        {
            get => _zoom;
            set => _zoom = Mathf.Clamp(value, MinZoomFactor, MaxZoomFactor);
        }

        /// <summary>The zoom as currently drawn, which eases towards <see cref="ZoomFactor"/>.</summary>
        public float ShownZoom => _zoomShown;

        /// <summary>Raised when the player changes the zoom.</summary>
        public event System.Action<float> ZoomChanged;

        /// <summary>Zooms by a number of steps; positive moves the camera closer.</summary>
        public void AdjustZoom(float steps)
        {
            if (Mathf.Abs(steps) < 0.0001f)
            {
                return;
            }

            float before = _zoom;
            ZoomFactor = _zoom - (steps * ZoomStep);
            if (!Mathf.Approximately(before, _zoom))
            {
                ZoomChanged?.Invoke(_zoom);
            }
        }

        /// <summary>How far, in degrees, a trauma turns the camera at most: small knocks barely show, big ones do.</summary>
        public static float ShakeAngleFor(float trauma, float fullDegrees)
        {
            float clamped = Mathf.Clamp01(trauma);
            return clamped * clamped * fullDegrees;
        }

        /// <summary>Adds trauma to the camera; large values shake harder.</summary>
        public void AddShake(float amount)
        {
            _shake = Mathf.Clamp01(_shake + amount);
        }

        /// <summary>Slow helicopter orbit over downtown.</summary>
        public void ShowAttract(float deltaTime)
        {
            SetShot(Shot.Attract);
            _orbit += deltaTime * 4f;
            float radians = _orbit * Mathf.Deg2Rad;
            var position = new Vector3(Mathf.Sin(radians) * 175f, 72f, Mathf.Cos(radians) * 175f);
            Apply(position, Quaternion.LookRotation(new Vector3(0f, 22f, 0f) - position), AttractFov, deltaTime);
        }

        /// <summary>The home screen's stage (story 050): a still view, worked out by <see cref="HomeStage.CameraPose"/>.</summary>
        public void ShowStage(Vector3 position, Quaternion rotation, float fieldOfView, float deltaTime)
        {
            SetShot(Shot.Stage);
            Apply(position, rotation, fieldOfView, deltaTime);
        }

        /// <summary>
        /// The map's introduction (story 126): the view from <paramref name="eye"/> at <paramref name="look"/>. It
        /// cuts in and out, and from one of its pictures to the next.
        /// </summary>
        public void ShowIntro(Vector3 eye, Vector3 look, float fieldOfView, float deltaTime)
        {
            SetShot(Shot.Intro);
            Apply(eye, Quaternion.LookRotation(look - eye), fieldOfView, deltaTime);
        }

        /// <summary>
        /// Of the ways a camera may stand off <paramref name="target"/> (on the ground, best first), the first with
        /// nothing between the two; with something in every way, the one that is clear the farthest. Looked for from
        /// <paramref name="clear"/> metres out of the target, past its own body, to the camera's place
        /// <paramref name="distance"/> metres out and <paramref name="lift"/> above it.
        /// </summary>
        public static int ClearestSide(Vector3 target, Vector2[] sides, float clear, float distance, float lift)
        {
            int best = 0;
            float bestFree = -1f;
            for (int i = 0; i < sides.Length; i++)
            {
                Vector3 end = target + new Vector3(sides[i].x * distance, lift, sides[i].y * distance);
                Vector3 way = (end - target).normalized;
                Vector3 from = target + (way * clear);
                float wanted = Vector3.Distance(from, end);
                float free = FreeDistance(from, way, wanted);
                if (free >= wanted)
                {
                    return i;
                }

                if (free > bestFree)
                {
                    bestFree = free;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>How far the view is into the shoulder view (story 112), 0 to 1.</summary>
        public float ShoulderShown => _aim;

        /// <summary>The shoulder view comes in over the right shoulder instead of the left (story 124, the player's setting).</summary>
        public bool AimOnRight { get; set; }

        /// <summary>Follows from behind the monster, pulling in rather than entering a building.</summary>
        /// <param name="carryingTower">A tower is in hand (story 081): the view backs off and rises by <see cref="TowerCarryFactor"/>.</param>
        /// <param name="aiming">
        /// The water gun is in hand (story 112): the view moves in over the monster's left shoulder, or its right
        /// with <see cref="AimOnRight"/> (story 124), so the monster stands to one side of the crosshair with the gun
        /// in its far hand out of the way, and back out when it is gone.
        /// Looking up there, the view tilts where it stands rather than dropping toward the street's trees.
        /// </param>
        public void ShowThirdPerson(Vector3 monster, float yaw, float pitch, bool carrying, bool dashing, float deltaTime, bool carryingTower = false, bool aiming = false)
        {
            // A jump lifts the view after the monster rather than with it, so the jump reads on screen.
            _followHeight = _shot == Shot.ThirdPerson
                ? Mathf.Lerp(_followHeight, monster.y, 1f - Mathf.Exp(-HeightSharpness * deltaTime))
                : monster.y;
            SetShot(Shot.ThirdPerson);
            _carry = Mathf.MoveTowards(_carry, carrying ? 1f : 0f, deltaTime * 3.5f);
            _tower = Mathf.MoveTowards(_tower, carryingTower ? 1f : 0f, deltaTime * 2f);
            float towerFactor = Mathf.Lerp(1f, TowerCarryFactor, _tower);
            // The side is the player's setting (story 124): taken at once while the view is the plain one, and
            // crossed a little at a time when it is changed in the shoulder view.
            float aimSide = AimOnRight ? 1f : -1f;
            _aimSide = _aim <= 0f ? aimSide : Mathf.MoveTowards(_aimSide, aimSide, deltaTime * AimSideSpeed * 2f);
            _aim = Mathf.MoveTowards(_aim, aiming ? 1f : 0f, deltaTime * AimBlendSpeed);
            float shoulder = Mathf.SmoothStep(0f, 1f, _aim);
            _zoomShown = Mathf.Lerp(_zoomShown, _zoom, 1f - Mathf.Exp(-ZoomSharpness * deltaTime));

            Quaternion rotation = Quaternion.Euler(-pitch, yaw, 0f);
            monster.y = _followHeight;
            Vector3 head = monster + (Vector3.up * Mathf.Lerp(Mathf.Lerp(PivotHeight, CarryPivotHeight, _carry) * towerFactor, AimPivotHeight, shoulder));
            // Carrying, the pivot moves right of the monster; with the water gun, to the shoulder chosen (stories 112 and 124).
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            float sideOffset = Mathf.Lerp(_carry * CarrySideOffset, _aimSide * AimSideOffset, shoulder);
            Vector3 side = sideOffset < 0f ? -right : right;
            sideOffset = Mathf.Abs(sideOffset);
            if (sideOffset > 0f && Physics.SphereCast(head, CollisionRadius, side, out RaycastHit sideHit, sideOffset, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                sideOffset = Mathf.Max(0f, sideHit.distance - 0.2f);
            }

            Vector3 pivot = head + (side * sideOffset);

            // Looking up, the plain view swings down behind the monster; the shoulder view stays at its height.
            Quaternion orbit = Quaternion.Euler(AimLevelLookUp ? -Mathf.Lerp(pitch, Mathf.Min(pitch, 0f), shoulder) : -pitch, yaw, 0f);
            Vector3 back = orbit * Vector3.back;
            float wanted = Mathf.Lerp(Mathf.Lerp(FollowDistance, CarryFollowDistance, _carry) * towerFactor, AimFollowDistance, shoulder) * _zoomShown;
            MoveDistanceToward(FreeDistance(pivot, back, wanted), deltaTime);
            Vector3 position = pivot + (back * _distance);
            position.y = Mathf.Max(position.y, 1.5f);

            float fov = _fov <= 0f ? ThirdPersonFov : Mathf.MoveTowards(_fov, ThirdPersonFov + (dashing ? DashFovBoost : 0f), deltaTime * 90f);
            Apply(position, rotation, fov, deltaTime);
        }

        /// <summary>Which way the winner view faces, in degrees; 0 looks towards world +Z.</summary>
        public float OutroHeading => Mathf.Repeat(_outroAzimuth + 180f, 360f);

        /// <summary>How far the player has turned the winner view up, in degrees; negative is down.</summary>
        public float OutroLookUp => _outroLookUp;

        /// <summary>True once the player has turned the winner view: it then stays where they left it.</summary>
        public bool OutroTurnedByPlayer => _outroTurned;

        /// <summary>
        /// Shows the winner from the most open side, swaying gently. In a street that side is along the
        /// road, so the camera keeps its distance instead of being pushed in by the buildings.
        /// </summary>
        public void ShowOutro(Vector3 focus, float deltaTime)
        {
            ShowOutro(focus, Vector2.zero, 0f, deltaTime);
        }

        /// <summary>
        /// The winner view, which the player can turn: <paramref name="turn"/>.x circles the winner so the
        /// view turns right, .y looks up, both in degrees, as the mouse looks during play. Zoom steps
        /// bring it closer (positive) or farther, as in play. Once turned it stops swaying by itself.
        /// </summary>
        public void ShowOutro(Vector3 focus, Vector2 turn, float zoomSteps, float deltaTime)
        {
            Vector3 look = focus + (Vector3.up * OutroLookHeight);
            float wanted = new Vector2(OutroOrbitRadius, OutroHeight - OutroLookHeight).magnitude;
            if (_shot != Shot.Outro)
            {
                _outroAzimuth = MostOpenAzimuth(look, wanted);
                _outroTime = 0f;
                _outroLookUp = 0f;
                _outroZoom = 1f;
                _outroTurned = false;
            }

            SetShot(Shot.Outro);
            _outroTime += deltaTime;
            float sway = Mathf.Sin(_outroTime * 0.7f) * OutroSwayDegrees;
            if (turn.sqrMagnitude > 0f)
            {
                if (!_outroTurned)
                {
                    // The sway stops where it is, so the first drag does not jerk the view.
                    _outroTurned = true;
                    _outroAzimuth += sway;
                }

                _outroAzimuth = Mathf.Repeat(_outroAzimuth + turn.x, 360f);
                _outroLookUp = Mathf.Clamp(_outroLookUp + turn.y, -OutroMaxLookDown, OutroMaxLookUp);
            }

            if (Mathf.Abs(zoomSteps) > 0.0001f)
            {
                _outroZoom = Mathf.Clamp(_outroZoom - (zoomSteps * ZoomStep), MinZoomFactor, MaxZoomFactor);
            }

            Vector3 direction = OutroDirection(_outroAzimuth + (_outroTurned ? 0f : sway));
            MoveDistanceToward(FreeDistance(look, direction, wanted * _outroZoom), deltaTime);
            Vector3 position = look + (direction * _distance);
            Quaternion toWinner = Quaternion.LookRotation(look - position);
            Apply(position, OutroAim(toWinner, _outroLookUp), OutroFov, deltaTime);
        }

        /// <summary>Tilts a view that faces the winner up by some degrees, about its own sideways axis.</summary>
        public static Quaternion OutroAim(Quaternion toWinner, float lookUp)
        {
            return toWinner * Quaternion.Euler(-lookUp, 0f, 0f);
        }

        Vector3 OutroDirection(float azimuth)
        {
            float radians = azimuth * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians) * OutroOrbitRadius, OutroHeight - OutroLookHeight, Mathf.Cos(radians) * OutroOrbitRadius).normalized;
        }

        /// <summary>The compass direction with the most room for the camera, preferring where it already is.</summary>
        float MostOpenAzimuth(Vector3 look, float wanted)
        {
            Vector3 toCamera = transform.position - look;
            float current = Mathf.Atan2(toCamera.x, toCamera.z) * Mathf.Rad2Deg;
            float best = current;
            float bestScore = float.MinValue;
            for (int i = 0; i < OutroDirections; i++)
            {
                float azimuth = i * (360f / OutroDirections);
                float free = FreeDistance(look, OutroDirection(azimuth), wanted);
                float score = free - (Mathf.Abs(Mathf.DeltaAngle(azimuth, current)) * 0.01f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = azimuth;
                }
            }

            return best;
        }

        static float FreeDistance(Vector3 from, Vector3 direction, float wanted)
        {
            if (Physics.SphereCast(from, CollisionRadius, direction, out RaycastHit hit, wanted, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return Mathf.Max(MinimumFollowDistance, hit.distance - 0.2f);
            }

            return wanted;
        }

        /// <summary>Comes in at once when something is in the way and eases back out when it clears.</summary>
        void MoveDistanceToward(float allowed, float deltaTime)
        {
            _distance = allowed < _distance || _distance <= 0f ? allowed : Mathf.MoveTowards(_distance, allowed, deltaTime * 24f);
        }

        void SetShot(Shot shot)
        {
            if (shot == _shot)
            {
                return;
            }

            // The stage stands high above the city: going to it or from it cuts, so the view never
            // sweeps down through its ground on the way. So does the map's introduction (story 126), which is
            // far from the monster and would sweep through the city to it.
            bool cut = shot == Shot.Stage || _shot == Shot.Stage || shot == Shot.Intro || _shot == Shot.Intro;
            _shot = shot;
            _blend = cut ? 1f : 0f;
            _fromPosition = transform.position;
            _fromRotation = transform.rotation;
            _fromFov = View.fieldOfView;
        }

        void Apply(Vector3 position, Quaternion rotation, float fov, float deltaTime)
        {
            if (Suspended)
            {
                return;
            }

            _fov = fov;
            float visibleFov = fov;
            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + (deltaTime / BlendSeconds));
                float t = Mathf.SmoothStep(0f, 1f, _blend);
                position = Vector3.Lerp(_fromPosition, position, t);
                rotation = Quaternion.Slerp(_fromRotation, rotation, t);
                visibleFov = Mathf.Lerp(_fromFov, fov, t);
            }

            ShakeAngle = ShakeAngleFor(_shake, ShakeDegrees);
            if (_shake > 0f)
            {
                float magnitude = ShakeAngle;
                rotation *= Quaternion.Euler(
                    (Mathf.PerlinNoise(Time.unscaledTime * 31f, 0.3f) - 0.5f) * 2f * magnitude,
                    (Mathf.PerlinNoise(0.7f, Time.unscaledTime * 31f) - 0.5f) * 2f * magnitude,
                    (Mathf.PerlinNoise(Time.unscaledTime * 23f, 0.9f) - 0.5f) * 2f * magnitude);
                _shake = Mathf.Max(0f, _shake - (ShakeDecay * deltaTime));
            }

            transform.SetPositionAndRotation(position, rotation);
            View.fieldOfView = visibleFov;
            Sky.position = position;
        }
    }
}
