using System.Runtime.InteropServices;
using UnityEngine;

namespace SkylineSquabble.App
{
    /// <summary>
    /// Windows' accessibility shortcuts pop up a question that takes the focus from the game: Sticky Keys after
    /// Shift is pressed five times, Filter Keys after Shift is held eight seconds, Toggle Keys after Num Lock is held
    /// five. The cursor then appears and the controls stop. Dash is on Shift, so a player mashing it met the Sticky
    /// Keys question (2026-12-02: "가끔씩 화면에 커서가 보이고 조작이 안되는 버그"). As Microsoft advises for games
    /// ("Disabling Shortcut Keys in Games"), the shortcuts are switched off while the game has the focus, only where
    /// the feature itself is off (someone who uses it keeps it), and put back as they were when the game loses the
    /// focus or quits. Nothing is written to the user's saved settings.
    /// </summary>
    public static class WindowsKeyShortcuts
    {
        /// <summary>The feature itself is on (SKF_STICKYKEYSON, FKF_FILTERKEYSON, TKF_TOGGLEKEYSON).</summary>
        public const uint FeatureOn = 0x1;

        /// <summary>Its shortcut works (the *_HOTKEYACTIVE flags).</summary>
        public const uint ShortcutActive = 0x4;

        /// <summary>Its shortcut asks before switching the feature on (the *_CONFIRMHOTKEY flags).</summary>
        public const uint ShortcutAsks = 0x8;

        /// <summary>The flags with the shortcut switched off, unless the feature is on; every other flag as it was.</summary>
        public static uint WithoutShortcut(uint flags)
        {
            return (flags & FeatureOn) != 0 ? flags : flags & ~(ShortcutActive | ShortcutAsks);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        const uint GetFilterKeys = 0x0032;
        const uint SetFilterKeys = 0x0033;
        const uint GetToggleKeys = 0x0034;
        const uint SetToggleKeys = 0x0035;
        const uint GetStickyKeys = 0x003A;
        const uint SetStickyKeys = 0x003B;

        [StructLayout(LayoutKind.Sequential)]
        struct StickyKeys
        {
            public uint Size;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ToggleKeys
        {
            public uint Size;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FilterKeys
        {
            public uint Size;
            public uint Flags;
            public uint WaitMilliseconds;
            public uint DelayMilliseconds;
            public uint RepeatMilliseconds;
            public uint BounceMilliseconds;
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        static extern bool SystemParametersInfo(uint action, uint size, ref StickyKeys value, uint saveToProfile);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        static extern bool SystemParametersInfo(uint action, uint size, ref ToggleKeys value, uint saveToProfile);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        static extern bool SystemParametersInfo(uint action, uint size, ref FilterKeys value, uint saveToProfile);

        static StickyKeys _sticky;
        static ToggleKeys _toggle;
        static FilterKeys _filter;
        static bool _saved;
        static bool _off;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            try
            {
                _sticky.Size = (uint)Marshal.SizeOf<StickyKeys>();
                _toggle.Size = (uint)Marshal.SizeOf<ToggleKeys>();
                _filter.Size = (uint)Marshal.SizeOf<FilterKeys>();
                _saved = SystemParametersInfo(GetStickyKeys, _sticky.Size, ref _sticky, 0)
                    & SystemParametersInfo(GetToggleKeys, _toggle.Size, ref _toggle, 0)
                    & SystemParametersInfo(GetFilterKeys, _filter.Size, ref _filter, 0);
            }
            catch (System.Exception problem)
            {
                Debug.LogWarning("[keys] could not read the accessibility shortcuts: " + problem.Message);
                _saved = false;
            }

            if (!_saved)
            {
                return;
            }

            Application.focusChanged += OnFocusChanged;
            Application.quitting += PutBack;
            if (Application.isFocused)
            {
                SwitchOff();
            }
        }

        static void OnFocusChanged(bool focused)
        {
            if (focused)
            {
                SwitchOff();
            }
            else
            {
                PutBack();
            }
        }

        static void SwitchOff()
        {
            if (_off)
            {
                return;
            }

            StickyKeys sticky = _sticky;
            sticky.Flags = WithoutShortcut(sticky.Flags);
            ToggleKeys toggle = _toggle;
            toggle.Flags = WithoutShortcut(toggle.Flags);
            FilterKeys filter = _filter;
            filter.Flags = WithoutShortcut(filter.Flags);
            SystemParametersInfo(SetStickyKeys, sticky.Size, ref sticky, 0);
            SystemParametersInfo(SetToggleKeys, toggle.Size, ref toggle, 0);
            SystemParametersInfo(SetFilterKeys, filter.Size, ref filter, 0);
            _off = true;
        }

        static void PutBack()
        {
            if (!_off)
            {
                return;
            }

            SystemParametersInfo(SetStickyKeys, _sticky.Size, ref _sticky, 0);
            SystemParametersInfo(SetToggleKeys, _toggle.Size, ref _toggle, 0);
            SystemParametersInfo(SetFilterKeys, _filter.Size, ref _filter, 0);
            _off = false;
        }
#endif
    }
}
