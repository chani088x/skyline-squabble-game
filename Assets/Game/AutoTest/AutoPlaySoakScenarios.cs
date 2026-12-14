#if AUTOTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;

namespace SkylineSquabble.AutoTest
{
    /// <summary>The error record, and a long unattended run that looks for leaks and slow decline (story 029).</summary>
    public sealed partial class AutoPlayDriver
    {
        const int SoakSeed = 20261112;
        const float SoakRoundSeconds = 170f;
        const float SoakShortRoundSeconds = 15f;
        const float Megabyte = 1024f * 1024f;

        /// <summary>How many exceptions the running scenario logs on purpose; any other number fails it.</summary>
        int _expectedExceptions;

        struct SoakSample
        {
            public int Cycle;
            public float Minutes;
            public float TotalMb;
            public float ManagedMb;
            public int GameObjects;
            public int Meshes;
            public int Textures;
            public int Materials;
            public float Fps;
            public float MenuFps;
            public float WorstMs;
            public int Exceptions;
        }

        IEnumerator ErrorLogScenario()
        {
            yield return WaitSeconds(1f);
            ErrorLog errors = AppSession.Current.Errors;
            string path = ErrorLogFile.FilePath;
            Check(errors.ExceptionCount == 0 && !File.Exists(path), "a clean start writes no record");

            // The same fault three times, then an error message.
            _expectedExceptions = 3;
            for (int i = 0; i < 3; i++)
            {
                Debug.LogException(new InvalidOperationException("autotest deliberate fault"));
            }

            Debug.LogError("autotest deliberate error");
            yield return null;
            errors.Flush();
            string text = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            Check(errors.ExceptionCount == 3 && errors.ErrorCount == 1, "three exceptions and one error are counted: " + errors.ExceptionCount + ", " + errors.ErrorCount);
            Check(text.Contains("[Exception]") && text.Contains("autotest deliberate fault") && text.Contains("[Error]") && text.Contains("autotest deliberate error"), "both are in the record file");
            Check(text.Split(new[] { "autotest deliberate fault" }, StringSplitOptions.None).Length == 2 && text.Contains("(repeated 2 more times)"), "the repeated fault is written once with its count");
            Check(text.Contains("[" + Application.version + " " + AppSession.MainScene + "]"), "each entry says the version and the scene");
            Check(text.Contains(nameof(ErrorLogScenario)), "the entry keeps where in the code it happened");

            // An exception thrown from game code: recorded, and the game carries on.
            _expectedExceptions = 4;
            StartCoroutine(ThrowFromGameCode());
            yield return null;
            yield return null;
            Check(errors.ExceptionCount == 4, "an exception thrown from a running script is recorded: " + errors.ExceptionCount);
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "a match still starts after the fault");
            Check(IsFighting, "the game carries on after the fault");

            // A flood of different errors stops being written at the limit.
            for (int i = 0; i < ErrorLog.MaxEntriesPerRun + 50; i++)
            {
                Debug.LogError("autotest flood " + i);
            }

            yield return null;
            errors.Flush();
            text = File.ReadAllText(path);
            Check(errors.EntriesWritten == ErrorLog.MaxEntriesPerRun && text.Contains("no more entries are written this run"), "writing stops at " + ErrorLog.MaxEntriesPerRun + " entries in one run");
            Check(new FileInfo(path).Length <= ErrorLogFile.MaxBytes, "the record stays within its size limit: " + new FileInfo(path).Length + " bytes");
            Check(errors.ExceptionCount == 4, "none of that was an exception");
        }

        /// <summary>
        /// Meant to FAIL: it logs an exception it does not announce, to show that the check at the end of
        /// every scenario catches one. It is run by hand and is not part of the regression list.
        /// </summary>
        IEnumerator ErrorGateScenario()
        {
            yield return WaitSeconds(1f);
            StartCoroutine(ThrowFromGameCode());
            yield return WaitSeconds(0.5f);
            Check(Flow.State == AppState.Menu, "every check the scenario itself makes passes");
        }

        static IEnumerator ThrowFromGameCode()
        {
            yield return null;
            throw new InvalidOperationException("autotest fault inside a running script");
        }

