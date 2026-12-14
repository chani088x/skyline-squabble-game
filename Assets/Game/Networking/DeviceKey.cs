using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// What tells one device from another in a match (story 090, the user 2026-12-03: "다중 클라이언트 접속도 막아라"):
    /// a joining machine sends it, and the host lets in no second machine with a key already in the match. It is a
    /// hash of the device's own id, so the id itself never leaves the device.
    /// </summary>
    public static class DeviceKey
    {
        const string Salt = "SkylineSquabble.device:";
        const string SavedIdKey = "device-id";

        static ulong _thisDevice;

        /// <summary>The key of an id: the first eight bytes of its salted SHA-256, never 0 (0 means none sent).</summary>
        public static ulong Of(string identifier)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Salt + (identifier ?? string.Empty)));
                ulong key = BitConverter.ToUInt64(hash, 0);
                return key == 0UL ? 1UL : key;
            }
        }

        /// <summary>
        /// This device's key, worked out once on the main thread. Where the system gives no id, one is made and kept
        /// in the preferences. In the test build every copy is a device of its own, unless "--deviceKey N" says which.
        /// </summary>
        public static ulong ThisDevice
        {
            get
            {
                if (_thisDevice == 0UL)
                {
                    _thisDevice = Work();
                }

                return _thisDevice;
            }
        }

        static ulong Work()
        {
#if AUTOTEST
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--deviceKey" && ulong.TryParse(args[i + 1], out ulong forced) && forced != 0UL)
                {
                    return forced;
                }
            }

            return Of(Guid.NewGuid().ToString("N"));
#else
            string id = SystemInfo.deviceUniqueIdentifier;
            if (string.IsNullOrEmpty(id) || id == SystemInfo.unsupportedIdentifier)
            {
                id = PlayerPrefs.GetString(SavedIdKey, string.Empty);
                if (id.Length == 0)
                {
                    id = Guid.NewGuid().ToString("N");
                    PlayerPrefs.SetString(SavedIdKey, id);
                    PlayerPrefs.Save();
                }
            }

            return Of(id);
#endif
        }
    }

    /// <summary>
    /// The host's list of the devices in its match (story 090): its own and one per player let in. A device already
    /// in the match is not let in again, so one machine holds one seat however many copies of the game it runs.
    /// </summary>
    public sealed class MatchDevices
    {
        readonly Dictionary<ulong, ulong> _byClient = new Dictionary<ulong, ulong>();

        /// <summary>The host's own device key.</summary>
        public ulong Host { get; set; }

        /// <summary>How many joining devices are in the match.</summary>
        public int Count => _byClient.Count;

        /// <summary>
        /// Lets the player <paramref name="clientId"/> in on <paramref name="key"/> unless that device is the host's or
        /// already in the match; a key of 0 (none sent) is not let in either.
        /// </summary>
        public bool TryAdmit(ulong clientId, ulong key)
        {
            if (key == 0UL || key == Host)
            {
                return false;
            }

            foreach (KeyValuePair<ulong, ulong> seated in _byClient)
            {
                if (seated.Value == key && seated.Key != clientId)
                {
                    return false;
                }
            }

            _byClient[clientId] = key;
            return true;
        }

        /// <summary>The player has left: their device may come back.</summary>
        public void Release(ulong clientId)
        {
            _byClient.Remove(clientId);
        }

        /// <summary>A new match: nobody has joined yet.</summary>
        public void Clear()
        {
            _byClient.Clear();
        }
    }
}
