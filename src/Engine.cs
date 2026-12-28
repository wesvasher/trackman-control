using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace TrackmanControl
{
    public enum MouseOut { Left, Right, Middle, X1, X2 }

    public interface IOutput
    {
        void Mouse(MouseOut button, bool down);
        void Wheel(int delta, bool horizontal);
        void Key(int vk, bool down);
    }

    /// <summary>
    /// Turns physical button and ball events into actions. Contains no Windows calls,
    /// so it can be tested without a mouse. Each On* method returns true when the
    /// original event should be hidden from other programs.
    /// </summary>
    public sealed class Engine
    {
        const int WheelNotch = 120, SmoothStep = 15;
        const int TapSlopPixels = 6, TapMaxMs = 500;

        sealed class Held
        {
            public ActionKind Kind;
            public MouseOut? Mouse;
            public int[] Keys;
        }

        readonly object gate = new object();
        readonly IOutput output;
        // What each remapped button is doing right now. Release follows this, not the
        // config, so changing settings mid-press can never leave something stuck down.
        readonly Dictionary<Btn, Held> held = new Dictionary<Btn, Held>();
        Config config;
        bool dragLocked;

        Btn? scrollButton;
        ActionKind scrollTap;
        int originX, originY, travel;
        long scrollStart;
        double accX, accY;

        public Engine(IOutput output, Config config)
        {
            this.output = output;
            this.config = config;
        }

        public void SetConfig(Config c)
        {
            lock (gate)
            {
                config = c;
                if (!c.Enabled) ReleaseAllLocked();
            }
        }

        public void ReleaseAll()
        {
            lock (gate) ReleaseAllLocked();
        }

        public bool OnButton(Btn b, bool down, int x, int y, long ms, bool fromTrackball)
        {
            lock (gate) return down ? Down(b, x, y, ms, fromTrackball) : Up(b, ms);
        }

        public bool OnMove(int x, int y)
        {
            lock (gate)
            {
                if (scrollButton == null) return false;
                // Moves are swallowed while scrolling, so the pointer stays at the origin
                // and every event's offset from it is the new movement.
                int dx = x - originX, dy = y - originY;
                travel += Math.Abs(dx) + Math.Abs(dy);
                if (travel >= TapSlopPixels) Scroll(dx, dy);
                return true;
            }
        }

        bool Down(Btn b, int x, int y, long ms, bool fromTrackball)
        {
            if (!config.Enabled || (config.OnlyTrackball && !fromTrackball)) return false;
            Binding binding = config.Buttons[b];
            if (binding.Kind == ActionKind.Normal) return false;

            if (binding.Kind == ActionKind.Scroll)
            {
                held[b] = new Held { Kind = ActionKind.Scroll };
                if (scrollButton == null)
                {
                    scrollButton = b;
                    scrollTap = binding.Tap;
                    originX = x;
                    originY = y;
                    scrollStart = ms;
                    travel = 0;
                    accX = accY = 0;
                }
                return true;
            }
            held[b] = Press(binding.Kind, binding.Shortcut);
            return true;
        }

        bool Up(Btn b, long ms)
        {
            Held h;
            if (!held.TryGetValue(b, out h))
            {
                if (b == Btn.Left) dragLocked = false; // a real click ends the drag
                return false;
            }
            held.Remove(b);
            if (h.Kind == ActionKind.Scroll)
            {
                if (scrollButton == b)
                {
                    scrollButton = null;
                    if (travel < TapSlopPixels && ms - scrollStart <= TapMaxMs)
                        Release(Press(scrollTap, Keys.None));
                }
            }
            else Release(h);
            return true;
        }

        void Scroll(int dx, int dy)
        {
            double perPixel = WheelNotch * config.ScrollSpeed / 100.0;
            if (config.InvertScroll) perPixel = -perPixel;
            if (config.HorizontalScroll && Math.Abs(dx) > 2 * Math.Abs(dy)) accX += dx * perPixel;
            else accY -= dy * perPixel; // screen Y grows downward, wheel delta grows upward

            int step = config.SmoothScroll ? SmoothStep : WheelNotch;
            int v = (int)(accY / step) * step;
            int h = (int)(accX / step) * step;
            // Emitting on one axis clears the other, so ball wobble does not add up to drift.
            if (v != 0) { accY -= v; accX = 0; output.Wheel(v, false); }
            else if (h != 0) { accX -= h; accY = 0; output.Wheel(h, true); }
        }

        Held Press(ActionKind kind, Keys shortcut)
        {
            Held h = new Held { Kind = kind };
            switch (kind)
            {
                case ActionKind.LeftClick: h.Mouse = MouseOut.Left; break;
                case ActionKind.RightClick: h.Mouse = MouseOut.Right; break;
                case ActionKind.MiddleClick: h.Mouse = MouseOut.Middle; break;
                case ActionKind.Back: h.Mouse = MouseOut.X1; break;
                case ActionKind.Forward: h.Mouse = MouseOut.X2; break;
                case ActionKind.DoubleClick:
                    for (int i = 0; i < 2; i++)
                    {
                        output.Mouse(MouseOut.Left, true);
                        output.Mouse(MouseOut.Left, false);
                    }
                    break;
                case ActionKind.DragLock:
                    dragLocked = !dragLocked;
                    output.Mouse(MouseOut.Left, dragLocked);
                    break;
                default: h.Keys = KeysFor(kind, shortcut); break;
            }
            if (h.Mouse != null) output.Mouse(h.Mouse.Value, true);
            if (h.Keys != null) foreach (int vk in h.Keys) output.Key(vk, true);
            return h;
        }

        void Release(Held h)
        {
            if (h.Mouse != null)
            {
                output.Mouse(h.Mouse.Value, false);
                if (h.Mouse == MouseOut.Left) dragLocked = false;
            }
            if (h.Keys != null)
                for (int i = h.Keys.Length - 1; i >= 0; i--) output.Key(h.Keys[i], false);
        }

        void ReleaseAllLocked()
        {
            foreach (Btn b in new List<Btn>(held.Keys))
            {
                Release(held[b]);
                // Keep an inert entry so the physical release is still swallowed.
                held[b] = new Held { Kind = ActionKind.Disabled };
            }
            scrollButton = null;
            if (dragLocked)
            {
                dragLocked = false;
                output.Mouse(MouseOut.Left, false);
            }
        }

        static int[] KeysFor(ActionKind kind, Keys shortcut)
        {
            const int Ctrl = 0x11, Shift = 0x10, Alt = 0x12, Win = 0x5B;
            switch (kind)
            {
                case ActionKind.ShowDesktop: return new[] { Win, (int)Keys.D };
                case ActionKind.TaskView: return new[] { Win, (int)Keys.Tab };
                case ActionKind.Copy: return new[] { Ctrl, (int)Keys.C };
                case ActionKind.Paste: return new[] { Ctrl, (int)Keys.V };
                case ActionKind.VolumeUp: return new[] { (int)Keys.VolumeUp };
                case ActionKind.VolumeDown: return new[] { (int)Keys.VolumeDown };
                case ActionKind.Mute: return new[] { (int)Keys.VolumeMute };
                case ActionKind.PlayPause: return new[] { (int)Keys.MediaPlayPause };
                case ActionKind.Keys:
                    List<int> list = new List<int>();
                    if ((shortcut & Keys.Control) != 0) list.Add(Ctrl);
                    if ((shortcut & Keys.Shift) != 0) list.Add(Shift);
                    if ((shortcut & Keys.Alt) != 0) list.Add(Alt);
                    int vk = (int)(shortcut & Keys.KeyCode);
                    if (vk != 0) list.Add(vk);
                    return list.ToArray();
                default: return null;
            }
        }
    }
}
