using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The sky, the sun, the fog and the street lamps' lights. Since story 115 (the user, 2026-12-06: "항상 낮으로")
    /// every match is drawn on a clear morning that never changes: the hour is held at <see cref="SkyClock.MatchHour"/>,
    /// with no weather, no cloud shadows and no changing wind, and the sky is set once and left. Outside a match, on
    /// the lobby and the title's city, the hours still run on, so the lobby keeps its evening and its night with its
    /// signs and street lamps lit (story 060). Purely visual: nothing of it is sent over the network.
    /// </summary>
    public sealed class EnvironmentDirector : MonoBehaviour
    {
        /// <summary>
        /// The one light is the sun by day and the moon by night, and turns from one horizon to the other at six
        /// and at eighteen: within this many hours of those it fades out and back in, so the turn is never seen.
        /// </summary>
        const float TurnFadeHours = 0.4f;
        const float LampRefreshSeconds = 0.25f;
        const float LampRange = 17f;
        const float LampIntensity = 16f;
        const int MaximumLampLights = 12;

        /// <summary>The fog of a clear day: from here out the city fades into the sky's colour, gone at the end.</summary>
        const float FogStart = 170f;
        const float FogEnd = 1250f;

        /// <summary>The one wind, set once: its heading in degrees and its speed in metres per second.</summary>
        const float WindHeading = 40f;
        const float WindSpeed = 2.5f;

        static readonly int SceneShadeId = Shader.PropertyToID("_SceneShade");
        static readonly int CityGlowId = Shader.PropertyToID("_CityGlow");
        static readonly int SkyShadeId = Shader.PropertyToID("_SkyShade");
        static readonly int SkyAddId = Shader.PropertyToID("_SkyAdd");
        static readonly int SkyBounceId = Shader.PropertyToID("_SkyBounce");
        static readonly int GroundBounceId = Shader.PropertyToID("_GroundBounce");

        // The light the toon shader's shadow side gets back in full daylight (graphics polish, 2026-12-04): cool
        // from the sky on what faces up, warm from the sunlit ground on what faces down. Less as the day goes; none
        // at night.
        static readonly Vector3 SkyBounce = new Vector3(0.05f, 0.07f, 0.1f);
        static readonly Vector3 GroundBounce = new Vector3(0.14f, 0.09f, 0.03f);

        static readonly Color LampColor = new Color(1f, 0.85f, 0.62f);
        static readonly Color AmbientSky = Hex("C9D8F5");

        struct Key
        {
            public float Hour;
            public Color Sun;
            public float Intensity;
            public Color Fog;
            public Vector3 Shade;
            public Vector3 SkyShade;
            public Vector3 SkyAdd;
            public float Glow;
        }

        static readonly Key[] Keys =
        {
            Night(0f),
            Night(5f),
            new Key { Hour = 6.5f, Sun = Hex("FFC49A"), Intensity = 0.85f, Fog = Hex("F2C9B8"), Shade = new Vector3(0.16f, 0.2f, 0.18f), SkyShade = new Vector3(0.04f, 0.22f, 0.32f), SkyAdd = new Vector3(0.08f, 0.02f, 0f), Glow = 0.45f },
            Day(8.5f),
            Day(16.5f),
            new Key { Hour = 18.5f, Sun = Hex("FFB07A"), Intensity = 0.9f, Fog = Hex("F5BFA6"), Shade = new Vector3(0.14f, 0.2f, 0.2f), SkyShade = new Vector3(0.04f, 0.26f, 0.36f), SkyAdd = new Vector3(0.1f, 0.02f, 0f), Glow = 0.5f },
            Night(20.5f),
            Night(24f)
        };

        public GameView View;
        public CityRuntime City;
        public Light Sun;
        public Camera MainCamera;
        public ParticleFx Particles;
        public AudioDirector Audio;
        public WindZone Wind;

        /// <summary>How fast a lamp light comes up or goes down, in full brightness per second.</summary>
        const float LampFadePerSecond = 2.5f;

        /// <summary>Lamps dim from this share of the lit distance outwards and are dark at its edge.</summary>
        const float LampEdgeStart = 0.68f;

        /// <summary>
        /// How fast a lamp's dimming toward the edge of the lit area may change, in full brightness per
        /// second. With <see cref="LampFadePerSecond"/> a lamp's brightness never changes by more than four
        /// times a second's worth. Without it a light 54 m out dropped a tenth of its brightness in a frame
        /// when the lit distance shrank by 1.5 m at once (2026-11-30, defect D1).
        /// </summary>
        const float LampEdgeFadePerSecond = 1.5f;
        const float LampRadiusSharpness = 4f;
        const float SameLampDistance = 0.05f;

        readonly Light[] _lamps = new Light[MaximumLampLights];
        readonly List<Vector3> _nearest = new List<Vector3>(MaximumLampLights + 1);
        readonly Vector3[] _lampPlace = new Vector3[MaximumLampLights];
        readonly bool[] _lampWanted = new bool[MaximumLampLights];
        readonly float[] _lampLevel = new float[MaximumLampLights];
        readonly float[] _lampEdge = new float[MaximumLampLights];
        readonly SkyClock _clock = new SkyClock(SkyClock.MatchHour);
        float _litRadius;
        float _lampTimer;
        bool _lampsDark;
        Transform _lampRoot;
        Vector3 _wind;

        /// <summary>The street lamp lights, lit or not. For tests.</summary>
        public IReadOnlyList<Light> LampLights => _lamps;

        IReadOnlyList<Vector3> _lampOverride;
        Vector3 _lampOverrideFocus;

        /// <summary>
        /// Gives the real lamp lights to other lamps than the city's, lit round <paramref name="focus"/>: the
        /// lobby's while the home screen shows it (story 060), high above the city, whose own lamps would
        /// otherwise take the lights. Null puts them back on the city's.
        /// </summary>
        public void SetLampOverride(IReadOnlyList<Vector3> lamps, Vector3 focus)
        {
            _lampOverride = lamps != null && lamps.Count > 0 ? lamps : null;
            _lampOverrideFocus = focus;
        }

        /// <summary>How far from the focus the lamps are lit, as the dimming toward its edge now uses it, in metres. For tests.</summary>
        public float LitRadius => _litRadius;

        /// <summary>The lamps the lights go to now: the lobby's while it is shown, the city's otherwise.</summary>
        public IReadOnlyList<Vector3> LampPlaces => _lampOverride ?? (City != null ? City.LampPositions : NoLamps);

        static readonly Vector3[] NoLamps = new Vector3[0];

        int _maximumLamps = MaximumLampLights;

        /// <summary>Time of day, 0 to 24.</summary>
        public float Hour => _clock.Hour;

        /// <summary>True while the hours run on fast to a match's hour. For tests.</summary>
        public bool Lapsing => _clock.Lapsing;

        /// <summary>How many times the sky has been set, so a test can see a match leaves it alone.</summary>
        public int SkyRedraws { get; private set; }

        /// <summary>How strongly night lighting is on, 0 to 1.</summary>
        public float Glow { get; private set; }

        /// <summary>How many street lamp lights are lit right now.</summary>
        public int ActiveLampLights { get; private set; }

        /// <summary>The most street lamps lit at once; set from the graphics quality.</summary>
        public int MaximumLamps
        {
            get => _maximumLamps;
            set => _maximumLamps = Mathf.Clamp(value, 0, MaximumLampLights);
        }

        /// <summary>What the sky looks like at an hour: everything the director sets, in one place.</summary>
        public struct SkyLook
        {
            public Quaternion SunRotation;
            public Color SunColor;
            public float SunIntensity;
            public float ShadowStrength;
            public Color Fog;
            public float FogStart;
            public float FogEnd;
            public Color Ambient;
            public Vector3 SceneShade;
            public Vector3 SkyShade;
            public Vector3 SkyAdd;
            public float Glow;
            public Vector3 SkyBounce;
            public Vector3 GroundBounce;
        }

        void Awake()
        {
            // The lights get a parent of their own that never moves (story 031).
            _lampRoot = new GameObject("LampLights").transform;
            for (int i = 0; i < _lamps.Length; i++)
            {
                var lamp = new GameObject("LampLight").AddComponent<Light>();
                lamp.transform.SetParent(_lampRoot, false);
                lamp.type = LightType.Point;
                lamp.color = LampColor;
                lamp.range = LampRange;
                lamp.shadows = LightShadows.None;
                lamp.enabled = false;
                _lamps[i] = lamp;
            }
        }

        /// <summary>
        /// The map came or went (story 118): its fountains spray and are heard while it is there, and the street
        /// lamps are counted from its lamps again.
        /// </summary>
        void OnMapChanged()
        {
            City = View.City;
            Particles.ClearFountains();
            Audio.ClearWaterEmitters();
            _lampTimer = 0f;
            if (City == null)
            {
                return;
            }

            foreach (Vector3 fountain in City.FountainPositions)
            {
                Particles.AddFountain(fountain + (Vector3.up * 4.4f));
                Audio.AddWaterEmitter(fountain + (Vector3.up * 2f));
            }
        }

        void OnDestroy()
        {
            if (View != null)
            {
                View.MapChanged -= OnMapChanged;
            }
        }

        void Start()
        {
            View.MapChanged += OnMapChanged;
            OnMapChanged();

            // One wind for the trees and the balloons, set once.
            Quaternion heading = Quaternion.Euler(0f, WindHeading, 0f);
            _wind = heading * Vector3.forward * WindSpeed;
            Wind.transform.rotation = heading;
            Wind.windMain = WindSpeed * 0.12f;
            Wind.windTurbulence = 0.3f;
            ApplySky();
        }

        void Update()
        {
            float deltaTime = Time.deltaTime;
            if (_clock.Advance(deltaTime, View.InSession && View.HasSnapshot))
            {
                ApplySky();
            }

            BalloonField balloons = City != null ? City.Balloons : null;
            if (balloons != null && balloons.Wind != _wind)
            {
                balloons.Wind = _wind;
            }

            UpdateLamps(deltaTime, Glow);
        }

        /// <summary>
        /// Sets the hour at once, held still or not, for checks and screenshots. Outside a match only: in one the
        /// match's hour comes back on the next frame.
        /// </summary>
        public void SetForTesting(float hour, bool frozen)
        {
            _clock.Set(hour, frozen);
            _lampTimer = 0f;
            ApplySky();
        }

        /// <summary>Ends the run on to a match's hour at once, so a picture taken just after a match starts shows its sky.</summary>
        public void SettleForTesting()
        {
            _clock.Settle();
            ApplySky();
        }

        void ApplySky()
        {
            SkyLook look = Look(_clock.Hour);
            Glow = look.Glow;
            Shader.SetGlobalVector(SceneShadeId, look.SceneShade);
            Shader.SetGlobalFloat(CityGlowId, look.Glow);
            Shader.SetGlobalVector(SkyShadeId, look.SkyShade);
            Shader.SetGlobalVector(SkyAddId, look.SkyAdd);
            Shader.SetGlobalVector(SkyBounceId, look.SkyBounce);
            Shader.SetGlobalVector(GroundBounceId, look.GroundBounce);
            RenderSettings.fogColor = look.Fog;
            RenderSettings.fogStartDistance = look.FogStart;
            RenderSettings.fogEndDistance = look.FogEnd;
            RenderSettings.ambientLight = look.Ambient;
            MainCamera.backgroundColor = look.Fog;
            Sun.transform.rotation = look.SunRotation;
            Sun.color = look.SunColor;
            Sun.intensity = look.SunIntensity;
            Sun.shadowStrength = look.ShadowStrength;
            SkyRedraws++;
        }

        /// <summary>The sky at <paramref name="hour"/> on a clear day, the only weather there is.</summary>
        public static SkyLook Look(float hour)
        {
            Key now = Sample(hour);
            Vector3 shade = Vector3.Min(now.Shade, Vector3.one * 0.85f);
            float turning = TurnFade(hour);
            float daylight = 1f - now.Glow;
            return new SkyLook
            {
                SunRotation = Quaternion.Euler(SunElevation(hour), -35f, 0f),
                SunColor = now.Sun,
                SunIntensity = now.Intensity * turning,
                ShadowStrength = turning,
                Fog = now.Fog,
                FogStart = FogStart,
                FogEnd = FogEnd,
                Ambient = Multiply(AmbientSky, Vector3.one - shade),
                SceneShade = shade,
                SkyShade = Vector3.Min(now.SkyShade, Vector3.one * 0.95f),
                SkyAdd = now.SkyAdd,
                Glow = now.Glow,
                SkyBounce = SkyBounce * daylight,
                GroundBounce = GroundBounce * daylight
            };
        }

        /// <summary>
        /// Only the nearest street lamps carry a real light, so lights are handed from lamp to lamp as the
        /// player moves. A light stays with its lamp for as long as that lamp is among the nearest, it
        /// fades rather than switches, it is moved to another lamp only while dark, and lamps near the
        /// edge of the lit area are dim, so one coming in or dropping out is not seen to do so. Before
        /// story 031 the lights were dealt out afresh four times a second and jumped at full brightness.
        /// </summary>
        void UpdateLamps(float deltaTime, float glow)
        {
            // By day, once every light is out, there is nothing to do: a match never gets past this (story 115).
            if (glow <= 0f && _lampsDark)
            {
                return;
            }

            Vector3 focus = _lampOverride != null ? _lampOverrideFocus
                : View.InSession ? View.Monsters[View.CameraSlot].transform.position : MainCamera.transform.position + (MainCamera.transform.forward * 60f);
            _lampTimer -= deltaTime;
            if (_lampTimer <= 0f)
            {
                _lampTimer = LampRefreshSeconds;
                ChooseLamps(focus, glow > 0.05f ? _maximumLamps : 0);
            }

            // The lit distance follows the choice smoothly, so the dimming at the edge does not step.
            float radius = BoundaryDistance(focus);
            _litRadius = _litRadius <= 0f ? radius : Mathf.Lerp(_litRadius, radius, 1f - Mathf.Exp(-LampRadiusSharpness * deltaTime));
            bool anyLit = false;
            for (int i = 0; i < _lamps.Length; i++)
            {
                bool wasDark = _lampLevel[i] <= 0f;
                _lampLevel[i] = Mathf.MoveTowards(_lampLevel[i], _lampWanted[i] ? 1f : 0f, LampFadePerSecond * deltaTime);
                bool lit = _lampWanted[i] || _lampLevel[i] > 0f;
                anyLit |= lit;
                _lamps[i].enabled = lit;
                if (lit)
                {
                    // Full brightness out to a share of the lit distance, then an eased fall to nothing at its edge.
                    float distance = Vector3.Distance(_lampPlace[i], focus);
                    float outward = Mathf.InverseLerp(_litRadius * LampEdgeStart, _litRadius, distance);
                    float edge = 1f - (outward * outward * (3f - (2f * outward)));
                    _lampEdge[i] = FollowEdge(_lampEdge[i], edge, wasDark, deltaTime);
                    _lamps[i].transform.position = _lampPlace[i];
                    _lamps[i].intensity = LampIntensity * glow * _lampLevel[i] * _lampEdge[i];
                }
            }

            _lampsDark = !anyLit;
        }

        /// <summary>
        /// The dimming toward the edge a lamp's light shows, from <paramref name="shown"/> toward
        /// <paramref name="target"/> at no more than <see cref="LampEdgeFadePerSecond"/>; a light that is
        /// <paramref name="dark"/> (not come up yet) takes the target at once, since nothing of it is seen.
        /// </summary>
        public static float FollowEdge(float shown, float target, bool dark, float deltaTime)
        {
            return dark ? target : Mathf.MoveTowards(shown, target, LampEdgeFadePerSecond * deltaTime);
        }

        /// <summary>Decides which lamps are lit. A light already on one of them stays there.</summary>
        void ChooseLamps(Vector3 focus, int wanted)
        {
            // One more than is wanted: the extra one marks where the lit area ends.
            FindNearestLamps(focus, wanted > 0 ? wanted + 1 : 0);
            int chosen = Mathf.Min(wanted, _nearest.Count);
            var taken = new bool[chosen];
            for (int i = 0; i < _lamps.Length; i++)
            {
                bool keeps = false;
                for (int pick = 0; pick < chosen && !keeps; pick++)
                {
                    if (!taken[pick] && _lampWanted[i] && (_nearest[pick] - _lampPlace[i]).sqrMagnitude < SameLampDistance * SameLampDistance)
                    {
                        taken[pick] = true;
                        keeps = true;
                    }
                }

                _lampWanted[i] = keeps;
            }

            // Lamps that are new to the choice take lights that have finished fading out.
            int active = 0;
            for (int pick = 0; pick < chosen; pick++)
            {
                if (taken[pick])
                {
                    active++;
                    continue;
                }

                for (int i = 0; i < _lamps.Length; i++)
                {
                    if (!_lampWanted[i] && _lampLevel[i] <= 0f)
                    {
                        _lampPlace[i] = _nearest[pick];
                        _lamps[i].transform.position = _nearest[pick];
                        _lampWanted[i] = true;
                        active++;
                        break;
                    }
                }
            }

            ActiveLampLights = active;
        }

        /// <summary>How far the lit area reaches: to the nearest lamp that is not lit, or a little past the farthest that is.</summary>
        float BoundaryDistance(Vector3 focus)
        {
            int wanted = 0;
            float farthest = 0f;
            for (int i = 0; i < _lamps.Length; i++)
            {
                if (_lampWanted[i])
                {
                    wanted++;
                    farthest = Mathf.Max(farthest, Vector3.Distance(_lampPlace[i], focus));
                }
            }

            if (wanted == 0)
            {
                return Mathf.Max(_litRadius, 1f);
            }

            return _nearest.Count > wanted ? Mathf.Max(farthest, Vector3.Distance(_nearest[_nearest.Count - 1], focus)) : farthest * 1.3f;
        }

        void FindNearestLamps(Vector3 focus, int count)
        {
            _nearest.Clear();
            IReadOnlyList<Vector3> all = LampPlaces;
            float previous = -1f;
            for (int pick = 0; pick < count && pick < all.Count; pick++)
            {
                float best = float.MaxValue;
                int bestIndex = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    float distance = (all[i] - focus).sqrMagnitude;
                    if (distance > previous && distance < best)
                    {
                        best = distance;
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0)
                {
                    break;
                }

                previous = best;
                _nearest.Add(all[bestIndex]);
            }
        }

        /// <summary>
        /// How much of the light shows at <paramref name="hour"/>: none at six and at eighteen, where it turns from
        /// one horizon to the other, all of it from <see cref="TurnFadeHours"/> either side.
        /// </summary>
        public static float TurnFade(float hour)
        {
            float fromTurn = Mathf.Min(HoursApart(hour, 6f), HoursApart(hour, 18f));
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fromTurn / TurnFadeHours));
        }

        static float HoursApart(float a, float b)
        {
            return Mathf.Abs(Mathf.Repeat(a - b + 12f, 24f) - 12f);
        }

        /// <summary>The sun climbs from 6 to 18; at night the same light acts as the moon.</summary>
        static float SunElevation(float hour)
        {
            float arc = hour >= 6f && hour < 18f ? (hour - 6f) / 12f : Mathf.Repeat(hour - 18f, 24f) / 12f;
            float elevation = arc * 180f;
            return Mathf.Clamp(elevation, 16f, 164f);
        }

        static Key Sample(float hour)
        {
            for (int i = 1; i < Keys.Length; i++)
            {
                if (hour <= Keys[i].Hour)
                {
                    Key from = Keys[i - 1];
                    Key to = Keys[i];
                    float t = Mathf.InverseLerp(from.Hour, to.Hour, hour);
                    return new Key
                    {
                        Hour = hour,
                        Sun = Color.Lerp(from.Sun, to.Sun, t),
                        Intensity = Mathf.Lerp(from.Intensity, to.Intensity, t),
                        Fog = Color.Lerp(from.Fog, to.Fog, t),
                        Shade = Vector3.Lerp(from.Shade, to.Shade, t),
                        SkyShade = Vector3.Lerp(from.SkyShade, to.SkyShade, t),
                        SkyAdd = Vector3.Lerp(from.SkyAdd, to.SkyAdd, t),
                        Glow = Mathf.Lerp(from.Glow, to.Glow, t)
                    };
                }
            }

            return Keys[Keys.Length - 1];
        }

        static Key Day(float hour)
        {
            return new Key { Hour = hour, Sun = Hex("FFF4DE"), Intensity = 1.2f, Fog = Hex("D6F0FA"), Shade = Vector3.zero, SkyShade = Vector3.zero, SkyAdd = Vector3.zero, Glow = 0f };
        }

        static Key Night(float hour)
        {
            return new Key { Hour = hour, Sun = Hex("B8C8FF"), Intensity = 0.45f, Fog = Hex("27325A"), Shade = new Vector3(0.5f, 0.46f, 0.3f), SkyShade = new Vector3(0.84f, 0.8f, 0.62f), SkyAdd = new Vector3(0f, 0.005f, 0.03f), Glow = 1f };
        }

        static Color Multiply(Color color, Vector3 factor)
        {
            return new Color(color.r * factor.x, color.g * factor.y, color.b * factor.z, 1f);
        }

        static Color Hex(string rgb)
        {
            ColorUtility.TryParseHtmlString("#" + rgb, out Color color);
            return color;
        }

    }
}
