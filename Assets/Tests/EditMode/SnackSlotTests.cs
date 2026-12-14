using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 127: the three snacks are three toy foods modelled in Blender (a donut, a burger, a cake), each size of
    /// snack is drawn with its own, and the snack in the pouch is shown in a slot: in the bottom right corner, or on
    /// a touch screen clear of the on-screen controller.
    /// </summary>
    public sealed class SnackSlotTests
    {
        const int SnackSizes = 3;
        const float ReferenceHeight = 1080f;

        // The corner the slot stands in with a mouse: the last sixth of the width, the lowest fifth of the height.
        const float CornerFromLeft = 5f / 6f;
        const float CornerFromBottom = 1f / 5f;

        // A snack stands on the ground and is about two metres across, as the toys beside it are.
        const float GroundNear = 0.02f;
        const float LeastAcross = 1.8f;
        const float MostAcross = 2.5f;

        static readonly string[] Pictures = { "snack-donut", "snack-burger", "snack-cake" };
        static readonly string[] Models = { "SnackDonut", "SnackBurger", "SnackCake" };

        /// <summary>
        /// The canvas on the shapes of screen the game meets: 16:9, a 4:3 tablet (the canvas grows taller, never
        /// narrower), and two long phones.
        /// </summary>
        static readonly Vector2[] Canvases =
        {
            new Vector2(1920f, ReferenceHeight),
            new Vector2(1920f, 1440f),
            new Vector2(2400f, ReferenceHeight),
            new Vector2(2640f, ReferenceHeight)
        };

        GameObject _holder;

        [TearDown]
        public void DestroyHolder()
        {
            if (_holder != null)
            {
                Object.DestroyImmediate(_holder);
            }
        }

        [Test]
        public void PictureOf_EachSizeOfSnack_IsItsOwnPicture([Values(0, 1, 2)] int size)
        {
            Assert.AreEqual(Pictures[size], SnackSlot.PictureOf(size));
        }

        [Test]
        public void PictureOf_NoSnack_IsTheSmallSnacksPicture()
        {
            Assert.AreEqual(Pictures[0], SnackSlot.PictureOf(MonsterState.NoItem));
        }

        [Test]
        public void Pictures_AreInTheGame([Values(0, 1, 2)] int size)
        {
            Assert.IsNotNull(Resources.Load<Sprite>(UiArt.Folder + Pictures[size]), Pictures[size]);
        }

        [Test]
        public void Slot_WithAMouse_StandsInTheBottomRightCorner([ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            Rect slot = SnackSlot.RectOn(false, canvas);

            Assert.AreEqual(SnackSlot.Side, slot.width, "a slot of the training ground");
            Assert.Greater(slot.xMin, canvas.x * CornerFromLeft, "in the right of the screen");
            Assert.LessOrEqual(slot.xMax, canvas.x, "on the screen");
            Assert.GreaterOrEqual(slot.yMin, 0f, "on the screen");
            Assert.Less(slot.yMax, canvas.y * CornerFromBottom, "at the bottom of the screen");
        }

        [Test]
        public void Slot_OnATouchScreen_IsClearOfTheController([ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            Assert.IsTrue(SnackSlot.ClearOf(new TouchLayout(), canvas), "no part of the controller reaches into the slot");
        }

        [Test]
        public void Slot_OnATouchScreen_IsWholeOnTheScreen([ValueSource(nameof(Canvases))] Vector2 canvas)
        {
            Rect slot = SnackSlot.RectOn(true, canvas);

            Assert.AreEqual(SnackSlot.Side, slot.width, "a slot of the training ground");
            Assert.GreaterOrEqual(slot.xMin, 0f);
            Assert.LessOrEqual(slot.xMax, canvas.x);
            Assert.GreaterOrEqual(slot.yMin, 0f);
            Assert.Less(slot.yMax, canvas.y * CornerFromBottom, "at the bottom of the screen");
        }

        [Test]
        public void ClearOf_AControllerPartMovedOntoTheSlot_IsNotClear()
        {
            Vector2 canvas = Canvases[0];
            var layout = new TouchLayout();
            Vector2 slot = SnackSlot.RectOn(true, canvas).center;

            // The buttons are measured from the bottom right corner.
            layout.SetPlace(TouchPart.Snack, new Vector2(slot.x - canvas.x, slot.y));

            Assert.IsFalse(SnackSlot.ClearOf(layout, canvas));
        }

        [Test]
        public void SnackModels_AreTheDonutTheBurgerAndTheCake()
        {
            CollectionAssert.AreEqual(Models, GroundItemsView.SnackModels);
        }

        [Test]
        public void Model_StandsOnTheGroundAboutTwoMetresAcross([Values(0, 1, 2)] int size)
        {
            // Loading it also checks its vertex colours: the toon shader draws a mesh without them black.
            Mesh mesh = PropModels.Load(Models[size]);
            Bounds box = mesh.bounds;
            float across = Mathf.Max(box.size.x, box.size.z);

            Assert.AreEqual(0f, box.min.y, GroundNear, "stands on the ground");
            Assert.GreaterOrEqual(across, LeastAcross);
            Assert.LessOrEqual(across, MostAcross);
        }

        [Test]
        public void Models_AreThreeDifferentShapes()
        {
            int donut = PropModels.Load(Models[0]).vertexCount;
            int burger = PropModels.Load(Models[1]).vertexCount;
            int cake = PropModels.Load(Models[2]).vertexCount;

            Assert.AreNotEqual(donut, burger);
            Assert.AreNotEqual(burger, cake);
            Assert.AreNotEqual(donut, cake);
        }

        [Test]
        public void PrefabOf_EachSizeOfSnack_IsItsOwnModel()
        {
            GroundItemsView view = NewView(out MeshRenderer[] snacks, out _);

            Assert.AreSame(snacks[0], view.PrefabOf(GroundItemKind.SnackSmall));
            Assert.AreSame(snacks[1], view.PrefabOf(GroundItemKind.SnackMedium));
            Assert.AreSame(snacks[2], view.PrefabOf(GroundItemKind.SnackLarge));
        }

        [Test]
        public void PrefabOf_AToyOrATicket_IsStillItsOwn()
        {
            GroundItemsView view = NewView(out _, out MeshRenderer[] others);

            Assert.AreSame(others[0], view.PrefabOf(GroundItemKind.Hammer));
            Assert.AreSame(others[1], view.PrefabOf(GroundItemKind.WaterGun));
            Assert.AreSame(others[2], view.PrefabOf(GroundItemKind.WheelTicket));
        }

        /// <summary>A view of the things on the ground with a stand-in for each model.</summary>
        GroundItemsView NewView(out MeshRenderer[] snacks, out MeshRenderer[] others)
        {
            _holder = new GameObject("SnackSlotTests");
            GroundItemsView view = _holder.AddComponent<GroundItemsView>();
            snacks = new MeshRenderer[SnackSizes];
            for (int i = 0; i < snacks.Length; i++)
            {
                snacks[i] = NewModel(Models[i]);
            }

            others = new[] { NewModel("Hammer"), NewModel("WaterGun"), NewModel("Ticket") };
            view.SnackPrefabs = snacks;
            view.HammerPrefab = others[0];
            view.WaterGunPrefab = others[1];
            view.TicketPrefab = others[2];
            return view;
        }

        MeshRenderer NewModel(string name)
        {
            var model = new GameObject(name);
            model.transform.SetParent(_holder.transform, false);
            return model.AddComponent<MeshRenderer>();
        }
    }
}
