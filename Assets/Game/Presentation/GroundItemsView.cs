using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws the things lying on the ground (story 075) from the rules' events, on the host and on clients
    /// alike: each rises out of the road in a soap bubble (story 091) with a ring of light, then floats and
    /// turns until it is picked up, when the bubble bursts. A bigger snack is drawn bigger. The screens read
    /// <see cref="Items"/> for the map's dots.
    /// </summary>
    public sealed class GroundItemsView : MonoBehaviour
    {
        /// <summary>One thing on the ground as the screen knows it.</summary>
        public readonly struct Shown
        {
            public readonly ushort Id;
            public readonly GroundItemKind Kind;
            public readonly Vector2 Position;

            public Shown(ushort id, GroundItemKind kind, Vector2 position)
            {
                Id = id;
                Kind = kind;
                Position = position;
            }
        }

        sealed class Piece
        {
            public Shown Item;
            public Transform Body;
            public Transform Ring;
            public MeshRenderer Bubble;

            /// <summary>How much higher than <see cref="FloatHeight"/> it floats, so a big bubble clears the road.</summary>
            public float Lift;
            public float Age;
        }

        sealed class Popping
        {
            public MeshRenderer Bubble;
            public Vector3 Scale;
            public float Age;
        }

        /// <summary>
        /// The models of the small, the middle and the large snack (story 127), by their files' names: a donut, a
        /// burger and a cake, modelled in Blender (tools/blender/snacks.py).
        /// </summary>
        public static readonly string[] SnackModels = { "SnackDonut", "SnackBurger", "SnackCake" };

        /// <summary>The three snacks' models in that order, made by the project builder.</summary>
        public MeshRenderer[] SnackPrefabs;

        /// <summary>The toy hammer's and the water gun's models (story 076).</summary>
        public MeshRenderer HammerPrefab;
        public MeshRenderer WaterGunPrefab;

        /// <summary>The Ferris wheel ticket's model (story 087).</summary>
        public MeshRenderer TicketPrefab;

        /// <summary>The ring drawn on the ground under each thing.</summary>
        public MeshRenderer RingPrefab;

        /// <summary>The bubble each thing rises in (story 091): a sphere 1 m across with the bubble material.</summary>
        public MeshRenderer BubblePrefab;

        public GameView View;
        public AudioDirector Audio;

        /// <summary>Throws the drops when a bubble bursts (story 091).</summary>
        public ParticleFx Particles;

        [Tooltip("How much bigger a small, a middle and a large snack, a hammer, a water gun and a wheel ticket are drawn than their models.")]
        public float[] KindScales = { 1f, 1.3f, 1.7f, 1.5f, 1.8f, 2.2f };

        [Tooltip("How high a thing floats, in metres, and how far it bobs.")]
        public float FloatHeight = 1.6f;
        public float BobHeight = 0.35f;

        [Tooltip("Seconds a thing takes to rise out of the ground.")]
        public float RiseSeconds = 0.6f;

        public float TurnDegreesPerSecond = 90f;
        public float RingRadius = 2.6f;

        [Tooltip("Room the bubble leaves round a thing: its diameter is the diagonal of the thing's model box times this.")]
        public float BubblePadding = 1.1f;

        [Tooltip("How high, in metres, the bottom of a bubble stays above the road at the lowest of its bob; a thing whose bubble would dip lower floats higher.")]
        public float BubbleClearance = 0.3f;

        [Tooltip("Seconds a bubble takes to burst (its outlined ring spreads and goes), and how many times bigger it grows meanwhile.")]
        public float PopSeconds = 0.15f;
        public float PopGrowth = 1.4f;

        static readonly int PopId = Shader.PropertyToID("_Pop");

        static readonly Color RingColour = new Color(1f, 0.86f, 0.35f, 0.9f);

        /// <summary>A weapon's ring: sky blue, so it reads apart from a snack's at a glance (story 076).</summary>
        static readonly Color WeaponRingColour = new Color(0.45f, 0.8f, 1f, 0.9f);

        /// <summary>A wheel ticket's ring: the wheel's pink (story 087).</summary>
        static readonly Color TicketRingColour = new Color(1f, 0.45f, 0.72f, 0.9f);

        /// <summary>The colour that marks a kind, on the ground and on the map.</summary>
        public static Color ColourOf(GroundItemKind kind)
        {
            return GroundItem.IsTicket(kind) ? TicketRingColour : GroundItem.IsWeapon(kind) ? WeaponRingColour : RingColour;
        }

        readonly List<Piece> _pieces = new List<Piece>(8);
        readonly List<Shown> _items = new List<Shown>(8);
        readonly List<Popping> _popping = new List<Popping>(4);
        MaterialPropertyBlock _popBlock;
        bool _subscribed;

        /// <summary>The things on the ground now.</summary>
        public IReadOnlyList<Shown> Items => _items;

        /// <summary>Bubbles that have burst since this view was made, and those still bursting. For tests.</summary>
        public int Pops { get; private set; }
        public int PoppingNow => _popping.Count;

        /// <summary>The bubble round a thing, or null. For tests.</summary>
        public MeshRenderer BubbleOf(ushort id)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Item.Id == id)
                {
                    return piece.Bubble;
                }
            }

            return null;
        }

        /// <summary>A bubble still bursting, oldest first, or null. For tests.</summary>
        public MeshRenderer PoppingBubble(int index)
        {
            return index >= 0 && index < _popping.Count ? _popping[index].Bubble : null;
        }

        /// <summary>
        /// The top of a thing as it is drawn, bubble and all (story 125: the tutorial's arrow sits over it). False
        /// when no such thing is drawn.
        /// </summary>
        public bool TryGetTop(ushort id, out Vector3 top)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Item.Id != id)
                {
                    continue;
                }

                if (piece.Bubble != null)
                {
                    Bounds box = piece.Bubble.bounds;
                    top = new Vector3(box.center.x, box.max.y, box.center.z);
                }
                else
                {
                    top = piece.Body.position;
                }

                return true;
            }

            top = default;
            return false;
        }

        /// <summary>The drawn body of a thing, or null. For tests.</summary>
        public Transform BodyOf(ushort id)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Item.Id == id)
                {
                    return piece.Body;
                }
            }

            return null;
        }

        void Update()
        {
            if (!_subscribed && View != null)
            {
                View.EventRaised += OnEvent;
                _subscribed = true;
            }

            if (View == null || !View.InSession)
            {
                Clear();
                return;
            }

            UpdatePopping();
            foreach (Piece piece in _pieces)
            {
                piece.Age += Time.deltaTime;
                float rise = RiseSeconds > 0f ? Mathf.Clamp01(piece.Age / RiseSeconds) : 1f;
                float eased = 1f - ((1f - rise) * (1f - rise));
                float scale = KindScales[Mathf.Clamp((int)piece.Item.Kind, 0, KindScales.Length - 1)] * eased;
                float height = Mathf.Lerp(-1f, FloatHeight + piece.Lift, eased) + (Mathf.Sin(piece.Age * 2.4f) * BobHeight * rise);
                piece.Body.position = new Vector3(piece.Item.Position.x, height, piece.Item.Position.y);
                piece.Body.rotation = Quaternion.Euler(0f, piece.Age * TurnDegreesPerSecond, 0f);
                piece.Body.localScale = Vector3.one * scale;
                float pulse = 1f + (Mathf.Sin(piece.Age * 4f) * 0.08f);
                piece.Ring.localScale = new Vector3(RingRadius * pulse * eased, 1f, RingRadius * pulse * eased);
            }
        }

        void OnDestroy()
        {
            if (_subscribed && View != null)
            {
                View.EventRaised -= OnEvent;
            }
        }

        void OnEvent(SimEvent simEvent)
        {
            switch (simEvent.Kind)
            {
                case SimEventKind.ItemSpawned:
                    Add(new Shown(simEvent.ThrowId, (GroundItemKind)simEvent.Size, simEvent.A));
                    break;

                case SimEventKind.ItemPicked:
                    Vector3 at = Pop(simEvent.ThrowId, new Vector3(simEvent.A.x, 1f, simEvent.A.y));
                    Remove(simEvent.ThrowId);
                    Audio?.PlayAt(AudioDirector.Cue.BubblePop, at);
                    break;

                case SimEventKind.SnackEaten:
                    Audio?.PlayAt(AudioDirector.Cue.Regrow, new Vector3(simEvent.A.x, 1f, simEvent.A.y));
                    break;

                case SimEventKind.PhaseChanged:
                    if ((MatchPhase)simEvent.Value == MatchPhase.Countdown)
                    {
                        Clear();
                    }

                    break;
            }
        }

        /// <summary>
        /// The model a thing on the ground is drawn with: a toy's or the ticket's own, and for a snack the one of its
        /// size. A scene made before a toy had a model draws it as a snack.
        /// </summary>
        public MeshRenderer PrefabOf(GroundItemKind kind)
        {
            MeshRenderer own = kind == GroundItemKind.Hammer ? HammerPrefab
                : kind == GroundItemKind.WaterGun ? WaterGunPrefab
                : kind == GroundItemKind.WheelTicket ? TicketPrefab
                : null;
            return own != null ? own : SnackPrefabs[Mathf.Clamp((int)kind, 0, SnackPrefabs.Length - 1)];
        }

        void Add(Shown item)
        {
            Remove(item.Id);
            var body = Instantiate(PrefabOf(item.Kind), transform);
            body.name = "GroundItem_" + item.Id;
            MeshRenderer bubble = AddBubble(body, item.Id);
            float lift = LiftFor(bubble, KindScales[Mathf.Clamp((int)item.Kind, 0, KindScales.Length - 1)]);
            var ring = Instantiate(RingPrefab, transform);
            ring.name = "GroundItemRing_" + item.Id;
            ring.transform.position = new Vector3(item.Position.x, 0.2f, item.Position.y);
            var block = new MaterialPropertyBlock();
            ring.GetPropertyBlock(block);
            block.SetColor("_Color", ColourOf(item.Kind));
            block.SetColor("_BaseColor", ColourOf(item.Kind));
            ring.SetPropertyBlock(block);
            _pieces.Add(new Piece { Item = item, Body = body.transform, Ring = ring.transform, Bubble = bubble, Lift = lift });
            _items.Add(item);
        }

        /// <summary>
        /// Puts a bubble round a thing's body, as its child so it rises, bobs and grows with it. It is centred on the
        /// model's box and as wide as the box's diagonal (with some room), so it holds the whole thing.
        /// </summary>
        MeshRenderer AddBubble(MeshRenderer body, ushort id)
        {
            MeshFilter filter = body.GetComponent<MeshFilter>();
            if (BubblePrefab == null || filter == null || filter.sharedMesh == null)
            {
                return null;
            }

            Bounds box = filter.sharedMesh.bounds;
            MeshRenderer bubble = Instantiate(BubblePrefab, body.transform);
            bubble.name = "GroundItemBubble_" + id;
            bubble.transform.localPosition = box.center;
            bubble.transform.localRotation = Quaternion.identity;
            bubble.transform.localScale = Vector3.one * (box.size.magnitude * BubblePadding);
            return bubble;
        }

        /// <summary>
        /// How much higher than <see cref="FloatHeight"/> a thing must float for the bottom of its bubble to stay
        /// <see cref="BubbleClearance"/> above the road at the lowest of its bob, once it has fully risen to
        /// <paramref name="scale"/>. The body only turns about the vertical, so the bubble's height above it scales simply.
        /// </summary>
        float LiftFor(MeshRenderer bubble, float scale)
        {
            if (bubble == null)
            {
                return 0f;
            }

            Transform sphere = bubble.transform;
            float radius = sphere.localScale.x * 0.5f * scale;
            float lowestCentre = FloatHeight - BobHeight + (sphere.localPosition.y * scale);
            return Mathf.Max(0f, BubbleClearance + radius - lowestCentre);
        }

        /// <summary>
        /// Bursts a thing's bubble where it floats: the bubble leaves the body and, over <see cref="PopSeconds"/>, grows
        /// as its outlined ring spreads and goes (the shader's _Pop); cartoon drops and speed lines fly from it. Returns where it burst, or <paramref name="fallback"/>
        /// when the thing is not drawn.
        /// </summary>
        Vector3 Pop(ushort id, Vector3 fallback)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Item.Id != id || piece.Bubble == null)
                {
                    continue;
                }

                Transform bubble = piece.Bubble.transform;
                bubble.SetParent(transform, true);
                Vector3 scale = bubble.localScale;
                float radius = bubble.lossyScale.x * 0.5f;
                Transform eye = View != null && View.MainCamera != null ? View.MainCamera.transform : null;
                Particles?.BubblePop(bubble.position, radius, eye != null ? eye.right : Vector3.right, eye != null ? eye.up : Vector3.up);
                _popping.Add(new Popping { Bubble = piece.Bubble, Scale = scale });
                piece.Bubble = null;
                Pops++;
                return bubble.position;
            }

            return fallback;
        }

        void UpdatePopping()
        {
            if (_popBlock == null)
            {
                _popBlock = new MaterialPropertyBlock();
            }

            for (int i = _popping.Count - 1; i >= 0; i--)
            {
                Popping pop = _popping[i];
                pop.Age += Time.deltaTime;
                float burst = PopSeconds > 0f ? Mathf.Clamp01(pop.Age / PopSeconds) : 1f;
                pop.Bubble.transform.localScale = pop.Scale * Mathf.Lerp(1f, PopGrowth, burst);
                pop.Bubble.GetPropertyBlock(_popBlock);
                _popBlock.SetFloat(PopId, burst);
                pop.Bubble.SetPropertyBlock(_popBlock);
                if (burst >= 1f)
                {
                    Destroy(pop.Bubble.gameObject);
                    _popping.RemoveAt(i);
                }
            }
        }

        void Remove(ushort id)
        {
            for (int i = _pieces.Count - 1; i >= 0; i--)
            {
                if (_pieces[i].Item.Id == id)
                {
                    Destroy(_pieces[i].Body.gameObject);
                    Destroy(_pieces[i].Ring.gameObject);
                    _pieces.RemoveAt(i);
                }
            }

            _items.RemoveAll(item => item.Id == id);
        }

        /// <summary>Takes everything off the ground at once (a new countdown, the end of a session): nothing bursts.</summary>
        void Clear()
        {
            foreach (Piece piece in _pieces)
            {
                Destroy(piece.Body.gameObject);
                Destroy(piece.Ring.gameObject);
            }

            foreach (Popping pop in _popping)
            {
                Destroy(pop.Bubble.gameObject);
            }

            _pieces.Clear();
            _items.Clear();
            _popping.Clear();
        }
    }
}
