using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TrackmanControl
{
    /// <summary>Sends synthetic input from a worker thread, in order, so the hook never blocks.</summary>
    sealed class SendInputOutput : IOutput, IDisposable
    {
        /// <summary>Marks our own events so the hook ignores them.</summary>
        public static readonly UIntPtr Tag = new UIntPtr(0x544D4331);

        readonly BlockingCollection<Native.INPUT> queue = new BlockingCollection<Native.INPUT>();
        readonly Thread worker;

        public SendInputOutput()
        {
            worker = new Thread(Run) { IsBackground = true, Name = "SendInput" };
            worker.Start();
        }

        void Run()
        {
            Native.INPUT[] one = new Native.INPUT[1];
            foreach (Native.INPUT i in queue.GetConsumingEnumerable())
            {
                one[0] = i;
                Native.SendInput(1, one, Marshal.SizeOf(typeof(Native.INPUT)));
            }
        }

        public void Mouse(MouseOut b, bool down)
        {
            switch (b)
            {
                case MouseOut.Left: MouseEvent(down ? 0x0002u : 0x0004u, 0); break;
                case MouseOut.Right: MouseEvent(down ? 0x0008u : 0x0010u, 0); break;
                case MouseOut.Middle: MouseEvent(down ? 0x0020u : 0x0040u, 0); break;
                default: MouseEvent(down ? 0x0080u : 0x0100u, b == MouseOut.X1 ? 1 : 2); break;
            }
        }

        public void Wheel(int delta, bool horizontal)
        {
            MouseEvent(horizontal ? 0x1000u : 0x0800u, delta);
        }

        public void Key(int vk, bool down)
        {
            Native.INPUT i = new Native.INPUT { type = 1 };
            i.u.ki.wVk = (ushort)vk;
            i.u.ki.dwFlags = (IsExtended(vk) ? 1u : 0u) | (down ? 0u : 2u);
            i.u.ki.dwExtraInfo = Tag;
            queue.Add(i);
        }

        void MouseEvent(uint flags, int data)
        {
            Native.INPUT i = new Native.INPUT();
            i.u.mi.dwFlags = flags;
            i.u.mi.mouseData = data;
            i.u.mi.dwExtraInfo = Tag;
            queue.Add(i);
        }

        static bool IsExtended(int vk)
        {
            return (vk >= 0x21 && vk <= 0x28)   // page/home/end/arrows
                || vk == 0x2D || vk == 0x2E     // insert, delete
                || vk == 0x5B || vk == 0x5C     // Windows keys
                || (vk >= 0xA6 && vk <= 0xB7);  // browser and media keys
        }

        /// <summary>Flushes anything queued (such as button releases) before returning.</summary>
        public void Dispose()
        {
            queue.CompleteAdding();
            worker.Join(1000);
        }
    }

    /// <summary>
    /// Owns the mouse hook on its own thread. A low-level hook cannot tell which mouse an
    /// event came from, so raw input runs alongside it to track which device moved last.
    /// </summary>
    sealed class InputHost : NativeWindow, IDisposable
    {
        const string TrackballId = "VID_046D&PID_C408";
        const int WM_STOP = Native.WM_APP + 1;

        readonly Engine engine;
        readonly Native.HookProc proc; // field keeps the delegate alive while hooked
        readonly Thread thread;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly Dictionary<IntPtr, bool> isTrackball = new Dictionary<IntPtr, bool>();
        IntPtr hook;
        bool lastWasTrackball;
        volatile bool connected;
        volatile bool hooked;

        /// <summary>Raised on the hook thread for each physical trackball button change.</summary>
        public event Action<Btn, bool> ButtonActivity;

        public bool Connected { get { return connected; } }
        public bool Hooked { get { return hooked; } }

        public InputHost(Engine engine)
        {
            this.engine = engine;
            proc = OnHook;
            thread = new Thread(Run) { IsBackground = true, Name = "MouseHook", Priority = ThreadPriority.Highest };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne();
        }

        void Run()
        {
            try
            {
                CreateHandle(new CreateParams());
                Native.RAWINPUTDEVICE[] rid =
                {
                    // generic desktop / mouse; INPUTSINK (background) | DEVNOTIFY (plug events)
                    new Native.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = 0x2100, hwndTarget = Handle }
                };
                Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
                RefreshDevices();
                lastWasTrackball = connected;
                hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
                hooked = hook != IntPtr.Zero;
            }
            finally { ready.Set(); }

            Application.Run();

            if (hooked) Native.UnhookWindowsHookEx(hook);
            hooked = false;
            DestroyHandle();
        }

        IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && Filter(wParam.ToInt32(), lParam)) return new IntPtr(1);
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        bool Filter(int msg, IntPtr lParam)
        {
            Native.MSLLHOOKSTRUCT m =
                (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
            if (m.dwExtraInfo == SendInputOutput.Tag) return false;

            switch (msg)
            {
                case Native.WM_MOUSEMOVE: return engine.OnMove(m.x, m.y);
                case Native.WM_LBUTTONDOWN: return Button(Btn.Left, true, m);
                case Native.WM_LBUTTONUP: return Button(Btn.Left, false, m);
                case Native.WM_RBUTTONDOWN: return Button(Btn.Right, true, m);
                case Native.WM_RBUTTONUP: return Button(Btn.Right, false, m);
                case Native.WM_XBUTTONDOWN:
                case Native.WM_XBUTTONUP:
                    Btn b = (m.mouseData >> 16) == 1 ? Btn.X1 : Btn.X2;
                    return Button(b, msg == Native.WM_XBUTTONDOWN, m);
                default: return false;
            }
        }

        bool Button(Btn b, bool down, Native.MSLLHOOKSTRUCT m)
        {
            // Ordinary mice lack the small side buttons, so those always count as the trackball.
            bool ours = lastWasTrackball || b == Btn.X1 || b == Btn.X2;
            Action<Btn, bool> activity = ButtonActivity;
            if (activity != null && (ours || !down)) activity(b, down);
            return engine.OnButton(b, down, m.x, m.y, m.time, ours);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT)
            {
                Native.RAWINPUTHEADER h;
                uint size = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTHEADER));
                uint got = Native.GetRawInputData(m.LParam, 0x10000005, out h, ref size, size);
                // Synthetic input has no device handle.
                if (got != uint.MaxValue && h.hDevice != IntPtr.Zero) lastWasTrackball = IsTrackball(h.hDevice);
            }
            else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE) RefreshDevices();
            else if (m.Msg == WM_STOP) { Application.ExitThread(); return; }
            base.WndProc(ref m);
        }

        void RefreshDevices()
        {
            isTrackball.Clear();
            uint count = 0, size = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICELIST));
            Native.GetRawInputDeviceList(null, ref count, size);
            Native.RAWINPUTDEVICELIST[] list = new Native.RAWINPUTDEVICELIST[count];
            uint got = Native.GetRawInputDeviceList(list, ref count, size);
            bool found = false;
            if (got != uint.MaxValue)
                for (int i = 0; i < got; i++)
                    if (list[i].dwType == 0 && IsTrackball(list[i].hDevice)) found = true;
            connected = found;
        }

        bool IsTrackball(IntPtr device)
        {
            bool result;
            if (isTrackball.TryGetValue(device, out result)) return result;
            StringBuilder name = new StringBuilder(512);
            uint size = (uint)name.Capacity;
            uint got = Native.GetRawInputDeviceInfo(device, 0x20000007, name, ref size);
            result = got != uint.MaxValue &&
                name.ToString().IndexOf(TrackballId, StringComparison.OrdinalIgnoreCase) >= 0;
            isTrackball[device] = result;
            return result;
        }

        public void Dispose()
        {
            Native.PostMessage(Handle, WM_STOP, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
        }
    }
}
