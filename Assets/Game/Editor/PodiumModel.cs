using System;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// The podium the home screen's monster stands on (story 049), modelled in Blender by
    /// <c>tools/blender/podium.py</c> (source file <c>art/podium/podium.blend</c>): one mesh with vertex
    /// colours, its top at the origin. Its body and foot are painted in the colours the game turns to
    /// the chosen monster's (<see cref="PreviewCamera.PodiumColour"/>).
    /// </summary>
    public static class PodiumModel
    {
        /// <summary>Where the exported prop FBX files live.</summary>
        public const string Folder = "Assets/Game/Art/Props";

        /// <summary>The podium's FBX file.</summary>
        public const string Path = Folder + "/Podium.fbx";

        /// <summary>The body's and the foot's paint: the vertices in these colours take the chosen colour.</summary>
        public static readonly Color32[] TintColours = { PreviewCamera.PodiumBodyPaint, PreviewCamera.PodiumFootPaint };

        /// <summary>
        /// A new mesh of the podium, ready for the toon shader: vertex colours, outline normals and the
        /// mark on its tintable vertices. Throws when the model has not been exported.
        /// </summary>
        public static Mesh Load()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            if (model == null)
            {
                throw new InvalidOperationException("No podium at " + Path + ". Export it with tools/blender/podium.py.");
            }

            MeshFilter filter = model.GetComponentInChildren<MeshFilter>(true);
            if (filter == null || filter.sharedMesh == null)
            {
                throw new InvalidOperationException(Path + " holds no mesh.");
            }

            return MonsterModels.Prepare(filter.sharedMesh, "Podium", TintColours);
        }
    }

    /// <summary>Import settings for the prop FBX files: meshes as modelled, upright, readable, nothing else.</summary>
    public sealed class PropModelImport : AssetPostprocessor
    {
        bool IsProp => assetPath.StartsWith(PodiumModel.Folder + "/", StringComparison.Ordinal);

        /// <summary>Raise when these settings change, so Unity imports the props again.</summary>
        public override uint GetVersion()
        {
            return 3;
        }

        /// <summary>
        /// The lobby's sign pictures (story 053, <c>tools/blender/lobby_sign_pictures.py</c>): an atlas, so
        /// it is clamped at its edges; mipmapped and sharpened at a slant, since the signs are seen from
        /// across the square.
        /// </summary>
        void OnPreprocessTexture()
        {
            if (!IsProp)
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        void OnPreprocessModel()
        {
            if (!IsProp)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;

            // tools/blender/podium.py already turned the vertices upright (its exporter's "apply transform").
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = false;
            importer.isReadable = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importConstraints = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.generateSecondaryUV = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
        }
    }
}
