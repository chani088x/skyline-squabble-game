using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Turns a monster into a physics ragdoll when it is beaten: the body, arms and feet become rigid
    /// bodies held together by character joints. Restoring puts every part back and hands control to
    /// the Animator again.
    /// </summary>
    public sealed class MonsterRagdoll : MonoBehaviour
    {
        const int IgnoreRaycastLayer = 2;
        const float CoreMass = 220f;
        const float LimbMass = 18f;

        public MonsterView View;

        struct Part
        {
            public Transform Transform;
            public Rigidbody Body;
            public Collider Collider;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        Part[] _parts;

        /// <summary>True while physics is moving the monster.</summary>
        public bool Active { get; private set; }

        /// <summary>The rigid body of the torso.</summary>
        public Rigidbody Core => _parts[0].Body;

        /// <summary>How many joints hold the limbs to the torso.</summary>
        public int JointCount { get; private set; }

        void Awake()
        {
            var core = View.Body.gameObject.AddComponent<SphereCollider>();
            core.center = new Vector3(0f, 1.75f, 0f);
            core.radius = 1.55f;
            _parts = new[]
            {
                CreatePart(View.Body, core, CoreMass),
                CreatePart(View.ArmLeft, Capsule(View.ArmLeft), LimbMass),
                CreatePart(View.ArmRight, Capsule(View.ArmRight), LimbMass),
                CreatePart(View.FootLeft, Ball(View.FootLeft), LimbMass),
                CreatePart(View.FootRight, Ball(View.FootRight), LimbMass)
            };

            for (int i = 1; i < _parts.Length; i++)
            {
                var joint = _parts[i].Transform.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = _parts[0].Body;
                joint.anchor = Vector3.zero;
                joint.swing1Limit = new SoftJointLimit { limit = 65f };
                joint.swing2Limit = new SoftJointLimit { limit = 65f };
                joint.lowTwistLimit = new SoftJointLimit { limit = -45f };
                joint.highTwistLimit = new SoftJointLimit { limit = 45f };
                joint.enableProjection = true;
                joint.enableCollision = false;
                JointCount++;
            }
        }

        static Collider Capsule(Transform arm)
        {
            var capsule = arm.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.center = new Vector3(0f, -0.55f, 0f);
            capsule.radius = 0.4f;
            capsule.height = 1.5f;
            return capsule;
        }

        static Collider Ball(Transform foot)
        {
            var ball = foot.gameObject.AddComponent<SphereCollider>();
            ball.center = new Vector3(0f, 0.34f, 0.2f);
            ball.radius = 0.5f;
            return ball;
        }

        static Part CreatePart(Transform target, Collider collider, float mass)
        {
            target.gameObject.layer = IgnoreRaycastLayer;
            collider.enabled = false;
            var body = target.gameObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.isKinematic = true;
            body.linearDamping = 0.15f;
            body.angularDamping = 0.8f;

            // Smoothing is switched on only while the ragdoll is falling. Left on for a part the Animator
            // moves, it draws the part a physics step behind its parent and that lag is then taken as
            // the part's new place, so the arms crept away from the shoulders as the monster moved and
            // jumped right off them when it was put back at a new starting point (story 031).
            body.interpolation = RigidbodyInterpolation.None;
            return new Part
            {
                Transform = target,
                Body = body,
                Collider = collider,
                Position = target.localPosition,
                Rotation = target.localRotation,
                Scale = target.localScale
            };
        }

        /// <summary>Lets physics take over, starting with a shove.</summary>
        public void Activate(Vector3 velocity)
        {
            if (Active)
            {
                return;
            }

            Active = true;
            View.Animator.enabled = false;
            foreach (Part part in _parts)
            {
                part.Transform.localScale = Vector3.one;
            }

            foreach (Part part in _parts)
            {
                part.Collider.enabled = true;
                part.Body.interpolation = RigidbodyInterpolation.Interpolate;
                part.Body.isKinematic = false;
                part.Body.AddForce(velocity, ForceMode.VelocityChange);
            }

            Core.AddTorque(Random.insideUnitSphere * 4f, ForceMode.VelocityChange);
        }

        /// <summary>
        /// Puts every part back where it was built and resumes animation. The built pose is used, not the
        /// pose at the moment of the fall: the Animator only turns the arms, so nothing else would ever
        /// bring an arm back to its shoulder.
        /// </summary>
        public void Restore()
        {
            if (!Active)
            {
                return;
            }

            Active = false;
            foreach (Part part in _parts)
            {
                part.Body.linearVelocity = Vector3.zero;
                part.Body.angularVelocity = Vector3.zero;
                part.Body.isKinematic = true;
                part.Body.interpolation = RigidbodyInterpolation.None;
                part.Collider.enabled = false;
                part.Transform.localPosition = part.Position;
                part.Transform.localRotation = part.Rotation;
                part.Transform.localScale = part.Scale;
            }

            View.Animator.enabled = true;
            View.Animator.Rebind();
            View.Animator.Update(0f);
        }
    }
}