        /// <summary>
        /// Plays unattended for a long time: menu screens, a full round and a short one with random input,
        /// and a visit to the training scene, over and over. Nothing about who wins is checked; the run
        /// is judged on whether anything broke and whether memory, object counts and frame rate held.
        /// </summary>
        IEnumerator SoakScenario()
        {
            float minutes = float.TryParse(Arg("--minutes"), out float wanted) ? wanted : 20f;
            _tolerateTimeouts = true;
            var random = new System.Random(SoakSeed);
            var samples = new List<SoakSample>();
            float started = Time.realtimeSinceStartup;
            int cycle = 0;
            int loads = 0;
            int rounds = 0;
            yield return WaitSeconds(1f);

            while ((Time.realtimeSinceStartup - started) / 60f < minutes)
            {
                cycle++;
                foreach ((string open, string close) in new[] { ("Btn_Settings", "Btn_CloseSettings"), ("Btn_Customize", "Btn_CloseCustomize"), ("Btn_Achievements", "Btn_CloseAchievements") })
                {
                    yield return ClickButton(open);
                    yield return WaitSeconds(0.3f);
                    yield return ClickButton(close);
                    yield return WaitSeconds(0.2f);
                }

                // A full round against the AI, with random input for the player.
                yield return ClickButton("Btn_Single");
                yield return WaitUntil(() => IsFighting, 20f, "the round starts");
                var frames = new int[1];
                var worst = new float[1];
                float fightStarted = Time.realtimeSinceStartup;
                yield return SoakPlay(random, SoakRoundSeconds, frames, worst);
                float fps = frames[0] / Mathf.Max(0.01f, Time.realtimeSinceStartup - fightStarted);
                yield return SoakEndRound(cycle % 2);
                rounds++;

                // A short second round, so the way to the next round and the set score are exercised too.
                yield return NextRound();
                yield return WaitUntil(() => IsFighting, 15f, "the rematch starts");
                yield return SoakPlay(random, SoakShortRoundSeconds, new int[1], new float[1]);
                yield return SoakEndRound((cycle + 1) % 2);
                rounds++;
                yield return ClickButton("Btn_ToMenu");
                yield return WaitUntil(() => Flow.State == AppState.Menu, 8f, "back at the menu");
                yield return WaitSeconds(0.5f);

                // The training scene and back: two scene loads.
                yield return EnterTraining("Btn_Training");
                yield return SoakPlay(random, 8f, new int[1], new float[1]);
                Flow.ReturnToMenu();
                yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the menu scene starts loading");
                yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && !Flow.TrainingScene, 40f, "the menu scene is back");
                yield return WaitSeconds(0.8f);
                loads += 2;

                // Measured at the same place every time: the menu, after unused things have been let go.
                yield return Resources.UnloadUnusedAssets();
                GC.Collect();
                yield return null;

                // Rounds differ, so their frame rates cannot be compared; the idle menu is the same view every time.
                int menuFrames = 0;
                float menuStarted = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - menuStarted < 3f)
                {
                    yield return null;
                    menuFrames++;
                }

