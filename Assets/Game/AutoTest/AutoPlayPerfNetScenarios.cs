#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// A room of two measured from both chairs (2026-12-06: frame drops and late input reported by a player who
    /// had joined a room, not opened it). <c>perf-net-host</c> and <c>perf-net-client</c> walk their monsters
    /// round a square for "seconds" and write down how long frames took, how much memory a frame made, how
    /// evenly each monster moved on this screen and, after that, how long a walk, a jump and a slap took from
    /// the key to the picture. They measure; they judge nothing but that the match ran.
    ///
    /// "fps" caps this copy's frame rate (a weak host); "lag" and "jitter" are milliseconds each way on the
    /// client's messages (a relay); "defence=on" brings the tanks, as a player's match has them.
    ///
    /// <c>perf-relay-host</c> and <c>perf-relay-client</c> measure the same in a room opened through the real
    /// lobby and relay (story 117): one opens a room under "name", the other finds it under "host". Each needs
    /// its own "ugsProfile". Last of all both pull buildings up and write down how the pull gauge was drawn.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string PerfTag = "[perf-net] ";
        const float PerfLegSeconds = 2f;
        const int PerfProbeTrials = 5;
        const float PerfProbeTimeout = 2f;

        static readonly Vector2[] PerfLegs = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };

        partial void SelectPerfNet(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "perf-net-host": routine = PerfNetScenario(true); break;
                case "perf-net-client": routine = PerfNetScenario(false); break;
                case "perf-relay-host": routine = PerfRelayScenario(true); break;
                case "perf-relay-client": routine = PerfRelayScenario(false); break;
                case "perf-matrix": routine = PerfMatrixScenario(); break;
                case "perf-brawl": routine = PerfBrawlScenario(); break;
                case "pull-net-host": routine = PullNetScenario(true); break;
                case "pull-net-client": routine = PullNetScenario(false); break;
                case "act-net-host": routine = ActNetScenario(true); break;
                case "act-net-client": routine = ActNetScenario(false); break;
            }
        }

        static float PerfArg(string name, float fallback)
        {
            return float.TryParse(Arg(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) ? parsed : fallback;
        }

        /// <summary>The value below which <paramref name="share"/> of a sorted list lies.</summary>
        static float PerfPercentile(List<float> sorted, float share)
        {
            return sorted.Count == 0 ? 0f : sorted[Mathf.Clamp(Mathf.RoundToInt((sorted.Count - 1) * share), 0, sorted.Count - 1)];
        }

        /// <summary>How evenly something moved: its usual speed, how much the speed changed from one frame to the next, and the frames it stood or leapt.</summary>
        string PerfEvenness(List<float> speeds)
        {
            if (speeds.Count < 10)
            {
                return "too few frames";
            }

            var sorted = new List<float>(speeds);
            sorted.Sort();
            float median = PerfPercentile(sorted, 0.5f);
            var changes = new List<float>(speeds.Count);
            int stalls = 0;
            int leaps = 0;
            for (int i = 1; i < speeds.Count; i++)
            {
                changes.Add(Mathf.Abs(speeds[i] - speeds[i - 1]));
                if (median > 1f && speeds[i - 1] > median * 0.5f && speeds[i] < median * 0.3f)
                {
                    stalls++;
                }
                else if (median > 1f && speeds[i] > median * 2f)
                {
                    leaps++;
                }
            }

            float sum = 0f;
            foreach (float change in changes)
            {
                sum += change;
            }

            changes.Sort();
            return "median " + median.ToString("F1") + " m/s, speed change per frame mean " + (sum / changes.Count).ToString("F2") + " p95 " + PerfPercentile(changes, 0.95f).ToString("F2")
                + " max " + changes[changes.Count - 1].ToString("F1") + " m/s, " + stalls + " stalls, " + leaps + " leaps of " + speeds.Count;
        }

        IEnumerator PerfNetScenario(bool isHost)
        {
            float lag = PerfArg("--lag", 0f) / 1000f;
            float jitter = PerfArg("--jitter", 0f) / 1000f;
            yield return WaitSeconds(1.5f);
            if (isHost)
            {
                Flow.HostOnline();
            }
            else
            {
                yield return JoinByAddress();
                yield return WaitUntil(() => Flow.Session != null, 20f, "joined");
                if (Flow.Session != null)
                {
                    Flow.Session.LagSecondsForTesting = lag;
                    Flow.Session.LagJitterSecondsForTesting = jitter;
                }
            }

            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return PerfNetMeasure(isHost, "this PC, lag " + (lag * 1000f).ToString("F0") + "+" + (jitter * 1000f).ToString("F0") + " ms each way");
        }

        /// <summary>
        /// The same measuring between two players who met in an online room: the lobby and the relay are the real
        /// ones, so the messages go out to the relay's servers and back.
        /// </summary>
        IEnumerator PerfRelayScenario(bool opensRoom)
        {
            string host = Arg("--host") ?? PerfRelayHostName;
            Flow.Settings.PlayerName = Arg("--name") ?? (opensRoom ? host : PerfRelayGuestName);
            yield return WaitSeconds(1.5f);
            yield return OpenRoomList();
            if (opensRoom)
            {
                yield return WaitUntil(() => Flow.RoomsRead || Flow.State != AppState.FindingRooms, 30f, "signed in and the rooms read");
                yield return ClickButton("Btn_Host");
                yield return WaitUntil(() => Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 1, 20f, "the room open online");
                yield return WaitUntil(() => Flow.State != AppState.Room || Flow.Matchmaker.RoomPlayers.Count == 2, 120f, "the second player sits down");
            }
            else
            {
                yield return WaitUntil(() => RoomRowOf(host) >= 0 || Flow.State != AppState.FindingRooms, 90f, "the open room listed");
                yield return WaitSeconds(0.5f);
                int row = RoomRowOf(host);
                Check(row >= 0, "the room to measure in is listed: " + Flow.Notice);
                yield return ClickButton("Btn_Room" + Mathf.Max(row, 0));
                yield return WaitUntil(() => (Flow.State == AppState.Room && Flow.Matchmaker.RoomPlayers.Count == 2) || Flow.State == AppState.Menu, 20f, "in the room");
            }

            yield return WaitSeconds(0.5f);
            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting || Flow.State == AppState.Menu, 120f, "both ready and the match begun");
            Check(IsFighting && Flow.Session != null && Flow.Session.PresentCount == 2, "the two play through the relay: " + Flow.Notice);
            if (!IsFighting || Flow.Session == null)
            {
                yield break;
            }

            yield return PerfNetMeasure(Flow.Session.IsServer, "the relay");
        }

        const string PerfRelayHostName = "RelayHost";
        const string PerfRelayGuestName = "RelayGuest";
        const float PerfRoundTripEverySeconds = 0.5f;

        /// <summary>The transport's own round trip to the host, in milliseconds, as this client last measured it.</summary>
        static float PerfRoundTrip(NetSession session)
        {
            Unity.Netcode.NetworkManager network = session.NetworkManager;
            return network == null ? 0f : network.NetworkConfig.NetworkTransport.GetCurrentRtt(Unity.Netcode.NetworkManager.ServerClientId);
        }

        IEnumerator PerfNetMeasure(bool isHost, string link)
        {
            string who = isHost ? "host" : "client";
            float seconds = PerfArg("--seconds", 30f);
            int cap = Mathf.RoundToInt(PerfArg("--fps", 0f));
            if (Arg("--defence") == "on")
            {
                yield return WaitUntil(() => Flow.Defence.NavMeshReady && Flow.Defence.Deployed, 25f, "the defence force is out");
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = cap > 0 ? cap : -1;
            yield return WaitSeconds(2f);

            NetSession session = Flow.Session;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            var frames = new List<float>(200000);
            var mySpeeds = new List<float>(200000);
            var theirSpeeds = new List<float>(200000);
            var slowest = new List<string>(16);
            ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            double allocatedSum = 0d;
            long allocatedMax = 0L;
            int collectionsBefore = System.GC.CollectionCount(0);
            int starvedBefore = View.StarvedFrames;
            int stepsBefore = session.SimulatedSteps;
            int correctionsBefore = session.CorrectionsForTesting;
            float correctionMetresBefore = session.CorrectionMetresForTesting;
            int notFighting = 0;
            Vector2 myPrevious = View.Monsters[mine].Position;
            Vector2 theirPrevious = View.Monsters[theirs].Position;
            var roundTrips = new List<float>(256);
            float roundTripAt = 0f;
            float started = Time.realtimeSinceStartup;
            int leg = -1;
            while (Time.realtimeSinceStartup - started < seconds)
            {
                float elapsed = Time.realtimeSinceStartup - started;
                if (!isHost && elapsed >= roundTripAt)
                {
                    roundTripAt = elapsed + PerfRoundTripEverySeconds;
                    roundTrips.Add(PerfRoundTrip(session));
                }

                int wanted = Mathf.FloorToInt(elapsed / PerfLegSeconds) % PerfLegs.Length;
                if (wanted != leg)
                {
                    leg = wanted;
                }

                // Held again every frame: the camera turns with the monster, and the keys follow the camera.
                HoldMove(PerfLegs[leg]);
                yield return null;
                float frame = Time.unscaledDeltaTime;
                frames.Add(frame);
                if (frame > 0.025f && slowest.Count < 15)
                {
                    slowest.Add((frame * 1000f).ToString("F0") + " ms at " + elapsed.ToString("F1") + " s");
                }

                if (!IsFighting)
                {
                    notFighting++;
                }

                Vector2 myNow = View.Monsters[mine].Position;
                Vector2 theirNow = View.Monsters[theirs].Position;
                if (frame > 0f)
                {
                    mySpeeds.Add((myNow - myPrevious).magnitude / frame);
                    theirSpeeds.Add((theirNow - theirPrevious).magnitude / frame);
                }

                myPrevious = myNow;
                theirPrevious = theirNow;
                long made = allocated.Valid ? allocated.LastValue : 0L;
                allocatedSum += made;
                allocatedMax = System.Math.Max(allocatedMax, made);
            }

            StopMoving();
            float real = Time.realtimeSinceStartup - started;
            int count = frames.Count;
            var sorted = new List<float>(frames);
            sorted.Sort();
            int over20 = 0;
            int over33 = 0;
            int over50 = 0;
            foreach (float frame in frames)
            {
                over20 += frame > 0.020f ? 1 : 0;
                over33 += frame > 0.0334f ? 1 : 0;
                over50 += frame > 0.050f ? 1 : 0;
            }

            Log(PerfTag + who + " setup: cap " + cap + " fps, over " + link + ", defence " + (Flow.Defence != null && Flow.Defence.Deployed)
                + ", tanks " + View.Latest.TankCount + ", " + Screen.width + "x" + Screen.height + ", quality " + QualitySettings.GetQualityLevel());
            Log(PerfTag + who + " frames: " + count + " in " + real.ToString("F1") + " s, average " + (count / real).ToString("F0") + " fps; frame ms p50 " + (PerfPercentile(sorted, 0.5f) * 1000f).ToString("F1")
                + " p95 " + (PerfPercentile(sorted, 0.95f) * 1000f).ToString("F1") + " p99 " + (PerfPercentile(sorted, 0.99f) * 1000f).ToString("F1") + " worst " + (sorted[count - 1] * 1000f).ToString("F1")
                + "; over 20 ms " + over20 + ", over 33 ms " + over33 + ", over 50 ms " + over50 + "; not fighting " + notFighting);
            Log(PerfTag + who + " slow frames: " + (slowest.Count == 0 ? "none over 25 ms" : string.Join(", ", slowest)));
            Log(PerfTag + who + " memory: " + (allocatedSum / count).ToString("F0") + " bytes a frame, most " + allocatedMax + ", collections " + (System.GC.CollectionCount(0) - collectionsBefore));
            allocated.Dispose();
            Log(PerfTag + who + " my monster: " + PerfEvenness(mySpeeds));
            Log(PerfTag + who + " their monster: " + PerfEvenness(theirSpeeds));
            if (isHost)
            {
                Log(PerfTag + who + " rules: " + (session.SimulatedSteps - stepsBefore) + " steps in " + count + " frames");
            }
            else
            {
                int corrections = session.CorrectionsForTesting - correctionsBefore;
                Log(PerfTag + who + " states: draw delay " + (View.DrawDelay * 1000d).ToString("F0") + " ms, arrival jitter " + (View.ArrivalJitter * 1000d).ToString("F1") + " ms, starved frames " + (View.StarvedFrames - starvedBefore)
                    + ", states measured " + corrections + ", error mean " + (corrections > 0 ? (session.CorrectionMetresForTesting - correctionMetresBefore) / corrections : 0f).ToString("F3") + " m, largest " + session.LargestCorrectionForTesting.ToString("F2")
                    + " m, snaps " + session.SnapsForTesting + ", refused " + session.RefusedFromHost);
                roundTrips.Sort();
                Log(PerfTag + who + " link: transport round trip median " + PerfPercentile(roundTrips, 0.5f).ToString("F0") + " ms, p95 " + PerfPercentile(roundTrips, 0.95f).ToString("F0")
                    + " ms, most " + (roundTrips.Count == 0 ? 0f : roundTrips[roundTrips.Count - 1]).ToString("F0") + " ms (" + roundTrips.Count + " readings)");
            }

            Check(count > 0 && session != null, "the match ran while it was measured: " + count + " frames");

            // From the key to the picture: a walk, a jump and the swing of a slap (foreseen on a client), and the slap itself (the host's to decide).
            yield return WaitSeconds(1f);
            if (IsFighting)
            {
                yield return PerfProbe(who, "walk", () => SetKey(Key.D, true), () => SetKey(Key.D, false), mine, ProbeKind.Walk);
                yield return PerfProbe(who, "jump", () => SetKey(Key.Space, true), () => SetKey(Key.Space, false), mine, ProbeKind.Jump);
                yield return PerfProbe(who, "slap swing", () => SetSlapButton(true), () => SetSlapButton(false), mine, ProbeKind.Swing);
                yield return PerfProbe(who, "slap decided by the host", () => SetSlapButton(true), () => SetSlapButton(false), mine, ProbeKind.Slap);
            }
            else
            {
                Log(PerfTag + who + " probes skipped: the round was over");
            }

            yield return PerfGrabProbe(who);

            // The host stays while the client, which began a moment later and may have walked further, finishes.
            yield return WaitSeconds(isHost ? PerfHostStaysSeconds : 0.5f);
        }

        const float PerfHostStaysSeconds = 25f;
        const int PerfGrabTrials = 3;
        const float PerfGrabTimeout = 6f;

        /// <summary>
        /// The pull gauge as this screen draws it (story 117): how long from the key to the ring, and how evenly
        /// the ring fills from one frame to the next. A frame on which the ring stood still while the pull went on
        /// is a "held" frame; an even gauge has none, and its fill rate changes little from frame to frame.
        /// </summary>
        IEnumerator PerfGrabProbe(string who)
        {
            Image ring = FindGrabRing();
            if (ring == null)
            {
                Log(PerfTag + who + " pull gauge: no ring on the screen");
                yield break;
            }

            float keySum = 0f;
            float keyMost = 0f;
            int keyed = 0;
            int filling = 0;
            int held = 0;
            int lifted = 0;
            float filled = 0f;
            float fillSeconds = 0f;
            float largestStep = 0f;
            float changeSum = 0f;
            int changes = 0;
            int back = 0;
            int full = 0;
            float fullSeconds = 0f;
            float handSum = 0f;
            int handed = 0;
            for (int trial = 0; trial < PerfGrabTrials && IsFighting; trial++)
            {
                int building = NearestStanding();
                if (building < 0)
                {
                    break;
                }

                yield return WalkBeside(building);
                if (!IsFighting)
                {
                    break;
                }

                float pressed = Time.realtimeSinceStartup;
                SetActionButton(true);
                bool shown = false;
                bool inHand = false;
                float last = 0f;
                float lastRate = -1f;
                while (Time.realtimeSinceStartup - pressed < PerfGrabTimeout && IsFighting)
                {
                    yield return null;
                    if (!inHand && Me.Held != MonsterState.NoBuilding)
                    {
                        // The host's own word that the building is in the hand: the whole pull, from the key.
                        inHand = true;
                        handSum += Time.realtimeSinceStartup - pressed;
                        handed++;
                    }

                    bool active = ring.gameObject.activeInHierarchy;
                    if (!active)
                    {
                        if (shown)
                        {
                            break;
                        }

                        continue;
                    }

                    if (!shown)
                    {
                        shown = true;
                        float took = Time.realtimeSinceStartup - pressed;
                        keySum += took;
                        keyMost = Mathf.Max(keyMost, took);
                        keyed++;
                        last = ring.fillAmount;
                        continue;
                    }

                    float frame = Time.unscaledDeltaTime;
                    float step = ring.fillAmount - last;
                    last = ring.fillAmount;
                    if (frame <= 0f)
                    {
                        continue;
                    }

                    if (last >= PullRingFull)
                    {
                        // Full: a client that foresees its pull waits here for the host to hand the building over.
                        full++;
                        fullSeconds += frame;
                        continue;
                    }

                    if (step < 0f)
                    {
                        back++;
                        continue;
                    }

                    filling++;
                    held += step <= 0f ? 1 : 0;
                    filled += step;
                    fillSeconds += frame;
                    largestStep = Mathf.Max(largestStep, step);
                    float rate = step / frame;
                    if (lastRate >= 0f)
                    {
                        changeSum += Mathf.Abs(rate - lastRate);
                        changes++;
                    }

                    lastRate = rate;
                }

                SetActionButton(false);
                yield return WaitSeconds(0.8f);
                if (Me.Held != MonsterState.NoBuilding)
                {
                    lifted++;
                    yield return PulseLeftMouse();
                    yield return WaitUntil(() => Me.Held == MonsterState.NoBuilding || !IsFighting, 5f, "the pulled building thrown away");
                    yield return WaitSeconds(1f);
                }
            }

            float meanRate = fillSeconds > 0f ? filled / fillSeconds : 0f;
            Log(PerfTag + who + " pull gauge from key to ring: " + (keyed == 0 ? "never shown" : "mean " + (keySum / keyed * 1000f).ToString("F0") + " ms, most " + (keyMost * 1000f).ToString("F0") + " ms") + " (" + keyed + " of " + PerfGrabTrials + ", " + lifted + " lifted)");
            Log(PerfTag + who + " pull gauge fill: " + filling + " frames, held still on " + held + " (" + (filling > 0 ? held * 100f / filling : 0f).ToString("F0") + "%), mean rate " + meanRate.ToString("F2")
                + " of the ring a second, rate change from frame to frame " + (meanRate > 0f && changes > 0 ? changeSum / changes / meanRate * 100f : 0f).ToString("F0") + "% of that, largest step " + (largestStep * 100f).ToString("F1") + "% of the ring"
                + "; went back on " + back + ", full and waiting on " + full + " (" + (keyed > 0 ? fullSeconds / keyed * 1000f : 0f).ToString("F0") + " ms a pull)");
            Log(PerfTag + who + " pull from key to in hand: " + (handed == 0 ? "never" : "mean " + (handSum / handed * 1000f).ToString("F0") + " ms") + " (" + handed + " of " + PerfGrabTrials + ")");
        }

        enum ProbeKind
        {
            Walk,
            Jump,
            Slap,
            Swing
        }

        int _perfSlapsSeen;
        int _perfSlapSlot;

        void PerfCountSlap(SimEvent simEvent)
        {
            if ((simEvent.Kind == SimEventKind.Slapped || simEvent.Kind == SimEventKind.SlapMissed) && simEvent.Monster == _perfSlapSlot)
            {
                _perfSlapsSeen++;
            }
        }

        IEnumerator PerfProbe(string who, string label, System.Action press, System.Action release, int mine, ProbeKind kind)
        {
            float sum = 0f;
            float most = 0f;
            int answered = 0;
            _perfSlapSlot = mine;
            View.EventRaised += PerfCountSlap;
            for (int trial = 0; trial < PerfProbeTrials; trial++)
            {
                yield return WaitSeconds(1.6f);
                Vector2 rest = View.Monsters[mine].Position;
                int slapsBefore = _perfSlapsSeen;
                int swingsBefore = View.Monsters[mine].ActionCount;
                float pressed = Time.realtimeSinceStartup;
                press();
                bool seen = false;
                while (!seen && Time.realtimeSinceStartup - pressed < PerfProbeTimeout)
                {
                    yield return null;
                    seen = kind == ProbeKind.Walk ? (View.Monsters[mine].Position - rest).magnitude > 0.02f
                        : kind == ProbeKind.Jump ? View.Monsters[mine].Height > 0.01f
                        : kind == ProbeKind.Swing ? View.Monsters[mine].ActionCount > swingsBefore
                        : _perfSlapsSeen > slapsBefore;
                }

                float took = Time.realtimeSinceStartup - pressed;
                release();
                if (seen)
                {
                    answered++;
                    sum += took;
                    most = Mathf.Max(most, took);
                }
            }

            View.EventRaised -= PerfCountSlap;
            Log(PerfTag + who + " " + label + " from key to picture: " + (answered == 0 ? "never seen" : "mean " + (sum / answered * 1000f).ToString("F0") + " ms, most " + (most * 1000f).ToString("F0") + " ms") + " (" + answered + " of " + PerfProbeTrials + ")");
        }
    }
}
#endif
