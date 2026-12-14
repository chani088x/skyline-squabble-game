using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// The monsters modeled, rigged and animated in Blender (story-040-blender-monsters.md): the rig
    /// comes in with the bones where the game attaches the parts and unturned at rest (so Blender's
    /// axes were converted the right way), the prefab meshes carry what the toon shader reads, and the
    /// clips move the bones the way the game's clips always did. Joreumi and Suyeomi (story 047) are
    /// held to the same checks.
    /// </summary>
    public sealed class MonsterModelTests
    {
        /// <summary>Every playable monster, in character order (the order the look numbers them).</summary>
        static readonly string[] Monsters = { "Mungchi", "Todol", "Joreumi", "Suyeomi" };
        const float ArmsUpDegrees = -172f;

        readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void DestroyCopies()
        {
            foreach (GameObject made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        GameObject Model(string name)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(MonsterModels.PathOf(name));
            Assert.IsNotNull(model, name + " has been exported");
            GameObject copy = Object.Instantiate(model);
            _made.Add(copy);
            return copy;
        }

        GameObject Prefab(string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_" + name + ".prefab");
            Assert.IsNotNull(prefab, "the project builder has made the prefab");
            GameObject copy = Object.Instantiate(prefab);
            _made.Add(copy);
            return copy;
        }

        static Transform Find(GameObject root, string path)
        {
            Transform found = root.transform.Find(path);
            Assert.IsNotNull(found, "the rig has " + path);
            return found;
        }

        [TestCaseSource(nameof(Monsters))]
        public void Rig_BonesSitWhereTheGameAttachesTheParts(string name)
        {
            // Arrange
            GameObject rig = Prefab(name);

            // Act
            Transform body = Find(rig, "Body");
            Transform armRight = Find(rig, "Body/ArmRight");
            Transform footRight = Find(rig, "FootRight");
            Transform stepRight = Find(rig, "FootRight/StepRight");
            Transform hat = Find(rig, "Body/HatSocket");

            // Assert
            Assert.That(body.localPosition.magnitude, Is.LessThan(0.001f), "the body bone stands on the root");
            Assert.That(armRight.localPosition.x, Is.GreaterThan(1.5f), "the right arm is on the monster's right (+x)");
            Assert.That(armRight.localPosition.y, Is.InRange(1.5f, 2.5f), "the arms hang at shoulder height");
            Assert.That(footRight.localPosition.x, Is.GreaterThan(0.5f), "the right foot is on the right");
            Assert.That(footRight.localPosition.y, Is.EqualTo(0f).Within(0.01f), "the feet stand on the ground");
            Assert.That(stepRight.localPosition.magnitude, Is.LessThan(0.001f), "the step rests on its foot");
            Assert.That(hat.localPosition.y, Is.GreaterThan(3f), "the hat sits on top of the head");
            Transform eye = Find(rig, "Body/" + name + "_Eye0");
            Assert.That(eye.localPosition.z, Is.GreaterThan(0.5f), "the eyes are on the front (+z)");
        }

        [TestCaseSource(nameof(Monsters))]
        public void Rig_BonesAndPartsRestUnturned(string name)
        {
            // Arrange
            GameObject rig = Prefab(name);
            Assert.That(Quaternion.Angle(Quaternion.identity, Model(name).transform.localRotation), Is.LessThan(0.5f), "the export cancels Blender's z-up turn on the root");

            // Act and assert: the clips' angles are measured from the rest pose, so it must be unturned.
            foreach (string path in new[] { "Body", "Body/ArmLeft", "Body/ArmRight", "FootLeft", "FootLeft/StepLeft", "FootRight", "FootRight/StepRight" })
            {
                Transform bone = Find(rig, path);
                Assert.That(Quaternion.Angle(Quaternion.identity, bone.localRotation), Is.LessThan(0.5f), path + " rests unturned");
                Assert.That((bone.localScale - Vector3.one).magnitude, Is.LessThan(0.001f), path + " rests unscaled");
            }

            foreach (MeshFilter part in rig.GetComponentsInChildren<MeshFilter>())
            {
                if (part.name.StartsWith("Hat_"))
                {
                    continue;
                }

                if (!part.name.Contains("_Eye"))
                {
                    // The eyes ride the body bone at their own places; every other part sits on its bone's head.
                    Assert.That(part.transform.localPosition.magnitude, Is.LessThan(0.001f), part.name + " sits on its bone's head");
                }

                Assert.That(Quaternion.Angle(Quaternion.identity, part.transform.localRotation), Is.LessThan(0.5f), part.name + " is not turned on its bone");
            }
        }

        [Test]
        public void Characters_EveryPlayableMonsterHasAModelANameAndItsOwnColour()
        {
            // Act
            string[] names = SkylineSquabble.App.Strings.CharacterNames;

            // Assert: the look, the names and the models count the same monsters, each in a colour of its own.
            Assert.AreEqual(SkylineSquabble.Networking.NetProtocol.LookCharacterCount, Monsters.Length);
            Assert.AreEqual(Monsters.Length, names.Length);
            for (int character = 0; character < Monsters.Length; character++)
            {
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(MonsterModels.PathOf(Monsters[character])), Monsters[character] + " has been exported");
                Assert.IsFalse(string.IsNullOrEmpty(names[character]), Monsters[character] + " has a name");
                Assert.AreEqual(character, SkylineSquabble.Gameplay.PlayerColors.OwnColourOf(character), Monsters[character] + " has a colour of its own");
            }
        }

        [Test]
        public void Rig_HatTiltKeepsItsDirection()
        {
            // Act
            float todol = Mathf.DeltaAngle(0f, Find(Model("Todol"), "Body/HatSocket").localEulerAngles.z);
            float mungchi = Mathf.DeltaAngle(0f, Find(Model("Mungchi"), "Body/HatSocket").localEulerAngles.z);

            // Assert: Todol's hat sits right of the horn and leans further right (-24 degrees about forward).
            Assert.That(todol, Is.EqualTo(-24f).Within(0.5f));
            Assert.That(mungchi, Is.EqualTo(0f).Within(0.5f));
        }

        [TestCaseSource(nameof(Monsters))]
        public void Prefab_MeshesCarryVertexColoursAndOutlineNormals(string name)
        {
            // Arrange
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_" + name + ".prefab");
            Assert.IsNotNull(prefab, "the project builder has made the prefab");

            // Act
            MeshFilter[] parts = prefab.GetComponent<MonsterView>().Body.GetComponentsInChildren<MeshFilter>(true);

            // Assert
            Assert.That(parts.Length, Is.GreaterThan(3), "body, arms and eyes ride the body bone");
            foreach (MeshFilter part in parts)
            {
                Mesh mesh = part.sharedMesh;
                Assert.That(mesh.colors32.Length, Is.EqualTo(mesh.vertexCount), mesh.name + " has a colour per vertex");
                var outline = new List<Vector3>();
                mesh.GetUVs(1, outline);
                Assert.That(outline.Count, Is.EqualTo(mesh.vertexCount), mesh.name + " has outline normals");
                Assert.That(outline[0].magnitude, Is.EqualTo(1f).Within(0.001f));
                Assert.That(mesh.subMeshCount, Is.EqualTo(1), mesh.name + " draws with one material");
            }
        }

        [TestCaseSource(nameof(Monsters))]
        public void Prefab_BodyStandsOnTheGroundAtMonsterSize(string name)
        {
            // Arrange
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_" + name + ".prefab");

            // Act
            Bounds bounds = prefab.transform.Find("Body/" + name + "_Body").GetComponent<MeshFilter>().sharedMesh.bounds;

            // Assert
            Assert.That(bounds.min.y, Is.InRange(0f, 0.3f), "the body rests just above the ground");
            Assert.That(bounds.size.y, Is.InRange(3f, 5.5f), "the body is monster-sized, not 100 times off");
            Assert.That(bounds.size.x, Is.InRange(3f, 4.5f));
        }

        [TestCaseSource(nameof(Monsters))]
        public void Prefab_StaysWithinTheTriangleBudget(string name)
        {
            // Arrange: two monsters share the screen on phones; about 3,000 triangles each in code-built days.
            const int Budget = 5500;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_" + name + ".prefab");

            // Act: the hit marks (story 095) are drawn instead of their eye, one kind at a time, so an eye costs the
            // most of itself and its marks.
            int triangles = 0;
            var marks = new Dictionary<Transform, int>();
            foreach (MeshFilter part in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                int count = part.sharedMesh.triangles.Length / 3;
                if (part.name.StartsWith("Hat_"))
                {
                    continue;
                }

                if (part.name.StartsWith("HitCross") || part.name.StartsWith("HitSwirl"))
                {
                    Transform eye = part.transform.parent;
                    marks[eye] = Mathf.Max(marks.TryGetValue(eye, out int most) ? most : 0, count);
                    continue;
                }

                triangles += count;
            }

            foreach (KeyValuePair<Transform, int> mark in marks)
            {
                MeshFilter eye = mark.Key.GetComponent<MeshFilter>();
                triangles += Mathf.Max(0, mark.Value - (eye != null ? eye.sharedMesh.triangles.Length / 3 : 0));
            }

            // Assert
            Assert.That(triangles, Is.LessThanOrEqualTo(Budget), name + " draws " + triangles + " triangles");
        }

        [TestCaseSource(nameof(Monsters))]
        public void Prefab_SkinIsMarkedForThePlayersColour(string name)
        {
            // Arrange: in a game the skin takes the player's colour; eyes keep theirs (2026-11-28, phase 3).
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_" + name + ".prefab");
            MonsterView view = prefab.GetComponent<MonsterView>();

            // Act
            float body = MarkedShare(prefab.transform.Find("Body/" + name + "_Body").GetComponent<MeshFilter>().sharedMesh);
            float eye = MarkedShare(view.Eyes[0].GetComponentInChildren<MeshFilter>().sharedMesh);

            // Assert
            Assert.That(body, Is.GreaterThan(0.6f), name + "'s body is mostly skin");
            Assert.That(body, Is.LessThan(1f), name + "'s mouth and horns keep their own colours");
            Assert.That(eye, Is.EqualTo(0f), name + "'s eyes keep their colours");
            Assert.That(view.Character, Is.EqualTo(System.Array.IndexOf(Monsters, name)), "the prefab knows which monster it is");
            Assert.That(view.Skin, Is.EqualTo(MonsterModels.SkinOf(name)));
        }

        static float MarkedShare(Mesh mesh)
        {
            var marks = new List<Vector2>();
            mesh.GetUVs(2, marks);
            Assert.That(marks.Count, Is.EqualTo(mesh.vertexCount), mesh.name + " carries the skin mark");
            int marked = 0;
            foreach (Vector2 mark in marks)
            {
                marked += mark.x > 0.5f ? 1 : 0;
            }

            return marked / (float)marks.Count;
        }

        [Test]
        public void Prefab_KeepsTheDesignedSrgbColours()
        {
            // Arrange: the toon shader converts vertex colours from sRGB, so the FBX must keep sRGB bytes.
            var skin = new Color32(0xFF, 0x9E, 0xC4, 0xFF);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Monster_Mungchi.prefab");

            // Act
            Color32[] colours = prefab.transform.Find("Body/Mungchi_Body").GetComponent<MeshFilter>().sharedMesh.colors32;

            // Assert
            bool found = System.Array.Exists(colours, c => Mathf.Abs(c.r - skin.r) <= 1 && Mathf.Abs(c.g - skin.g) <= 1 && Mathf.Abs(c.b - skin.b) <= 1 && c.a == 255);
            Assert.That(found, "Mungchi's pink skin survives the export");
        }

        [Test]
        public void Clips_AllThereWithTheirLoopsAndEvents()
        {
            foreach (KeyValuePair<string, (bool Loop, (string Function, float Phase)[] Events)> entry in MonsterModels.Clips)
            {
                // Act
                AnimationClip clip = MonsterModels.Clip(entry.Key);

                // Assert
                Assert.That(AnimationUtility.GetAnimationClipSettings(clip).loopTime, Is.EqualTo(entry.Value.Loop), entry.Key + " loops as the game expects");
                AnimationEvent[] events = AnimationUtility.GetAnimationEvents(clip);
                Assert.That(events.Length, Is.EqualTo(entry.Value.Events.Length), entry.Key + " fires its events");
                for (int i = 0; i < events.Length; i++)
                {
                    Assert.That(events[i].functionName, Is.EqualTo(entry.Value.Events[i].Function));
                    Assert.That(events[i].time, Is.EqualTo(entry.Value.Events[i].Phase * clip.length).Within(0.002f), entry.Key + " fires on time");
                }
            }
        }

        [Test]
        public void Clips_MoveOnlyWhatTheGameAnimates()
        {
            foreach (string name in MonsterModels.Clips.Keys)
            {
                // Act
                EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(MonsterModels.Clip(name));

                // Assert: nothing on the arms' places, the feet holders or the hat, so both monsters can share.
                Assert.That(bindings.Length, Is.GreaterThan(0), name + " moves something");
                foreach (EditorCurveBinding binding in bindings)
                {
                    Assert.That(MonsterModels.KeepsCurve(name, binding.path, binding.propertyName), name + " moves only allowed curves, not " + binding.path + "." + binding.propertyName);
                }
            }
        }

        [Test]
        public void Clips_ArmsCarry_HoldsTheArmsUp()
        {
            // Arrange
            GameObject rig = Model("Todol");

            // Act
            MonsterModels.Clip("ArmsCarry").SampleAnimation(rig, 0f);

            // Assert: the same angle the clip built in code used, measured on the other monster.
            Quaternion expected = Quaternion.Euler(ArmsUpDegrees, 0f, 0f);
            Assert.That(Quaternion.Angle(expected, Find(rig, "Body/ArmLeft").localRotation), Is.LessThan(1f));
            Assert.That(Find(rig, "Body/ArmLeft").localPosition.x, Is.LessThan(-1.75f), "Todol's arm stays at Todol's shoulder");
        }

        [Test]
        public void Clips_StrafeLeft_LeansAndStepsLeft()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("StrafeLeft");

            // Act: a quarter of the cycle, the left foot furthest out.
            clip.SampleAnimation(rig, clip.length * 0.25f);

            // Assert: lean +7 degrees about forward; the left step goes to -x (the monster's left).
            Assert.That(Mathf.DeltaAngle(0f, Find(rig, "Body").localEulerAngles.z), Is.EqualTo(7f).Within(0.5f));
            Vector3 step = Find(rig, "FootLeft/StepLeft").localPosition;
            Assert.That(step.x, Is.EqualTo(-0.6f).Within(0.02f));
            Assert.That(step.y, Is.EqualTo(0.4f).Within(0.02f));
        }

        [Test]
        public void Clips_WalkForward_StepsForward()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("WalkForward");

            // Act
            clip.SampleAnimation(rig, clip.length * 0.25f);

            // Assert: the left foot up and in front (+z), the right one back on the ground.
            Vector3 left = Find(rig, "FootLeft/StepLeft").localPosition;
            Vector3 right = Find(rig, "FootRight/StepRight").localPosition;
            Assert.That(left.z, Is.EqualTo(0.75f).Within(0.02f));
            Assert.That(left.y, Is.EqualTo(0.4f).Within(0.02f));
            Assert.That(right.z, Is.EqualTo(-0.75f).Within(0.02f));
            Assert.That(right.y, Is.EqualTo(0f).Within(0.02f));
        }

        [Test]
        public void Clips_CelebrateSpin_TurnsTheBodyClockwiseSeenFromAbove()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("CelebrateSpin");

            // Act
            clip.SampleAnimation(rig, clip.length * 0.25f);

            // Assert: +90 degrees about up, as the code-built clip turned it.
            Assert.That(Mathf.DeltaAngle(0f, Find(rig, "Body").localEulerAngles.y), Is.EqualTo(90f).Within(1f));
        }

        [Test]
        public void Clips_Roar_LeansBackAndSwells()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("Roar");

            // Act
            clip.SampleAnimation(rig, clip.length * 0.5f);

            // Assert
            Transform body = Find(rig, "Body");
            Assert.That(Mathf.DeltaAngle(0f, body.localEulerAngles.x), Is.EqualTo(-14f).Within(0.5f));
            Assert.That(body.localScale.x, Is.GreaterThan(1.1f));
            Assert.That(clip.length, Is.EqualTo(3.6f).Within(0.01f), "the cutscene gives the roar 3.6 seconds");
        }

        /// <summary>Where the arm points, in the body's space: it hangs along its local -Y.</summary>
        static Vector3 Pointing(Transform arm)
        {
            return arm.localRotation * Vector3.down;
        }

        [Test]
        public void Clips_Blows_LandAsTheGameStrikes()
        {
            // Arrange: the game strikes on the press (story 095), so the clip must be at its hit at once.
            const float Latest = 0.06f;

            // Act
            AnimationEvent[] slap = AnimationUtility.GetAnimationEvents(MonsterModels.Clip("Slap"));
            AnimationEvent[] release = AnimationUtility.GetAnimationEvents(MonsterModels.Clip("Throw"));

            // Assert
            Assert.That(slap.Length, Is.EqualTo(1));
            Assert.That(slap[0].time, Is.LessThanOrEqualTo(Latest), "the slap lands in its first moment");
            Assert.That(release.Length, Is.EqualTo(1));
            Assert.That(release[0].time, Is.LessThanOrEqualTo(Latest), "the throw lets go in its first moment");
        }

        [Test]
        public void Clips_Throw_StartsFromTheCarryAndEndsWithTheArmsDown()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("Throw");
            Transform left = Find(rig, "Body/ArmLeft");
            Transform right = Find(rig, "Body/ArmRight");

            // Act and assert
            clip.SampleAnimation(rig, 0f);
            Assert.That(Quaternion.Angle(Quaternion.Euler(ArmsUpDegrees, 0f, 0f), left.localRotation), Is.LessThan(1f), "the throw starts where the building was held");
            clip.SampleAnimation(rig, 0.05f);
            Assert.That(Pointing(left).z, Is.GreaterThan(0.9f), "at the release the arms point ahead");
            Assert.That(Pointing(right).z, Is.GreaterThan(0.9f));
            clip.SampleAnimation(rig, clip.length);
            Assert.That(Quaternion.Angle(Quaternion.identity, left.localRotation), Is.LessThan(1f), "and it ends with the arms down");
            Assert.That(Quaternion.Angle(Quaternion.identity, right.localRotation), Is.LessThan(1f));
        }

        [Test]
        public void Clips_TankShot_KicksTheArmsBackAndEndsHoldingTheTankUp()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("TankShot");
            Transform left = Find(rig, "Body/ArmLeft");
            Quaternion carried = Quaternion.Euler(ArmsUpDegrees, 0f, 0f);

            // Act and assert
            clip.SampleAnimation(rig, 0f);
            Assert.That(Quaternion.Angle(carried, left.localRotation), Is.LessThan(1f), "the shot starts with the tank held up");
            clip.SampleAnimation(rig, 0.025f);
            Assert.That(Quaternion.Angle(carried, left.localRotation), Is.GreaterThan(15f), "the shot kicks the arms back");
            Assert.That(Pointing(left).z, Is.LessThan(-0.2f), "behind the head");
            clip.SampleAnimation(rig, clip.length);
            Assert.That(Quaternion.Angle(carried, left.localRotation), Is.LessThan(1f), "and ends holding the tank up again");
        }

        [Test]
        public void Clips_HammerSwing_GoesOverTheHeadAndDownInFrontFromWhereTheHammerIsHeld()
        {
            // Arrange: the direction the arm is held out in while a weapon is in hand (HeldWeaponsView).
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("HammerSwing");
            Transform right = Find(rig, "Body/ArmRight");
            var weapons = new GameObject("HeldWeapons");
            _made.Add(weapons);
            Vector3 held = weapons.AddComponent<HeldWeaponsView>().ArmHoldDirection;
            if (right.localPosition.x < 0f)
            {
                held.x = -held.x;
            }

            // Act and assert
            clip.SampleAnimation(rig, 0f);
            Assert.That(Vector3.Angle(held, Pointing(right)), Is.LessThan(6f), "the swing starts where the hammer is held out");
            clip.SampleAnimation(rig, 0.025f);
            Assert.That(Pointing(right).y, Is.GreaterThan(0.9f), "up over the head");
            clip.SampleAnimation(rig, 0.06f);
            Assert.That(Pointing(right).y, Is.LessThan(-0.3f), "then down");
            Assert.That(Pointing(right).z, Is.GreaterThan(0.5f), "in front");
            clip.SampleAnimation(rig, clip.length);
            Assert.That(Vector3.Angle(held, Pointing(right)), Is.LessThan(6f), "and back where it is held out");
        }

        [Test]
        public void Clips_Slap_SweepsTheRightArmAcrossTheFront()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("Slap");
            Transform right = Find(rig, "Body/ArmRight");
            float side = Mathf.Sign(right.localPosition.x);

            // Act
            clip.SampleAnimation(rig, 0.02f);
            Vector3 windUp = Pointing(right);
            clip.SampleAnimation(rig, 0.05f);
            Vector3 impact = Pointing(right);
            clip.SampleAnimation(rig, 0.09f);
            Vector3 through = Pointing(right);
            clip.SampleAnimation(rig, clip.length);

            // Assert: out to its own side, then ahead, then on across to the other side.
            Assert.That(windUp.x * side, Is.GreaterThan(0.5f), "the arm winds up out to its side");
            Assert.That(impact.z, Is.GreaterThan(0.9f), "it lands straight ahead");
            Assert.That(through.x * side, Is.LessThan(-0.3f), "and carries on across the front");
            Assert.That(Quaternion.Angle(Quaternion.identity, right.localRotation), Is.LessThan(1f), "then hangs down again");
        }

        [TestCase("HitFront", -1f)]
        [TestCase("HitBack", 1f)]
        public void Clips_Hit_SnapsTheBodyAwayFromTheBlowAndSettles(string name, float lean)
        {
            // Arrange: a blow from the front throws the body back (pitch below 0), one from behind forward.
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip(name);
            Transform body = Find(rig, "Body");

            // Act and assert
            clip.SampleAnimation(rig, 0.04f);
            Assert.That(Mathf.DeltaAngle(0f, body.localEulerAngles.x) * lean, Is.GreaterThan(15f), name + " snaps the body away from the blow");
            clip.SampleAnimation(rig, clip.length);
            Assert.That(Quaternion.Angle(Quaternion.identity, body.localRotation), Is.LessThan(1f), name + " ends upright");
            Assert.That(Quaternion.Angle(Quaternion.identity, Find(rig, "Body/ArmLeft").localRotation), Is.LessThan(1f), name + " ends with the arms down");
        }

        [Test]
        public void Clips_CelebrateHop_LiftsTheBody()
        {
            // Arrange
            GameObject rig = Model("Mungchi");
            AnimationClip clip = MonsterModels.Clip("CelebrateHop");

            // Act
            clip.SampleAnimation(rig, clip.length * 0.25f);

            // Assert
            Assert.That(Find(rig, "Body").localPosition.y, Is.EqualTo(1.1f).Within(0.02f));
        }
    }
}
