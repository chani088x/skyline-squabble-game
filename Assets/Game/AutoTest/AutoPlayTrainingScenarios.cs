#if AUTOTEST
using System.Collections;
using System.Text.RegularExpressions;
using System.IO;
using System.Linq;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using Unity.Netcode;
using SkylineSquabble.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks the scene flow, the training course, its quest and inventory screens, and saving.</summary>
    public sealed partial class AutoPlayDriver
    {
        const int DeviceStart = 0;
        const int DevicePlate = 1;
        const int DeviceGate = 2;
        const int DeviceGateCheckpoint = 3;
        const int DeviceKey = 4;
        const int DeviceSnack = 5;
        const int DeviceLockedGate = 6;
        const int DeviceMoat = 7;
        const int DeviceRaft = 8;
        const int DeviceFarBank = 9;
        const int DeviceTrophy = 10;

        TrainingDirector Director => Flow.Training;
        GameSimulation Sim => Flow.Session.Simulation;
        DeviceState Device(int index) => Sim.Devices[index];

        /// <summary>The round score and the set's rule the result worked out (no longer shown on screen, 2026-11-29).</summary>
        static string ResultScore()
        {
            return FindAnyObjectByType<GameUI>()?.ResultScoreLine ?? "(no result)";
        }

        static string UiText(string objectName)
        {
            // A line of the result's window is read with the window open (story 051).
            FindAnyObjectByType<GameUI>()?.ShowResultDetailsOf(objectName);
            GameObject found = GameObject.Find(objectName);
            return found != null ? found.GetComponent<Text>().text : "(missing " + objectName + ")";
        }

        /// <summary>Walks in a straight line with the movement keys; for inside the course, where there are no roads to follow.</summary>
        IEnumerator WalkStraight(Vector2 target, float arriveWithin, float timeout, string label)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while ((SimMe.Position - target).magnitude > arriveWithin)
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    StopMoving();
                    Fail("could not walk to " + label + ": stopped at " + SimMe.Position);
                    yield break;
                }

                HoldMove((target - SimMe.Position).normalized);
                yield return null;
            }

            StopMoving();
            yield return null;
        }

        /// <summary>Goes from the menu to the training ground and waits for the match there.</summary>
        /// <summary>
        /// What the old menu's training line read, worked out from the training card (story 049):
        /// plain "training" with no run, "done" once finished, "continue (step n)" with a run saved.
        /// </summary>
        static string TrainingLine()
        {
            GameObject card = MenuFind("Mode_" + MenuMode.Training);
            Transform metaObject = card != null ? card.transform.Find("Mode_TrainingMeta") : null;
            if (metaObject == null)
            {
                return "(missing training card)";
            }

            string meta = metaObject.GetComponent<Text>().text;
            if (meta.Length == 0)
            {
                return Strings.Training;
            }

            if (meta == Strings.TrainingDoneTag)
            {
                return meta;
            }

            System.Text.RegularExpressions.Match step = Regex.Match(meta, "[0-9]+");
            return step.Success ? string.Format(Strings.TrainingContinueFormat, int.Parse(step.Value)) : meta;
        }

        IEnumerator EnterTraining(string button)
        {
            yield return WaitSeconds(0.6f);
            yield return ClickButton(button);
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the loading screen comes up");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && Flow.TrainingScene, 40f, "the training scene is loaded");
            yield return WaitUntil(() => Flow.Session != null && IsFighting && Director.Tracker != null, 15f, "the training match is running");
            yield return WaitSeconds(0.4f);
        }

        IEnumerator JumpOnce()
        {
            SetKey(Key.Space, true);
            yield return WaitUntil(() => SimMe.IsAirborne, 1f, "jumped");
            yield return WaitUntil(() => !SimMe.IsAirborne, 3f, "landed");
            SetKey(Key.Space, false);
            yield return null;
            yield return null;
        }

        IEnumerator DashOnce()
        {
            yield return WaitUntil(() => SimMe.DashCooldown <= 0f, 3f, "dash is ready");
            yield return PulseKey(Key.LeftShift);
            yield return WaitSeconds(0.3f);
        }

        IEnumerator BootScenario()
        {
            AppSession app = AppSession.Current;
            // Boot, the menu, training, the lobby the home screen shows (story 053), and the city's map (story 118).
            Check(SceneManager.sceneCountInBuildSettings == 5, "the game is built from five scenes: " + SceneManager.sceneCountInBuildSettings);
            Check(SceneManager.GetActiveScene().name == AppSession.MainScene, "the Boot scene handed over to the menu scene: " + SceneManager.GetActiveScene().name);
            Check(app.LoadCount == 1 && app.CurrentScene == AppSession.MainScene, "one scene load has happened so far: " + app.LoadCount);
            Log("first load took " + app.LastLoadSeconds.ToString("F2") + " s");
            Check(app.gameObject.scene.name == "DontDestroyOnLoad", "the session object lives outside the scenes: " + app.gameObject.scene.name);
            Check(GameObject.Find("Boot") == null, "the Boot scene itself is gone");
            Check(GameObject.Find("LoadingCanvas") == null, "the loading screen is hidden once the scene is ready");
            Check(FindObjectsByType<NetworkManager>(FindObjectsSortMode.None).Length == 1, "there is one network manager");
            float createdAt = app.CreatedAt;
            yield return Screenshot("01-menu-after-boot");

            // Watch a scene change: the loading screen covers it and its bar only moves forward.
            yield return WaitSeconds(0.5f);
            yield return ClickButton("Btn_Training");
            float last = -1f;
            bool forward = true;
            bool shown = false;
            bool pictured = false;
            float highest = 0f;
            float until = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < until && (!shown || app.IsLoading))
            {
                if (app.IsLoading)
                {
                    shown = true;
                    forward &= app.Progress >= last - 0.0001f;
                    last = app.Progress;
                    highest = Mathf.Max(highest, app.Progress);
                    GameObject canvas = GameObject.Find("LoadingCanvas");
                    if (!pictured && canvas != null && canvas.GetComponent<CanvasGroup>().alpha >= 0.99f && app.Progress > 0.2f)
                    {
                        pictured = true;
                        Check(UiText("Loading_Percent").EndsWith("%") && UiText("Loading_Tip").Length > 5, "the loading screen shows progress and a tip: " + UiText("Loading_Percent"));
                        yield return Screenshot("02-loading-screen");
                    }
                }

                yield return null;
            }

            Check(shown && pictured, "the loading screen was shown during the change");
            Check(forward && highest >= 0.99f, "the progress bar only moved forward and reached the end: " + highest);
            Check(SceneManager.GetActiveScene().name == AppSession.TrainingScene && SceneManager.sceneCount == 1, "the training scene replaced the menu scene");
            Check(app.LoadCount == 2 && Mathf.Approximately(app.CreatedAt, createdAt), "the same session object carried over: load " + app.LoadCount);
            Check(app.LastLoadSeconds >= 0.6f, "the loading screen stays long enough to read: " + app.LastLoadSeconds.ToString("F2") + " s");
            Check(FindObjectsByType<NetworkManager>(FindObjectsSortMode.None).Length == 1, "there is still one network manager");
            Check(FindObjectsByType<GameFlow>(FindObjectsSortMode.None).Length == 1 && Flow.TrainingScene, "the training scene has its own game systems");
            yield return WaitUntil(() => Flow.Session != null && IsFighting, 15f, "the training match starts by itself");
            Check(GameObject.Find("Menu") == null, "the training scene shows no menu");
            yield return Screenshot("03-training-scene");
        }

        IEnumerator TrainingScenario()
        {
            yield return EnterTraining("Btn_Training");
            GameConfig config = Flow.Config;
            CourseLayout course = config.Course;
            QuestTracker tracker = Director.Tracker;
            CourseView view = FindAnyObjectByType<CourseView>();

            // The scene and the course.
            // The training ground has no defence force: the tutorial's tank step, the only thing that used it, is gone (story 125).
            Check(Flow.Defence == null && FindAnyObjectByType<DefenceForce>() == null, "the training ground has no defence force");
            Check(Sim.Devices.Length == 11 && view.Pieces.Length == Sim.Devices.Length, "every device has a kit piece: " + view.Pieces.Length);
            Check(view.FenceSections > 60, "the fences are built from sections: " + view.FenceSections);
            Check(Layout.Length - TowerCount() == config.City.Buildings.Length + course.ExtraBuildings.Length, "the course adds its practice buildings to the city's (the towers, story 081, come after)");
            Check(View.City.TrafficSystem.CarsOnLine(true, 100f) == 0 && View.City.TrafficSystem.CarsOnLine(false, 60f) == 0, "no traffic drives through the course");
            Check(Mathf.Approximately(SimMe.Health, 80f), "the monster starts a little hurt: " + SimMe.Health);
            Check(Flow.DisplayName(1 - View.LocalSlot) == Strings.DummyName, "the opponent is the practice dummy");
            Check((SimMe.Position - course.Spawns[0]).magnitude < 1f, "the monster starts on the start pad");
            Check(tracker.Stage == 0 && UiText("Quest_Stage") == string.Format(Strings.QuestStageFormat, 1, 6), "the quest tracker shows the first of six quests: " + UiText("Quest_Stage"));
            Check(UiText("Quest_Title") == "몸 풀기" && UiText("Quest_Objective0").Contains("0/3"), "the first quest lists its objectives: " + UiText("Quest_Objective0"));
            Check(UiText("Quest_Hint").Contains("[Space]") && UiText("Quest_Hint").Contains("Shift"), "the hint names the keys the player has set: " + UiText("Quest_Hint"));
            Check(IsShown("Inventory") && UiText("Inv_Count0").Length == 0, "the inventory starts empty");
            Check(IsShown("Inv_Icon0") && IsShown("Inv_Icon1") && IsShown("Inv_Icon2"), "each slot has its picture (story 033)");
            Check(Director.SavesWritten >= 1 && AppSession.Current.Profile.TrainingStarted && File.Exists(SaveStore.FilePath), "standing on the start pad saved the run");
            Check(IsShown("Toast") && UiText("Toast") == Strings.CheckpointSaved, "a notice says the checkpoint was saved: " + UiText("Toast"));
            yield return Screenshot("04-training-start");

            // Quest 1: jump three times, dash twice.
            yield return JumpOnce();
            Check(UiText("Quest_Objective0").Contains("1/3"), "the tracker counts a jump: " + UiText("Quest_Objective0"));
            yield return JumpOnce();
            yield return JumpOnce();
            Check(Ui.ObjectiveLit(0), "a met objective is marked done: " + UiText("Quest_Objective0"));
            Check(tracker.Stage == 0, "the quest waits for its other objective");
            yield return DashOnce();
            yield return DashOnce();
            Check(tracker.Stage == 1 && UiText("Quest_Title") == "던지고 때리기", "finishing a quest brings the next: " + UiText("Quest_Title"));
            Check(Director.QuestAdvanced.LastValue == 1, "the quest-advanced event carried the new stage");

            // Quest 2: throw a building at the dummy, then slap it.
            int building = config.City.Buildings.Length;
            yield return WalkStraight(Layout[building].Position, Reach + 2f, 10f, "the practice building");
            AimAt(Layout[building].Position);
            yield return WaitSeconds(0.5f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.IsHolding, 3f, "lifted the practice building");

            // No lock-on since story 072: the crosshair is put on the dummy.
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.7f);
            // The aim stops on the dummy's body, so it is up to the body's width from its middle.
            float dummyWidth = View.Monsters[1 - View.LocalSlot].Hitbox.bounds.extents.x;
            Check((Flow.LocalInput.LastAim - SimFoe.Position).magnitude < dummyWidth + 1f, "aimed at the dummy: " + (Flow.LocalInput.LastAim - SimFoe.Position).magnitude.ToString("F1") + " m from its middle, its body " + dummyWidth.ToString("F1") + " m wide");
            _lookTarget = null;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Sim.Throws.Count == 0 && !SimMe.IsHolding, 4f, "the building landed");
            yield return WaitSeconds(0.9f);
            Check(Ui.ObjectiveLit(0), "hitting the dummy with a building is counted: " + UiText("Quest_Objective0"));
            Check(SimFoe.Health >= 1f, "the dummy cannot be beaten: " + SimFoe.Health);
            yield return WalkStraight(SimFoe.Position, config.SlapRange - 1.5f, 10f, "the dummy");
            yield return WaitSeconds(0.2f);
            yield return PulseSlap();
            yield return WaitSeconds(0.3f);
            Check(tracker.Stage == 2 && UiText("Quest_Title") == "발판과 문", "slapping the dummy finishes the second quest: " + UiText("Quest_Title"));

            // Quest 3: the gate is shut until the plate is pressed.
            yield return WalkStraight(new Vector2(84f, 52f), 2f, 10f, "the middle of the west room");
            yield return WalkStraight(new Vector2(92f, 40f), 2f, 10f, "the gate");
            HoldMove(Vector2.right);
            yield return WaitSeconds(1.2f);
            StopMoving();
            Check(SimMe.Position.x <= 100f - 0.5f - config.MonsterRadius + 0.1f && Device(DeviceGate).Open <= 0f, "the shut gate stops the monster: x " + SimMe.Position.x.ToString("F1"));
            AimAt(course.Devices[DeviceGate].Position);
            yield return WaitSeconds(0.5f);
            _lookTarget = null;
            yield return Screenshot("05-gate-shut");
            yield return WalkStraight(new Vector2(84f, 60f), 2f, 10f, "the way north");
            yield return WalkStraight(course.Devices[DevicePlate].Position, 1.5f, 10f, "the pressure plate");
            yield return WaitUntil(() => Device(DeviceGate).Open >= 1f, 3f, "the gate opens");
            yield return null;
            Check(Device(DevicePlate).Active && view.Pieces[DevicePlate].Lit && view.Pieces[DevicePlate].Amount >= 1f, "the plate is pressed down and lit");
            Check(view.Pieces[DeviceGate].Amount >= 1f, "the gate's leaf has slid away");
            Check(Ui.ObjectiveLit(0), "pressing the plate is counted");
            Check(Director.DeviceChanged.RaiseCount >= 2, "the device-changed event was raised for the plate and the gate: " + Director.DeviceChanged.RaiseCount);
            yield return Screenshot("06-plate-pressed");
            yield return WalkStraight(new Vector2(84f, 60f), 2f, 10f, "the way back");
            yield return WalkStraight(new Vector2(92f, 40f), 2f, 10f, "the gate again");
            Check(Device(DevicePlate).Active, "the plate stays on after the monster leaves");
            int savesBefore = Director.SavesWritten;
            yield return WalkStraight(course.Devices[DeviceGateCheckpoint].Position, 2f, 10f, "the checkpoint past the gate");
            yield return WaitSeconds(0.2f);
            Check(tracker.Stage == 3 && SimMe.Checkpoint == DeviceGateCheckpoint, "walking through the open gate finishes the third quest");
            Check(Director.SavesWritten == savesBefore + 1 && view.Pieces[DeviceGateCheckpoint].Lit, "the checkpoint saved the run and its flag changed colour");
            IntEventListener[] listeners = FindObjectsByType<IntEventListener>(FindObjectsSortMode.None);
            Check(listeners.Length == 2 && listeners.Sum(listener => listener.Heard) >= 2, "the scene's event listeners heard the checkpoints: " + listeners.Sum(listener => listener.Heard));

            // Quest 4 and 5: the locked gate needs the key.
            yield return WalkStraight(new Vector2(110f, 51.2f), 0.6f, 10f, "the locked gate");
            yield return WaitSeconds(0.5f);
            Check(!Device(DeviceLockedGate).Active && Device(DeviceLockedGate).Open <= 0f && view.Pieces[DeviceLockedGate].LockMark.activeSelf, "without a key the locked gate stays shut and shows its padlock");
            yield return WalkStraight(course.Devices[DeviceKey].Position, 2f, 10f, "the key");
            yield return WaitSeconds(0.2f);
            Check(SimMe.Items[(int)ItemKind.Key] == 1 && UiText("Inv_Count0") == string.Format(Strings.ItemCountFormat, 1), "the key is in the inventory: " + UiText("Inv_Count0"));
            Check(!view.Pieces[DeviceKey].gameObject.activeSelf, "the key is gone from the ground");
            Check(UiText("Toast") == string.Format(Strings.ItemPickedFormat, Strings.ItemNames[0]), "a notice names the item: " + UiText("Toast"));
            yield return Screenshot("07-key-in-inventory");
            yield return WalkStraight(course.Devices[DeviceSnack].Position, 2f, 10f, "the snack");
            yield return WaitSeconds(0.2f);
            Check(SimMe.Items[(int)ItemKind.Snack] == 1, "the snack is picked up");
            float hurt = SimMe.Health;
            yield return PulseKey(Key.E);
            yield return WaitSeconds(0.2f);
            Check(SimMe.Items[(int)ItemKind.Snack] == 0 && SimMe.Health > hurt && UiText("Inv_Count1").Length == 0, "eating the snack heals and uses it up: " + hurt + " to " + SimMe.Health);
            Check(tracker.Stage == 4 && UiText("Quest_Title") == "물 건너기", "the fourth quest is finished: " + UiText("Quest_Title"));

            yield return WalkStraight(new Vector2(110f, 51.2f), 0.6f, 10f, "the locked gate with the key");
            yield return WaitUntil(() => Device(DeviceLockedGate).Open >= 1f, 3f, "the locked gate opens");
            yield return null;
            Check(SimMe.Items[(int)ItemKind.Key] == 0 && !view.Pieces[DeviceLockedGate].LockMark.activeSelf, "the key is used up and the padlock is gone");
            Check(Ui.ObjectiveLit(0), "unlocking the gate is counted");

            // The water stops a monster on foot.
            yield return WaitUntil(() => Device(DeviceRaft).Travel > 0.4f, 12f, "the raft is away from this bank");
            HoldMove(Vector2.up);
            yield return WaitSeconds(0.9f);
            StopMoving();
            Check(SimMe.Position.y <= 55.7f, "the water stops the monster while the raft is away: z " + SimMe.Position.y.ToString("F1"));
            AimAt(course.Devices[DeviceMoat].Position);
            yield return WaitSeconds(0.5f);
            _lookTarget = null;
            yield return Screenshot("08-water-and-raft");

            // Ride the raft across.
            yield return WalkStraight(new Vector2(110f, 51f), 1f, 5f, "back from the water");
            yield return WaitUntil(() => Device(DeviceRaft).Travel <= 0f && Device(DeviceRaft).Pause > 1.2f, 15f, "the raft waits at this bank");
            yield return WalkStraight(new Vector2(110f, 60f), 1.2f, 3f, "the raft");
            Check(Sim.IsOnPlatform(SimMe.Position), "the monster stands on the raft");
            yield return WaitUntil(() => Device(DeviceRaft).Travel >= 1f, 8f, "the raft reaches the far bank");
            Check(Mathf.Abs(SimMe.Position.x - Device(DeviceRaft).Position.x) < 1.5f && SimMe.Position.x > 120f, "the raft carried the monster across: x " + SimMe.Position.x.ToString("F1"));
            Check(Mathf.Abs(view.Pieces[DeviceRaft].transform.position.x - Device(DeviceRaft).Position.x) < 0.1f, "the raft is drawn where it is");
            yield return Screenshot("09-on-the-raft");
            yield return WalkStraight(new Vector2(127.5f, 67.5f), 1.5f, 5f, "the far bank");
            yield return WalkStraight(course.Devices[DeviceFarBank].Position, 2f, 8f, "the checkpoint on the far bank");
            yield return WaitSeconds(0.2f);
            Check(tracker.Stage == 5 && SimMe.Checkpoint == DeviceFarBank, "crossing the water finishes the fifth quest");

            // The R key returns to the last checkpoint.
            yield return WalkStraight(new Vector2(129f, 80f), 1.5f, 8f, "a little further on");
            yield return PulseKey(Key.R);
            yield return WaitSeconds(0.2f);
            Check((SimMe.Position - course.Devices[DeviceFarBank].Position).magnitude < 1f, "the return key puts the monster back on its checkpoint");

            // Quest 6: the trophy finishes the training.
            yield return WalkStraight(course.Devices[DeviceTrophy].Position, 2f, 10f, "the trophy");
            yield return WaitSeconds(0.4f);
            SaveData profile = AppSession.Current.Profile;
            Check(Director.IsComplete && tracker.IsComplete, "picking up the trophy completes the training");
            Check(Director.TrainingCompleted.RaiseCount == 1, "the training-completed event was raised once");
            Check(profile.TrainingCompleted && !profile.TrainingStarted && profile.BestSeconds > 5f, "the save records the finished run and its time: " + profile.BestSeconds.ToString("F1") + " s");
            Check(IsShown("TrainingDone") && UiText("Training_Time").Contains(":"), "the finish screen shows the time: " + UiText("Training_Time"));
            Check(!IsShown("Toast"), "no notice is drawn over the finish screen");
            Check(!IsShown("Hud") && !IsShown("Inventory"), "nor is the HUD (story 033)");
            AchievementTracker achievements = AppSession.Current.Achievements;
            Check(achievements.Count(AchievementKind.TrainingFinished) == 1 && profile.Achievements.Length == AchievementTracker.KindCount
                && profile.Achievements[(int)AchievementKind.TrainingFinished] == 1, "finishing the training is counted towards its achievement and saved");
            Check(achievements.Count(AchievementKind.Slaps) == 0 && achievements.Count(AchievementKind.ThrowHits) == 0 && achievements.Count(AchievementKind.RoundsWon) == 0,
                "practice on the dummy is not counted as match play");
            Check(IsShown("Achievement_Toast") && UiText("Achievement_ToastTitle").Length > 0, "the unlock notice comes up at the side: " + UiText("Achievement_ToastTitle"));
            CheckUiFitsScreen("finish screen with the unlock notice");
            Check(FreePointerShown, "the pointer is free on the finish screen, the game's own cursor drawn");
            yield return Screenshot("10-training-complete");

            // Back to the menu scene, and a normal match still starts there.
            yield return ClickButton("Btn_TrainingToMenu");
            yield return WaitUntil(() => AppSession.Current.IsLoading, 3f, "the loading screen comes up again");
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && !Flow.TrainingScene, 40f, "the menu scene is back");
            yield return WaitSeconds(0.6f);
            Check(SceneManager.GetActiveScene().name == AppSession.MainScene && AppSession.Current.LoadCount == 3, "back in the menu scene after three loads");
            Check(TrainingLine() == Strings.TrainingDoneTag, "the menu shows the training is done: " + TrainingLine());
            Check(MenuFind("Btn_TrainingNew") == null, "there is no unfinished run to continue");
            Check(FindObjectsByType<NetworkManager>(FindObjectsSortMode.None).Length == 1, "there is still one network manager");
            yield return Screenshot("11-menu-after-training");
            Flow.AiCreated += brain => brain.Passive = true;
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "a normal match after training");
            Check(Sim.Devices.Length == 0 && Layout.Length - TowerCount() == Flow.Config.City.Buildings.Length, "the normal match has no course in it");
            Check(Flow.DisplayName(1 - View.LocalSlot) != Strings.DummyName && Mathf.Approximately(SimMe.Health, Flow.Config.MaxHealth), "the normal match has its usual opponent and full health");
        }

        /// <summary>First half of the save test: get part of the way and quit.</summary>
        IEnumerator TrainingSaveScenario()
        {
            Check(MenuFind("Btn_TrainingNew") == null && TrainingLine() == Strings.Training, "with no save the menu offers plain training");
            yield return EnterTraining("Btn_Training");
            CourseLayout course = Flow.Config.Course;
            yield return JumpOnce();
            yield return JumpOnce();
            yield return JumpOnce();
            yield return DashOnce();
            yield return DashOnce();
            Check(Director.Tracker.Stage == 1, "the first quest is done");

            // The long walks are skipped by placing the monster; the devices still react as in play.
            SimMe.Position = course.Devices[DevicePlate].Position;
            yield return WaitUntil(() => Device(DeviceGate).Open >= 1f, 3f, "the gate opens");
            SimMe.Position = course.Devices[DeviceGateCheckpoint].Position;
            yield return WaitUntil(() => SimMe.Checkpoint == DeviceGateCheckpoint, 2f, "the checkpoint past the gate");
            yield return WaitSeconds(0.3f);
            int[] counts = Director.Tracker.ExportCounts();
            Log("saved at stage " + Director.Tracker.Stage + " with counts " + string.Join(",", counts) + " after " + Director.ElapsedSeconds.ToString("F1") + " s");
            Check(AppSession.Current.Profile.Stage == 1 && AppSession.Current.Profile.Course.Checkpoint == DeviceGateCheckpoint, "the save holds the quest and the checkpoint");

            // Picked up after the save: this must not survive.
            SimMe.Position = course.Devices[DeviceKey].Position;
            yield return WaitUntil(() => SimMe.Items[(int)ItemKind.Key] == 1, 2f, "the key is taken after the save");
            string text = File.ReadAllText(SaveStore.FilePath);
            Check(text.Contains("\"TrainingStarted\": true") && text.Contains("\"Version\": 1"), "the save file is readable text with a version");
            yield return Screenshot("12-before-quitting");
        }

        /// <summary>Second half of the save test, in a new run of the game: continue, then start over.</summary>
        IEnumerator TrainingLoadScenario()
        {
            SaveData profile = AppSession.Current.Profile;
            Check(SaveStore.LastResult == SaveLoadResult.Loaded && profile.TrainingStarted && profile.Stage == 1, "the save was read at start-up: " + SaveStore.LastResult);
            string label = TrainingLine();
            Check(label == string.Format(Strings.TrainingContinueFormat, 2) && MenuFind("Btn_TrainingNew") != null, "the menu offers to continue, or to start over: " + label);
            float savedSeconds = profile.ElapsedSeconds;
            yield return Screenshot("13-menu-with-save");

            yield return EnterTraining("Btn_Training");
            CourseLayout course = Flow.Config.Course;
            Check(Director.Continued, "the run continues from the save");
            Check((SimMe.Position - course.Devices[DeviceGateCheckpoint].Position).magnitude < 1f && SimMe.Checkpoint == DeviceGateCheckpoint, "the monster stands on its saved checkpoint: " + SimMe.Position);
            Check(Director.Tracker.Stage == 1 && UiText("Quest_Title") == "던지고 때리기", "the quest in progress is restored: " + UiText("Quest_Title"));
            CollectionAssertEqual(new[] { 3, 2, 0, 0, 1, 1, 0, 0, 0, 0, 0 }, Director.Tracker.ExportCounts(), "every objective's count is restored");
            Check(Device(DevicePlate).Active && Device(DeviceGate).Open >= 1f, "the gate that was opened is open");
            Check(!Device(DeviceKey).Active && SimMe.Items[(int)ItemKind.Key] == 0, "what happened after the last save did not happen: the key is back on the ground");
            Check(Director.ElapsedSeconds >= savedSeconds && Director.ElapsedSeconds < savedSeconds + 5f, "the clock carries on from the saved time: " + Director.ElapsedSeconds.ToString("F1") + " from " + savedSeconds.ToString("F1"));
            yield return Screenshot("14-continued-run");

            // Start over from the menu.
            Flow.ReturnToMenu();
            yield return WaitUntil(() => !AppSession.Current.IsLoading && Flow != null && !Flow.TrainingScene, 40f, "the menu scene is back");
            yield return EnterTraining("Btn_TrainingNew");
            Check(!Director.Continued && Director.Tracker.Stage == 0, "starting over begins at the first quest");
            Check((SimMe.Position - course.Spawns[0]).magnitude < 1f && SimMe.Checkpoint == DeviceStart, "the monster is back on the start pad");
            Check(!Device(DevicePlate).Active && Device(DeviceGate).Open <= 0f, "the gate is shut again");
            Check(AppSession.Current.Profile.Stage == 0 && AppSession.Current.Profile.Course.Checkpoint == DeviceStart, "the save now holds the new run");
        }

        void CollectionAssertEqual(int[] expected, int[] actual, string label)
        {
            Check(expected.SequenceEqual(actual), label + ": " + string.Join(",", actual));
        }

        /// <summary>First half of the damaged-save test: leave a file the game cannot read.</summary>
        IEnumerator SaveCorruptWriteScenario()
        {
            yield return WaitSeconds(0.5f);
            File.WriteAllText(SaveStore.FilePath, "{\"Version\": 1, \"TrainingStarted\": tr");
            Check(File.Exists(SaveStore.FilePath), "a damaged save file is in place");
        }

        /// <summary>Second half, in a new run of the game: it starts anyway, says so, and keeps the bad file aside.</summary>
        IEnumerator SaveCorruptLoadScenario()
        {
            yield return WaitSeconds(0.8f);
            Check(SaveStore.LastResult == SaveLoadResult.Corrupt, "the damaged save was noticed: " + SaveStore.LastResult);
            Check(!AppSession.Current.Profile.TrainingStarted, "the game started with fresh progress");
            Check(File.Exists(SaveStore.BackupPath) && !File.Exists(SaveStore.FilePath), "the unreadable file was set aside, not left in place");
            Check(Flow.Notice == Strings.SaveUnreadable && IsShown("MenuNoticePlate"), "the menu tells the player: " + Flow.Notice);
            Check(TrainingLine() == Strings.Training, "the menu offers plain training");
            yield return Screenshot("15-save-unreadable");
            SaveStore.DeleteAll();
        }
    }
}
#endif
