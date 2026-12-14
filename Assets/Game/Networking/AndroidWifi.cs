using System;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>
    /// What an online match needs from an Android phone's Wi-Fi: that it does not save power by holding packets back
    /// (see <see cref="HoldLowLatency"/>). The same network's room announcements, and the broadcast lock they needed,
    /// went with story 090. On every other platform these calls do nothing.
    /// </summary>
    public static class AndroidWifi
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject WifiManager()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject context = activity.Call<AndroidJavaObject>("getApplicationContext"))
            {
                return context.Call<AndroidJavaObject>("getSystemService", "wifi");
            }
        }

        const string LatencyTag = "skyline-squabble-match";

        // WifiManager.WIFI_MODE_FULL_LOW_LATENCY (Android 10 and later) and WIFI_MODE_FULL_HIGH_PERF.
        const int LowLatencyMode = 4;
        const int HighPerformanceMode = 3;
        const int LowLatencySdk = 29;

        static AndroidJavaObject _latencyLock;
        static bool _latencyFailureLogged;
#endif

        /// <summary>
        /// Asks the Wi-Fi not to save power during an online match. To save battery a phone's Wi-Fi
        /// sleeps between beacons and holds incoming packets until it wakes, then lets them go in a
        /// bunch: the other monster stood still and then jumped. Held only while an online session is
        /// open; needs the WAKE_LOCK permission. Does nothing anywhere but on Android.
        /// </summary>
        public static void HoldLowLatency()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_latencyLock != null)
            {
                return;
            }

            try
            {
                int sdk;
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    sdk = version.GetStatic<int>("SDK_INT");
                }

                using (AndroidJavaObject wifi = WifiManager())
                {
                    _latencyLock = wifi.Call<AndroidJavaObject>("createWifiLock", sdk >= LowLatencySdk ? LowLatencyMode : HighPerformanceMode, LatencyTag);
                    _latencyLock.Call("setReferenceCounted", false);
                    _latencyLock.Call("acquire");
                }
            }
            catch (Exception exception)
            {
                // The match still plays; it is only less smooth on a phone that saves power on its Wi-Fi.
                _latencyLock = null;
                if (!_latencyFailureLogged)
                {
                    _latencyFailureLogged = true;
                    Debug.LogWarning("[AndroidWifi] Could not hold the low-latency lock: " + exception.Message);
                }
            }
#endif
        }

        /// <summary>Lets the Wi-Fi save power again.</summary>
        public static void ReleaseLowLatency()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_latencyLock == null)
            {
                return;
            }

            try
            {
                _latencyLock.Call("release");
            }
            catch (Exception)
            {
                // Already released by the system.
            }

            _latencyLock.Dispose();
            _latencyLock = null;
#endif
        }
    }
}
