using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Advertising balloons tied to the ground. Each is a rigid body held by a joint that limits how
    /// far it can drift from its anchor; lift, wind, passing monsters and blasts push it around.
    /// Purely decorative and local to each machine.
    /// </summary>
    public sealed class BalloonField : MonoBehaviour
    {
        public const float RopeLength = 5.5f;

        const int IgnoreRaycastLayer = 2;
        const float BalloonRadius = 1.5f;
        const float Lift = 9f;
        const float WindPush = 0.45f;
        const float MonsterPush = 60f;
        const float MonsterTopHeight = 9f;

        static readonly Color[] Colours =
        {
            new Color(1f, 0.55f, 0.6f), new Color(1f, 0.84f, 0.42f), new Color(0.5f, 0.88f, 0.76f), new Color(0.62f, 0.72f, 1f), new Color(0.82f, 0.66f, 1f)
        };

        struct Balloon
        {
            public Rigidbody Body;
            public Transform Rope;
            public Vector3 Anchor;
        }

        readonly List<Balloon> _balloons = new List<Balloon>();
        MonsterView[] _monsters;
        float _monsterRadius;

        /// <summary>Current wind, set by the environment each frame.</summary>
        public Vector3 Wind { get; set; }

        /// <summary>How many balloons exist.</summary>
        public int Count => _balloons.Count;

        /// <summary>The rigid body of a balloon.</summary>
        public Rigidbody BodyAt(int index)
        {
            return _balloons[index].Body;
        }

        /// <summary>Where a balloon is tied down.</summary>
        public Vector3 AnchorAt(int index)
        {
            return _balloons[index].Anchor;
        }

        /// <summary>Creates one balloon per anchor.</summary>
        public void Create(IReadOnlyList<Vector3> anchors, Material material, MonsterView[] monsters, float monsterRadius)
        {
            _monsters = monsters;
            _monsterRadius = monsterRadius;

            var balloonShape = new MeshBuilder();
            balloonShape.AddSphere(Vector3.zero, new Vector3(BalloonRadius, BalloonRadius * 1.15f, BalloonRadius), Color.white, 16, 12);
            balloonShape.AddCone(new Vector3(0f, -BalloonRadius * 1.3f, 0f), 0.28f, 0.35f, Color.white, 8);
            Mesh balloonMesh = balloonShape.ToMesh("Balloon");
            var ropeShape = new MeshBuilder();
            ropeShape.AddCylinder(Vector3.zero, 0.05f, 1f, new Color(0.35f, 0.3f, 0.4f), 6);
            Mesh ropeMesh = ropeShape.ToMesh("BalloonRope");

            for (int i = 0; i < anchors.Count; i++)
            {
                var tinted = new Material(material);
                tinted.SetColor("_Tint", Colours[i % Colours.Length]);

                var balloonObject = new GameObject("Balloon") { layer = IgnoreRaycastLayer };
                balloonObject.transform.SetParent(transform, false);
                balloonObject.transform.position = anchors[i] + (Vector3.up * (RopeLength + BalloonRadius));
                balloonObject.AddComponent<MeshFilter>().sharedMesh = balloonMesh;
                balloonObject.AddComponent<MeshRenderer>().sharedMaterial = tinted;
                balloonObject.AddComponent<SphereCollider>().radius = BalloonRadius;
                var body = balloonObject.AddComponent<Rigidbody>();
                body.mass = 2f;
                body.useGravity = false;
                body.linearDamping = 1.3f;
                body.angularDamping = 2.5f;
                body.interpolation = RigidbodyInterpolation.Interpolate;

                // The rope: a joint to a fixed point in the world that lets the balloon move freely
                // inside a sphere of the rope's length and no further.
                var joint = balloonObject.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = new Vector3(0f, -BalloonRadius * 1.3f, 0f);
                joint.connectedAnchor = anchors[i];
                joint.xMotion = ConfigurableJointMotion.Limited;
                joint.yMotion = ConfigurableJointMotion.Limited;
                joint.zMotion = ConfigurableJointMotion.Limited;
                joint.linearLimit = new SoftJointLimit { limit = RopeLength };

                var ropeObject = new GameObject("BalloonRope");
                ropeObject.transform.SetParent(transform, false);
                ropeObject.AddComponent<MeshFilter>().sharedMesh = ropeMesh;
                var ropeRenderer = ropeObject.AddComponent<MeshRenderer>();
                ropeRenderer.sharedMaterial = material;
                ropeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                _balloons.Add(new Balloon { Body = body, Rope = ropeObject.transform, Anchor = anchors[i] });
            }
        }

        void FixedUpdate()
        {
            foreach (Balloon balloon in _balloons)
            {
                Rigidbody body = balloon.Body;
                body.AddForce((Vector3.up * Lift) + (Wind * WindPush), ForceMode.Acceleration);
                foreach (MonsterView monster in _monsters)
                {
                    if (!monster.isActiveAndEnabled)
                    {
                        continue;
                    }

                    // The monster is treated as an upright cylinder: anything beside it below head height is shoved sideways.
                    Vector3 away = body.position - monster.transform.position;
                    float height = away.y;
                    away.y = 0f;
                    float reach = _monsterRadius + BalloonRadius + 0.5f;
                    if (height < MonsterTopHeight && away.sqrMagnitude < reach * reach)
                    {
                        float distance = away.magnitude;
                        float depth = 1f - (distance / reach);
                        Vector3 direction = distance > 0.05f ? away / distance : Vector3.right;
                        body.AddForce((direction + (Vector3.up * 0.2f)) * (MonsterPush * depth), ForceMode.Acceleration);
                    }
                }
            }
        }

        void LateUpdate()
        {
            foreach (Balloon balloon in _balloons)
            {
                Vector3 knot = balloon.Body.transform.TransformPoint(new Vector3(0f, -BalloonRadius * 1.3f, 0f));
                Vector3 along = knot - balloon.Anchor;
                float length = along.magnitude;
                balloon.Rope.position = balloon.Anchor;
                if (length > 0.01f)
                {
                    balloon.Rope.rotation = Quaternion.FromToRotation(Vector3.up, along / length);
                }

                balloon.Rope.localScale = new Vector3(1f, length, 1f);
            }
        }
    }
}
