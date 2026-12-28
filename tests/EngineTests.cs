using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace TrackmanControl
{
    static class EngineTests
    {
        sealed class Recorder : IOutput
        {
            public readonly List<string> Log = new List<string>();
            public void Mouse(MouseOut b, bool down) { Log.Add(b + (down ? "+" : "-")); }
            public void Wheel(int d, bool h) { Log.Add((h ? "H" : "V") + d); }
            public void Key(int vk, bool down) { Log.Add((Keys)vk + (down ? "+" : "-")); }
            public string Take() { string s = string.Join(" ", Log); Log.Clear(); return s; }
        }

        static int failures;

        static void Equal(object expected, object actual, string what)
        {
            if (Equals(expected, actual)) return;
            failures++;
            Console.WriteLine("FAIL " + what + "\n  expected: " + expected + "\n  actual:   " + actual);
        }

        static Config With(Btn b, ActionKind k)
        {
            Config c = new Config();
            c.Buttons[Btn.X1].Kind = ActionKind.Normal;
            c.Buttons[b].Kind = k;
            return c;
        }

        static int Main()
        {
            Recorder r = new Recorder();

            Engine e = new Engine(r, With(Btn.X2, ActionKind.MiddleClick));
            Equal(false, e.OnButton(Btn.Left, true, 0, 0, 0, true), "normal button passes through");
            Equal(false, e.OnButton(Btn.Left, false, 0, 0, 0, true), "normal release passes through");
            Equal(true, e.OnButton(Btn.X2, true, 0, 0, 0, true), "remapped press is hidden");
            Equal("Middle+", r.Take(), "remap stays down while held");
            Equal(true, e.OnButton(Btn.X2, false, 0, 0, 0, true), "remapped release is hidden");
            Equal("Middle-", r.Take(), "remap releases");
            Equal(false, e.OnButton(Btn.X2, true, 0, 0, 0, false), "other mouse is left alone");
            Equal("", r.Take(), "other mouse sends nothing");

            // Settings changed or turned off while a button is held.
            e.OnButton(Btn.X2, true, 0, 0, 0, true);
            e.SetConfig(With(Btn.X2, ActionKind.Back));
            e.OnButton(Btn.X2, false, 0, 0, 0, true);
            Equal("Middle+ Middle-", r.Take(), "release matches the original press");
            e.OnButton(Btn.X2, true, 0, 0, 0, true);
            Config off = With(Btn.X2, ActionKind.Back);
            off.Enabled = false;
            e.SetConfig(off);
            Equal("X1+ X1-", r.Take(), "turning off releases held buttons");
            Equal(true, e.OnButton(Btn.X2, false, 0, 0, 0, true), "orphan release is hidden");
            Equal("", r.Take(), "orphan release sends nothing");
            Equal(false, e.OnButton(Btn.X2, true, 0, 0, 0, true), "off means pass through");

            // Scrolling, using the default settings (speed 6 = 7.2 units per pixel).
            e = new Engine(r, new Config());
            Equal(false, e.OnMove(5, 5), "movement passes when not scrolling");
            e.OnButton(Btn.X1, true, 100, 100, 0, true);
            e.OnButton(Btn.X1, false, 100, 100, 100, true);
            Equal("X1+ X1-", r.Take(), "quick tap does the tap action");
            e.OnButton(Btn.X1, true, 100, 100, 0, true);
            e.OnButton(Btn.X1, false, 100, 100, 900, true);
            Equal("", r.Take(), "long still press does nothing");
            e.OnButton(Btn.X1, true, 100, 100, 0, true);
            Equal(true, e.OnMove(100, 80), "pointer is frozen while scrolling");
            Equal("V120", r.Take(), "rolling up scrolls up");
            e.OnMove(100, 150);
            Equal("V-240", r.Take(), "rolling down scrolls down, carrying the remainder");
            e.OnMove(120, 100);
            Equal("H120", r.Take(), "rolling right scrolls right");
            e.OnButton(Btn.X1, false, 100, 100, 100, true);
            Equal("", r.Take(), "no tap after scrolling");
            Equal(false, e.OnMove(5, 5), "pointer moves again");

            Config inv = new Config { InvertScroll = true, SmoothScroll = true, HorizontalScroll = false };
            e = new Engine(r, inv);
            e.OnButton(Btn.X1, true, 0, 0, 0, true);
            e.OnMove(0, -10);
            e.OnMove(50, 0);
            Equal("V-60", r.Take(), "inverted, fine steps, horizontal off");

            // Drag lock.
            e = new Engine(r, With(Btn.X2, ActionKind.DragLock));
            for (int i = 0; i < 2; i++)
            {
                e.OnButton(Btn.X2, true, 0, 0, 0, true);
                e.OnButton(Btn.X2, false, 0, 0, 0, true);
            }
            Equal("Left+ Left-", r.Take(), "drag lock toggles");
            e.OnButton(Btn.X2, true, 0, 0, 0, true);
            e.ReleaseAll();
            Equal("Left+ Left-", r.Take(), "exit drops a locked drag");

            // Shortcuts.
            Config k = With(Btn.X2, ActionKind.Keys);
            Equal(true, k.Validate() != null, "missing shortcut is rejected");
            k.Buttons[Btn.X2].Shortcut = Keys.Control | Keys.Shift | Keys.T;
            e = new Engine(r, k);
            e.OnButton(Btn.X2, true, 0, 0, 0, true);
            e.OnButton(Btn.X2, false, 0, 0, 0, true);
            Equal("ControlKey+ ShiftKey+ T+ T- ShiftKey- ControlKey-", r.Take(), "shortcut order");

            // Settings file.
            Equal(k.Serialize(), Config.Parse(k.Serialize()).Serialize(), "settings round trip");
            Equal(new Config().Serialize(), Config.Parse("junk\nscrollSpeed=abc\nX1.action=Nope").Serialize(), "junk is ignored");
            Equal(Config.MaxScrollSpeed, Config.Parse("scrollSpeed=999").ScrollSpeed, "speed is clamped");
            Equal(true, With(Btn.Left, ActionKind.Disabled).Validate() != null, "losing left click is rejected");
            Equal(ActionKind.Normal, Config.Parse("Left.action=Disabled").Buttons[Btn.Left].Kind, "unsafe file falls back");

            Console.WriteLine(failures == 0 ? "All tests passed." : failures + " test(s) failed.");
            return failures;
        }
    }
}
