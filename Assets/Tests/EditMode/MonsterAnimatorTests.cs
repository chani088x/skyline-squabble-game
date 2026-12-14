using System.Linq;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The monsters' generated Animator, stepped by hand the way <see cref="MonsterView"/> steps it:
    /// what the arms do when the hands empty (story-036-touch-fixes-and-outline.md), and the monster's
    /// own blows and the blows it takes (story 095). Reads the controller the project builder last made.
    /// </summary>
    public sealed class MonsterAnimatorTests
    {
        const string PrefabPath = "Assets/Game/Prefabs/Monster_Mungchi.prefab";
        const string ControllerPath = "Assets/Game/Generated/Animations/Monster.controller";
        const float LeanDegrees = 10f;
        const float Frame = 1f / 60f;
        const float ArmsRaisedDegrees = 120f;
        const float ArmsDownDegrees = 45f;
        const float WalkSwingDegrees = 20f;

        GameObject _monster;
        MonsterView _view;
        Animator _animator;
        bool _grabbing;
        bool _carrying;

        [SetUp]
        public void CreateMonster()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, "the project builder has made the monster prefab");
            _monster = Object.Instantiate(prefab);
            _view = _monster.GetComponent<MonsterView>();
            _animator = _view.Animator;
            _animator.Rebind();
            _animator.Update(0f);
            _grabbing = false;
            _carrying = false;
        }

        [TearDown]
        public void DestroyMonster()
        {
            Object.DestroyImmediate(_monster);
        }

        void Step()
        {
            _animator.SetBool(MonsterView.GrabbingParameter, _grabbing);
            _animator.SetBool(MonsterView.CarryingParameter, _carrying);
            _view.DriveArms(_grabbing, _carrying, Frame * _animator.speed);
            _view.DriveAction();
            _animator.Update(Frame);
        }

        void Run(float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame)
            {
                Step();
            }
        }

        /// <summary>How far the left arm is turned from hanging straight down.</summary>
        float ArmLift()
        {
            return Quaternion.Angle(Quaternion.identity, _view.ArmLeft.localRotation);
        }

        void Carry()
        {
            _carrying = true;
            Run(0.6f);
            Assert.Greater(ArmLift(), ArmsRaisedDegrees, "carrying holds the arms up");
        }

        void StunThenRecover()
        {
            _animator.SetBool(MonsterView.StunnedParameter, true);
            Run(0.4f);
            _animator.SetBool(MonsterView.StunnedParameter, false);
            Run(1f);
        }

        [Test]
        public void Carrying_ThenHitAndStunned_ArmsComeDown()
        {
            Carry();

            _carrying = false;
            _animator.SetBool(MonsterView.StunnedParameter, true);
            Run(0.4f);
            float stunned = ArmLift();
            _animator.SetBool(MonsterView.StunnedParameter, false);
            Run(1f);

            Assert.Less(stunned, ArmsDownDegrees, "arms are down while stunned");
            Assert.Less(ArmLift(), ArmsDownDegrees, "and stay down afterwards");
        }

        [Test]
        public void Carrying_ThenHitDuringAHeldFrame_ArmsComeDown()
        {
            Carry();

            // A hit stop holds the Animator still for a moment while the state has already changed.
            _animator.speed = 0f;
            _carrying = false;
            _animator.SetBool(MonsterView.StunnedParameter, true);
            Run(0.1f);
            _animator.speed = 1f;
            StunThenRecover();

            Assert.Less(ArmLift(), ArmsDownDegrees);
        }

        [Test]
        public void Carrying_ThenDropped_ArmsComeDown()
        {
            Carry();

            _carrying = false;
            Run(1f);

            Assert.Less(ArmLift(), ArmsDownDegrees);
        }

        [Test]
        public void Grabbing_ThenHit_ArmsComeDown()
        {
            _grabbing = true;
            Run(0.3f);
            Assert.Greater(ArmLift(), ArmsRaisedDegrees, "pulling holds the arms up");

            _grabbing = false;
            StunThenRecover();

            Assert.Less(ArmLift(), ArmsDownDegrees);
        }

        [Test]
        public void Grabbing_ThenHitInTheFrameTheBuildingComesUp_ArmsComeDown()
        {
            _grabbing = true;
            Run(0.3f);

            // The pull finishes and, before the arms have settled into carrying, the hit lands.
            _grabbing = false;
            _carrying = true;
            Run(Frame * 2f);
            _carrying = false;
            StunThenRecover();

            Assert.Less(ArmLift(), ArmsDownDegrees);
        }

        [Test]
        public void Thrown_ThenWalking_ArmsSwingAgain()
        {
            Carry();
            _carrying = false;
            _view.PlayThrow();
            Run(1f);

            _animator.SetFloat(MonsterView.MoveYParameter, 1f);
            float widest = 0f;
            for (int i = 0; i < 90; i++)
            {
                Step();
                widest = Mathf.Max(widest, ArmLift());
            }

            Assert.Greater(widest, WalkSwingDegrees, "the walk swings the arms once the throw is over");
        }

        [Test]
        public void Thrown_ArmsSwingDownFromOverhead()
        {
            Carry();

            _carrying = false;
            _view.PlayThrow();
            Run(Frame * 2f);
            float start = ArmLift();
            Run(1f);

            Assert.Greater(start, ArmsRaisedDegrees, "the swing starts where the building was held");
            Assert.Less(ArmLift(), ArmsDownDegrees, "and ends with the arms down");
        }

        [Test]
        public void Thrown_ThenHitWhileTheArmStillSwings_ArmsComeDown()
        {
            Carry();

            _carrying = false;
            _view.PlayThrow();
            Run(Frame * 3f);
            StunThenRecover();

            Assert.Less(ArmLift(), ArmsDownDegrees);
        }

        /// <summary>The body's lean, in degrees: above 0 forward, below 0 back.</summary>
        float Lean()
        {
            return Mathf.DeltaAngle(0f, _view.Body.localEulerAngles.x);
        }

        bool InAction(string state)
        {
            int layer = _animator.GetLayerIndex(MonsterView.ActionLayerName);
            return _animator.GetCurrentAnimatorStateInfo(layer).IsName(state);
        }

        [Test]
        public void Controller_ActionLayer_OverridesTheBodyAndBothArmsWithTheFourBlows()
        {
            // Arrange
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

            // Act
            AnimatorControllerLayer action = controller.layers.Single(layer => layer.name == MonsterView.ActionLayerName);
            AnimatorControllerLayer upper = controller.layers.Single(layer => layer.name == MonsterView.UpperLayerName);
            string[] states = action.stateMachine.states.Select(child => child.state.name).ToArray();
            string[] masked = Enumerable.Range(0, action.avatarMask.transformCount)
                .Where(i => action.avatarMask.GetTransformActive(i))
                .Select(i => action.avatarMask.GetTransformPath(i)).ToArray();

            // Assert
            Assert.That(action.blendingMode, Is.EqualTo(AnimatorLayerBlendingMode.Override));
            Assert.That(action.defaultWeight, Is.EqualTo(0f), "MonsterView gives the layer its weight");
            Assert.That(masked, Is.EquivalentTo(new[] { "Body", "Body/ArmLeft", "Body/ArmRight" }));
            Assert.That(states, Is.EquivalentTo(new[] { MonsterView.ActionNoneState, MonsterView.SlapState, MonsterView.HammerState, MonsterView.ThrowState, MonsterView.TankShotState }));
            Assert.That(upper.stateMachine.states.Select(child => child.state.name), Is.EquivalentTo(new[] { MonsterView.ArmsFreeState, MonsterView.ArmsGrabState, MonsterView.ArmsCarryState }), "the arms layer only pulls and carries now");
        }

        [Test]
        public void Slap_PlaysOverTheBodyAtOnceThenLetsGo()
        {
            // Arrange
            Run(0.3f);

            // Act
            _view.PlaySlap();
            Step();
            float during = _view.ActionLayerWeight;
            bool slapping = InAction(MonsterView.SlapState);
            Run(0.6f);

            // Assert
            Assert.That(during, Is.EqualTo(1f), "the slap shows in the frame it starts");
            Assert.That(slapping, "the action layer plays the slap");
            Assert.That(_view.ActionLayerWeight, Is.EqualTo(0f), "and lets go when it is over");
            Assert.That(InAction(MonsterView.ActionNoneState));
        }

        [Test]
        public void Slap_AgainWhileSlapping_StartsOver()
        {
            // Arrange
            _view.PlaySlap();
            Run(0.2f);

            // Act
            _view.PlaySlap();
            Step();
            float time = _animator.GetCurrentAnimatorStateInfo(_animator.GetLayerIndex(MonsterView.ActionLayerName)).normalizedTime;

            // Assert
            Assert.That(InAction(MonsterView.SlapState));
            Assert.That(time, Is.LessThan(0.2f), "a new slap starts the swing over");
        }

        [Test]
        public void TankShot_WhileCarrying_KicksBackAndEndsInTheCarry()
        {
            // Arrange
            Carry();

            // Act
            _view.PlayShoot();
            Run(0.03f);
            bool shooting = InAction(MonsterView.TankShotState);
            Run(0.6f);

            // Assert
            Assert.That(shooting, "the action layer plays the shot");
            Assert.That(ArmLift(), Is.GreaterThan(ArmsRaisedDegrees), "the arms still hold the tank up afterwards");
            Assert.That(_view.ActionLayerWeight, Is.EqualTo(0f));
        }

        [Test]
        public void Hammer_Swing_PlaysOnTheActionLayer()
        {
            // Act
            _view.PlayHammer();
            Run(0.1f);

            // Assert
            Assert.That(InAction(MonsterView.HammerState));
            Assert.That(_view.ActionLayerWeight, Is.EqualTo(1f));
        }

        [Test]
        public void Hit_FromTheFront_ThrowsTheBodyBack()
        {
            // Arrange: the monster faces +z; a blow from the front pushes it towards -z.
            Run(0.3f);
            int before = _view.HitReactionCount;

            // Act
            _view.PlayHit(Vector3.back);
            Run(0.05f);

            // Assert
            Assert.That(_view.HitReactionCount, Is.EqualTo(before + 1));
            Assert.That(_animator.GetCurrentAnimatorStateInfo(0).IsName(MonsterView.HitFrontState) || _animator.GetNextAnimatorStateInfo(0).IsName(MonsterView.HitFrontState));
            Assert.That(Lean(), Is.LessThan(-LeanDegrees), "the body snaps back");
        }

        [Test]
        public void Hit_FromBehind_ThrowsTheBodyForward()
        {
            // Arrange
            Run(0.3f);

            // Act
            _view.PlayHit(Vector3.forward);
            Run(0.05f);

            // Assert
            Assert.That(Lean(), Is.GreaterThan(LeanDegrees), "the body snaps forward");
        }

        [Test]
        public void Hit_ThatDoesNotStagger_OnlyFlashes()
        {
            // Arrange
            Run(0.3f);
            int before = _view.HitReactionCount;

            // Act
            _view.PlayHit(Vector3.back, false);
            Run(0.05f);

            // Assert
            Assert.That(_view.HitReactionCount, Is.EqualTo(before));
            Assert.That(Mathf.Abs(Lean()), Is.LessThan(LeanDegrees), "the body keeps doing what it was doing");
        }

        [Test]
        public void Hit_WhileCarrying_KeepsTheArmsUp()
        {
            // Arrange
            Carry();

            // Act
            _view.PlayHit(Vector3.back);
            Run(0.05f);

            // Assert: the blow is on the body's layer; the arms layer above it still holds the building.
            Assert.That(Lean(), Is.LessThan(-LeanDegrees));
            Assert.That(ArmLift(), Is.GreaterThan(ArmsRaisedDegrees));
        }

        [TestCase(0f, 0f, -1f, false)]
        [TestCase(0f, 0f, 1f, true)]
        [TestCase(1f, 0f, 0.2f, true)]
        [TestCase(-1f, 0f, -0.2f, false)]
        public void IsPushedForward_ComparesThePushWithTheFacing(float x, float y, float z, bool expected)
        {
            // Act
            bool forward = MonsterView.IsPushedForward(new Vector3(x, y, z), Vector3.forward);

            // Assert
            Assert.That(forward, Is.EqualTo(expected));
        }

        [Test]
        public void EmptyHanded_Standing_ArmsAreNotHeldByTheUpperLayer()
        {
            Run(0.5f);

            Assert.AreEqual(0f, _view.ArmLayerWeight, 0.001f);
        }
    }
}
