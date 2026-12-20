using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SkylineSquabble.EditorTools;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 132: the news helicopter's model, antonmoek's "Low Poly Helicopter" (CC Attribution), as the build
    /// prepares it from the unchanged file: nose forward, its length, the palette's colours on its vertices, its
    /// rotors cut out about their own middles, nothing lost. And that the game still says whose model it is.
    /// </summary>
    public sealed class NewsHelicopterModelTests
    {
        const float NearMetres = 0.02f;
        const float NearAxis = 0.001f;

        // The file's own count (the page says 1.9k triangles).
        const int TrianglesInTheFile = 1930;

        // No rotor of a helicopter this long is under half a metre across.
        const float SmallestRotor = 0.5f;

        // The tail rotor sits well behind the middle: farther back than a quarter of the body's length.
        const float TailBehindShare = 0.25f;

        // A palette of flat colours: the helicopter has more than a couple of them.
        const int FewestColours = 3;
        const byte Opaque = 255;

        const string Notices = "THIRD-PARTY-NOTICES.md";
        const string Author = "antonmoek";
        const string Page = "https://sketchfab.com/3d-models/low-poly-helicopter-5bbed2de9baa4a13a7faa72653b78b64";
        const string Licence = "CC Attribution";

        NewsHelicopterModel.Parts _parts;

        [SetUp]
        public void LoadHelicopter()
        {
            _parts = NewsHelicopterModel.Load();
        }

        [TearDown]
        public void DropHelicopter()
        {
            Object.DestroyImmediate(_parts.Body);
            Object.DestroyImmediate(_parts.MainRotor);
            Object.DestroyImmediate(_parts.TailRotor);
        }

        [Test]
        public void Load_Prepared_BodyIsItsLengthWithTheNoseForward()
        {
            // Arrange: done in SetUp.
            Bounds body = _parts.Body.bounds;

            // Act: nothing to do; the preparation is what is checked.

            // Assert: nose to tail along z, the tail rotor behind, the body's middle on the pivot.
            Assert.AreEqual(NewsHelicopterModel.Length, body.size.z, NearMetres, "nose to tail");
            Assert.Less(_parts.TailHub.z, -NewsHelicopterModel.Length * TailBehindShare, "the tail rotor is at the back");
            Assert.AreEqual(0f, body.center.z, NearMetres, "the pivot is the body's middle, front to back");
            Assert.Greater(body.size.z, body.size.x, "longer than it is wide");
            Assert.Greater(body.size.z, body.size.y, "longer than it is tall");
        }

        [Test]
        public void Load_Prepared_RotorsTurnAboutTheirOwnMiddles()
        {
            // Arrange
            Bounds main = _parts.MainRotor.bounds;
            Bounds tail = _parts.TailRotor.bounds;

            // Assert: each rotor is there, and its mesh is centred on its own pivot, so turning it does not swing it about.
            Assert.Greater(main.size.x, tail.size.z, "the main rotor is the big one");
            Assert.Greater(tail.size.z, SmallestRotor, "the tail rotor is there");
            Assert.AreEqual(0f, main.center.magnitude, NearMetres, "main rotor");
            Assert.AreEqual(0f, tail.center.magnitude, NearMetres, "tail rotor");
        }

        [Test]
        public void Load_Prepared_MainRotorLiesFlatAboveTheBody()
        {
            // Arrange
            Bounds main = _parts.MainRotor.bounds;
            Bounds body = _parts.Body.bounds;

            // Assert: thinnest up and down, turning about the upright axis, its hub over the body's middle.
            Assert.Less(main.size.y, main.size.x);
            Assert.Less(main.size.y, main.size.z);
            Assert.AreEqual(1f, Mathf.Abs(_parts.MainAxis.y), NearAxis, "it turns about the upright axis");
            Assert.Greater(_parts.MainHub.y, body.center.y, "above the body's middle");
            Assert.Greater(main.size.x, body.size.x, "wider than the body");
        }

        [Test]
        public void Load_Prepared_TailRotorStandsOnItsSideAtTheTail()
        {
            // Arrange
            Bounds tail = _parts.TailRotor.bounds;

            // Assert: thinnest across, turning about the axis across the helicopter.
            Assert.Less(tail.size.x, tail.size.y);
            Assert.Less(tail.size.x, tail.size.z);
            Assert.AreEqual(1f, Mathf.Abs(_parts.TailAxis.x), NearAxis, "it turns about the axis across");
        }

        [Test]
        public void Load_Prepared_KeepsEveryTriangle()
        {
            // Act
            int triangles = (_parts.Body.triangles.Length + _parts.MainRotor.triangles.Length + _parts.TailRotor.triangles.Length) / 3;

            // Assert
            Assert.AreEqual(TrianglesInTheFile, triangles);
        }

        [Test]
        public void Load_Prepared_CarriesThePalettesColoursOnItsVertices()
        {
            // Arrange
            Color32[] colours = _parts.Body.colors32;
            var seen = new HashSet<int>();

            // Act
            foreach (Color32 colour in colours)
            {
                seen.Add((colour.r << 16) | (colour.g << 8) | colour.b);

                // Assert: nothing on it is marked to glow at night (alpha 0).
                Assert.AreEqual(Opaque, colour.a);
            }

            // Assert: a colour for every vertex, and not one colour for all of it.
            Assert.AreEqual(_parts.Body.vertexCount, colours.Length);
            Assert.GreaterOrEqual(seen.Count, FewestColours, "colours on the body");
        }

        [Test]
        public void Load_Prepared_PodHangsUnderTheNose()
        {
            // Arrange
            Bounds body = _parts.Body.bounds;

            // Assert: ahead of the middle, below it, on the centre line, not out past the nose.
            Assert.Greater(_parts.PodPlace.z, 0f, "ahead of the middle");
            Assert.Less(_parts.PodPlace.z, body.max.z, "behind the nose's tip");
            Assert.Less(_parts.PodPlace.y, body.center.y, "below the middle");
            Assert.AreEqual(0f, _parts.PodPlace.x, NearMetres, "on the centre line");
        }

        [Test]
        public void Notices_ShippedWithTheGame_NameTheModelItsAuthorAndItsLicence()
        {
            // Arrange: the notices file at the repository's root goes out with every build.
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), Notices);

            // Act
            string notices = File.ReadAllText(path);

            // Assert
            StringAssert.Contains(Author, notices);
            StringAssert.Contains(Page, notices);
            StringAssert.Contains(Licence, notices);
        }
    }
}