                float menuFps = menuFrames / (Time.realtimeSinceStartup - menuStarted);
                var sample = new SoakSample
                {
                    Cycle = cycle,
                    Minutes = (Time.realtimeSinceStartup - started) / 60f,
                    TotalMb = Profiler.GetTotalAllocatedMemoryLong() / Megabyte,
                    ManagedMb = GC.GetTotalMemory(false) / Megabyte,
                    GameObjects = FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                    Meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length,
                    Textures = Resources.FindObjectsOfTypeAll<Texture>().Length,
                    Materials = Resources.FindObjectsOfTypeAll<Material>().Length,
                    Fps = fps,
                    MenuFps = menuFps,
                    WorstMs = worst[0] * 1000f,
                    Exceptions = AppSession.Current.Errors.ExceptionCount
                };
                samples.Add(sample);
                Log("soak cycle " + cycle + " at " + sample.Minutes.ToString("F1") + " min: " + sample.TotalMb.ToString("F0") + " MB used, " + sample.ManagedMb.ToString("F0") + " MB managed, "
                    + sample.GameObjects + " objects, " + sample.Meshes + " meshes, " + sample.Textures + " textures, " + sample.Materials + " materials, "
                    + sample.Fps.ToString("F0") + " fps in the round, " + sample.MenuFps.ToString("F0") + " fps at the menu, worst frame " + sample.WorstMs.ToString("F0") + " ms, " + sample.Exceptions + " exceptions");
            }

            SoakWrite(samples);
            float ran = (Time.realtimeSinceStartup - started) / 60f;
            Check(samples.Count >= 3, "the run got through at least three cycles: " + samples.Count + " in " + ran.ToString("F1") + " min, " + rounds + " rounds, " + loads + " scene loads");
            if (samples.Count < 3)
            {
                yield break;
            }

            // The first cycle warms things up (pools fill, shaders compile), so the second is the baseline.
            SoakSample first = samples[1];
            SoakSample last = samples[samples.Count - 1];
            Check(last.Exceptions == 0, "no exception in " + ran.ToString("F0") + " minutes");
            Check(last.TotalMb <= (first.TotalMb * 1.15f) + 20f, "memory in use did not keep growing: " + first.TotalMb.ToString("F0") + " MB at cycle 2, " + last.TotalMb.ToString("F0") + " MB at cycle " + last.Cycle);
            Check(last.ManagedMb <= (first.ManagedMb * 1.5f) + 10f, "the managed heap did not keep growing: " + first.ManagedMb.ToString("F0") + " MB -> " + last.ManagedMb.ToString("F0") + " MB");
            Check(last.GameObjects <= (first.GameObjects * 1.05f) + 20f, "objects in the menu scene did not pile up: " + first.GameObjects + " -> " + last.GameObjects);
            Check(last.Meshes <= (first.Meshes * 1.1f) + 20f && last.Textures <= (first.Textures * 1.1f) + 20f && last.Materials <= (first.Materials * 1.1f) + 20f,
                "meshes, textures and materials did not pile up: " + first.Meshes + "/" + first.Textures + "/" + first.Materials + " -> " + last.Meshes + "/" + last.Textures + "/" + last.Materials);
            Check(last.MenuFps >= first.MenuFps * 0.8f, "the frame rate at the menu held: " + first.MenuFps.ToString("F0") + " fps at cycle 2, " + last.MenuFps.ToString("F0") + " fps at cycle " + last.Cycle);
            float slowestRound = float.MaxValue;
            float worstFrame = 0f;
            foreach (SoakSample sample in samples)
            {
                slowestRound = Mathf.Min(slowestRound, sample.Fps);
                worstFrame = Mathf.Max(worstFrame, sample.WorstMs);
            }

            Check(slowestRound >= 60f, "every round ran at 60 fps or more on average: slowest " + slowestRound.ToString("F0") + " fps, worst single frame " + worstFrame.ToString("F0") + " ms");
            Check(FindObjectsByType<NetworkManager>(FindObjectsSortMode.None).Length == 1, "there is still one network manager");
            Check(Flow.State == AppState.Menu, "the run ends back at the menu");
        }

        /// <summary>Random movement, jumps, dashes and clicks for a while, or until the round ends.</summary>
        IEnumerator SoakPlay(System.Random random, float seconds, int[] frames, float[] worst)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < deadline && Flow != null && Flow.State == AppState.InSession && Latest.MatchPhase == MatchPhase.Fighting)
            {
                double angle = random.NextDouble() * Math.PI * 2.0;
                HoldMove(new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)));
                int action = random.Next(7);
                SetKey(Key.Space, action == 1);
                SetKey(Key.LeftShift, action == 2);
                if (action == 3 || action == 4)
                {
                    AimAt(Foe.Position);
                }
                else
                {
                    _lookTarget = null;
                }

                SetActionButton(action == 0 || action == 4);
                float until = Time.realtimeSinceStartup + 0.35f + ((float)random.NextDouble() * 0.6f);
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    frames[0]++;
                    worst[0] = Mathf.Max(worst[0], Time.unscaledDeltaTime);
                }

                SetActionButton(false);
                yield return null;
            }

            StopMoving();
            SetKey(Key.Space, false);
            SetKey(Key.LeftShift, false);
            SetActionButton(false);
            _lookTarget = null;
        }

        /// <summary>Makes sure the round is over: if nobody has won yet, the given monster is beaten.</summary>
        IEnumerator SoakEndRound(int loser)
        {
            if (Flow.Session != null && Latest.MatchPhase != MatchPhase.Finished)
            {
                Flow.Session.Simulation.Monsters[loser].Health = 0f;
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 4f, "the round ends");
            yield return WaitSeconds(1.5f);
        }

        void SoakWrite(List<SoakSample> samples)
        {
            if (string.IsNullOrEmpty(_evidenceDirectory))
            {
                return;
            }

            var text = new StringBuilder("cycle,minutes,total_mb,managed_mb,game_objects,meshes,textures,materials,round_fps,menu_fps,worst_frame_ms,exceptions\n");
            foreach (SoakSample sample in samples)
            {
                text.Append(sample.Cycle).Append(',').Append(sample.Minutes.ToString("F2")).Append(',').Append(sample.TotalMb.ToString("F1")).Append(',')
                    .Append(sample.ManagedMb.ToString("F1")).Append(',').Append(sample.GameObjects).Append(',').Append(sample.Meshes).Append(',')
                    .Append(sample.Textures).Append(',').Append(sample.Materials).Append(',').Append(sample.Fps.ToString("F1")).Append(',').Append(sample.MenuFps.ToString("F1")).Append(',')
                    .Append(sample.WorstMs.ToString("F0")).Append(',').Append(sample.Exceptions).Append('\n');
            }

            File.WriteAllText(Path.Combine(_evidenceDirectory, "soak-metrics.csv"), text.ToString());
        }
    }
}
#endif
