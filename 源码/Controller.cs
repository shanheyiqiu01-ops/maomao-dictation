using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
namespace MiTap {
    enum Mode { Paused, Busy, Ready, HotkeyConflict, RawFailure, Unknown, Sleeping, Unbound }
    internal sealed class Controller : IDisposable {
        readonly IntPtr window;
        readonly Layout map;
        readonly Taps taps=new Taps();
        readonly Gesture gestures;
        readonly Action<int,string> note;
        readonly Action<int,bool> flash;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Func<bool> ownApp;
        int hidMask, seq, extraMask;
        static readonly int[] extraIds={10,11,3};
        internal bool ExtraBound {get;private set;}
        internal IntPtr CheckTarget {get;set;}
        bool raw,guarded,asleep,closed;
        internal Func<bool> TestVoice;
        internal Action<bool,string> TestReport;
        public Mode Status {get;private set;}
        public bool Paused {get;private set;}
        public int Sent {get;private set;}
        public Controller(IntPtr hwnd,Layout settings,Action<int,string> feedback,Action<int,bool> observed,Func<bool> own) {
            map=settings;window=hwnd;note=feedback;flash=observed;ownApp=own;
            gestures=new Gesture(map,Perform);
        }
        static bool SayAll() {
            var processes=Process.GetProcessesByName("sayall-windows-app");
            foreach(var p in processes)p.Dispose();return processes.Length!=0;
        }
        public void Pause(bool pause) {Paused=pause;Update();}
        public void Cancel() {seq++;taps.Cancel();gestures.Reset();hidMask=0;extraMask=0;}
        internal void SetExtra(bool enabled){
            if(enabled==ExtraBound)return;
            ExtraBound=enabled;
            foreach(int i in extraIds)gestures.ClearKey(i);
            extraMask=0;
        }
        internal void Extra(int mask){
            if(mask<0){SetExtra(false);return;}
            if(!ExtraBound || mask>7 || closed || Status!=Mode.Ready)return;
            int changes=extraMask^mask;extraMask=mask;
            for(int j=0;j<extraIds.Length;j++)if((changes&(1<<j))!=0)Remote(extraIds[j],(mask&(1<<j))!=0,4);
        }
        void Stop(Mode m) {
            Cancel();
            if(guarded)Win.Release(window);
            if(raw)Win.Raw(window,false);
            guarded=raw=false;Status=m;
        }
        public void Update() {
            if(closed || Paused){Stop(Mode.Paused);return;}
            if(!RemoteId.Valid(RemoteId.Selected)){Stop(Mode.Unbound);return;}
            if(asleep){Stop(Mode.Sleeping);return;}
            try{if(SayAll()){Stop(Mode.Busy);return;}} catch{Stop(Mode.Unknown);return;}
            if(!raw)raw=Win.Raw(window,true);
            if(!raw){Stop(Mode.RawFailure);return;}
            // 关闭语音映射时也隔离遥控器的裸 F5，避免意外刷新浏览器。
            if(!guarded)guarded=Win.Guard(window);
            if(!guarded){Stop(Mode.HotkeyConflict);return;}
            Status=Mode.Ready;
        }
        public void Poll(){if(raw)gestures.Poll(clock.ElapsedMilliseconds,Win.GetForegroundWindow());}
        async void Perform(int id,string cmd,Motion motion,IntPtr owner) {
            try {
                if(motion==Motion.Up){Win.Shortcut(cmd,motion);return;}
                if(closed || Status!=Mode.Ready || !map.Items[id].Enabled || cmd=="" || owner==IntPtr.Zero)return;
                if(CheckTarget!=IntPtr.Zero){
                    if(owner!=CheckTarget || motion!=Motion.Tap || !((id==10 && cmd=="Ctrl+C")||(id==11 && cmd=="Ctrl+V")||(id==3 && cmd=="Back")))return;
                }else if(ownApp() && !(id==6 && TestVoice!=null && TestVoice() && owner==window)){note(id,"仅预览 · "+Commands.Label(cmd));return;}
                if(owner!=Win.GetForegroundWindow() || Win.ModifierBusy()){note(id,"窗口已切换或修饰键未松开，已跳过");return;}
                if(SayAll()){note(id,"SayAll 正在运行，已跳过");return;}
                if(owner!=Win.GetForegroundWindow())return;
                bool success;
                if(cmd.StartsWith("app:") || cmd.StartsWith("exe:"))success=Win.Launch(cmd);
                else if(cmd.StartsWith("mouse:"))success=Win.Mouse(cmd);
                else if(cmd.StartsWith("seq:")){
                    int epoch=++seq;success=true;
                    string[] steps=cmd.Substring(4).Split('|');
                    for(int j=0;j<steps.Length;j++){
                        if(j>0)await Task.Delay(100);
                        if(epoch!=seq || closed || !raw || ownApp() || owner!=Win.GetForegroundWindow() || Win.ModifierBusy()){success=false;break;}
                        if(!Win.Shortcut(steps[j],Motion.Tap)){success=false;break;}
                    }
                } else success=Win.Shortcut(cmd,motion);
                if(success)Sent++;
                if(id==6 && TestReport!=null)TestReport(success,"快捷键未完整发出");
                note(id,success?"已发送 · "+Commands.Label(cmd):"动作未完成，未重试");
            } catch(Exception){note(id,"未能执行，请检查应用路径或窗口权限");}
        }
        void Remote(int id,bool down,int source) {
            if(ExtraBound && source!=4 && Layout.Special.Contains(id))return;
            flash(id,down);
            if(id==6)return;
            var active=Win.GetForegroundWindow();
            if(CheckTarget!=IntPtr.Zero ? active!=CheckTarget : ownApp())return;
            gestures.Edge(id,down,source,clock.ElapsedMilliseconds,active);
        }
        void Report(int mask) {
            int diff=hidMask^mask;hidMask=mask;
            for(int i=0;i<13;i++)if((diff&(1<<i))!=0)Remote(i,(mask&(1<<i))!=0,2);
        }
        public void Message(int msg,IntPtr w,IntPtr l) {
            if(closed)return;
            if(msg==0x218) {
                if(w.ToInt64()==4){asleep=true;Update();}
                if(w.ToInt64()==7 || w.ToInt64()==18 || w.ToInt64()==6){asleep=false;Cancel();Update();}
                return;
            }
            if(!raw)return;
            if(msg==Win.DeviceChange && w.ToInt64()==2){Cancel();return;}
            if(guarded && msg==Win.Hotkey && w.ToInt64()==Win.HotkeyId) {
                taps.Begin(Win.GetMessageTime(),Win.GetForegroundWindow());return;
            }
            if(msg!=Win.Input)return;
            Win.RawKey packet;
            if(!Win.ReadKey(l,out packet)){if(packet.type!=1)Win.Hid(l,Report);return;}
            int index=Layout.KeyId(packet.vk,packet.scan,packet.flags);
            if(index<0)return;
            var source=Win.Identify(packet.device);
            uint time=Win.GetMessageTime();
            if(unchecked(Environment.TickCount-(int)time)>1000){Cancel();return;}
            bool down=(packet.flags&1)==0;
            if(index!=6) {
                if(source==Source.Remote)Remote(index,down,1);
                return;
            }
            if(source==Source.Remote)flash(6,down);
            if(!guarded)return;
            var focus=Win.GetForegroundWindow();
            var action=taps.Receive(source,packet.vk,packet.scan,packet.flags,time,focus);
            if(action==ActionKind.OrdinaryF5) {
                if(Win.ModifierBusy() || focus!=Win.GetForegroundWindow())return;
                if(!Win.Release(window)){Stop(Mode.HotkeyConflict);return;}
                guarded=false;
                try{
                    if(focus==Win.GetForegroundWindow() && !Win.ModifierBusy()){
                        if(!Win.ForwardF5())note(-1,"键盘 F5 未发出，可暂停映射");
                        Thread.Sleep(25);
                    }
                } finally {
                    guarded=Win.Guard(window);
                    if(!guarded)Stop(Mode.HotkeyConflict);
                }
            }
            if(action==ActionKind.Toggle && map.Items[6].Enabled)Perform(6,map.Items[6].Actions[0],Motion.Tap,focus);
        }
        public void Dispose(){closed=true;Stop(Mode.Paused);}
    }
}
