using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace MiTap {
    // A disconnect invalidates everything still waiting to be sent. No raw reports
    // or identifiers enter this queue. Excessive latency cancels the whole gesture.
    internal sealed class SwitchBuffer {
        struct Entry {public byte Code;public long Stamp;}
        readonly ConcurrentQueue<Entry> queue=new ConcurrentQueue<Entry>();
        internal void Push(byte code){Push(code,Stopwatch.GetTimestamp());}
        internal void Push(byte code,long stamp) {
            if(code==ThreeSwitches.Waiting){Entry ignored;while(queue.TryDequeue(out ignored)){}}
            if(queue.Count<=32)queue.Enqueue(new Entry{Code=code,Stamp=stamp});
        }
        internal bool Drain(long now,bool bound,Action<byte> deliver){
            if(queue.Count>32)return false;
            Entry e;
            while(queue.TryDequeue(out e)){
                if(e.Code<8){
                    if(!bound)continue;
                    if(now-e.Stamp>Stopwatch.Frequency*650/1000)return false;
                }
                if(e.Code<=ThreeSwitches.Reconfirmed)deliver(e.Code);
            }
            return true;
        }
    }
#if KEY_WORKER
    internal sealed class ExtraKeys {
        [STAThread] public static int Main(string[] args) {
            if(args.Length!=0)return 21;
            try{
                string dir=Path.GetDirectoryName(Provision.Running);
                var owner=WindowsIdentity.GetCurrent().User.Value;
                string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"MiTapRC003-"+owner);
                if(!String.Equals(root,dir,StringComparison.OrdinalIgnoreCase) ||
                   !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 22;
                var identity=File.ReadAllLines(Path.Combine(root,"identity.txt"));
                if(identity.Length!=3 || identity[0]!=owner || !RemoteId.Valid(identity[1]) || identity[1]!=Provision.Bound())return 23;
                using(var me=Process.GetCurrentProcess()){
                    foreach(var proc in Process.GetProcessesByName("小米点按听写")){
                        using(proc){
                            if(proc.SessionId!=me.SessionId || proc.HasExited)continue;
                            string path=proc.MainModule.FileName;
                            if(!String.Equals(path,Provision.PathToApp,StringComparison.OrdinalIgnoreCase) || Provision.Hash(path)!=identity[2])continue;
                            return Child(new[]{"paired",proc.Id.ToString(),Guid.Empty.ToString("N")});
                        }
                    }
                }
            }catch{return 24;}
            return 25;
        }
#else
    internal sealed class ExtraKeys:IDisposable {
#endif
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle h,out uint pid);
        [DllImport("kernel32.dll")]static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle h,out uint pid);
        [DllImport("kernel32.dll")]static extern uint WTSGetActiveConsoleSessionId();
        static string Endpoint(int parent,Guid ticket){return "MiTap3-keys-"+parent+"-"+ticket.ToString("N");}
        public static int Child(string[] args) {
            int id;Guid tag;
            if(args.Length!=3 || !int.TryParse(args[1],out id) || !Guid.TryParseExact(args[2],"N",out tag))return 2;
            try{
                using(var me=Process.GetCurrentProcess())
                using(var parent=Process.GetProcessById(id))
                using(var pipe=new NamedPipeClientStream(".",Endpoint(id,tag),PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Identification)){
                    if(parent.Id==me.Id || parent.SessionId!=me.SessionId)return 3;
#if KEY_WORKER
                    if(tag!=Guid.Empty || !String.Equals(parent.MainModule.FileName,Provision.PathToApp,StringComparison.OrdinalIgnoreCase))return 3;
#else
                    if(tag==Guid.Empty || !String.Equals(parent.MainModule.FileName,Provision.Running,StringComparison.OrdinalIgnoreCase))return 3;
#endif
                    pipe.Connect(4500);
                    uint actual;
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out actual)||actual!=id)return 4;
                    RemoteId.Selected=Provision.Bound();
#if KEY_WORKER
                    if(File.ReadAllLines(Path.Combine(Path.GetDirectoryName(Provision.Running),"identity.txt"))[1]!=RemoteId.Selected)return 3;
#endif
                    if(!ThreeSwitches.Configured){pipe.WriteByte(ThreeSwitches.Unavailable);return 5;}
                    if(!RemoteId.Valid(RemoteId.Selected) || !Win.HasKeyboard()){pipe.WriteByte(ThreeSwitches.BadDevice);return 6;}
                    var pending=new SwitchBuffer();
                    var keys=new ThreeSwitches(RemoteId.Selected,pending.Push);
                    using(var io=new KeySession(keys)){
                        byte error=io.Start();if(error!=0){pipe.WriteByte(error);return 7;}
                        pipe.WriteByte(ThreeSwitches.Waiting);
                        Task identify=null;
                        var clock=Stopwatch.StartNew();long check=0,heartbeat=0,verify=0,deadline=60000,probeStart=0;
                        bool present=true,wasBound=false;
                        int stop=0;
                        Func<bool> running=()=>Volatile.Read(ref stop)==0;
                        try{
                            while(!parent.HasExited && pipe.IsConnected && !io.Stopped && running()) {
                                if(!io.Pump()){pipe.WriteByte(ThreeSwitches.Loss);break;}
                                long now=clock.ElapsedMilliseconds;
                                bool bound=keys.Bound;
                                if(bound)deadline=now+22000;
                                if(wasBound && !bound)check=0;
                                wasBound=bound;
                                if(identify!=null && !identify.IsCompleted && now-probeStart>15000){
                                    pipe.WriteByte(ThreeSwitches.Loss);break;
                                }
                                if(now>deadline){pipe.WriteByte(ThreeSwitches.Timeout);break;}
                                if(now>=verify){
                                    verify=now+1250;
                                    if(WTSGetActiveConsoleSessionId()!=(uint)me.SessionId || Provision.SayAll() || Provision.Bound()!=RemoteId.Selected)break;
                                    bool still=Win.HasKeyboard();
                                    if(still && !present)check=0;
                                    if(!still && present)keys.Reset();
                                    present=still;
                                }
                                if(present && now>=check && (identify==null || identify.IsCompleted) &&
                                    keys.NeedsCheck(Stopwatch.GetTimestamp())){
                                    probeStart=now;check=now+(bound?5000:3000);
                                    identify=Task.Run(()=>keys.Identify(running));
                                }
                                if(!pending.Drain(Stopwatch.GetTimestamp(),present && keys.Bound,pipe.WriteByte)){
                                    pipe.WriteByte(ThreeSwitches.Loss);break;
                                }
                                // A delayed error from an older asynchronous discovery must
                                // not leave the UI disabled after a verified reconnect.
                                if(now>=heartbeat){
                                    heartbeat=now+650;
                                    byte proof=keys.CurrentProof;
                                    pipe.WriteByte(ThreeSwitches.Verified(proof)?proof:ThreeSwitches.Alive);
                                }
                                Thread.Sleep(55);
                            }
                        }finally{Interlocked.Exchange(ref stop,1);}
                    }
                }
            }catch{return 8;}
            return 0;
        }
