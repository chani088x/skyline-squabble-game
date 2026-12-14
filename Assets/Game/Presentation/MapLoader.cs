using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Loads the map's scene for a round and lets it go after it (story 118). The menu's scene holds no map: a round
    /// asks for one by a key, and a new key means the map is loaded again, from nothing, behind the loading screen.
    /// Letting go needs no screen: nothing of the map is in view by then.
    /// </summary>
    public sealed class MapLoader : MonoBehaviour
    {
        /// <summary>The key for "no map".</summary>
        public const int None = 0;

        /// <summary>The key for a map shown outside a round: the opening's city. A round's keys are 1 and up.</summary>
        public const int Show = -1;

        /// <summary>The longest the loading screen waits for the round to come once this machine has loaded, in seconds.</summary>
        const float LiftTimeoutSeconds = 30f;

        public GameConfig Config;
        public GameView View;

        /// <summary>The map asked for now: a key, or <see cref="None"/>.</summary>
        public int Wanted { get; private set; }

        /// <summary>The key of the map that stands ready, or <see cref="None"/> while there is none or it is changing.</summary>
        public int Loaded { get; private set; }

        /// <summary>True while a map is being loaded or let go.</summary>
        public bool Busy => _running;

        /// <summary>
        /// Set by whoever asked for the map, while the loading screen should stay up over one that is loaded: until
        /// the round it was loaded for has begun.
        /// </summary>
        public bool HoldCover { get; set; }

        /// <summary>How many times a map has been loaded, and how long the last one took, from asked to ready. For tests and measuring.</summary>
        public int LoadCount { get; private set; }
        public float LastLoadSeconds { get; private set; }

        /// <summary>How long the last one took from asked until the loading screen had lifted again.</summary>
        public float LastCoveredSeconds { get; private set; }

        /// <summary>How many times a map has been let go.</summary>
        public int UnloadCount { get; private set; }

        Scene _scene;
        bool _running;

        /// <summary>Asks for the map of <paramref name="key"/>, loaded fresh if the key is new, or for none.</summary>
        public void Want(int key)
        {
            if (Wanted == key)
            {
                return;
            }

            Wanted = key;
            if (key == None)
            {
                // What draws the map lets go of it now; its scene follows in the frames after.
                Loaded = None;
                View.DetachMap();
            }

            if (!_running)
            {
                StartCoroutine(Run());
            }
        }

        IEnumerator Run()
        {
            _running = true;
            AppSession app = AppSession.Current;
            while (Loaded != Wanted || (Wanted == None && _scene.IsValid()))
            {
                int key = Wanted;
                float asked = Time.realtimeSinceStartup;
                bool covered = key != None;
                if (covered)
                {
                    app.Cover();
                    while (!app.ScreenHidden && Wanted == key)
                    {
                        yield return null;
                    }

                    if (Wanted != key)
                    {
                        app.Uncover();
                        continue;
                    }
                }

                Loaded = None;
                if (_scene.IsValid())
                {
                    View.DetachMap();
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
                    _scene = default;
                    UnloadCount++;
                    if (unload != null)
                    {
                        yield return unload;
                    }

                    // The meshes and materials the map made from code are let go with it.
                    yield return Resources.UnloadUnusedAssets();
                }

                if (key != None)
                {
                    string sceneName = Config.ActiveMap != null ? Config.ActiveMap.SceneName : string.Empty;
                    AsyncOperation load = string.IsNullOrEmpty(sceneName) ? null : SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
                    if (load == null)
                    {
                        Debug.LogError("[MapLoader] The map has no scene to load: " + sceneName + ". Rebuild the project content.");
                    }
                    else
                    {
                        while (!load.isDone)
                        {
                            app.ShowCoverProgress(load.progress * 0.7f);
                            yield return null;
                        }

                        _scene = SceneManager.GetSceneByName(sceneName);
                        MapScene map = FindMap(_scene);
                        if (map != null && map.City != null)
                        {
                            View.AttachMap(map.City);
                        }
                        else
                        {
                            Debug.LogError("[MapLoader] The scene " + sceneName + " holds no map.");
                        }

                        app.ShowCoverProgress(0.9f);

                        // The map's own objects start up in the frame after they are made.
                        yield return null;
                        LoadCount++;
                    }

                    LastLoadSeconds = Time.realtimeSinceStartup - asked;
                }

                Loaded = key;
                if (!covered)
                {
                    continue;
                }

                // The map is ready here; the screen lifts when the round is.
                app.ShowCoverProgress(1f);
                float ready = Time.realtimeSinceStartup;
                yield return null;
                while (Wanted == key && HoldCover && Time.realtimeSinceStartup - ready < LiftTimeoutSeconds)
                {
                    yield return null;
                }

                if (Wanted == key || Wanted == None)
                {
                    app.Uncover();
                    while (app.Covered && Wanted == key)
                    {
                        yield return null;
                    }

                    LastCoveredSeconds = Time.realtimeSinceStartup - asked;
                }
            }

            _running = false;
        }

        static MapScene FindMap(Scene scene)
        {
            if (!scene.IsValid())
            {
                return null;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent(out MapScene map))
                {
                    return map;
                }
            }

            return null;
        }

        void OnDestroy()
        {
            // The scene this is part of is going, and the cover it may have asked for with it.
            if (_running && AppSession.Exists)
            {
                AppSession.Current.Uncover();
            }
        }
    }
}
