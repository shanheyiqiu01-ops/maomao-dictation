// 只回放已有报文，不创建窗口、不访问硬件、不发送按键。
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Globalization;

namespace MiTap {
    static class Offline {
        static int checks;
        static readonly IntPtr a = new IntPtr(100), b = new IntPtr(101);
        static void Expect(string name, bool ok) {
            if (!ok) throw new Exception(name);
            checks++;
            Console.WriteLine("PASS " + name);
        }
        static ActionKind Click(Taps taps,uint ms,int hold,Source s=Source.Remote) {
            taps.Begin(ms, a);
            return taps.Receive(s,116,63,1,ms+(uint)hold,a);
        }
        static int Replay(Taps taps,string[] rows, Source src,bool deliversRawDown) {
            int n=0;
            foreach (string row in rows) {
                var parts=row.Split(' ');
                int vk=int.Parse(parts[0]), scan=int.Parse(parts[1]);
                uint t=uint.Parse(parts[3],CultureInfo.InvariantCulture);
                bool down=parts[2]=="down";
                if (down) {
                    taps.Begin(t,a);
                    if (!deliversRawDown) continue;
                }
                if (taps.Receive(src,vk,scan,down?0:1,t,a)==ActionKind.Toggle) n++;
            }
            return n;
        }
        public static void Main(string[] args) {
            Expect("x64 raw keyboard structure",IntPtr.Size==8 && Marshal.SizeOf(typeof(Win.RawKey))==40 &&
                Marshal.OffsetOf(typeof(Win.RawKey),"vk").ToInt32()==30);
            Expect("Win32 INPUT structure",Marshal.SizeOf(typeof(Win.Stroke))==40 &&
                Marshal.OffsetOf(typeof(Win.Stroke),"marker").ToInt32()==24);
            var down=Win.Chord(); var up=Win.Lift(down,3);
            Expect("left Ctrl then Shift then Win",down.Length==3 && down[0].key==162 && down[1].key==160 &&
                down[2].key==91 && down[2].flags==1);
            Expect("release Win Shift Ctrl",up[0].key==91 && up[0].flags==3 && up[1].key==160 && up[2].key==162 && up[2].flags==2);
            Expect("partial cleanup releases only pressed keys",Win.Lift(down,1)[0].key==162 && Win.Lift(down,2)[0].key==160);
            var r=new Taps();
            Expect("orphan ignored",r.Receive(Source.Remote,116,63,1,44,a)==ActionKind.None);
            r.Begin(100,a);
            Expect("down ignored",r.Receive(Source.Remote,116,63,0,100,a)==ActionKind.None);
            Expect("repeat ignored",r.Receive(Source.Remote,116,63,0,150,a)==ActionKind.None);
            Expect("one press",r.Receive(Source.Remote,116,63,1,205,a)==ActionKind.Toggle);
            Expect("no release toggle",r.Receive(Source.Remote,116,63,1,207,a)==ActionKind.None);
            Expect("wake burst",Click(r,208,0)==ActionKind.None && Click(r,208,4)==ActionKind.None);
            Expect("next independent tap",Click(r,850,41)==ActionKind.Toggle);
            Expect("after 90 seconds",Click(r,90900,80)==ActionKind.Toggle);
            Expect("long hold discarded",Click(r,93000,1800)==ActionKind.None);
            Expect("keyboard F5 passthrough",Click(r,95500,60,Source.OtherKeyboard)==ActionKind.OrdinaryF5);
            Expect("unknown blocked",Click(r,95900,80,Source.Unknown)==ActionKind.None);
            r.Begin(97010,a);
            Expect("changed focus",r.Receive(Source.Remote,116,63,1,97081,b)==ActionKind.None);
            r.Begin(98100,a);
            Expect("wrong scan",r.Receive(Source.Remote,116,64,1,98106,a)==ActionKind.None);
            r.Begin(99100,a);
            Expect("different key",r.Receive(Source.Remote,117,63,1,99200,a)==ActionKind.None);
            r.Cancel();
            Expect("unplug cancels pending input",r.Receive(Source.Remote,116,63,1,99201,a)==ActionKind.None);
            r.Begin(100100,a);
            Expect("extended prefix ignored",r.Receive(Source.Remote,116,63,3,100103,a)==ActionKind.None);
            r.Begin(110000,a);
            Expect("out of order release ignored",r.Receive(Source.Remote,116,63,1,109990,a)==ActionKind.None &&
                r.Receive(Source.Remote,116,63,1,110015,a)==ActionKind.Toggle);
            r.Reset();
            Expect("time wrap",Click(r,0xfffffff0,60)==ActionKind.Toggle && Click(r,100,60)==ActionKind.None);
            Expect("empty device ignored",RemoteId.Identify("")==Source.Unknown);
            if (args.Length>0 && args[0]=="--history") {
                string path=Console.ReadLine();
                RemoteId.Selected=RemoteId.Extract(path);
                Source type=RemoteId.Identify(path);
                Expect("specific paired remote",type==Source.Remote);
                var f=path.Split('#');
                string address=f[1].Split('_').Last();
                Expect("paired Bluetooth address matches saved interface",Link.Match(address) && Link.Match(String.Join(":",Enumerable.Range(0,6).Select(i=>address.Substring(i*2,2)))) && !Link.Match("000000000000"));
                string prev=f[2]; f[2]="9&00fd&0&0000";
                Expect("instance id may change",prev!=f[2] && RemoteId.Identify(String.Join("#",f).ToUpperInvariant())==Source.Remote);
                f[1]=f[1].Substring(0,f[1].Length-1)+"a";
                Expect("same model different address",RemoteId.Identify(String.Join("#",f))==Source.OtherKeyboard);
                var rows=Console.In.ReadToEnd().Trim().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                Expect("history input size",rows.Length==10);
                Expect("history five pairs collapse to four with down",Replay(new Taps(),rows,type,true)==4);
                Expect("history five pairs collapse to four without raw down",Replay(new Taps(),rows,type,false)==4);
                Expect("history from normal keyboard cannot toggle",Replay(new Taps(),rows,Source.OtherKeyboard,true)==0);
            }
            Console.WriteLine(checks+" checks passed. Offline only.");
        }
    }
}