#if !KEY_WORKER
        NamedPipeServerStream session;
        public bool Active { get{return session!=null;} }
        public bool Bound {get;private set;}
        public byte State {get;private set;}
        public string Hint {get;private set;}
        public int Verifications {get;private set;}
        public int Recoveries {get;private set;}
        public bool Recovering {get;private set;}
        bool automatic;
        readonly Action<int> change;
        readonly System.Windows.Threading.Dispatcher ui;
        readonly Action refresh;
        int epoch;
        long last;
        readonly Stopwatch clock=Stopwatch.StartNew();
        public ExtraKeys(Action<int> apply,Action update){
            ui=System.Windows.Threading.Dispatcher.CurrentDispatcher;change=apply;refresh=update;
            Hint="增强按键未开启";State=255;
        }
        void StateText(string t){Hint=t;refresh();}
        public void Start(bool installed=false){
            if(Active)return;
            if(!ThreeSwitches.Configured){StateText("当前系统未提供完整按键报告，基础功能可用");return;}
            if(!RemoteId.Valid(RemoteId.Selected)||!Win.HasKeyboard()){StateText("请先唤醒并绑定这只遥控器");return;}
            int current=++epoch;
            int parent=Process.GetCurrentProcess().Id;
            Guid tag=installed?Guid.Empty:Guid.NewGuid();
            try{
                var access=new PipeSecurity();
                access.SetAccessRuleProtection(true,false);
                access.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
                var s=new NamedPipeServerStream(Endpoint(parent,tag),PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,256,256,access);
                session=s;automatic=installed;State=254;StateText(installed?"正在启动按键助手":"等待 Windows 授权");
                var wait=s.BeginWaitForConnection(null,null);
                if(installed){
                    KeyAccess.Run();
                    last=clock.ElapsedMilliseconds;
                    Task.Run(()=>Receive(s,wait,0,current));return;
                }
                var start=new ProcessStartInfo(Provision.Running,"--rc003-extra "+parent+" "+tag.ToString("N")){
                   UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(Provision.Running)};
                using(var proc=Process.Start(start)) {
                    int child=proc.Id;
                    last=clock.ElapsedMilliseconds;
                    Task.Run(()=>Receive(s,wait,child,current));
                }
            }catch(System.ComponentModel.Win32Exception ex){Stop(ex.NativeErrorCode==1223?"授权已取消，普通按键仍可用":"未启动增强进程，请核对 Windows 权限");}
            catch(COMException ex){Stop("无法启动按键助手，请到连接页检查授权（"+ex.ErrorCode.ToString("X8")+"）");}
            catch{Stop("增强按键启动失败，基础功能保持可用");}
        }
        void Receive(NamedPipeServerStream s,IAsyncResult waiting,int id,int generation){
            try{
                if(!waiting.AsyncWaitHandle.WaitOne(8000))return;
                s.EndWaitForConnection(waiting);uint source;
                if(!GetNamedPipeClientProcessId(s.SafePipeHandle,out source))return;
                if(id==0?!KeyAccess.IsWorker(source):source!=id)return;
                for(;;){
                    int value=s.ReadByte();if(value<0 || value>ThreeSwitches.Reconfirmed)return;
                    long arrival=clock.ElapsedMilliseconds;
                    ui.BeginInvoke(new Action(()=>{if(epoch==generation && session==s)Handle((byte)value,arrival);}));
                }
            }catch{}finally{
                try{ui.BeginInvoke(new Action(()=>{if(epoch==generation && session==s)Stop(!Bound && State>=ThreeSwitches.Obscured && State<254?Hint:automatic?"连接中断，正在自动重试":"增强连接结束，请重新开启",automatic);}));}catch{}
            }
        }
