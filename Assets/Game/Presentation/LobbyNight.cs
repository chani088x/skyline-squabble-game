using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The lobby at night (story 060; the user, 2026-11-30: "저녁일 때 상점, 배틀패스 이런 건물에 간판에 불
    /// 들어오게, 가로등도 켜지게", "간판 자체도 빛나게, 거리도 빛나게"). Baked onto the lobby's root by
    /// <c>LobbyBaker</c>, with what it needs: where the street lamps' heads are, and the bulbs round the
    /// shops' signs in groups that take turns. The rest of the night is in the baked look and needs nothing
    /// here: the signs' ink and boards, the lamp heads and the shops' windows glow in the toon shader, and the
    /// pools of light on the street in their own shader, all as strongly as the night is
    /// (<c>_CityGlow</c>, which <see cref="EnvironmentDirector"/> sets). The lamps' real lights are the
    /// environment's, handed to these lamps while the home screen shows the lobby (<see cref="LampPositions"/>).
    /// </summary>
    public sealed class LobbyNight : MonoBehaviour
    {
        static readonly int CityGlowId = Shader.PropertyToID("_CityGlow");
        static readonly int GlowId = Shader.PropertyToID("_Glow");

        /// <summary>Where the street lamps' heads are, in the lobby root's space.</summary>
        public Vector3[] LampHeads = new Vector3[0];

        /// <summary>The bulbs round the shops' signs, one renderer to a group; one group at a time is the bright one.</summary>
        public Renderer[] BulbGroups = new Renderer[0];

        /// <summary>The colour a lit bulb adds at full night, at the brightness of the bright group.</summary>
        [ColorUsage(false, true)]
        public Color BulbColour = new Color(1f, 0.82f, 0.45f);

        /// <summary>How bright the groups that are not the bright one are, against the bright one.</summary>
        [Range(0f, 1f)]
        public float BulbRest = 0.3f;

        /// <summary>How long each group is the bright one, in seconds.</summary>
        public float ChaseStepSeconds = 0.35f;

        readonly List<Vector3> _lamps = new List<Vector3>();
        Material[] _bulbs = new Material[0];
        float[] _levels = new float[0];

        /// <summary>The street lamps' heads in the world, for the environment to give real lights to.</summary>
        public IReadOnlyList<Vector3> LampPositions => _lamps;

        /// <summary>How strongly the night was on when the bulbs were last lit, 0 to 1. For tests.</summary>
        public float Night { get; private set; }

        /// <summary>How brightly a group of bulbs is lit now, 0 to 1 (before the night is taken into account). For tests.</summary>
        public float BulbLevel(int group)
        {
            return group >= 0 && group < _levels.Length ? _levels[group] : 0f;
        }

        void Awake()
        {
            _lamps.Clear();
            foreach (Vector3 head in LampHeads)
            {
                _lamps.Add(transform.TransformPoint(head));
            }

            // Each group's own material, so its glow can be set alone.
            _bulbs = new Material[BulbGroups.Length];
            _levels = new float[BulbGroups.Length];
            for (int i = 0; i < BulbGroups.Length; i++)
            {
                _bulbs[i] = BulbGroups[i] != null ? BulbGroups[i].material : null;
            }
        }

        void Update()
        {
            Night = Shader.GetGlobalFloat(CityGlowId);
            float steps = Time.unscaledTime / Mathf.Max(0.05f, ChaseStepSeconds);
            for (int i = 0; i < _bulbs.Length; i++)
            {
                _levels[i] = ChaseLevel(i, _bulbs.Length, steps, SkylineSquabble.UI.SignMotion.Reduced, BulbRest);
                if (_bulbs[i] != null)
                {
                    _bulbs[i].SetColor(GlowId, BulbColour * (Night * _levels[i]));
                }
            }
        }

        void OnDestroy()
        {
            foreach (Material bulb in _bulbs)
            {
                if (bulb != null)
                {
                    Destroy(bulb);
                }
            }
        }

        /// <summary>
        /// How brightly <paramref name="group"/> of <paramref name="groups"/> is lit when the chase has run
        /// <paramref name="steps"/> steps: the bright one (1) moves on a group each step, the rest stay at
        /// <paramref name="rest"/>. With <paramref name="steady"/> (reduce motion) every group is fully lit.
        /// </summary>
        public static float ChaseLevel(int group, int groups, float steps, bool steady, float rest)
        {
            if (steady || groups <= 1)
            {
                return 1f;
            }

            int bright = (int)Mathf.Repeat(Mathf.Floor(steps), groups);
            return group == bright ? 1f : rest;
        }

        /// <summary>
        /// Where bulbs stand round a board <paramref name="width"/> by <paramref name="height"/> (from its
        /// middle, across and up): one at each corner and the rest spread evenly along each side, no further
        /// apart than <paramref name="spacing"/>. Clockwise from the bottom left corner.
        /// </summary>
        public static List<Vector2> BulbPlaces(float width, float height, float spacing)
        {
            var places = new List<Vector2>();
            if (width <= 0f || height <= 0f || spacing <= 0f)
            {
                return places;
            }

            var corners = new[]
            {
                new Vector2(-width * 0.5f, -height * 0.5f),
                new Vector2(-width * 0.5f, height * 0.5f),
                new Vector2(width * 0.5f, height * 0.5f),
                new Vector2(width * 0.5f, -height * 0.5f)
            };
            for (int side = 0; side < 4; side++)
            {
                Vector2 from = corners[side];
                Vector2 to = corners[(side + 1) % 4];
                int gaps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / spacing));
                for (int k = 0; k < gaps; k++)
                {
                    places.Add(Vector2.Lerp(from, to, k / (float)gaps));
                }
            }

            return places;
        }

        /// <summary>
        /// The middles of the clumps <paramref name="points"/> fall into: a point joins the first clump whose
        /// middle so far is within <paramref name="reach"/> of it. Used on the vertices of the street's lamp
        /// heads to find where each head is.
        /// </summary>
        public static List<Vector3> Clumps(IReadOnlyList<Vector3> points, float reach)
        {
            var sums = new List<Vector3>();
            var counts = new List<int>();
            float reachSquared = reach * reach;
            foreach (Vector3 point in points)
            {
                int joined = -1;
                for (int i = 0; i < sums.Count && joined < 0; i++)
                {
                    if (((sums[i] / counts[i]) - point).sqrMagnitude <= reachSquared)
                    {
                        joined = i;
                    }
                }

                if (joined < 0)
                {
                    sums.Add(point);
                    counts.Add(1);
                }
                else
                {
                    sums[joined] += point;
                    counts[joined]++;
                }
            }

            var middles = new List<Vector3>(sums.Count);
            for (int i = 0; i < sums.Count; i++)
            {
                middles.Add(sums[i] / counts[i]);
            }

            return middles;
        }
    }
}
