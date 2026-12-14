using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>How a building is marked for the player who could pull it up.</summary>
    public enum BuildingMark
    {
        /// <summary>Drawn like any other building.</summary>
        None = 0,

        /// <summary>Within reach: a grab from here could take it. A white outline.</summary>
        InReach = 1,

        /// <summary>The one a grab would take right now. A thicker yellow outline, and it glows.</summary>
        Target = 2
    }

    /// <summary>One building prop. The same object stands, gets carried and flies.</summary>
    public sealed class BuildingView : MonoBehaviour
    {
        const float PopSeconds = 0.42f;
        const float GrabShake = 0.16f;
        const float GrabRise = 3f;
        const float NotBeingGrabbed = -1f;
        const float ShudderSeconds = 0.35f;
        const float ShudderSway = 0.35f;

        // The toon shader's outline is a few pixels wide whatever the distance; these are in pixels at 720p.
        const float InReachOutlinePixels = 3.4f;
        const float TargetOutlinePixels = 5.2f;

        static readonly int GlowId = Shader.PropertyToID("_Glow");
        static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        static readonly Color HighlightGlow = new Color(0.34f, 0.27f, 0.06f, 1f);
        static readonly Color InReachOutline = Color.white;
        static readonly Color TargetOutline = new Color(1f, 0.82f, 0.18f, 1f);

        public Renderer Body;
        public Renderer LowDetail;
        public BoxCollider Hitbox;
        public BuildingSize Size;

        Vector3 _home;
        Quaternion _homeRotation = Quaternion.identity;
        bool _standing = true;
        bool _settled = true;
        float _popElapsed = PopSeconds;
        float _shudderElapsed = ShudderSeconds;
        MaterialPropertyBlock _block;

        /// <summary>How the building is marked just now.</summary>
        public BuildingMark Mark { get; private set; }

        /// <summary>True while the building glows as the one a grab would take.</summary>
        public bool IsHighlighted => Mark == BuildingMark.Target;

        /// <summary>The outline's width as drawn, in pixels at 720p; zero while the building is not marked.</summary>
        public float MarkOutlinePixels => Mark == BuildingMark.Target ? TargetOutlinePixels : Mark == BuildingMark.InReach ? InReachOutlinePixels : 0f;

        /// <summary>
        /// Marks the building for the player who could pull it up, or clears the mark. Only this
        /// building's own drawing changes; the material it shares with its neighbours is left alone.
        /// </summary>
        public void SetMark(BuildingMark mark)
        {
            if (mark == Mark)
            {
                return;
            }

            Mark = mark;
            ApplyLook();
        }

        /// <summary>
        /// Sets the look of the one thing a grab would take on a toon drawing: the thicker yellow outline and the glow.
        /// A building's own mark, and a defence tank's (story 096).
        /// </summary>
        public static void SetTargetLook(MaterialPropertyBlock block)
        {
            block.SetColor(GlowId, HighlightGlow);
            block.SetFloat(OutlineWidthId, TargetOutlinePixels);
            block.SetColor(OutlineColorId, TargetOutline);
        }

        void ApplyLook()
        {
            if (Mark == BuildingMark.None)
            {
                Body.SetPropertyBlock(null);
                return;
            }

            _block ??= new MaterialPropertyBlock();
            bool target = Mark == BuildingMark.Target;
            _block.SetColor(GlowId, target ? HighlightGlow : Color.clear);
            _block.SetFloat(OutlineWidthId, target ? TargetOutlinePixels : InReachOutlinePixels);
            _block.SetColor(OutlineColorId, target ? TargetOutline : InReachOutline);
            Body.SetPropertyBlock(_block);
        }

        void SetDrawn(bool drawn)
        {
            Body.enabled = drawn;
            LowDetail.enabled = drawn;
        }

        /// <summary>Puts the building in its slot and gives it its colour.</summary>
        public void Place(Vector3 position, Quaternion rotation, Material material)
        {
            _home = position;
            _homeRotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.sharedMaterial = material;
            LowDetail.sharedMaterial = material;
        }

        /// <summary>
        /// Shakes the standing building for a moment where it stands: a grab too weak for a tower (story 081).
        /// </summary>
        public void Shudder()
        {
            _shudderElapsed = 0f;
            _settled = false;
        }

        /// <summary>True while the building shakes from a refused grab.</summary>
        public bool IsShuddering => _shudderElapsed < ShudderSeconds;

        /// <summary>
        /// Draws the building in its slot, popping up if it just returned. A grab progress from 0 to 1
        /// lifts it out of the ground; a negative value means nobody is pulling on it.
        /// </summary>
        public void ShowStanding(float grabProgress, float deltaTime)
        {
            bool beingGrabbed = grabProgress > NotBeingGrabbed;
            if (_standing && _settled && !beingGrabbed)
            {
                return;
            }

            if (!_standing)
            {
                _standing = true;
                _popElapsed = 0f;
                SetDrawn(true);
                Hitbox.enabled = true;
            }

            float scale = 1f;
            if (_popElapsed < PopSeconds)
            {
                _popElapsed += deltaTime;
                float t = Mathf.Clamp01(_popElapsed / PopSeconds);
                float inverse = t - 1f;
                scale = 1f + (2.7f * inverse * inverse * inverse) + (1.7f * inverse * inverse);
            }

            Vector3 offset = Vector3.zero;
            Quaternion sway = Quaternion.identity;
            if (_shudderElapsed < ShudderSeconds)
            {
                _shudderElapsed += deltaTime;
                float left = 1f - Mathf.Clamp01(_shudderElapsed / ShudderSeconds);
                sway = Quaternion.Euler(Mathf.Sin(_shudderElapsed * 60f) * ShudderSway * left, 0f, Mathf.Cos(_shudderElapsed * 53f) * ShudderSway * left);
            }

            if (beingGrabbed)
            {
                float shake = GrabShake * (0.4f + grabProgress);
                offset = new Vector3(
                    Mathf.Sin(Time.time * 70f) * shake,
                    GrabRise * grabProgress,
                    Mathf.Cos(Time.time * 63f) * shake);
            }

            transform.SetPositionAndRotation(_home + offset, sway * _homeRotation);
            transform.localScale = new Vector3(scale, scale, scale);
            _settled = !beingGrabbed && _popElapsed >= PopSeconds && _shudderElapsed >= ShudderSeconds;
        }

        /// <summary>Draws the building carried or in flight.</summary>
        public void ShowCarried(Vector3 position, Quaternion rotation, float scale)
        {
            Leave();
            SetDrawn(true);
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = new Vector3(scale, scale, scale);
        }

        /// <summary>Hides the building until it regrows.</summary>
        public void Hide()
        {
            Leave();
            SetDrawn(false);
        }

        void Leave()
        {
            if (_standing)
            {
                _standing = false;
                _settled = false;
                Hitbox.enabled = false;
            }
        }
    }
}
