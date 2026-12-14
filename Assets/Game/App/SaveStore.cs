using System;
using System.IO;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>Everything kept between runs about the player's progress, as written to the save file.</summary>
    [Serializable]
    public sealed class SaveData
    {
        public const int CurrentVersion = 1;

        public int Version = CurrentVersion;

        /// <summary>True once a training run has reached its first checkpoint.</summary>
        public bool TrainingStarted;
        public bool TrainingCompleted;

        /// <summary>The quest in progress and how far its objectives have got.</summary>
        public int Stage;
        public int[] ObjectiveCounts = Array.Empty<int>();

        /// <summary>Where the monster is on the course and what it has done there.</summary>
        public CourseProgress Course = new CourseProgress();

        /// <summary>Time spent in the current training run, and the best finished run.</summary>
        public float ElapsedSeconds;
        public float BestSeconds;

        /// <summary>How often each achievement kind has happened, by <c>AchievementKind</c>. Story 028.</summary>
        public int[] Achievements = Array.Empty<int>();

        public int SaveCount;
        public string SavedAtUtc = string.Empty;
    }

    /// <summary>What reading the save file found.</summary>
    public enum SaveLoadResult
    {
        Missing,
        Loaded,
        Corrupt,
        TooLarge,
        NewerVersion,

        /// <summary>The file was changed outside the game: its seal does not fit, or has been taken off.</summary>
        Tampered
    }

    /// <summary>Turns save text into data and back, and repairs what does not make sense. No file access.</summary>
    public static class SaveCodec
    {
        public const int MaxCharacters = 64 * 1024;
        public const float MaxSeconds = 100f * 3600f;
        const int MaxListLength = 256;

        public static string ToText(SaveData data)
        {
            return JsonUtility.ToJson(data, true);
        }

        const string SealMarker = "\n#seal:";

        /// <summary>
        /// Adds a seal to save text: a line at the end that only this installation's key produces
        /// for exactly this text (SEC-001). Change one character of the text and the seal no longer
        /// fits. The text itself stays readable.
        /// </summary>
        public static string Seal(string body, byte[] key)
        {
            return body + SealMarker + Hmac(body, key);
        }

        /// <summary>
        /// Takes the seal off save text and says whether it fits.
        /// </summary>
        /// <param name="body">The text without its seal; the whole text when it never had one.</param>
        /// <param name="wasSealed">False for text with no seal, which a save from before seals existed has. Whether to accept that is the caller's decision.</param>
        /// <returns>False only when there is a seal and it does not fit the text or the key.</returns>
        public static bool TryUnseal(string text, byte[] key, out string body, out bool wasSealed)
        {
            body = text ?? string.Empty;
            int at = body.LastIndexOf(SealMarker, StringComparison.Ordinal);
            wasSealed = at >= 0;
            if (!wasSealed)
            {
                return true;
            }

            string seal = body.Substring(at + SealMarker.Length).Trim();
            body = body.Substring(0, at);
            return SameText(seal, Hmac(body, key));
        }

        /// <summary>The seal for a win/loss/draw record, which is kept with the preferences rather than in the save file.</summary>
        public static string RecordSeal(byte[] key, int wins, int losses, int draws)
        {
            return Hmac("record:" + wins + "," + losses + "," + draws, key);
        }

        /// <summary>The seal for the experience total (story 051), kept with the preferences beside the record's.</summary>
        public static string ExperienceSeal(byte[] key, int experience)
        {
            return Hmac("experience:" + experience, key);
        }

        static string Hmac(string text, byte[] key)
        {
            using (var hmac = new System.Security.Cryptography.HMACSHA256(key ?? Array.Empty<byte>()))
            {
                byte[] digest = hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text ?? string.Empty));
                var hex = new System.Text.StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                {
                    hex.Append(value.ToString("x2"));
                }

                return hex.ToString();
            }
        }

        /// <summary>Compares every character whatever the first difference is, so the time taken says nothing about where it was.</summary>
        static bool SameText(string a, string b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            int difference = 0;
            for (int i = 0; i < a.Length; i++)
            {
                difference |= a[i] ^ b[i];
            }

            return difference == 0;
        }

        /// <summary>Reads save text. Anything but <see cref="SaveLoadResult.Loaded"/> returns fresh data.</summary>
        public static SaveLoadResult Parse(string text, out SaveData data)
        {
            data = new SaveData();
            if (string.IsNullOrWhiteSpace(text))
            {
                return SaveLoadResult.Corrupt;
            }

            if (text.Length > MaxCharacters)
            {
                return SaveLoadResult.TooLarge;
            }

            SaveData parsed;
            try
            {
                parsed = JsonUtility.FromJson<SaveData>(text);
            }
            catch (ArgumentException)
            {
                return SaveLoadResult.Corrupt;
            }

            if (parsed == null || parsed.Version <= 0)
            {
                return SaveLoadResult.Corrupt;
            }

            if (parsed.Version > SaveData.CurrentVersion)
            {
                return SaveLoadResult.NewerVersion;
            }

            data = Sanitize(parsed);
            return SaveLoadResult.Loaded;
        }

        /// <summary>
        /// Forces every value into a range the game can use. The quest tracker and the simulation check
        /// the course-specific parts again when they take the data.
        /// </summary>
        public static SaveData Sanitize(SaveData data)
        {
            data.Version = SaveData.CurrentVersion;
            data.Stage = Mathf.Max(0, data.Stage);
            data.ObjectiveCounts = Limit(data.ObjectiveCounts);
            data.Achievements = Limit(data.Achievements);
            data.Course ??= new CourseProgress();
            data.Course.Items = Limit(data.Course.Items);
            if (data.Course.DeviceActive == null || data.Course.DeviceActive.Length > MaxListLength)
            {
                data.Course.DeviceActive = Array.Empty<bool>();
            }

            data.Course.Health = Finite(data.Course.Health, 0f, 100000f);
            data.ElapsedSeconds = Finite(data.ElapsedSeconds, 0f, MaxSeconds);
            data.BestSeconds = Finite(data.BestSeconds, 0f, MaxSeconds);
            data.SaveCount = Mathf.Max(0, data.SaveCount);
            data.SavedAtUtc ??= string.Empty;
            if (data.SavedAtUtc.Length > 40)
            {
                data.SavedAtUtc = data.SavedAtUtc.Substring(0, 40);
            }

            if (!data.TrainingStarted)
            {
                data.Stage = 0;
                data.ObjectiveCounts = Array.Empty<int>();
                data.Course = new CourseProgress();
                data.ElapsedSeconds = 0f;
            }

            return data;
        }

        static int[] Limit(int[] values)
        {
            if (values == null || values.Length > MaxListLength)
            {
                return Array.Empty<int>();
            }

            for (int i = 0; i < values.Length; i++)
            {
                values[i] = Mathf.Clamp(values[i], 0, 9999);
            }

            return values;
        }

        static float Finite(float value, float minimum, float maximum)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? minimum : Mathf.Clamp(value, minimum, maximum);
        }
    }

    /// <summary>Reads and writes the save file.</summary>
    public static class SaveStore
    {
#if AUTOTEST
        const string FileName = "autotest-profile.json";
#else
        const string FileName = "profile.json";
#endif
        const string BackupSuffix = ".unreadable";

        /// <summary>Where the save file is.</summary>
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Where a file that could not be read is moved, so it is not lost.</summary>
        public static string BackupPath => FilePath + BackupSuffix;

        /// <summary>What the last <see cref="Load"/> found.</summary>
        public static SaveLoadResult LastResult { get; private set; } = SaveLoadResult.Missing;

        /// <summary>
        /// Reads the save file. A file that cannot be used is set aside as a backup and the player
        /// starts fresh, rather than the game failing to start.
        /// </summary>
        public static SaveData Load()
        {
            string path = FilePath;
            if (!File.Exists(path))
            {
                LastResult = SaveLoadResult.Missing;
                return new SaveData();
            }

            try
            {
                if (new FileInfo(path).Length > SaveCodec.MaxCharacters * 4L)
                {
                    LastResult = SaveLoadResult.TooLarge;
                }
                else if (!SaveCodec.TryUnseal(File.ReadAllText(path), InstallSecret.Key, out string body, out bool wasSealed))
                {
                    LastResult = SaveLoadResult.Tampered;
                }
                else
                {
                    LastResult = SaveCodec.Parse(body, out SaveData data);
                    if (LastResult == SaveLoadResult.Loaded)
                    {
                        // A file with no seal is one from before seals existed, unless this
                        // installation has already written a sealed one: then the seal was removed.
                        if (wasSealed || !InstallSecret.SaveWasSealed)
                        {
                            return data;
                        }

                        LastResult = SaveLoadResult.Tampered;
                    }
                }

                File.Copy(path, BackupPath, true);
                File.Delete(path);
            }
            catch (IOException exception)
            {
                Debug.LogWarning("[Save] could not read the save file: " + exception.Message);
                LastResult = SaveLoadResult.Corrupt;
            }
            catch (UnauthorizedAccessException exception)
            {
                Debug.LogWarning("[Save] could not read the save file: " + exception.Message);
                LastResult = SaveLoadResult.Corrupt;
            }

            return new SaveData();
        }

        /// <summary>Writes the save file. The text goes to a temporary file first, so a crash mid-write leaves the old save intact.</summary>
        public static bool Save(SaveData data)
        {
            try
            {
                data.SaveCount++;
                data.SavedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
                string path = FilePath;
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, SaveCodec.Seal(SaveCodec.ToText(data), InstallSecret.Key));
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temporary, path);
                if (!InstallSecret.SaveWasSealed)
                {
                    InstallSecret.SaveWasSealed = true;
                    PlayerPrefs.Save();
                }

                return true;
            }
            catch (IOException exception)
            {
                Debug.LogWarning("[Save] could not write the save file: " + exception.Message);
                return false;
            }
            catch (UnauthorizedAccessException exception)
            {
                Debug.LogWarning("[Save] could not write the save file: " + exception.Message);
                return false;
            }
        }

        /// <summary>Removes the save file and any backup. Used by tests to start clean.</summary>
        public static void DeleteAll()
        {
            foreach (string path in new[] { FilePath, BackupPath, FilePath + ".tmp" })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
