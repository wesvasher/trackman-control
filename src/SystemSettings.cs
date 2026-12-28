using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TrackmanControl
{
    /// <summary>Windows' own pointer settings. These are shared by every mouse on the PC.</summary>
    static class SystemSettings
    {
        const uint SaveAndBroadcast = 3;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "TrackmanControl";

        /// <summary>1 (slow) to 20 (fast); Windows' default is 10.</summary>
        public static int PointerSpeed
        {
            get { return SystemInformation.MouseSpeed; }
            set { Native.SystemParametersInfo(0x0071, 0, new IntPtr(value), SaveAndBroadcast); }
        }

        /// <summary>"Enhance pointer precision", i.e. pointer acceleration.</summary>
        public static bool Acceleration
        {
            get
            {
                int[] v = new int[3];
                Native.SystemParametersInfo(0x0003, 0, v, 0);
                return v[2] != 0;
            }
            set
            {
                int[] v = value ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 };
                Native.SystemParametersInfo(0x0004, 0, v, SaveAndBroadcast);
            }
        }

        public static int DoubleClickMs
        {
            get { return SystemInformation.DoubleClickTime; }
            set
            {
                Native.SetDoubleClickTime((uint)value);
                Native.SystemParametersInfo(0x0020, (uint)value, IntPtr.Zero, SaveAndBroadcast);
            }
        }

        /// <summary>Whether Windows is set to show apps in dark colours.</summary>
        public static bool DarkApps
        {
            get
            {
                object light = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                return light is int && (int)light == 0;
            }
        }

        public static bool StartWithWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue(RunName, false);
                }
            }
        }
    }
}
