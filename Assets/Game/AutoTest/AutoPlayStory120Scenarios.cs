#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 120: what a frame costs on the player's own screen when the match is at its busiest (the user,
    /// 2026-12-07: "pc 164프레임" — 2560x1440 at 164 Hz, a frame in 6.1 ms).
    /// <c>perf-brawl</c> plays a match alone against the computer's monsters on the whole screen, the way the
    /// settings' full screen puts it there, and writes down every frame: how long it took, what the main and the
    /// render thread spent, what was drawn and allocated, and what happened in the match on that frame. It
    /// measures; it judges nothing but that the match ran. Every frame also goes into a table under Logs.
    ///
    /// "players" is how many monsters play (4). With the computer's monsters standing by: "collapses" is how many
    /// times the player's own monster throws a large building into the thickest block near it, "wheel=on" rides
    /// the Ferris wheel through the city until the buildings it flattens break it, and "burst" breaks that many
    /// small buildings in front of the view on one frame (more than the match itself can). "seconds" is how long
    /// all of them then fight, the last "rage" seconds of it with every monster raging. "quality" picks the
    /// settings' level; "window=on" stays in the window it started in; "name" names the table of frames.
    /// "probe=on" is a second kind of run, to find what a slow frame was spent on: it watches every part the engine
    /// times by name and, for a frame longer than "probeMs" (3), writes the largest of them down. Watching that many
    /// costs frames of its own, so the times of such a run are not the measurement.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string BrawlTag = "[perf-brawl] ";

        /// <summary>A frame at 164 Hz, in milliseconds.</summary>
        const float BrawlBudgetMs = 1000f / 164f;

        /// <summary>How far the view turns in a second while the monsters fight, so the whole city gets drawn.</summary>
        const float BrawlSweepDegreesPerSecond = 20f;

        /// <summary>Health no fight of a few minutes gets through, so the round runs its whole length.</summary>
        const float BrawlHealth = 5000f;

        /// <summary>The most frames kept: room for the round at well over a thousand a second, set aside before it starts.</summary>
        const int BrawlCapacity = 300000;

        /// <summary>How long after something has happened its frames are still counted with it, in seconds.</summary>
        const float BrawlSettleSeconds = 2.5f;

        struct BrawlFrame
        {
            public float At;
            public float Ms;
            public float Main;
            public float TimedCpu;
            public float TimedMain;
            public float TimedRender;
            public float TimedGpu;
            public float TimedWait;
            public int Draws;
            public int Triangles;
            public int Allocated;
            public int Collections;
            public int Broken;
            public int Landed;
        }

        struct BrawlSpan
        {
            public string Name;
            public float From;
            public float To;
            public int Slowest;
        }

        /// <summary>The parts of a frame the engine times by name in a development build.</summary>
        static readonly string[] BrawlMarkers =
        {
            "BehaviourUpdate", "LateBehaviourUpdate", "FixedBehaviourUpdate", "Physics.Simulate", "ParticleSystem.Update", "Animators.Update",
            "PostLateUpdate.PlayerUpdateCanvases", "UGUI.Rendering.UpdateBatches", "Instantiate", "GC.Collect", "Gfx.WaitForPresentOnGfxThread",
            "AudioManager.Update", "Camera.Render", "Inl_UniversalRenderPipeline.RenderSingleCameraInternal", "CullScriptable", "Shadows.RenderShadowMap"
        };

        readonly List<BrawlSpan> _brawlSpans = new List<BrawlSpan>();
        readonly List<AiBrain> _brawlBrains = new List<AiBrain>();
        BrawlFrame[] _brawlFrames;
        float[] _brawlMarks;
        int _brawlCount;
        bool _brawlRecording;
        bool _brawlSweeps;
        int _brawlBroken;
        int _brawlLanded;
        int _brawlMyLandings;
        int _brawlBrokenTotal;
        int _brawlLandedTotal;
        int _brawlWheelEnds;

        void CountBrawlEvents(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.BuildingBroken)
            {
                _brawlBroken++;
                _brawlBrokenTotal++;
            }
            else if (simEvent.Kind == SimEventKind.ThrowLanded)
            {
                _brawlLanded++;
                _brawlLandedTotal++;
                _brawlMyLandings += simEvent.Monster == View.LocalSlot ? 1 : 0;
            }
            else if (simEvent.Kind == SimEventKind.WheelBroken || simEvent.Kind == SimEventKind.WheelSunk)
            {
                _brawlWheelEnds++;
            }
        }

        /// <summary>Keeps a stretch of the measurement to be written about once the measuring is over: writing costs frames of its own.</summary>
        void BrawlKeep(string name, float from, float to, int slowest)
        {
            _brawlSpans.Add(new BrawlSpan { Name = name, From = from, To = to, Slowest = slowest });
        }

        IEnumerator PerfBrawlScenario()
        {
            int players = Mathf.Clamp((int)PerfArg("--players", 4f), 2, NetProtocol.MaxPlayers);
            int collapses = (int)PerfArg("--collapses", 0f);
            int burst = (int)PerfArg("--burst", 0f);
            bool wheel = Arg("--wheel") == "on";
            float seconds = PerfArg("--seconds", 0f);
            float rage = PerfArg("--rage", 45f);
            bool standsBy = collapses > 0 || burst > 0 || wheel;
            Flow.AiCreated += brain =>
            {
                brain.Passive = standsBy;
                _brawlBrains.Add(brain);
            };
            yield return WaitSeconds(1f);
            if (Arg("--window") != "on")
            {
                // The way the settings screen's full screen does it: a borderless window over the whole desktop.
                Flow.Settings.ScreenMode = ScreenMode.Fullscreen;
                Flow.ApplyDisplay();
                yield return WaitSeconds(2f);
            }

            if (Arg("--quality") != null)
            {
                SetMatrixQuality((int)PerfArg("--quality", GraphicsQuality.DefaultLevel));
            }

            // Nobody falls: the round is measured over its whole length, the end of it with everyone raging.
            GameConfig game = Flow.Config;
            float maxHealth = game.MaxHealth;
            float rageHealth = game.RageHealth;
            game.MaxHealth = BrawlHealth;
            int soloPlayers = Flow.Settings.SoloPlayers;
            Flow.Settings.SoloPlayers = players;
            Flow.StartSingle();
            yield return WaitUntil(() => IsFighting, 30f, CheckerPhaseFighting);
            Flow.Settings.SoloPlayers = soloPlayers;
            View.Environment.SettleForTesting();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            GameSimulation sim = Flow.Session.Simulation;
            View.EventRaised += CountBrawlEvents;
            _brawlFrames = new BrawlFrame[BrawlCapacity];
            _brawlMarks = new float[BrawlCapacity * BrawlMarkers.Length];
            _brawlCount = 0;
            yield return WaitSeconds(2f);
            Log(BrawlTag + "setup: " + Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode + " at " + Screen.currentResolution.refreshRateRatio.value.ToString("F0") + " Hz, quality "
                + Flow.Settings.Quality + ", " + sim.Monsters.Length + " monsters, budget " + BrawlBudgetMs.ToString("F2") + " ms, " + (standsBy ? "the computer's monsters standing by" : "all fighting"));
            Check(sim.Monsters.Length == players, "the match has " + players + " monsters: " + sim.Monsters.Length);

            _brawlRecording = true;
            StartCoroutine(BrawlRecord());
            float began = Time.realtimeSinceStartup;
            if (Arg("--probe") == "on")
            {
                StartCoroutine(BrawlProbe(began, PerfArg("--probeMs", 3f)));
            }
            if (collapses > 0)
            {
                yield return Screenshot("01-collapse-before");
                for (int i = 1; i <= collapses && IsFighting; i++)
                {
                    yield return BrawlCollapse(i, true);
                }

                // One more that is looked at instead of measured: taking the picture costs a frame of its own.
                if (IsFighting)
                {
                    yield return BrawlCollapse(collapses + 1, false);
                }
            }

            if (wheel && IsFighting)
            {
                yield return BrawlWheel();
            }

            if (burst > 0 && IsFighting)
            {
                yield return BrawlBurst(burst);
            }

            if (seconds > 0f)
            {
                foreach (AiBrain brain in _brawlBrains)
                {
                    brain.Passive = false;
                }

                SimMe.Position = new Vector2(CityLayout.NearestRoad(0f), CityLayout.NearestRoad(0f));
                yield return WaitSeconds(1f);
                yield return Screenshot("02-brawl-start");
                yield return WaitSeconds(0.5f);
                _brawlSweeps = true;
                float started = Time.realtimeSinceStartup;
                float from = started;
                bool raging = false;
                int part = 0;
                while (IsFighting && Time.realtimeSinceStartup - started < seconds)
                {
                    yield return null;
                    float elapsed = Time.realtimeSinceStartup - started;
                    if (!raging && elapsed >= seconds - rage)
                    {
                        // Everyone rages to the end (they run and dash faster, and a tower can come up).
                        raging = true;
                        game.RageHealth = BrawlHealth * 2f;
                    }

                    if (Time.realtimeSinceStartup - from >= 30f || elapsed >= seconds || !IsFighting)
                    {
                        part++;
                        BrawlKeep("brawl " + part + " (" + (from - started).ToString("F0") + " to " + elapsed.ToString("F0") + " s" + (raging ? ", raging" : string.Empty) + ")", from, Time.realtimeSinceStartup, 0);
                        from = Time.realtimeSinceStartup;
                    }
                }

                _brawlSweeps = false;
                BrawlKeep("brawl, all of it", started, Time.realtimeSinceStartup, 15);
            }

            // The recorder ends by itself on its next frame, and lets go of what it measured with.
            float ended = Time.realtimeSinceStartup;
            _brawlRecording = false;
            yield return null;
            yield return null;
            View.EventRaised -= CountBrawlEvents;
            if (seconds > 0f)
            {
                yield return Screenshot("03-brawl-end");
            }

            foreach (BrawlSpan span in _brawlSpans)
            {
                BrawlReport(span.Name, span.From, span.To);
                if (span.Slowest > 0)
                {
                    BrawlWorst(span.From, span.To, span.Slowest);
                }
            }

            BrawlWrite(Arg("--name") ?? "frames", began);
            Check(_brawlCount < BrawlCapacity, "every frame was kept: " + _brawlCount + " of room for " + BrawlCapacity);
            Check(Flow.State == AppState.InSession, "the match ran through the whole measurement (" + (ended - began).ToString("F0") + " s)");
            game.MaxHealth = maxHealth;
            game.RageHealth = rageHealth;
        }

        /// <summary>Pulls a building up the way a scenario does, without calling it a failure when it does not come: another is tried.</summary>
        IEnumerator BrawlPull(int building, System.Action<bool> done)
        {
            SimMe.Position = BesideBuilding(building);
            _lookHeight = 0f;
            AimAt(Layout[building].Position);
            yield return WaitForViewTurned(Layout[building].Position, SimMe.Position);
            yield return PulseLeftMouse();
            float until = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < until && SimMe.HeldBuilding != building && IsFighting)
            {
                yield return null;
            }

            done(SimMe.HeldBuilding == building);
        }

        /// <summary>
        /// The player's monster pulls up a large building near it and throws it into the thickest block in its
        /// range: the frames from the throw until the dust has settled.
        /// </summary>
        IEnumerator BrawlCollapse(int index, bool measured)
        {
            GameConfig game = Flow.Config;
            bool up = false;
            var tried = new HashSet<int>();
            for (int attempt = 0; attempt < 4 && !up && IsFighting; attempt++)
            {
                int building = -1;
                float nearest = float.MaxValue;
                for (int i = 0; i < Layout.Length; i++)
                {
                    if (View.IsStanding(i) && Layout[i].Size == BuildingSize.Large && !tried.Contains(i) && EdgeDistance(i) < nearest)
                    {
                        nearest = EdgeDistance(i);
                        building = i;
                    }
                }

                if (building < 0)
                {
                    break;
                }

                tried.Add(building);
                yield return BrawlPull(building, held => up = held);
            }

            if (!up)
            {
                Log(BrawlTag + "collapse " + index + ": no large building came up");
                yield break;
            }

            BuildingSpec spec = game.SpecOf(BuildingSize.Large);
            float breaks = spec.BlastRadius * game.BlastBuildingRadiusFactor;
            int target = BrawlThickest(SimMe.Position, 18f, spec.MaxRange * 0.9f, breaks, out int around);
            if (target < 0)
            {
                Log(BrawlTag + "collapse " + index + ": nothing stands in range to throw at");
                yield break;
            }

            _lookHeight = 0f;
            AimAt(Layout[target].Position);
            yield return WaitSeconds(0.9f);
            _lookTarget = null;
            yield return null;
            int landings = _brawlMyLandings;
            int broken = _brawlBrokenTotal;
            float thrown = Time.realtimeSinceStartup;
            yield return PulseLeftMouse();
            float until = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < until && _brawlMyLandings == landings && IsFighting)
            {
                yield return null;
            }

            float landed = Time.realtimeSinceStartup;
            if (_brawlMyLandings == landings)
            {
                Log(BrawlTag + "collapse " + index + ": the building did not land");
                yield break;
            }

            if (!measured)
            {
                yield return WaitSeconds(0.25f);
                yield return Screenshot("01-collapse-landed");
                Log(BrawlTag + "collapse " + index + " (looked at, not measured): " + (_brawlBrokenTotal - broken) + " buildings broke");
                yield break;
            }

            yield return WaitSeconds(BrawlSettleSeconds);
            BrawlKeep("collapse " + index + " (a large building thrown at building " + target + " with " + around + " in its blast, " + (_brawlBrokenTotal - broken) + " broke, flight "
                + (landed - thrown).ToString("F2") + " s)", thrown, Time.realtimeSinceStartup, 3);
        }

        /// <summary>The player's monster rides the Ferris wheel through the city until the buildings it flattens break it (story 078).</summary>
        IEnumerator BrawlWheel()
        {
            int broken = _brawlBrokenTotal;
            int ends = _brawlWheelEnds;
            yield return BoardWheel(new Vector2(0f, -60f));
            _lookTarget = null;
            if (!SimMe.RidingWheel)
            {
                Log(BrawlTag + "wheel: the monster did not get on");
                yield break;
            }

            float boarded = Time.realtimeSinceStartup;
            float until = boarded + 15f;
            while (Time.realtimeSinceStartup < until && _brawlWheelEnds == ends && IsFighting)
            {
                yield return null;
            }

            float rolled = Time.realtimeSinceStartup - boarded;
            yield return WaitSeconds(BrawlSettleSeconds);
            BrawlKeep("wheel (rolled " + rolled.ToString("F1") + " s, " + (_brawlBrokenTotal - broken) + " buildings broke" + (_brawlWheelEnds == ends ? ", and it did not break" : string.Empty) + ")",
                boarded, Time.realtimeSinceStartup, 5);
        }

        /// <summary>
        /// Small buildings in front of the view all broken on one frame, the way a tank's shell breaks one: more at
        /// once than the match itself can break, to see what the breaking costs.
        /// </summary>
        IEnumerator BrawlBurst(int count)
        {
            GameConfig game = Flow.Config;
            yield return StandInTheOpen();
            Transform view = View.MainCamera.transform;
            Vector3 forward = view.forward;
            forward.y = 0f;
            var ahead = new List<int>();
            for (int i = 0; i < Layout.Length; i++)
            {
                Vector3 to = new Vector3(Layout[i].Position.x, 0f, Layout[i].Position.y) - view.position;
                to.y = 0f;
                if (View.IsStanding(i) && Layout[i].Size != BuildingSize.Huge && Layout[i].Size <= game.ShellBreakMaxSize && Vector3.Angle(forward, to) < 40f)
                {
                    ahead.Add(i);
                }
            }

            Vector2 from = SimMe.Position;
            ahead.Sort((a, b) => (Layout[a].Position - from).sqrMagnitude.CompareTo((Layout[b].Position - from).sqrMagnitude));
            int broken = _brawlBrokenTotal;
            float started = Time.realtimeSinceStartup;
            yield return null;
            int asked = 0;
            for (int i = 0; i < ahead.Count && asked < count; i++)
            {
                asked += Flow.Session.Simulation.BreakByShell(ahead[i]) ? 1 : 0;
            }

            yield return WaitSeconds(BrawlSettleSeconds);
            BrawlKeep("burst (" + asked + " small buildings in front of the view broken on one frame, " + (_brawlBrokenTotal - broken) + " broke)", started, Time.realtimeSinceStartup, 5);
            yield return WaitSeconds(0.2f);
        }

        /// <summary>
        /// The standing building with the most standing within a blast of it (itself counted), among those the throw
        /// reaches; -1 when there is none. A tower counts for nothing: a blast leaves it standing.
        /// </summary>
        int BrawlThickest(Vector2 from, float nearest, float farthest, float blast, out int around)
        {
            GameConfig game = Flow.Config;
            int best = -1;
            around = -1;
            for (int i = 0; i < Layout.Length; i++)
            {
                float distance = (Layout[i].Position - from).magnitude;
                if (!View.IsStanding(i) || Layout[i].Size == BuildingSize.Huge || distance < nearest || distance > farthest)
                {
                    continue;
                }

                int count = 0;
                for (int other = 0; other < Layout.Length; other++)
                {
                    count += View.IsStanding(other) && Layout[other].Size != BuildingSize.Huge
                        && (Layout[other].Position - Layout[i].Position).magnitude <= blast + game.SpecOf(Layout[other].Size).FootprintHalfSize ? 1 : 0;
                }

                if (count > around)
                {
                    around = count;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Writes every frame down while the measurement runs, and turns the view while the monsters fight. It
        /// allocates nothing while it does: what it kept in the first measurement (an array a frame) brought the
        /// collector round, and a frame the collector takes is one of the slow ones looked for.
        /// </summary>
        IEnumerator BrawlRecord()
        {
            ProfilerRecorder draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            ProfilerRecorder triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            ProfilerRecorder mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            var marks = new ProfilerRecorder[BrawlMarkers.Length];
            string missing = string.Empty;
            for (int i = 0; i < marks.Length; i++)
            {
                marks[i] = new ProfilerRecorder(BrawlMarkers[i], 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately);
                missing += marks[i].Valid ? string.Empty : " " + BrawlMarkers[i];
            }

            Log(BrawlTag + "timed by name: " + BrawlMarkers.Length + " parts" + (missing.Length > 0 ? ", not known to this build:" + missing : string.Empty)
                + (mainThread.Valid ? string.Empty : ", no main thread time"));
            var timings = new FrameTiming[1];
            int collections = System.GC.CollectionCount(0);
            while (_brawlRecording && _brawlCount < BrawlCapacity)
            {
                yield return null;
                if (_brawlSweeps && Flow.LocalInput != null)
                {
                    _lookBurst = new Vector2(BrawlSweepDegreesPerSecond * Time.unscaledDeltaTime, 0f) / Flow.LocalInput.MouseSensitivity;
                }

                // The engine's own times belong to a frame a few before this one: they serve the averages, and the table.
                FrameTimingManager.CaptureFrameTimings();
                bool timed = FrameTimingManager.GetLatestTimings(1, timings) > 0;
                int now = System.GC.CollectionCount(0);
                int at = _brawlCount * marks.Length;
                for (int i = 0; i < marks.Length; i++)
                {
                    _brawlMarks[at + i] = marks[i].Valid ? marks[i].LastValue / 1000000f : 0f;
                }

                _brawlFrames[_brawlCount++] = new BrawlFrame
                {
                    At = Time.realtimeSinceStartup,
                    Ms = Time.unscaledDeltaTime * 1000f,
                    Main = mainThread.Valid ? mainThread.LastValue / 1000000f : 0f,
                    TimedCpu = timed ? (float)timings[0].cpuFrameTime : 0f,
                    TimedMain = timed ? (float)timings[0].cpuMainThreadFrameTime : 0f,
                    TimedRender = timed ? (float)timings[0].cpuRenderThreadFrameTime : 0f,
                    TimedGpu = timed ? (float)timings[0].gpuFrameTime : 0f,
                    TimedWait = timed ? (float)timings[0].cpuMainThreadPresentWaitTime : 0f,
                    Draws = (int)draws.LastValue,
                    Triangles = (int)triangles.LastValue,
                    Allocated = (int)allocated.LastValue,
                    Collections = now - collections,
                    Broken = _brawlBroken,
                    Landed = _brawlLanded
                };
                collections = now;
                _brawlBroken = 0;
                _brawlLanded = 0;
            }

            draws.Dispose();
            triangles.Dispose();
            allocated.Dispose();
            mainThread.Dispose();
            foreach (ProfilerRecorder mark in marks)
            {
                mark.Dispose();
            }
        }

        /// <summary>
        /// For a frame longer than <paramref name="slow"/> milliseconds, the parts of it the engine timed by name
        /// that took the longest (a part can lie inside another). Only for finding out: see "probe=on" above.
        /// </summary>
        IEnumerator BrawlProbe(float began, float slow)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var names = new List<string>();
            var recorders = new List<ProfilerRecorder>();
            foreach (ProfilerRecorderHandle handle in handles)
            {
                ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                if (description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds)
                {
                    names.Add(description.Name);
                    recorders.Add(new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately));
                }
            }

            Log(BrawlTag + "probe: watching " + recorders.Count + " timed parts for frames over " + slow.ToString("F1") + " ms");
            var top = new List<int>();
            int quiet = 0;
            while (_brawlRecording)
            {
                yield return null;
                float ms = Time.unscaledDeltaTime * 1000f;
                if (quiet > 0 || ms < slow)
                {
                    // Writing a frame down makes the next ones slow: they are left out.
                    quiet = Mathf.Max(0, quiet - 1);
                    continue;
                }

                top.Clear();
                for (int i = 0; i < recorders.Count; i++)
                {
                    if (recorders[i].Valid && recorders[i].LastValue >= 250000)
                    {
                        top.Add(i);
                    }
                }

                top.Sort((a, b) => recorders[b].LastValue.CompareTo(recorders[a].LastValue));
                var parts = new StringBuilder();
                for (int rank = 0; rank < Mathf.Min(top.Count, 24); rank++)
                {
                    parts.Append(" | ").Append(names[top[rank]]).Append(' ').Append((recorders[top[rank]].LastValue / 1000000f).ToString("F2"));
                }

                Log(BrawlTag + "probe: a frame of " + ms.ToString("F2") + " ms at " + (Time.realtimeSinceStartup - began).ToString("F2") + " s (" + _brawlBrokenTotal + " broken, "
                    + _brawlLandedTotal + " landed so far):" + parts);
                quiet = 4;
            }

            foreach (ProfilerRecorder recorder in recorders)
            {
                recorder.Dispose();
            }
        }

        /// <summary>A time the engine gave for a frame, or nothing when it gave none or one that cannot be (it does now and then).</summary>
        static bool BrawlSane(float milliseconds)
        {
            return milliseconds > 0f && milliseconds < 1000f;
        }

        /// <summary>One line about the frames between two moments.</summary>
        void BrawlReport(string name, float from, float to)
        {
            var times = new List<float>(4096);
            double main = 0, render = 0, gpu = 0, draws = 0, triangles = 0, allocated = 0, over = 0, total = 0;
            int maxDraws = 0, collections = 0, broken = 0, landed = 0, slow = 0, timedGpu = 0, timedRender = 0;
            var marks = new double[BrawlMarkers.Length];
            for (int index = 0; index < _brawlCount; index++)
            {
                BrawlFrame frame = _brawlFrames[index];
                if (frame.At < from || frame.At > to)
                {
                    continue;
                }

                times.Add(frame.Ms);
                total += frame.Ms;
                main += frame.Main;
                if (BrawlSane(frame.TimedRender))
                {
                    render += frame.TimedRender;
                    timedRender++;
                }

                if (BrawlSane(frame.TimedGpu))
                {
                    gpu += frame.TimedGpu;
                    timedGpu++;
                }

                draws += frame.Draws;
                triangles += frame.Triangles;
                allocated += frame.Allocated;
                maxDraws = Mathf.Max(maxDraws, frame.Draws);
                collections += frame.Collections;
                broken += frame.Broken;
                landed += frame.Landed;
                if (frame.Ms > BrawlBudgetMs)
                {
                    slow++;
                    over += frame.Ms;
                }

                for (int i = 0; i < marks.Length; i++)
                {
                    marks[i] += _brawlMarks[(index * marks.Length) + i];
                }
            }

            if (times.Count == 0)
            {
                Log(BrawlTag + name + ": no frames");
                return;
            }

            times.Sort();
            int count = times.Count;
            string parts = string.Empty;
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] / count >= 0.02)
                {
                    parts += " " + BrawlMarkers[i] + " " + (marks[i] / count).ToString("F2");
                }
            }

            Log(BrawlTag + name + ": " + count + " frames, " + (count / (total / 1000.0)).ToString("F0") + " fps, frame ms p50 " + PerfPercentile(times, 0.5f).ToString("F2") + " p95 "
                + PerfPercentile(times, 0.95f).ToString("F2") + " p99 " + PerfPercentile(times, 0.99f).ToString("F2") + " p99.9 " + PerfPercentile(times, 0.999f).ToString("F2") + " max "
                + times[count - 1].ToString("F2") + "; over " + BrawlBudgetMs.ToString("F1") + " ms: " + slow + " frames (" + (over / total * 100.0).ToString("F2") + "% of the time); main "
                + (main / count).ToString("F2") + " render " + (timedRender > 0 ? (render / timedRender).ToString("F2") : "?") + " gpu " + (timedGpu > 0 ? (gpu / timedGpu).ToString("F2") : "?")
                + "; draws " + (draws / count).ToString("F0") + " (most " + maxDraws + ") tris " + (triangles / count / 1000.0).ToString("F0") + "k alloc " + (allocated / count).ToString("F0")
                + " B/frame, " + collections + " collections; " + broken + " buildings broke, " + landed + " landings; parts (ms):" + parts);
        }

        /// <summary>The slowest frames between two moments, each with what happened on and just before it.</summary>
        void BrawlWorst(float from, float to, int howMany)
        {
            var slowest = new List<int>();
            for (int i = 0; i < _brawlCount; i++)
            {
                if (_brawlFrames[i].At >= from && _brawlFrames[i].At <= to)
                {
                    slowest.Add(i);
                }
            }

            slowest.Sort((a, b) => _brawlFrames[b].Ms.CompareTo(_brawlFrames[a].Ms));
            for (int rank = 0; rank < Mathf.Min(howMany, slowest.Count); rank++)
            {
                int index = slowest[rank];
                BrawlFrame frame = _brawlFrames[index];
                int broken = 0, landed = 0;
                for (int back = index; back >= 0 && back > index - 4; back--)
                {
                    broken += _brawlFrames[back].Broken;
                    landed += _brawlFrames[back].Landed;
                }

                // The engine's own times for a frame are read on the frame after it.
                int after = Mathf.Min(index + 1, _brawlCount - 1);
                BrawlFrame next = _brawlFrames[after];
                string parts = string.Empty;
                for (int i = 0; i < BrawlMarkers.Length; i++)
                {
                    float part = _brawlMarks[(after * BrawlMarkers.Length) + i];
                    if (part >= 0.2f)
                    {
                        parts += " " + BrawlMarkers[i] + " " + part.ToString("F2");
                    }
                }

                Log(BrawlTag + "  slow frame " + (rank + 1) + ": " + frame.Ms.ToString("F2") + " ms at " + (frame.At - from).ToString("F2") + " s; main " + next.Main.ToString("F2") + "; " + broken
                    + " broke and " + landed + " landed on it or the three before; draws " + frame.Draws + ", alloc " + (next.Allocated / 1024f).ToString("F1") + " KB, "
                    + (frame.Collections + next.Collections) + " collections; parts (ms):" + parts);
            }
        }

        /// <summary>Every frame as a line of a table under Logs, to be looked through afterwards.</summary>
        void BrawlWrite(string name, float began)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "perf-brawl-" + name + ".csv");
            var text = new StringBuilder(_brawlCount * 96);
            text.Append("at,ms,main,timed_cpu,timed_main,timed_render,timed_gpu,timed_wait,draws,triangles,allocated,collections,broken,landed");
            foreach (string marker in BrawlMarkers)
            {
                text.Append(',').Append(marker);
            }

            text.Append('\n');
            CultureInfo plain = CultureInfo.InvariantCulture;
            for (int index = 0; index < _brawlCount; index++)
            {
                BrawlFrame frame = _brawlFrames[index];
                text.Append((frame.At - began).ToString("F4", plain)).Append(',').Append(frame.Ms.ToString("F3", plain)).Append(',').Append(frame.Main.ToString("F3", plain)).Append(',')
                    .Append(frame.TimedCpu.ToString("F3", plain)).Append(',').Append(frame.TimedMain.ToString("F3", plain)).Append(',').Append(frame.TimedRender.ToString("F3", plain)).Append(',')
                    .Append(frame.TimedGpu.ToString("F3", plain)).Append(',').Append(frame.TimedWait.ToString("F3", plain)).Append(',').Append(frame.Draws).Append(',').Append(frame.Triangles)
                    .Append(',').Append(frame.Allocated).Append(',').Append(frame.Collections).Append(',').Append(frame.Broken).Append(',').Append(frame.Landed);
                for (int i = 0; i < BrawlMarkers.Length; i++)
                {
                    text.Append(',').Append(_brawlMarks[(index * BrawlMarkers.Length) + i].ToString("F3", plain));
                }

                text.Append('\n');
            }

            try
            {
                File.WriteAllText(path, text.ToString());
                Log(BrawlTag + "every frame (" + _brawlCount + ") is in " + path.Replace('\\', '/'));
            }
            catch (IOException exception)
            {
                Log(BrawlTag + "the table of frames could not be written: " + exception.Message);
            }
        }
    }
}
#endif
