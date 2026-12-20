#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The test's own steering of the view (<see cref="AimAt"/>, <see cref="WaitForViewTurned"/>), checked by
    /// itself. <c>view-turn</c>: beside a large building, the view is pointed some way off it, up to straight away
    /// from it, and steered to it; with the monster standing there already, and with the monster put there as the
    /// turn begins (as most scenarios do it); then to points on the open ground behind it, nearer than the camera
    /// stands, about as far and well past it. 2026-12-08: the gamepad scenario failed 2 runs in 9 with the view
    /// left 150 degrees short of a building straight behind it. What each frame of a turn that does not come was
    /// steered by is written to the log. With "steer=late" the steering is the one from before that day, which
    /// fails here.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far off the building the view is pointed before it is steered to it, in degrees.</summary>
        static readonly float[] ViewTurnOffsets = { 180f, 172f, -172f, 150f, -150f, 124f, 90f, 30f };

        /// <summary>The same, for the turns that begin as the monster is put beside the building.</summary>
        static readonly float[] ViewTurnOffsetsOnArrival = { 180f, 172f, 124f };

        /// <summary>
        /// How far out on the building's clear side the points on open ground lie, in metres, and how far off them
        /// the view is pointed first.
        /// </summary>
        static readonly float[] ViewTurnOpenDistances = { 6f, 12f, 30f };
        static readonly float[] ViewTurnOpenOffsets = { 180f, 172f };

        /// <summary>How far from the building the monster stands before it is put beside it, in metres.</summary>
        const float ViewTurnComesFrom = 40f;

        /// <summary>How long the view is left to settle behind the monster before a turn, in seconds.</summary>
        const float ViewTurnSettleSeconds = 0.8f;

        /// <summary>How many frames of a turn are kept from its start, and how many of its last.</summary>
        const int SteerNotesFirst = 40;
        const int SteerNotesLast = 8;

        /// <summary>What one frame of the steering saw and asked for.</summary>
        struct SteerNote
        {
            public int Frame;
            public float Milliseconds;

            /// <summary>The view's bearing as the steering read it, before the game took this frame's mouse.</summary>
            public float Yaw;

            /// <summary>The bearing of the point from the camera, and the bearing the steering chose to turn to.</summary>
            public float FromCamera;
            public float SteeredTo;

            /// <summary>The turn the mouse holds for the game to take this frame (asked for the frame before), in degrees.</summary>
            public float Held;

            public Vector3 Camera;
            public Vector3 Monster;
            public float Follow;
        }

        readonly SteerNote[] _steerFirst = new SteerNote[SteerNotesFirst];
        readonly SteerNote[] _steerLast = new SteerNote[SteerNotesLast];
        int _steerNoted;
        bool _steerNoting;

        /// <summary>True when the last <see cref="WaitForViewTurned"/> ended with the view on its point.</summary>
        bool _viewTurned;

        void SelectViewTurn(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "view-turn": routine = ViewTurnScenario(); break;
            }
        }

        /// <summary>Keeps what this frame's steering saw, while a turn is being waited for.</summary>
        void NoteSteer(float fromCamera, float steeredTo)
        {
            if (!_steerNoting)
            {
                return;
            }

            Presentation.MonsterView[] monsters = View.Monsters;
            int mine = View.LocalSlot;
            var note = new SteerNote
            {
                Frame = Time.frameCount,
                Milliseconds = Time.unscaledDeltaTime * 1000f,
                Yaw = Flow.LocalInput.Yaw,
                FromCamera = Mathf.Repeat(fromCamera, 360f),
                SteeredTo = Mathf.Repeat(steeredTo, 360f),
                Held = _mouse.delta.ReadValue().x * Flow.LocalInput.MouseSensitivity,
                Camera = View.MainCamera.transform.position,
                Monster = monsters != null && mine >= 0 && mine < monsters.Length && monsters[mine] != null ? monsters[mine].transform.position : Vector3.zero,
                Follow = View.CameraRig.CurrentFollowDistance,
            };
            if (_steerNoted < SteerNotesFirst)
            {
                _steerFirst[_steerNoted] = note;
            }

            _steerLast[_steerNoted % SteerNotesLast] = note;
            _steerNoted++;
        }

        /// <summary>Writes the frames kept of the turn just waited for: its first, and its last when it ran longer.</summary>
        void LogSteerNotes()
        {
            int first = Mathf.Min(_steerNoted, SteerNotesFirst);
            for (int i = 0; i < first; i++)
            {
                LogSteerNote(i, _steerFirst[i]);
            }

            for (int i = Mathf.Max(first, _steerNoted - SteerNotesLast); i < _steerNoted; i++)
            {
                LogSteerNote(i, _steerLast[i % SteerNotesLast]);
            }
        }

        void LogSteerNote(int index, SteerNote note)
        {
            Log("  steer " + index + " (frame " + note.Frame + ", " + note.Milliseconds.ToString("F2") + " ms): view " + note.Yaw.ToString("F1") + ", mouse holds " + note.Held.ToString("F1")
                + ", point from the camera " + note.FromCamera.ToString("F1") + ", steered to " + note.SteeredTo.ToString("F1") + ", camera (" + note.Camera.x.ToString("F1") + ", " + note.Camera.z.ToString("F1")
                + "), monster (" + note.Monster.x.ToString("F1") + ", " + note.Monster.z.ToString("F1") + "), " + note.Follow.ToString("F1") + " m back");
        }

        IEnumerator ViewTurnScenario()
        {
            yield return StartPassiveSingle();
            GameSimulation sim = Flow.Session.Simulation;
            MonsterState me = sim.Monsters[View.LocalSlot];
            int building = NearestStanding(BuildingSize.Large);
            Vector2 middle = Layout[building].Position;
            Vector2 stand = BesideBuilding(building);
            Vector2 away = (stand - middle).normalized;
            var across = new Vector2(away.y, -away.x);
            float wanted = Mathf.Repeat(Mathf.Atan2(-away.x, -away.y) * Mathf.Rad2Deg, 360f);
            Log("[view-turn] beside building " + building + " at " + stand.ToString("F1") + ", the building bears " + wanted.ToString("F0"));

            // Standing there already, the camera settled behind the monster.
            foreach (float offset in ViewTurnOffsets)
            {
                yield return TurnViewFrom(me, stand, stand, middle, wanted, offset, "standing there");
            }

            // Put there as the turn begins: the camera is still where the monster came from.
            Vector2[] comesFrom =
            {
                InsideArena(stand + (away * ViewTurnComesFrom)),
                InsideArena(stand + (across * ViewTurnComesFrom)),
                InsideArena(stand - (across * ViewTurnComesFrom)),
                InsideArena(middle - (away * ViewTurnComesFrom)),
            };
            string[] names = { "from straight out", "from one side", "from the other side", "from behind the building" };
            for (int i = 0; i < comesFrom.Length; i++)
            {
                foreach (float offset in ViewTurnOffsetsOnArrival)
                {
                    yield return TurnViewFrom(me, comesFrom[i], stand, middle, wanted, offset, "put there " + names[i]);
                }
            }

            // To a point on the open ground on the other side, the building behind the camera's back at the end.
            float outward = Mathf.Repeat(wanted + 180f, 360f);
            foreach (float distance in ViewTurnOpenDistances)
            {
                foreach (float offset in ViewTurnOpenOffsets)
                {
                    yield return TurnViewFrom(me, stand, stand, stand + (away * distance), outward, offset, "to open ground " + distance.ToString("F0") + " m out");
                }
            }
        }

        /// <summary>
        /// Points the view <paramref name="offset"/> degrees off the building with the monster at
        /// <paramref name="before"/>, then puts the monster at <paramref name="stand"/> and steers the view to the
        /// building's middle, as the scenarios do.
        /// </summary>
        IEnumerator TurnViewFrom(MonsterState me, Vector2 before, Vector2 stand, Vector2 middle, float wanted, float offset, string how)
        {
            _lookTarget = null;
            me.Position = before;
            Flow.LocalInput.ResetLook(Mathf.Repeat(wanted + offset, 360f));
            yield return WaitSeconds(ViewTurnSettleSeconds);
            me.Position = stand;
            AimAt(middle);
            yield return WaitForViewTurned(middle, stand);
            float left = Mathf.DeltaAngle(Flow.LocalInput.Yaw, wanted);
            _lookTarget = null;
            Check(_viewTurned, "the view turns to the point from " + offset.ToString("F0") + " degrees off, " + how + ": " + left.ToString("F1") + " degrees left");
        }
    }
}
#endif
