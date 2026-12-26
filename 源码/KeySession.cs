using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
namespace MiTap {
    // x64 Windows SDK. A real-time event-ID filter only. No ETL or registry writes.
    internal sealed class KeySession : IDisposable {
        static readonly Guid Provider=new Guid("8a1f9517-3a8c-4a9e-a018-4f17a200f277");
        [StructLayout(LayoutKind.Sequential)]struct Filter { public ulong Pointer;public uint Size,Type; }
        [StructLayout(LayoutKind.Sequential)]struct Params {public uint version,properties,control;public Guid source;public IntPtr filters;public uint count;}
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]delegate void Receive(IntPtr record);
        [DllImport("advapi32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]static extern uint StartTraceW(out ulong id,string name,IntPtr props);
        [DllImport("advapi32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]static extern uint ControlTraceW(ulong id,string name,IntPtr props,uint code);
        [DllImport("advapi32.dll",ExactSpelling=true)]static extern uint EnableTraceEx2(ulong id,ref Guid provider,uint op,byte level,ulong match,ulong all,uint timeout,ref Params paramsIn);
        [DllImport("advapi32.dll",ExactSpelling=true)]static extern ulong OpenTraceW(IntPtr info);
        [DllImport("advapi32.dll",ExactSpelling=true)]static extern uint ProcessTrace(ulong[] handles,uint n,IntPtr from,IntPtr to);
        [DllImport("advapi32.dll",ExactSpelling=true)]static extern uint CloseTrace(ulong id);
        const int Size=1024;
        readonly ThreeSwitches keys;
        readonly Receive callback;
        readonly string sessionName="MiTap.ThreeKeys."+Guid.NewGuid().ToString("N");
        IntPtr props,info,name;
        ulong logger,reader=ulong.MaxValue;
        Thread thread;
        volatile bool closing,ended;
        long start;
        int missed;
        internal bool Stopped {get{return ended;}}
        internal KeySession(ThreeSwitches input){keys=input;callback=Event;}
        static IntPtr Alloc(int n){IntPtr p=Marshal.AllocHGlobal(n);Marshal.Copy(new byte[n],0,p,n);return p;}
        void Prepare(){
            Marshal.Copy(new byte[Size],0,props,Size);
            Marshal.WriteInt32(props,0,Size);Marshal.WriteInt32(props,40,1);Marshal.WriteInt32(props,44,0x20000);
            Marshal.WriteInt32(props,48,64);Marshal.WriteInt32(props,52,12);Marshal.WriteInt32(props,56,64);
            Marshal.WriteInt32(props,64,0x10000100);Marshal.WriteInt32(props,68,1);Marshal.WriteInt32(props,116,120);
        }
        internal byte Start(){
            if(IntPtr.Size!=8 || Marshal.SizeOf(typeof(Params))!=48)return ThreeSwitches.StartError;
            props=Alloc(Size);Prepare();
            ulong handle;
            uint rc=StartTraceW(out handle,sessionName,props);
            if(rc!=0)return rc==5?ThreeSwitches.Denied:ThreeSwitches.StartError;
            logger=handle;
            info=Alloc(448);name=Marshal.StringToHGlobalUni(sessionName);
            Marshal.WriteIntPtr(info,8,name);
            // PROCESS_TRACE_MODE_EVENT_RECORD | RAW_TIMESTAMP | REAL_TIME.
            // Wnode.ClientContext=1 above requests QPC. Compare using the same counter,
            // so a wall-clock correction cannot permanently age every new notification.
            Marshal.WriteInt32(info,28,0x10001100);
            Marshal.WriteIntPtr(info,424,Marshal.GetFunctionPointerForDelegate(callback));
            reader=OpenTraceW(info);
            if(reader==ulong.MaxValue || reader==0)return ThreeSwitches.ReadError;
            start=Stopwatch.GetTimestamp();
            var id=Provider;
            var list=Alloc(8);var descriptor=Alloc(16);
            try{
                Marshal.WriteByte(list,0,1);Marshal.WriteInt16(list,2,1);Marshal.WriteInt16(list,4,402);
                Marshal.StructureToPtr(new Filter{Pointer=(ulong)list.ToInt64(),Size=6,Type=0x80000200},descriptor,false);
                var arg=new Params{version=2,count=1,filters=descriptor};
                rc=EnableTraceEx2(logger,ref id,1,5,0x8000000000000000UL,0,2000,ref arg);
                if(rc!=0)return rc==5?ThreeSwitches.Denied:ThreeSwitches.NoInterface;
            }finally{Marshal.FreeHGlobal(list);Marshal.FreeHGlobal(descriptor);}
            thread=new Thread(new ThreadStart(delegate{
                try{ProcessTrace(new[]{reader},1,IntPtr.Zero,IntPtr.Zero);}finally{ended=true;}
            })){IsBackground=true};
            thread.Start();return 0;
        }
        internal static bool IsFresh(long stamp,long now,long started) {
            return started>=0 && now>=started && stamp>=started &&
                   stamp-now<=Stopwatch.Frequency/20 && now-stamp<=Stopwatch.Frequency*2;
        }
        void Event(IntPtr r) {
            if(closing || r==IntPtr.Zero)return;
            try{
                if(Marshal.ReadInt16(r,40)!=402 || (Guid)Marshal.PtrToStructure(IntPtr.Add(r,24),typeof(Guid))!=Provider)return;
                keys.FilterReceived=true;
                int length=(ushort)Marshal.ReadInt16(r,86);
                if(length<13 || length>1040)return;
                var now=Stopwatch.GetTimestamp();
                long when=Marshal.ReadInt64(r,16);
                if(!IsFresh(when,now,start))return;
                keys.FreshEvent=true;
                keys.Accept(Marshal.ReadIntPtr(r,96),length,when);
            }catch{ended=true;}
        }
        public bool Pump(){
            if(closing || ended || logger==0)return false;
            Prepare();
            uint rc=ControlTraceW(logger,null,props,3);
            if(rc!=0)return false;
            int lost=Marshal.ReadInt32(props,88)+Marshal.ReadInt32(props,100);
            if(lost!=missed){missed=lost;keys.Reset();}
            return true;
        }
        public void Dispose(){
            if(closing)return;closing=true;
            if(logger!=0){Prepare();ControlTraceW(logger,null,props,1);logger=0;}
            if(reader!=0 && reader!=ulong.MaxValue)CloseTrace(reader);
            if(thread!=null && thread.IsAlive && !thread.Join(1500))return;
            if(name!=IntPtr.Zero)Marshal.FreeHGlobal(name);
            if(info!=IntPtr.Zero)Marshal.FreeHGlobal(info);
            if(props!=IntPtr.Zero)Marshal.FreeHGlobal(props);
            GC.KeepAlive(callback);
        }
    }
}
