using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;

namespace MiTap {
    internal static partial class Win {
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code,uint mode);
        [DllImport("user32.dll",EntryPoint="GetRawInputData")] static extern uint ReadData(IntPtr item,uint what,[Out]byte[] data,ref uint cb,uint header);
        [DllImport("user32.dll",EntryPoint="GetRawInputDeviceList")] static extern uint DeviceList([Out]Device[] dev,ref uint count,uint size);
        [StructLayout(LayoutKind.Sequential)] struct Device { public IntPtr Handle; public uint type; }
        [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr marker);
        static bool IsExtended(int v){
            return (v>=33&&v<=40)||v==45||v==46||v==91||v==92||v==93||v==163||v==165||(v>=166&&v<=183);
        }
        public static string[] Devices() {
            var ids=new HashSet<string>();
            uint n=0;
            if(DeviceList(null,ref n,16)!=0 || n>1024)return ids.ToArray();
            n+=8;var all=new Device[n];uint got=DeviceList(all,ref n,16);
            if(got>n || got>all.Length)return ids.ToArray();
            for(int i=0;i<got;i++)if(all[i].type==1) {
                var name=new System.Text.StringBuilder(1024);uint len=1024;
                uint count=GetDeviceName(all[i].Handle,0x20000007,name,ref len);
                if(count==0||count>=1024)continue;
                var addr=RemoteId.Extract(name.ToString());
                if(addr!="")ids.Add(addr);
            }
            return ids.OrderBy(x=>x).ToArray();
        }
        public static bool HasKeyboard(){return Devices().Contains(RemoteId.Selected);}
        public static ulong HidAddress(){
            ulong a;
            return HasKeyboard() && ulong.TryParse(RemoteId.Selected,System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,out a)?a:0;
        }
        public static bool RemoteHid(IntPtr handle) {
            if(handle==IntPtr.Zero)return false;
            var name=new System.Text.StringBuilder(1024);
            uint len=1024, got=GetDeviceName(handle,0x20000007,name,ref len);
            string[] id=name.ToString().Split('#');
            return got>0 && got<1024 && id.Length==4 &&
                RemoteId.Identify(id[0]+"#"+id[1]+"#x#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}")==Source.Remote;
        }
        // 标准消费控制报文与小米键盘式报文分别解码，长度与报文 ID 不符时不映射。
        internal static int Decode(byte[] b,int start,int size) {
            if(size<1 || start<0 || size>b.Length-start)return -1;
            int mask=0;
            if(size==2||size==3){
                int code=b[start+size-2]|(b[start+size-1]<<8);
                if(code==0)return 0;
                int id=code==0xE9?10:code==0xEA?11:code==0x224?3:code==0x223?4:-1;
                return id<0?-1:1<<id;
            }
            int offset=0;
            if(size==9 && b[start]==1 && b[start+1]==0 && b[start+2]==0)offset=3;
            else if(size==7 && b[start]==1)offset=1;
            else if(size!=6)return -1;
            for(int j=offset;j<size;j+=2) {
                int idx=Layout.Usage(b[start+j]|(b[start+j+1]<<8)); if(idx>=0)mask|=1<<idx;
            }
            return mask;
        }
        internal static void Hid(IntPtr item,Action<int> report) {
            uint cb=24;byte[] h=new byte[24];
            if(ReadData(item,0x10000005,h,ref cb,24)!=24 || BitConverter.ToUInt32(h,0)!=2)return;
            if(!RemoteHid(new IntPtr(BitConverter.ToInt64(h,8))))return;
            cb=BitConverter.ToUInt32(h,4);
            if(cb<33 || cb>4096)return;
            byte[] bytes=new byte[cb];
            if(ReadData(item,0x10000003,bytes,ref cb,24)!=bytes.Length)return;
            int size=BitConverter.ToInt32(bytes,24),n=BitConverter.ToInt32(bytes,28);
            if(size<1 || n<1 || n>64 || size>(bytes.Length-32)/n)return;
            for(int i=0;i<n;i++){
                int mask=Decode(bytes,32+size*i,size);
                if(mask>=0)report(mask);
            }
        }
        internal static bool Shortcut(string s, Motion how) {
            if(s=="voice")return Toggle();
            var keys=Commands.KeysOf(s);
            if(keys==null)return false;
            var strokes=keys.Select(v=>Key(v,(ushort)(MapVirtualKey(v,0)&255),false)).ToArray();
            if(how==Motion.Up)return ReleaseKeys(strokes,strokes.Length);
            int n=(int)SendInput((uint)strokes.Length,strokes,40);
            if(how==Motion.Down && n==strokes.Length)return true;
            if(n>1 && keys.All(x=>x==91 || x==162 || x==164 || x==160))Thread.Sleep(60);
            return ReleaseKeys(strokes,n) && n==strokes.Length;
        }
        internal static bool Mouse(string cmd) {
            var tag=new UIntPtr(Tag);
            if(cmd=="mouse:up"||cmd=="mouse:down"){mouse_event(0x800,0,0,cmd=="mouse:up"?120u:unchecked((uint)-120),tag);return true;}
            uint d=cmd=="mouse:left"||cmd=="mouse:double"?2u:cmd=="mouse:right"?8u:cmd=="mouse:middle"?32u:128u;
            uint data=d!=128?0u:cmd=="mouse:back"?1u:2u;
            for(int i=0;i<(cmd=="mouse:double"?2:1);i++){mouse_event(d,0,0,data,tag);mouse_event(d*2,0,0,data,tag);}
            return true;
        }
        internal static bool Launch(string s) {
            string file=null;
            if(s.StartsWith("exe:") && Commands.Valid(s) && File.Exists(s.Substring(4)))file=s.Substring(4);
            else switch(s) {
                case "app:chatgpt":
                    string dir=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                    file=Path.Combine(dir,"ChatGPT.lnk");
                    if(!File.Exists(file))file=Directory.EnumerateFiles(dir,"ChatGPT.lnk",SearchOption.AllDirectories).FirstOrDefault();
                    if(file==null)file="https://chatgpt.com/";
                    break;
                case "app:explorer":file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");break;
                case "app:notepad":case "app:calc":case "app:paint":file=Path.Combine(Environment.SystemDirectory,s=="app:paint"?"mspaint.exe":s.Substring(4)+".exe");break;
                case "app:edge":file="microsoft-edge:";break;
                case "app:settings":file="ms-settings:";break;
            }
            if(String.IsNullOrEmpty(file))return false;
            using(Process p=Process.Start(new ProcessStartInfo(file){ UseShellExecute=true })){}
            return true;
        }
    }
}
