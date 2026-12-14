using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws the sea that sweeps in like a shrinking zone (story 084, design/feature-plan-2026-12.md S11e) from the
    /// state: a wave as tall as the buildings standing all round the dry circle, its crest curling inwards and
    /// heaving, foam where it meets the dry ground, and the sea rolling behind it; before a stage, a white line on
    /// the ground where the wave will stop. All of it lies in the world. A
    /// monster standing in the sea throws up spray, and the crest sprays near the local monster.
    /// </summary>
    public sealed class SeaView : MonoBehaviour
    {
        const int Segments = 120;
        const float NextLineWidth = 3f;

        // Above the roads and pavements of the city's dressing, so the line is never hidden under them.
        const float NextLineHeight = 0.45f;

        // The sea behind the wave: its level, how far it swells, and how the swell runs round and out.
        const float SeaLevel = 1.4f;
        const float SwellHeight = 0.5f;
        const float SwellLobes = 12f;
        const float SwellPerMetre = 0.08f;
        const float SwellSpeed = 1.2f;

        // The wave's heave: how much its top rises and falls, how many lobes run round it, how fast.
        const float HeaveShare = 0.07f;
        const float HeaveLobes = 7f;
        const float HeaveSpeed = 1.6f;
        const float LipSway = 0.8f;
        const float HeaveAbove = 8f;

        const float SprayInterval = 0.3f;
        const float SnapDistance = 40f;
        const float FollowRate = 10f;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color NextColor = new Color(1f, 1f, 1f, 0.8f);

        /// <summary>
        /// One ring of the sea's mesh: how far out from the dry circle's edge, how high, its colour, and where on the
        /// wave's face (0 at its foot to 1 at its crest; -1 on its back; -2 for the sea's surface and foam, which the
        /// shader does not clear near the camera).
        /// </summary>
        readonly struct Row
        {
            public readonly float Out;
            public readonly float Height;
            public readonly Color Color;
            public readonly float Face;

            public Row(float outward, float height, Color color, float face)
            {
                Out = outward;
                Height = height;
                Color = color;
                Face = face;
            }
        }

        static readonly Color Deep = new Color(0.1f, 0.36f, 0.74f, 0.78f);
        static readonly Color Shallow = new Color(0.14f, 0.47f, 0.86f, 0.85f);
        static readonly Color Body = new Color(0.2f, 0.55f, 0.92f, 0.86f);
        static readonly Color Light = new Color(0.42f, 0.76f, 1f, 0.9f);
        static readonly Color Foam = new Color(0.97f, 0.99f, 1f, 0.95f);
        static readonly Color FoamClear = new Color(0.97f, 0.99f, 1f, 0f);

        /// <summary>The rows in the order they are drawn: the sea, the foam, the wave's back, its face (the face last, so it is over the back from inside).</summary>
        static readonly Row[] SeaRows =
        {
            new Row(26f, SeaLevel, Shallow, -2f), new Row(34f, SeaLevel, Shallow, -2f), new Row(46f, SeaLevel, Body, -2f),
            new Row(64f, SeaLevel, Body, -2f), new Row(90f, SeaLevel, Deep, -2f), new Row(130f, SeaLevel, Deep, -2f),
            new Row(190f, SeaLevel, Deep, -2f), new Row(280f, SeaLevel, Deep, -2f), new Row(420f, SeaLevel, Deep, -2f),
            new Row(650f, SeaLevel, Deep, -2f)
        };

        static readonly Row[] FoamRows =
        {
            new Row(-4f, 0.35f, FoamClear, -2f), new Row(-1.5f, 0.35f, new Color(0.97f, 0.99f, 1f, 0.7f), -2f), new Row(0f, 0.35f, Foam, -2f)
        };

        static readonly Row[] BackRows =
        {
            new Row(0.5f, 24f, Light, -1f), new Row(5f, 21f, Body, -1f), new Row(10f, 13f, Shallow, -1f),
            new Row(18f, 5f, Deep, -1f), new Row(26f, SeaLevel, Shallow, -1f)
        };

        static readonly Row[] FaceRows =
        {
            new Row(-3.2f, 20.5f, Foam, 1f), new Row(-1.8f, 23.2f, Foam, 1f), new Row(0.5f, 24f, Foam, 1f),
            new Row(2.2f, 21.5f, Light, 0.9f), new Row(2.8f, 17f, Light, 0.7f), new Row(2.2f, 11f, Body, 0.45f),
            new Row(1f, 5f, Shallow, 0.2f), new Row(0f, 0f, Shallow, 0f)
        };

        static readonly Row[][] Strips = { SeaRows, FoamRows, BackRows, FaceRows };

        public GameView View;

        /// <summary>The see-through, vertex-coloured material of the sea and its wave (SeaWave.shader).</summary>
        public Material WaveMaterial;

        /// <summary>A plain see-through material, for the line of the next circle.</summary>
        public Material WaterMaterial;
        public ParticleFx Particles;
        public AudioDirector Audio;

        MeshFilter _wave;
        MeshFilter _next;
        Mesh _waveMesh;
        Mesh _nextMesh;
        Vector3[] _waveVertices;
        readonly Vector3[] _ringVertices = new Vector3[(Segments + 1) * 2];
        readonly float[] _cos = new float[Segments + 1];
        readonly float[] _sin = new float[Segments + 1];
        Vector2 _shownCenter;
        float _shownRadius = -1f;
        Vector2 _builtNextCenter;
        float _builtNextRadius = -1f;
        float _sprayTimer;
        bool _subscribed;

        /// <summary>The dry circle as drawn now; below zero while no wave is drawn. For tests.</summary>
        public float ShownRadius => _wave != null && _wave.gameObject.activeSelf ? _shownRadius : -1f;

        /// <summary>True while the line of the next circle is drawn. For tests.</summary>
        public bool NextShown => _next != null && _next.gameObject.activeSelf;

        void Awake()
        {
            for (int k = 0; k <= Segments; k++)
            {
                float angle = k * Mathf.PI * 2f / Segments;
                _cos[k] = Mathf.Cos(angle);
                _sin[k] = Mathf.Sin(angle);
            }

            _wave = CreatePart("SeaWave", WaveMaterial, out _waveMesh);
            BuildWaveTopology();
            _next = CreatePart("SeaNextLine", WaterMaterial, out _nextMesh);
            _nextMesh.vertices = _ringVertices;
            _nextMesh.triangles = BandTriangles();
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, NextColor);
            _next.GetComponent<MeshRenderer>().SetPropertyBlock(block);
        }

        MeshFilter CreatePart(string partName, Material material, out Mesh mesh)
        {
            var part = new GameObject(partName);
            part.transform.SetParent(transform, false);
            MeshFilter filter = part.AddComponent<MeshFilter>();
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            mesh = new Mesh { name = partName };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            part.SetActive(false);
            return filter;
        }

        /// <summary>The sea's rows, each a ring of vertices; the colours and the face's place are fixed, the positions move.</summary>
        void BuildWaveTopology()
        {
            int rows = 0;
            foreach (Row[] strip in Strips)
            {
                rows += strip.Length;
            }

            int columns = Segments + 1;
            _waveVertices = new Vector3[rows * columns];
            var colors = new Color[rows * columns];
            var uvs = new Vector2[rows * columns];
            var triangles = new System.Collections.Generic.List<int>(rows * Segments * 6);
            int row = 0;
            foreach (Row[] strip in Strips)
            {
                for (int r = 0; r < strip.Length; r++, row++)
                {
                    for (int k = 0; k < columns; k++)
                    {
                        int index = (row * columns) + k;
                        colors[index] = strip[r].Color;
                        uvs[index] = new Vector2(k * 0.5f, strip[r].Face);
                    }

                    if (r == 0)
                    {
                        continue;
                    }

                    // A band between this row and the one before it.
                    int a = (row - 1) * columns;
                    int b = row * columns;
                    for (int k = 0; k < Segments; k++)
                    {
                        triangles.Add(a + k);
                        triangles.Add(b + k);
                        triangles.Add(a + k + 1);
                        triangles.Add(a + k + 1);
                        triangles.Add(b + k);
                        triangles.Add(b + k + 1);
                    }
                }
            }

            _waveMesh.vertices = _waveVertices;
            _waveMesh.colors = colors;
            _waveMesh.uv = uvs;
            _waveMesh.SetTriangles(triangles, 0);
        }

        /// <summary>The triangles of a flat band whose two rings of <see cref="Segments"/> + 1 vertices are interleaved, outer then inner.</summary>
        static int[] BandTriangles()
        {
            var triangles = new int[Segments * 6];
            int t = 0;
            for (int k = 0; k < Segments; k++)
            {
                triangles[t++] = k * 2;
                triangles[t++] = (k * 2) + 1;
                triangles[t++] = (k * 2) + 2;
                triangles[t++] = (k * 2) + 2;
                triangles[t++] = (k * 2) + 1;
                triangles[t++] = (k * 2) + 3;
            }

            return triangles;
        }

        void LateUpdate()
        {
            if (!_subscribed && View != null)
            {
                View.EventRaised += OnEvent;
                _subscribed = true;
            }

            bool drawn = View != null && View.InSession && View.HasSnapshot;
            Snapshot state = drawn ? View.Latest : default;
            bool timed = drawn && state.SeaActive && (state.MatchPhase == MatchPhase.Fighting || state.MatchPhase == MatchPhase.Finished);

            // The wave comes once the first stage has begun; before it, at most the line of where it will stop.
            bool coming = timed && state.SeaStage >= 1;
            bool next = timed && state.SeaNextRadius > 0f && Mathf.Abs(state.SeaNextRadius - state.SeaRadius) > 0.5f;
            if (!coming)
            {
                _shownRadius = -1f;
            }
            else
            {
                // The state comes a few times a second: the circle is eased towards it, unless it jumped (a new round).
                float t = 1f - Mathf.Exp(-FollowRate * Time.deltaTime);
                if (_shownRadius < 0f || Mathf.Abs(state.SeaRadius - _shownRadius) > SnapDistance || (state.SeaCenter - _shownCenter).magnitude > SnapDistance)
                {
                    _shownCenter = state.SeaCenter;
                    _shownRadius = state.SeaRadius;
                }
                else
                {
                    _shownCenter = Vector2.Lerp(_shownCenter, state.SeaCenter, t);
                    _shownRadius = Mathf.Lerp(_shownRadius, state.SeaRadius, t);
                }

                BuildWave(_shownCenter, _shownRadius, Time.time);
                Spray(in state);
            }

            if (next && (Mathf.Abs(state.SeaNextRadius - _builtNextRadius) > 0.01f || (state.SeaNextCenter - _builtNextCenter).sqrMagnitude > 0.0001f))
            {
                BuildNextLine(state.SeaNextCenter, state.SeaNextRadius);
                _builtNextCenter = state.SeaNextCenter;
                _builtNextRadius = state.SeaNextRadius;
            }

            SetActive(_wave, coming);
            SetActive(_next, next);
        }

        static void SetActive(MeshFilter part, bool shown)
        {
            if (part != null && part.gameObject.activeSelf != shown)
            {
                part.gameObject.SetActive(shown);
            }
        }

        void BuildWave(Vector2 center, float radius, float time)
        {
            int columns = Segments + 1;
            int row = 0;
            foreach (Row[] strip in Strips)
            {
                bool sea = strip == SeaRows;
                foreach (Row ring in strip)
                {
                    for (int k = 0; k < columns; k++)
                    {
                        float angle = k * Mathf.PI * 2f / Segments;
                        float outward = ring.Out;
                        float height = ring.Height;
                        if (sea)
                        {
                            height += Mathf.Sin((angle * SwellLobes) + (outward * SwellPerMetre) - (time * SwellSpeed)) * SwellHeight;
                        }
                        else if (height > HeaveAbove)
                        {
                            // The wave's top heaves, and its lip sways in and out with it.
                            float heave = Mathf.Sin((angle * HeaveLobes) + (time * HeaveSpeed));
                            height *= 1f + (heave * HeaveShare);
                            outward -= outward < 0f ? heave * LipSway : 0f;
                        }

                        float reach = Mathf.Max(0f, radius + outward);
                        _waveVertices[(row * columns) + k] = new Vector3(center.x + (_cos[k] * reach), height, center.y + (_sin[k] * reach));
                    }

                    row++;
                }
            }

            _waveMesh.vertices = _waveVertices;
            _waveMesh.RecalculateBounds();
        }

        void BuildNextLine(Vector2 center, float radius)
        {
            float inner = Mathf.Max(0f, radius - (NextLineWidth * 0.5f));
            float outer = radius + (NextLineWidth * 0.5f);
            for (int k = 0; k <= Segments; k++)
            {
                // Wound so the face looks up.
                _ringVertices[k * 2] = new Vector3(center.x + (_cos[k] * outer), NextLineHeight, center.y + (_sin[k] * outer));
                _ringVertices[(k * 2) + 1] = new Vector3(center.x + (_cos[k] * inner), NextLineHeight, center.y + (_sin[k] * inner));
            }

            _nextMesh.vertices = _ringVertices;
            _nextMesh.RecalculateBounds();
        }

        /// <summary>
        /// Spray at the feet of every monster in the sea, now and then. The spray that shot up off the crest near the
        /// local monster went with story 123 ("파도 꼭대기 물기둥 없애기").
        /// </summary>
        void Spray(in Snapshot state)
        {
            if (Particles == null)
            {
                return;
            }

            _sprayTimer -= Time.deltaTime;
            if (_sprayTimer <= 0f)
            {
                _sprayTimer = SprayInterval;
                for (int slot = 0; slot < state.Count; slot++)
                {
                    MonsterSnapshot monster = state.Monster(slot);
                    if (monster.Health > 0f && monster.Height < 1f && !state.IsDry(monster.Position))
                    {
                        Particles.Splash(new Vector3(monster.Position.x, SeaLevel, monster.Position.y), 1.6f);
                    }
                }
            }
        }

        void OnEvent(SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.SeaRising:
                    Audio?.Play(AudioDirector.Cue.TankAlert, 0.7f, 0.8f);
                    break;
            }
        }

        void OnDestroy()
        {
            if (_subscribed && View != null)
            {
                View.EventRaised -= OnEvent;
            }
        }
    }
}
