using NUnit.Framework;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 079: the first-run tutorial's steps. Each is done by what the player does (a move, a turn of the
    /// view, the local monster's event) or, pointing at the HUD, by a moment's look; a done step waits a
    /// moment before the next.
    /// </summary>
    public sealed class TutorialTests
    {
        const float Step = 0.02f;
        const int Local = 1;
        const int StepCount = 12;

        GameConfig _config;
        TutorialProgress _progress;

        [SetUp]
        public void CreateProgress()
        {
            _config = ScriptableObject.CreateInstance<GameConfig>();
            _progress = new TutorialProgress(_config);
            _progress.Begin(Vector2.zero, 0f);
        }

        [TearDown]
        public void DestroyConfig()
        {
            Object.DestroyImmediate(_config);
        }

        /// <summary>Lets the pause after a done step run out; true when the next step began.</summary>
        bool PassPause()
        {
            bool next = false;
            for (float t = 0f; t <= _config.TutorialPauseSeconds + Step; t += Step)
            {
                next |= _progress.Track(Vector2.zero, 0f, Step);
            }

            return next;
        }

        void GoTo(TutorialStep step)
        {
            while (_progress.Current != step)
            {
                _progress.Complete();
                PassPause();
            }
        }

        [Test]
        public void Order_TeachesTheTwelveStepsFromMovingToThrowingAWeaponAway()
        {
            Assert.AreEqual(StepCount, TutorialProgress.Order.Length);
            Assert.AreEqual(TutorialStep.Move, TutorialProgress.Order[0]);
            Assert.AreEqual(TutorialStep.Drop, TutorialProgress.Order[TutorialProgress.Order.Length - 1]);
            Assert.AreEqual(TutorialStep.Move, _progress.Current);
        }

        [Test]
        public void Order_HasNoTankStep()
        {
            // Story 125: the tank's step, once the last, is gone.
            Assert.IsFalse(System.Array.Exists(System.Enum.GetNames(typeof(TutorialStep)), name => name == "Tank"), "no Tank step");
            Assert.AreEqual(StepCount, System.Enum.GetNames(typeof(TutorialStep)).Length, "every step that is named is taught");
        }

        [Test]
        public void Order_HasNoMapStep_HealthGoesStraightToPickingUp()
        {
            // Story 103: the map is gone, so is the step that pointed at it.
            Assert.IsFalse(System.Array.Exists(System.Enum.GetNames(typeof(TutorialStep)), name => name == "Map"), "no Map step");
            int health = System.Array.IndexOf(TutorialProgress.Order, TutorialStep.Health);
            Assert.AreEqual(TutorialStep.PickUp, TutorialProgress.Order[health + 1]);
        }

        [Test]
        public void Move_NotFarEnough_IsNotDoneThenFarEnoughIs()
        {
            // Act & Assert
            _progress.Track(new Vector2(_config.TutorialMoveMetres - 1f, 0f), 0f, Step);
            Assert.IsFalse(_progress.Done);
            _progress.Track(new Vector2(_config.TutorialMoveMetres + 0.1f, 0f), 0f, Step);
            Assert.IsTrue(_progress.Done);
        }

        [Test]
        public void Look_TurnsBackAndForth_CountTogether()
        {
            // Arrange
            GoTo(TutorialStep.Look);
            float half = _config.TutorialLookDegrees * 0.5f + 1f;

            // Act: half one way, then back.
            _progress.Track(Vector2.zero, half, Step);
            Assert.IsFalse(_progress.Done);
            _progress.Track(Vector2.zero, 0f, Step);

            // Assert
            Assert.IsTrue(_progress.Done);
        }

        [Test]
        public void Done_WaitsItsPauseThenTheNextStepBegins()
        {
            // Arrange
            _progress.Complete();

            // Act & Assert
            Assert.IsFalse(_progress.Track(Vector2.zero, 0f, _config.TutorialPauseSeconds * 0.5f));
            Assert.AreEqual(TutorialStep.Move, _progress.Current);
            Assert.IsTrue(PassPause());
            Assert.AreEqual(TutorialStep.Look, _progress.Current);
            Assert.IsFalse(_progress.Done);
        }

        [TestCase(TutorialStep.Jump, SimEventKind.Jumped)]
        [TestCase(TutorialStep.Dash, SimEventKind.Dashed)]
        [TestCase(TutorialStep.Pull, SimEventKind.Grabbed)]
        [TestCase(TutorialStep.Throw, SimEventKind.ThrowStarted)]
        [TestCase(TutorialStep.Slap, SimEventKind.Slapped)]
        [TestCase(TutorialStep.PickUp, SimEventKind.ItemPicked)]
        [TestCase(TutorialStep.Weapon, SimEventKind.WeaponSwung)]
        [TestCase(TutorialStep.Weapon, SimEventKind.WaterFired)]
        [TestCase(TutorialStep.Snack, SimEventKind.SnackEaten)]
        [TestCase(TutorialStep.Drop, SimEventKind.WeaponBroken)]
        public void EventStep_TheLocalMonstersEvent_DoesIt(TutorialStep step, SimEventKind kind)
        {
            // Arrange
            GoTo(step);

            // Act
            _progress.Observe(new SimEvent { Kind = kind, Monster = Local }, Local);

            // Assert
            Assert.IsTrue(_progress.Done);
        }

        [Test]
        public void EventStep_AnotherMonstersEventOrAnotherKind_DoesNot()
        {
            // Arrange
            GoTo(TutorialStep.Jump);

            // Act
            _progress.Observe(new SimEvent { Kind = SimEventKind.Jumped, Monster = 0 }, Local);
            _progress.Observe(new SimEvent { Kind = SimEventKind.Dashed, Monster = Local }, Local);

            // Assert
            Assert.IsFalse(_progress.Done);
        }

        [Test]
        public void Drop_ATankPutDown_DoesNotDoIt()
        {
            // Arrange: the tutorial has no tank any more (story 125), so only a weapon thrown away passes the step.
            GoTo(TutorialStep.Drop);

            // Act
            _progress.Observe(new SimEvent { Kind = SimEventKind.TankBroken, Monster = Local }, Local);

            // Assert
            Assert.IsFalse(_progress.Done);
        }

        [Test]
        public void HudStep_PassesAfterItsLook()
        {
            // Arrange
            GoTo(TutorialStep.Health);

            // Act & Assert
            _progress.Track(Vector2.zero, 0f, _config.TutorialShowSeconds - 0.1f);
            Assert.IsFalse(_progress.Done);
            _progress.Track(Vector2.zero, 0f, 0.2f);
            Assert.IsTrue(_progress.Done);
        }

        [Test]
        public void LastStep_Done_FinishesTheTutorial()
        {
            // Arrange
            GoTo(TutorialStep.Drop);

            // Act
            _progress.Observe(new SimEvent { Kind = SimEventKind.WeaponBroken, Monster = Local }, Local);
            PassPause();

            // Assert
            Assert.IsTrue(_progress.Finished);
        }

        [TestCase(TutorialStep.Move, TutorialControl.Move)]
        [TestCase(TutorialStep.Look, TutorialControl.Look)]
        [TestCase(TutorialStep.Pull, TutorialControl.Action)]
        [TestCase(TutorialStep.Slap, TutorialControl.Slap)]
        [TestCase(TutorialStep.Snack, TutorialControl.Eat)]
        [TestCase(TutorialStep.Drop, TutorialControl.Drop)]
        [TestCase(TutorialStep.Health, TutorialControl.None)]
        [TestCase(TutorialStep.PickUp, TutorialControl.None)]
        public void Card_ShowsTheStepsControl(TutorialStep step, TutorialControl control)
        {
            Assert.AreEqual(control, TutorialProgress.ControlOf(step));
        }
    }
}
