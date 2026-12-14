using System;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Runs the training ground: follows the quest line, announces what happens on event channels,
    /// saves at checkpoints and when a quest is finished, and puts a continued run back where it was.
    /// It only reads the match and asks it for things; the rules stay in the simulation.
    /// </summary>
    public sealed class TrainingDirector : MonoBehaviour
    {
        public GameFlow Flow;
        public QuestLine Quests;

        [Header("Announcements")]
        public IntEventChannel DeviceChanged;
        public IntEventChannel CheckpointReached;
        public IntEventChannel ItemPickedUp;
        public IntEventChannel ItemUsed;
        public IntEventChannel QuestAdvanced;
        public VoidEventChannel TrainingCompleted;
        public VoidEventChannel ProgressSaved;
        public TextEventChannel Toast;

        NetSession _session;
        bool _restorePending;

        /// <summary>The quest line's state for the session in progress, or null before it starts.</summary>
        public QuestTracker Tracker { get; private set; }

        /// <summary>Time spent on this run, not counting pauses.</summary>
        public float ElapsedSeconds { get; private set; }

        public bool IsComplete { get; private set; }

        /// <summary>How many times this run has written the save file.</summary>
        public int SavesWritten { get; private set; }

        /// <summary>True when this run began from a saved one.</summary>
        public bool Continued { get; private set; }

        GameSimulation Simulation => _session != null ? _session.Simulation : null;

        /// <summary>What the player's monster carries, by <see cref="ItemKind"/>; zero before the match.</summary>
        public int ItemCount(ItemKind item)
        {
            GameSimulation simulation = Simulation;
            return simulation != null ? simulation.Monsters[Flow.View.LocalSlot].Items[(int)item] : 0;
        }

        void OnEnable()
        {
            Flow.View.EventRaised += OnSimEvent;
        }

        void OnDisable()
        {
            Flow.View.EventRaised -= OnSimEvent;
        }

        void Update()
        {
            if (Flow.TutorialScene)
            {
                // The first-run tutorial borrows the ground and its dummy (story 079): no quests and no
                // saves, so a run in progress is left as it is; only the clock counts up.
                GameSimulation tutorial = Flow.Session != null ? Flow.Session.Simulation : null;
                if (tutorial != null && tutorial.Phase == MatchPhase.Fighting && !Flow.IsPaused)
                {
                    ElapsedSeconds += Time.deltaTime;
                }

                return;
            }

            NetSession session = Flow.Session;
            if (session != _session)
            {
                _session = session;
                if (session != null && session.Simulation != null)
                {
                    Begin();
                }
            }

            GameSimulation simulation = Simulation;
            if (simulation == null || Tracker == null)
            {
                return;
            }

            if (_restorePending && simulation.Phase != MatchPhase.Waiting)
            {
                _restorePending = false;
                SaveData profile = AppSession.Current.Profile;
                simulation.ImportProgress(Flow.View.LocalSlot, profile.Course);
                Tracker.Restore(profile.Stage, profile.ObjectiveCounts);
                ElapsedSeconds = profile.ElapsedSeconds;
                QuestAdvanced.Raise(Tracker.Stage);
            }

            if (simulation.Phase != MatchPhase.Fighting || Flow.IsPaused || IsComplete)
            {
                return;
            }

            ElapsedSeconds += Time.deltaTime;
            if (Flow.LocalInput.ConsumeRespawn())
            {
                simulation.ReturnToCheckpoint(Flow.View.LocalSlot);
                Toast.Raise(Strings.ReturnedToCheckpoint);
            }
        }

        void Begin()
        {
            Tracker = new QuestTracker(Quests, Flow.Config.Course, Flow.View.LocalSlot);
            Tracker.StageCompleted += OnStageCompleted;
            Tracker.AllCompleted += OnAllCompleted;
            ElapsedSeconds = 0f;
            IsComplete = false;
            SavesWritten = 0;

            AppSession app = AppSession.Current;
            SaveData profile = app.Profile;
            Continued = app.ContinueTraining && profile.TrainingStarted;
            app.ContinueTraining = false;
            if (Continued)
            {
                _restorePending = true;
            }
            else
            {
                // A new run forgets the unfinished one but keeps the record of finished ones.
                profile.TrainingStarted = false;
                profile.Stage = 0;
                profile.ObjectiveCounts = Array.Empty<int>();
                profile.Course = new CourseProgress();
                profile.ElapsedSeconds = 0f;
                QuestAdvanced.Raise(0);
            }
        }

        void OnSimEvent(SimEvent simEvent)
        {
            if (Tracker == null || Simulation == null)
            {
                return;
            }

            bool mine = simEvent.Monster == Flow.View.LocalSlot;
            switch (simEvent.Kind)
            {
                case SimEventKind.DeviceChanged:
                    DeviceChanged.Raise(simEvent.Building);
                    if (Simulation.Devices[simEvent.Building].Spec.Kind == DeviceKind.Door && simEvent.Value >= 1f)
                    {
                        Toast.Raise(Mathf.Approximately(simEvent.Value, 2f) ? Strings.DoorUnlocked : Strings.DoorOpened);
                    }

                    break;

                case SimEventKind.PickupTaken when mine:
                    ItemPickedUp.Raise(simEvent.Size);
                    Toast.Raise(string.Format(Strings.ItemPickedFormat, Strings.ItemNames[Mathf.Min(simEvent.Size, Strings.ItemNames.Length - 1)]));
                    break;

                case SimEventKind.ItemUsed when mine:
                    ItemUsed.Raise(simEvent.Size);
                    break;
            }

            Tracker.Handle(in simEvent);

            // Saved after the quest line has counted the event, so the save holds both.
            if (simEvent.Kind == SimEventKind.CheckpointReached && mine)
            {
                CheckpointReached.Raise(simEvent.Building);
                if (!IsComplete)
                {
                    Save();
                    Toast.Raise(Strings.CheckpointSaved);
                }
            }
        }

        void OnStageCompleted(int finished)
        {
            Toast.Raise(string.Format(Strings.QuestCompleteToastFormat, Strings.Pick(Quests.Quests[finished].Title, Quests.Quests[finished].TitleEnglish)));
            QuestAdvanced.Raise(Tracker.Stage);
        }

        void OnAllCompleted()
        {
            IsComplete = true;
            SaveData profile = AppSession.Current.Profile;
            profile.TrainingCompleted = true;
            profile.TrainingStarted = false;
            profile.BestSeconds = profile.BestSeconds > 0f ? Mathf.Min(profile.BestSeconds, ElapsedSeconds) : ElapsedSeconds;
            profile.ElapsedSeconds = 0f;
            AppSession.Current.Achievements.Add(AchievementKind.TrainingFinished);
            if (AppSession.Current.SaveAchievements())
            {
                SavesWritten++;
                ProgressSaved.Raise();
            }

            TrainingCompleted.Raise();
        }

        /// <summary>Writes where the run has got to: the quest in hand, the course and the time.</summary>
        void Save()
        {
            SaveData profile = AppSession.Current.Profile;
            profile.TrainingStarted = true;
            profile.Stage = Tracker.Stage;
            profile.ObjectiveCounts = Tracker.ExportCounts();
            profile.Course = Simulation.ExportProgress(Flow.View.LocalSlot);
            profile.ElapsedSeconds = ElapsedSeconds;
            if (AppSession.Current.SaveProfile())
            {
                SavesWritten++;
                ProgressSaved.Raise();
            }
        }
    }
}
