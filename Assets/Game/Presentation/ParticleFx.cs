using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>Every Particle System in the game: dust, embers, sparkles and fountains. No rain: the sky stays clear (story 115).</summary>
    public sealed class ParticleFx : MonoBehaviour
    {
        public const int ParticleLayer = 1;

        // Story 107 (graphics polish step 3): dust, smoke, a landing's sparks and splashes are outlined cartoon pieces,
        // like a bubble's burst (091) and a wreck's smoke (099): cream puffs of dust, grey puffs of smoke, toy chips,
        // flat drops of water and white spray.
        static readonly Color DustColor = new Color(0.97f, 0.93f, 0.85f, 1f);
        static readonly Color SmokeColor = new Color(0.78f, 0.76f, 0.83f, 1f);
        static readonly Color[] ChipColors =
        {
            new Color(1f, 0.72f, 0.3f, 1f), new Color(0.97f, 0.93f, 0.85f, 1f), new Color(0.93f, 0.47f, 0.4f, 1f), new Color(0.98f, 0.84f, 0.36f, 1f)
        };
        static readonly Color WaterDropColor = new Color(0.56f, 0.86f, 1f, 1f);
        static readonly Color SprayColor = new Color(0.9f, 0.97f, 1f, 1f);
        static readonly Color SparkleColor = new Color(0.65f, 1f, 0.82f, 1f);
        static readonly Color WaterColor = new Color(0.7f, 0.9f, 1f, 0.8f);
        static readonly Color BubbleDropColor = new Color(0.72f, 0.93f, 1f, 1f);

        /// <summary>A wreck's cartoon smoke and flames (story 099).</summary>
        static readonly Color WreckSmokeColor = new Color(0.5f, 0.47f, 0.52f, 1f);
        static readonly Color PoofColor = new Color(0.86f, 0.84f, 0.88f, 1f);
        static readonly Color ShellSmokeColor = new Color(0.95f, 0.93f, 0.9f, 1f);
        static readonly Color FlameColor = new Color(1f, 0.55f, 0.16f, 1f);
        static readonly Color FlameTipColor = new Color(1f, 0.86f, 0.3f, 1f);

        /// <summary>How many smoke puffs and flames rise from a wreck a second, before the quality setting scales them.</summary>
        const float WreckSmokePerSecond = 6f;
        const float WreckFlamesPerSecond = 12f;

        /// <summary>How much sooner than the smoke the flames sort, so they show through it.</summary>
        const float FlamesInFront = -20f;

        /// <summary>How many cartoon smoke puffs a flying shell leaves a second (story 104), before the quality setting scales them.</summary>
        const float ShellTrailPerSecond = 22f;

        /// <summary>Puffs in the ring of smoke a wreck goes in.</summary>
        const int PoofPuffs = 12;

        /// <summary>
        /// How many cartoon puffs stand for the soft dust or smoke the callers count in: a puff is bigger and whole, so
        /// fewer make the same cloud (story 107).
        /// </summary>
        const float PuffsPerSoftParticle = 0.6f;

        /// <summary>Drops and speed lines in one bubble's burst (story 091), before the quality setting scales them.</summary>
        const int BubbleDrops = 10;
        const int BubbleLines = 8;

        /// <summary>How fast a speed line shoots out (metres a second) and how long it lasts.</summary>
        const float BubbleLineSpeed = 16f;
        const float BubbleLineSeconds = 0.12f;

        /// <summary>
        /// How far out a cartoon piece is white before its outline, as a part of its radius: the small pieces' outline is
        /// thick to read; a cloud's is thinner, so a big cloud does not go dark (story 107).
        /// </summary>
        const float CartoonFill = 0.68f;
        const float CloudFill = 0.84f;

        /// <summary>How much the cartoon pieces light themselves (the particle shader's _Glow), so they read at night.</summary>
        const float CartoonGlow = 0.3f;

        /// <summary>How much a cartoon piece stretches along its flight (metres per metre a second).</summary>
        const float CartoonStretch = 0.05f;

        /// <summary>The toon models' outline colour, round the cartoon pieces.</summary>
        static readonly Color32 CartoonOutline = new Color32(51, 38, 69, 255);

        /// <summary>A material that uses the particle shader; assigned by the project builder.</summary>
        public Material ParticleMaterial;

        readonly List<ParticleSystem> _fountains = new List<ParticleSystem>();
        ParticleSystem _sparkles;
        ParticleSystem _bits;
        ParticleSystem _puffs;
        ParticleSystem _clouds;
        ParticleSystem _flames;
        Material _soft;
        Material _glowing;
        Material _cartoon;
        Material _cloud;
        float _density = 1f;

        /// <summary>How many particles are alive in the burst effects, for diagnostics.</summary>
        public int AliveBurstParticles => _sparkles.particleCount + _bits.particleCount + _puffs.particleCount + _clouds.particleCount + _flames.particleCount;

        /// <summary>How many fountains spray water.</summary>
        public int FountainCount => _fountains.Count;

        /// <summary>Scales how many particles each effect uses; set from the graphics quality.</summary>
        public float Density
        {
            get => _density;
            set
            {
                _density = Mathf.Clamp(value, 0.2f, 1f);
            }
        }

        void Awake()
        {
            Texture2D dot = CreateSoftDot();
            _soft = new Material(ParticleMaterial) { mainTexture = dot };
            _glowing = new Material(ParticleMaterial) { mainTexture = dot };
            _glowing.SetFloat("_Glow", 1f);

            _sparkles = CreateBurstSystem("Sparkles", _glowing, 300, -0.25f, 0.3f, 0.6f);
            _cartoon = new Material(ParticleMaterial) { mainTexture = CreateOutlinedDot(CartoonFill) };
            _cartoon.SetFloat("_Glow", CartoonGlow);
            _cloud = new Material(ParticleMaterial) { mainTexture = CreateOutlinedDot(CloudFill) };
            _cloud.SetFloat("_Glow", CartoonGlow);
            _bits = CreateCartoonSystem();
            _puffs = CreatePuffSystem("WreckPuffs", 0f, _cartoon);
            _clouds = CreatePuffSystem("Clouds", 0f, _cloud);

            // The flames draw in front of the smoke they rise through.
            _flames = CreatePuffSystem("WreckFlames", FlamesInFront, _cartoon);
        }

        /// <summary>
        /// A thrown building hitting the ground, as a cartoon (story 107): a ring of cream dust puffs bursting out low,
        /// toy chips flying up and falling, and grey smoke rising.
        /// </summary>
        public void Impact(Vector3 position, int size)
        {
            int ring = Scaled(8 + (size * 4));
            for (int i = 0; i < ring; i++)
            {
                float angle = (i + Random.Range(-0.3f, 0.3f)) * (2f * Mathf.PI / ring);
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 velocity = (outward * Random.Range(8f, 12f + (size * 2f))) + (Vector3.up * Random.Range(0.5f, 2.5f));
                Emit(_clouds, position + (outward * 1.5f) + (Vector3.up * 0.6f), velocity, Random.Range(2.2f, 3.2f) + (size * 0.6f), Random.Range(0.55f, 0.9f), DustColor);
            }

            int chips = Scaled(8 + (size * 5));
            for (int i = 0; i < chips; i++)
            {
                Vector3 velocity = Random.insideUnitSphere * (9f + (size * 3f));
                velocity.y = Mathf.Abs(velocity.y) + 6f;
                Emit(_bits, position + Vector3.up, velocity, Random.Range(0.35f, 0.7f), Random.Range(0.6f, 1f), ChipColors[Random.Range(0, ChipColors.Length)]);
            }

            Smoke(position, 6 + (size * 3), 2.4f + (size * 0.8f));
        }

        /// <summary>A low puff of dust, for dashes, lifts and slaps: outlined cream cartoon puffs (story 107).</summary>
        public void Dust(Vector3 position, int count, float size)
        {
            int scaled = Scaled(Mathf.CeilToInt(count * PuffsPerSoftParticle));
            for (int i = 0; i < scaled; i++)
            {
                Vector2 flat = Random.insideUnitCircle * 5f;
                Emit(_clouds, position + new Vector3(flat.x * 0.2f, 0.4f, flat.y * 0.2f), new Vector3(flat.x, Random.Range(0.6f, 2.4f), flat.y), size * Random.Range(1f, 1.6f), Random.Range(0.4f, 0.7f), DustColor);
            }
        }

        /// <summary>Smoke that rises where a building broke: outlined grey cartoon puffs (story 107).</summary>
        public void Smoke(Vector3 position, int count, float size)
        {
            int scaled = Scaled(Mathf.CeilToInt(count * PuffsPerSoftParticle));
            for (int i = 0; i < scaled; i++)
            {
                Vector3 offset = Random.insideUnitSphere * 2.4f;
                offset.y = Mathf.Abs(offset.y);
                Emit(_clouds, position + offset, new Vector3(Random.Range(-1f, 1f), Random.Range(2f, 4.5f), Random.Range(-1f, 1f)), size * Random.Range(0.8f, 1.3f), Random.Range(1f, 1.6f), SmokeColor);
            }
        }

        /// <summary>
        /// Water bursting up and falling where a water shot lands (story 076), as a cartoon (story 107): flat outlined
        /// drops, stretched along their flight, over a low ring of white spray puffs.
        /// </summary>
        public void Splash(Vector3 position, float size)
        {
#if AUTOTEST
            SplashesForTesting++;
            HighestSplashForTesting = Mathf.Max(HighestSplashForTesting, position.y);
#endif
            int scaled = Scaled(Mathf.RoundToInt(12 * size));
            for (int i = 0; i < scaled; i++)
            {
                Vector2 flat = Random.insideUnitCircle * 4f * size;
                Emit(_bits, position + new Vector3(flat.x * 0.15f, 0.5f, flat.y * 0.15f), new Vector3(flat.x, Random.Range(5f, 10f) * size, flat.y), Random.Range(0.35f, 0.6f) * size, Random.Range(0.5f, 0.8f), WaterDropColor);
            }

            int spray = Scaled(Mathf.RoundToInt(6 * size));
            for (int i = 0; i < spray; i++)
            {
                Vector2 flat = Random.insideUnitCircle.normalized * Random.Range(3f, 6f) * size;
                Emit(_clouds, position + new Vector3(0f, 0.4f, 0f), new Vector3(flat.x, Random.Range(0.5f, 2f), flat.y), Random.Range(0.8f, 1.3f) * size, Random.Range(0.3f, 0.5f), SprayColor);
            }
        }

        /// <summary>
        /// A soap bubble bursting, as a cartoon (story 091): flat drops with an outline fly out from its surface and
        /// fall, and short speed lines shoot out all round it as the camera sees it (<paramref name="right"/> and
        /// <paramref name="up"/> are the camera's). <paramref name="radius"/> is the bubble's radius in metres.
        /// </summary>
        public void BubblePop(Vector3 center, float radius, Vector3 right, Vector3 up)
        {
            int drops = Scaled(BubbleDrops);
            for (int i = 0; i < drops; i++)
            {
                Vector3 outward = Random.onUnitSphere;
                Emit(_bits, center + (outward * radius * 0.9f), (outward * Random.Range(5f, 8f)) + (Vector3.up * 2f), radius * Random.Range(0.1f, 0.16f), Random.Range(0.35f, 0.55f), BubbleDropColor);
            }

            int lines = Scaled(BubbleLines);
            for (int i = 0; i < lines; i++)
            {
                float angle = (i + Random.Range(-0.2f, 0.2f)) * (2f * Mathf.PI / lines);
                Vector3 along = (right * Mathf.Cos(angle)) + (up * Mathf.Sin(angle));
                Emit(_bits, center + (along * radius * 1.05f), along * BubbleLineSpeed, radius * 0.07f, BubbleLineSeconds, Color.white);
            }
        }

        /// <summary>
        /// One frame of a broken tank burning (story 099): outlined cartoon smoke puffs and flames rise from it, on
        /// average as many a second as the rates say.
        /// </summary>
        public void Burn(Vector3 position, float deltaTime)
        {
            int smoke = Chance(WreckSmokePerSecond * deltaTime * _density);
            for (int i = 0; i < smoke; i++)
            {
                Vector2 flat = Random.insideUnitCircle * 1.2f;
                Emit(_puffs, position + new Vector3(flat.x, 0.6f, flat.y), new Vector3(flat.x * 0.4f, Random.Range(2.2f, 3.4f), flat.y * 0.4f), Random.Range(2f, 3f), Random.Range(1.8f, 2.6f), WreckSmokeColor);
            }

            int flames = Chance(WreckFlamesPerSecond * deltaTime * _density);
            for (int i = 0; i < flames; i++)
            {
                Vector2 flat = Random.insideUnitCircle * 1.3f;
                Emit(_flames, position + new Vector3(flat.x, 0.9f, flat.y), new Vector3(flat.x * 0.3f, Random.Range(3f, 4.5f), flat.y * 0.3f), Random.Range(1.3f, 2.1f), Random.Range(0.4f, 0.7f), Random.value < 0.5f ? FlameColor : FlameTipColor);
            }
        }

        /// <summary>
        /// One frame of a flying shell's short trail (story 104): small outlined cartoon smoke puffs left where its back
        /// is, drifting up and gone in under half a second.
        /// </summary>
        public void ShellTrail(Vector3 position, float deltaTime)
        {
            int puffs = Chance(ShellTrailPerSecond * deltaTime * _density);
            ShellTrailPuffs += puffs;
            for (int i = 0; i < puffs; i++)
            {
                Vector3 jitter = Random.insideUnitSphere * 0.15f;
                Emit(_puffs, position + jitter, (Vector3.up * 0.6f) + jitter, Random.Range(0.55f, 0.85f), Random.Range(0.3f, 0.45f), ShellSmokeColor);
            }
        }

        /// <summary>How many smoke puffs flying shells have left so far. For tests (story 104).</summary>
        public int ShellTrailPuffs { get; private set; }

        /// <summary>A ring of cartoon smoke puffs bursting out and up, for a wreck that goes (story 099).</summary>
        public void Poof(Vector3 position, float size)
        {
            int puffs = Scaled(PoofPuffs);
            for (int i = 0; i < puffs; i++)
            {
                float angle = (i + Random.Range(-0.3f, 0.3f)) * (2f * Mathf.PI / puffs);
                var outward = new Vector3(Mathf.Cos(angle), Random.Range(0.1f, 0.6f), Mathf.Sin(angle));
                Emit(_puffs, position + (outward * size), outward * Random.Range(4f, 6f) * size, size * Random.Range(1.6f, 2.4f), Random.Range(0.6f, 0.9f), PoofColor);
            }

            Emit(_puffs, position, Vector3.up * 2f, size * 3.2f, 0.7f, PoofColor);
        }

        /// <summary>A whole count for an average: its whole part, and one more as often as the rest says.</summary>
        static int Chance(float average)
        {
            int whole = Mathf.FloorToInt(average);
            return whole + (Random.value < average - whole ? 1 : 0);
        }

        /// <summary>Rising sparkles where a building grows back.</summary>
        public void Sparkle(Vector3 position, float radius)
        {
            int scaled = Scaled(18);
            for (int i = 0; i < scaled; i++)
            {
                Vector2 flat = Random.insideUnitCircle * radius;
                Emit(_sparkles, position + new Vector3(flat.x, Random.Range(0.2f, 3f), flat.y), new Vector3(0f, Random.Range(3f, 7f), 0f), Random.Range(0.3f, 0.7f), Random.Range(0.6f, 1.2f), SparkleColor);
            }
        }

        /// <summary>Takes every fountain away: the map they sprayed on has gone (story 118).</summary>
        public void ClearFountains()
        {
            foreach (ParticleSystem spray in _fountains)
            {
                if (spray != null)
                {
                    Destroy(spray.gameObject);
                }
            }

            _fountains.Clear();
        }

        /// <summary>Adds a fountain that sprays until <see cref="ClearFountains"/>.</summary>
        public void AddFountain(Vector3 position)
        {
            ParticleSystem spray = CreateSystem("Fountain", _soft, 220);
            spray.transform.position = position;
            ParticleSystem.MainModule main = spray.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 8.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startColor = WaterColor;
            main.gravityModifier = 1.6f;
            ParticleSystem.EmissionModule emission = spray.emission;
            emission.enabled = true;
            emission.rateOverTime = 70f;
            ParticleSystem.ShapeModule shape = spray.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = 0.3f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            spray.Play();
            _fountains.Add(spray);
        }

#if AUTOTEST
        /// <summary>Test builds only (story 123): how many splashes there have been and how high the highest began, since the last reset.</summary>
        public int SplashesForTesting { get; private set; }
        public float HighestSplashForTesting { get; private set; } = float.NegativeInfinity;

        public void ResetSplashesForTesting()
        {
            SplashesForTesting = 0;
            HighestSplashForTesting = float.NegativeInfinity;
        }
#endif

        int Scaled(int count)
        {
            return Mathf.Max(1, Mathf.RoundToInt(count * _density));
        }

        static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color
            };
            system.Emit(emit, 1);
        }

        ParticleSystem CreateSystem(string systemName, Material material, int capacity)
        {
            var host = new GameObject(systemName) { layer = ParticleLayer };
            host.transform.SetParent(transform, false);
            ParticleSystem system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            main.scalingMode = ParticleSystemScalingMode.Local;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = fade;

            ParticleSystem.ExternalForcesModule forces = system.externalForces;
            forces.enabled = true;
            forces.multiplier = 1f;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }

        ParticleSystem CreateBurstSystem(string systemName, Material material, int capacity, float gravity, float growth, float drag)
        {
            ParticleSystem system = CreateSystem(systemName, material, capacity);
            ParticleSystem.MainModule main = system.main;
            main.gravityModifier = gravity;

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.45f, 1f, 0.45f + growth));

            ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = drag * 0.12f;
            limit.limit = 4f;

            system.Play();
            return system;
        }

        /// <summary>
        /// The cartoon pieces of a bubble's burst (story 091): sharp, outlined, whole until they shrink away at the end,
        /// stretched along their flight so a drop is a drop and a fast one a speed line.
        /// </summary>
        ParticleSystem CreateCartoonSystem()
        {
            ParticleSystem system = CreateSystem("BubbleBits", _cartoon, 200);
            ParticleSystem.MainModule main = system.main;
            main.gravityModifier = 0.9f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = false;

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 1f), new Keyframe(1f, 0f)));

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = CartoonStretch;
            renderer.lengthScale = 1f;
            system.Play();
            return system;
        }

        /// <summary>
        /// The cartoon smoke and flames of a wreck (story 099): outlined round puffs, facing the camera, that swell as
        /// they rise and shrink away at the end, slowed by the air.
        /// </summary>
        ParticleSystem CreatePuffSystem(string systemName, float sortingFudge, Material material)
        {
            ParticleSystem system = CreateSystem(systemName, material, 400);
            system.GetComponent<ParticleSystemRenderer>().sortingFudge = sortingFudge;
            ParticleSystem.MainModule main = system.main;
            main.gravityModifier = 0f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = false;

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.25f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));

            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.2f;
            drag.multiplyDragByParticleSize = false;

            system.Play();
            return system;
        }

        /// <summary>
        /// A white disc with a sharp navy outline, for the cartoon pieces: white out to <paramref name="fillTo"/> of the
        /// radius, outline beyond it.
        /// </summary>
        static Texture2D CreateOutlinedDot(float fillTo)
        {
            const int Size = 64;
            const float OutlineTo = 0.94f;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            var pixels = new Color32[Size * Size];
            float half = Size * 0.5f;
            float texel = 1f / half;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float reach = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float white = Mathf.Clamp01((fillTo - reach) / texel + 0.5f);
                    float alpha = Mathf.Clamp01((OutlineTo - reach) / texel + 0.5f);
                    Color32 colour = Color32.Lerp(CartoonOutline, new Color32(255, 255, 255, 255), white);
                    colour.a = (byte)(alpha * 255f);
                    pixels[(y * Size) + x] = colour;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static Texture2D CreateSoftDot()
        {
            const int Size = 64;
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            var pixels = new Color32[Size * Size];
            float half = Size * 0.5f;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt((dx * dx) + (dy * dy)));
                    pixels[(y * Size) + x] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0f, 1f, alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
