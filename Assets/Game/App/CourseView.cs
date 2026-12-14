using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Builds a course out of kit pieces, from the course data, and keeps the pieces in step with the
    /// devices in the match: gates slide open, plates sink, the raft travels, taken items disappear.
    /// </summary>
    public sealed class CourseView : MonoBehaviour
    {
        const float FenceSectionLength = 4f;
        const float GateHeight = 6.5f;
        const float RaftHeight = 0.7f;
        // Between the road paint (0.07) and the pavement (0.14), 3 cm clear of the nearer.
        const float WaterHeight = 0.1f;

        public GameFlow Flow;
        public CourseLayout Course;

        [Header("Kit")]
        public KitPiece FenceSection;
        public KitPiece FenceSectionAlternate;
        public KitPiece Gate;
        public KitPiece LockedGate;
        public KitPiece Plate;
        public KitPiece LatchPlate;
        public KitPiece Raft;
        public KitPiece Water;
        public KitPiece Checkpoint;

        /// <summary>Pickup pieces by <see cref="ItemKind"/>.</summary>
        public KitPiece[] Pickups;

        KitPiece[] _pieces;

        /// <summary>The piece standing for each device, by device index.</summary>
        public KitPiece[] Pieces => _pieces;

        /// <summary>How many fence sections were placed.</summary>
        public int FenceSections { get; private set; }

        void Start()
        {
            BuildFences();
            _pieces = new KitPiece[Course.Devices.Length];
            for (int i = 0; i < Course.Devices.Length; i++)
            {
                _pieces[i] = BuildDevice(Course.Devices[i], i);
            }

            ShowRest();
        }

        /// <summary>A fence is a row of identical sections, alternating two variants, sized to fit its length.</summary>
        void BuildFences()
        {
            var root = new GameObject("Fences").transform;
            root.SetParent(transform, false);
            foreach (StaticBlocker fence in Course.Fences)
            {
                bool alongX = fence.HalfSize.x >= fence.HalfSize.y;
                float length = (alongX ? fence.HalfSize.x : fence.HalfSize.y) * 2f;
                int count = Mathf.Max(1, Mathf.RoundToInt(length / FenceSectionLength));
                float section = length / count;
                Quaternion turn = alongX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
                for (int i = 0; i < count; i++)
                {
                    float along = (-length * 0.5f) + (section * (i + 0.5f));
                    Vector2 at = fence.Center + (alongX ? new Vector2(along, 0f) : new Vector2(0f, along));
                    KitPiece prefab = (FenceSections % 2 == 0) ? FenceSection : FenceSectionAlternate;
                    KitPiece piece = Instantiate(prefab, new Vector3(at.x, 0f, at.y), turn, root);
                    piece.transform.localScale = new Vector3(section / FenceSectionLength, 1f, 1f);
                    FenceSections++;
                }
            }
        }

        KitPiece BuildDevice(in DeviceSpec spec, int index)
        {
            var at = new Vector3(spec.Position.x, 0f, spec.Position.y);
            KitPiece piece;
            switch (spec.Kind)
            {
                case DeviceKind.Switch:
                    piece = Instantiate(spec.Latch ? LatchPlate : Plate, at, Quaternion.identity, transform);
                    piece.transform.localScale = new Vector3(spec.Radius, 1f, spec.Radius);
                    break;

                case DeviceKind.Door:
                {
                    piece = Instantiate(spec.Locked ? LockedGate : Gate, at, Quaternion.identity, transform);
                    bool alongX = spec.HalfSize.x >= spec.HalfSize.y;
                    piece.Moving.localScale = new Vector3(spec.HalfSize.x * 2f, GateHeight, spec.HalfSize.y * 2f);
                    piece.Travel = GateHeight - 0.4f;
                    Vector3 end = alongX ? new Vector3(spec.HalfSize.x + 0.6f, 0f, 0f) : new Vector3(0f, 0f, spec.HalfSize.y + 0.6f);
                    for (int i = 0; i < piece.Ends.Length; i++)
                    {
                        piece.Ends[i].localPosition = i == 0 ? end : -end;
                    }

                    break;
                }

                case DeviceKind.Platform:
                    piece = Instantiate(Raft, at, Quaternion.identity, transform);
                    piece.transform.localScale = new Vector3(spec.HalfSize.x * 2f, RaftHeight, spec.HalfSize.y * 2f);
                    break;

                case DeviceKind.Moat:
                    piece = Instantiate(Water, at + (Vector3.up * WaterHeight), Quaternion.identity, transform);
                    piece.transform.localScale = new Vector3(spec.HalfSize.x * 2f, 1f, spec.HalfSize.y * 2f);
                    break;

                case DeviceKind.Checkpoint:
                    piece = Instantiate(Checkpoint, at, Quaternion.identity, transform);
                    break;

                default:
                    piece = Instantiate(Pickups[Mathf.Min((int)spec.Item, Pickups.Length - 1)], at, Quaternion.identity, transform);
                    break;
            }

            piece.name = "Device_" + index + "_" + spec.Name;
            return piece;
        }

        void ShowRest()
        {
            for (int i = 0; i < _pieces.Length; i++)
            {
                Show(_pieces[i], in Course.Devices[i], false, 0f, Course.Devices[i].Position);
            }
        }

        void LateUpdate()
        {
            GameSimulation simulation = Flow.Session != null ? Flow.Session.Simulation : null;
            if (simulation == null || _pieces == null || simulation.Devices.Length != _pieces.Length)
            {
                return;
            }

            for (int i = 0; i < _pieces.Length; i++)
            {
                DeviceState device = simulation.Devices[i];
                Show(_pieces[i], in device.Spec, device.Active, device.Open, device.Position);
            }
        }

        static void Show(KitPiece piece, in DeviceSpec spec, bool active, float open, Vector2 position)
        {
            switch (spec.Kind)
            {
                case DeviceKind.Switch:
                    piece.SetAmount(active ? 1f : 0f);
                    piece.SetLit(active);
                    break;

                case DeviceKind.Door:
                    piece.SetAmount(open);
                    piece.SetLit(open > 0f);
                    piece.SetLocked(spec.Locked && !active);
                    break;

                case DeviceKind.Platform:
                    piece.transform.position = new Vector3(position.x, 0f, position.y);
                    break;

                case DeviceKind.Checkpoint:
                    piece.SetLit(active);
                    break;

                case DeviceKind.Pickup:
                    if (piece.gameObject.activeSelf == active)
                    {
                        piece.gameObject.SetActive(!active);
                    }

                    break;
            }
        }
    }
}
