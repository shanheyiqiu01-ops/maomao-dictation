using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Runtime.InteropServices;
namespace MiTap {
    internal static class Review {
        static int tests;
        static readonly HashSet<string> issues=new HashSet<string>();
        static void Test(bool value,string what){
            if(!value)throw new Exception(what);
            tests++;Console.WriteLine("PASS "+what);
        }
        static IEnumerable<T> Children<T>(DependencyObject root) where T:DependencyObject {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var item=VisualTreeHelper.GetChild(root,i);
                if(item is T)yield return (T)item;
                foreach(var sub in Children<T>(item))yield return sub;
            }
        }
        static void CheckView(Canvas c,string filename) {
            c.Measure(new Size(c.Width,c.Height));c.Arrange(new Rect(0,0,c.Width,c.Height));c.UpdateLayout();
            int n=0;
            foreach(var t in Children<TextBlock>(c)){
                if(t.ActualWidth<1 || String.IsNullOrEmpty(t.Text))continue;
                ++n;
                var point=t.TranslatePoint(new Point(0,0),c);
                var ft=new FormattedText(t.Text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface(t.FontFamily,t.FontStyle,t.FontWeight,t.FontStretch),t.FontSize,Brushes.Black,1);
                if(point.X < -2 || point.Y < -2 || point.X+t.ActualWidth>c.Width+2 || point.Y+t.ActualHeight>c.Height+3)issues.Add("Bounds "+t.Text);
                if(t.TextWrapping==TextWrapping.NoWrap && (ft.Width>t.ActualWidth+1 || ft.Height>t.ActualHeight+2))issues.Add("Clip "+t.Text+" "+Math.Round(ft.Width)+"/"+Math.Round(t.ActualWidth));
            }
            if(n<3)throw new Exception("Missing text");
            if(filename==null)return;
            var img=new RenderTargetBitmap((int)c.Width*2,(int)c.Height*2,192,192,PixelFormats.Pbgra32);
            img.Render(c);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
            using(var output=File.Create(filename+".png"))enc.Save(output);
            Console.WriteLine("VIEW "+filename+" "+n+" text elements");
        }
        [STAThread] public static int Main(string[] args){
            try{ Run(args);return 0;}catch(Exception e){Console.WriteLine(e);return 1;}
        }
        static void SwitchReports(){
            var signal=new List<byte>();
            var wire=new ThreeSwitches("112233445566",signal.Add);
            Action<byte[]> send=bytes=>{
                var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
                try{wire.Accept(pin.AddrOfPinnedObject(),bytes.Length,System.Diagnostics.Stopwatch.GetTimestamp());}
                finally{pin.Free();}
            };
            var key=new byte[27];key[3]=3;key[4]=19;key[9]=0x22;key[10]=15;key[12]=11;key[14]=4;key[16]=0x1b;key[17]=0x64;key[21]=0x80;
            var ask=new byte[19];ask[3]=4;ask[4]=11;ask[9]=2;ask[10]=7;ask[12]=3;ask[14]=4;ask[16]=10;ask[17]=0x31;
            send(key);
            Test(!wire.Bound && signal.Count==0,"unverified links are ignored");
            int token=wire.BeginCheck(0x31);send(ask);ask[8]=1;send(ask);wire.EndCheck(token,true);ask[8]=0;
            for(int i=0;i<2;i++){token=wire.BeginCheck(0x31);send(ask);wire.EndCheck(token,true);}
            Test(!wire.Bound,"conflicting handles never contribute to binding");
            token=wire.BeginCheck(0x31);send(ask);wire.EndCheck(token,true);
            Test(wire.Bound && signal.SequenceEqual(new byte[]{ThreeSwitches.ByBattery}),"three device-specific battery checks bind one link");
            key[8]=1;send(key);key[8]=0;key[17]=0x65;send(key);key[17]=0x64;
            key[21]=0x3e;send(key);key[21]=0x52;send(key);key[21]=0x51;send(key);
            Test(signal.Count==1,"foreign handle, attribute, voice and direction events cannot emit shortcuts");
            var actions=new List<string>();var engine=new Gesture(new Layout(),(i,cmd,how,win)=>actions.Add(cmd));
            int prior=0;long t=0;
            foreach(int usage in new[]{0x80,0x81,0xf1}){
                key[21]=(byte)usage;send(key);send(key);key[21]=0;send(key);send(key);
            }
            Test(signal.SequenceEqual(new byte[]{ThreeSwitches.ByBattery,1,0,2,0,4,0}),"one press and release per switch, no repeated reports");
            foreach(var m in signal.Skip(1)){
                for(int i=0;i<3;i++)if(((m^prior)&(1<<i))!=0)engine.Edge(new[]{10,11,3}[i],(m&(1<<i))!=0,4,t,new IntPtr(1));
                prior=m;t+=70;
            }
            Test(actions.SequenceEqual(new[]{"Ctrl+C","Ctrl+V","Back"}),"plus copy, minus paste and backspace once");
            actions.Clear();engine.Edge(9,true,1,600,new IntPtr(1));engine.Edge(9,false,1,1300,new IntPtr(1));
            Test(actions.Count==0,"holding native down cannot duplicate the OS action");
            var disconnect=new byte[]{0,0,0,2,6,0,0,0,5,4,0,0,2,19};
            send(disconnect);key[21]=0x81;send(key);
            Test(!wire.Bound && signal.Last()==ThreeSwitches.Waiting,"disconnect clears binding before handle reuse");
            var connect=new byte[29];connect[3]=2;connect[4]=21;connect[8]=0x3e;connect[9]=19;connect[10]=1;connect[13]=2;
            send(connect);Test(!wire.Bound,"different Bluetooth address ignored");
            Array.Copy(new byte[]{0x66,0x55,0x44,0x33,0x22,0x11},0,connect,16,6);send(connect);
            Test(wire.Bound && signal.Last()==9,"matching paired address can reconnect");
            byte[] obscured=key.Take(19).ToArray();obscured[4]=11;send(obscured);
            Test(signal.Last()==ThreeSwitches.Obscured,"incomplete switch data reported separately");
            wire.Reset();token=wire.BeginCheck(0x31);send(ask);wire.Reset();wire.EndCheck(token,true);
            Test(!wire.Bound,"an obsolete power request cannot reattach");
            var service=new byte[38];service[3]=3;service[4]=30;service[9]=34;service[10]=26;service[12]=22;service[14]=4;
            service[16]=17;service[17]=20;service[19]=5;service[20]=13;service[21]=5;
            var marker=new byte[]{0x78,0x9b,0x25,0x8c,0x92,0x41,0x36,0x0f,0xa2,0xc2,0x42,0x2c,0x01,0,0x7a,0x8a};
            Array.Copy(marker,0,service,22,16);
            token=wire.OpenDiscovery();send(service);wire.FinishDiscovery(token,false);
            Test(!wire.Bound,"service discovery cannot replace paired-device validation");
            token=wire.OpenDiscovery();service[22]=1;send(service);service[22]=0x78;wire.FinishDiscovery(token,true);
            Test(!wire.Bound,"near-match vendor service rejected");
            token=wire.OpenDiscovery();send(service);service[8]=1;send(service);wire.FinishDiscovery(token,true);service[8]=0;
            Test(!wire.Bound,"two vendor replies from different devices are never guessed");
            token=wire.OpenDiscovery();send(service);wire.FinishDiscovery(token,true);
            Test(wire.Bound && signal.Last()==ThreeSwitches.ByVendor,"matching vendor discovery under a unique paired address");
            send(key);Test(signal.Last()==2,"minus delivered after vendor service proof");
            send(disconnect);
            var shortConnect=new byte[]{0,0,0,2,12,0,0,0,0x3e,0x0e,0,0,2,0,0x66,0x55,0x44,0x33,0x22,0x11};
            send(shortConnect);Test(wire.Bound && signal.Last()==9,"compact reconnect event matches only selected address");
            send(disconnect);ask[17]=0x32;
            for(int i=0;i<3;i++){token=wire.BeginCheck(0x31);send(ask);wire.EndCheck(token,true);}
            Test(wire.Bound && signal.Last()==ThreeSwitches.ByBattery,"battery declaration followed by value handle");
            var hz=System.Diagnostics.Stopwatch.Frequency;
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            Test(!wire.NeedsCheck(now) && wire.NeedsCheck(now+91*hz),"a live process cannot prolong an idle connection proof");
            signal.Clear();key[8]=1;key[21]=0x80;send(key);
            Test(wire.Bound && signal.Count==0 && wire.NeedsCheck(now),"missed disconnect: unexpected handle requests verification only");
            token=wire.OpenDiscovery(true);service[8]=1;send(service);
            send(key);wire.FinishDiscovery(token,true);
            Test(wire.Bound && signal.SequenceEqual(new byte[]{ThreeSwitches.Waiting,ThreeSwitches.ByVendor}),"new link proven without a disconnect event, no replay");
            signal.Clear();key[8]=0;send(key);key[8]=1;
            foreach(int code in new[]{0x80,0x81,0xf1}){
                key[21]=(byte)code;send(key);send(key);key[21]=0;send(key);
            }
            Test(signal.SequenceEqual(new byte[]{1,0,2,0,4,0}),"after recovery only the new link delivers plus, minus and back once");
            signal.Clear();key[21]=0x80;send(key);
            token=wire.OpenDiscovery(true);send(service);wire.FinishDiscovery(token,true);
            send(key);key[21]=0;send(key);
            Test(signal.SequenceEqual(new byte[]{1,ThreeSwitches.Reconfirmed,0}),"revalidation on a healthy link preserves press and release");
            token=wire.OpenDiscovery(true);wire.FinishDiscovery(token,false);
            Test(wire.Bound && wire.NeedsCheck(now),"one failed renewal does not interrupt the current link");
            token=wire.OpenDiscovery(true);wire.FinishDiscovery(token,false);
            Test(!wire.Bound && signal.Last()==ThreeSwitches.Waiting,"two failed renewals invalidate a stale link");
            send(connect);signal.Clear();token=wire.OpenDiscovery(true);send(service);send(disconnect);
            wire.FinishDiscovery(token,true);
            Test(!wire.Bound && signal.SequenceEqual(new byte[]{ThreeSwitches.Waiting}),"late service reply cannot reattach after a disconnect");
            send(connect);token=wire.OpenDiscovery(true);send(service);service[8]=0;send(service);
            wire.FinishDiscovery(token,true);
            Test(!wire.Bound && signal.Last()==ThreeSwitches.Ambiguous,"ambiguous refresh fails closed");
            send(connect);signal.Clear();key[8]=0;key[21]=0x80;send(key);send(shortConnect);send(key);key[21]=0;send(key);
            Test(signal.SequenceEqual(new byte[]{1,ThreeSwitches.Waiting,ThreeSwitches.Paired,1,0}),"reuse of the same handle cancels the old gesture");
            key[21]=0x81;send(key);
            Test(wire.NeedsCheck(System.Diagnostics.Stopwatch.GetTimestamp()+hz*16) && !wire.Bound &&
                signal.Last()==ThreeSwitches.Waiting,"missing release is cancelled, never converted to paste");
            var queue=new SwitchBuffer();signal.Clear();
            queue.Push(1,now);queue.Push(0,now);queue.Push(ThreeSwitches.Waiting,now);queue.Push(ThreeSwitches.ByVendor,now);
            Test(queue.Drain(now,true,signal.Add) && signal.SequenceEqual(new byte[]{ThreeSwitches.Waiting,ThreeSwitches.ByVendor}),
                "rebind flushes pending actions before the new proof");
            signal.Clear();queue.Push(2,now);
            Test(!queue.Drain(now+hz,true,signal.Add) && signal.Count==0,"late queue cannot paste into the next window");
            long start=10*hz,stamp=start+hz,arrival=stamp+hz/80;
            Test(KeySession.IsFresh(stamp,arrival,start) && !KeySession.IsFresh(start-1,arrival,start) &&
                !KeySession.IsFresh(stamp,stamp+hz*3,start) && !KeySession.IsFresh(stamp+hz,arrival,start),
                "QPC accepts new events and rejects stale, future and pre-session records");
            long oldDelay=125000+28662000;
            Test(oldDelay>20000000 && KeySession.IsFresh(stamp,arrival,start),
                "the old wall time test rejects a 2866 ms correction, the monotonic check keeps the 12.5 ms event");
            bool reliable=true;signal.Clear();
            for(int cycle=0;cycle<1000;cycle++){
                if(!wire.Bound)send(connect);
                byte id=(byte)((cycle+1)%2);
                service[8]=id;key[8]=id;key[21]=0x81;signal.Clear();send(key);
                reliable&=signal.Count==0 && wire.NeedsCheck(System.Diagnostics.Stopwatch.GetTimestamp());
                token=wire.OpenDiscovery(true);send(service);wire.FinishDiscovery(token,true);
                send(key);send(key);key[21]=0;send(key);
                reliable&=signal.SequenceEqual(new byte[]{ThreeSwitches.Waiting,ThreeSwitches.ByVendor,2,0});
            }
            Test(reliable,"1000 silent handle changes recover without replay or duplicate gestures");
            Test(wire.CurrentProof==ThreeSwitches.ByVendor,"the heartbeat can resync a delayed host without replaying keys");
            signal.Clear();key[21]=0x81;send(key);key[21]=0;
            var pinned=GCHandle.Alloc(key,GCHandleType.Pinned);
            try{wire.Accept(pinned.AddrOfPinnedObject(),key.Length,System.Diagnostics.Stopwatch.GetTimestamp()-hz);}
            finally{pinned.Free();}
            Test(!wire.Bound && wire.CurrentProof==ThreeSwitches.Waiting && signal.SequenceEqual(new byte[]{2,ThreeSwitches.Waiting}),
                "late release cancels a pending paste without generating a tap");
            var reports=new List<int>();int updates=0;
            using(var host=new ExtraKeys(reports.Add,()=>updates++)){
                host.Replay(ThreeSwitches.ByVendor);host.Replay(1);
                for(int n=0;n<50;n++)host.Replay(ThreeSwitches.ByVendor);
                host.Replay(0);
                Test(host.Bound && host.Verifications==1 && reports.SequenceEqual(new[]{1,0}) && updates==1,
                    "ordinary heartbeats do not count as proofs or duplicate a press");
                host.Replay(ThreeSwitches.Waiting);host.Replay(2);host.Replay(0);host.Replay(ThreeSwitches.Alive);
                Test(!host.Bound && reports.SequenceEqual(new[]{1,0,-1}),"while disconnected the UI cancels and ignores actions");
                host.Replay(ThreeSwitches.ByVendor);host.Replay(ThreeSwitches.Reconfirmed);
                Test(host.Bound && host.Verifications==3 && host.Recoveries==1 && !host.Recovering,"only real proof restores the UI");
                reports.Clear();host.Replay(2);host.Replay(0,700);host.Replay(1);host.Replay(0);
                Test(reports.SequenceEqual(new[]{2,-1,1,0}),"a delayed UI release cancels, the following tap still works");
                host.Stop("off");Test(!host.Active && !host.Bound && !host.Recovering,"manual off clears the recovery request");
            }
        }
        static void Run(string[] args){
            SwitchReports();
            var config=new Layout();config.Validate();
            Test(config.Items.Length==13 && config.Items[6].Actions[0]=="voice","13 keys and original voice shortcut");
            Test(config.Items[0].Actions[0]=="app:chatgpt" && config.Items[10].Actions[0]=="Ctrl+C" && config.Items[11].Actions[0]=="Ctrl+V","local actions");
            Test(Commands.KeysOf("Ctrl+Shift+Win").SequenceEqual(new ushort[]{162,160,91}),"left modifiers order");
            Test(Commands.Names.Keys.Where(x=>x!=""&&!x.Contains(":")).All(x=>Commands.KeysOf(x)!=null),"all preset keys work");
            Test(Commands.Valid("seq:Ctrl+A|Ctrl+C")&&!Commands.Valid("seq:Ctrl+A|exe:C:\\app.exe")&&!Commands.Valid("seq:voice|voice"),"bounded key sequences");
            Test(!Commands.Valid("exe:http://x.exe") && !Commands.Valid("exe:\\\\share\\tool.exe") && !Commands.Valid("exe:C:\\a.exe -test"),"invalid program locations");
            Test(Win.Decode(new byte[]{1,0,0,0x50,0,0x52,0,0,0},0,9)==6,"keyboard reports with two slots");
            Test(Win.Decode(new byte[]{1,0x80,0,0,0,0,0},0,7)==1024,"volume report");
            Test(Win.Decode(new byte[]{0xe9,0},0,2)==1024 && Win.Decode(new byte[]{3,0xea,0},0,3)==2048,"consumer control reports");
            Test(Win.Decode(new byte[]{1,0,0,0,0},0,5)<0 && Win.Decode(new byte[]{1},-1,3)<0,"invalid reports");
            Test(Layout.KeyId(0xff,0x6a,2)==3 && Layout.KeyId(116,63,0)==6 && Layout.KeyId(65,30,0)<0,"special key and voice discrimination");
            Test(Layout.KeyId(0x5f,0,0)==0 && Layout.KeyId(0x5d,0,0)==5 && Layout.KeyId(0xc0,0,0)==12,"power menu TV");
            var log=new List<string>();IntPtr a=new IntPtr(1),b=new IntPtr(2);
            var g=new Gesture(config,(i,act,m,w)=>log.Add(act+"/"+m));
            g.Edge(1,true,1,0,a);g.Edge(1,false,1,100,a);
            Test(log.Count==0,"matching native action not duplicated");
            g.Edge(10,true,2,200,a);g.Edge(10,true,2,225,a);g.Edge(10,false,2,276,a);
            Test(log.SequenceEqual(new[]{"Ctrl+C/Tap"}),"one mapped action per press");
            log.Clear();g.Edge(10,true,2,300,a);g.Poll(860,a);g.Poll(950,a);g.Edge(10,false,2,974,a);
            Test(log.SequenceEqual(new[]{"Up/Tap"}),"long press once and no trailing single");
            var row=config.Items[5];row.Actions[1]="Ctrl+S";log.Clear();
            g.Edge(5,true,1,1000,a);g.Edge(5,false,1,1090,a);g.Poll(1300,a);Test(log.Count==0,"single waits only if double configured");
            g.Edge(5,true,1,1310,a);g.Edge(5,false,1,1350,a);g.Poll(1800,a);Test(log.SequenceEqual(new[]{"Ctrl+S/Tap"}),"double replaces single");
            log.Clear();g.Edge(5,true,1,2000,a);g.Edge(5,false,1,2080,a);g.Poll(2380,a);
            Test(log.SequenceEqual(new[]{"Ctrl+Alt+M/Tap"}),"deferred single");
            log.Clear();g.Edge(5,true,1,3000,a);g.Edge(5,false,1,3100,a);g.Poll(3160,b);g.Poll(3600,a);
            Test(log.Count==0,"focus switch clears pending actions");
            g.Edge(3,true,2,4000,a);g.Poll(4351,a);g.Poll(4462,a);g.Edge(3,false,2,4469,a);g.Poll(5100,a);
            Test(log.SequenceEqual(new[]{"Back/Tap","Back/Tap"}),"repeat until release");
            log.Clear();var up=config.Items[1];up.Hold=3;up.Actions[0]="Right";
            g.Edge(1,true,1,5200,a);g.Reset();
            Test(log.SequenceEqual(new[]{"Right/Down","Right/Up"}),"held key lifted on disconnect");
            log.Clear();g.Edge(11,true,1,5600,a);g.Edge(11,true,2,5604,a);g.Edge(11,false,1,5680,a);g.Edge(11,false,2,5690,a);
            Test(log.SequenceEqual(new[]{"Ctrl+V/Tap"}),"mirrored key reports collapse");
            log.Clear();config.Items[11].Enabled=false;g.Edge(11,true,1,6000,a);g.Edge(11,false,1,6080,a);g.Edge(6,true,1,6100,a);g.Poll(7100,a);
            Test(log.Count==0,"disabled key and voice outside gesture engine");
            string tmp=Path.Combine(Directory.GetCurrentDirectory(),"check-"+Guid.NewGuid().ToString("N")+".json");
            try {
                config.Save(tmp);config.DoubleMs=240;config.Save(tmp);
                var again=Layout.Read(tmp);
                Test(again.DoubleMs==240 && again.Items[5].Actions[1]=="Ctrl+S" && !again.Items[11].Enabled && Layout.Read(tmp+".bak").DoubleMs==300,"save read and backup");
            } finally {if(File.Exists(tmp))File.Delete(tmp);if(File.Exists(tmp+".bak"))File.Delete(tmp+".bak");}
            const string one="00aabbcc0101",two="00aabbcc0202";
            const string fmt=@"\\?\hid#{00001812-0000-1000-8000-00805f9b34fb}_dev_vid&012717_pid&32b8_rev&00b7_";
            const string tail=@"#7&unit&11#{884b96c3-56ef-11d1-bc8c-00a0c91405dd}";
            Test(RemoteId.Extract(fmt+one+tail)==one && RemoteId.Extract(fmt+two+tail)==two,"fresh hardware addresses with different revision");
            Test(RemoteId.Extract(fmt.Replace("32b8","32aa")+one+tail)=="" && !RemoteId.Valid("000000000000"),"foreign keyboards and invalid IDs rejected");
            Test(Provision.Pick(new string[0],"","")=="","no device means waiting");
            Test(Provision.Pick(new[]{one},"","")==one,"single remote auto-select");
            Test(Provision.Pick(new[]{one,two},"","")=="","multiple remotes require selection");
            Test(Provision.Pick(new[]{two},"",one)==one && Provision.Pick(new[]{two},two,one)==two,"no silent replacement of existing device");
            RemoteId.Selected=two;
            Test(RemoteId.Identify(fmt+one+tail)==Source.OtherKeyboard && RemoteId.Identify(fmt+two+tail)==Source.Remote && Link.Match(two),"only selected paired remote triggers voice");
            RemoteId.Selected="";
            Test(RemoteId.Identify(fmt+one+tail)!=Source.Remote,"no fallback before binding");
            Test(Provision.Cable("CABLE Output (VB-Audio Virtual Cable)")&&!Provision.Cable("Wireless Mic Rx"),"virtual input warning");
#if OFFLINE_REVIEW
            var dir=Provision.Local;
            if(Path.GetDirectoryName(dir)!=Directory.GetCurrentDirectory() || Directory.Exists(dir))throw new Exception("unsafe fixture");
            Directory.CreateDirectory(Path.GetDirectoryName(Provision.IconLink));
            Test(!Provision.Installed() && !Provision.Registered && Provision.Bound()=="","new profile is clean");
            Provision.Register(false);Provision.Bind(one);
            Test(Provision.Registered && !Provision.Installed() && Provision.Bound()==one && !File.Exists(Provision.IconLink),"portable registration");
            Provision.Undo();
            Test(!Provision.Registered && Provision.Bound()=="" && RemoteId.Selected=="","undo portable");
            Provision.Register(true);Provision.Bind(two);
            Test(Provision.Registered && Provision.Installed() && File.Exists(Provision.IconLink) && Provision.Bound()==two,"copy and shortcut in isolated profile");
            Test(Path.GetFileName(Provision.IconLink)=="猫猫听写.lnk","new desktop name");
            File.Move(Provision.IconLink,Provision.LegacyLink);
            Provision.RefreshShortcut();
            Test(File.Exists(Provision.IconLink) && !File.Exists(Provision.LegacyLink),"upgrade migrates a matching old shortcut without duplicating it");
            File.Delete(Provision.IconLink);
            Provision.RefreshShortcut();
            Test(!File.Exists(Provision.IconLink),"upgrade respects a deliberately missing shortcut");
            object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic alien=((dynamic)shell).CreateShortcut(Provision.IconLink);
            alien.TargetPath=Path.Combine(dir,"another.exe");alien.Save();
            Marshal.FinalReleaseComObject((object)alien);Marshal.FinalReleaseComObject(shell);
            string originalLink=Provision.Hash(Provision.IconLink);
            Provision.RefreshShortcut();
            Test(Provision.Hash(Provision.IconLink)==originalLink,"upgrade preserves unrelated same-name shortcuts");
            File.Delete(Provision.IconLink);
            Provision.Register(true);
            Test(Provision.Installed() && Provision.Bound()==two && File.Exists(Provision.IconLink),"repeat registration with same shortcut target");
            File.WriteAllText(Provision.PathToApp,"owned old copy");
            var original=Provision.Hash(Provision.PathToApp);
            Provision.Write("registered-3.sha256",original);
            Provision.Write("extra-enabled.txt","off");
            Test(Provision.Upgrade(original,()=>1223)==1223 && Provision.Installed() &&
                Provision.Hash(Provision.PathToApp)==original && Provision.Bound()==two,"cancelled UAC restores installed app and receipt in isolated profile");
            Test(Provision.Upgrade(original,()=>14)==14 && Provision.Installed() &&
                Provision.Hash(Provision.PathToApp)==original,"busy helper rolls back the main program");
            Test(Provision.Upgrade(original,()=>0)==0 && Provision.Installed() && Provision.Hash(Provision.PathToApp)==Provision.Hash(Provision.Running)
                && Provision.Bound()==two && File.Exists(Provision.IconLink) && Provision.Read("extra-enabled.txt")=="off",
                "successful in-place upgrade preserves binding, shortcut and manual off");
            File.Delete(Path.Combine(Provision.Data,"extra-enabled.txt"));
            Test(Directory.GetFiles(Path.GetDirectoryName(Provision.PathToApp)).Length==1,"in-place update leaves no duplicate build");
            Provision.Undo();
            Test(!Provision.Registered && !File.Exists(Provision.IconLink) && !File.Exists(Provision.PathToApp) && Provision.Bound()=="","undo owned desktop and installed copy");
            File.WriteAllText(Provision.PathToApp,"foreign");
            bool refused=false;
            try{Provision.Register(true);}catch(IOException){refused=true;}
            Test(refused && File.ReadAllText(Provision.PathToApp)=="foreign" && !Provision.Registered,"unrelated existing files protected");
            File.Delete(Provision.PathToApp);
            foreach(string k in new[]{"registered-3.sha256","remote-3.txt","prepared-3.txt"})File.Delete(Path.Combine(Provision.Data,k));
            foreach(string folder in new[]{Provision.Data,Path.GetDirectoryName(Provision.IconLink),Path.GetDirectoryName(Provision.PathToApp),Path.Combine(dir,"Programs"),dir})Directory.Delete(folder,false);
#endif
            var zero=new Sample{Valid=true};var real=new Sample{Valid=true,Active=true,Level=.025f,Name="Wireless Mic Rx"};
            var q=new Trial(false);q.Sampled(zero,0);q.KeySeen(60);q.Command(80,true);q.Sampled(real,200);q.Sampled(real,1350);q.Sampled(real,2300);
            q.KeySeen(3300);q.Command(3350,true);q.Sampled(zero,3400);q.Sampled(zero,4100);
            Test(!q.Passed(5000),"time only cannot pass without text");
            q.Text("小猫，喜欢晒太阳。",4300);Test(q.Passed(5400),"quick trial requires signal stop and text");
            q.Text("小小猫喜欢晒太阳。",4500);Test(!q.Passed(5400) && q.Advice(5500).Contains("首字重复"),"duplicate first character is diagnosed");
            q.Text(Trial.Quick,4501);
            q.Command(5500,true);Test(!q.Passed(5700),"third command invalidates result");
            var p=new Trial(false);p.KeySeen(5);p.Command(25,true);p.Sampled(real,110);p.Sampled(zero,380);p.Sampled(zero,1100);
            Test(p.Premature && !p.Passed(4400),"early microphone exit");
            var silent=new Trial(false);silent.KeySeen(1);silent.Command(20,true);silent.Sampled(new Sample{Valid=true,Active=true,Level=0,Name="test"},110);
            Test(!silent.Signal && silent.Advice(5500).Contains("电平"),"silence localized to audio input");
            var swapped=new Trial(false);swapped.KeySeen(0);swapped.Command(50,true);swapped.Sampled(real,100);
            swapped.Sampled(new Sample{Valid=true,Active=true,Name="Built-in"},220);
            Test(swapped.Switched && swapped.Advice(1000).Contains("切换"),"changed capture endpoint is diagnosed");
            var early=new Trial(true);early.Command(20,true);early.Text(early.Marker,250);early.Exposed=76000;early.Text(early.Marker+"后来",77500);
            Test(early.TooEarly && !early.Match,"early marker plus later text cannot pass");
            var longTest=new Trial(true);longTest.KeySeen(10);longTest.Command(20,true);
            for(int k=0;k<=75;k++)longTest.Sampled(real,400+k*1000);
            Test(!longTest.Match && longTest.Exposed<0,"early marker not accepted");
            for(int k=76;k<=90;k++)longTest.Sampled(real,400+k*1000);
            Test(longTest.Exposed==76400,"marker shown at 76 seconds of observed capture");
            longTest.KeySeen(90800);longTest.Command(90900,true);longTest.Sampled(zero,91100);longTest.Sampled(zero,91800);
            Test(!longTest.Passed(92000),"long trial still requires post-marker dictation");
            longTest.Text(longTest.Marker,92200);Test(longTest.Passed(93500),"complete long trial");
            var locked=new Trial(false);locked.Sampled(real,0);
            Test(locked.Blocked && !locked.Passed(5000),"pre-existing capture never accepted");
            var noMic=new Trial(false);noMic.KeySeen(10);noMic.Command(20,true);
            Test(noMic.Advice(6000).Contains("无法读取"),"no observable capture endpoints");
            noMic.Sampled(zero,4000);
            Test(noMic.Advice(6000).Contains("未观察到"),"missing WeType session diagnosed");
            var err=new Trial(false);err.Command(2,false);
            Test(err.Sent==0&&!err.Passed(9000),"failed trigger cannot pass");
            var clean=new Layout();var app=new Application();
            using(var worker=typeof(Review).Assembly.GetManifestResourceStream("MiTap.Keys.exe")){
                Test(worker!=null && worker.Length>10240 && worker.ReadByte()==77 && worker.ReadByte()==90,"fixed helper included in package");
            }
            Test(Badge.Draw(true,true).Width==128 && Badge.Draw(false,true).Height==128,"compact and normal icon bounds");
            var ui=new Dashboard(clean,false,true);
            bool pictures=args.Contains("--pictures");
            CheckView(ui.Screen,pictures?"01-按键":null);
            Test(Design.Photo.Value.PixelWidth==887 && Design.Photo.Value.PixelHeight==1774,"packaged product art");
            Test(Enumerable.Range(0,13).Select(i=>Dashboard.Anchor(i)).Distinct().Count()==13,"13 distinct physical click targets");
            ui.Navigate(true);CheckView(ui.Screen,pictures?"02-连接":null);
            var setup=new Setup(true);CheckView(setup.Sheet,pictures?"05-一键准备":null);
            var keycheck=new SwitchCheck(null,null,()=>true);CheckView(keycheck.Sheet,pictures?"07-按键自检":null);
            ui.Navigate(false);ui.BeginTrial(false);CheckView(ui.Screen,pictures?"06-听写自检":null);
            var ed=new Editor(clean,10,0);
            for(int i=0;i<7;i++){ed.ShowTab(i);CheckView(ed.Sheet,pictures && i==0?"03-编辑":null);}
            Test(Children<Slider>(ed.Sheet).Count()==3,"timing sliders");
            var voice=new Editor(clean,6,0);CheckView(voice.Sheet,pictures?"04-语音":null);
            var timing=new Editor(clean,1,-1);CheckView(timing.Sheet,null);
            Test(Children<CheckBox>(voice.Sheet).Count()==5,"voice enable and four modifiers");
            for(int k=0;k<13;k++) {
                var editor=new Editor(clean,k,0);CheckView(editor.Sheet,null);
                if(k!=6) {
                    for(int j=1;j<=2;j++) {var alt=new Editor(clean,k,j);CheckView(alt.Sheet,null);}
                }
            }

            if(args.Contains("--export-defaults")) File.WriteAllText("defaults-for-review.json",new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(clean));
            foreach(string problem in issues)Console.WriteLine("LAYOUT "+problem);
            Console.WriteLine("Layout warnings "+issues.Count);
            Test(issues.Count==0,"all editor layouts without clipped initial text");
            Console.WriteLine(tests+" v3 checks passed. No radio, input injection or recording.");
            app.Shutdown();
        }
    }
}