#if OFFLINE_REVIEW
        internal void Replay(byte value,int delay=0){Handle(value,clock.ElapsedMilliseconds-delay);}
#endif
        void Handle(byte value,long now){
            last=now;
            if(value==ThreeSwitches.Alive)return;
            if(value==ThreeSwitches.Reconfirmed){if(Bound)Verifications++;return;}
            if(value<8){
                if(!Bound)return;
                if(clock.ElapsedMilliseconds-now<650)change(value);
                else{change(-1);refresh();}
                return;
            }
            if(value==State)return;
            if(Bound && !ThreeSwitches.Verified(value))Recovering=true;
            State=value;Bound=ThreeSwitches.Verified(value);
            if(!Bound)change(-1);
            else {
                Verifications++;
                if(Recovering)Recoveries++;
                Recovering=false;
            }
            switch(value){
                case ThreeSwitches.Waiting:StateText("正在核对遥控器，请按方向键唤醒");break;
                case ThreeSwitches.Paired:StateText("已核对遥控器 · 蓝牙地址匹配");break;
                case ThreeSwitches.ByVendor:StateText("已核对遥控器 · 小米服务匹配");break;
                case ThreeSwitches.ByBattery:StateText("已核对遥控器 · 电量请求匹配");break;
                case ThreeSwitches.NoEvents:StateText("诊断未收到蓝牙事件，请唤醒遥控器");break;
                case ThreeSwitches.NoTiming:StateText("诊断事件延迟或格式异常，已跳过");break;
                case ThreeSwitches.NoGatt:StateText("未匹配到遥控器的服务查询，请稍候");break;
                case ThreeSwitches.Ambiguous:StateText("同型号连接不唯一，请暂时断开另一只遥控器");break;
                case ThreeSwitches.NoIdentity:StateText("还未收到小米服务标识，可重新装入遥控器电池");break;
                case ThreeSwitches.Incomplete:StateText("未核对到唯一连接，正在重试");break;
                case ThreeSwitches.Obscured:Stop("Windows 未提供完整按键内容，已关闭增强");break;
                case ThreeSwitches.Denied:StateText("Windows 未授予增强按键权限");break;
                case ThreeSwitches.Unavailable:StateText("当前系统不提供完整按键报告");break;
                case ThreeSwitches.NoBattery:StateText("未读到电量，请唤醒遥控器等待重连");break;
                case ThreeSwitches.Timeout:StateText(automatic?"未确认设备，等待自动重连":"未确认设备，请唤醒后重新开启");break;
                case ThreeSwitches.BadDevice:StateText("当前配对设备与绑定不符或已离线");break;
                case ThreeSwitches.NoInterface:StateText("Windows 不支持按键事件筛选");break;
                case ThreeSwitches.StartError:StateText("无法建立临时会话，请检查权限");break;
                case ThreeSwitches.Loss:StateText(automatic?"连接失去响应，正在自动重试":"连接中断，请重新开启增强");break;
                default:StateText("读取设备失败，请重连后再试");break;
            }
        }
        public void Watch(){if(Active && clock.ElapsedMilliseconds-last>(State==254?10000:5500))Stop(automatic?"连接超时，等待自动重试":"增强连接超时，请重新开启",automatic);}
        public void Stop(string reason,bool retry=false){
            Recovering=retry && (Recovering || Bound);
            ++epoch;
            var s=session;session=null;Bound=false;State=255;
            if(s!=null){try{s.Dispose();}catch{}change(-1);}
            StateText(reason);
        }
        public void Dispose(){Stop("增强按键未开启");}
#endif
    }
}
