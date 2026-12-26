using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace MiTap {
    internal sealed class Sample{
        internal bool Valid,Active;
        internal float Level=-1;
        internal string Name="";
    }
    // 自检时仅读取会话状态、端点名称和端点的峰值，不调用录音 API。
    internal static partial class DefaultMic {
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Group {void GetCount(out uint count);void Item(uint i,out Endpoint ep);}
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Manager {void Slot3();void Slot4();void GetSessionEnumerator(out Sessions entries);}
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Sessions {void GetCount(out int n);void GetSession(int i,out Control c);}
        [ComImport,Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Control {void GetState(out int state);}
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Control2 {void S3();void S4();void S5();void S6();void S7();void S8();void S9();void S10();void S11();void S12();void S13();void GetProcessId(out uint pid);}
        [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Meter {void GetPeakValue(out float value);}
        static T RCW<T>(IntPtr ptr) where T:class {
            if(ptr==IntPtr.Zero)throw new COMException();
            try{return (T)Marshal.GetObjectForIUnknown(ptr);}finally{Marshal.Release(ptr);}
        }
        static void Release(object o){if(o!=null)Marshal.ReleaseComObject(o);}
        static T Service<T>(Endpoint ep) where T:class {
            Guid id=typeof(T).GUID;IntPtr p;ep.Activate(ref id,23,IntPtr.Zero,out p);return RCW<T>(p);
        }
        static string Friendly(Endpoint ep){
            Properties props=null;Value value=new Value();
            try{ep.OpenPropertyStore(0,out props);PropertyKey key=new PropertyKey{id=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),index=14};
                props.GetValue(ref key,out value);
                if(value.type==31 && value.text!=IntPtr.Zero)return Marshal.PtrToStringUni(value.text);
            } catch{}finally{PropVariantClear(ref value);Release(props);}
            return "";
        }
        static bool IsWeType(Control control) {
            int state;control.GetState(out state);if(state!=1)return false;
            uint pid;((Control2)control).GetProcessId(out pid);
            if(pid==0)return false;
            try{using(var p=Process.GetProcessById((int)pid)){
                string n=p.ProcessName;
                return n.StartsWith("wetype_",StringComparison.OrdinalIgnoreCase) || n.Equals("wetype",StringComparison.OrdinalIgnoreCase);
            }}catch{return false;}
        }
        internal static Sample Observe(){
            var r=new Sample();Enumerator e=null;Group group=null;
            try{
                e=(Enumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                IntPtr ptr;e.EnumAudioEndpoints(1,1,out ptr);group=RCW<Group>(ptr);
                uint n;group.GetCount(out n);
                for(uint i=0;i<n;i++){
                    Endpoint ep=null; Manager manager=null; Sessions sessions=null;
                    try{
                        group.Item(i,out ep);manager=Service<Manager>(ep);manager.GetSessionEnumerator(out sessions);
                        int count;sessions.GetCount(out count); r.Valid=true;
                        for(int j=0;j<count;j++){
                            Control c=null;
                            try{
                                sessions.GetSession(j,out c);if(!IsWeType(c))continue;
                                r.Active=true;r.Name=Friendly(ep);
                                Meter meter=null;
                                try{meter=Service<Meter>(ep);meter.GetPeakValue(out r.Level);}catch{}
                                finally{Release(meter);}
                                return r;
                            }catch{}finally{Release(c);}
                        }
                    }catch{}finally{Release(sessions);Release(manager);Release(ep);}
                }
            }catch{}finally{Release(group);Release(e);}
            return r;
        }
    }

    // 判断只用本次自检中的实际按键、收音状态、标记短语与时间。不会自动再次发键。
    internal sealed class Trial {
        internal const string Quick="小猫喜欢晒太阳";
        static readonly string[] Markers={"银色风筝飞过果园","蓝色雨伞放在窗边","橙色小船经过石桥","白色杯子放在桌上"};
        internal readonly bool Long;
        internal string Marker;
        internal int Sent;
        internal long First=-1,Start=-1,Stop=-1,Last=-1,Key=-1,Idle=-1,Changed=-1,Exposed=-1;
        internal bool EverActive,Signal,Premature,Match,Blocked,Valid,Live,ObservedStop,Stale,Gap,Duplicate,Switched,TooEarly;
        internal string Device="",Problem="";
        internal float Peak=-1;
        internal Trial(bool extended){Long=extended;Marker=extended?Markers[new Random().Next(Markers.Length)]:Quick;}
        public void KeySeen(long now){Key=now;}
        public void Command(long now,bool sent){
            if(!sent){Problem="快捷键未送出，请先松开修饰键并点进白框。";return;}
            if(Sent==0)First=now;
            else if(Sent==1)Stop=now;
            ++Sent;
        }
        internal void Text(string text,long now){
            Changed=now;
            string value=System.Text.RegularExpressions.Regex.Replace(text??"", @"[\p{P}\p{Z}\s]","");
            if(Long && Exposed<0 && value.Contains(Marker))TooEarly=true;
            Duplicate=!Long && value.StartsWith(Marker.Substring(0,1)+Marker,StringComparison.Ordinal);
            Match=First>=0 && (!Long || Exposed>=0) && !Duplicate && !TooEarly && value.Contains(Marker);
        }
        internal void Sampled(Sample s,long now){
            if(!s.Valid)return;
            Valid=true;Live=s.Active;
            if(First<0){Blocked=s.Active;return;}
            if(s.Active) {
                if(!EverActive)Start=now;
                if(Last>=0 && now-Last>1600 && Stop<0)Gap=true;
                EverActive=true;Last=now;Idle=-1;
                if(Stop<0 && Long && now-Start>=76000 && Exposed<0)Exposed=now;
                if(Device!="" && s.Name!="" && Device!=s.Name)Switched=true;
                Device=s.Name;Peak=Math.Max(Peak,s.Level);Signal|=s.Level>=.0025f;
                if(ObservedStop)Stale=true;
            }else {
                if(Idle<0)Idle=now;
                if(EverActive && Stop<0 && now-Idle>=550)Premature=true;
                if(EverActive && Stop>=0 && now>=Stop+550 && now-Idle>=400)ObservedStop=true;
            }
        }
        internal bool DurationOK{get{return Start>=0 && Stop>=0 && Stop-Start>=(Long?90000:3000);}}
        internal bool Passed(long now) {
            return Key>=0 && Sent==2 && EverActive && Signal && !Premature && !Blocked && !Gap && !Stale &&
                ObservedStop && !Live && DurationOK && (!Long || Exposed>=0) && Match && now-Changed>=700 &&
                Device!="" && !Provision.Cable(Device) && !Switched && Problem=="";
        }
        internal string Advice(long now) {
            if(Problem!="")return Problem;
            if(Blocked)return "已在收音，请先结束现有听写，再点重新检查。";
            if(Sent>2)return "收到了两次以上启停指令。请先确认已停止，再重新检查。";
            if(Premature)return "第二次点击前收音就已结束。请核对微信的启动语音输入快捷键。";
            if(Stale)return "停止后又出现录音会话。请检查是否还有其他按键工具。";
            if(Gap)return "收音观察中断，请保持电脑唤醒后重测。";
            if(Switched)return "微信收音设备中途切换。请固定选用同一支麦克风后重测。";
            if(TooEarly)return "标记句在显示前已经出现，本次无法核对。请点击重新检查。";
            if(First<0){
                if(Key>=0 && now-Key>500)return "已收到语音键，未发出快捷键。请点白框，轻点后立刻松手。";
                return "点进白框，切到微信输入法，轻点一次小米原语音键。";
            }
            if(Sent==1 && !EverActive && now-First<3300)return "已发送快捷键，正在确认微信输入法是否开始收音。";
            if(!EverActive && !Valid)return "无法读取 Windows 录音会话。请检查是否有可用录音设备，或点声音设置。";
            if(!EverActive)return "未观察到微信收音。先看微信浮窗，再核对语音快捷键和麦克风权限。";
            if(Provision.Cable(Device))return "微信正在使用虚拟输入，请改选实体麦克风。";
            if(Sent==1){
                if(now-Start>4000 && !Signal)return "微信已启动，但未测到明显电平。检查麦克风静音、连接和输入设备。";
                if(Long && Exposed<0)return "保持说话，满 76 秒会显示新的标记句。";
                if(now-Start<(Long?90000:3000))return "请对着麦克风朗读上方句子，继续说到计时结束。";
                return "现在再轻点一次小米语音键停止，等待文字落入白框。";
            }
            if(!ObservedStop || Live)return now-Stop<3200?"正在确认收音结束。":"已送出停止快捷键，微信仍可能在收音。请看浮窗并手动结束。";
            if(!DurationOK)return Long?"本次收音不足 90 秒，请重新检查。":"收音时间太短，请说满 3 秒后再点停止。";
            if(!Signal || Device=="")return "微信已结束，未能核对录音设备或电平，无法判定全部通过。";
            if(now-Stop<950 || (Changed>=0 && now-Changed<700))return "等待微信完成文字整理…";
            if(Duplicate)return "发现首字重复。请检查其他按键工具或用键盘快捷键作对照。";
            if(!Match)return Changed<First?"白框尚未收到文字。检查光标和微信输入法网络状态。":"白框中未找到完整标记句，请按提示原句重测。";
            return Passed(now)?"检查通过。两次按键、微信收音、停止和标记句落字均已确认。":"条件不齐，请重新检查。";
        }
    }
}
