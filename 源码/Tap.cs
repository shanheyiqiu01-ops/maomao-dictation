// 小米点按听写。这个文件只包含设备判断和事件配对，不访问 Windows。
using System;

namespace MiTap {
    enum Source { Unknown, OtherKeyboard, Remote }
    enum ActionKind { None, Toggle, OrdinaryF5 }

    static class RemoteId {
        // 只认小米 BLE 键盘接口。跨电脑不带走任何蓝牙地址。
        const string Keyboard="{884b96c3-56ef-11d1-bc8c-00a0c91405dd}";
        internal static string Selected="";
        public static bool Valid(string s) {
            return s!=null && s.Length==12 && s!="000000000000" && s!="ffffffffffff" &&
                System.Text.RegularExpressions.Regex.IsMatch(s,"^[a-f0-9]{12}$");
        }
        public static string Extract(string name) {
            if(String.IsNullOrWhiteSpace(name))return "";
            var id=name.ToLowerInvariant().Split('#');
            if(id.Length!=4 || id[0]!=@"\\?\hid" || id[2].Length==0 || id[3]!=Keyboard)return "";
            var m=System.Text.RegularExpressions.Regex.Match(id[1],
                @"^\{00001812-0000-1000-8000-00805f9b34fb\}_dev_vid&(?:01|02)?2717_pid&32b8(?:_rev&[a-f0-9]{4})?_([a-f0-9]{12})$");
            return m.Success && Valid(m.Groups[1].Value)?m.Groups[1].Value:"";
        }
        public static Source Identify(string name) {
            if(String.IsNullOrEmpty(name))return Source.Unknown;
            return Valid(Selected) && Extract(name)==Selected?Source.Remote:Source.OtherKeyboard;
        }
    }

    sealed class Taps {
        public const int DebounceMs = 400, MaxClickMs = 1200;
        bool pending, haveLast;
        uint press, last;
        IntPtr focus;
        public void Cancel() { pending = false; focus = IntPtr.Zero; }
        public void Reset() { Cancel(); haveLast = false; }
        // 只有裸 F5 热键能开始一对事件。由带设备身份的释放报文完成配对。
        // 注册热键后，Windows 有时不会投递原始的按下报文。
        public void Begin(uint time, IntPtr target) {
            pending = target != IntPtr.Zero;
            focus = target;
            press = time;
        }
        public ActionKind Receive(Source from, int vk, int scan, int flags, uint time, IntPtr target) {
            if (vk != 0x74 || (flags & 1) == 0 || !pending) return ActionKind.None;
            uint held = unchecked(time - press);
            if (held > 0x7fffffffU) return ActionKind.None; // 更早的松键，不能消耗更新的按下
            bool same = focus == target;
            Cancel();
            if (!same || from == Source.Unknown) return ActionKind.None;
            if (from == Source.OtherKeyboard)
                return held <= 30000 ? ActionKind.OrdinaryF5 : ActionKind.None;
            if (flags != 1 || scan != 0x3F || held > MaxClickMs) return ActionKind.None;
            if (haveLast && unchecked(time - last) < DebounceMs) return ActionKind.None;
            last = time;
            haveLast = true;
            return ActionKind.Toggle;
        }
    }
}
