using System.Collections.Generic;
using NUnit.Framework;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>The outline normals that keep the toon outline closed where vertices are split (story 040).</summary>
    public sealed class OutlineNormalsTests
    {
        [Test]
        public void VerticesAtOnePlace_ShareTheAverageOfTheirNormals()
        {
            // Arrange
            var vertices = new[] { Vector3.one, Vector3.one };
            var normals = new[] { Vector3.up, Vector3.right };

            // Act
            List<Vector3> outline = MeshBuilder.OutlineNormals(vertices, normals);

            // Assert
            Vector3 expected = new Vector3(1f, 1f, 0f).normalized;
            Assert.That(Vector3.Distance(outline[0], expected), Is.LessThan(1e-5f));
            Assert.That(Vector3.Distance(outline[1], expected), Is.LessThan(1e-5f));
        }

        [Test]
        public void VerticesApart_KeepTheirOwnNormal()
        {
            // Arrange
            var vertices = new[] { Vector3.zero, Vector3.right };
            var normals = new[] { Vector3.up, Vector3.forward };

            // Act
            List<Vector3> outline = MeshBuilder.OutlineNormals(vertices, normals);

            // Assert
            Assert.That(outline[0], Is.EqualTo(Vector3.up));
            Assert.That(outline[1], Is.EqualTo(Vector3.forward));
        }

        [Test]
        public void PositionsWithinHalfAMillimetre_CountAsOnePlace()
        {
            // Arrange: boundary value — positions are welded after rounding to the millimetre.
            var vertices = new[] { new Vector3(0.0101f, 0f, 0f), new Vector3(0.0104f, 0f, 0f) };
            var normals = new[] { Vector3.up, Vector3.right };

            // Act
            List<Vector3> outline = MeshBuilder.OutlineNormals(vertices, normals);

            // Assert
            Assert.That(outline[0], Is.EqualTo(outline[1]));
        }
    }
}
