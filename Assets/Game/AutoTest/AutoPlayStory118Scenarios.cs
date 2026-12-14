#if AUTOTEST
using System;
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 118: the menu's scene holds no city; a round's map is its own scene, loaded for every round behind the
    /// loading screen and let go after it, and in a room the round begins once every machine has loaded it.
    /// "map-load" measures (memory, and the way into a round); "map-screens" looks at one window through a set;
    /// "map-gate-host" and "map-gate-client" are a room of two to four, where a slow machine is waited for
    /// ("mapDelay", seconds) or, past the host's limit ("mapWait", seconds), is not.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string MapTag = "[map-load] ";

        /// <summary>The textures there when the menu was last sampled, by instance.</summary>
        System.Collections.Generic.Dictionary<int, string> _menuTextures;
        const string GateTag = "[map-gate] ";

        const float Megabytes = 1024f * 1024f;

        /// <summary>How close to a slow machine's delay the host's wait must come, in seconds.</summary>
        const float GateTolerance = 0.7f;

        /// <summary>The part of the countdown that must still be left when the loading screen has lifted.</summary>
        const float CountdownSeenShare = 0.5f;

        void SelectStory118(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "map-load": routine = MapLoadScenario(); break;
                case "map-screens": routine = MapScreensScenario(); break;
                case "map-gate-host": routine = MapGateScenario(true); break;
                case "map-gate-client": routine = MapGateScenario(false); break;
            }
        }

        /// <summary>
        /// For a scenario that looks at the city without playing a round on it: the menu's scene holds none (story
        /// 118), so one is loaded for it, as the opening's is. A round started afterwards loads its own afresh.
        /// </summary>
        IEnumerator ShowCityInMenu()
        {
            Flow.ShowMapForTesting = true;
            yield return WaitUntil(() => View.HasMap && !AppSession.Current.Covered, 40f, "the city is loaded for the scenario");
            yield return WaitSeconds(0.3f);
        }

        /// <summary>How many cities stand in the loaded scenes, on or off.</summary>
        static int CitiesLoaded()
        {
            return FindObjectsByType<CityRuntime>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }

        /// <summary>True while the map's scene is among the loaded ones.</summary>
        bool MapSceneLoaded()
        {
            return SceneManager.GetSceneByName(Flow.Config.ActiveMap.SceneName).isLoaded;
        }

        /// <summary>
        /// Story 118, "map-load": what the menu and a match hold in memory, and how long the way into a round takes:
        /// the first of a match, the next of a set, and one asked for with the rematch button. The same run before
        /// and after the map is loaded for each round, so the two can be set side by side. "trips" plays that many
        /// matches in all and samples the menu after each.
        /// </summary>
        IEnumerator MapLoadScenario()
        {
            yield return WaitSeconds(2f);
            AppSession app = AppSession.Current;
            Log(MapTag + "the scene came up in " + app.LastLoadSeconds.ToString("F2") + " s (scene load " + app.LoadCount + ")");
            yield return MapSample("menu, before a match");

            Flow.AiCreated += brain => brain.Passive = true;
            float asked = Time.realtimeSinceStartup;
            Flow.StartSingle();
            yield return MapWaitForRound(asked, "match start: asked");
            yield return WaitUntil(() => IsFighting, 15f, "the first round is on");
            if (!IsFighting)
            {
                yield break;
            }

            yield return WaitSeconds(1f);
            yield return MapSample("in the match, first round");

            // The next round of the set comes by itself, after the results have been up for their time.
            yield return MapEndRound();
            float finished = Time.realtimeSinceStartup;
            Log(MapTag + "the results stay up for " + Flow.Config.NextRoundDelaySeconds.ToString("F1") + " s before the next round");
            yield return MapWaitForRound(finished, "next round: the round before it ended");
            yield return WaitUntil(() => IsFighting, 15f, "the second round is on");
            yield return WaitSeconds(1f);
            yield return MapSample("in the match, second round");

            // The set is decided: the next one is asked for with the button.
            yield return MapEndRound();
            yield return WaitSeconds(1.5f);
            Check(!NextRoundCounting, "the set is decided after " + Flow.Config.RoundsToWinSet + " rounds won");
            asked = Time.realtimeSinceStartup;
            yield return ClickButton("Btn_Rematch");
            yield return MapWaitForRound(asked, "rematch: asked");
            yield return WaitUntil(() => IsFighting, 15f, "the rematch is on");
            yield return WaitSeconds(1f);
            yield return MapSample("in the match, after the rematch");

            asked = Time.realtimeSinceStartup;
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow != null && Flow.State == AppState.Menu && !AppSession.Current.IsLoading, 30f, "back at the menu");
            Log(MapTag + "back to the menu: " + (Time.realtimeSinceStartup - asked).ToString("F2") + " s");
            yield return WaitSeconds(1.5f);
            yield return MapSample("menu, after the match");

            // With "trips": more matches, each left after a second of play. What the menu holds after each one
            // says whether a match leaves something behind every time, or only what the first one made.
            int trips = Mathf.RoundToInt(PerfArg("--trips", 1f));
            for (int trip = 2; trip <= trips; trip++)
            {
                asked = Time.realtimeSinceStartup;
                Flow.StartSingle();
                yield return MapWaitForRound(asked, "match " + trip + ": asked");
                yield return WaitUntil(() => IsFighting, 15f, "match " + trip + " is on");
                yield return WaitSeconds(1f);
                Flow.ReturnToMenu();
                yield return WaitUntil(() => Flow != null && Flow.State == AppState.Menu && !AppSession.Current.IsLoading, 30f, "back at the menu after match " + trip);
                yield return WaitSeconds(1.5f);
                yield return MapSample("menu, after match " + trip);
            }
        }

        /// <summary>The computer's monster falls, and the round ends.</summary>
        IEnumerator MapEndRound()
        {
            int foe = 1 - View.LocalSlot;
            if (Flow.Session != null && Latest.MatchPhase != MatchPhase.Finished)
            {
                Flow.Session.Simulation.Monsters[foe].Health = 0f;
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 6f, "the round ends");
        }

        /// <summary>
        /// Waits for a round's countdown and says how long it took to come, and how long until nothing covered the
        /// screen any more.
        /// </summary>
        IEnumerator MapWaitForRound(float since, string what)
        {
            AppSession app = AppSession.Current;
            int loadsBefore = app.LoadCount;
            int mapsBefore = Flow.Maps != null ? Flow.Maps.LoadCount : 0;
            float limit = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < limit && !(Flow != null && View != null && View.InSession && View.HasSnapshot && Latest.MatchPhase == MatchPhase.Countdown))
            {
                yield return null;
            }

            float counting = Time.realtimeSinceStartup - since;
            while (Time.realtimeSinceStartup < limit && (app.IsLoading || app.Covered))
            {
                yield return null;
            }

            float uncovered = Time.realtimeSinceStartup - since;
            bool came = Flow != null && View != null && View.InSession && (Latest.MatchPhase == MatchPhase.Countdown || Latest.MatchPhase == MatchPhase.Fighting);
            Check(came, what + ", and the countdown came");
            string maps = Flow.Maps != null
                ? ", map loads on the way " + (Flow.Maps.LoadCount - mapsBefore) + " (the map took " + Flow.Maps.LastLoadSeconds.ToString("F2") + " s from asked to ready)"
                : string.Empty;
            Log(MapTag + what + " to the countdown " + counting.ToString("F2") + " s, to an uncovered screen " + uncovered.ToString("F2") + " s, scene loads on the way " + (app.LoadCount - loadsBefore) + maps);
        }

        /// <summary>What is in memory now, after everything unused has been let go.</summary>
        IEnumerator MapSample(string label)
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return null;
            yield return null;

            long meshBytes = 0L;
            Mesh[] meshes = Resources.FindObjectsOfTypeAll<Mesh>();
            foreach (Mesh mesh in meshes)
            {
                meshBytes += Profiler.GetRuntimeMemorySizeLong(mesh);
            }

            long textureBytes = 0L;
            Texture[] textures = Resources.FindObjectsOfTypeAll<Texture>();
            bool menu = label.StartsWith("menu", StringComparison.Ordinal);
            var seen = new System.Collections.Generic.Dictionary<int, string>();
            foreach (Texture texture in textures)
            {
                long bytes = Profiler.GetRuntimeMemorySizeLong(texture);
                textureBytes += bytes;
                seen[texture.GetInstanceID()] = texture.GetType().Name + " \"" + texture.name + "\" " + texture.width + "x" + texture.height + " " + texture.graphicsFormat + ", " + (bytes / Megabytes).ToString("F2") + " MB";
            }

            if (menu)
            {
                // In the menu: what has come and gone since the menu was last looked at, by name.
                if (_menuTextures != null)
                {
                    foreach (var texture in seen)
                    {
                        if (!_menuTextures.ContainsKey(texture.Key))
                        {
                            Log(MapTag + "  texture new since the last look at the menu: " + texture.Value);
                        }
                    }

                    foreach (var texture in _menuTextures)
                    {
                        if (!seen.ContainsKey(texture.Key))
                        {
                            Log(MapTag + "  texture gone since the last look at the menu: " + texture.Value);
                        }
                    }
                }

                _menuTextures = seen;
            }

            int objects = FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int colliders = FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int materials = Resources.FindObjectsOfTypeAll<Material>().Length;
            Log(MapTag + label + ": " + (Profiler.GetTotalAllocatedMemoryLong() / Megabytes).ToString("F0") + " MB used by Unity, "
                + (Profiler.GetTotalReservedMemoryLong() / Megabytes).ToString("F0") + " MB reserved, "
                + (GC.GetTotalMemory(false) / Megabytes).ToString("F0") + " MB managed, "
                + (Profiler.GetAllocatedMemoryForGraphicsDriver() / Megabytes).ToString("F0") + " MB graphics; "
                + objects + " objects, " + renderers + " renderers, " + colliders + " colliders, "
                + meshes.Length + " meshes (" + (meshBytes / Megabytes).ToString("F1") + " MB), "
                + textures.Length + " textures (" + (textureBytes / Megabytes).ToString("F1") + " MB), " + materials + " materials");
        }

        /// <summary>
        /// "map-screens": one window through a set. The menu and its pages stand over the lobby's stage with no
        /// city loaded; each round (the first, the set's next, the rematch) comes through the loading screen with a
        /// city made anew; the countdown is seen once the screen has lifted; and the menu after it has none again.
        /// </summary>
        IEnumerator MapScreensScenario()
        {
            yield return WaitSeconds(1.5f);
            MapLoader maps = Flow.Maps;
            Check(maps != null, "the menu's scene has a map loader");
            if (maps == null)
            {
                yield break;
            }

            if (Flow.TitleShowing)
            {
                // The title stands over the opening's last scene, which has the city (story 130); the menu has none.
                yield return WaitUntil(() => Ui.TitleOpen && !AppSession.Current.Covered, TitleSceneSeconds, "the title's scene");
                Check(View.HasMap && maps.Loaded == MapLoader.Show, "the title has the opening's city behind it");
                yield return Screenshot("01-title");
                Flow.DismissTitle();
                yield return WaitSeconds(0.8f);
            }

            CheckNoCity("the menu's home");
            Check(IsShown("Stage_Picture"), "home shows the monster on its podium");
            yield return Screenshot("02-home");
            yield return ClickButton("Btn_ModeChip");
            yield return WaitSeconds(0.6f);
            CheckNoCity("the mode cards");
            yield return Screenshot("03-modes");
            yield return ClickButton("Btn_ModesBack");
            yield return WaitSeconds(0.4f);

            // The first round: asked for, the loading screen comes up over the menu's stage, and the round's
            // screens stay away until the map stands.
            Flow.AiCreated += brain => brain.Passive = true;
            AppSession app = AppSession.Current;
            int covers = app.CoverCount;
            Flow.StartSingle();
            yield return WaitUntil(() => app.ScreenHidden, 5f, "the loading screen is up for the first round");
            Check(app.Covered && app.CoverCount == covers + 1 && !IsShown("Hud") && !IsShown("Result") && !IsShown("Menu"), "behind it neither the menu nor the round's screens show");
            yield return Screenshot("04-loading-first-round");
            yield return MapRoundComes(maps, 1, "the first round");
            CityRuntime first = View.City;
            yield return Screenshot("05-countdown");
            yield return WaitUntil(() => IsFighting, 15f, "the first round is on");
            yield return WaitSeconds(0.5f);
            yield return Screenshot("06-first-round");

            // The set's next round: the result stays its time, then the loading screen, and a city made anew.
            yield return MapEndRound();
            yield return WaitSeconds(1f);
            Check(IsShown("Result") && !app.Covered && View.City == first, "the result stands over the city the round was played on");
            yield return WaitUntil(() => app.ScreenHidden, Flow.Config.NextRoundDelaySeconds + 5f, "the loading screen is up for the next round");
            yield return Screenshot("07-loading-next-round");
            yield return MapRoundComes(maps, 2, "the set's next round");
            Check(first == null && View.City != null, "the city of the round before is gone, and this is another");
            CityRuntime second = View.City;
            yield return WaitUntil(() => IsFighting, 15f, "the second round is on");

            // The set is decided: the rematch button, and a third city.
            yield return MapEndRound();
            yield return WaitSeconds(1.5f);
            Check(!NextRoundCounting && !app.Covered && maps.LoadCount == 2, "a decided set waits for the button, with no map loaded meanwhile");
            yield return ClickButton("Btn_Rematch");
            yield return WaitUntil(() => app.ScreenHidden, 5f, "the loading screen is up for the rematch");
            yield return MapRoundComes(maps, 3, "the rematch");
            Check(second == null && View.City != null, "the rematch has a city of its own too");
            yield return WaitUntil(() => IsFighting, 15f, "the rematch is on");

            // Back to the menu: the map goes at once, with no loading screen.
            covers = app.CoverCount;
            Flow.ReturnToMenu();
            yield return null;
            yield return null;
            Check(!View.HasMap && Flow.State == AppState.Menu, "leaving the game lets the map go in the same moment");
            yield return WaitSeconds(1.5f);
            Check(app.CoverCount == covers && !app.Covered, "and needs no loading screen");
            Check(maps.UnloadCount == 3 && maps.Loaded == MapLoader.None && !maps.Busy, "every map loaded was let go: " + maps.UnloadCount);
            CheckNoCity("the menu after the game");
            Check(IsShown("Menu"), "the menu is back");
            yield return Screenshot("08-menu-after");
        }

        /// <summary>No city in memory, no map scene loaded, and the lobby's stage behind the screen.</summary>
        void CheckNoCity(string where)
        {
            Check(!View.HasMap && CitiesLoaded() == 0 && !MapSceneLoaded(), where + ": no city is loaded (" + CitiesLoaded() + " cities, " + SceneManager.sceneCount + " scenes)");
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage && View.Stage != null && View.Stage.gameObject.activeInHierarchy, where + ": the lobby's stage is behind it: " + View.CameraRig.CurrentShot);
        }

        /// <summary>
        /// A round's countdown comes behind the loading screen, with the map loaded for the
        /// <paramref name="load"/>th time, and most of the countdown is still to run once the screen has lifted.
        /// </summary>
        IEnumerator MapRoundComes(MapLoader maps, int load, string what)
        {
            AppSession app = AppSession.Current;
            // The screens follow the map in their own next update, so one frame of overlap is not a screen shown; and
            // none of it is seen unless the loading screen is not fully up.
            int awayFrames = 0;
            int longestAway = 0;
            bool seenWhileAway = false;
            float limit = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < limit && !(View.MatchShown && Latest.MatchPhase == MatchPhase.Countdown && !app.Covered))
            {
                bool away = !View.HasMap && (IsShown("Hud") || IsShown("Result") || IsShown("ResultDetails"));
                awayFrames = away ? awayFrames + 1 : 0;
                longestAway = Mathf.Max(longestAway, awayFrames);
                seenWhileAway |= away && !app.ScreenHidden;
                yield return null;
            }

            bool counting = View.MatchShown && Latest.MatchPhase == MatchPhase.Countdown;
            Check(counting && !app.Covered, what + ": the countdown is on a clear screen");
            Check(longestAway <= 1 && !seenWhileAway, what + ": no screen of a round showed while its map was away (" + longestAway + " frames behind the loading screen)");
            Check(maps.LoadCount == load && maps.Loaded == Flow.Session.LoadSerial && Flow.Session.LoadSerial == load, what + ": the map was loaded for it (load " + maps.LoadCount + ", the room's number " + Flow.Session.LoadSerial + ")");
            Check(CitiesLoaded() == 1 && MapSceneLoaded(), what + ": one city stands, in the map's scene: " + CitiesLoaded());
            float left = counting ? Latest.PhaseTimer : 0f;
            Check(left >= Flow.Config.CountdownSeconds * CountdownSeenShare, what + ": the countdown is seen, " + left.ToString("F2") + " s of " + Flow.Config.CountdownSeconds.ToString("F1") + " left when the screen lifted");
            Log(MapTag + what + ": map ready " + maps.LastLoadSeconds.ToString("F2") + " s after it was asked for, screen clear after " + maps.LastCoveredSeconds.ToString("F2") + " s");
        }

        /// <summary>
        /// "map-gate-host" and "map-gate-client": a room on this machine's port, of "players" (2 to 4). A client with
        /// "mapDelay" is a slow machine: it says it has the map that many seconds late; every window is told the
        /// slowest one's delay with "slowest". The host waits for it, so every window's countdown begins after the
        /// slowest has loaded; with the host's "mapWait" shorter than that, the host begins without it and the slow
        /// one joins the round when it is done. Twice: the first round, and the set's next.
        /// </summary>
        IEnumerator MapGateScenario(bool hosts)
        {
            int players = Mathf.Clamp(Mathf.RoundToInt(PerfArg("--players", 2f)), 2, GameSimulation.MaxPlayers);
            float delay = PerfArg("--mapDelay", 0f);
            float slowest = PerfArg("--slowest", delay);
            float wait = PerfArg("--mapWait", 0f);
            if (wait > 0f)
            {
                Flow.Config.MapLoadWaitSeconds = wait;
            }

            GameFlow.MapLoadDelayForTesting = delay;
            bool timesOut = wait > 0f && slowest > wait;
            yield return WaitSeconds(1.5f);
            if (hosts)
            {
                yield return ClickButton("Btn_Host");
                yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "the room is open");
                yield return WaitUntil(() => Flow.Session.PresentCount == players, 60f, players + " in the room");
                Flow.SetRoomSize(players);
                yield return WaitSeconds(0.5f);
                CheckNoCity("the room");
                yield return Screenshot("01-room");
                if (!Flow.Session.LocalReady)
                {
                    yield return ClickButton("Btn_Ready");
                }
            }
            else
            {
                yield return JoinByAddress();
                yield return WaitUntil(() => Flow.State == AppState.Lobby && Flow.Session != null && Flow.Session.LocalSlot >= 0, 30f, "in the room");
                yield return WaitSeconds(1f);
                CheckNoCity("the room");
                if (!Flow.Session.LocalReady)
                {
                    yield return ClickButton("Btn_Ready");
                }
            }

            yield return MapGateRound(hosts, 1, delay, slowest, timesOut);
            yield return WaitUntil(() => IsFighting, 30f, "the first round is on");
            if (!IsFighting)
            {
                yield break;
            }

            // With a machine left behind, the host knocks a small building down before that machine is in: it must
            // find the building gone when its own map is ready, though it had no map when the word came.
            int broken = FirstShellBreakable();
            if (timesOut && hosts)
            {
                Check(Flow.Session.Simulation.BreakByShell(broken), "host: building " + broken + " is knocked down while the slow machine still loads");
            }

            yield return WaitSeconds(1f);
            if (timesOut && !hosts)
            {
                BuildingView gone = View.BuildingAt(broken);
                BuildingView kept = View.BuildingAt(NextShellBreakable(broken));
                Check(!View.IsStanding(broken) && gone != null && !gone.Hitbox.enabled,
                    "client: the building knocked down before this machine was in is gone here too (building " + broken + ")");
                Check(kept != null && kept.Hitbox.enabled, "client: a building nobody touched stands");
            }

            yield return Screenshot(hosts ? "03-host-first-round" : "03-client" + (Arg("--tag") ?? string.Empty) + "-first-round");
            if (timesOut && hosts)
            {
                // The round stays on until the slow machine has been in it for a while.
                yield return WaitSeconds(slowest + SlowMachineSeconds);
            }

            // The host ends the round: every monster but its own falls. One win leaves the set open.
            if (hosts)
            {
                GameSimulation sim = Flow.Session.Simulation;
                for (int slot = 0; slot < sim.PlayerCount; slot++)
                {
                    if (slot != View.LocalSlot)
                    {
                        sim.Monsters[slot].Health = 0f;
                    }
                }
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 20f, "the round ends");
            yield return MapGateRound(hosts, 2, delay, slowest, timesOut);
            yield return WaitUntil(() => IsFighting, 30f, "the second round is on");
            Check(View.HasMap && CitiesLoaded() == 1, "one city stands for the second round");
            yield return WaitSeconds(hosts ? 3f + (timesOut ? slowest + SlowMachineSeconds : 0f) : 1.5f);
        }

        /// <summary>How long the host's window stays in a round past the slow machine's delay, so that machine is seen in it.</summary>
        const float SlowMachineSeconds = 5f;

        /// <summary>The first building a shell can knock down: the same one in every window, as the layout is.</summary>
        int FirstShellBreakable()
        {
            return NextShellBreakable(-1);
        }

        int NextShellBreakable(int after)
        {
            BuildingPlacement[] layout = Flow.Config.BuildLayout();
            for (int i = after + 1; i < layout.Length; i++)
            {
                if (layout[i].Size != BuildingSize.Huge && layout[i].Size <= Flow.Config.ShellBreakMaxSize)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// One round's way in, as this window sees it: the room asks for load <paramref name="load"/>, this machine
        /// loads it and says so, and the countdown begins only when the host has heard from everyone, or has
        /// waited its limit.
        /// </summary>
        IEnumerator MapGateRound(bool hosts, int load, float delay, float slowest, bool timesOut)
        {
            AppSession app = AppSession.Current;
            MapLoader maps = Flow.Maps;
            string who = hosts ? "host" : "client" + (Arg("--tag") ?? string.Empty);
            yield return WaitUntil(() => Flow.Session != null && Flow.Session.Stage == SessionStage.Match && Flow.Session.LoadSerial == load, 40f, who + ": the room asks for load " + load);
            if (Flow.Session == null || Flow.Session.LoadSerial != load)
            {
                yield break;
            }

            float asked = Time.realtimeSinceStartup;
            float loaded = -1f;
            float begun = -1f;
            float counting = -1f;
            float countedWhileWaiting = 0f;
            bool clearWhileWaiting = false;
            bool shotTaken = false;
            float limit = asked + 60f;
            while (Time.realtimeSinceStartup < limit && Flow.Session != null)
            {
                float now = Time.realtimeSinceStartup - asked;
                bool gate = Flow.Session.GateOpen;
                bool round = View.HasSnapshot && (Latest.MatchPhase == MatchPhase.Countdown || Latest.MatchPhase == MatchPhase.Fighting);
                if (loaded < 0f && maps.Loaded == load)
                {
                    loaded = now;
                }

                if (begun < 0f && !gate)
                {
                    begun = now;
                }

                if (gate)
                {
                    // While the host waits, no window counts down and none shows the round. (The word that the wait
                    // is over and the round's first state come by two roads, so a frame or two may overlap.)
                    countedWhileWaiting += round ? Time.unscaledDeltaTime : 0f;
                    clearWhileWaiting |= loaded >= 0f && now > loaded + 0.3f && !app.ScreenHidden;
                    if (!shotTaken && loaded >= 0f && now > loaded + 0.5f)
                    {
                        shotTaken = true;
                        yield return Screenshot("02-" + who + "-waits-load" + load);
                    }
                }

                if (round && !app.Covered && View.MatchShown)
                {
                    counting = now;
                    break;
                }

                yield return null;
            }

            Check(loaded >= 0f && counting >= 0f, who + ": load " + load + " was loaded and its round came");
            Log(GateTag + who + ", load " + load + ": own map ready " + loaded.ToString("F2") + " s after the room asked, the host began the round at " + begun.ToString("F2")
                + " s, the round on a clear screen at " + counting.ToString("F2") + " s"
                + (hosts ? "; the host waited " + Flow.Session.LastGateSeconds.ToString("F2") + " s, by its limit: " + Flow.Session.LastGateTimedOut : string.Empty));
            Check(countedWhileWaiting < 0.3f, who + ": no countdown ran while the host waited for the maps: " + countedWhileWaiting.ToString("F2") + " s");
            Check(maps.LoadCount == load && CitiesLoaded() == 1, who + ": its map was loaded afresh for load " + load + ": " + maps.LoadCount);
            if (!timesOut)
            {
                // Everyone is waited for: the round begins no earlier than the slowest machine's word.
                Check(begun >= slowest - GateTolerance, who + ": the round began after the slowest machine had loaded (" + slowest.ToString("F1") + " s late): " + begun.ToString("F2") + " s");
                Check(!clearWhileWaiting, who + ": the loading screen stayed up while the host waited");
                Check(Latest.MatchPhase == MatchPhase.Countdown && Latest.PhaseTimer >= Flow.Config.CountdownSeconds * CountdownSeenShare,
                    who + ": the countdown is seen from near its start: " + Latest.MatchPhase + ", " + Latest.PhaseTimer.ToString("F2") + " s left");
                if (hosts)
                {
                    Check(!Flow.Session.LastGateTimedOut && Flow.Session.GatesClosed == load, "host: everyone had loaded when the round began (" + Flow.Session.GatesClosed + " rounds begun)");
                    Check(Flow.Session.LastGateSeconds >= slowest, "host: it waited at least as long as the slowest machine took to say so: " + Flow.Session.LastGateSeconds.ToString("F2") + " s");
                }
            }
            else if (hosts)
            {
                // The host's limit is shorter than the slow machine: it begins without it.
                float limitSeconds = Flow.Config.MapLoadWaitSeconds;
                Check(Flow.Session.LastGateTimedOut && Mathf.Abs(Flow.Session.LastGateSeconds - limitSeconds) < GateTolerance, "host: it waited its limit of " + limitSeconds.ToString("F1") + " s and began: " + Flow.Session.LastGateSeconds.ToString("F2") + " s");
                Check(begun < slowest - GateTolerance, "host: the round began before the slow machine was done: " + begun.ToString("F2") + " s");
            }
            else if (delay >= slowest && delay > 0f)
            {
                // The slow machine itself: the round is already on when its screen lifts, and it is in it.
                Check(begun < loaded + delay - GateTolerance, "client: the host did not wait for this machine: began at " + begun.ToString("F2") + " s");
                Check(counting >= loaded + delay - GateTolerance, "client: its loading screen stayed up until it was done: " + counting.ToString("F2") + " s");
                Check(View.MatchShown && Latest.Monster(View.LocalSlot).Health > 0f, "client: it joins the round that is on, with its map and its monster");
            }
        }
    }
}
#endif
