using System;
using System.Collections;
using SkylineSquabble.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SkylineSquabble.App
{
    /// <summary>
    /// The part of the application that outlives scenes. It is created in the Boot scene, is never
    /// destroyed, and carries what must survive a scene change: the player's saved progress, what the
    /// next scene was asked to do, and the loading screen that covers the change.
    /// </summary>
    /// <summary>What to start once a world built for another map has loaded (story 080).</summary>
    public enum PendingPlay : byte
    {
        None,
        Single,
        Host,
        Join
    }

    public sealed class AppSession : MonoBehaviour
    {
        public const string BootScene = "Boot";
        public const string MainScene = "Main";
        public const string TrainingScene = "Training";

        const float MinimumShownSeconds = 0.6f;
        const float FadeSeconds = 0.25f;
        const float ReadyTimeoutSeconds = 20f;
        const float ReferenceWidth = 1920f;
        const float ReferenceHeight = 1080f;

        // The loading screen (story 052): the UI's navy behind the logo, a pill bar that fills as the
        // scene loads with what it is doing on a cream pill above it, and the tip on a cream pill.
        const float TipPlatePadding = 80f;
        const float TipPlateMaxWidth = 1700f;
        const float BarWidth = 1000f;
        const float BarHeight = 44f;
        const float BarInset = 8f;

        static AppSession _current;

        CanvasGroup _overlay;
        GameObject _splash;

        /// <summary>How long the developer's card stays up at the first load of a run.</summary>
        const float SplashSeconds = 1.8f;

        /// <summary>True while the developer's card is on screen. For tests.</summary>
        public bool SplashShowing => _splash != null && _splash.activeInHierarchy;
        Image _bar;
        Text _percent;
        Text _tip;
        Text _title;
        Text _label;
        Image _tipPlate;

        /// <summary>
        /// The illustration behind the loading screen (2026-11-29, the user's ask): one of four, a monster
        /// in the lead of each, posed and rendered in Blender (tools/blender/loading_art.py). A different
        /// one from the last each time the screen comes up.
        /// </summary>
        Image _art;
        int _artIndex = -1;

        /// <summary>How many illustrations there are, under Resources/UI/Loading as loading-1 to loading-N.</summary>
        public const int LoadingArtCount = 4;

        /// <summary>The illustration shown now, 1 to <see cref="LoadingArtCount"/>. For tests.</summary>
        public int LoadingArtShown => _artIndex + 1;
        int _tipIndex;

        /// <summary>The one session object, created on first use if the Boot scene did not make it.</summary>
        public static AppSession Current
        {
            get
            {
                if (_current == null)
                {
                    var host = new GameObject("AppSession");
                    _current = host.AddComponent<AppSession>();
                }

                return _current;
            }
        }

        /// <summary>True when the session object already exists.</summary>
        public static bool Exists => _current != null;

        /// <summary>The player's saved progress, read once at start-up and kept in memory.</summary>
        public SaveData Profile { get; private set; }

        /// <summary>Set before loading the training scene: carry on from the save rather than start again.</summary>
        public bool ContinueTraining { get; set; }

        /// <summary>True when the training ground is loaded for the first-run tutorial, not for its course (story 079, 2026-12-01).</summary>
        public bool TutorialRun { get; set; }

        /// <summary>The shared game settings asset: the map is chosen on it before a world is built (story 080).</summary>
        public SkylineSquabble.Gameplay.GameConfig Config;

        /// <summary>The map the next world is built from (story 080), and what to start once it is.</summary>
        public int MapIndex { get; set; }
        public PendingPlay PendingPlay { get; set; }

        /// <summary>The online room to enter once the world is built for its map (story 090: a lobby's id).</summary>
        public string PendingRoom { get; set; } = string.Empty;

        /// <summary>
        /// True once the opening has been started at this run's launch. The menu scene is loaded again
        /// after a match, a language change or the training ground; the opening plays only the first time.
        /// </summary>
        public bool OpeningPlayed { get; set; }

        /// <summary>
        /// True once the player has passed the title screen this run. The title comes up at launch,
        /// after the opening; the menu scene loaded again later goes straight to the menu.
        /// </summary>
        public bool TitleDismissed { get; set; }

        /// <summary>A message for the menu of the next scene to show, then forget.</summary>
        public string PendingNotice { get; set; } = string.Empty;

        public bool IsLoading { get; private set; }

        /// <summary>
        /// True while the loading screen is up over a scene that stays (story 118: a round's map is loaded behind it),
        /// from <see cref="Cover"/> until it has lifted again.
        /// </summary>
        public bool Covered { get; private set; }

        /// <summary>True while the loading screen hides everything, for a scene or for a map: what is behind it may change.</summary>
        public bool ScreenHidden => (IsLoading || Covered) && _overlay.gameObject.activeSelf && _overlay.alpha >= 1f;

        /// <summary>How many times the loading screen has come up over a scene that stayed. For tests.</summary>
        public int CoverCount { get; private set; }

        bool _coverWanted;
        float _coveredAt;
        Coroutine _cover;

        /// <summary>
        /// Brings the loading screen up over the scene as it is (story 118), until <see cref="Uncover"/>. While a
        /// scene is loading its own screen is already up: it then stays up for this too.
        /// </summary>
        public void Cover()
        {
            bool lifting = Covered && !_coverWanted;
            _coverWanted = true;
            if (Covered)
            {
                if (lifting && !IsLoading)
                {
                    // Asked for again while it lifted: what it waits for now starts its bar from nothing.
                    ShowProgress(0f);
                }

                return;
            }

            Covered = true;
            CoverCount++;
            _coveredAt = Time.realtimeSinceStartup;
            if (!IsLoading)
            {
                DressOverlay(false);
                _cover = StartCoroutine(CoverRoutine());
            }
        }

        /// <summary>Lets the loading screen of <see cref="Cover"/> lift, once it has been up its least time.</summary>
        public void Uncover()
        {
            _coverWanted = false;
        }

        /// <summary>How far along what the screen of <see cref="Cover"/> waits for is, 0 to 1.</summary>
        public void ShowCoverProgress(float progress)
        {
            if (Covered && !IsLoading)
            {
                // Never back within one cover: the engine's figure for a scene it is loading may step back.
                ShowProgress(Mathf.Max(Progress, progress));
            }
        }

        IEnumerator CoverRoutine()
        {
            _overlay.gameObject.SetActive(true);
            do
            {
                yield return FadeCover(1f);
                while (_coverWanted || Time.realtimeSinceStartup - _coveredAt < MinimumShownSeconds)
                {
                    yield return null;
                }

                ShowProgress(1f);
                yield return FadeCover(0f);
            }
            while (_coverWanted);

            _overlay.gameObject.SetActive(false);
            Covered = false;
            _cover = null;
        }

        /// <summary>Fades the cover in or out; one that is asked for again while it lifts stops lifting at once.</summary>
        IEnumerator FadeCover(float target)
        {
            float from = _overlay.alpha;
            float elapsed = 0f;
            while (elapsed < FadeSeconds && (target > 0f || !_coverWanted))
            {
                elapsed += Time.unscaledDeltaTime;
                _overlay.alpha = Mathf.Lerp(from, target, elapsed / FadeSeconds);
                yield return null;
            }

            if (target > 0f || !_coverWanted)
            {
                _overlay.alpha = target;
            }
        }

        /// <summary>A new tip and a new picture for the loading screen, and its bar at nothing.</summary>
        void DressOverlay(bool first)
        {
            Progress = 0f;
            _tipIndex = (_tipIndex + 1) % Strings.LoadingTips.Length;
            _tip.text = Strings.LoadingTips[_tipIndex];
            _artIndex = _artIndex < 0 ? UnityEngine.Random.Range(0, LoadingArtCount) : (_artIndex + UnityEngine.Random.Range(1, LoadingArtCount)) % LoadingArtCount;
            _art.sprite = SkylineSquabble.UI.UiArt.Get("Loading/loading-" + (_artIndex + 1));
            _art.enabled = _art.sprite != null;
            FitTipPlate();
            _title.text = Strings.Title;
            _label.text = Strings.Loading;
            _splash.SetActive(first);
            foreach (GameObject part in _loadingParts)
            {
                part.SetActive(!first);
            }

            ShowProgress(0f);
        }

        /// <summary>Progress of the load in hand, 0 to 1.</summary>
        public float Progress { get; private set; }

        /// <summary>How many scene loads this session has done, and how long the last one took.</summary>
        public int LoadCount { get; private set; }
        public float LastLoadSeconds { get; private set; }

        /// <summary>The scene most recently loaded through this object.</summary>
        public string CurrentScene { get; private set; } = string.Empty;

        /// <summary>When this object was created, to tell one application run from the next.</summary>
        public float CreatedAt { get; private set; }

        /// <summary>The scene reports here when its world is built, which lets the loading screen lift.</summary>
        public bool WorldReady { get; set; }

        /// <summary>Raised after a scene has loaded and its world is ready.</summary>
        public event Action<string> SceneReady;

        /// <summary>Every achievement in the game. Set in the Boot scene.</summary>
        public AchievementList AchievementList;

        AchievementTracker _achievements;

        /// <summary>The player's progress towards the achievements, kept across scenes.</summary>
        public AchievementTracker Achievements => _achievements ??= CreateAchievements();

        /// <summary>Raised when an achievement is reached, whichever scene is showing.</summary>
        public event Action<AchievementDefinition> AchievementUnlocked;

        AchievementTracker CreateAchievements()
        {
            var tracker = new AchievementTracker(AchievementList != null ? AchievementList.Items : null, Profile != null ? Profile.Achievements : null);
            tracker.Unlocked += definition => AchievementUnlocked?.Invoke(definition);
            return tracker;
        }

        /// <summary>Writes the achievement counts into the save file.</summary>
        public bool SaveAchievements()
        {
            Profile.Achievements = Achievements.Export();
            return SaveProfile();
        }

        /// <summary>The exceptions and errors seen this run, also written to a file beside the save.</summary>
        public ErrorLog Errors { get; private set; }

        void OnApplicationQuit()
        {
            Errors?.Flush();
        }

        void OnDestroy()
        {
            if (_current == this)
            {
                Errors?.Flush();
                Errors?.Dispose();
            }
        }

        void Awake()
        {
            if (_current != null && _current != this)
            {
                Destroy(gameObject);
                return;
            }

            _current = this;
            DontDestroyOnLoad(gameObject);
            CreatedAt = Time.realtimeSinceStartup;

            // The game's own cursor (story 129): drawn over every scene and over the loading screen, so it lives here.
            SkylineSquabble.UI.GameCursor.Create(transform);

            // The record of what goes wrong (story 029). The version and the file's place are read here,
            // on the main thread, because a log message can arrive from any thread.
            string version = Application.version;
            _ = ErrorLogFile.FilePath;
            Errors = new ErrorLog(ErrorLogFile.Append, () => version + " " + CurrentScene);
            Errors.Listen();
            Profile = SaveStore.Load();
            if (SaveStore.LastResult != SaveLoadResult.Loaded && SaveStore.LastResult != SaveLoadResult.Missing)
            {
                PendingNotice = Strings.SaveUnreadable;
            }

            BuildOverlay();
        }

        /// <summary>Writes the current progress to disk.</summary>
        public bool SaveProfile()
        {
            return SaveStore.Save(Profile);
        }

        /// <summary>Replaces the current scene with another, behind the loading screen.</summary>
        public void Load(string sceneName)
        {
            if (IsLoading)
            {
                return;
            }

            StartCoroutine(LoadRoutine(sceneName));
        }

        IEnumerator LoadRoutine(string sceneName)
        {
            IsLoading = true;

            // The scene goes, and whatever asked for a cover over it with it: this load has the screen now.
            if (_cover != null)
            {
                StopCoroutine(_cover);
                _cover = null;
            }

            Covered = false;
            _coverWanted = false;
            Config?.SelectMap(MapIndex);
            WorldReady = false;
            float started = Time.realtimeSinceStartup;
            bool first = LoadCount == 0;
            DressOverlay(first);
            _overlay.gameObject.SetActive(true);
            yield return Fade(1f);

            AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            load.allowSceneActivation = false;
            // Unity holds a load at 0.9 until activation is allowed; that is "loaded, not yet shown".
            while (load.progress < 0.9f)
            {
                // The engine's own figure steps back a little now and then (0.083 to 0.080 was seen): the bar does not.
                ShowProgress(Mathf.Max(Progress, load.progress * 0.8f));
                yield return null;
            }

            ShowProgress(0.8f);
            load.allowSceneActivation = true;
            while (!load.isDone)
            {
                yield return null;
            }

            // The scene builds its world in its first frames; wait for it to say so before lifting the screen.
            float deadline = Time.realtimeSinceStartup + ReadyTimeoutSeconds;
            while (!WorldReady && Time.realtimeSinceStartup < deadline)
            {
                ShowProgress(Mathf.MoveTowards(Progress, 0.97f, Time.unscaledDeltaTime * 0.5f));
                yield return null;
            }

            ShowProgress(1f);
            float least = first ? SplashSeconds : MinimumShownSeconds;
            while (Time.realtimeSinceStartup - started < least)
            {
                yield return null;
            }

            CurrentScene = sceneName;
            LoadCount++;
            LastLoadSeconds = Time.realtimeSinceStartup - started;
            if (Covered && _coverWanted)
            {
                // The new scene asked for a cover while this screen was still up (a map is loading behind it): the
                // screen stays, and lifts when that is done.
                _splash.SetActive(false);
                foreach (GameObject part in _loadingParts)
                {
                    part.SetActive(true);
                }

                IsLoading = false;
                _cover = StartCoroutine(CoverRoutine());
                SceneReady?.Invoke(sceneName);
                yield break;
            }

            Covered = false;
            yield return Fade(0f);
            _splash.SetActive(false);
            _overlay.gameObject.SetActive(false);
            IsLoading = false;
            if (Covered)
            {
                // Asked for while this screen was lifting: it comes up again.
                DressOverlay(false);
                _cover = StartCoroutine(CoverRoutine());
            }

            SceneReady?.Invoke(sceneName);
        }

        IEnumerator Fade(float target)
        {
            float from = _overlay.alpha;
            float elapsed = 0f;
            while (elapsed < FadeSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                _overlay.alpha = Mathf.Lerp(from, target, elapsed / FadeSeconds);
                yield return null;
            }

            _overlay.alpha = target;
        }

        void ShowProgress(float progress)
        {
            Progress = Mathf.Clamp01(progress);
            _bar.rectTransform.anchorMax = new Vector2(Progress, 1f);
            _bar.enabled = Progress > 0f;
            _percent.text = Mathf.RoundToInt(Progress * 100f) + "%";
        }

        void BuildOverlay()
        {
            var canvasObject = new GameObject("LoadingCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            _overlay = canvasObject.GetComponent<CanvasGroup>();
            _overlay.alpha = 0f;
            _overlay.blocksRaycasts = true;

            Font font = SkylineSquabble.UI.UiFont.Get();
            Transform root = canvasObject.transform;
            Image backdrop = CreateImage(root, "Loading_Backdrop", SkylineSquabble.UI.GameUI.FrameNavy);
            Stretch(backdrop.rectTransform, Vector2.zero, Vector2.one);

            // The illustration covers the whole screen, cropped rather than squeezed on a screen of
            // another shape; the monsters stand in its middle band, clear of the logo and the bar.
            _art = CreateImage(root, "Loading_Art", Color.white);
            Stretch(_art.rectTransform, Vector2.zero, Vector2.one);
            var cover = _art.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = 16f / 9f;
            _art.enabled = false;

            // The logo (story 049), small at the top left over the illustration's sky. Its name is kept as
            // words too, for a reader that cannot see the picture.
            Image logo = CreateImage(root, "Loading_Logo", Color.white);
            logo.sprite = SkylineSquabble.UI.UiArt.Get("logo");
            logo.preserveAspect = true;
            logo.rectTransform.anchorMin = logo.rectTransform.anchorMax = new Vector2(0f, 1f);
            logo.rectTransform.anchoredPosition = new Vector2(330f, -142f);
            logo.rectTransform.sizeDelta = new Vector2(580f, 224f);
            logo.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 2f);
            _title = CreateText(logo.transform, "Loading_Title", font, Strings.Title, 84, new Vector2(0.5f, 0.5f), new Vector2(544f, 190f));
            _title.gameObject.SetActive(false);

            // Progress is a pill bar filled from the left: a dark track in the one line, a cream fill.
            // The bar, its words above it and the tip under it, along the foot, on the illustration's street.
            var barAt = new Vector2(0.5f, 0.115f);
            Image lane = CreateImage(root, "Loading_Lane", SkylineSquabble.UI.GameUI.LineInk);
            lane.rectTransform.anchorMin = barAt;
            lane.rectTransform.anchorMax = barAt;
            lane.rectTransform.sizeDelta = new Vector2(BarWidth, BarHeight);
            SkylineSquabble.UI.GameUI.DrawAsPill(lane);
            var area = new GameObject("Area", typeof(RectTransform));
            area.transform.SetParent(lane.transform, false);
            var areaRect = (RectTransform)area.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(BarInset, BarInset);
            areaRect.offsetMax = new Vector2(-BarInset, -BarInset);
            _bar = CreateImage(area.transform, "Loading_Bar", SkylineSquabble.UI.GameUI.PanelCream);
            SkylineSquabble.UI.GameUI.DrawAsBarePill(_bar, BarHeight - (BarInset * 2f));
            Stretch(_bar.rectTransform, Vector2.zero, new Vector2(0f, 1f));

            Image labelPlate = CreatePill(root, "Loading_LabelPlate", barAt, new Vector2(0f, 74f), new Vector2(440f, 72f));
            _label = CreateText(labelPlate.transform, "Loading_Label", font, Strings.Loading, 36, new Vector2(0.5f, 0.5f), new Vector2(270f, 48f));
            _label.color = SkylineSquabble.UI.GameUI.LineInk;
            _label.rectTransform.anchoredPosition = new Vector2(-52f, 0f);
            _percent = CreateText(labelPlate.transform, "Loading_Percent", font, "0%", 36, new Vector2(0.5f, 0.5f), new Vector2(110f, 48f));
            _percent.color = SkylineSquabble.UI.GameUI.LineInk;
            _percent.rectTransform.anchoredPosition = new Vector2(148f, 0f);
            _percent.alignment = TextAnchor.MiddleRight;

            _tipPlate = CreatePill(root, "Loading_TipPlate", new Vector2(0.5f, 0.045f), Vector2.zero, new Vector2(1200f, 76f));
            _tip = CreateText(_tipPlate.transform, "Loading_Tip", font, Strings.LoadingTips[0], 32, new Vector2(0.5f, 0.5f), new Vector2(TipPlateMaxWidth - TipPlatePadding, 52f));
            _tip.color = SkylineSquabble.UI.GameUI.LineInk;
            _tip.resizeTextForBestFit = true;
            _tip.resizeTextMinSize = 22;
            _tip.resizeTextMaxSize = 32;
            FitTipPlate();
            foreach (Transform part in root)
            {
                _loadingParts.Add(part.gameObject);
            }

            BuildSplash(root, font);
            canvasObject.SetActive(false);
        }

        /// <summary>The loading screen's own pieces, put away while the developer's card is up so none shows through it as it fades.</summary>
        readonly System.Collections.Generic.List<GameObject> _loadingParts = new System.Collections.Generic.List<GameObject>();

        /// <summary>
        /// The developer's card (story 049): the first load of a run shows it over the loading screen,
        /// after Unity's own splash and before the opening. Pink, with the name lettered like the logo.
        /// </summary>
        void BuildSplash(Transform root, Font font)
        {
            // A canvas of its own, drawn over everything, so nothing of the scene behind or of the
            // loading screen shows through it while it fades.
            var canvasObject = new GameObject("Splash_Team2", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(root, false);
            Stretch((RectTransform)canvasObject.transform, Vector2.zero, Vector2.one);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1000;
            _splash = canvasObject;
            Image card = CreateImage(canvasObject.transform, "Splash_Card", new Color32(0xF7, 0xA3, 0xBC, 0xFF));
            Stretch(card.rectTransform, Vector2.zero, Vector2.one);
            Text name = CreateText(_splash.transform, "Splash_Name", font, Strings.DeveloperName, 200, new Vector2(0.5f, 0.5f), new Vector2(1200f, 260f));
            name.color = new Color32(0xFB, 0xF8, 0xF3, 0xFF);
            name.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 3f);
            var outline = name.gameObject.AddComponent<SkylineSquabble.UI.SoftOutline>();
            outline.OutlineColor = new Color32(0x15, 0x13, 0x1F, 0xFF);
            outline.Thickness = 8f;
            var drop = name.gameObject.AddComponent<Shadow>();
            drop.effectColor = new Color32(0xA4, 0x8C, 0xC8, 0xFF);
            drop.effectDistance = new Vector2(12f, -16f);
            _splash.SetActive(false);
        }

        /// <summary>Sizes the tip's plate to the tip, up to the width of the screen.</summary>
        void FitTipPlate()
        {
            float width = Mathf.Min(_tip.preferredWidth + TipPlatePadding, TipPlateMaxWidth);
            _tipPlate.rectTransform.sizeDelta = new Vector2(width, _tipPlate.rectTransform.sizeDelta.y);
        }

        /// <summary>A cream pill in the one line, as every other screen draws them (story 052).</summary>
        static Image CreatePill(Transform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size)
        {
            Image face = CreateImage(parent, objectName, SkylineSquabble.UI.GameUI.PanelCream);
            face.rectTransform.anchorMin = anchor;
            face.rectTransform.anchorMax = anchor;
            face.rectTransform.anchoredPosition = position;
            face.rectTransform.sizeDelta = size;
            SkylineSquabble.UI.GameUI.DrawAsPill(face);
            return face;
        }

        static Image CreateImage(Transform parent, string objectName, Color color)
        {
            var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(parent, false);
            var image = imageObject.GetComponent<Image>();
            image.color = color;
            return image;
        }

        static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        static Text CreateText(Transform parent, string objectName, Font font, string content, int size, Vector2 anchor, Vector2 box)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(parent, false);
            var text = textObject.GetComponent<Text>();
            text.font = font;

            // The same lettering as every other screen. It has one weight, so none is asked for.
            text.fontStyle = FontStyle.Normal;
            text.fontSize = size;

            // Words are drawn as written here too, as on every other screen (SEC-004).
            text.supportRichText = false;
            text.text = content;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            RectTransform rect = text.rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.sizeDelta = box;
            return text;
        }
    }
}
