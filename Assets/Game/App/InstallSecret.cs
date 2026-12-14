using System;
using System.Security.Cryptography;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// A random key made once for this installation and kept with the preferences
    /// (production/security/security-audit-2026-11-24-full.md, SEC-001). The save file and the
    /// win/loss record are sealed with it, so a value changed in a text editor no longer matches its
    /// seal. It is not a secret from the person at the keyboard, who can read it where it is kept and
    /// make a new seal: it stops editing by hand, not a determined tool. Nothing leaves the machine.
    /// </summary>
    public static class InstallSecret
    {
#if AUTOTEST
        const string Prefix = "autotest.";
#else
        const string Prefix = "";
#endif
        const string KeyName = Prefix + "installKey";
        const string SaveSealedName = Prefix + "saveSealed";
        const string RecordSealedName = Prefix + "recordSealed";
        const int KeyBytes = 32;

        static byte[] _key;

        /// <summary>This installation's key. Made, and saved, the first time it is asked for.</summary>
        public static byte[] Key
        {
            get
            {
                if (_key != null)
                {
                    return _key;
                }

                try
                {
                    byte[] stored = Convert.FromBase64String(PlayerPrefs.GetString(KeyName, string.Empty));
                    if (stored.Length == KeyBytes)
                    {
                        _key = stored;
                        return _key;
                    }
                }
                catch (FormatException)
                {
                    // Not a key: a new one is made below, and whatever it sealed no longer matches.
                }

                var fresh = new byte[KeyBytes];
                using (var random = RandomNumberGenerator.Create())
                {
                    random.GetBytes(fresh);
                }

                PlayerPrefs.SetString(KeyName, Convert.ToBase64String(fresh));
                PlayerPrefs.Save();
                _key = fresh;
                return _key;
            }
        }

        /// <summary>
        /// True once a sealed save has been written here. From then on a save with no seal is one whose
        /// seal was taken off, not one from before seals existed.
        /// </summary>
        public static bool SaveWasSealed
        {
            get => PlayerPrefs.GetInt(SaveSealedName, 0) != 0;
            set => PlayerPrefs.SetInt(SaveSealedName, value ? 1 : 0);
        }

        /// <summary>The same, for the win/loss record.</summary>
        public static bool RecordWasSealed
        {
            get => PlayerPrefs.GetInt(RecordSealedName, 0) != 0;
            set => PlayerPrefs.SetInt(RecordSealedName, value ? 1 : 0);
        }

#if AUTOTEST
        /// <summary>Forgets the test installation's key and flags, so each scenario starts as a new installation.</summary>
        public static void ClearForTesting()
        {
            _key = null;
            PlayerPrefs.DeleteKey(KeyName);
            PlayerPrefs.DeleteKey(SaveSealedName);
            PlayerPrefs.DeleteKey(RecordSealedName);
        }
#endif
    }
}
