using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Cosmetic cars that drive the road grid. Each is a rigid body: it follows its lane kinematically
    /// until a monster stomps past or a blast reaches it, then physics throws it and it tumbles until
    /// it is put back on the road. Cars are local to each machine and have no effect on the match.
    /// </summary>
    public sealed class TrafficSystem : MonoBehaviour
    {
        const int CarCount = 90;
        const int IgnoreRaycastLayer = 2;
        const float Speed = 11f;

        /// <summary>How far a car drives from its road's middle line (story 061: the dressing check keeps pieces out of the lanes).</summary>
        public const float LaneOffset = 2.2f;

        const float KickRadius = 6.5f;
        const float KickSpeed = 17f;
        const float FlySeconds = 4.5f;
        const float DrawDistance = 260f;
        const float CarBoundsRadius = 2.6f;

        struct Car
        {
            public Transform Transform;
            public Rigidbody Body;
            public bool AlongZ;
            public float Line;
            public float Along;
            public float Direction;
            public float FlyTimer;
        }

        readonly Car[] _cars = new Car[CarCount];
        readonly Renderer[] _renderers = new Renderer[CarCount];
        readonly BoundingSphere[] _bounds = new BoundingSphere[CarCount];
        MonsterView[] _monsters;
        CullingGroup _culling;
        bool _ready;

        /// <summary>Raised with the position of a car that was just thrown into the air.</summary>
        public event System.Action<Vector3> CarKicked;

        /// <summary>How many cars exist.</summary>
        public int TotalCars => CarCount;

        /// <summary>How many cars are being drawn after culling by view and distance.</summary>
        public int VisibleCars { get; private set; }

        /// <summary>How many cars are tumbling under physics right now.</summary>
        public int FlyingCars { get; private set; }

        /// <summary>Creates the cars.</summary>
        /// <param name="course">When given, no car is put on the roads the course has closed.</param>
        public void Spawn(Mesh carMesh, Material[] tints, MonsterView[] monsters, int seed, CourseLayout course = null)
        {
            _monsters = monsters;
            var random = new System.Random(seed);
            for (int i = 0; i < _cars.Length; i++)
            {
                var car = new GameObject("Car") { layer = IgnoreRaycastLayer };
                car.transform.SetParent(transform, false);
                car.AddComponent<MeshFilter>().sharedMesh = carMesh;
                _renderers[i] = car.AddComponent<MeshRenderer>();
                _renderers[i].sharedMaterial = tints[random.Next(tints.Length)];
                var box = car.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.7f, 0f);
                box.size = new Vector3(1.6f, 1.3f, 3.1f);
                var body = car.AddComponent<Rigidbody>();
                body.mass = 60f;
                body.isKinematic = true;
                body.angularDamping = 0.4f;

                float line = (random.Next(10) - 4.5f) * CityLayout.Pitch;
                _cars[i] = new Car
                {
                    Transform = car.transform,
                    Body = body,
                    AlongZ = random.Next(2) == 0,
                    Line = Mathf.Clamp(line, -CityLayout.RingRoad, CityLayout.RingRoad),
                    Along = ((float)random.NextDouble() * 370f) - 185f,
                    Direction = random.Next(2) == 0 ? 1f : -1f
                };
                while (course != null && IsClosed(course, _cars[i].AlongZ, _cars[i].Line))
                {
                    _cars[i].Line = Mathf.Clamp((random.Next(10) - 4.5f) * CityLayout.Pitch, -CityLayout.RingRoad, CityLayout.RingRoad);
                }

                // Every car drives at one speed, so two put into the same lane inside each other stay
                // that way for good, their sides flickering through one another (story 036).
                for (int attempt = 0; attempt < SpacingAttempts && GapToLaneNeighbour(i) < MinimumGap; attempt++)
                {
                    _cars[i].Along = ((float)random.NextDouble() * LapLength) - (LapLength * 0.5f);
                }
            }

            // Cars outside the view or far from the camera are not drawn at all.
            Camera view = Camera.main;
            _culling = new CullingGroup { targetCamera = view };
            _culling.SetBoundingSpheres(_bounds);
            _culling.SetBoundingSphereCount(CarCount);
            _culling.SetBoundingDistances(new[] { DrawDistance });
            _culling.SetDistanceReferencePoint(view.transform);
            _culling.onStateChanged = OnCullingChanged;
            _ready = true;
        }

        /// <summary>How far along the lane the nearest earlier car in the same lane is, counting round the end of the road.</summary>
        float GapToLaneNeighbour(int index)
        {
            float nearest = float.MaxValue;
            for (int other = 0; other < index; other++)
            {
                if (_cars[other].AlongZ != _cars[index].AlongZ || _cars[other].Direction != _cars[index].Direction || Mathf.Abs(_cars[other].Line - _cars[index].Line) > 0.5f)
                {
                    continue;
                }

                float apart = Mathf.Abs(_cars[other].Along - _cars[index].Along);
                nearest = Mathf.Min(nearest, Mathf.Min(apart, LapLength - apart));
            }

            return nearest;
        }

        /// <summary>The smallest distance between two cars that share a lane and a direction. For tests.</summary>
        public float SmallestLaneGap
        {
            get
            {
                float smallest = float.MaxValue;
                for (int i = 1; i < _cars.Length; i++)
                {
                    smallest = Mathf.Min(smallest, GapToLaneNeighbour(i));
                }

                return smallest;
            }
        }

        /// <summary>The least room a car is given from the one ahead in its lane, in metres.</summary>
        public const float MinimumGap = 6f;

        const float LapLength = 370f;
        const int SpacingAttempts = 60;

        static bool IsClosed(CourseLayout course, bool alongZ, float line)
        {
            foreach (float closed in alongZ ? course.ClosedRoadsX : course.ClosedRoadsZ)
            {
                if (Mathf.Abs(closed - line) < 0.5f)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How many cars drive on a road line; for checking closed roads.</summary>
        public int CarsOnLine(bool alongZ, float line)
        {
            int count = 0;
            foreach (Car car in _cars)
            {
                count += car.AlongZ == alongZ && Mathf.Abs(car.Line - line) < 0.5f ? 1 : 0;
            }

            return count;
        }

        /// <summary>Throws every car within the radius away from a point. Returns how many were thrown.</summary>
        public int Blast(Vector3 center, float radius, float speed)
        {
            int thrown = 0;
            for (int i = 0; i < _cars.Length; i++)
            {
                if ((_cars[i].Transform.position - center).sqrMagnitude <= radius * radius)
                {
                    Launch(ref _cars[i], center, speed);
                    thrown++;
                }
            }

            return thrown;
        }

        void OnCullingChanged(CullingGroupEvent change)
        {
            _renderers[change.index].enabled = change.isVisible && change.currentDistance == 0;
        }

        void OnDestroy()
        {
            _culling?.Dispose();
        }

        void Update()
        {
            if (!_ready)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            int visible = 0;
            int flying = 0;
            for (int i = 0; i < _cars.Length; i++)
            {
                ref Car car = ref _cars[i];
                visible += _renderers[i].enabled ? 1 : 0;
                car.Along += car.Direction * Speed * deltaTime;
                if (Mathf.Abs(car.Along) > 185f)
                {
                    car.Along = -car.Direction * 185f;
                }

                if (car.FlyTimer > 0f)
                {
                    car.FlyTimer -= deltaTime;
                    if (car.FlyTimer > 0f)
                    {
                        flying++;
                        _bounds[i] = new BoundingSphere(car.Transform.position, CarBoundsRadius);
                        continue;
                    }

                    car.Body.linearVelocity = Vector3.zero;
                    car.Body.angularVelocity = Vector3.zero;
                    car.Body.isKinematic = true;
                }

                float side = car.Line + (LaneOffset * car.Direction * (car.AlongZ ? 1f : -1f));
                Vector2 ground = car.AlongZ ? new Vector2(side, car.Along) : new Vector2(car.Along, side);
                float yaw = car.AlongZ ? (car.Direction > 0f ? 0f : 180f) : (car.Direction > 0f ? 90f : 270f);
                var position = new Vector3(ground.x, 0f, ground.y);
                car.Transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                _bounds[i] = new BoundingSphere(position + (Vector3.up * 0.6f), CarBoundsRadius);

                if (TryFindStomper(ground, out Vector3 stomper))
                {
                    Launch(ref car, stomper, KickSpeed);
                    flying++;
                }
            }

            VisibleCars = visible;
            FlyingCars = flying;
        }

        /// <summary>Hands a car to physics with a push away from the given point.</summary>
        void Launch(ref Car car, Vector3 from, float speed)
        {
            Vector3 away = car.Transform.position - from;
            away.y = 0f;
            Vector3 direction = ((away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * 0.6f) + Vector3.up;
            car.Body.isKinematic = false;
            car.Body.linearVelocity = Vector3.zero;
            car.Body.AddForce(direction.normalized * speed, ForceMode.VelocityChange);
            car.Body.AddTorque(Random.insideUnitSphere * 7f, ForceMode.VelocityChange);
            car.FlyTimer = FlySeconds;
            CarKicked?.Invoke(car.Transform.position + (Vector3.up * 0.5f));
        }

        bool TryFindStomper(Vector2 ground, out Vector3 position)
        {
            foreach (MonsterView monster in _monsters)
            {
                // A monster not in the game (the third and fourth wait hidden) kicks nothing.
                if (monster.isActiveAndEnabled && (monster.Position - ground).sqrMagnitude < KickRadius * KickRadius)
                {
                    position = monster.transform.position;
                    return true;
                }
            }

            position = Vector3.zero;
            return false;
        }
    }
}
