using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TrackmanControl
{
    /// <summary>The four physical buttons, named by what Windows calls them.</summary>
    public enum Btn { Left, Right, X1, X2 }

    public enum ActionKind
    {
        Normal, Disabled, LeftClick, RightClick, MiddleClick, DoubleClick, Back, Forward,
        DragLock, Scroll, Keys, ShowDesktop, TaskView, Copy, Paste,
        VolumeUp, VolumeDown, Mute, PlayPause
    }

    public sealed class Binding
    {
        public ActionKind Kind = ActionKind.Normal;
        /// <summary>What a quick press does when Kind is Scroll.</summary>
        public ActionKind Tap = ActionKind.Disabled;
        /// <summary>The shortcut sent when Kind is Keys.</summary>
        public Keys Shortcut = Keys.None;
    }

    /// <summary>
    /// App settings, stored as key=value lines. The engine reads this from the hook
    /// thread, so treat an instance as read-only once it has been handed over.
    /// </summary>
    public sealed class Config
    {
        public const int MinScrollSpeed = 1, MaxScrollSpeed = 20;

        public bool Enabled = true;
        public bool OnlyTrackball = true;
        public int ScrollSpeed = 6;
        public bool InvertScroll;
        public bool HorizontalScroll = true;
        public bool SmoothScroll;
        public readonly Dictionary<Btn, Binding> Buttons = new Dictionary<Btn, Binding>();

        public Config()
        {
            foreach (Btn b in Enum.GetValues(typeof(Btn))) Buttons[b] = new Binding();
            // The Marble has no wheel: hold small-left to scroll, tap it for Back as usual.
            Buttons[Btn.X1].Kind = ActionKind.Scroll;
            Buttons[Btn.X1].Tap = ActionKind.Back;
        }

        /// <summary>Returns a problem to show the user, or null if the settings are usable.</summary>
        public string Validate()
        {
            bool hasLeft = Buttons[Btn.Left].Kind == ActionKind.Normal;
            foreach (KeyValuePair<Btn, Binding> p in Buttons)
            {
                if (p.Value.Kind == ActionKind.LeftClick) hasLeft = true;
                if (p.Value.Kind == ActionKind.Keys && p.Value.Shortcut == Keys.None)
                    return "Choose the keys for the keyboard shortcut first.";
            }
            return hasLeft ? null : "At least one button must be a left click, or you could not click anything.";
        }

        public string Serialize()
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("enabled=" + Enabled);
            s.AppendLine("onlyTrackball=" + OnlyTrackball);
            s.AppendLine("scrollSpeed=" + ScrollSpeed.ToString(CultureInfo.InvariantCulture));
            s.AppendLine("invertScroll=" + InvertScroll);
            s.AppendLine("horizontalScroll=" + HorizontalScroll);
            s.AppendLine("smoothScroll=" + SmoothScroll);
            foreach (KeyValuePair<Btn, Binding> p in Buttons)
            {
                s.AppendLine(p.Key + ".action=" + p.Value.Kind);
                s.AppendLine(p.Key + ".tap=" + p.Value.Tap);
                s.AppendLine(p.Key + ".keys=" + p.Value.Shortcut);
            }
            return s.ToString();
        }

        /// <summary>Unknown or malformed lines are ignored and keep their defaults.</summary>
        public static Config Parse(string text)
        {
            Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in text.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) v[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }

            Config c = new Config();
            ReadBool(v, "enabled", ref c.Enabled);
            ReadBool(v, "onlyTrackball", ref c.OnlyTrackball);
            ReadBool(v, "invertScroll", ref c.InvertScroll);
            ReadBool(v, "horizontalScroll", ref c.HorizontalScroll);
            ReadBool(v, "smoothScroll", ref c.SmoothScroll);
            string raw;
            int n;
            if (v.TryGetValue("scrollSpeed", out raw) &&
                int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                c.ScrollSpeed = Math.Max(MinScrollSpeed, Math.Min(MaxScrollSpeed, n));
            foreach (KeyValuePair<Btn, Binding> p in c.Buttons)
            {
                ReadEnum(v, p.Key + ".action", ref p.Value.Kind);
                ReadEnum(v, p.Key + ".tap", ref p.Value.Tap);
                ReadEnum(v, p.Key + ".keys", ref p.Value.Shortcut);
            }
            return c.Validate() == null ? c : new Config();
        }

        public static Config Load(string path)
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Config();
        }

        public void Save(string path)
        {
            File.WriteAllText(path, Serialize());
        }

        static void ReadBool(Dictionary<string, string> v, string key, ref bool target)
        {
            string raw;
            bool b;
            if (v.TryGetValue(key, out raw) && bool.TryParse(raw, out b)) target = b;
        }

        static void ReadEnum<T>(Dictionary<string, string> v, string key, ref T target) where T : struct
        {
            string raw;
            T e;
            if (v.TryGetValue(key, out raw) && Enum.TryParse(raw, true, out e)) target = e;
        }
    }
}
