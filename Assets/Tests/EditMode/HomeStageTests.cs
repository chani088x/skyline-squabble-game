using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 050: the home screen's monster stands on a stage (flat ground, buildings behind) instead
    /// of over the city going round. The monster and its podium are the preview's picture laid over
    /// the middle of the screen; the main camera stands where the preview camera stands to the monster
    /// and opens its lens so that picture covers the angle it was taken with. Going to the stage and
    /// away from it cuts, so the view never sweeps through the stage's ground.
    /// </summary>
    public sealed class HomeStageTests
    {
        const float Scale = 2f;
        const float PodiumDepth = 1.4f;
        const float PictureLens = 38f;
        const float Frame = 0.1f;

        readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void DestroyMade()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        GameCamera MakeCamera()
        {
            var rig = new GameObject("Stage rig");
            _made.Add(rig);
            var sky = new GameObject("Sky");
            _made.Add(sky);
            GameCamera camera = rig.AddComponent<GameCamera>();
            camera.View = rig.AddComponent<Camera>();
            camera.Sky = sky.transform;
            return camera;
        }

        [Test]
        public void FieldOfViewFor_PictureFillingTheScreen_IsThePicturesLens()
        {
            // Act
            float lens = HomeStage.FieldOfViewFor(PictureLens, 1f);

            // Assert
            Assert.That(lens, Is.EqualTo(PictureLens).Within(0.001f));
        }

        [Test]
        public void FieldOfViewFor_PictureOfPartOfTheScreen_WidensSoTheEdgesStillMeet()
        {
            // Arrange: the home screen's picture, 760 of the 1080 units the canvas is high.
            const float share = 760f / 1080f;

            // Act
            float lens = HomeStage.FieldOfViewFor(PictureLens, share);

            // Assert: a ray to the picture's top edge leaves both cameras at the same angle.
            float pictureEdge = Mathf.Tan(PictureLens * 0.5f * Mathf.Deg2Rad);
            float screenEdge = Mathf.Tan(lens * 0.5f * Mathf.Deg2Rad) * share;
            Assert.That(screenEdge, Is.EqualTo(pictureEdge).Within(0.0001f));
            Assert.That(lens, Is.EqualTo(52.15f).Within(0.05f));
        }

        [Test]
        public void CameraPose_StandsWhereThePreviewStandsToTheMonster()
        {
            // Act
            HomeStage.CameraPose(Scale, PodiumDepth, PictureLens, 0.7f, out Vector3 position, out Quaternion rotation, out float _);

            // Assert: in front of the monster on the podium whose foot is at the origin, as far off and
            // as high as the preview camera in its cut-out mode, aimed at the same point on the monster.
            Vector3 feet = HomeStage.Origin + (Vector3.up * (PodiumDepth * Scale));
            Vector3 focus = feet + (Vector3.up * (PreviewCamera.CutoutFocusPerScale * Scale));
            Vector3 expected = focus + (Vector3.forward * (PreviewCamera.CutoutDistancePerScale * Scale)) + (Vector3.up * (PreviewCamera.CutoutRisePerScale * Scale));
            Assert.That(Vector3.Distance(position, expected), Is.LessThan(0.001f));
            Assert.That(Vector3.Angle(rotation * Vector3.forward, focus - position), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs((rotation * Vector3.right).y), Is.LessThan(0.0001f), "the view does not roll");
        }

        [Test]
        public void CameraPose_PodiumFoot_FallsWhereThePictureShowsIt()
        {
            // Arrange: a preview camera filming a monster in the city, as the home screen's picture.
            var previewObject = new GameObject("Preview");
            _made.Add(previewObject);
            Camera preview = previewObject.AddComponent<Camera>();
            preview.fieldOfView = PictureLens;
            preview.aspect = 1f;
            var monster = new Vector3(37f, 0f, -12f);
            Vector3 focus = monster + (Vector3.up * (PreviewCamera.CutoutFocusPerScale * Scale));
            previewObject.transform.position = focus + (Vector3.forward * (PreviewCamera.CutoutDistancePerScale * Scale)) + (Vector3.up * (PreviewCamera.CutoutRisePerScale * Scale));
            previewObject.transform.LookAt(focus);
            Vector3 footInCity = monster + new Vector3(2.68f * Scale, -PodiumDepth * Scale, 2.68f * Scale * 0.5f);

            // The stage camera, for a 16:9 screen with the picture 0.7 of its height in its middle.
            const float share = 0.7f;
            var stageObject = new GameObject("Stage camera");
            _made.Add(stageObject);
            Camera stage = stageObject.AddComponent<Camera>();
            stage.aspect = 16f / 9f;
            HomeStage.CameraPose(Scale, PodiumDepth, PictureLens, share, out Vector3 position, out Quaternion rotation, out float lens);
            stage.fieldOfView = lens;
            stageObject.transform.SetPositionAndRotation(position, rotation);
            Vector3 footOnStage = HomeStage.Origin + (footInCity - (monster + (Vector3.down * (PodiumDepth * Scale))));

            // Act: where each sees the podium's foot, both on the screen's height as unit.
            Vector3 inPicture = preview.WorldToViewportPoint(footInCity);
            Vector3 onScreen = stage.WorldToViewportPoint(footOnStage);
            var laid = new Vector2(((inPicture.x - 0.5f) * share) / stage.aspect, (inPicture.y - 0.5f) * share);
            var seen = new Vector2(onScreen.x - 0.5f, onScreen.y - 0.5f);

            // Assert
            Assert.That(Vector2.Distance(laid, seen), Is.LessThan(0.0005f), "picture " + laid + ", stage " + seen);
        }

        [Test]
        public void ShowStage_FromTheCity_CutsStraightToTheStage()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            for (int i = 0; i < 12; i++)
            {
                camera.ShowAttract(Frame);
            }

            HomeStage.CameraPose(Scale, PodiumDepth, PictureLens, 0.7f, out Vector3 position, out Quaternion rotation, out float lens);

            // Act
            camera.ShowStage(position, rotation, lens, Frame);

            // Assert
            Assert.That(camera.CurrentShot, Is.EqualTo(GameCamera.Shot.Stage));
            Assert.That(Vector3.Distance(camera.transform.position, position), Is.LessThan(0.001f));
            Assert.That(camera.View.fieldOfView, Is.EqualTo(lens).Within(0.001f));
        }

        [Test]
        public void ShowAttract_FromTheStage_CutsStraightToTheCity()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            HomeStage.CameraPose(Scale, PodiumDepth, PictureLens, 0.7f, out Vector3 position, out Quaternion rotation, out float lens);
            camera.ShowStage(position, rotation, lens, Frame);

            // Act
            camera.ShowAttract(Frame);

            // Assert: over the city at once, nowhere between it and the stage.
            Assert.That(camera.CurrentShot, Is.EqualTo(GameCamera.Shot.Attract));
            Assert.That(camera.transform.position.y, Is.LessThan(100f));
        }

        [Test]
        public void ShowThirdPerson_AfterTheCity_StillBlends()
        {
            // Arrange
            GameCamera camera = MakeCamera();
            for (int i = 0; i < 12; i++)
            {
                camera.ShowAttract(Frame);
            }

            Vector3 before = camera.transform.position;

            // Act: one short frame into the match.
            camera.ShowThirdPerson(new Vector3(20000f, 0f, 20000f), 0f, 0f, false, false, 0.01f);

            // Assert: still near where the city view was, on the way to the monster.
            Assert.That(Vector3.Distance(camera.transform.position, before), Is.LessThan(1000f));
        }
    }
}
