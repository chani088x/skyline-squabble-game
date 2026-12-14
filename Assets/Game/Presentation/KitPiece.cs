using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// A piece of the course-building kit: a gate, a pressure plate, a raft, a fence section and so on.
    /// The prefab says which parts move and light up and by how much; the course view supplies the
    /// state. Variants of a piece change these values, its colours or its mesh, not its code.
    /// </summary>
    public sealed class KitPiece : MonoBehaviour
    {
        static readonly int TintId = Shader.PropertyToID("_Tint");

        /// <summary>The part that moves: a gate's leaf, a plate's top, a pickup's item.</summary>
        public Transform Moving;

        /// <summary>Parts placed at the two ends of a gate.</summary>
        public Transform[] Ends;

        /// <summary>The part whose colour shows the state.</summary>
        public Renderer Indicator;

        /// <summary>Shown only while a gate is locked.</summary>
        public GameObject LockMark;

        public Color IdleColor = Color.white;
        public Color ActiveColor = new Color(0.55f, 1f, 0.6f);

        /// <summary>How far <see cref="Moving"/> travels, in metres, between off and fully on.</summary>
        public float Travel = 1f;

        /// <summary>Degrees per second a pickup turns.</summary>
        public float SpinSpeed;

        MaterialPropertyBlock _block;
        Vector3 _restPosition;
        bool _hasRest;

        /// <summary>How far along its travel the moving part is, 0 to 1.</summary>
        public float Amount { get; private set; }

        /// <summary>True when the indicator shows the active colour.</summary>
        public bool Lit { get; private set; }

        void Awake()
        {
            SetLit(false);
        }

        /// <summary>Moves the moving part down by a fraction of its travel: 0 is at rest, 1 is fully moved.</summary>
        public void SetAmount(float amount)
        {
            if (Moving == null)
            {
                return;
            }

            if (!_hasRest)
            {
                _restPosition = Moving.localPosition;
                _hasRest = true;
            }

            Amount = Mathf.Clamp01(amount);
            Moving.localPosition = _restPosition + (Vector3.down * (Travel * Amount));
        }

        /// <summary>Shows the idle or the active colour.</summary>
        public void SetLit(bool lit)
        {
            Lit = lit;
            if (Indicator == null)
            {
                return;
            }

            _block ??= new MaterialPropertyBlock();
            _block.SetColor(TintId, lit ? ActiveColor : IdleColor);
            Indicator.SetPropertyBlock(_block);
        }

        /// <summary>Shows or hides the lock mark.</summary>
        public void SetLocked(bool locked)
        {
            if (LockMark != null && LockMark.activeSelf != locked)
            {
                LockMark.SetActive(locked);
            }
        }

        void Update()
        {
            if (SpinSpeed != 0f && Moving != null)
            {
                Moving.Rotate(0f, SpinSpeed * Time.deltaTime, 0f, Space.World);
            }
        }
    }
}
