using System;
using Cinemachine;
using SkylineSquabble.App;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Builds the opening cutscene as a Timeline asset and the scene objects it plays on: three
    /// Cinemachine virtual cameras (the lookout, a flight over the city, the two monsters facing off),
    /// a Cinemachine track that cuts and blends between them, animation tracks that move the cameras
    /// and make the monsters roar, and a signal track that calls the cutscene director. And a second
    /// timeline (story 130), the last scene going round behind the title screen: the last shot's camera
    /// drifting a little where the film left it, the monsters roaring and stomping once a round.
    /// </summary>
    public static class CutsceneBuilder
    {
        public const string TimelinePath = Dir + "/Opening.playable";
        public const string LoopTimelinePath = Dir + "/OpeningLoop.playable";
        public const string DuelMovePath = Dir + "/" + DuelShot + "_Move.anim";
        public const string DuelSwayPath = Dir + "/" + DuelShot + "_Sway.anim";
        public const double Length = 14.0;
        public const double LoopLength = 10.0;
        public const int ShotCount = 3;
        public const int SignalCount = 5;
        public const int LoopSignalCount = 2;

        const string Dir = "Assets/Game/Generated/Cutscene";
        const string DuelShot = "ShotC_Duel";
        const int Samples = 24;
        const double ShotBStart = 4.4;
        const double ShotAEnd = 5.2;
        const double ShotCStart = 8.8;
        const double ShotBEnd = 9.6;
        const double RoarStart = 9.8;
        const double RoarLength = 3.6;

        /// <summary>The second monster roars this long after the first, and both stomp this long into the roar, twice.</summary>
        const double RoarStagger = 0.25;
        const double FirstStompAfterRoar = 0.6;
        const double SecondStompAfterRoar = 1.9;

        /// <summary>The loop's roar: after three seconds of breathing, and done well before the round ends.</summary>
        const double LoopRoarStart = 3.0;

        /// <summary>
        /// The last shot's camera: from here to there, low along the road south of the plaza. It stops where the
        /// two monsters stand either side of the title's buttons, which come up over this picture (story 130):
        /// nine metres further on, where it used to end, play's button covered the nearer one's face.
        /// </summary>
        static readonly Vector3 DuelFrom = new Vector3(-15f, 4.5f, -21.5f);
        static readonly Vector3 DuelTo = new Vector3(6f, 7.5f, -21.5f);

        /// <summary>The last shot rises evenly this far through, then eases to rest.</summary>
        const float DuelRiseEasesFrom = 0.6f;

        /// <summary>The loop's camera drifts this far back along the road, and this far up and down, in metres.</summary>
        const float LoopSwayBack = 1.2f;
        const float LoopSwayRise = 0.3f;

        /// <summary>The most of sin(t) * (1 - cos(t)) / 2, which shapes the loop's rise and fall.</summary>
        const float LoopRisePeak = 0.6495f;

        /// <summary>
        /// Where the last shot's camera is, 0 to 1 through the shot: tracking past the two monsters and rising, and
        /// coming to rest at the end, where the loop takes it over (story 130).
        /// </summary>
        public static Vector3 DuelCamera(float phase)
        {
            phase = Mathf.Clamp01(phase);
            float along = Mathf.SmoothStep(0f, 1f, phase);

            // An even rise that meets, with the same slope, a curve that flattens out at the end.
            float even = 2f / (1f + DuelRiseEasesFrom);
            float left = 1f - phase;
            float rise = phase <= DuelRiseEasesFrom ? even * phase : 1f - (even * left * left / (2f * (1f - DuelRiseEasesFrom)));
            return new Vector3(Mathf.Lerp(DuelFrom.x, DuelTo.x, along), Mathf.Lerp(DuelFrom.y, DuelTo.y, rise), DuelFrom.z);
        }

        /// <summary>
        /// Where the loop's camera is, 0 to 1 round the loop (story 130): it starts and ends at rest where the last
        /// shot stopped, and in between drifts a little back along the road, up and down.
        /// </summary>
        public static Vector3 LoopCamera(float phase)
        {
            float turn = Mathf.Repeat(phase, 1f) * 2f * Mathf.PI;
            float back = (1f - Mathf.Cos(turn)) * 0.5f;
            float rise = Mathf.Sin(turn) * back / LoopRisePeak;
            return DuelTo + new Vector3(-LoopSwayBack * back, LoopSwayRise * rise, 0f);
        }

        /// <summary>Creates the cutscene in the open scene and returns its director.</summary>
        public static CutsceneDirector Build(GameFlow flow, Camera mainCamera, GameCamera rig, Transform sky, MonsterView[] monsters, ParticleFx particles, AudioDirector audio, Vector3 lookout)
        {
            if (!AssetDatabase.IsValidFolder(Dir))
            {
                AssetDatabase.CreateFolder("Assets/Game/Generated", "Cutscene");
            }

            CinemachineBrain brain = mainCamera.gameObject.AddComponent<CinemachineBrain>();
            brain.m_DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.EaseInOut, 0.8f);
            brain.m_UpdateMethod = CinemachineBrain.UpdateMethod.LateUpdate;
            brain.enabled = false;

            var root = new GameObject("Cutscene");
            PlayableDirector playable = root.AddComponent<PlayableDirector>();
            playable.playOnAwake = false;

            // The film holds on its last frame: the director takes it off and starts the loop in the same frame.
            playable.extrapolationMode = DirectorWrapMode.Hold;
            playable.timeUpdateMode = DirectorUpdateMode.GameTime;
            SignalReceiver receiver = root.AddComponent<SignalReceiver>();
            CutsceneDirector cutscene = root.AddComponent<CutsceneDirector>();
            cutscene.Flow = flow;
            cutscene.Timeline = playable;
            cutscene.Brain = brain;
            cutscene.Rig = rig;
            cutscene.Sky = sky;
            cutscene.Particles = particles;
            cutscene.Audio = audio;

            var loopObject = new GameObject("TitleLoop");
            loopObject.transform.SetParent(root.transform, false);
            PlayableDirector loop = loopObject.AddComponent<PlayableDirector>();
            loop.playOnAwake = false;
            loop.extrapolationMode = DirectorWrapMode.Loop;
            loop.timeUpdateMode = DirectorUpdateMode.GameTime;
            cutscene.Loop = loop;

            Transform lookCity = Target(root.transform, "Look_City", new Vector3(0f, 30f, 0f));
            Transform lookPlaza = Target(root.transform, "Look_Plaza", new Vector3(0f, 9f, 0f));
            Transform lookDuel = Target(root.transform, "Look_Duel", new Vector3(0f, 7f, 0f));

            AssetDatabase.DeleteAsset(TimelinePath);
            TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, TimelinePath);
            timeline.editorSettings.frameRate = 60d;
            playable.playableAsset = timeline;

            CinemachineTrack cameras = timeline.CreateTrack<CinemachineTrack>(null, "Cameras");
            playable.SetGenericBinding(cameras, brain);

            // Shot A: behind the lookout tower, easing towards it, the city across the water.
            Vector3 fromA = lookout + new Vector3(-50f, 24f, -44f);
            Vector3 toA = lookout + new Vector3(-32f, 17f, -25f);
            Shot(timeline, playable, cameras, root.transform, "ShotA_Lookout", lookCity, 46f, 0d, ShotAEnd, false, phase => Vector3.Lerp(fromA, toA, Mathf.SmoothStep(0f, 1f, phase)), out Animator _);

            // Shot B: down over the rooftops towards the plaza, ending above the road that the last shot
            // starts on, so the blend between them does not cut through a tower.
            Shot(timeline, playable, cameras, root.transform, "ShotB_Flyover", lookPlaza, 58f, ShotBStart, ShotBEnd, false, phase =>
                Vector3.Lerp(new Vector3(-170f, 78f, -240f), new Vector3(-20f, 27f, -72f), Mathf.SmoothStep(0f, 1f, phase)), out Animator _);

            // Shot C: low along the road south of the plaza, tracking past the two monsters. The plaza is
            // ringed by tall buildings, so the camera keeps to the road, where nothing stands. It comes to rest
            // at its end, where the loop goes on from (story 130).
            CinemachineVirtualCamera duel = Shot(timeline, playable, cameras, root.transform, DuelShot, lookDuel, 62f, ShotCStart, Length, true, DuelCamera, out Animator duelRig);

            AnimationClip roar = MonsterAnimationBuilder.Roar();
            Roars(timeline, playable, monsters, roar, RoarStart);

            SignalTrack signals = timeline.CreateTrack<SignalTrack>(null, "Signals");
            playable.SetGenericBinding(signals, receiver);
            SignalAsset showTitle = Signal("ShowTitle");
            SignalAsset hideTitle = Signal("HideTitle");
            SignalAsset stomp = Signal("MonstersStomp");
            React(receiver, showTitle, cutscene.ShowTitle);
            React(receiver, hideTitle, cutscene.HideTitle);
            React(receiver, stomp, cutscene.MonstersStomp);
            Emit(signals, 1.0, showTitle, true);
            Emit(signals, 4.6, hideTitle, true);
            Emit(signals, RoarStart + FirstStompAfterRoar, stomp, true);
            Emit(signals, RoarStart + SecondStompAfterRoar, stomp, true);
            Emit(signals, 12.3, showTitle, true);
            EditorUtility.SetDirty(timeline);

            BuildLoop(loop, brain, receiver, duel, duelRig, monsters, roar, stomp);
            AssetDatabase.SaveAssets();
            return cutscene;
        }

        /// <summary>
        /// The loop (story 130): the last shot's camera, live for the whole of it and drifting a little, the monsters
        /// roaring once a round, and their stomps. It begins and ends alike, the camera at rest in one place and the
        /// monsters breathing, so it goes round without a seam.
        /// </summary>
        static void BuildLoop(PlayableDirector playable, CinemachineBrain brain, SignalReceiver receiver, CinemachineVirtualCamera camera, Animator cameraRig, MonsterView[] monsters, AnimationClip roar, SignalAsset stomp)
        {
            AssetDatabase.DeleteAsset(LoopTimelinePath);
            TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, LoopTimelinePath);
            timeline.editorSettings.frameRate = 60d;
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = LoopLength;
            playable.playableAsset = timeline;

            CinemachineTrack cameras = timeline.CreateTrack<CinemachineTrack>(null, "Cameras");
            playable.SetGenericBinding(cameras, brain);
            Live(playable, cameras, camera, DuelShot, 0d, LoopLength);
            Move(timeline, playable, cameraRig, DuelShot, DuelShot + "_Sway", DuelSwayPath, 0d, LoopLength, true, true, LoopCamera);
            Roars(timeline, playable, monsters, roar, LoopRoarStart);

            SignalTrack signals = timeline.CreateTrack<SignalTrack>(null, "Signals");
            playable.SetGenericBinding(signals, receiver);

            // Every time round, not once.
            Emit(signals, LoopRoarStart + FirstStompAfterRoar, stomp, false);
            Emit(signals, LoopRoarStart + SecondStompAfterRoar, stomp, false);
            EditorUtility.SetDirty(timeline);
        }

        static Transform Target(Transform parent, string name, Vector3 position)
        {
            var target = new GameObject(name).transform;
            target.SetParent(parent, false);
            target.position = position;
            return target;
        }

        /// <summary>
        /// One shot: a virtual camera that always looks at its target, a clip on the camera track that
        /// makes it the live camera, and an animation track that moves it along a path.
        /// </summary>
        static CinemachineVirtualCamera Shot(TimelineAsset timeline, PlayableDirector playable, CinemachineTrack cameras, Transform parent, string name, Transform lookAt, float fieldOfView, double start, double end, bool restsAtEnd, Func<float, Vector3> path, out Animator animator)
        {
            // The camera is a child of the animated object, so its motion is plain animation, not root motion.
            var rig = new GameObject(name + "_Rig");
            rig.transform.SetParent(parent, false);
            animator = rig.AddComponent<Animator>();
            var cameraObject = new GameObject(name);
            cameraObject.transform.SetParent(rig.transform, false);
            cameraObject.transform.localPosition = path(0f);
            CinemachineVirtualCamera camera = cameraObject.AddComponent<CinemachineVirtualCamera>();
            camera.m_Lens.FieldOfView = fieldOfView;
            camera.m_Lens.NearClipPlane = 0.3f;
            camera.m_Lens.FarClipPlane = 2600f;
            camera.m_LookAt = lookAt;
            camera.AddCinemachineComponent<CinemachineHardLookAt>();

            Live(playable, cameras, camera, name, start, end);
            Move(timeline, playable, animator, name, name + "_Move", Dir + "/" + name + "_Move.anim", start, end - start, false, restsAtEnd, path);
            return camera;
        }

        /// <summary>A clip on the camera track that makes a virtual camera the live one.</summary>
        static void Live(PlayableDirector playable, CinemachineTrack cameras, CinemachineVirtualCamera camera, string name, double start, double end)
        {
            TimelineClip shot = cameras.CreateClip<CinemachineShot>();
            shot.displayName = name;
            shot.start = start;
            shot.duration = end - start;
            var reference = new ExposedReference<CinemachineVirtualCameraBase> { exposedName = GUID.Generate().ToString() };
            ((CinemachineShot)shot.asset).VirtualCamera = reference;
            playable.SetReferenceValue(reference.exposedName, camera);
        }

        /// <summary>An animation track that moves a camera, the child of its animator, along a path.</summary>
        static void Move(TimelineAsset timeline, PlayableDirector playable, Animator animator, string childPath, string clipName, string clipPath, double start, double length, bool restsAtStart, bool restsAtEnd, Func<float, Vector3> path)
        {
            float seconds = (float)length;
            var move = new AnimationClip { name = clipName, frameRate = 60f };
            SetCurve(move, childPath, "m_LocalPosition.x", seconds, restsAtStart, restsAtEnd, phase => path(phase).x);
            SetCurve(move, childPath, "m_LocalPosition.y", seconds, restsAtStart, restsAtEnd, phase => path(phase).y);
            SetCurve(move, childPath, "m_LocalPosition.z", seconds, restsAtStart, restsAtEnd, phase => path(phase).z);
            AssetDatabase.DeleteAsset(clipPath);
            AssetDatabase.CreateAsset(move, clipPath);

            AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, clipName);
            TimelineClip clip = track.CreateClip(move);
            clip.start = start;
            clip.duration = seconds;
            playable.SetGenericBinding(track, animator);
        }

        /// <summary>One roar for each monster, the second a moment after the first.</summary>
        static void Roars(TimelineAsset timeline, PlayableDirector playable, MonsterView[] monsters, AnimationClip roar, double start)
        {
            for (int i = 0; i < monsters.Length; i++)
            {
                AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, "Roar_" + i);
                track.trackOffset = TrackOffset.ApplySceneOffsets;
                TimelineClip clip = track.CreateClip(roar);
                clip.start = start + (i * RoarStagger);
                clip.duration = RoarLength;
                clip.easeInDuration = 0.2;
                clip.easeOutDuration = 0.3;
                playable.SetGenericBinding(track, monsters[i].Animator);
            }
        }

        static void SetCurve(AnimationClip clip, string childPath, string property, float seconds, bool restsAtStart, bool restsAtEnd, Func<float, float> value)
        {
            var keys = new Keyframe[Samples + 1];
            for (int i = 0; i <= Samples; i++)
            {
                float phase = i / (float)Samples;
                keys[i] = new Keyframe(phase * seconds, value(phase));
            }

            var curve = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++)
            {
                curve.SmoothTangents(i, 0f);
            }

            // Smoothing gives an end key the slope of the piece next to it: one the path rests at is flat.
            if (restsAtStart)
            {
                Flatten(curve, 0);
            }

            if (restsAtEnd)
            {
                Flatten(curve, keys.Length - 1);
            }

            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(childPath, typeof(Transform), property), curve);
        }

        static void Flatten(AnimationCurve curve, int index)
        {
            Keyframe key = curve[index];
            key.inTangent = 0f;
            key.outTangent = 0f;
            curve.MoveKey(index, key);
        }

        static SignalAsset Signal(string name)
        {
            string path = Dir + "/" + name + ".signal";
            SignalAsset signal = AssetDatabase.LoadAssetAtPath<SignalAsset>(path);
            if (signal == null)
            {
                signal = ScriptableObject.CreateInstance<SignalAsset>();
                AssetDatabase.CreateAsset(signal, path);
            }

            return signal;
        }

        static void React(SignalReceiver receiver, SignalAsset signal, UnityAction call)
        {
            var reaction = new UnityEvent();
            receiver.AddReaction(signal, reaction);
            UnityEventTools.AddPersistentListener(receiver.GetReaction(signal), call);
        }

        /// <summary>A signal on the track: once for the whole run of its timeline, or every time it comes round.</summary>
        static void Emit(SignalTrack track, double time, SignalAsset signal, bool once)
        {
            SignalEmitter emitter = track.CreateMarker<SignalEmitter>(time);
            emitter.asset = signal;
            emitter.emitOnce = once;
        }
    }
}
