using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Draws the weapons in the monsters' hands and what they do (story 076), on the host and on clients alike:
    /// the toy sits at the end of the right arm, which is held out in front while it is there (story 093), so
    /// the slap swing swings it; a hammer hit squeaks and throws stars; a water shot flies from the gun's
    /// nozzle to where the rules say it lands and splashes there.
    /// Which weapon a monster holds comes from the drawn state; what happens comes from the rules' events.
    /// </summary>
    public sealed class HeldWeaponsView : MonoBehaviour
    {
        sealed class Held
        {
            public MonsterView Owner;
            public int Kind = MonsterState.NoItem;
            public Transform Body;
            public float Punch;

            /// <summary>Drawn in the left hand (story 124).</summary>
            public bool Left;
        }

        sealed class Drop
        {
            public ushort Id;
            public Vector3 From;
            public Vector3 To;
            public float Arc;
            public float Duration;
            public float Age;
            public Transform Body;

            /// <summary>True for a client's own shot shown at the press (story 117), until the host's word of it comes.</summary>
            public bool Foreseen;
        }

        /// <summary>How long the host's word of a shot shown at the press is waited for, in seconds; after that it is shown as new.</summary>
        const float ForeseenSeconds = 1f;

        /// <summary>A stream shown at the press that the host has not spoken of goes this long after it has ended, in seconds.</summary>
        const float UnnamedSeconds = 0.1f;

        int _foreseenShots;
        float _foreseenShotUntil;

        /// <summary>How many shots were shown at the press. For tests and measuring.</summary>
        public int ForeseenShots { get; private set; }

        /// <summary>How many of them the host's word then named. For tests and measuring.</summary>
        public int ForeseenShotsNamed { get; private set; }

        public GameView View;
        public AudioDirector Audio;
        public ParticleFx Particles;

        /// <summary>The toys' models, made by the project builder.</summary>
        public MeshRenderer HammerPrefab;
        public MeshRenderer WaterGunPrefab;

        /// <summary>A flying water drop.</summary>
        public MeshRenderer DropPrefab;

        [Tooltip("How big a hammer and a water gun in hand are drawn, in metres per model unit.")]
        public float HeldScale = 1.7f;
        public float WaterGunScale = 2.3f;

        [Tooltip("Where the right arm points while a weapon is in hand, in the body's space (x outward, y up, z forward): out in front, a little up and a little out, so the camera behind sees the weapon past the round body (story 093; brought in from 0.45 out, 2026-12-03).")]
        public Vector3 ArmHoldDirection = new Vector3(0.2f, 0.25f, 1f);

        [Tooltip("How the hammer is turned in the held-out hand, in the body's space: the handle up and tipped a little forward, the head on top.")]
        public Vector3 HammerHoldEuler = new Vector3(8f, 0f, 0f);

        [Tooltip("How far the hammer is turned about its own handle in the hand, in degrees: 90 points the head's squeaky ends forward and back, so a swing hits with an end (2026-12-03).")]
        public float HammerHeadTurn = 90f;

        [Tooltip("How the water gun is turned in the held-out hand, in the body's space: the nozzle forward.")]
        public Vector3 WaterGunHoldEuler = Vector3.zero;

        [Tooltip("How the hammer hangs at the hand when the arm is busy or the monster staggers: up over the shoulder.")]
        public Vector3 HammerRestEuler = new Vector3(-25f, 0f, 0f);

        [Tooltip("The water gun's nozzle, in model units from its grip.")]
        public Vector3 NozzleInModel = new Vector3(0f, 0.3f, 1.7f);

        [Tooltip("How long and how much a hammer swells when it hits.")]
        public float PunchSeconds = 0.25f;
        public float PunchScale = 0.35f;

        public float DropScale = 2.2f;

        [Tooltip("How big the scatter of a stream spent in the air at its range is drawn (story 112), against a splash on the ground (1.6).")]
        public float SpentSplashSize = 0.9f;

        [Tooltip("The water gun of the monster the view follows is drawn in its left hand (story 124): set while the player has chosen the right shoulder, so the gun stays clear of the crosshair.")]
        public bool GunOnLeft;

        /// <summary>
        /// Whether a weapon is drawn in the left hand (story 124): the water gun of the monster the view follows, while
        /// the player has chosen the right shoulder. A hammer is always in the right hand, which swings it, and so is
        /// every other monster's gun.
        /// </summary>
        public static bool InLeftHand(int kind, int slot, int followed, bool gunOnLeft)
        {
            return gunOnLeft && kind == (int)GroundItemKind.WaterGun && slot == followed;
        }

        /// <summary>The arm a weapon is drawn in: the right, or the left when asked for and the monster has one.</summary>
        static Transform ArmOf(MonsterView owner, bool left)
        {
            return owner == null ? null : left && owner.ArmLeft != null ? owner.ArmLeft : owner.ArmRight;
        }

        readonly List<Held> _held = new List<Held>(4);
        readonly List<Drop> _drops = new List<Drop>(16);

        /// <summary>Drops that have landed, hidden and kept for the next shots: a gun fires about three a second.</summary>
        readonly Stack<Drop> _spareDrops = new Stack<Drop>(16);
        bool _subscribed;

        /// <summary>The weapon drawn in a monster's hand, or null. For tests.</summary>
        public Transform HeldBy(int slot)
        {
            return slot >= 0 && slot < _held.Count ? _held[slot].Body : null;
        }

        /// <summary>How many water drops are in the air. For tests.</summary>
        public int DropsInFlight => _drops.Count;

        /// <summary>How many water drops have been drawn since the scene began. For tests.</summary>
        public int DropsDrawn { get; private set; }

        /// <summary>How many streams were drawn scattering in the air at their range (story 112).</summary>
        public int SpentInAir { get; private set; }

        void Update()
        {
            if (!_subscribed && View != null)
            {
                View.EventRaised += OnEvent;
                _subscribed = true;
            }

            if (View == null || !View.InSession || !View.HasSnapshot)
            {
                Clear();
                return;
            }

            Snapshot drawn = View.DrawnFrame;
            int count = View.Monsters != null ? Mathf.Min(View.Monsters.Length, drawn.Count) : 0;
            while (_held.Count < count)
            {
                _held.Add(new Held());
            }

            for (int slot = 0; slot < _held.Count; slot++)
            {
                MonsterView owner = slot < count ? View.Monsters[slot] : null;
                int kind = owner != null ? drawn.Monster(slot).Weapon : MonsterState.NoItem;
                Show(_held[slot], owner, kind, InLeftHand(kind, slot, View.CameraSlot, GunOnLeft));
            }

            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                Drop drop = _drops[i];
                drop.Age += Time.deltaTime;
                float t = drop.Duration > 0f ? Mathf.Clamp01(drop.Age / drop.Duration) : 1f;
                Vector3 at = ThrowArc.Evaluate(drop.From, drop.To, drop.Arc, t);
                Vector3 ahead = ThrowArc.Evaluate(drop.From, drop.To, drop.Arc, Mathf.Min(1f, t + 0.05f));
                drop.Body.position = at;
                if ((ahead - at).sqrMagnitude > 0.0001f)
                {
                    drop.Body.rotation = Quaternion.LookRotation(ahead - at);
                }

                // A drop whose landing never came (a lost message) goes on its own a moment later; one shown at the
                // press that the host never spoke of was not fired, and goes as it ends.
                if (drop.Age > drop.Duration + (drop.Foreseen ? UnnamedSeconds : 1f))
                {
                    Release(drop);
                    _drops.RemoveAt(i);
                }
            }
        }

        void Show(Held held, MonsterView owner, int kind, bool left)
        {
            if (held.Owner != owner || held.Kind != kind || held.Left != left)
            {
                if (held.Body != null)
                {
                    Destroy(held.Body.gameObject);
                    held.Body = null;
                }

                if (held.Owner != null && held.Owner != owner)
                {
                    held.Owner.SetWeaponHold(false, Vector3.zero);
                }

                held.Owner = owner;
                held.Kind = kind;
                held.Left = left;
                MeshRenderer prefab = kind == (int)GroundItemKind.Hammer ? HammerPrefab
                    : kind == (int)GroundItemKind.WaterGun ? WaterGunPrefab
                    : null;
                Transform hand = ArmOf(owner, left);
                if (hand != null && prefab != null)
                {
                    MeshRenderer body = Instantiate(prefab, hand);
                    body.name = "HeldWeapon_" + (GroundItemKind)kind;
                    body.transform.localPosition = HandOf(hand);
                    body.transform.localRotation = kind == (int)GroundItemKind.Hammer ? Quaternion.Euler(HammerRestEuler) : Quaternion.identity;
                    held.Body = body.transform;
                    held.Punch = 0f;
                }
            }

            if (owner != null)
            {
                // The arm is held out in front while a weapon is drawn in it (story 093), out to its own side: the
                // right arm, or the left for a gun drawn there (story 124).
                Transform arm = ArmOf(owner, held.Left);
                Vector3 direction = ArmHoldDirection;
                if (arm != null && arm.localPosition.x < 0f)
                {
                    direction.x = -direction.x;
                }

                owner.SetWeaponHold(held.Body != null, direction, held.Left);
            }

            if (held.Body == null)
            {
                return;
            }

            // Held out, the weapon is turned as the body sees it; with the arm busy it hangs as before. Through a
            // swing or a slap the hand keeps its grip, so the weapon turns with the arm (story 095).
            bool hammer = kind == (int)GroundItemKind.Hammer;
            Quaternion twist = hammer ? Quaternion.Euler(0f, HammerHeadTurn, 0f) : Quaternion.identity;
            Quaternion hanging = hammer ? Quaternion.Euler(HammerRestEuler) * twist : Quaternion.identity;
            Quaternion heldOut = owner.InHeldOutArm(Quaternion.Euler(hammer ? HammerHoldEuler : WaterGunHoldEuler)) * twist;
            held.Body.localRotation = Quaternion.Slerp(hanging, heldOut, owner.WeaponGripWeight);

            // Drawn at the same size whatever the monster's scale; a hit makes the hammer swell for a moment.
            held.Punch = Mathf.Max(0f, held.Punch - Time.deltaTime);
            float swell = 1f + (Mathf.Sin(Mathf.Clamp01(held.Punch / Mathf.Max(0.01f, PunchSeconds)) * Mathf.PI) * PunchScale);
            float size = (kind == (int)GroundItemKind.WaterGun ? WaterGunScale : HeldScale) * swell;
            Vector3 parent = held.Body.parent.lossyScale;
            held.Body.localScale = new Vector3(
                size / Mathf.Max(0.0001f, parent.x),
                size / Mathf.Max(0.0001f, parent.y),
                size / Mathf.Max(0.0001f, parent.z));
        }

        /// <summary>The end of the arm, in the arm's own space: the arm hangs along its local -Y (see MonsterView).</summary>
        static Vector3 HandOf(Transform arm)
        {
            MeshFilter filter = arm.GetComponentInChildren<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                return Vector3.zero;
            }

            Bounds bounds = filter.sharedMesh.bounds;
            Vector3 lowest = arm.InverseTransformPoint(filter.transform.TransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)));
            return new Vector3(0f, lowest.y, 0f);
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
                case SimEventKind.WeaponSwung:
                {
                    Vector3 at = new Vector3(simEvent.A.x, 0f, simEvent.A.y);
                    if (simEvent.Other >= 0)
                    {
                        Audio?.PlayAt(AudioDirector.Cue.Bonk, at + (Vector3.up * 4f));
                        Particles?.Sparkle(at + (Vector3.up * 3f), 2.5f);
                        if (simEvent.Monster >= 0 && simEvent.Monster < _held.Count)
                        {
                            _held[simEvent.Monster].Punch = PunchSeconds;
                        }
                    }
                    else
                    {
                        Audio?.PlayAt(AudioDirector.Cue.Dash, at + (Vector3.up * 4f));
                    }

                    break;
                }

                case SimEventKind.WaterFired:
                    Fire(in simEvent);
                    break;

                case SimEventKind.WaterLanded:
                {
                    // On a body, up the wall of a building in its way, or on the ground (story 101); spent in the air
                    // at its range, it scatters there in a few drops and makes no splash (story 112).
                    Vector3 at = new Vector3(simEvent.A.x, simEvent.Value2, simEvent.A.y);
                    Land(simEvent.ThrowId);
                    if (simEvent.Value3 > 0.5f)
                    {
                        SpentInAir++;
                        Particles?.Splash(at, SpentSplashSize);
                        break;
                    }

                    Particles?.Splash(at, simEvent.Other >= 0 ? 2.2f : 1.6f);
                    Audio?.PlayAt(AudioDirector.Cue.Splash, at + Vector3.up);
                    break;
                }

                case SimEventKind.WeaponBroken:
                {
                    Vector3 at = new Vector3(simEvent.A.x, 0f, simEvent.A.y);
                    Particles?.Dust(at + Vector3.up, 6, 1f);
                    Audio?.PlayAt(AudioDirector.Cue.GrabCancel, at + (Vector3.up * 4f));
                    break;
                }

                case SimEventKind.PhaseChanged:
                    if ((MatchPhase)simEvent.Value == MatchPhase.Countdown)
                    {
                        ClearDrops();
                    }

                    break;
            }
        }

        void Fire(in SimEvent simEvent)
        {
            if (simEvent.Monster == View.LocalSlot && TakeForeseenShot())
            {
                // Shown and heard at the press (story 117): the host's word gives that stream its name and its end.
                NameForeseen(in simEvent);
                return;
            }

            AddDrop(simEvent.Monster, simEvent.ThrowId, new Vector3(simEvent.A.x, simEvent.Value2, simEvent.A.y),
                new Vector3(simEvent.B.x, simEvent.Value4, simEvent.B.y), simEvent.Value3, simEvent.Value);
        }

        /// <summary>
        /// Client path: the local monster's water gun squirts at the press (story 117), along the path the rules will
        /// give it. The host's word of the shot, when it comes, is of this stream and draws no second one.
        /// </summary>
        /// <param name="lead">How long the host's word takes to come, in seconds: the stream is drawn that much longer, so it ends when the host's splash does.</param>
        public void ForeseeWater(int slot, in FlightPath path, float lead)
        {
            Drop drop = AddDrop(slot, 0, new Vector3(path.Origin.x, path.OriginHeight, path.Origin.y), path.End, path.ArcHeight, path.Duration + Mathf.Max(0f, lead));
            if (drop == null)
            {
                return;
            }

            drop.Foreseen = true;
            _foreseenShots = Time.unscaledTime > _foreseenShotUntil ? 1 : _foreseenShots + 1;
            _foreseenShotUntil = Time.unscaledTime + ForeseenSeconds;
            ForeseenShots++;
        }

        bool TakeForeseenShot()
        {
            if (_foreseenShots <= 0 || Time.unscaledTime > _foreseenShotUntil)
            {
                _foreseenShots = 0;
                return false;
            }

            _foreseenShots--;
            return true;
        }

        /// <summary>The oldest stream shown at the press takes the host's name and end, and goes on from where it is drawn.</summary>
        void NameForeseen(in SimEvent simEvent)
        {
            ForeseenShotsNamed++;
            for (int i = 0; i < _drops.Count; i++)
            {
                Drop drop = _drops[i];
                if (!drop.Foreseen)
                {
                    continue;
                }

                float done = drop.Duration > 0f ? Mathf.Clamp01(drop.Age / drop.Duration) : 1f;
                drop.Foreseen = false;
                drop.Id = simEvent.ThrowId;
                drop.To = new Vector3(simEvent.B.x, Mathf.Max(0.5f, simEvent.Value4), simEvent.B.y);
                drop.Duration = simEvent.Value / Mathf.Max(0.05f, 1f - done);
                drop.Age = done * drop.Duration;
                return;
            }
        }

        Drop AddDrop(int slot, ushort id, Vector3 origin, Vector3 end, float arc, float seconds)
        {
            if (DropPrefab == null)
            {
                return null;
            }

            // From the nozzle of the gun as drawn, if it is; otherwise from where the rules say it starts.
            Transform gun = slot >= 0 && slot < _held.Count ? _held[slot].Body : null;
            Vector3 from = gun != null ? gun.TransformPoint(NozzleInModel) : origin;
            Drop drop = _spareDrops.Count > 0 ? _spareDrops.Pop() : NewDrop();
            drop.Id = id;
            drop.Foreseen = false;
            drop.From = from;
            drop.To = new Vector3(end.x, Mathf.Max(0.5f, end.y), end.z);
            drop.Arc = arc;
            drop.Duration = seconds;
            drop.Age = 0f;
            drop.Body.localScale = Vector3.one * DropScale;
            drop.Body.position = from;
            drop.Body.gameObject.SetActive(true);
            _drops.Add(drop);
            DropsDrawn++;
            Audio?.PlayAt(AudioDirector.Cue.Squirt, from);
            return drop;
        }

        Drop NewDrop()
        {
            MeshRenderer body = Instantiate(DropPrefab, transform);
            body.name = "WaterDrop";
            return new Drop { Body = body.transform };
        }

        void Release(Drop drop)
        {
            drop.Body.gameObject.SetActive(false);
            _spareDrops.Push(drop);
        }

        void Land(ushort id)
        {
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                // A stream shown at the press has no name until the host gives it one (story 117).
                if (_drops[i].Id == id && !_drops[i].Foreseen)
                {
                    Release(_drops[i]);
                    _drops.RemoveAt(i);
                }
            }
        }

        void ClearDrops()
        {
            foreach (Drop drop in _drops)
            {
                Release(drop);
            }

            _drops.Clear();
        }

        void Clear()
        {
            foreach (Held held in _held)
            {
                if (held.Body != null)
                {
                    Destroy(held.Body.gameObject);
                }

                // A monster drawn again in the lobby must not keep its arm out.
                if (held.Owner != null)
                {
                    held.Owner.SetWeaponHold(false, Vector3.zero);
                }
            }

            _held.Clear();
            ClearDrops();
        }
    }
}
