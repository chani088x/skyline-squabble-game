using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Input;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 072: lock-on is gone; touch and the gamepad get a gentle aim assist instead, the mouse none.
    /// The view turns slower while the crosshair is within a few degrees of an opponent's body and follows
    /// a share of its sideways movement. Opponents too far away or behind a wall are left alone.
    /// </summary>
    public sealed class AimAssistTests
    {
        const float Distance = 50f;
        const float BodyRadius = 4f;
        static readonly Vector3 Eye = new Vector3(0f, 10f, 0f);
        static readonly Vector2 Self = new Vector2(0f, 5f);

        readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        AimAssistSettings Settings()
        {
            var settings = ScriptableObject.CreateInstance<AimAssistSettings>();
            _made.Add(settings);
            return settings;
        }

        static AimTarget Ahead(float degreesRight, float distance = Distance, bool seen = true, int slot = 1)
        {
            Vector3 direction = Quaternion.Euler(0f, degreesRight, 0f) * Vector3.forward;
            return new AimTarget { Slot = slot, Center = Eye + (direction * distance), Radius = BodyRadius, Seen = seen };
        }

        static float EdgeDegrees(float distance = Distance)
        {
            return Mathf.Asin(BodyRadius / distance) * Mathf.Rad2Deg;
        }

        [Test]
        public void AngleOff_CrosshairOnTheBody_IsZero()
        {
            // Arrange
            AimTarget target = Ahead(EdgeDegrees() * 0.5f);

            // Act
            float off = AimAssist.AngleOff(Eye, Vector3.forward, target.Center, target.Radius);

            // Assert
            Assert.AreEqual(0f, off);
        }

        [Test]
        public void AngleOff_SixDegreesPastTheBodysEdge_IsSix()
        {
            // Arrange
            AimTarget target = Ahead(EdgeDegrees() + 6f);

            // Act
            float off = AimAssist.AngleOff(Eye, Vector3.forward, target.Center, target.Radius);

            // Assert
            Assert.That(off, Is.EqualTo(6f).Within(0.01f));
        }

        [Test]
        public void Pick_JustInsideAndJustOutsideTheZone_OnlyTheFirstIsInIt()
        {
            // Arrange
            AimAssistSettings settings = Settings();
            var inside = new List<AimTarget> { Ahead(EdgeDegrees() + settings.ZoneDegrees - 0.5f) };
            var outside = new List<AimTarget> { Ahead(EdgeDegrees() + settings.ZoneDegrees + 0.5f) };

            // Act
            int picked = AimAssist.Pick(inside, Eye, Vector3.forward, Self, settings);
            int missed = AimAssist.Pick(outside, Eye, Vector3.forward, Self, settings);

            // Assert
            Assert.AreEqual(0, picked);
            Assert.AreEqual(-1, missed);
        }

        [Test]
        public void Pick_OpponentFartherThanTheRange_IsLeftAlone()
        {
            // Arrange: straight ahead, but past the range.
            AimAssistSettings settings = Settings();
            var targets = new List<AimTarget> { Ahead(0f, settings.Range + 10f) };

            // Act
            int picked = AimAssist.Pick(targets, Eye, Vector3.forward, Self, settings);

            // Assert
            Assert.AreEqual(-1, picked);
        }

        [Test]
        public void Pick_OpponentBehindAWall_IsLeftAlone()
        {
            // Arrange
            AimAssistSettings settings = Settings();
            var targets = new List<AimTarget> { Ahead(0f, Distance, false) };

            // Act
            int picked = AimAssist.Pick(targets, Eye, Vector3.forward, Self, settings);

            // Assert
            Assert.AreEqual(-1, picked);
        }

        [Test]
        public void Pick_TwoOpponentsInTheZone_TakesTheOneNearestTheCrosshair()
        {
            // Arrange
            AimAssistSettings settings = Settings();
            var targets = new List<AimTarget> { Ahead(EdgeDegrees() + 4f, Distance, true, 1), Ahead(-(EdgeDegrees() + 1f), Distance, true, 2) };

            // Act
            int picked = AimAssist.Pick(targets, Eye, Vector3.forward, Self, settings);

            // Assert
            Assert.AreEqual(1, picked);
        }

        [Test]
        public void TurnScale_InTheZone_SlowsTouchAndPadButNotTheMouse()
        {
            // Arrange
            AimAssistSettings settings = Settings();

            // Act & Assert
            Assert.AreEqual(0.5f, AimAssist.TurnScale(LookDevice.Touch, true, settings));
            Assert.AreEqual(0.7f, AimAssist.TurnScale(LookDevice.Pad, true, settings));
            Assert.AreEqual(1f, AimAssist.TurnScale(LookDevice.Mouse, true, settings));
        }

        [Test]
        public void TurnScale_OutOfTheZone_IsFullSpeedOnEveryDevice()
        {
            // Arrange
            AimAssistSettings settings = Settings();

            // Act & Assert
            Assert.AreEqual(1f, AimAssist.TurnScale(LookDevice.Touch, false, settings));
            Assert.AreEqual(1f, AimAssist.TurnScale(LookDevice.Pad, false, settings));
            Assert.AreEqual(1f, AimAssist.TurnScale(LookDevice.Mouse, false, settings));
        }

        [Test]
        public void FollowShare_ByDevice_IsAThirdForTouchAFifthForThePadAndNoneForTheMouse()
        {
            // Arrange
            AimAssistSettings settings = Settings();

            // Act & Assert
            Assert.AreEqual(0.35f, AimAssist.FollowShare(LookDevice.Touch, settings));
            Assert.AreEqual(0.2f, AimAssist.FollowShare(LookDevice.Pad, settings));
            Assert.AreEqual(0f, AimAssist.FollowShare(LookDevice.Mouse, settings));
        }

        [Test]
        public void FollowTurn_OpponentStepsTenDegreesAcross_TurnsTheViewByTheShare()
        {
            // Arrange
            float before = AimAssist.Bearing(Self, new Vector3(0f, 0f, 55f));
            Vector3 moved = new Vector3(Mathf.Tan(10f * Mathf.Deg2Rad) * 50f, 0f, 55f);
            float after = AimAssist.Bearing(Self, moved);

            // Act
            float turn = AimAssist.FollowTurn(before, after, 0.35f);

            // Assert
            Assert.That(turn, Is.EqualTo(3.5f).Within(0.01f));
        }

        [Test]
        public void FollowTurn_AcrossNorth_TakesTheShortWayRound()
        {
            // Act
            float turn = AimAssist.FollowTurn(355f, 5f, 0.5f);

            // Assert
            Assert.That(turn, Is.EqualTo(5f).Within(0.001f));
        }

        [Test]
        public void SavedBindings_OldTextWithALockOnSlot_KeepsTheOthersAndDropsIt()
        {
            // Arrange: before story 072 a ninth path, lock-on's, ended the saved text.
            const string old = "<Keyboard>/i|||||||<Keyboard>/k|<Mouse>/middleButton";

            // Act
            string[] paths = LocalPlayerInput.SavedPaths(old);

            // Assert
            Assert.AreEqual(LocalPlayerInput.SlotCount, paths.Length);
            Assert.AreEqual("<Keyboard>/i", paths[(int)RebindSlot.Forward]);
            Assert.AreEqual("<Keyboard>/k", paths[(int)RebindSlot.Jump]);
            CollectionAssert.DoesNotContain(paths, "<Mouse>/middleButton");
        }

        [Test]
        public void SavedPaths_FromBeforeTheSlapKey_LeaveItsDefault()
        {
            // Arrange: the nine paths saved before story 097, eating's last.
            string old = LocalPlayerInput.FormatSaved(new[] { "<Keyboard>/i", "", "", "", "", "", "", "", "<Keyboard>/g" });

            // Act
            string[] paths = LocalPlayerInput.SavedPaths(old);

            // Assert
            Assert.AreEqual("<Keyboard>/g", paths[(int)RebindSlot.Eat]);
            Assert.AreEqual(string.Empty, paths[(int)RebindSlot.Slap]);
        }

        static string[] DefaultPaths()
        {
            var paths = new string[LocalPlayerInput.SlotCount];
            for (int i = 0; i < paths.Length; i++)
            {
                paths[i] = "<Keyboard>/f" + (i + 1);
            }

            paths[(int)RebindSlot.Action] = "<Mouse>/leftButton";
            paths[(int)RebindSlot.Slap] = "<Mouse>/rightButton";
            return paths;
        }

        [Test]
        public void OldSave_ActionOnTheRightButton_SlapTakesTheLeftButton()
        {
            // Arrange: before story 097 the action was moved to the right button, the slap's default now.
            string[] defaults = DefaultPaths();
            var saved = new string[LocalPlayerInput.SlotCount];
            for (int i = 0; i < saved.Length; i++)
            {
                saved[i] = string.Empty;
            }

            saved[(int)RebindSlot.Action] = "<Mouse>/rightButton";
            var effective = (string[])defaults.Clone();
            effective[(int)RebindSlot.Action] = "<Mouse>/rightButton";

            // Act
            string slap = LocalPlayerInput.SlapPathAfterOldSave(saved, effective, defaults);

            // Assert
            Assert.AreEqual("<Mouse>/leftButton", slap);
        }

        [Test]
        public void OldSave_RightButtonFree_SlapKeepsItsDefault()
        {
            // Arrange
            string[] defaults = DefaultPaths();
            var saved = new string[LocalPlayerInput.SlotCount];
            for (int i = 0; i < saved.Length; i++)
            {
                saved[i] = string.Empty;
            }

            saved[(int)RebindSlot.Forward] = "<Keyboard>/i";
            var effective = (string[])defaults.Clone();
            effective[(int)RebindSlot.Forward] = "<Keyboard>/i";

            // Act
            string slap = LocalPlayerInput.SlapPathAfterOldSave(saved, effective, defaults);

            // Assert
            Assert.IsNull(slap);
        }
    }
}
