using NUnit.Framework;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using UnityEngine;

namespace SkylineSquabble.Tests
{
    /// <summary>
    /// Story 080: maps. A map definition says how the ground is laid out and from what seed; the config builds
    /// the world from the active one. A choice is a map or "random"; a room's announcement and the request to
    /// join it name the map, and a host lets in only a client whose world was built for the same.
    /// </summary>
    public sealed class MapTests
    {
        GameConfig _config;
        MapDefinition _city;
        MapDefinition _other;

        [SetUp]
        public void CreateMaps()
        {
            _config = ScriptableObject.CreateInstance<GameConfig>();
            _city = ScriptableObject.CreateInstance<MapDefinition>();
            _city.Seed = _config.CitySeed;
            _other = ScriptableObject.CreateInstance<MapDefinition>();
            _other.Id = "other";
            _other.Seed = _config.CitySeed + 1;
            _other.FerrisWheel = false;
        }

        [TearDown]
        public void DestroyMaps()
        {
            Object.DestroyImmediate(_config);
            Object.DestroyImmediate(_city);
            Object.DestroyImmediate(_other);
        }

        [Test]
        public void NoMaps_TheCityFromTheConfigsSeed()
        {
            Assert.IsNull(_config.ActiveMap);
            Assert.AreEqual(1, _config.MapCount);
            Assert.IsTrue(_config.MapHasFerrisWheel);
            Assert.AreEqual(new CityLayout(_config.CitySeed).Buildings.Length, _config.City.Buildings.Length);
        }

        [Test]
        public void CityMap_BuildsTheSameCityAsBefore()
        {
            // Arrange
            var before = new CityLayout(_config.CitySeed);
            _config.Maps = new[] { _city };

            // Act
            CityLayout now = _config.City;

            // Assert
            Assert.AreEqual(before.Buildings.Length, now.Buildings.Length);
            for (int i = 0; i < before.Buildings.Length; i++)
            {
                Assert.AreEqual(before.Buildings[i].Position, now.Buildings[i].Position);
                Assert.AreEqual(before.Buildings[i].Size, now.Buildings[i].Size);
            }
        }

        [Test]
        public void SelectMap_AnotherMap_TheLayoutIsMadeAgainFromIt()
        {
            // Arrange
            _config.Maps = new[] { _city, _other };
            CityLayout first = _config.City;

            // Act
            _config.SelectMap(1);

            // Assert
            Assert.AreEqual(1, _config.ActiveMapIndex);
            Assert.AreSame(_other, _config.ActiveMap);
            Assert.AreNotSame(first, _config.City);
            Assert.IsFalse(_config.MapHasFerrisWheel);
            _config.SelectMap(9);
            Assert.AreEqual(1, _config.ActiveMapIndex, "kept in range");
        }

        [TestCase(0, 3, 0.9, 0)]
        [TestCase(2, 3, 0.1, 2)]
        [TestCase(7, 3, 0.1, 2)]
        [TestCase(MapChoice.Random, 3, 0.0, 0)]
        [TestCase(MapChoice.Random, 3, 0.5, 1)]
        [TestCase(MapChoice.Random, 3, 0.99, 2)]
        [TestCase(MapChoice.Random, 1, 0.99, 0)]
        public void Resolve_AChoice_IsThatMapOrOneByTheRoll(int choice, int count, double roll, int expected)
        {
            Assert.AreEqual(expected, MapChoice.Resolve(choice, count, roll));
        }

        [Test]
        public void Step_GoesThroughTheMapsThenRandomAndRound()
        {
            Assert.AreEqual(1, MapChoice.Step(0, 3, 1));
            Assert.AreEqual(2, MapChoice.Step(1, 3, 1));
            Assert.AreEqual(MapChoice.Random, MapChoice.Step(2, 3, 1));
            Assert.AreEqual(0, MapChoice.Step(MapChoice.Random, 3, 1));
            Assert.AreEqual(MapChoice.Random, MapChoice.Step(0, 3, -1));
            Assert.AreEqual(MapChoice.Random, MapChoice.Step(0, 1, 1), "one map: the city, then random");
            Assert.AreEqual(0, MapChoice.Step(MapChoice.Random, 1, 1));
        }

        [Test]
        public void NeedsReload_OnlyForAnotherMap()
        {
            Assert.IsFalse(MapChoice.NeedsReload(0, 0));
            Assert.IsTrue(MapChoice.NeedsReload(0, 1));
        }

        [Test]
        public void Payload_NamesTheMap_AndTheHostKnowsIt()
        {
            byte[] payload = NetProtocol.CreatePayload(NetProtocol.Version, 2);
            Assert.IsTrue(NetProtocol.IsCompatible(payload));
            Assert.AreEqual(2, NetProtocol.MapOf(payload));
            Assert.AreEqual(-1, NetProtocol.MapOf(new byte[] { 1, 2 }), "an older request names no map");
            Assert.IsFalse(NetProtocol.IsCompatible(System.BitConverter.GetBytes(NetProtocol.Version)), "the old two-byte request is refused");
            Assert.IsFalse(NetProtocol.IsCompatible(new byte[] { payload[0], payload[1], 2 }), "a request with no device key (protocol 20) is refused");
        }
    }
}
