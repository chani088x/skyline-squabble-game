using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// The menu of story 049: a home screen with the player's monster on a podium and a mode-card
    /// carousel. Since story 052 every piece is drawn in code with one role per colour (pink for the
    /// one main action, cream for the rest, navy for the UI's own frame), one thin line and a thin
    /// shadow; the kit's glossy pictures are gone from the buttons. The podium wears the colour of the
    /// monster the player chose.
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>The face of a second choice: most buttons, plates and boards.</summary>
        static readonly Color StickerCream = new Color32(0xFB, 0xF8, 0xF3, 0xFF);

        /// <summary>Every line and dark lettering: a deep navy, near the city's own outline (story 052).</summary>
        static readonly Color StickerInk = new Color32(0x2B, 0x2A, 0x4C, 0xFF);

        /// <summary>The UI's own frame: chosen tabs, tags, titles, the gems (story 052).</summary>
        static readonly Color UiNavy = new Color32(0x34, 0x3A, 0x6E, 0xFF);

        /// <summary>The one main action of a screen, and nothing else (story 052).</summary>
        static readonly Color UiPink = new Color32(0xF2, 0x7D, 0xAB, 0xFF);

        /// <summary>The thin shadow straight under a plate (story 052): navy, mostly clear.</summary>
        static readonly Color UiShade = new Color(0.17f, 0.17f, 0.3f, 0.24f);
        static readonly Color StickerMuted = new Color32(0x57, 0x52, 0x6E, 0xFF);
        static readonly Color StickerTint = new Color32(0xE3, 0xE8, 0xF8, 0xFF);
        static readonly Color StickerRim = new Color32(0xE4, 0xDC, 0xEF, 0xFF);
        static readonly Vector2 StickerDrop = new Vector2(0f, -6f);

        /// <summary>The width of every outline, in units of the 1080-high canvas, whatever the plate's corners (story 052).</summary>
        const float LineWidth = 4f;

        /// <summary>The corner scale that makes a plate of this height a pill (its ends nearly round).</summary>
        static float PillRound(float height)
        {
            return Mathf.Clamp(PanelSliceBorder * 2f / Mathf.Max(1f, height), 0.2f, 1.6f);
        }

        const float EmoteSeconds = 1.6f;
        const float CardSize = 540f;
        const float CardStep = 570f;
        const float SideCardScale = 0.72f;
        const float FarCardScale = 0.5f;
        const float CardSlide = 14f;
        const float DragToTurn = 120f;

        // The picture of the monster on its podium: square, in the very middle of the screen, where the
        // home stage's camera looks (HomeStage.CameraPose).
        const float StageSize = 760f;

        GameObject _stageScreen;
        GameObject _homePage;
        GameObject _modesPage;
        Image _profileFace;
        Text _profileName;
        Text _profileLine;
        Text _gemCount;
        Text _modeChipLabel;
        Image _stage;
        RawImage _stagePicture;
        Text _trainingMeta;
        RectTransform _cardsArea;
        readonly RectTransform[] _cards = new RectTransform[MenuModes.Count];
        readonly CanvasGroup[] _cardGroups = new CanvasGroup[MenuModes.Count];
        readonly Image[] _modeDots = new Image[MenuModes.Count];
        int _modeCentre;
        float _modeDrag;
        bool _modeDragging;
        Vector2 _dragStart;
        bool _cardPress;
        bool _cardDragMoved;
        int _dragEndedFrame = -10;
        const float DragStarts = 24f;

        /// <summary>The mode the play button starts now.</summary>
        public MenuMode SelectedMode => MenuModes.FromSetting(Flow.Settings.MenuMode);

        /// <summary>The mode card in the middle of the carousel. For tests.</summary>
        public MenuMode CentredMode => (MenuMode)_modeCentre;

        // ----------------------------------------------------------------- sticker pieces

        /// <summary>A thin, mostly clear navy copy of a graphic straight under it: the plates' shadow.</summary>
        static void AddDrop(Graphic graphic, float scale = 1f)
        {
            var drop = graphic.gameObject.AddComponent<Shadow>();
            drop.effectColor = UiShade;
            drop.effectDistance = StickerDrop * scale;
            drop.useGraphicAlpha = true;
        }

        /// <summary>White lettering with a thin navy outline, for words on a coloured face.</summary>
        Text CreateStickerText(Transform parent, string content, int size, Vector2 anchor, Vector2 position, Vector2 box)
        {
            Text text = CreateText(parent, content, size, StickerCream, anchor, position, box, false);
            var outline = text.gameObject.AddComponent<SoftOutline>();
            outline.OutlineColor = StickerInk;
            outline.Thickness = size >= 90 ? 4f : size >= 56 ? 3.5f : 2.5f;
            var drop = text.gameObject.AddComponent<Shadow>();
            drop.effectColor = UiShade;
            drop.effectDistance = size >= 56 ? new Vector2(0f, -4f) : new Vector2(0f, -3f);
            return text;
        }

        /// <summary>A rounded plate with an ink border and a lilac shadow. round: the sliced sprite's scale (smaller is rounder).</summary>
        Image CreateStickerPlate(Transform parent, string objectName, Vector2 anchor, Vector2 position, Vector2 size, Color fill, float round)
        {
            Image face = CreatePlate(parent, objectName, anchor, position, size, fill);
            face.pixelsPerUnitMultiplier = round;
            AddInkFrame(face);
            AddDrop(face);
            return face;
        }

        /// <summary>
        /// The line every plate has, laid over its face: as wide on every plate, however round its corners.
        /// Then the plate is dressed in the sticker kit (StickerFace): the piece of its colour drawn over the
        /// line and the face, which stay for a colour the kit has no piece for.
        /// </summary>
        static void AddInkFrame(Image face)
        {
            var frameObject = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameObject.transform.SetParent(face.transform, false);
            Stretch(frameObject.GetComponent<RectTransform>(), 0f, 0f);
            var frame = frameObject.GetComponent<Image>();
            frame.type = Image.Type.Sliced;
            frame.color = StickerInk;
            frame.raycastTarget = false;
            MatchFrame(frame, face.pixelsPerUnitMultiplier);
            StickerFace.Dress(face);
        }

        /// <summary>Gives a plate's line the corners of its face, at the one line width.</summary>
        static void MatchFrame(Image frame, float multiplier)
        {
            MatchLine(frame, multiplier, LineWidth);
        }

        /// <summary>Gives a line laid over a plate the plate's corners, at the width given.</summary>
        static void MatchLine(Image line, float multiplier, float width)
        {
            line.sprite = LineFrameSprite(multiplier, width);
            line.pixelsPerUnitMultiplier = multiplier * LineFrameDetail(multiplier);
        }

        /// <summary>Rounds a plate's corners (smaller is rounder), its line and highlight with it.</summary>
        static void SetRound(Image face, float multiplier)
        {
            face.pixelsPerUnitMultiplier = multiplier;
            Transform frame = face.transform.Find("Frame");
            if (frame != null)
            {
                MatchFrame(frame.GetComponent<Image>(), multiplier);
            }

            Transform halo = face.transform.Find("Halo");
            if (halo != null)
            {
                MatchLine(halo.GetComponent<Image>(), multiplier, FocusLineWidth);
            }
        }

        /// <summary>
        /// The press feel every sticker button shares: pointed at, it leans out to the hand and, unless
        /// <paramref name="swells"/> is false (a carousel card, whose size is its place), swells a little.
        /// At rest it stands level (the user, 2026-11-30).
        /// </summary>
        void FinishStickerButton(Button button, Graphic face, bool swells = true)
        {
            button.targetGraphic = face;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.86f, 0.84f, 0.9f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.75f, 0.74f, 0.78f, 0.85f);
            colors.fadeDuration = 0.07f;
            button.colors = colors;
            var motion = button.gameObject.AddComponent<SignMotion>();
            motion.FocusScale = 1.05f;
            motion.Swells = swells;
        }

        /// <summary>
        /// A pill-shaped button in the colour of what it is for (story 052): pink with white lettering
        /// for a screen's main action, cream with navy lettering for the rest, navy for the UI's frame,
        /// green, red or yellow when the button is about being done, danger or attention. One line and
        /// a thin shadow; no gloss.
        /// </summary>
        Button CreatePictureButton(Transform parent, string objectName, Tone tone, string label, int labelSize, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick, out Image face)
        {
            var buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Place(buttonObject.GetComponent<RectTransform>(), anchor, position, size);
            face = buttonObject.GetComponent<Image>();
            face.sprite = _rounded;
            face.type = Image.Type.Sliced;
            face.color = FaceOf(tone);
            face.pixelsPerUnitMultiplier = PillRound(size.y);
            AddInkFrame(face);
            AddDrop(face);
            var button = buttonObject.GetComponent<Button>();
            FinishStickerButton(button, face);
            WireButton(button, onClick);

            if (label.Length > 0)
            {
                Vector2 box = new Vector2(size.x * 0.84f, size.y * 0.7f);
                Text text = IsPale(tone)
                    ? CreateText(buttonObject.transform, label, labelSize, StickerInk, Center, Vector2.zero, box, false)
                    : CreateStickerText(buttonObject.transform, label, labelSize, Center, new Vector2(0f, 2f), box);
                ShrinkToFit(text, size.x * 0.8f, 24);
            }

            return button;
        }

        /// <summary>A cream pill button with an icon and navy lettering.</summary>
        Button CreatePlateButton(Transform parent, string objectName, string icon, string label, int labelSize, Vector2 anchor, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            Button button = CreatePictureButton(parent, objectName, Tone.Secondary, string.Empty, 0, anchor, position, size, onClick, out Image _);
            var row = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(button.transform, false);
            Place(row.GetComponent<RectTransform>(), Center, Vector2.zero, new Vector2(size.x * 0.84f, size.y * 0.6f));
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 14f;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            if (icon.Length > 0)
            {
                CreateIcon(row.transform, "Icon", UiArt.Get(icon), Center, Vector2.zero, new Vector2(labelSize * 1.25f, labelSize * 1.25f), Color.white);
            }

            Text text = CreateText(row.transform, label, labelSize, StickerInk, Center, Vector2.zero, new Vector2(size.x * 0.6f, labelSize * 1.3f), false);
            ShrinkToFit(text, size.x * 0.56f, 22);
            text.rectTransform.sizeDelta = new Vector2(Mathf.Min(text.preferredWidth + 4f, size.x * 0.6f), text.rectTransform.sizeDelta.y);
            return button;
        }

        /// <summary>A round cream button with the one line round it and a picture in it: the settings, the arrows.</summary>
        Button CreateDiscButton(Transform parent, string objectName, string icon, Vector2 anchor, Vector2 position, float size, UnityEngine.Events.UnityAction onClick, out Image picture)
        {
            var buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            Place(buttonObject.GetComponent<RectTransform>(), anchor, position, new Vector2(size, size));
            var rim = buttonObject.GetComponent<Image>();
            rim.sprite = _circle;
            rim.color = StickerInk;
            AddDrop(rim, 0.8f);
            CreateIcon(buttonObject.transform, "Face", _circle, Center, Vector2.zero, new Vector2(size - (LineWidth * 2f), size - (LineWidth * 2f)), StickerCream);
            picture = icon.Length > 0 ? CreateIcon(buttonObject.transform, "Picture", UiArt.Get(icon), Center, Vector2.zero, new Vector2(size * 0.62f, size * 0.62f), Color.white) : null;
            var button = buttonObject.GetComponent<Button>();
            FinishStickerButton(button, rim);
            WireButton(button, onClick);
            StickerFace.Dress(rim, "disc-cream", rim.transform.Find("Face").gameObject);
            return button;
        }

        /// <summary>A round cream button with a navy arrow on it, turned clockwise from pointing up.</summary>
        Button CreateArrowDisc(Transform parent, string objectName, Vector2 anchor, Vector2 position, float size, float clockwiseDegrees, UnityEngine.Events.UnityAction onClick)
        {
            Button button = CreateDiscButton(parent, objectName, string.Empty, anchor, position, size, onClick, out Image _);
            CreateArrow(button.transform, Center, Vector2.zero, size * 0.56f, clockwiseDegrees, UiNavy).name = "Picture";
            return button;
        }

        /// <summary>The round back arrow at a screen's top left (story 049), named as the button it replaces.</summary>
        void CreateBackArrow(GameObject screen, string objectName, UnityEngine.Events.UnityAction onClick)
        {
            // The kit's own back button, its arrow drawn in it.
            Button back = CreateArrowDisc(screen.transform, objectName, new Vector2(0f, 1f), new Vector2(96f, -90f), 108f, 270f, onClick);
            StickerFace.Dress(back.GetComponent<Image>(), "disc-back", back.transform.Find("Face").gameObject, back.transform.Find("Picture").gameObject);
        }

        // ----------------------------------------------------------------- home

        void BuildHomePage()
        {
            _homePage = new GameObject("MenuPanel_Home", typeof(RectTransform));
            _homePage.transform.SetParent(_menu.transform, false);
            Stretch(_homePage.GetComponent<RectTransform>(), 0f, 0f);
            Transform home = _homePage.transform;
            var topLeft = new Vector2(0f, 1f);
            var topRight = new Vector2(1f, 1f);
            var bottomLeft = new Vector2(0f, 0f);
            var bottomRight = new Vector2(1f, 0f);

            // Story 050: the monster stands in the middle (the user's layout, canvas board V2Home), on
            // the home stage behind this page (BuildMenu).

            // Top left: who is playing. It opens the profile.
            Button profile = CreatePictureButton(home, "Btn_Profile", Tone.Secondary, string.Empty, 0, topLeft, new Vector2(266f, -92f), new Vector2(460f, 160f), OpenProfile, out Image _);
            _profileFace = CreateMonsterFace(profile.transform, "Profile_Face", 0, 0, Center, new Vector2(-150f, 0f), 104f);
            _profileName = CreateText(profile.transform, string.Empty, 40, StickerInk, Center, new Vector2(46f, 18f), new Vector2(270f, 50f), false, TextAnchor.MiddleLeft);
            _profileName.name = "Profile_Name";
            _profileName.supportRichText = false;
            ShrinkToFit(_profileName, 266f, 22);
            _profileLine = CreateText(profile.transform, string.Empty, 24, StickerMuted, Center, new Vector2(46f, -24f), new Vector2(270f, 34f), false, TextAnchor.MiddleLeft);
            _profileLine.name = "Profile_Line";

            // Top right: the gems (nothing is bought yet: the shop says so), on the UI's navy, and the settings.
            Button gems = CreatePictureButton(home, "Btn_Gems", Tone.Chrome, string.Empty, 0, topRight, new Vector2(-346f, -86f), new Vector2(330f, 120f), OpenShop, out Image _);
            CreateIcon(gems.transform, "Gem", UiArt.Get("icon-gem"), Center, new Vector2(-96f, 0f), new Vector2(68f, 68f), Color.white);
            _gemCount = CreateText(gems.transform, "0", 44, StickerCream, Center, new Vector2(-8f, 0f), new Vector2(110f, 60f), false);
            _gemCount.name = "Gem_Count";
            Image plus = CreateIcon(gems.transform, "Plus", _circle, Center, new Vector2(92f, 0f), new Vector2(60f, 60f), StickerInk);
            CreateIcon(plus.transform, "Face", _circle, Center, Vector2.zero, new Vector2(60f - (LineWidth * 2f), 60f - (LineWidth * 2f)), StickerCream);
            CreateText(plus.transform, "+", 46, UiNavy, Center, new Vector2(0f, 3f), new Vector2(50f, 50f), false);
            CreateDiscButton(home, "Btn_HomeSettings", "icon-settings", topRight, new Vector2(-96f, -90f), 108f, OpenSettings, out Image _);

            if (HomeStage.LobbyBaked)
            {
                // Story 053: the shops are the lobby's buildings and their signs are the buttons. Each
                // button is a clear plate laid over its sign wherever the camera shows it (PlaceSignButtons).
                CreateSignButton(home, "Btn_Shop", LobbyShop.Shop, OpenShop);
                CreateSignButton(home, "Btn_Customize", LobbyShop.DressUp, OpenCustomize);
                CreateSignButton(home, "Btn_Achievements", LobbyShop.Achievements, OpenAchievements);
                CreateSignButton(home, "Btn_BattlePass", LobbyShop.BattlePass, OpenBattlePass);
            }
            else
            {
                // Down the left: the shop, dress-up, the achievements.
                CreatePlateButton(home, "Btn_Shop", "icon-shop", Strings.Shop, 46, topLeft, new Vector2(214f, -262f), new Vector2(356f, 152f), OpenShop);
                CreatePlateButton(home, "Btn_Customize", "icon-crown", Strings.Customize, 46, topLeft, new Vector2(214f, -398f), new Vector2(356f, 152f), OpenCustomize);
                CreatePlateButton(home, "Btn_Achievements", "icon-trophy", Strings.AchievementsTitle, 46, topLeft, new Vector2(214f, -534f), new Vector2(356f, 152f), OpenAchievements);

                // Bottom left: the battle pass, a size up from the rest, cream like them: only play is pink (story 052).
                Button pass = CreatePictureButton(home, "Btn_BattlePass", Tone.Secondary, string.Empty, 0, bottomLeft, new Vector2(262f, 122f), new Vector2(460f, 180f), OpenBattlePass, out Image _);
                CreateIcon(pass.transform, "Star", UiArt.Get("icon-star"), Center, new Vector2(-132f, 0f), new Vector2(88f, 88f), Color.white);
                Text passLabel = CreateText(pass.transform, Strings.BattlePass, 50, StickerInk, Center, new Vector2(42f, 0f), new Vector2(250f, 90f), false);
                ShrinkToFit(passLabel, 246f, 26);
            }

            // The mode the play button starts (pressing it opens the modes): above play on the right, or with
            // the lobby in the middle of the bottom edge, under the monster (story 053, the user's call).
            bool lobby = HomeStage.LobbyBaked;
            Button chip = CreatePictureButton(home, "Btn_ModeChip", Tone.Secondary, string.Empty, 0, lobby ? new Vector2(0.5f, 0f) : bottomRight,
                lobby ? new Vector2(0f, 122f) : new Vector2(-270f, 286f), new Vector2(470f, 120f), () => ShowMenuPage(MenuPage.Play), out Image _);
            CreateText(chip.transform, Strings.ModeWord, 24, StickerMuted, Center, new Vector2(-166f, 0f), new Vector2(70f, 40f), false);
            _modeChipLabel = CreateText(chip.transform, string.Empty, 40, StickerInk, Center, new Vector2(-20f, 0f), new Vector2(210f, 60f), false);
            _modeChipLabel.name = "Mode_Name";
            Text change = CreateText(chip.transform, Strings.Change, 24, StickerInk, Center, new Vector2(130f, 0f), new Vector2(90f, 40f), false);
            ShrinkToFit(change, 88f, 16);
            CreateArrow(chip.transform, Center, new Vector2(190f, 0f), 30f, 90f, StickerInk);

            CreatePictureButton(home, "Btn_Play", Tone.Primary, Strings.Play, 84, bottomRight, new Vector2(-270f, 122f), new Vector2(480f, 190f), PlaySelectedMode, out Image _);
        }

        /// <summary>
        /// The monster standing on its podium in the middle of the home screen: a model from Blender
        /// (tools/blender/podium.py), both filmed alone on a transparent ground, from where the home
        /// stage's camera stands (story 053), and laid over the whole screen. Pressing it makes it hop.
        /// </summary>
        void BuildPodium(Transform parent)
        {
            var pictureObject = new GameObject("Stage_Picture", typeof(RectTransform), typeof(RawImage));
            pictureObject.transform.SetParent(parent, false);
            Stretch(pictureObject.GetComponent<RectTransform>(), 0f, 0f);
            _stagePicture = pictureObject.GetComponent<RawImage>();
            _stagePicture.texture = View.Preview.StageTexture;
            _stagePicture.raycastTarget = false;

            // Where the monster stands at the square's view, the part of the screen that makes it hop. Its
            // height sets the stage camera's lens (HomeStage.CameraPose), so the monster is as large as the
            // picture of story 049 was; with the lobby the camera stands further back (HomeStage.LobbyCameraBack)
            // and it is that much smaller.
            var stageObject = new GameObject("Btn_Stage", typeof(RectTransform), typeof(Image), typeof(Button));
            stageObject.transform.SetParent(parent, false);
            float size = HomeStage.LobbyBaked ? StageSize / HomeStage.LobbyCameraBack : StageSize;
            Place(stageObject.GetComponent<RectTransform>(), Center, Vector2.zero, new Vector2(size, size));
            _stage = stageObject.GetComponent<Image>();
            _stage.color = new Color(1f, 1f, 1f, 0f);
            var stageButton = stageObject.GetComponent<Button>();
            stageButton.transition = Selectable.Transition.None;
            stageButton.navigation = new Navigation { mode = Navigation.Mode.None };
            WireButton(stageButton, Cheer);
        }

        /// <summary>The monster's hop when it is pressed on the home screen.</summary>
        void Cheer()
        {
            View.PlayEmote(EmoteSeconds);
        }

        /// <summary>
        /// The colour of the monster the player chose, on the podium and the profile's face, and who is
        /// playing. The buttons keep their own colours (story 052): pink is play's whatever the monster.
        /// </summary>
        void RefreshHubTheme()
        {
            GameSettings settings = Flow.Settings;
            int character = settings.LookCharacter;
            View.Preview.PodiumColour = CharacterTheme.DeepOf(character);
            SetMonsterFace(_profileFace, character, SkylineSquabble.Gameplay.PlayerColors.OwnColourOf(character));
            _profileName.text = settings.PlayerName.Length > 0 ? settings.PlayerName : Strings.CharacterNames[CharacterTheme.Clamp(character)];
            _profileLine.text = string.Format(Strings.ProfileLineFormat, settings.Wins, settings.Losses);
            _modeChipLabel.text = MenuModes.NameOf(SelectedMode);
            ShrinkToFit(_modeChipLabel, 206f, 22);
        }

        /// <summary>Starts what the home screen's play button names.</summary>
        void PlaySelectedMode()
        {
            // The first match ever is the tutorial (story 079); after it, or once skipped, the chosen mode.
            if (!Flow.Settings.TutorialSeen)
            {
                Flow.StartTutorial();
                return;
            }

            MenuMode mode = SelectedMode;
            if (MenuModes.IsVersus(mode))
            {
                Flow.Settings.RoomSize = MenuModes.PlayersOf(mode);
                Flow.Settings.Save();
                Flow.FindRooms();
            }
            else if (mode == MenuMode.Training)
            {
                Flow.OpenTraining(AppSession.Current.Profile.TrainingStarted);
            }
            else if (mode == MenuMode.Online)
            {
                Flow.QuickMatch();
            }
            else
            {
                Flow.StartSingle();
            }
        }

        /// <summary>
        /// True while home is the menu's page and the player is on the menu: the home stage is behind
        /// it, and behind the windows opened from it, the dress-up window too (the user, 2026-11-29: it
        /// shows its building, not the city turning).
        /// </summary>
        bool HomeStageWanted => _menuPage == MenuPage.Home && Flow.State == AppState.Menu && !Flow.TrainingScene && !Flow.CutscenePlaying
            && !Flow.TitleShowing && !AppSession.Current.IsLoading;

        /// <summary>
        /// True while no city stands behind the screens (story 118): the menu's scene holds none, so the lobby's
        /// stage, with the monster on its podium, is behind the menu's pages, a room and the wait for a round's
        /// map. Not behind the title, which has the opening's last scene and its city (story 130), nor on the
        /// training ground, whose city is part of its scene.
        /// </summary>
        bool StageBackdropWanted => !Flow.TrainingScene && !Flow.CutscenePlaying && !View.HasMap
            && (!AppSession.Current.IsLoading || AppSession.Current.WorldReady);

        readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<LobbyShop, RectTransform>> _signButtons =
            new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<LobbyShop, RectTransform>>();

        readonly Vector3[] _signCorners = new Vector3[4];

        /// <summary>The shop whose window is open over the home stage, if any.</summary>
        LobbyShop OpenShopWindow => _shop != null && _shop.activeSelf ? LobbyShop.Shop
            : _battlePass != null && _battlePass.activeSelf ? LobbyShop.BattlePass
            : _achievements != null && _achievements.activeSelf ? LobbyShop.Achievements
            : _customize != null && _customize.activeSelf ? LobbyShop.DressUp
            : LobbyShop.None;

        /// <summary>A clear button for a shop's sign in the lobby (story 053); it is laid over the sign every frame.</summary>
        void CreateSignButton(Transform parent, string objectName, LobbyShop shop, UnityEngine.Events.UnityAction onClick)
        {
            var buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);
            var area = (RectTransform)buttonObject.transform;
            Place(area, Center, Vector2.zero, new Vector2(10f, 10f));
            Image face = buttonObject.GetComponent<Image>();
            face.color = new Color(1f, 1f, 1f, 0f);
            var button = buttonObject.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            WireButton(button, onClick);

            // Pointed at (or chosen with the pad), the sign is ringed in the yellow line every button is
            // marked with, and swells a little, as the other buttons do.
            var haloObject = new GameObject("Halo", typeof(RectTransform), typeof(Image));
            haloObject.transform.SetParent(area, false);
            Stretch(haloObject.GetComponent<RectTransform>(), -6f, -6f);
            Image halo = haloObject.GetComponent<Image>();
            halo.type = Image.Type.Sliced;
            MatchLine(halo, 0.6f, FocusLineWidth);
            halo.color = BrightYellow;
            halo.raycastTarget = false;
            halo.enabled = false;
            var motion = buttonObject.AddComponent<SignMotion>();
            motion.SwapFrame = halo;
            motion.Lean = 0f;
            motion.FocusScale = 1.05f;
            buttonObject.SetActive(false);
            _signButtons.Add(new System.Collections.Generic.KeyValuePair<LobbyShop, RectTransform>(shop, area));
        }

        /// <summary>Lays each sign's button over the sign as the camera shows it; hidden while the sign is not on the square's view.</summary>
        void PlaceSignButtons(bool stageShown)
        {
            HomeStage stage = View.Stage;
            Camera lens = Camera.main;
            var page = (RectTransform)_homePage.transform;
            foreach (System.Collections.Generic.KeyValuePair<LobbyShop, RectTransform> pair in _signButtons)
            {
                LobbySign sign = stage != null ? stage.SignOf(pair.Key) : null;
                bool show = stageShown && sign != null && lens != null && View.HomeFocus == LobbyShop.None && View.HomeStageSettled;
                if (show)
                {
                    sign.BoardCorners(_signCorners);
                    var min = new Vector2(float.MaxValue, float.MaxValue);
                    var max = new Vector2(float.MinValue, float.MinValue);
                    foreach (Vector3 corner in _signCorners)
                    {
                        Vector3 onScreen = lens.WorldToScreenPoint(corner);
                        if (onScreen.z <= 0f)
                        {
                            show = false;
                            break;
                        }

                        RectTransformUtility.ScreenPointToLocalPointInRectangle(page, onScreen, null, out Vector2 local);
                        min = Vector2.Min(min, local);
                        max = Vector2.Max(max, local);
                    }

                    if (show)
                    {
                        pair.Value.anchoredPosition = (min + max) * 0.5f;
                        pair.Value.sizeDelta = max - min;
                    }
                }

                SetActive(pair.Value.gameObject, show);
            }
        }

        /// <summary>How much of the screen's height the picture of the monster on its podium covers.</summary>
        float StagePictureShare()
        {
            _stage.rectTransform.GetWorldCorners(_stageCorners);
            return Mathf.Clamp01((_stageCorners[1].y - _stageCorners[0].y) / Mathf.Max(1f, Screen.height));
        }

        readonly Vector3[] _stageCorners = new Vector3[4];

        /// <summary>Below this share of the screen's height the stage's picture has not been laid out yet.</summary>
        const float MinimumStageShare = 0.05f;

        /// <summary>
        /// Keeps the podium's monster filmed and the home stage behind it while home shows, and the
        /// cards sliding to their places. Called every frame.
        /// </summary>
        void UpdateHub()
        {
            if (_homePage == null)
            {
                return;
            }

            // The home stage stays behind a window opened from home. The dress-up window turns the camera
            // to the dress-up shop like the others, and films the monster on its podium from the front
            // into its own picture (GameView.ShowHomeStage), so the stage's picture is put away meanwhile.
            // The stage is behind every screen that has no city behind it (story 118). The monster on its podium,
            // the signs, and the part of the screen that makes the monster hop are the home page's: the other
            // screens lay their own things over the middle of it.
            bool home = HomeStageWanted;
            bool stageShown = StageBackdropWanted;
            bool monsterShown = stageShown && home;
            SetActive(_stageScreen, monsterShown);
            View.HomeStageShown = stageShown;

            // Story 053: a shop's window turns the camera to that shop. The monster and its podium are
            // filmed from where the camera stands, so they stay on their spot; the part of the screen that
            // makes it hop is the square's, and is put away meanwhile.
            View.HomeFocus = home && stageShown && HomeStage.LobbyBaked ? OpenShopWindow : LobbyShop.None;
            SetActive(_stage.gameObject, home && View.HomeFocus == LobbyShop.None && !CustomizeOpen);
            _stagePicture.texture = View.Preview.StageTexture;
            PlaceSignButtons(monsterShown);
            if (stageShown)
            {
                // The same view of the stage behind every screen, so the camera does not move between them. (A
                // picture not laid out yet measures nothing: the view keeps what it had.)
                float share = StagePictureShare();
                if (share > MinimumStageShare)
                {
                    View.HomeStagePictureShare = share;
                }
            }

            if (monsterShown)
            {
                View.Preview.Cutout = true;
                View.Preview.Show(true);
            }
            else if (!CustomizeOpen && View.Preview.Cutout)
            {
                View.Preview.Show(false);
                View.Preview.Cutout = false;
            }
            else if (CustomizeOpen)
            {
                View.Preview.Cutout = false;
            }

            if (_modesPage.activeInHierarchy)
            {
                UpdateCardDrag();
                LayCards(SignMotion.Reduced ? 1f : 1f - Mathf.Exp(-CardSlide * Time.unscaledDeltaTime));
            }
        }

        // ----------------------------------------------------------------- modes

        void BuildModesPage()
        {
            _modesPage = new GameObject("MenuPanel_Modes", typeof(RectTransform));
            _modesPage.transform.SetParent(_menu.transform, false);
            Stretch(_modesPage.GetComponent<RectTransform>(), 0f, 0f);
            Transform modes = _modesPage.transform;

            CreateArrowDisc(modes, "Btn_ModesBack", new Vector2(0f, 1f), new Vector2(96f, -90f), 108f, 270f, () => ShowMenuPage(MenuPage.Home));
            CreateTitlePlate(modes, "Modes_Banner", Strings.ModeSelect, new Vector2(0.5f, 1f), new Vector2(0f, PageTitleY), 780f, UiNavy);

            // The cards sit on a strip; a drag that starts on it turns them (read from the pointer itself,
            // so a finger works as a mouse does). A press that does not move still presses a card.
            var areaObject = new GameObject("Modes_Cards", typeof(RectTransform));
            areaObject.transform.SetParent(modes, false);
            Place(areaObject.GetComponent<RectTransform>(), Center, new Vector2(0f, -10f), new Vector2(1920f, 600f));
            _cardsArea = areaObject.GetComponent<RectTransform>();

            for (int i = 0; i < MenuModes.Count; i++)
            {
                BuildModeCard(i);
            }

            CreateArrowDisc(modes, "Btn_ModePrev", Center, new Vector2(-852f, -10f), 108f, 270f, () => TurnCards(-1));
            CreateArrowDisc(modes, "Btn_ModeNext", Center, new Vector2(852f, -10f), 108f, 90f, () => TurnCards(1));

            for (int i = 0; i < MenuModes.Count; i++)
            {
                Image dot = CreateIcon(modes, "Modes_Dot" + i, _rounded, Center, new Vector2((i - ((MenuModes.Count - 1) * 0.5f)) * 52f, -318f), new Vector2(24f, 24f), StickerCream);
                dot.type = Image.Type.Sliced;
                dot.pixelsPerUnitMultiplier = 0.4f;
                AddInkFrame(dot);
                _modeDots[i] = dot;
            }

            CreatePictureButton(modes, "Btn_ModeSelect", Tone.Primary, Strings.Select, 70, new Vector2(0.5f, 0f), new Vector2(0f, 100f), new Vector2(450f, 160f), ChooseCentredMode, out Image _);
            _modesPage.SetActive(false);
        }

        void BuildModeCard(int index)
        {
            var mode = (MenuMode)index;
            var cardObject = new GameObject("Mode_" + mode, typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
            cardObject.transform.SetParent(_cardsArea, false);
            var rect = cardObject.GetComponent<RectTransform>();
            Place(rect, Center, Vector2.zero, new Vector2(CardSize, CardSize));
            var face = cardObject.GetComponent<Image>();
            face.sprite = _rounded;
            face.type = Image.Type.Sliced;
            face.pixelsPerUnitMultiplier = 0.4f;
            face.color = StickerCream;
            AddInkFrame(face);
            AddDrop(face);
            // A card's size is its place on the carousel, so it does not swell when pointed at.
            var button = cardObject.GetComponent<Button>();
            FinishStickerButton(button, face, false);
            WireButton(button, () => PressCard(index));
            _cards[index] = rect;
            _cardGroups[index] = cardObject.GetComponent<CanvasGroup>();

            // The picture, rendered in Blender (tools/blender/mode_cards.py), in a rounded window.
            var windowObject = new GameObject("Picture", typeof(RectTransform), typeof(Image), typeof(Mask));
            windowObject.transform.SetParent(cardObject.transform, false);
            Place(windowObject.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0f, -164f), new Vector2(484f, 282f));
            var window = windowObject.GetComponent<Image>();
            window.sprite = _rounded;
            window.type = Image.Type.Sliced;
            window.pixelsPerUnitMultiplier = 0.6f;
            window.color = StickerTint;
            window.raycastTarget = false;
            windowObject.GetComponent<Mask>().showMaskGraphic = true;
            Sprite picture = UiArt.Get("modes/" + MenuModes.PictureOf(mode));
            if (picture != null)
            {
                Image art = CreateIcon(windowObject.transform, "Art", picture, Center, Vector2.zero, new Vector2(484f, 282f), Color.white);
                art.preserveAspect = false;
            }

            // Navy on the cream card: white lettering is for coloured faces (story 052).
            Text name = CreateText(cardObject.transform, MenuModes.NameOf(mode), 66, StickerInk, Center, new Vector2(0f, -86f), new Vector2(500f, 96f), false);
            FitToBox(name, 36);

            if (MenuModes.IsVersus(mode))
            {
                // Online rooms (story 090): the same network's rooms are gone.
                Text rooms = CreateText(cardObject.transform, Strings.OnlineRoomsLine, 38, StickerMuted, Center, new Vector2(0f, -186f), new Vector2(400f, 56f), false);
                rooms.name = "Mode_RoomsLine";
            }
            else if (mode == MenuMode.Online)
            {
                // A random match of four over the internet (story 088): no rooms, no owner.
                Text random = CreateText(cardObject.transform, Strings.RandomFour, 38, StickerMuted, Center, new Vector2(0f, -186f), new Vector2(400f, 56f), false);
                random.name = "Mode_OnlineLine";
            }
            else if (mode == MenuMode.Solo)
            {
                // How many play, and how well the AI plays: the solo set-up window.
                Button setup = CreateButton(cardObject.transform, "Btn_SoloSetup", string.Empty, Tone.Secondary, new Vector2(0f, -190f), new Vector2(330f, 74f), OpenSoloSetup);
                SetRound(setup.GetComponent<Image>(), 0.6f);
                setup.GetComponent<SignMotion>().SwapFace = null;
                _difficultyLabel = setup.GetComponentInChildren<Text>();
                _difficultyLabel.color = StickerInk;
                RefreshDifficulty();
            }
            else
            {
                _trainingMeta = CreateText(cardObject.transform, string.Empty, 34, StickerMuted, Center, new Vector2(-170f, -190f), new Vector2(140f, 56f), false);
                _trainingMeta.name = "Mode_TrainingMeta";
                _trainingNewButton = CreateButton(cardObject.transform, "Btn_TrainingNew", Strings.TrainingNew, Tone.Secondary, new Vector2(0f, -190f), new Vector2(170f, 70f), () => Flow.OpenTraining(false));
                SetRound(_trainingNewButton.GetComponent<Image>(), 0.6f);
                _trainingNewButton.GetComponent<SignMotion>().SwapFace = null;

                // The first-run tutorial again (story 079).
                Button tutorial = CreateButton(cardObject.transform, "Btn_Tutorial", Strings.Tutorial, Tone.Secondary, new Vector2(175f, -190f), new Vector2(170f, 70f), Flow.StartTutorial);
                SetRound(tutorial.GetComponent<Image>(), 0.6f);
                tutorial.GetComponent<SignMotion>().SwapFace = null;
                RefreshTrainingMenu();
            }
        }

        /// <summary>A press on a card: a card beside the middle comes to the middle; the middle one is chosen.</summary>
        void PressCard(int index)
        {
            // The end of a drag is not a press on the card it ended over.
            if (_cardDragMoved || Time.frameCount <= _dragEndedFrame + 1)
            {
                return;
            }

            int slot = MenuModes.SlotOf(index, _modeCentre);
            if (slot == 0)
            {
                ChooseCentredMode();
            }
            else
            {
                TurnCards(slot);
            }
        }

        void TurnCards(int steps)
        {
            _modeCentre = MenuModes.Wrap(_modeCentre + steps);
            Audio.Play(AudioDirector.Cue.UiHover, 0.6f);
        }

        void ChooseCentredMode()
        {
            Flow.Settings.MenuMode = _modeCentre;
            Flow.Settings.Save();
            ShowMenuPage(MenuPage.Home);
        }

        /// <summary>
        /// Follows a press that starts on the card strip: once it has moved a little it drags the cards
        /// with it, and on letting go the cards turn by as many places as it moved (at least one, if it
        /// moved far enough to mean it).
        /// </summary>
        void UpdateCardDrag()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null)
            {
                return;
            }

            Vector2 at = pointer.position.ReadValue();
            if (pointer.press.wasPressedThisFrame)
            {
                _cardPress = RectTransformUtility.RectangleContainsScreenPoint(_cardsArea, at, null);
                _cardDragMoved = false;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_cardsArea, at, null, out _dragStart);
            }

            if (!_cardPress)
            {
                return;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_cardsArea, at, null, out Vector2 local);
            float moved = local.x - _dragStart.x;
            if (pointer.press.isPressed)
            {
                if (!_cardDragMoved && Mathf.Abs(moved) > DragStarts)
                {
                    _cardDragMoved = true;
                    _modeDragging = true;
                }

                _modeDrag = _modeDragging ? moved : 0f;
                return;
            }

            // Let go.
            _cardPress = false;
            if (_modeDragging)
            {
                int steps = Mathf.RoundToInt(-moved / CardStep);
                if (steps == 0 && Mathf.Abs(moved) > DragToTurn)
                {
                    steps = moved < 0f ? 1 : -1;
                }

#if AUTOTEST
                Debug.Log("[AUTOTEST] cards dragged " + moved.ToString("F0") + ", turning " + steps);
#endif
                _modeDragging = false;
                _modeDrag = 0f;
                _dragEndedFrame = Time.frameCount;
                if (steps != 0)
                {
                    TurnCards(steps);
                }
            }

            _cardDragMoved = false;
        }

        /// <summary>Moves each card a share of the way to its place: the middle one large, its neighbours smaller, the rest out of sight.</summary>
        void LayCards(float share)
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                int slot = MenuModes.SlotOf(i, _modeCentre);
                float x = (slot * CardStep) + _modeDrag;
                int far = Mathf.Abs(slot);
                float scale = far == 0 ? 1f : far == 1 ? SideCardScale : FarCardScale;
                float alpha = far <= 1 ? 1f : 0f;
                RectTransform card = _cards[i];
                card.anchoredPosition = new Vector2(Mathf.Lerp(card.anchoredPosition.x, x, _modeDragging ? 1f : share), 0f);
                float shown = Mathf.Lerp(card.localScale.x, scale, share);
                card.localScale = new Vector3(shown, shown, 1f);
                CanvasGroup group = _cardGroups[i];
                group.alpha = Mathf.Lerp(group.alpha, alpha, share);
                group.interactable = far <= 1;
                group.blocksRaycasts = far <= 1;

                // A card out of sight is put away once it has faded, so nothing hangs off the screen's edge.
                SetActive(card.gameObject, far <= 1 || group.alpha > 0.02f);
                if (far == 0)
                {
                    card.SetAsLastSibling();
                }

                _modeDots[i].color = i == _modeCentre ? StickerInk : StickerCream;
                _modeDots[i].rectTransform.sizeDelta = new Vector2(i == _modeCentre ? 44f : 24f, 24f);
            }
        }

        /// <summary>Opens the modes with the chosen one in the middle, the cards already in their places.</summary>
        void OpenModes()
        {
            _modeCentre = (int)SelectedMode;
            _modeDrag = 0f;
            _modeDragging = false;
            _cardPress = false;
            _cardDragMoved = false;
            LayCards(1f);
        }

#if AUTOTEST
        /// <summary>Test builds only: makes a mode the one the play button starts, as choosing its card would.</summary>
        public void SelectModeForTesting(MenuMode mode)
        {
            Flow.Settings.MenuMode = (int)mode;
            ShowMenuPage(MenuPage.Home);
        }
#endif
    }
}
