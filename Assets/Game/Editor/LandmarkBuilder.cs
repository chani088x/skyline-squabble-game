using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Models the lookout on the island's hilltop with ProBuilder: a round terrace, a tower whose top is
    /// extruded and widened into a viewing deck, a cone roof, a flight of stairs, an arch and a door
    /// frame. The parts stay ProBuilder meshes in the scene, so they can be reshaped in the editor.
    /// </summary>
    public static class LandmarkBuilder
    {
        public const string RootName = "Landmark_Lookout";
        public const float TerraceRadius = 7.5f;
        public const float TerraceHeight = 1.4f;
        public const float TowerHeight = 9f;

        static readonly Color Stone = new Color32(0xE9, 0xE2, 0xD3, 0xFF);
        static readonly Color StoneDark = new Color32(0xB9, 0xB0, 0xA4, 0xFF);
        static readonly Color Roof = new Color32(0xFF, 0x8A, 0x7A, 0xFF);
        static readonly Color Wood = new Color32(0xB9, 0x8A, 0x5A, 0xFF);
        static readonly Color Trim = new Color32(0x7F, 0x90, 0xB5, 0xFF);

        /// <summary>Builds the lookout with its base on the ground at the origin of the returned object.</summary>
        public static GameObject Build(Material material)
        {
            var root = new GameObject(RootName) { layer = 2 };

            ProBuilderMesh terrace = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 14, TerraceRadius, TerraceHeight, 0);
            Finish(terrace, "Terrace", root.transform, new Vector3(0f, TerraceHeight * 0.5f, 0f), material, Stone, StoneDark);

            ProBuilderMesh tower = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 10, 2.6f, TowerHeight, 1);
            WidenTop(tower, 0.7f, 1.75f, 0.5f);
            Finish(tower, "Tower", root.transform, new Vector3(0f, TerraceHeight + (TowerHeight * 0.5f), 0f), material, Stone, Trim);

            ProBuilderMesh roof = ShapeGenerator.GenerateCone(PivotLocation.Center, 3.9f, 3.4f, 10);
            Finish(roof, "Roof", root.transform, new Vector3(0f, TerraceHeight + TowerHeight + 1.2f + 1.7f, 0f), material, Roof, Roof);

            ProBuilderMesh stairs = ShapeGenerator.GenerateStair(PivotLocation.Center, new Vector3(3.2f, TerraceHeight, 4.2f), 6, true);
            Finish(stairs, "Stairs", root.transform, new Vector3(0f, TerraceHeight * 0.5f, TerraceRadius + 2.1f), material, Wood, StoneDark);
            stairs.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            ProBuilderMesh arch = ShapeGenerator.GenerateArch(PivotLocation.Center, 180f, 2.6f, 0.7f, 1.1f, 8, true, true, true, true, true);
            Finish(arch, "Arch", root.transform, new Vector3(0f, TerraceHeight + 1.3f, TerraceRadius - 0.8f), material, Trim, Trim);

            ProBuilderMesh door = ShapeGenerator.GenerateDoor(PivotLocation.Center, 2.4f, 3.2f, 0.6f, 0.45f, 0.5f);
            Finish(door, "Door", root.transform, new Vector3(0f, TerraceHeight + 1.6f, 2.75f), material, Wood, Wood);
            return root;
        }

        /// <summary>
        /// Turns the top of a cylinder into an overhanging deck: extrude the top faces up, push the new
        /// ring outwards, then extrude once more to give the deck its thickness.
        /// </summary>
        static void WidenTop(ProBuilderMesh mesh, float rise, float widen, float thickness)
        {
            // Extrude moves the faces it is given and returns the new side walls, so the same faces are
            // still the top afterwards.
            List<Face> top = TopFaces(mesh);
            mesh.Extrude(top, ExtrudeMethod.FaceNormal, rise);
            var positions = new List<Vector3>(mesh.positions);
            foreach (int index in mesh.GetCoincidentVertices(top.SelectMany(face => face.distinctIndexes)))
            {
                Vector3 position = positions[index];
                positions[index] = new Vector3(position.x * widen, position.y, position.z * widen);
            }

            mesh.positions = positions;
            mesh.Extrude(top, ExtrudeMethod.FaceNormal, thickness);
        }

        /// <summary>The faces whose every corner lies on the mesh's highest level.</summary>
        static List<Face> TopFaces(ProBuilderMesh mesh)
        {
            IList<Vector3> positions = mesh.positions;
            float highest = positions.Max(position => position.y);
            return mesh.faces.Where(face => face.distinctIndexes.All(index => positions[index].y > highest - 0.001f)).ToList();
        }

        /// <summary>Names and places a part, paints its faces (upward faces one colour, the rest another) and rebuilds its mesh.</summary>
        static void Finish(ProBuilderMesh mesh, string name, Transform parent, Vector3 localPosition, Material material, Color sides, Color tops)
        {
            mesh.gameObject.name = name;
            mesh.gameObject.layer = 2;
            mesh.transform.SetParent(parent, false);
            mesh.transform.localPosition = localPosition;
            foreach (Face face in mesh.faces)
            {
                Vector3 normal = Math.Normal(mesh, face);
                mesh.SetFaceColor(face, normal.y > 0.7f ? tops : sides);
            }

            mesh.ToMesh();
            mesh.Refresh();
            MeshRenderer renderer = mesh.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
        }
    }
}
