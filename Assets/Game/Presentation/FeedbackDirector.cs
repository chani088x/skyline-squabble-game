using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>Turns gameplay events into debris, dust, shockwaves, camera shake and sound.</summary>
    public sealed class FeedbackDirector : MonoBehaviour
    {
        const int DebrisCapacity = 110;
        const int PuffCapacity = 28;
        const int WaveCapacity = 6;
        const float Gravity = 42f;
        const float GroundHeight = 0.16f;

        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        static readonly int[] ImpactDebris = { 14, 22, 34, 48 };

        public GameView View;
        public GameCamera CameraRig;
        public AudioDirector Audio;
        public ParticleFx Particles;
        public MeshRenderer DebrisPrefab;
        public MeshRenderer PuffPrefab;
        public MeshRenderer WavePrefab;

        [Header("Pulling rumble (story 031)")]
        [Tooltip("Pitch of the rumble for a small building.")]
        public float GrabRumblePitch = 1.12f;
        [Tooltip("How much lower each size up rumbles.")]
        public float GrabRumblePitchPerSize = 0.16f;

        [Header("Falling buildings shake the camera (story 048)")]
        [Tooltip("Shake when a thrown building comes down, for a small, medium and large building. 1 is the hardest shake.")]
        public float[] LandingShake = { 0.8f, 0.9f, 1f };
        [Tooltip("Shake when a building falls apart: dropped from the hands or knocked down by a blast, by size.")]
        public float[] CrumbleShake = { 0.5f, 0.6f, 0.7f };
        [Tooltip("Within this distance of the camera a falling building shakes it fully.")]
        public float BuildingShakeNear = 45f;
        [Tooltip("From this distance on a falling building no longer shakes the camera.")]
        public float BuildingShakeFar = 150f;

        [Header("Hit stop (story 027)")]
        [Tooltip("Seconds the monsters are held still by the lightest hit.")]
        public float HitStopMinimum = 0.045f;
        [Tooltip("Seconds for a hit that does Hit Stop Full Damage or more.")]
        public float HitStopMaximum = 0.12f;
        public float HitStopFullDamage = 35f;
        [Tooltip("Seconds for the hit that ends the round.")]
        public float HitStopKnockout = 0.2f;

        [Header("A blow shakes the camera (story 095)")]
        [Tooltip("Shake up close for the lightest blow. 1 is the hardest shake.")]
        public float HitShakeLightest = 0.5f;
        [Tooltip("Shake up close for a blow of Hit Shake Full Damage or more.")]
        public float HitShakeHeaviest = 0.92f;
        public float HitShakeFullDamage = 35f;
        [Tooltip("Shake up close for the blow that ends the round.")]
        public float HitShakeKnockout = 1f;
        public Color[] DebrisColors =
        {
            new Color(1f, 0.97f, 0.92f),
            new Color(1f, 0.54f, 0.48f),
            new Color(0.36f, 0.52f, 0.72f),
            new Color(0.71f, 0.54f, 1f),
            new Color(1f, 0.84f, 0.42f)
        };

        struct Piece
        {
            public Transform Transform;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float Life;
            public float Size;
        }

        struct Puff
        {
            public Transform Transform;
            public Vector3 Velocity;
            public float Age;
            public float Duration;
            public float Size;
        }

        struct Wave
        {
            public MeshRenderer Renderer;
            public float Age;
            public float Radius;
        }

        readonly Piece[] _debris = new Piece[DebrisCapacity];
        readonly Puff[] _puffs = new Puff[PuffCapacity];
        readonly Wave[] _waves = new Wave[WaveCapacity];
        MaterialPropertyBlock _block;
        int _nextDebris;
        int _nextPuff;
        int _nextWave;
        MatchPhase _lastPhase = MatchPhase.Waiting;
        int _lastCountdown = -1;
        int _matchesStarted;

        /// <summary>Number of debris pieces currently flying, for diagnostics.</summary>
        public int ActiveDebris { get; private set; }

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            for (int i = 0; i < _debris.Length; i++)
            {
                MeshRenderer piece = Instantiate(DebrisPrefab, transform);
                piece.gameObject.SetActive(false);
                _debris[i].Transform = piece.transform;
            }

            for (int i = 0; i < _puffs.Length; i++)
            {
                MeshRenderer puff = Instantiate(PuffPrefab, transform);
                puff.gameObject.SetActive(false);
                _puffs[i].Transform = puff.transform;
            }

            for (int i = 0; i < _waves.Length; i++)
            {
                MeshRenderer wave = Instantiate(WavePrefab, transform);
                wave.gameObject.SetActive(false);
                _waves[i].Renderer = wave;
            }
        }

        void OnEnable()
        {
            View.EventRaised += OnSimEvent;
            View.MonsterReplaced += OnMonsterReplaced;
        }

        // The monsters are listened to from Start, when the view has made all four of them.
        bool _listening;

        void ListenToAll()
        {
            if (_listening)
            {
                return;
            }

            _listening = true;
            foreach (MonsterView monster in View.Monsters)
            {
                Listen(monster);
            }
        }

        void Listen(MonsterView monster)
        {
            monster.Stepped += OnMonsterStepped;
            monster.ThrowReleased += OnThrowReleased;
            monster.SlapLanded += OnSlapLanded;
        }

        void Forget(MonsterView monster)
        {
            monster.Stepped -= OnMonsterStepped;
            monster.ThrowReleased -= OnThrowReleased;
            monster.SlapLanded -= OnSlapLanded;
        }

        /// <summary>A slot drawn with another monster: its footsteps, throws and slaps are heard from the new one.</summary>
        void OnMonsterReplaced(int slot, MonsterView old, MonsterView fresh)
        {
            Forget(old);
            Listen(fresh);
        }

        void Start()
        {
            ListenToAll();
            View.MapChanged += OnMapChanged;
            OnMapChanged();
        }

        TrafficSystem _traffic;

        /// <summary>The map came or went (story 118): its cars are the ones listened to and blown about.</summary>
        void OnMapChanged()
        {
            if (_traffic != null)
            {
                _traffic.CarKicked -= OnCarKicked;
            }

            _traffic = View.City != null ? View.City.TrafficSystem : null;
            if (_traffic != null)
            {
                _traffic.CarKicked += OnCarKicked;
            }
        }

        void OnDisable()
        {
            View.EventRaised -= OnSimEvent;
            View.MonsterReplaced -= OnMonsterReplaced;
            View.MapChanged -= OnMapChanged;
        }

        void OnDestroy()
        {
            if (!_listening || View == null)
            {
                return;
            }

            foreach (MonsterView monster in View.Monsters)
            {
                if (monster != null)
                {
                    Forget(monster);
                }
            }
        }

        void OnThrowReleased(MonsterView monster)
        {
            Particles.Dust(monster.CarryPoint, 5, 1.1f);
        }

        void OnSlapLanded(MonsterView monster)
        {
            Particles.Dust(monster.FacePoint + (monster.transform.forward * 5f), 6, 1f);
        }

        void OnMonsterStepped(MonsterView monster)
        {
            if (!View.InSession)
            {
                return;
            }

            Vector3 position = monster.transform.position;
            Audio.PlayAt(AudioDirector.Cue.Footstep, position, 0.6f);
            Particles.Dust(position, 2, 0.9f);
        }

        void OnCarKicked(Vector3 position)
        {
            Audio.PlayAt(AudioDirector.Cue.CarKick, position, 0.8f);
            Particles.Dust(position, 4, 1f);
        }

        void Update()
        {
            float deltaTime = Time.deltaTime;
            StepDebris(deltaTime);
            StepPuffs(deltaTime);
            StepWaves(deltaTime);
            UpdateMatchCues();
            StopStrayRumbles();
        }

        /// <summary>A pull can end without an event of its own, when the monster is hit or the session ends.</summary>
        void StopStrayRumbles()
        {
            for (int slot = 0; slot < View.Monsters.Length; slot++)
            {
                if (Audio.GrabRumblePlaying(slot) && (!View.InSession || !View.HasSnapshot || View.Latest.Monster(slot).Grabbing == MonsterState.NoBuilding))
                {
                    Audio.StopGrabRumble(slot);
                }
            }
        }

        void OnSimEvent(SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                // Rage (story 086): a low boom and sparks round the monster.
                case SimEventKind.RageStarted:
                {
                    Vector3 at = Ground(simEvent.A);
                    Particles.Sparkle(at + (Vector3.up * 4f), 5f);
                    Particles.Smoke(at + Vector3.up, 10, 3f);
                    Audio.PlayAt(AudioDirector.Cue.ImpactLarge, at + (Vector3.up * 3f), 0.9f, 0.7f);
                    break;
                }

                case SimEventKind.Dashed:
                    SpawnPuffs(Ground(simEvent.A), 3, 0.9f);
                    Particles.Dust(Ground(simEvent.A), 9, 1.3f);
                    Audio.PlayAt(AudioDirector.Cue.Dash, Ground(simEvent.A));
                    break;

                case SimEventKind.Jumped:
                {
                    Vector3 at = Ground(simEvent.A) + (Vector3.up * simEvent.Value2);
                    if (simEvent.Value < 0.5f)
                    {
                        Particles.Dust(at, 7, 1.1f);
                    }
                    else
                    {
                        Particles.Sparkle(at + Vector3.up, 2.4f);
                    }

                    Audio.PlayAt(AudioDirector.Cue.Jump, at + (Vector3.up * 2f), 1f, simEvent.Value < 0.5f ? 1f : 1.25f);
                    break;
                }

                case SimEventKind.Landed:
                {
                    float weight = Mathf.InverseLerp(View.LightLandingSpeed, View.HeavyLandingSpeed, simEvent.Value);
                    SpawnPuffs(Ground(simEvent.A), 2 + Mathf.RoundToInt(weight * 3f), 0.8f + (weight * 0.4f));
                    Particles.Dust(Ground(simEvent.A), 6 + Mathf.RoundToInt(weight * 10f), 1f + weight);
                    Audio.PlayAt(AudioDirector.Cue.Land, Ground(simEvent.A), 0.5f + (weight * 0.5f));
                    CameraRig.AddShake(0.16f * weight * ShakeAt(simEvent.A));
                    break;
                }

                case SimEventKind.GrabStarted:
                {
                    // The rumble lasts as long as the pull does; a bigger building rumbles lower.
                    int pulled = simEvent.Building >= 0 && simEvent.Building < View.Layout.Length ? (int)View.Layout[simEvent.Building].Size : 0;
                    Audio.StartGrabRumble(simEvent.Monster, ViewPosition(simEvent.Monster), GrabRumblePitch - (pulled * GrabRumblePitchPerSize));
                    break;
                }

                case SimEventKind.GrabCancelled:
                    Audio.StopGrabRumble(simEvent.Monster);
                    Audio.PlayAt(AudioDirector.Cue.GrabCancel, ViewPosition(simEvent.Monster), 0.8f);
                    break;

                case SimEventKind.PhaseChanged:
                    Audio.StopGrabRumble(0);
                    Audio.StopGrabRumble(1);
                    break;

                case SimEventKind.Grabbed:
                    Audio.StopGrabRumble(simEvent.Monster);
                    SpawnPuffs(ViewPosition(simEvent.Monster), 4, 1.1f);
                    Particles.Dust(ViewPosition(simEvent.Monster), 12, 1.7f);
                    Audio.PlayAt(AudioDirector.Cue.Lift, ViewPosition(simEvent.Monster));
                    break;

                case SimEventKind.ThrowStarted:
                    Audio.PlayAt(AudioDirector.Cue.Throw, Ground(simEvent.A), 1f, 0.9f + (simEvent.Size * 0.1f));
                    break;

                case SimEventKind.ThrowLanded:
                {
                    // It bursts where it landed: on the ground, or up the wall or on the roof of a building in its way
                    // (story 101). The ground wave and the push spread along the ground below.
                    int size = simEvent.Size;
                    Vector3 burst = Ground(simEvent.A) + (Vector3.up * Mathf.Max(0f, simEvent.Value2));
                    SpawnDebris(burst, ImpactDebris[Mathf.Clamp(size, 0, ImpactDebris.Length - 1)], 12f + (size * 3f));
                    SpawnPuffs(burst, 6 + (size * 2), 1.7f + (size * 0.5f));
                    SpawnWave(Ground(simEvent.A), View.Config.SpecOf((BuildingSize)size).BlastRadius);
                    Particles.Impact(burst, size);
                    float blastRadius = View.Config.SpecOf((BuildingSize)size).BlastRadius * 1.7f;
                    if (_traffic != null)
                    {
                        _traffic.Blast(Ground(simEvent.A), blastRadius, 15f + (size * 3f));
                    }

                    PhysicsBlast.Apply(Ground(simEvent.A), blastRadius, 14f + (size * 4f));
                    CameraRig.AddShake(BuildingShake(LandingShake, size, simEvent.A));
                    Audio.PlayAt(size >= (int)BuildingSize.Large ? AudioDirector.Cue.ImpactLarge : AudioDirector.Cue.ImpactSmall, burst);
                    break;
                }

                case SimEventKind.BuildingBroken:
                    SpawnDebris(Ground(simEvent.A) + (Vector3.up * 1.2f), 12, 9f);
                    SpawnPuffs(Ground(simEvent.A), 4, 1.4f);
                    Particles.Smoke(Ground(simEvent.A) + (Vector3.up * 2f), 8, 2.6f);
                    CameraRig.AddShake(BuildingShake(CrumbleShake, simEvent.Size, simEvent.A));
                    Audio.PlayAt(AudioDirector.Cue.Crumble, Ground(simEvent.A));
                    break;

                case SimEventKind.BuildingRegrown:
                    Particles.Sparkle(Ground(simEvent.A), 3.5f);
                    Audio.PlayAt(AudioDirector.Cue.Regrow, Ground(simEvent.A), 0.7f);
                    break;

                case SimEventKind.MonsterHit:
                    View.HitStop(simEvent.Value2 <= 0f
                        ? HitStopKnockout
                        : Mathf.Lerp(HitStopMinimum, HitStopMaximum, Mathf.InverseLerp(0f, HitStopFullDamage, simEvent.Value)));
                    // The harder the blow, the harder the shake (story 095; it was 0.34 for every blow).
                    CameraRig.AddShake(HitFeel.Shake(simEvent.Value, simEvent.Value2 <= 0f, HitShakeLightest, HitShakeHeaviest, HitShakeFullDamage, HitShakeKnockout) * ShakeAt(simEvent.A));
                    Audio.PlayAt(AudioDirector.Cue.Hit, Ground(simEvent.A) + (Vector3.up * 4f));
                    break;

                case SimEventKind.HazardHit:
                    CameraRig.AddShake(0.12f * ShakeAt(simEvent.A));
                    Audio.PlayAt(AudioDirector.Cue.Hit, Ground(simEvent.A) + (Vector3.up * 4f), 0.45f, 1.3f);
                    break;

                case SimEventKind.Slapped:
                    SpawnPuffs(Ground(simEvent.A) + Vector3.up, 3, 0.8f);
                    Audio.PlayAt(AudioDirector.Cue.Slap, Ground(simEvent.A) + (Vector3.up * 4f));
                    break;

                // A slap at nobody (story 097): only the swish of the arm.
                case SimEventKind.SlapMissed:
                    Audio.PlayAt(AudioDirector.Cue.Dash, Ground(simEvent.A) + (Vector3.up * 4f), 0.6f, 1.25f);
                    break;
            }
        }

        void UpdateMatchCues()
        {
            if (!View.InSession || !View.HasSnapshot)
            {
                _lastPhase = MatchPhase.Waiting;
                _lastCountdown = -1;
                Audio.SetMusic(AudioDirector.MusicMood.Menu);
                return;
            }

            Snapshot snapshot = View.Latest;
            MatchPhase phase = snapshot.MatchPhase;
            if (phase == MatchPhase.Countdown && _lastPhase != MatchPhase.Countdown)
            {
                _matchesStarted++;
            }

            if (phase == MatchPhase.Finished)
            {
                // The winner hears the ending theme; the loser hears the battle theme fade down.
                bool lost = snapshot.Winner != MatchRules.Draw && snapshot.Winner != View.LocalSlot;
                Audio.SetMusic(lost ? AudioDirector.MusicMood.Battle : AudioDirector.MusicMood.Result, lost ? _matchesStarted : 0, lost ? 0.4f : 1f);
            }
            else
            {
                Audio.SetMusic(AudioDirector.MusicMood.Battle, _matchesStarted);
            }

            if (phase == MatchPhase.Countdown)
            {
                // The seconds of the count are heard, not those of the map's introduction before it (story 126).
                int number = MapIntro.Left(phase, snapshot.PhaseTimer, View.Config) > 0f ? 0 : Mathf.CeilToInt(snapshot.PhaseTimer);
                if (number != _lastCountdown && number > 0)
                {
                    _lastCountdown = number;
                    Audio.Play(AudioDirector.Cue.Tick);
                }
            }
            else if (phase != _lastPhase)
            {
                _lastCountdown = -1;
                if (phase == MatchPhase.Fighting)
                {
                    Audio.Play(AudioDirector.Cue.Go);
                }
                else if (phase == MatchPhase.Finished)
                {
                    Audio.Play(snapshot.Winner == MatchRules.Draw ? AudioDirector.Cue.Draw
                        : snapshot.Winner == View.LocalSlot ? AudioDirector.Cue.Win
                        : AudioDirector.Cue.Lose);
                }
            }

            _lastPhase = phase;
        }

        float DistanceToListener(Vector2 point)
        {
            return (View.MainCamera.transform.position - Ground(point)).magnitude;
        }

        float ShakeAt(Vector2 point)
        {
            return Mathf.Clamp01(1.2f - (DistanceToListener(point) / 90f));
        }

        /// <summary>
        /// A falling building is the heaviest thing in the game, so it shakes the camera from farther
        /// away than a footstep or a slap does: fully up close, fading out towards Building Shake Far.
        /// </summary>
        float BuildingShake(float[] perSize, int size, Vector2 point)
        {
            return FallingBuildingShake(perSize, size, DistanceToListener(point), BuildingShakeNear, BuildingShakeFar);
        }

        /// <summary>
        /// The shake a falling building adds to the camera: the size's own amount within <paramref name="near"/>,
        /// fading to nothing at <paramref name="far"/>.
        /// </summary>
        public static float FallingBuildingShake(float[] perSize, int size, float distance, float near, float far)
        {
            if (perSize == null || perSize.Length == 0)
            {
                return 0f;
            }

            float amount = perSize[Mathf.Clamp(size, 0, perSize.Length - 1)];
            return amount * (1f - Mathf.InverseLerp(near, far, distance));
        }

        Vector3 ViewPosition(int slot)
        {
            return View.Monsters[slot].transform.position;
        }

        static Vector3 Ground(Vector2 point)
        {
            return new Vector3(point.x, 0.3f, point.y);
        }

        void SpawnDebris(Vector3 origin, int count, float speed)
        {
            for (int i = 0; i < count; i++)
            {
                ref Piece piece = ref _debris[_nextDebris];
                _nextDebris = (_nextDebris + 1) % _debris.Length;

                Vector2 flat = Random.insideUnitCircle * speed;
                piece.Velocity = new Vector3(flat.x, Random.Range(speed * 0.7f, speed * 1.5f), flat.y);
                piece.Spin = Random.insideUnitSphere * 900f;
                piece.Life = Random.Range(0.9f, 1.6f);
                piece.Size = Random.Range(0.28f, 0.75f);
                piece.Transform.gameObject.SetActive(true);
                piece.Transform.SetPositionAndRotation(origin + (Vector3)(Random.insideUnitSphere * 1.2f), Random.rotation);
                piece.Transform.localScale = Vector3.one * piece.Size;

                _block.SetColor(TintId, DebrisColors[Random.Range(0, DebrisColors.Length)]);
                piece.Transform.GetComponent<MeshRenderer>().SetPropertyBlock(_block);
            }
        }

        void SpawnPuffs(Vector3 origin, int count, float size)
        {
            for (int i = 0; i < count; i++)
            {
                ref Puff puff = ref _puffs[_nextPuff];
                _nextPuff = (_nextPuff + 1) % _puffs.Length;

                Vector2 flat = Random.insideUnitCircle * 5.5f;
                puff.Velocity = new Vector3(flat.x, Random.Range(1f, 3.2f), flat.y);
                puff.Age = 0f;
                puff.Duration = Random.Range(0.4f, 0.75f);
                puff.Size = size * Random.Range(0.7f, 1.3f);
                puff.Transform.gameObject.SetActive(true);
                puff.Transform.position = origin + new Vector3(Random.Range(-0.8f, 0.8f), 0.2f, Random.Range(-0.8f, 0.8f));
                puff.Transform.localScale = Vector3.zero;
            }
        }

        void SpawnWave(Vector3 origin, float radius)
        {
            ref Wave wave = ref _waves[_nextWave];
            _nextWave = (_nextWave + 1) % _waves.Length;
            wave.Age = 0f;
            wave.Radius = radius;
            wave.Renderer.gameObject.SetActive(true);
            wave.Renderer.transform.position = new Vector3(origin.x, 0.08f, origin.z);
        }

        void StepDebris(float deltaTime)
        {
            int active = 0;
            for (int i = 0; i < _debris.Length; i++)
            {
                ref Piece piece = ref _debris[i];
                if (piece.Life <= 0f)
                {
                    continue;
                }

                active++;
                piece.Life -= deltaTime;
                if (piece.Life <= 0f)
                {
                    piece.Transform.gameObject.SetActive(false);
                    continue;
                }

                piece.Velocity.y -= Gravity * deltaTime;
                Vector3 position = piece.Transform.position + (piece.Velocity * deltaTime);
                if (position.y < GroundHeight)
                {
                    position.y = GroundHeight;
                    piece.Velocity.y *= -0.42f;
                    piece.Velocity.x *= 0.68f;
                    piece.Velocity.z *= 0.68f;
                    piece.Spin *= 0.6f;
                }

                piece.Transform.position = position;
                piece.Transform.Rotate(piece.Spin * deltaTime, Space.Self);
                piece.Transform.localScale = Vector3.one * (piece.Size * Mathf.Clamp01(piece.Life / 0.3f));
            }

            ActiveDebris = active;
        }

        void StepPuffs(float deltaTime)
        {
            for (int i = 0; i < _puffs.Length; i++)
            {
                ref Puff puff = ref _puffs[i];
                if (!puff.Transform.gameObject.activeSelf)
                {
                    continue;
                }

                puff.Age += deltaTime;
                if (puff.Age >= puff.Duration)
                {
                    puff.Transform.gameObject.SetActive(false);
                    continue;
                }

                puff.Transform.position += puff.Velocity * deltaTime;
                float t = puff.Age / puff.Duration;
                puff.Transform.localScale = Vector3.one * (puff.Size * Mathf.Sin(Mathf.Pow(t, 0.6f) * Mathf.PI));
            }
        }

        void StepWaves(float deltaTime)
        {
            const float Duration = 0.38f;
            for (int i = 0; i < _waves.Length; i++)
            {
                ref Wave wave = ref _waves[i];
                if (!wave.Renderer.gameObject.activeSelf)
                {
                    continue;
                }

                wave.Age += deltaTime;
                if (wave.Age >= Duration)
                {
                    wave.Renderer.gameObject.SetActive(false);
                    continue;
                }

                float t = wave.Age / Duration;
                float radius = wave.Radius * Mathf.Sqrt(t);
                wave.Renderer.transform.localScale = new Vector3(radius, 1f, radius);
                _block.SetColor(ColorId, new Color(1f, 1f, 1f, 1f - t));
                wave.Renderer.SetPropertyBlock(_block);
            }
        }
    }
}
