using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;

namespace MiTap {
    internal static partial class Win {
        internal const int HotkeyId = 726, F5 = 0x74;
        internal const int Input = 0xff, DeviceChange = 0xfe, Hotkey = 0x312;
        const uint Keyboard = 1, Up = 2, Extended = 1, Tag = 0x4D495450;
        [StructLayout(LayoutKind.Sequential)]
        struct Registration {
            public ushort page, usage;
            public uint flags;
            public IntPtr window;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct RawKey {
            public uint type, size;
            public IntPtr device, param;
            public ushort scan, flags, reserved, vk;
            public uint message, extra;
        }
        // x64 的 INPUT 联合体占 32 字节，首地址与开头相距 8 字节。
        [StructLayout(LayoutKind.Explicit, Size=40)]
        internal struct Stroke {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public ushort key;
            [FieldOffset(10)] public ushort scan;
            [FieldOffset(12)] public uint flags;
            [FieldOffset(16)] public uint time;
            [FieldOffset(24)] public UIntPtr marker;
        }
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool RegisterRawInputDevices(ref Registration device, uint n, uint cb);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr item, uint what, out RawKey packet, ref uint cb, uint header);
        [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="GetRawInputDeviceInfoW", ExactSpelling=true)]
        static extern uint GetDeviceName(IntPtr device, uint what, StringBuilder name, ref uint length);
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern uint GetMessageTime();
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int virtualKey);
        [DllImport("user32.dll", SetLastError=true)]
        static extern uint SendInput(uint n, [In] Stroke[] items, int cb);
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();

        internal static bool ReadKey(IntPtr raw, out RawKey key) {
            uint size = 40;
            uint got = GetRawInputData(raw, 0x10000003, out key, ref size, 24);
            return got == 40 && key.type == Keyboard && key.device != IntPtr.Zero && key.extra != Tag;
        }
        internal static Source Identify(IntPtr device) {
            var path = new StringBuilder(1024);
            uint count = (uint)path.Capacity;
            uint got = GetDeviceName(device, 0x20000007, path, ref count);
            if (got == 0 || got >= path.Capacity) return Source.Unknown;
            return RemoteId.Identify(path.ToString());
        }
        internal static bool Raw(IntPtr window, bool enable) {
            var input = new Registration { page=1, usage=6, flags=enable?0x2100u:1u,
                window=enable?window:IntPtr.Zero };
            if(!RegisterRawInputDevices(ref input, 1, (uint)Marshal.SizeOf(typeof(Registration))))return false;
            input.page=12;input.usage=1;
            RegisterRawInputDevices(ref input, 1, (uint)Marshal.SizeOf(typeof(Registration)));
            return true;
        }
        internal static bool Guard(IntPtr window) {
            return RegisterHotKey(window, HotkeyId, 0x4000, F5); // MOD_NOREPEAT
        }
        internal static bool Release(IntPtr window) { return UnregisterHotKey(window, HotkeyId); }
        internal static bool ModifierBusy() {
            foreach (int vk in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
                if (GetAsyncKeyState(vk) < 0) return true;
            return false;
        }
        static Stroke Key(ushort vk, ushort scan, bool up) {
            return new Stroke { type=Keyboard, key=vk, scan=scan, marker=new UIntPtr(Tag),
                                flags=(up ? Up : 0u) | (IsExtended(vk) ? Extended : 0u) };
        }
        internal static Stroke[] Chord() {
            return new[] {Key(0xA2, 0x1D, false), Key(0xA0, 0x2A, false), Key(0x5B, 0x5B, false)};
        }
        internal static Stroke[] Lift(Stroke[] down, int count) {
            var result = new Stroke[count];
            for (int i=0; i<count; i++) {
                Stroke k = down[count - i - 1];
                result[i] = Key(k.key, k.scan, true);
            }
            return result;
        }
        // 只清理已送出的按键。即使出现部分失败，也绝不再次按下。
        static bool ReleaseKeys(Stroke[] down, int count) {
            if (count <= 0) return false;
            var up = Lift(down, count);
            int sent = (int)SendInput((uint)up.Length, up, 40);
            if (sent == up.Length) return true;
            for (int i = sent; i < up.Length; ++i) SendInput(1, new[]{up[i]}, 40);
            return false;
        }
        internal static bool Toggle() {
            var down = Chord();
            int n = (int)SendInput(3, down, 40);
            bool clean;
            try { if (n == 3) Thread.Sleep(60); }
            finally { clean = ReleaseKeys(down, n); }
            return n == 3 && clean;
        }
        internal static bool ForwardF5() {
            var press = new [] { Key(F5, 0x3f, false), Key(F5, 0x3f, true) };
            uint sent = SendInput(2, press, 40);
            if (sent == 1) ReleaseKeys(press, 1);
            return sent == 2;
        }
    }

    // 仅查询默认多媒体录音端点的名称，不打开音频流、不写设置。
    internal static partial class DefaultMic {
        [ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Enumerator {
            void EnumAudioEndpoints(int flow, int state, out IntPtr collection);
            void GetDefaultAudioEndpoint(int flow, int role, out Endpoint item);
        }
        [ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Endpoint {
            void Activate(ref Guid code, uint flags, IntPtr param, out IntPtr target);
            void OpenPropertyStore(uint mode, out Properties properties);
        }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Properties {
            void GetCount(out uint count);
            void GetAt(uint i, out PropertyKey key);
            void GetValue(ref PropertyKey key, out Value result);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { public Guid id; public uint index; }
        [StructLayout(LayoutKind.Explicit,Size=24)]
        struct Value { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr text; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);
        internal static string Name() {
            Enumerator e = null;
            Endpoint ep = null;
            Properties props = null;
            Value value = new Value();
            try {
                e = (Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                e.GetDefaultAudioEndpoint(1, 1, out ep);
                ep.OpenPropertyStore(0, out props);
                PropertyKey key = new PropertyKey { id=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), index=14 };
                props.GetValue(ref key, out value);
                if (value.type == 31 && value.text != IntPtr.Zero) return Marshal.PtrToStringUni(value.text);
            } catch (COMException) { } catch (InvalidCastException) { }
            finally {
                PropVariantClear(ref value);
                if (props != null) Marshal.ReleaseComObject(props);
                if (ep != null) Marshal.ReleaseComObject(ep);
                if (e != null) Marshal.ReleaseComObject(e);
            }
            return "未取得设备名称";
        }
    }
}
