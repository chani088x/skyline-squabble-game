using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Every shader of the game compiles. One that does not draws nothing at all in a build, and only the build's
    /// log says so: the water of the parks' ponds was not seen for that (story 128).
    /// </summary>
    public sealed class ShaderCompileTests
    {
        const string ShadersFolder = "Assets/Game/Shaders";

        /// <summary>The game's shaders, by their paths in the project.</summary>
        static IEnumerable<string> ShaderPaths()
        {
            return AssetDatabase.FindAssets("t:Shader", new[] { ShadersFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, System.StringComparer.Ordinal);
        }

        [Test]
        public void Folder_AsItStands_HoldsTheGamesShaders()
        {
            Assert.That(ShaderPaths().Count(), Is.GreaterThan(0), "no shader was found in " + ShadersFolder);
        }

        [TestCaseSource(nameof(ShaderPaths))]
        public void Shader_EveryPassOfIt_CompilesWithNoError(string path)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            Assert.That(shader, Is.Not.Null, path + " is not a shader");

            // A shader is compiled when it is first drawn, so each pass is compiled here and now.
            var material = new Material(shader);
            try
            {
                for (int pass = 0; pass < material.passCount; pass++)
                {
                    ShaderUtil.CompilePass(material, pass, true);
                }
            }
            finally
            {
                Object.DestroyImmediate(material);
            }

            string[] errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == ShaderCompilerMessageSeverity.Error)
                .Select(message => message.message + " (line " + message.line + ")")
                .Distinct()
                .ToArray();
            Assert.That(errors, Is.Empty, path + " does not compile: " + string.Join("; ", errors));
        }
    }
}
