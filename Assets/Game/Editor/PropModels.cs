using System;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// The props modelled in Blender: the squeaky hammer and the water gun (story 076) by
    /// <c>tools/blender/special_props.py</c> (source file <c>art/props/special_props.blend</c>), and the Ferris
    /// wheel (story 078) by <c>tools/blender/ferris_wheel.py</c>. Each FBX holds meshes with vertex colours; a
    /// colour with alpha 0 glows at night.
    /// </summary>
    public static class PropModels
    {
        /// <summary>
        /// A new mesh of a prop, ready for the toon shader (vertex colours and outline normals). With
        /// <paramref name="part"/>, the mesh of that object in a file holding several. Throws when the prop has
        /// not been exported.
        /// </summary>
        public static Mesh Load(string file, string part = null)
        {
            string path = PodiumModel.Folder + "/" + file + ".fbx";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
            {
                throw new InvalidOperationException("No prop at " + path + ". Export it with its script in tools/blender.");
            }

            MeshFilter found = null;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (part == null || filter.name == part || (filter.sharedMesh != null && filter.sharedMesh.name == part))
                {
                    found = filter;
                    break;
                }
            }

            if (found == null || found.sharedMesh == null)
            {
                throw new InvalidOperationException(path + " holds no mesh" + (part != null ? " called " + part : string.Empty) + ".");
            }

            return MonsterModels.Prepare(found.sharedMesh, part ?? file);
        }
    }
}
