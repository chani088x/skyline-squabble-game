using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Builds the monsters' Animator controller from the clips animated in Blender
    /// (<see cref="MonsterModels"/>): a directional locomotion blend tree, full-body states and the
    /// blows taken, an upper-body layer for the arms, an Action layer for the monster's own blows over
    /// the body and both arms (story 095), and animation events (set on import). Every monster shares
    /// the bone names, so they share the clips.
    /// </summary>
    public static class MonsterAnimationBuilder
    {
        const string Directory = "Assets/Game/Generated/Animations";
        const string Body = "Body";
        const string ArmLeft = "Body/ArmLeft";
        const string ArmRight = "Body/ArmRight";

        public static RuntimeAnimatorController Build()
        {
            if (!AssetDatabase.IsValidFolder(Directory))
            {
                AssetDatabase.CreateFolder("Assets/Game/Generated", "Animations");
            }

            AnimationClip idle = MonsterModels.Clip("Idle");
            AnimationClip walkForward = MonsterModels.Clip("WalkForward");
            AnimationClip walkBack = MonsterModels.Clip("WalkBack");
            AnimationClip strafeLeft = MonsterModels.Clip("StrafeLeft");
            AnimationClip strafeRight = MonsterModels.Clip("StrafeRight");
            AnimationClip dash = MonsterModels.Clip("Dash");
            AnimationClip heave = MonsterModels.Clip("Heave");
            AnimationClip stunned = MonsterModels.Clip("Stunned");
            AnimationClip airborne = MonsterModels.Clip("Airborne");
            AnimationClip[] celebrate = { MonsterModels.Clip("CelebrateHop"), MonsterModels.Clip("CelebrateSpin"), MonsterModels.Clip("CelebrateSway") };
            AnimationClip grab = MonsterModels.Clip("ArmsGrab");
            AnimationClip carry = MonsterModels.Clip("ArmsCarry");
            AnimationClip hitFront = MonsterModels.Clip("HitFront");
            AnimationClip hitBack = MonsterModels.Clip("HitBack");
            AnimationClip slap = MonsterModels.Clip("Slap");
            AnimationClip hammer = MonsterModels.Clip("HammerSwing");
            AnimationClip throwing = MonsterModels.Clip("Throw");
            AnimationClip tankShot = MonsterModels.Clip("TankShot");

            string path = Directory + "/Monster.controller";
            AssetDatabase.DeleteAsset(path);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter(MonsterView.MoveXParameter, AnimatorControllerParameterType.Float);
            controller.AddParameter(MonsterView.MoveYParameter, AnimatorControllerParameterType.Float);
            foreach (string flag in new[] { MonsterView.DashingParameter, MonsterView.GrabbingParameter, MonsterView.CarryingParameter, MonsterView.StunnedParameter, MonsterView.CelebratingParameter, MonsterView.AirborneParameter, MonsterView.HitFromBehindParameter, MonsterView.HitReactingParameter })
            {
                controller.AddParameter(flag, AnimatorControllerParameterType.Bool);
            }

            controller.AddParameter(MonsterView.StyleParameter, AnimatorControllerParameterType.Int);
            controller.AddParameter(MonsterView.ThrowParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(MonsterView.SlapParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(MonsterView.HammerParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(MonsterView.ShootParameter, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(MonsterView.HitParameter, AnimatorControllerParameterType.Trigger);

            BuildBaseLayer(controller, idle, walkForward, walkBack, strafeLeft, strafeRight, dash, heave, stunned, airborne, celebrate, hitFront, hitBack);
            BuildUpperLayer(controller, grab, carry);
            BuildActionLayer(controller, slap, hammer, throwing, tankShot);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        static void BuildBaseLayer(AnimatorController controller, AnimationClip idle, AnimationClip forward, AnimationClip back, AnimationClip left, AnimationClip right, AnimationClip dash, AnimationClip heave, AnimationClip stunned, AnimationClip airborne, AnimationClip[] celebrate, AnimationClip hitFront, AnimationClip hitBack)
        {
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState locomotion = controller.CreateBlendTreeInController(MonsterView.LocomotionState, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = MonsterView.MoveXParameter;
            tree.blendParameterY = MonsterView.MoveYParameter;
            tree.AddChild(idle, Vector2.zero);
            tree.AddChild(forward, Vector2.up);
            tree.AddChild(back, Vector2.down);
            tree.AddChild(left, Vector2.left);
            tree.AddChild(right, Vector2.right);
            machine.defaultState = locomotion;

            string dashing = MonsterView.DashingParameter;
            string grabbing = MonsterView.GrabbingParameter;
            string stun = MonsterView.StunnedParameter;
            string celebrating = MonsterView.CelebratingParameter;

            for (int style = 0; style < celebrate.Length; style++)
            {
                AnimatorState state = AddState(machine, MonsterView.CelebrateStatePrefix + style, celebrate[style]);
                AnimatorStateTransition enter = FromAny(machine, state, 0.12f);
                enter.AddCondition(AnimatorConditionMode.If, 0f, celebrating);
                enter.AddCondition(AnimatorConditionMode.Equals, style, MonsterView.StyleParameter);
                Back(state, locomotion, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
            }

            // Story 095: a staggering blow snaps the body away from it, then the stun (if any) wobbles on.
            // Added before the stun so a blow and its stun in one frame play the blow first; the states
            // entered from anywhere wait while it plays.
            string reacting = MonsterView.HitReactingParameter;
            foreach ((string name, AnimationClip clip, bool behind) in new[] { (MonsterView.HitFrontState, hitFront, false), (MonsterView.HitBackState, hitBack, true) })
            {
                AnimatorState hitState = AddState(machine, name, clip);
                AnimatorStateTransition toHit = FromAny(machine, hitState, 0.02f);
                toHit.canTransitionToSelf = true;
                toHit.AddCondition(AnimatorConditionMode.If, 0f, MonsterView.HitParameter);
                toHit.AddCondition(behind ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, MonsterView.HitFromBehindParameter);
                toHit.AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
                Exit(hitState, locomotion);
            }

            AnimatorState stunnedState = AddState(machine, MonsterView.StunnedState, stunned);
            AnimatorStateTransition toStunned = FromAny(machine, stunnedState, 0.04f);
            toStunned.AddCondition(AnimatorConditionMode.If, 0f, stun);
            toStunned.AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
            toStunned.AddCondition(AnimatorConditionMode.IfNot, 0f, reacting);
            Back(stunnedState, locomotion, 0.1f).AddCondition(AnimatorConditionMode.IfNot, 0f, stun);

            AnimatorState dashState = AddState(machine, MonsterView.DashState, dash);
            AnimatorStateTransition toDash = FromAny(machine, dashState, 0.04f);
            toDash.AddCondition(AnimatorConditionMode.If, 0f, dashing);
            toDash.AddCondition(AnimatorConditionMode.IfNot, 0f, stun);
            toDash.AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
            toDash.AddCondition(AnimatorConditionMode.IfNot, 0f, reacting);
            Back(dashState, locomotion, 0.08f).AddCondition(AnimatorConditionMode.IfNot, 0f, dashing);

            AnimatorState heaveState = AddState(machine, MonsterView.HeaveState, heave);
            AnimatorStateTransition toHeave = FromAny(machine, heaveState, 0.08f);
            toHeave.AddCondition(AnimatorConditionMode.If, 0f, grabbing);
            toHeave.AddCondition(AnimatorConditionMode.IfNot, 0f, stun);
            toHeave.AddCondition(AnimatorConditionMode.IfNot, 0f, dashing);
            toHeave.AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
            toHeave.AddCondition(AnimatorConditionMode.IfNot, 0f, reacting);
            Back(heaveState, locomotion, 0.1f).AddCondition(AnimatorConditionMode.IfNot, 0f, grabbing);

            // In the air. A dash or a stun in mid-air keeps its own pose, so those are excluded here.
            AnimatorState airState = AddState(machine, MonsterView.AirborneState, airborne);
            AnimatorStateTransition toAir = FromAny(machine, airState, 0.06f);
            toAir.AddCondition(AnimatorConditionMode.If, 0f, MonsterView.AirborneParameter);
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, stun);
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, dashing);
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, celebrating);
            toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, reacting);
            Back(airState, locomotion, 0.07f).AddCondition(AnimatorConditionMode.IfNot, 0f, MonsterView.AirborneParameter);
        }

        static void BuildUpperLayer(AnimatorController controller, AnimationClip grab, AnimationClip carry)
        {
            var mask = new AvatarMask { name = "MonsterArms" };
            mask.transformCount = 3;
            mask.SetTransformPath(0, Body);
            mask.SetTransformActive(0, false);
            mask.SetTransformPath(1, ArmLeft);
            mask.SetTransformActive(1, true);
            mask.SetTransformPath(2, ArmRight);
            mask.SetTransformActive(2, true);
            string maskPath = Directory + "/MonsterArms.mask";
            AssetDatabase.DeleteAsset(maskPath);
            AssetDatabase.CreateAsset(mask, maskPath);

            controller.AddLayer(MonsterView.UpperLayerName);
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].defaultWeight = 1f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].avatarMask = mask;
            controller.layers = layers;

            AnimatorStateMachine machine = controller.layers[1].stateMachine;
            // The free state holds the arms at rest, so the others blend out of and back into a known
            // pose. It used to write nothing, and then kept whatever the last state left: arms stayed
            // up after a dropped building and stopped swinging after a throw (story 036). The walk's
            // own arm swing shows because MonsterView fades this layer out while the arms are free.
            AnimatorState none = machine.AddState(MonsterView.ArmsFreeState);
            machine.defaultState = none;
            AnimatorState grabState = AddState(machine, MonsterView.ArmsGrabState, grab);
            AnimatorState carryState = AddState(machine, MonsterView.ArmsCarryState, carry);

            string grabbing = MonsterView.GrabbingParameter;
            string carrying = MonsterView.CarryingParameter;
            Back(none, grabState, 0.08f).AddCondition(AnimatorConditionMode.If, 0f, grabbing);
            Back(none, carryState, 0.08f).AddCondition(AnimatorConditionMode.If, 0f, carrying);
            Back(grabState, carryState, 0.06f).AddCondition(AnimatorConditionMode.If, 0f, carrying);
            AnimatorStateTransition grabToNone = Back(grabState, none, 0.1f);
            grabToNone.AddCondition(AnimatorConditionMode.IfNot, 0f, grabbing);
            grabToNone.AddCondition(AnimatorConditionMode.IfNot, 0f, carrying);
            Back(carryState, none, 0.12f).AddCondition(AnimatorConditionMode.IfNot, 0f, carrying);
        }

        /// <summary>
        /// The monster's own blows over the body and both arms (story 095). The layer's weight is MonsterView's:
        /// full while a blow plays and none at rest, so the empty resting state never shows. A blow starts at
        /// once, without a blend, and a new one starts it over.
        /// </summary>
        static void BuildActionLayer(AnimatorController controller, AnimationClip slap, AnimationClip hammer, AnimationClip throwing, AnimationClip tankShot)
        {
            var mask = new AvatarMask { name = "MonsterAction" };
            mask.transformCount = 3;
            mask.SetTransformPath(0, Body);
            mask.SetTransformActive(0, true);
            mask.SetTransformPath(1, ArmLeft);
            mask.SetTransformActive(1, true);
            mask.SetTransformPath(2, ArmRight);
            mask.SetTransformActive(2, true);
            string maskPath = Directory + "/MonsterAction.mask";
            AssetDatabase.DeleteAsset(maskPath);
            AssetDatabase.CreateAsset(mask, maskPath);

            controller.AddLayer(MonsterView.ActionLayerName);
            AnimatorControllerLayer[] layers = controller.layers;
            AnimatorControllerLayer layer = layers[layers.Length - 1];
            layer.defaultWeight = 0f;
            layer.blendingMode = AnimatorLayerBlendingMode.Override;
            layer.avatarMask = mask;
            controller.layers = layers;

            AnimatorStateMachine machine = layer.stateMachine;
            AnimatorState none = machine.AddState(MonsterView.ActionNoneState);
            machine.defaultState = none;
            foreach ((string name, AnimationClip clip, string trigger) in new[]
            {
                (MonsterView.SlapState, slap, MonsterView.SlapParameter),
                (MonsterView.HammerState, hammer, MonsterView.HammerParameter),
                (MonsterView.ThrowState, throwing, MonsterView.ThrowParameter),
                (MonsterView.TankShotState, tankShot, MonsterView.ShootParameter)
            })
            {
                AnimatorState state = AddState(machine, name, clip);
                AnimatorStateTransition enter = FromAny(machine, state, 0f);
                enter.canTransitionToSelf = true;
                enter.AddCondition(AnimatorConditionMode.If, 0f, trigger);
                AnimatorStateTransition done = state.AddTransition(none);
                done.hasExitTime = true;
                done.exitTime = 1f;
                done.duration = 0f;
            }
        }

        static AnimatorState AddState(AnimatorStateMachine machine, string name, Motion motion)
        {
            AnimatorState state = machine.AddState(name);
            state.motion = motion;
            return state;
        }

        static AnimatorStateTransition FromAny(AnimatorStateMachine machine, AnimatorState to, float duration)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(to);
            transition.hasExitTime = false;
            transition.duration = duration;
            transition.canTransitionToSelf = false;
            return transition;
        }

        static AnimatorStateTransition Back(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.hasExitTime = false;
            transition.duration = duration;
            return transition;
        }

        static void Exit(AnimatorState from, AnimatorState to)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.hasExitTime = true;
            transition.exitTime = 0.92f;
            transition.duration = 0.08f;
        }

        /// <summary>
        /// The roar for the opening cutscene, played by a Timeline animation track on top of the
        /// controller: the body swells and shakes, leans back, and the arms go up.
        /// </summary>
        public static AnimationClip Roar()
        {
            return MonsterModels.Clip("Roar");
        }
    }
}
