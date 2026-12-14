#if UNITY_STANDALONE_WIN && !UNITY_EDITOR && !AUTOTEST
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// One game window on a PC (story 090, the user 2026-12-03: "게임창 여러개 띄울 수 있는데 이거 막아라"). The first
    /// copy holds a named mutex for as long as it runs; a second copy, from any folder, finds it held, brings the
    /// first copy's window to the front and closes. Only the Windows game: the test build starts several copies on
    /// purpose, the Editor is not the game, and a phone's system already runs one. The mutex is Windows' own
    /// (CreateMutexW): the game is built with IL2CPP, whose System.Threading.Mutex refuses a name ("Specified method
    /// is not supported"), and with it every copy started.
    /// </summary>
    public static class SingleInstance
    {
        /// <summary>The same for every copy of the game in this Windows session, whatever its folder.</summary>
        const string MutexName = "Local\\SkylineSquabble.OneWindow";

        const int ShowRestore = 9;
        const int ErrorAlreadyExists = 183;

        // Never closed: Windows lets the mutex go when this process ends, and not before.
        static IntPtr _held;
        static uint _myProcess;
        static string _title;
        static IntPtr _found;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Claim()
        {
            try
            {
                _held = CreateMutexW(IntPtr.Zero, true, MutexName);
                int error = Marshal.GetLastWin32Error();
                if (_held == IntPtr.Zero)
                {
                    // A mutex that cannot be made must not keep the game from starting.
                    Debug.LogWarning("[single] no mutex: error " + error);
                    return;
                }

                if (error != ErrorAlreadyExists)
                {
                    return;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[single] " + error.Message);
                return;
            }

            Debug.Log("[single] the game is already running; showing it and closing this copy");
            BringTheOtherToFront();
            Application.Quit();
        }

        /// <summary>The other copy's window: the top-level window of another process with the game's title.</summary>
        static void BringTheOtherToFront()
        {
            try
            {
                _myProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
                _title = Application.productName;
                _found = IntPtr.Zero;
                EnumWindows(OnWindow, IntPtr.Zero);
                if (_found != IntPtr.Zero)
                {
                    ShowWindow(_found, ShowRestore);
                    SetForegroundWindow(_found);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[single] " + error.Message);
            }
        }

        [AOT.MonoPInvokeCallback(typeof(EnumWindowsProc))]
        static bool OnWindow(IntPtr window, IntPtr unused)
        {
            GetWindowThreadProcessId(window, out uint process);
            if (process == _myProcess || !IsWindowVisible(window))
            {
                return true;
            }

            var text = new StringBuilder(256);
            GetWindowText(window, text, text.Capacity);
            if (text.ToString() != _title)
            {
                return true;
            }

            _found = window;
            return false;
        }

        delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateMutexW(IntPtr attributes, bool initialOwner, string name);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);
    }
}
#endif
