#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Adds to the Android build the permissions an online match needs. Unity writes the manifest itself; this runs
    /// after it has, and adds only what is missing, so the rest of the manifest stays Unity's own for whatever version
    /// built it. The same network's rooms and their Wi-Fi permissions went with story 090.
    /// </summary>
    public sealed class AndroidManifestPermissions : IPostGenerateGradleAndroidProject
    {
        const string AndroidNamespace = "http://schemas.android.com/apk/res/android";

        /// <summary>Sockets at all; whether the phone is online.</summary>
        static readonly string[] Permissions =
        {
            "android.permission.INTERNET",
            "android.permission.ACCESS_NETWORK_STATE",

            // Keeps the Wi-Fi awake during an online match, so packets are not held back in bunches.
            "android.permission.WAKE_LOCK"
        };

        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var document = new XmlDocument();
            document.Load(manifestPath);
            XmlElement manifest = document.DocumentElement;
            foreach (string permission in Permissions)
            {
                if (!Declares(manifest, permission))
                {
                    XmlElement element = document.CreateElement("uses-permission");
                    element.SetAttribute("name", AndroidNamespace, permission);
                    manifest.AppendChild(element);
                }
            }

            // SEC-016: the name, record and save stay on the phone. Left at Android's default they go
            // into the device's cloud backup, and come back on another phone, where their seal
            // (SEC-001) would not fit that installation's key anyway.
            if (manifest.SelectSingleNode("application") is XmlElement application)
            {
                application.SetAttribute("allowBackup", AndroidNamespace, "false");
            }

            document.Save(manifestPath);
        }

        static bool Declares(XmlElement manifest, string permission)
        {
            foreach (XmlNode node in manifest.ChildNodes)
            {
                if (node is XmlElement element && element.Name == "uses-permission" && element.GetAttribute("name", AndroidNamespace) == permission)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
