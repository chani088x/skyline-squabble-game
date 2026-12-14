#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The 2026-11-28 improvements, phase 1: a held building is aimed past the city's trim, as lock-on
    /// used to aim (since story 101 it stops on a standing building, where the throw would); and the other monster moves smoothly on a client whose states arrive in
    /// bunches, as a phone's power-saving Wi-Fi delivers them ("buffering").
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The host's monster runs round the fountain of the middle plaza, where nothing stops it.
        static readonly Vector2 CircleCentre = Vector2.zero;
        const float CircleRadius = 12f;
        const float CircleRadiansPerSecond = 1f;
        const float CircleSpeed = CircleRadius * CircleRadiansPerSecond;

        // Seconds the client measures for, after the host's monster has settled on the circle.
        const float SmoothSettleSeconds = 2.5f;
        const float SmoothMeasureSeconds = 6f;

        // A frame that moves less than this share of the way it should is a stop; more than this many times, a jump.
        const float StallShare = 0.2f;
        const float JumpMultiple = 2.5f;
        const float AllowedHitchShare = 0.02f;

        partial void SelectImprovements(string scenario, ref IEnumerator routine)
        {
            switch (scenario)
            {
                case "throw-aim": routine = ThrowAimScenario(); break;
                case "net-smooth-host": routine = NetSmoothHostScenario(); break;
                case "net-smooth-client": routine = NetSmoothClientScenario(); break;
                case "title": routine = TitleScenario(); break;
                case "menu-pages": routine = MenuPagesScenario(); break;
                case "lobby-spots": routine = LobbySpotsScenario(); break;
                case "ui-overlap": routine = UiOverlapScenario(); break;
                case "character": routine = CharacterScenario(); break;
                case "solo-four": routine = SoloFourScenario(); break;
                case "new-monsters": routine = NewMonstersScenario(); break;
                case "lobby-host": routine = LobbyHostScenario(); break;
                case "lobby-client": routine = LobbyClientScenario(); break;
                case "winner-carry": routine = WinnerCarryScenario(); break;
                case "falling-shake": routine = FallingShakeScenario(); break;
                case "winner-drag": routine = WinnerDragScenario(); break;
                case "result-details": routine = ResultDetailsScenario(); break;
                case "result-details-load": routine = ResultDetailsLoadScenario(); break;
                case "sticker-level": routine = StickerLevelScenario(); break;
                case "lobby-night": routine = LobbyNightScenario(); break;
                case "city-dressing": routine = CityDressingScenario(); break;
                case "blocked-water": routine = BlockedWaterScenario(); break;
                case "blocked-shell": routine = BlockedShellScenario(); break;
                case "blocked-patrol": routine = BlockedPatrolScenario(); break;
                case "blocked-strike": routine = BlockedStrikeScenario(); break;
                case "blocked-net-host": routine = BlockedNetScenario(true); break;
                case "blocked-net-client": routine = BlockedNetScenario(false); break;
                case "no-map": routine = NoMapScenario(); break;
                case "no-map-training": routine = NoMapTrainingScenario(); break;
                case "no-map-net-host": routine = NoMapNetScenario(true); break;
                case "no-map-net-client": routine = NoMapNetScenario(false); break;
                case "shell-look": routine = ShellLookScenario(); break;
                case "look": routine = LookScenario(); break;
                case "look-fx": routine = LookFxScenario(); break;
                case "slap-front": routine = SlapFrontScenario(); break;
                case "slap-behind": routine = SlapBehindScenario(); break;
                case "hit-numbers": routine = HitNumbersScenario(); break;
                case "water-shoulder": routine = WaterShoulderScenario(); break;
                case "spectate": routine = SpectateScenario(); break;
                case "spectate-net-host": routine = SpectateNetHostScenario(); break;
                case "spectate-net-client": routine = SpectateNetClientScenario(); break;
            }
        }

        /// <summary>
        /// Holding a building and looking straight at a tall one close by, the aim goes on past it to the ground
        /// behind, where the ring lies and the dots run to (story 131), and the throw runs into the wall, bursts there
        /// and breaks it (story 101). Between the two stories the aim stopped on the wall. Empty-handed, the aim still
        /// stops on buildings, to pick one out.
        /// </summary>
        IEnumerator ThrowAimScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return StartSingleAndFight();
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            MonsterState me = sim.Monsters[mine];

            // A tall building, and a place to stand in front of it with nothing else in the way.
            if (!FindStandInFront(sim, out int wall, out Vector2 stand))
            {
                Fail("no tall building with open ground in front of it");
                yield break;
            }

            Vector2 wallCentre = Layout[wall].Position;
            float wallHalf = Flow.Config.SpecOf(Layout[wall].Size).FootprintHalfSize;
            int held = NearestStanding(BuildingSize.Small);
            sim.Buildings[held].Phase = BuildingPhase.Held;
            me.HeldBuilding = held;
            me.Position = stand;
            Vector2 toWall = wallCentre - stand;
            Flow.LocalInput.ResetLook(Mathf.Atan2(toWall.x, toWall.y) * Mathf.Rad2Deg);

            // Past the start banner, so the picture shows the aim.
            yield return WaitSeconds(1.4f);

            Vector2 aim = Flow.LocalInput.LastAim;
            float offWall = CollisionMath.DistanceToSquare(aim, wallCentre, wallHalf);
            float past = Vector2.Dot(aim - wallCentre, toWall.normalized);
            Check(Flow.LocalInput.AimPastBuildings, "with a building in hand the aim passes the city, its standing buildings too");
            Check(offWall > 1f && past > wallHalf, "the aim goes on past the wall in front, to the ground behind it: " + offWall.ToString("F1") + " m off the building, "
                + past.ToString("F1") + " m past its middle, " + (aim - me.Position).magnitude.ToString("F1") + " m ahead");
            CheckAimPreview(aim, Flow.Config.SpecOf(Layout[held].Size).MaxRange, "past a tall building");
            yield return Screenshot("01-throw-aim-past-the-wall");

            // The throw runs into the wall, bursts there and breaks it.
            View.EventRaised += RecordBlocked;
            int starts = _blockedStarts;
            int landings = _blockedLandings;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => sim.Throws.Count > 0 || _blockedLandings > landings, 2f, "the building leaves the hand");
            if (sim.Throws.Count > 0)
            {
                ThrowState flight = sim.Throws[0];
                Check(flight.Blocker == wall, "the throw runs into the wall in front: blocker " + flight.Blocker + ", ending "
                    + CollisionMath.DistanceToSquare(flight.Target, wallCentre, wallHalf).ToString("F2") + " m off it, " + flight.EndHeight.ToString("F1") + " m up");
            }

            yield return PictureNearTheEnd(starts, landings, "01b-throw-reaches-the-wall");
            yield return WaitUntil(() => _blockedLandings > landings, 4f, "the throw lands");
            yield return WaitSeconds(BlockedBurstDelay);
            yield return Screenshot("02-throw-bursts-on-the-wall");
            Check(_blockedLanding.Kind == SimEventKind.ThrowLanded, "the building lands: " + _blockedLanding.Kind);
            yield return WaitSeconds(0.3f);
            float off = CollisionMath.DistanceToSquare(_blockedLanding.A, wallCentre, wallHalf);
            Check(off <= Flow.Config.ThrowBlockPadding + BlockedSpotSlack && _blockedLanding.Value2 > 0.05f,
                "it bursts on the wall: " + off.ToString("F2") + " m off it, " + _blockedLanding.Value2.ToString("F1") + " m up");
            Check(!View.IsStanding(wall), "the wall it ran into breaks");
            View.EventRaised -= RecordBlocked;

            // Empty-handed, pointing at a building still picks that building out.
            Flow.LocalInput.ResetLook(Flow.LocalInput.Yaw, 0f);
            yield return WaitSeconds(0.3f);
            Check(!Flow.LocalInput.AimPastBuildings, "empty-handed, the aim stops on buildings again, to choose one to pull up");
        }

        /// <summary>
        /// Phase 2: the launch plays the opening, then the title stands before the menu until the
        /// player starts; the menu scene loaded again later goes straight to the menu. Run with
        /// "opening=on,title=on".
        /// </summary>
        IEnumerator TitleScenario()
        {
            CutsceneDirector cutscene = Flow.Cutscene;
            Check(_splashSeen, "the developer's card, team2, came up on the first load (story 049)");
            yield return WaitUntil(() => cutscene != null && cutscene.IsPlaying && !AppSession.Current.IsLoading, 10f, "the opening at launch");
            Check(Flow.TitleShowing && !Ui.TitleOpen && !IsShown("Menu"), "during the opening neither the title nor the menu is up");
            yield return WaitSeconds(1f);
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            // The film's bars slide off its last scene, which stays as the title's (story 130).
            yield return WaitSeconds(0.6f);
            Check(!cutscene.IsPlaying && cutscene.Looping && Ui.TitleOpen && IsShown("Btn_Start") && !IsShown("Menu") && !IsShown("CutsceneScreen"), "after the opening comes the title, over its last scene, not the menu");
            CheckUiFitsScreen("title");
            yield return Screenshot("02-title");

            // Enter passes the title.
            yield return WaitSeconds(0.5f);
            yield return PulseKey(UnityEngine.InputSystem.Key.Enter);
            yield return WaitSeconds(0.3f);
            Check(!Ui.TitleOpen && !Flow.TitleShowing && IsShown("Menu") && IsShown("Btn_Play") && Ui.CurrentMenuPage == GameUI.MenuPage.Home, "Enter passes the title to the menu's home page");

            // A match and back: the menu, not the title, and the page the game was started from.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_SettingsToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu && IsShown("Menu"), 8f, "back at the menu");
            Check(!Ui.TitleOpen && Ui.CurrentMenuPage == GameUI.MenuPage.Home && IsShown("Btn_Play"), "after a match the menu comes back home, with no title");
        }

        /// <summary>
        /// How far, in pixels, the podium's foot in the home stage's picture falls from where the main
        /// camera sees the podium's spot (story 053); 0 when the spot is behind the camera. Taken at the
        /// end of a frame, once the preview has followed the camera.
        /// </summary>
        float StagePodiumOff()
        {
            PreviewCamera stage = View.Preview;
            Vector3 onStage = Camera.main.WorldToScreenPoint(HomeStage.Origin);
            if (onStage.z <= 0f || View.Stage == null)
            {
                return 0f;
            }

            Vector3 footInCity = stage.Target.transform.position + (Vector3.down * (View.Stage.PodiumDepth * Flow.Config.MonsterScale));
            Vector3 inPicture = stage.Lens.WorldToViewportPoint(footInCity);
            Rect pictureBox = ScreenRect("Stage_Picture");
            var laid = new Vector2(pictureBox.xMin + (inPicture.x * pictureBox.width), pictureBox.yMin + (inPicture.y * pictureBox.height));
            return Vector2.Distance(laid, onStage);
        }

        /// <summary>
        /// Story 049: the home screen (modes, battle pass, achievements, dress-up, the monster on its
        /// podium with its emotes, the mode at the top and play at the foot), the mode cards, and back.
        /// </summary>
        IEnumerator MenuPagesScenario()
        {
            yield return WaitSeconds(1.5f);
            GameUI ui = Ui;
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Home && IsShown("Btn_Play") && IsShown("Btn_Profile") && IsShown("Btn_Gems") && IsShown("Btn_HomeSettings") && IsShown("Btn_Shop")
                && IsShown("Btn_Customize") && IsShown("Btn_Achievements") && IsShown("Btn_BattlePass") && IsShown("Btn_ModeChip") && IsShown("Btn_Stage"),
                "home: play and its mode, the profile, the gems, the settings, the shop, dress-up, achievements, the battle pass and the monster");
            Check(!IsShown("Field_PlayerName") && !IsShown("Btn_SoloSetup"), "the name is in the profile window, the mode set-up on the cards");
            Rect stageBox = ScreenRect("Btn_Stage");
            Check(Mathf.Abs(stageBox.center.x - (Screen.width * 0.5f)) < Screen.width * 0.02f, "the monster stands in the middle of the home screen: " + stageBox);
            Check(View.Preview.Showing && View.Preview.Cutout, "the monster on the podium is filmed alone");
            PreviewCamera stage = View.Preview;
            Check(stage.PodiumShowing && Vector3.Distance(stage.Podium.transform.position, stage.Target.transform.position) < 0.01f
                && stage.Podium.gameObject.layer == PreviewCamera.PodiumLayer && (stage.Lens.cullingMask & (1 << PreviewCamera.PodiumLayer)) != 0,
                "the podium, a 3D model, stands under the monster's feet, and the preview films it");
            Check((Camera.main.cullingMask & (1 << PreviewCamera.PodiumLayer)) == 0, "the city's camera leaves the podium out");

            // Story 050: home is a stage, not the city going round: flat ground, the podium's spot on it,
            // buildings behind. The picture of the podium stands on that ground: its foot, as the preview
            // films it and the screen lays it, falls where the main camera sees the podium's spot.
            HomeStage home = View.Stage;
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage && home != null && home.gameObject.activeInHierarchy, "home shows the monster's stage, not the city going round");
            if (home != null)
            {
                float scale = Flow.Config.MonsterScale;
                Vector3 footInCity = stage.Target.transform.position + (Vector3.down * (home.PodiumDepth * scale));
                Vector3 inPicture = stage.Lens.WorldToViewportPoint(footInCity);
                Rect pictureBox = ScreenRect("Stage_Picture");
                var laid = new Vector2(pictureBox.xMin + (inPicture.x * pictureBox.width), pictureBox.yMin + (inPicture.y * pictureBox.height));
                Vector3 onStage = Camera.main.WorldToScreenPoint(HomeStage.Origin);
                float off = Vector2.Distance(laid, onStage);

                // Story 053: the monster and its podium are filmed from where the stage's camera stands, with
                // its lens, into a picture of the whole screen: the podium's foot lands on its spot.
                float back = HomeStage.LobbyBaked ? HomeStage.LobbyCameraBack : 1f;
                Check(stage.FilmingStage && pictureBox.width >= Screen.width - 1f && pictureBox.height >= Screen.height - 1f, "the monster is filmed as the stage's camera sees it, over the whole screen: " + pictureBox);
                Check(off < 2f, "the podium's picture stands on the stage's ground: its foot is " + off.ToString("F2") + " pixels from its spot " + onStage);
                float lens = HomeStage.FieldOfViewFor(stage.PictureFieldOfView, stageBox.height / Screen.height * back);
                Check(Mathf.Abs(Camera.main.fieldOfView - lens) < 0.05f && Mathf.Abs(stage.Lens.fieldOfView - Camera.main.fieldOfView) < 0.01f,
                    "the stage camera's lens makes the monster as large as the podium's place, and the preview films with it: " + Camera.main.fieldOfView.ToString("F2") + " for " + lens.ToString("F2"));
                if (HomeStage.LobbyBaked)
                {
                    // Story 053: the lobby is the city copied, its four shops round the square; their signs are
                    // drawn from a picture mapped by their UV, the one of the language in use, with no letters
                    // floating over them.
                    yield return WaitUntil(() => home.Lobby != null, 8f, "the lobby to load");
                    int marked = 0;
                    int floating = 0;
                    foreach (LobbyShop shop in new[] { LobbyShop.Shop, LobbyShop.DressUp, LobbyShop.Achievements, LobbyShop.BattlePass })
                    {
                        LobbySign sign = home.SignOf(shop);
                        marked += sign != null ? 1 : 0;
                        floating += sign != null && sign.GetComponentInChildren<Text>() != null ? 1 : 0;
                    }

                    Texture expected = home.Pictures != null ? home.Pictures.PictureFor(Strings.Language) : null;
                    Check(home.Lobby != null && home.Lobby.activeInHierarchy && marked == 4 && floating == 0 && home.SignsDrawn == 4 && expected != null && home.SignPicture == expected,
                        "the lobby stands round the monster, its four shops' signs drawn from the picture in the language in use: "
                        + marked + " signs, " + home.SignsDrawn + " drawn, " + floating + " floating, " + (home.SignPicture != null ? home.SignPicture.name : "no picture"));
                    Check(home.Lobby.GetComponentsInChildren<MeshRenderer>().Length > 100, "the city round the square is copied into it");
                }
                else
                {
                    LODGroup[] buildings = home.GetComponentsInChildren<LODGroup>();
                    bool behind = buildings.Length >= 10;
                    foreach (LODGroup building in buildings)
                    {
                        behind &= building.transform.position.z < HomeStage.Origin.z - 30f;
                    }

                    Check(behind, "the city's buildings stand in rows behind the plaza: " + buildings.Length);
                }
            }

            CheckUiFitsScreen("menu home");
            yield return Screenshot("03-menu-home");

            // Pressed, the monster hops.
            yield return ClickButton("Btn_Stage");
            yield return WaitSeconds(0.3f);
            Check(View.Emoting, "pressing the monster makes it hop");
            yield return Screenshot("04-hop");

            // Story 050: the profile, the shop and the battle pass each open a window of their own. The
            // shop and the battle pass say they are not ready, and nothing in them can be bought.
            yield return ClickButton("Btn_Profile");
            yield return WaitSeconds(0.4f);
            Check(IsShown("ProfileCard") && IsShown("Field_PlayerName") && IsShown("Profile_Record") && IsShown("Btn_ProfileAchievements") && !IsShown("Btn_Play"),
                "the profile opens with the name, the record and the achievements, the menu aside");
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage && IsShown("Btn_Stage"), "a window opened from home leaves the stage behind it, the monster still on its podium");
            CheckUiFitsScreen("profile");
            yield return Screenshot("04a-profile");
            yield return ClickButton("Btn_CloseProfile");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_Shop");

            // Story 053: while the camera swings to the shop, the monster and its podium stay on their spot.
            float worst = 0f;
            for (int frame = 0; frame < 12; frame++)
            {
                yield return new WaitForEndOfFrame();
                worst = Mathf.Max(worst, StagePodiumOff());
            }

            Check(View.Preview.FilmingStage && worst < 2f, "the podium stays on its spot while the camera swings to the shop: " + worst.ToString("F2") + " pixels at worst");
            yield return WaitSeconds(0.2f);
            Check(IsShown("ShopCard") && IsShown("Shop_Soon") && IsShown("Shop_Item0") && !IsShown("Btn_Play"), "the shop opens, marked as not ready");
            CheckUiFitsScreen("shop");
            yield return Screenshot("04b-shop");
            yield return ClickButton("Btn_ShopTab1");
            yield return WaitSeconds(0.2f);
            Check(IsShown("Shop_Item0"), "the shop turns to its dances");
            yield return ClickButton("Btn_CloseShop");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_Gems");
            yield return WaitSeconds(0.3f);
            Check(IsShown("ShopCard"), "the gems open the shop too");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.3f);
            Check(!IsShown("ShopCard") && IsShown("Btn_Play"), "Escape shuts the shop");

            // Story 053: the camera turns back from the shop to the square; the signs can be pressed once it is there.
            yield return WaitUntil(() => IsShown("Btn_BattlePass"), 4f, "the square's view back");
            yield return ClickButton("Btn_BattlePass");
            yield return WaitSeconds(0.4f);
            Check(IsShown("Pass_Season") && IsShown("Pass_Soon") && IsShown("Pass_Tier7") && !IsShown("Btn_Play"), "the battle pass opens, marked as not ready");
            CheckUiFitsScreen("battle pass");
            yield return Screenshot("04c-battle-pass");
            yield return ClickButton("Btn_CloseBattlePass");
            yield return WaitSeconds(0.3f);
            Check(IsShown("Btn_Play") && !IsShown("Pass_Season"), "and shuts by its back arrow");

            // Pointed at, a sticker button swells. No ring stands round it. (Story 053: dress-up is a sign
            // in the lobby; it can be pointed at once the camera is back from the battle pass.)
            yield return WaitUntil(() => IsShown("Btn_Customize"), 4f, "the square's view back");
            GameObject customize = GameObject.Find("Btn_Customize");
            _mousePosition = RectTransformUtility.WorldToScreenPoint(null, customize.GetComponent<RectTransform>().position);
            yield return WaitSeconds(0.4f);
            Check(customize.transform.localScale.x > 1.02f && !ui.FocusRing.gameObject.activeSelf, "a pointed-at button swells, with no ring round it: " + customize.transform.localScale.x);
            _mousePosition = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            yield return WaitSeconds(0.3f);

            // The mode cards, the chosen one in the middle.
            yield return ClickButton("Btn_ModeChip");
            yield return WaitSeconds(0.5f);
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Play && ui.CentredMode == ui.SelectedMode && IsShown("Btn_ModeSelect") && IsShown("Btn_ModePrev") && IsShown("Btn_ModeNext") && !IsShown("Btn_Play"),
                "modes: the chosen card in the middle, arrows either side: " + ui.CentredMode);
            CheckUiFitsScreen("menu modes");
            Check(!View.Preview.PodiumShowing, "away from home the podium is put away");
            // Story 118: the menu holds no city, so the lobby's stage stays behind the cards, without the monster's picture.
            Check(View.CameraRig.CurrentShot == GameCamera.Shot.Stage && View.Stage != null && View.Stage.gameObject.activeInHierarchy && !View.HasMap && !IsShown("Stage_Picture"),
                "and the cards are over the lobby's stage, the monster's picture put away: " + View.CameraRig.CurrentShot);
            yield return Screenshot("05-menu-modes");

            MenuMode start = ui.CentredMode;
            yield return ClickButton("Btn_ModeNext");
            yield return WaitSeconds(0.5f);
            Check(ui.CentredMode == (MenuMode)MenuModes.Wrap((int)start + 1), "the right arrow brings the next card to the middle: " + ui.CentredMode);

            // A drag to the left brings the next card too.
            var middle = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            yield return DragPointer(middle, middle - new Vector2(Screen.width * 0.36f, 0f), true);
            yield return WaitSeconds(0.6f);
            Check(ui.CentredMode == (MenuMode)MenuModes.Wrap((int)start + 2), "a drag to the left brings the next card: " + ui.CentredMode);
            for (int step = 2; step < MenuModes.Count; step++)
            {
                yield return ClickButton("Btn_ModeNext");
            }

            yield return WaitSeconds(0.6f);
            Check(ui.CentredMode == start, MenuModes.Count + " steps go round the ring: " + ui.CentredMode);
            yield return ClickButton("Btn_ModePrev");
            yield return WaitSeconds(0.6f);
            yield return Screenshot("06-menu-modes-turned");
            MenuMode chosen = ui.CentredMode;
            yield return ClickButton("Btn_ModeSelect");
            yield return WaitSeconds(0.3f);
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Home && ui.SelectedMode == chosen, "choosing a card makes it home's mode: " + ui.SelectedMode);

            // Escape steps back from the cards, and from home to the title.
            yield return ClickButton("Btn_ModeChip");
            yield return WaitSeconds(0.2f);
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Play, "the mode at the top opens the cards");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            yield return WaitSeconds(0.2f);
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Home && !IsShown("Btn_CloseSettings"), "Escape steps back home");
            yield return PulseKey(UnityEngine.InputSystem.Key.Escape);
            // The title stands over the opening's last scene, whose city is loaded for it (story 130).
            yield return WaitUntil(() => ui.TitleOpen && !AppSession.Current.Covered, TitleSceneSeconds, "Escape at home brings the title's scene up");
            yield return WaitSeconds(0.3f);
            Check(ui.TitleOpen && IsShown("Btn_Start") && IsShown("Btn_Settings") && IsShown("Btn_TitleQuit"), "Escape at home goes back to the title, with its settings and way out");
            CheckUiFitsScreen("title");
            yield return Screenshot("07-title");
            yield return WaitSeconds(0.5f);
            yield return PulseKey(UnityEngine.InputSystem.Key.Enter);
            yield return WaitSeconds(0.3f);
            Check(!ui.TitleOpen && ui.CurrentMenuPage == GameUI.MenuPage.Home, "and Enter comes back home");

            // A battle lists the online rooms (story 090), where opening one's own room is a button.
            ui.SelectModeForTesting(MenuMode.Versus3);
            yield return ClickButton("Btn_Play");
            yield return WaitUntil(() => Flow.State == AppState.FindingRooms, 3f, "the room list");
            Check(IsShown("Btn_Host") && IsShown("Btn_CloseRooms") && Flow.Settings.RoomSize == 3, "a 3-player battle lists the rooms, with a room of three to open");
            yield return Screenshot("08-rooms");
            yield return ClickButton("Btn_CloseRooms");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 3f, "back from the room list");
            Check(ui.CurrentMenuPage == GameUI.MenuPage.Home, "the room list returns home");
        }

        /// <summary>
        /// Phase 3: the monster a player plays is chosen in the dress-up window, and every player wears
        /// a colour of their own, on the monster's body and on the screens.
        /// </summary>
        IEnumerator CharacterScenario()
        {
            yield return WaitSeconds(1.5f);
            GameView view = View;
            Check(view.Monsters[0].Character == 0 && view.Monsters[1].Character == 1, "between games Mungchi and Todol stand in the city");
            Check(view.ColourOf(0) != view.ColourOf(1), "in colours of their own: " + view.ColourOf(0) + " and " + view.ColourOf(1));

            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.4f);
            Check(IsShown("Btn_CharacterNext") && UiText("Label_Character") == Strings.MonsterName0, "the dress-up window offers the monster to play, Mungchi to begin with: " + UiText("Label_Character"));
            MonsterView before = view.Monsters[0];
            yield return ClickButton("Btn_CharacterNext");
            yield return WaitSeconds(0.5f);
            Check(Flow.Settings.LookCharacter == 1 && view.Monsters[0].Character == 1 && view.Monsters[0] != before && before == null, "the next monster is Todol, drawn by a new object: " + view.Monsters[0].name);
            Check(view.Preview.Target == view.Monsters[0] && UiText("Label_Character") == Strings.MonsterName1, "the preview films the new monster, and the plate names it");
            // 2026-11-29: the dress-up window turns the lobby's camera to its shop, and films the monster on its
            // podium from the front into its own picture (it used to film it in the city, sometimes from behind).
            Check(view.Preview.Showing && view.Preview.Cutout && view.Preview.PodiumShowing && !view.Preview.FilmingStage, "dress-up films the monster on its podium, from the front, in its own picture");
            Check(GameObject.Find("Btn_TintNext") == null, "there is no colour to dress up in: colour tells players apart in a game");
            Check(view.Monsters[0].TintIndex == 1 && view.Monsters[1].Character == 0 && view.Monsters[1].TintIndex == 0, "Todol wears its own green, and the menu's other monster is Mungchi in pink");
            CheckUiFitsScreen("dress-up window with the monster row");
            yield return Screenshot("01-customize-todol");
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);

            // Story 049: home wears the chosen monster's colour on the podium, and the profile names the
            // monster. Since story 052 play keeps its pink whatever the monster: pink is the main action's.
            Color play = GameObject.Find("Btn_Play").GetComponent<Image>().color;
            Check(ColourGap(View.Preview.PodiumColour, CharacterTheme.DeepOf(1)) < 0.01f && View.Preview.PodiumShowing
                && UiText("Profile_Name") == Strings.MonsterName1,
                "home turns Todol's mint on the podium, and the profile names Todol: " + UiText("Profile_Name"));
            Check(play.r > 0.85f && play.g < 0.6f && play.b > 0.55f, "and play stays pink: " + play);
            yield return Screenshot("01b-home-todol-mint");

            // In a game: my monster and colour; the other player's in another colour.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            int mine = view.LocalSlot;
            int theirs = 1 - mine;
            Check(view.Monsters[mine].Character == 1 && view.ColourOf(mine) == 1, "I play Todol in its green");
            Check(view.ColourOf(theirs) != view.ColourOf(mine), "the opponent wears another colour: " + view.ColourOf(theirs));
            Check(ColourGap(GameObject.Find("Hud_Health" + mine).GetComponent<Image>().color, PlayerColors.Of(1, false)) < 0.01f, "my health bar wears my colour");

            // Two Todols: the later seat takes the first colour nobody has.
            Flow.Session.SetLookForTesting(theirs, NetProtocol.PackLook(0, 0, 0, 1));
            yield return WaitSeconds(0.3f);
            Check(view.Monsters[theirs].Character == 1 && view.ColourOf(mine) == 1 && view.ColourOf(theirs) == 2, "two Todols are told apart: the later takes yellow, " + view.ColourOf(theirs));
            Check(ColourGap(GameObject.Find("Hud_Health" + theirs).GetComponent<Image>().color, PlayerColors.Of(view.ColourOf(theirs), false)) < 0.01f, "and the opponent's health bar follows");
            yield return WaitSeconds(0.8f);
            yield return Screenshot("02-two-todols-two-colours");

            // Colour assist paints the bodies from the colour-blind set too.
            Vector4 plain = view.Monsters[mine].BodyHue;
            Flow.Settings.ColorAssist = true;
            Flow.ApplySettings();
            yield return WaitSeconds(0.3f);
            Check(view.Monsters[mine].AssistedColours && view.Monsters[mine].BodyHue != plain, "colour assist repaints the bodies");
            yield return Screenshot("03-colour-assist-bodies");
            Flow.Settings.ColorAssist = false;
            Flow.ApplySettings();
        }

        /// <summary>
        /// Phase 4: a game of four against the AI, set on the board the "alone" plate opens: four
        /// monsters, four bars, the last standing wins, and the result has numbers for all four.
        /// </summary>
        IEnumerator SoloFourScenario()
        {
            yield return WaitSeconds(1.5f);
            var brains = new System.Collections.Generic.List<SkylineSquabble.AI.AiBrain>();
            Flow.AiCreated += brain => brains.Add(brain);
            yield return ClickButton("Btn_SoloSetup");
            yield return WaitSeconds(0.3f);
            Check(IsShown("SoloSetupCard") && UiText("Label_SoloPlayers") == string.Format(Strings.LobbyPlayersFormat, 2), "the board offers how many play, two to begin with");
            yield return ClickButton("Btn_SoloPlayersNext");
            yield return ClickButton("Btn_SoloPlayersNext");
            Check(Flow.Settings.SoloPlayers == 4 && UiText("Label_SoloPlayers") == string.Format(Strings.LobbyPlayersFormat, 4), "four players");
            CheckUiFitsScreen("solo setup board");
            yield return Screenshot("01-solo-setup-four");
            yield return ClickButton("Btn_SoloStart");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);

            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            Check(sim.PlayerCount == 4 && Latest.Count == 4 && View.ShownCount == 4 && brains.Count == 3, "four monsters, three of them the AI: " + sim.PlayerCount + ", " + brains.Count);
            for (int slot = 0; slot < 4; slot++)
            {
                Check(View.Monsters[slot].gameObject.activeInHierarchy, "monster " + slot + " is drawn");
            }

            Check(IsShown("Hud_Player2") && IsShown("Hud_Player3"), "the third and fourth have bars under the clock");
            var colours = new System.Collections.Generic.HashSet<int>();
            for (int slot = 0; slot < 4; slot++)
            {
                colours.Add(View.ColourOf(slot));
            }

            Check(colours.Count == 4, "four colours");
            yield return WaitSeconds(6f);
            yield return Screenshot("02-four-monsters");
            Log("after 6 s: health " + Latest.Monster0.Health + " / " + Latest.Monster1.Health + " / " + Latest.Monster2.Health + " / " + Latest.Monster3.Health);

            // The others go down one by one: the game goes on until one stands.
            foreach (SkylineSquabble.AI.AiBrain brain in brains)
            {
                brain.Passive = true;
            }

            sim.Monsters[mine].Health = Flow.Config.MaxHealth;
            int[] others = { (mine + 1) % 4, (mine + 2) % 4, (mine + 3) % 4 };
            sim.Monsters[others[0]].Health = 0f;
            yield return WaitSeconds(0.5f);
            Check(Latest.MatchPhase == MatchPhase.Fighting, "one down of four: the game goes on");
            Check(View.FoeSlot != others[0], "the beaten one is not the opponent any more");
            sim.Monsters[others[1]].Health = 0f;
            sim.Monsters[others[2]].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the last one standing");
            yield return WaitSeconds(0.8f);
            Check(Latest.Winner == mine, "the last one standing wins");
            Check(IsShown("Result_StatsGroup2") && IsShown("Result_StatsGroup3"), "the result has numbers for all four");
            string score = ResultScore();
            Check(score.Contains(Strings.ScoreSeparator.Trim()) && score.Contains(Flow.DisplayName(others[2])), "the score names everyone: " + score);
            CheckUiFitsScreen("result of four");
            yield return Screenshot("03-four-result");
        }

        /// <summary>
        /// Phase 4, the host of a room of three (with "lobby=manual"): the game waits until everyone
        /// is ready, starts with three, stops when one leaves, and goes back to the lobby.
        /// </summary>
        IEnumerator LobbyHostScenario()
        {
            Flow.Settings.PlayerName = "HOST";
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_Host");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 8f, "the lobby");
            Check(IsShown("Lobby_Seat0") && IsShown("Lobby_Seat3") && Flow.Session.RoomSize == 4, "a room has four seats to begin with");
            yield return WaitUntil(() => Flow.Session.PresentCount == 3, 30f, "two players joined");
            yield return WaitSeconds(1f);
            Check(Flow.State == AppState.Lobby && Flow.Session.Simulation == null, "nobody has started: not everyone is ready");
            // Story 050: the lobby has no stepper; the room's size is the mode chosen before opening it, so the test asks the flow.
            Flow.SetRoomSize(3);
            yield return WaitSeconds(0.3f);
            Check(Flow.Session.RoomSize == 3 && !IsShown("Lobby_Seat3"), "the host makes it a room of three");
            CheckUiFitsScreen("lobby of three");
            yield return Screenshot("04-lobby-three-waiting");
            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting, 40f, "the game, once everyone is ready");
            Check(Latest.Count == 3 && Flow.Session.Simulation.PlayerCount == 3, "a game of three");
            yield return WaitSeconds(1.5f);
            yield return Screenshot("05-host-game-of-three");

            // One leaves: the game stops for everyone, and the host takes the room back to the lobby.
            yield return WaitUntil(() => Flow.State == AppState.OpponentLeft, 40f, "a player left");
            float clock = Latest.PhaseTimer;
            yield return WaitSeconds(1f);
            Check(Flow.Session.Halted && Mathf.Approximately(clock, Latest.PhaseTimer), "the game has stopped");
            Check(Flow.Notice.Contains("LEAVER") && IsShown("Btn_NoticeLobby"), "the host is told who left, and can go back to the lobby: " + Flow.Notice);
            yield return Screenshot("06-host-player-left");
            yield return ClickButton("Btn_NoticeLobby");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 5f, "back in the lobby");
            Check(Flow.Session.PresentCount == 2 && !Flow.Session.LocalReady, "two left in the room, and nobody is ready");
            yield return WaitSeconds(4f);
        }

        /// <summary>A player of the lobby-host's room: "role=leave" leaves during the game, the other stays and follows the room back to the lobby.</summary>
        IEnumerator LobbyClientScenario()
        {
            bool leaves = Arg("--role") == "leave";
            Flow.Settings.PlayerName = leaves ? "LEAVER" : "STAYER";
            yield return WaitSeconds(1.5f);
            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.State == AppState.Lobby && Flow.Session != null && Flow.Session.LocalSlot >= 0, 20f, "in the lobby");
            yield return WaitSeconds(leaves ? 6f : 4f);
            Check(IsShown("Btn_Ready") && Flow.Session.PresentCount >= 2, "the lobby lists the room with a way to say ready");
            if (!leaves)
            {
                yield return Screenshot("07-client-lobby");
            }

            yield return ClickButton("Btn_Ready");
            yield return WaitUntil(() => IsFighting, 40f, "the game");
            Check(Latest.Count == 3, "a game of three here too");
            if (leaves)
            {
                yield return WaitSeconds(4f);
                Flow.ReturnToMenu();
                yield return WaitSeconds(2f);
                yield break;
            }

            yield return WaitUntil(() => Flow.State == AppState.OpponentLeft, 30f, "the game stops");
            Check(Flow.Notice.Contains("LEAVER") && !IsShown("Btn_NoticeLobby") && IsShown("Btn_NoticeMenu"), "the player is told who left; only the host can take the room back: " + Flow.Notice);
            yield return Screenshot("08-client-player-left");
            yield return WaitUntil(() => Flow.State == AppState.Lobby, 30f, "back in the lobby with the host");
            Check(Flow.Session.PresentCount == 2 && !Flow.Session.LocalReady, "two in the room, ready again to be said");
            yield return Screenshot("09-client-back-in-lobby");
        }

        /// <summary>A large building with flat open ground 9 to 14 m in front of one of its faces.</summary>
        bool FindStandInFront(GameSimulation sim, out int wall, out Vector2 stand)
        {
            Vector2[] sides = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != BuildingSize.Large || sim.Buildings[i].Phase != BuildingPhase.Standing)
                {
                    continue;
                }

                float half = Flow.Config.SpecOf(Layout[i].Size).FootprintHalfSize;
                foreach (Vector2 side in sides)
                {
                    Vector2 spot = Layout[i].Position + (side * (half + Flow.Config.MonsterRadius + 6f));
                    if (IsOpenGround(spot, i))
                    {
                        wall = i;
                        stand = spot;
                        return true;
                    }
                }
            }

            wall = -1;
            stand = Vector2.zero;
            return false;
        }

        bool IsOpenGround(Vector2 spot, int except)
        {
            for (int j = 0; j < Layout.Length; j++)
            {
                if (j != except && CollisionMath.DistanceToSquare(spot, Layout[j].Position, Flow.Config.SpecOf(Layout[j].Size).FootprintHalfSize) < Flow.Config.MonsterRadius + 1f)
                {
                    return false;
                }
            }

            foreach (StaticBlocker blocker in Flow.Config.BuildBlockers())
            {
                if (CollisionMath.DistanceToBox(spot, blocker.Center, blocker.HalfSize) < Flow.Config.MonsterRadius + 1f)
                {
                    return false;
                }
            }

            float limit = Flow.Config.ArenaHalfSize - 10f;
            return Mathf.Abs(spot.x) < limit && Mathf.Abs(spot.y) < limit;
        }

        /// <summary>The host runs its monster round the plaza's fountain at an even speed, for the client to watch.</summary>
        IEnumerator NetSmoothHostScenario()
        {
            yield return WaitSeconds(1.5f);
            Flow.HostOnline();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            float seconds = float.TryParse(Arg("--seconds"), out float parsed) ? parsed : 14f;
            float started = Time.unscaledTime;
            float worst = 0f;
            bool placed = false;
            Vector2 placedAt = Vector2.zero;
            while (Time.unscaledTime - started < seconds)
            {
                MonsterState me = sim.Monsters[mine];
                if (placed)
                {
                    // Nothing in the plaza may push the monster off the line it was put on.
                    worst = Mathf.Max(worst, (me.Position - placedAt).magnitude);
                }

                float angle = (Time.unscaledTime - started) * CircleRadiansPerSecond;
                placedAt = CircleCentre + (new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * CircleRadius);
                me.Position = placedAt;
                me.Velocity = Vector2.zero;
                me.Facing = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
                placed = true;
                yield return null;
            }

            Check(worst < 0.05f, "nothing pushed the host's monster off its circle: " + worst.ToString("F3") + " m");
            yield return WaitSeconds(4f);
        }

        /// <summary>
        /// Joins, takes states in bunches ("bunch" seconds apart, 0.133 by default: four sends), and
        /// counts the frames in which the host's monster, running at an even speed, stood still or
        /// jumped. With "draw=arrival" the client draws as it did before the fix.
        /// </summary>
        IEnumerator NetSmoothClientScenario()
        {
            yield return WaitSeconds(1.5f);
            float bunch = float.TryParse(Arg("--bunch"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) ? parsed : 0.133f;
            bool arrival = Arg("--draw") == "arrival";
            yield return JoinByAddress();
            yield return WaitUntil(() => Flow.Session != null, 20f, "joined");
            Flow.Session.BunchSecondsForTesting = bunch;
            View.ArrivalDrawingForTesting = arrival;
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitSeconds(SmoothSettleSeconds);

            int foe = 1 - View.LocalSlot;
            int frames = 0;
            int stalls = 0;
            int jumps = 0;
            int starvedBefore = View.StarvedFrames;
            Vector2 previous = View.Monsters[foe].Position;
            float started = Time.unscaledTime;
            while (Time.unscaledTime - started < SmoothMeasureSeconds)
            {
                yield return null;
                Vector2 now = View.Monsters[foe].Position;
                float moved = (now - previous).magnitude;
                float expected = CircleSpeed * Time.unscaledDeltaTime;
                previous = now;
                frames++;
                if (moved < expected * StallShare)
                {
                    stalls++;
                }
                else if (moved > (expected * JumpMultiple) + 0.05f)
                {
                    jumps++;
                }
            }

            string drawing = arrival ? "by arrival, 0.1 s behind (before the fix)" : "on the host's clock, " + View.DrawDelay.ToString("F3") + " s behind, jitter " + View.ArrivalJitter.ToString("F3");
            Log("smooth: bunch " + bunch.ToString("F3") + " s, drawn " + drawing + ": " + frames + " frames, " + stalls + " stood still, " + jumps + " jumped, " + (View.StarvedFrames - starvedBefore) + " starved");
            float allowed = frames * AllowedHitchShare;
            Check(stalls <= allowed && jumps <= allowed,
                "the other monster moves smoothly with states arriving in bunches " + bunch.ToString("F3") + " s apart: " + stalls + " frames stood still and " + jumps + " jumped of " + frames);
        }

        /// <summary>
        /// Story 047: Joreumi and Suyeomi join the monsters a player can play. The dress-up window
        /// offers them after Todol, each in its own colour, and a game of four against the AI has all
        /// four monsters, every one in the colour it was made in.
        /// </summary>
        IEnumerator NewMonstersScenario()
        {
            yield return WaitSeconds(1.5f);
            GameView view = View;
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.4f);
            for (int clicks = 0; clicks < NetProtocol.LookCharacterCount && Flow.Settings.LookCharacter != 2; clicks++)
            {
                yield return ClickButton("Btn_CharacterNext");
                yield return WaitSeconds(0.3f);
            }

            string[] files = { "01-customize-joreumi", "02-customize-suyeomi" };
            for (int character = 2; character <= 3; character++)
            {
                if (character == 3)
                {
                    yield return ClickButton("Btn_CharacterNext");
                }

                yield return WaitSeconds(1.2f);
                string name = Strings.CharacterNames[character];
                Check(Flow.Settings.LookCharacter == character && view.Monsters[0].Character == character && UiText("Label_Character") == name,
                    "the dress-up window offers monster " + character + ", " + name + ": " + UiText("Label_Character"));
                Check(view.Preview.Target == view.Monsters[0] && view.Monsters[0].TintIndex == character, name + " is filmed in its own colour, " + view.Monsters[0].TintIndex);
                CheckUiFitsScreen("dress-up window showing " + name);
                yield return Screenshot(files[character - 2]);
            }

            yield return ClickButton("Btn_CharacterNext");
            yield return WaitSeconds(0.5f);
            Check(Flow.Settings.LookCharacter == 0 && UiText("Label_Character") == Strings.MonsterName0, "after Suyeomi the row comes round to Mungchi");
            yield return ClickButton("Btn_CharacterNext");
            yield return ClickButton("Btn_CharacterNext");
            yield return WaitSeconds(0.3f);
            Check(Flow.Settings.LookCharacter == 2, "Joreumi is chosen to play");
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);

            // Four against the AI: I play Joreumi, the AI the three others by turns.
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_SoloSetup");
            yield return WaitSeconds(0.3f);
            for (int clicks = 0; clicks < 3 && Flow.Settings.SoloPlayers != 4; clicks++)
            {
                yield return ClickButton("Btn_SoloPlayersNext");
            }

            Check(Flow.Settings.SoloPlayers == 4, "four players");
            yield return ClickButton("Btn_SoloStart");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            int mine = view.LocalSlot;
            Check(view.Monsters[mine].Character == 2, "I play Joreumi");
            var played = new System.Collections.Generic.HashSet<int>();
            for (int slot = 0; slot < 4; slot++)
            {
                MonsterView monster = view.Monsters[slot];
                played.Add(monster.Character);
                Check(monster.gameObject.activeInHierarchy && view.ColourOf(slot) == monster.Character,
                    "slot " + slot + " is " + Strings.CharacterNames[monster.Character] + " in its own colour: " + view.ColourOf(slot));
            }

            Check(played.Count == 4, "all four monsters are in the game: " + string.Join(",", played));
            yield return WaitSeconds(2f);
            yield return Screenshot("03-four-monsters-own-colours");

            // The third and fourth seats end the game wearing the two new monsters, whose own colours
            // are the spare ones. A game of two follows with two Todols: the seats left empty must not
            // keep yellow and blue, so the second Todol still takes yellow, not pink.
            GameSimulation sim = Flow.Session.Simulation;
            Flow.Session.SetLookForTesting(2, NetProtocol.PackLook(0, 0, 0, 2));
            Flow.Session.SetLookForTesting(3, NetProtocol.PackLook(0, 0, 0, 3));
            yield return WaitSeconds(0.3f);
            for (int slot = 0; slot < 4; slot++)
            {
                sim.Monsters[slot].Health = slot == mine ? Flow.Config.MaxHealth : 0f;
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 5f, "the game of four is over");
            yield return WaitSeconds(2.5f);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            Flow.Settings.SoloPlayers = 2;
            Flow.Settings.LookCharacter = 1;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            mine = view.LocalSlot;
            int theirs = 1 - mine;
            Flow.Session.SetLookForTesting(theirs, NetProtocol.PackLook(0, 0, 0, 1));
            yield return WaitSeconds(0.5f);
            Check(view.Monsters[mine].Character == 1 && view.Monsters[theirs].Character == 1 && view.ColourOf(mine) == 1 && view.ColourOf(theirs) == 2,
                "after a game of four, two Todols are told apart by green and yellow: " + view.ColourOf(mine) + " and " + view.ColourOf(theirs));
            yield return Screenshot("04-two-todols-after-four");
        }
    }
}
#endif
