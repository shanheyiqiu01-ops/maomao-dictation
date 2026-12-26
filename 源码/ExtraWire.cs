using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Microsoft.Win32;
namespace MiTap {
    // Only the following three RC003 switches can leave this module.
    // No files, microphone data, device lists or keyboard strings are emitted.
    internal sealed class ThreeSwitches {
        internal const byte Waiting=8, Paired=9, Obscured=10, Denied=11, Unavailable=12, NoBattery=13,
            Alive=14, StartError=15, Timeout=16, BadDevice=17, Loss=18, NoInterface=19, ReadError=20,
            ByVendor=21,ByBattery=22,NoEvents=23,NoTiming=24,NoGatt=25,Ambiguous=26,NoIdentity=27,Incomplete=28,
            Reconfirmed=29;
        public static bool Verified(int state){return state==Paired || state==ByVendor || state==ByBattery;}
        // Only the vendor service ID is needed. The microphone is never opened.
        static readonly Guid Vendor=new Guid("8a7a0001-2c42-c2a2-0f36-41928c259b78");
        static byte[] WireId(Guid id) {
            string bytes=id.ToString("N");
            return Enumerable.Range(0,16).Select(i=>Convert.ToByte(bytes.Substring(30-2*i,2),16)).ToArray();
        }
        static readonly byte[] VendorId=WireId(Vendor);
        static bool Marker(IntPtr ptr,int offset){
            for(int i=0;i<VendorId.Length;i++)if(Marshal.ReadByte(ptr,offset+i)!=VendorId[i])return false;
            return true;
        }
        static bool VendorDiscovery(IntPtr p,int len){
            if(len<27 || Word(p,2)!=len-4 || Word(p,4)!=len-8)return false;
            int code=Marshal.ReadByte(p,8);
            if(code==6)return len==31 && Word(p,13)==0x2800 && Marker(p,15);
            if(code!=0x11 && code!=9)return false;
            int width=Marshal.ReadByte(p,9);
            if((code==0x11 ? width!=20 : width!=18 && width!=21) || (len-10)%width!=0)return false;
            for(int j=10;j+width<=len;j+=width)if(Marker(p,j+width-16))return true;
            return false;
        }
        internal volatile bool FilterReceived,FreshEvent;
        bool inDiscovery,conflict,sawGatt,sawRead;
        int found=-1;
        long searchStart;
        internal static bool Configured {
            get{
                try { using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\BthPort\Parameters"))
                  return k!=null && Convert.ToInt32(k.GetValue("EtwLogSensitiveData",0))==1;
                } catch {return false;}
            }
        }
        readonly Action<byte> signal;
        readonly byte[] target;
        readonly object gate=new object();
        int link=-1, last=0, challenge=-1, candidate=-1, epoch;
        byte proof;
        internal byte CurrentProof {get{lock(gate)return link<0?Waiting:proof;}}
        bool different;
        int firstMatch=-1,rounds;
        long since;
        // A healthy pipe does not prove the controller still uses this connection.
        long evidence,lastEdge;
        bool suspect;
        int failures;
        internal bool NeedsCheck(long now) {
            lock(gate){
                // Do not synthesize a release if a disconnect swallowed the real one.
                if(last!=0 && now-lastEdge>=Stopwatch.Frequency*15)ResetLocked();
                return !inDiscovery && (link<0 || suspect || now-evidence>=Stopwatch.Frequency*90);
            }
        }
        void Confirm(long when){
            evidence=when;suspect=false;failures=0;
        }
        public bool Bound {get{lock(gate)return link>=0;}}
        public ThreeSwitches(string address,Action<byte> emit) {
            if(!RemoteId.Valid(address))throw new ArgumentException("Unbound");
            target=BitConverter.GetBytes(Convert.ToUInt64(address,16));signal=emit;
        }
        void Attached(int id,byte source=Paired) {
            if(link==id){Confirm(Stopwatch.GetTimestamp());signal(Reconfirmed);return;}
            if(link>=0)ResetLocked();
            Confirm(Stopwatch.GetTimestamp());
            link=id;proof=source;last=0;epoch++;challenge=-1;inDiscovery=false;signal(source);
        }
        void ResetLocked(){
            epoch++;link=-1;last=0;challenge=-1;rounds=0;firstMatch=-1;found=-1;inDiscovery=false;
            suspect=false;failures=0;evidence=0;conflict=false;
            sawRead=sawGatt=FilterReceived=FreshEvent=false;signal(Waiting);
        }
        public void Reset(){lock(gate)ResetLocked();}
        internal int OpenDiscovery(bool renew=false){
            lock(gate){
                if(inDiscovery || (link>=0 && !renew))return -1;
                inDiscovery=true;found=-1;conflict=false;searchStart=Stopwatch.GetTimestamp();
                return ++epoch;
            }
        }
        internal void FinishDiscovery(int serial,bool unique){
            lock(gate){
                if(serial<0 || serial!=epoch || !inDiscovery)return;
                inDiscovery=false;
                if(conflict){
                    if(link>=0)ResetLocked();
                    signal(Ambiguous);return;
                }
                if(unique && found>=0){Attached(found,ByVendor);return;}
                // A busy radio can delay one discovery. A fresh report received
                // during the probe is stronger evidence than a missing reply.
                if(link>=0 && evidence<searchStart) {
                    suspect=true;
                    if(++failures>=2)ResetLocked();
                }
            }
        }
        public int BeginCheck(int attribute) {
            lock(gate){
                if(link>=0 || attribute<1 || attribute>65535)return -1;
                candidate=-1;different=false;since=Stopwatch.GetTimestamp();challenge=attribute;
                return epoch;
            }
        }
        public void EndCheck(int token,bool success) {
            lock(gate){
                if(link>=0 || token!=epoch || token<0)return;
                challenge=-1;
                if(!success || different || candidate<0){firstMatch=-1;rounds=0;return;}
                if(firstMatch!=candidate){firstMatch=candidate;rounds=0;}
                if(++rounds>=3)Attached(firstMatch,ByBattery);
            }
        }
        static int Word(IntPtr src,int index){return (ushort)Marshal.ReadInt16(src,index);}
        // Restrict to HCI link lifecycle, queries of this paired device's battery attribute
        // and exactly the RC003 eight-byte keyboard notification. No packet copies.
        public void Accept(IntPtr data,int length,long when) {
            if(data==IntPtr.Zero || length<13 || length>1040)return;
            int len=Marshal.ReadInt32(data,4);
            if(len<5 || len>length-8)return;
            int kind=Marshal.ReadByte(data,3);
            var p=IntPtr.Add(data,8);
            lock(gate) {
                if(kind==2){
                    int evt=Marshal.ReadByte(p,0);
                    // HCI events include the parameter length between event code and data.
                    if(evt==5){
                        if((len!=6 && len!=5) || Marshal.ReadByte(p,1)!=4 || Marshal.ReadByte(p,2)!=0)return;
                        int h=Word(p,3)&4095;
                        if(h==link || (inDiscovery && h==found) || (link<0 && (h==firstMatch || h==candidate)))ResetLocked();
                    }else if(evt==0x3e && len>=12) {
                        int variant=Marshal.ReadByte(p,1),mode=Marshal.ReadByte(p,2);
                        bool compact=(variant==0x0e||variant==0x0a) && mode==0;
                        if(!compact && (len<14 || variant!=len-2 || (mode!=0x0a && mode!=0x29 && mode!=1) || Marshal.ReadByte(p,3)!=0))return;
                        int h=Word(p,compact?3:4)&4095;
                        if(h>0xeff)return;
                        bool equal=true;
                        for(int i=0;i<6;i++)if(Marshal.ReadByte(p,(compact?6:8)+i)!=target[i]){equal=false;break;}
                        // A fresh connection may reuse the same numeric handle.
                        if(equal){if(h==link)ResetLocked();Attached(h);}
                        else if(h==link || (inDiscovery && h==found) || (link<0 && (h==firstMatch || h==candidate)))ResetLocked();
                    }
                    return;
                }
                if((kind!=3&&kind!=4) || len<11 || Word(p,6)!=4 || (Word(p,0)&0xd000)!=0)return;
                int connection=Word(p,0)&4095;
                if(connection>0xeff)return;
                if(inDiscovery && when>=searchStart && when-searchStart<Stopwatch.Frequency*8){
                    sawGatt=true;
                    if(VendorDiscovery(p,len)){
                        if(found>=0 && found!=connection)conflict=true;
                        found=connection;
                    }
                }
                if(link<0){
                    // An already connected device is proved by three separate, successful
                    // uncached battery reads against the exact paired Bluetooth address.
                    if(challenge<1 || len!=11 || when<since || when-since>Stopwatch.Frequency*2 ||
                       Word(p,2)!=7 || Word(p,4)!=3 || Marshal.ReadByte(p,8)!=10)return;
                    sawGatt=sawRead=true;
                    // Windows may describe the declaration rather than the following value.
                    if(Word(p,9)!=challenge && Word(p,9)!=challenge+1)return;
                    if(candidate>=0 && candidate!=connection)different=true;
                    candidate=connection;
                    return;
                }
                if(Word(p,9)!=0x64 || Word(p,4)!=11)return;
                int op=Marshal.ReadByte(p,8);
                if(op!=0x1b && op!=0x1d)return;
                // A foreign report header can request a new independent identity
                // check. Never read its key data, send it or adopt its handle.
                if(connection!=link){
                    if(len==19 && Word(p,2)==15)suspect=true;
                    return;
                }
                if(len==11){last=0;signal(Obscured);return;}
                if(len!=19 || Word(p,2)!=15 || Word(p,11)!=0)return;
                if(Stopwatch.GetTimestamp()-when>Stopwatch.Frequency*650/1000){
                    if(last!=0)ResetLocked();
                    return;
                }
                lastEdge=when;Confirm(when);
                int mask=0;
                for(int i=13;i<=17;i+=2) {
                    switch(Word(p,i)){
                        case 0x80: mask|=1;break;
                        case 0x81: mask|=2;break;
                        case 0xf1: mask|=4;break;
                    }
                }
                if(mask!=last){last=mask;signal((byte)mask);}
            }
        }
        async Task Discover(BluetoothLEDevice dev,string id,Func<bool> running,bool renew){
            int n=OpenDiscovery(renew);if(n<0)return;
            GattDeviceServicesResult list=null;
            bool unique=false;
            try{
                list=await Link.Run(dev.GetGattServicesAsync(BluetoothCacheMode.Uncached));
                if(!running() || (Bound && !renew))return;
                unique=list.Status==GattCommunicationStatus.Success && list.Services.Any(x=>x.Uuid==Vendor);
                await Task.Delay(420);
                unique=unique && Win.Devices().SequenceEqual(new[]{id}) && RemoteId.Selected==id && running();
            }catch{unique=false;}
            finally{
                FinishDiscovery(n,unique && running());
                if(list!=null)foreach(var s in list.Services)try{s.Dispose();}catch{}
            }
        }
        byte IncompleteReason(){
            lock(gate){
                return !FilterReceived?NoEvents:!FreshEvent?NoTiming:conflict?Ambiguous:
                    !sawGatt?NoGatt:sawRead?Incomplete:NoIdentity;
            }
        }
        public async Task Identify(Func<bool> running) {
            BluetoothLEDevice dev=null;GattDeviceServicesResult services=null;
            int original;
            bool renew;
            lock(gate){original=epoch;renew=link>=0;}
            try{
                string id=RemoteId.Selected;
                if(!RemoteId.Valid(id)||!Win.HasKeyboard())return;
                ulong address=Convert.ToUInt64(id,16);
                dev=await Link.Run(BluetoothLEDevice.FromBluetoothAddressAsync(address));
                if(!running())return;
                bool paired=dev!=null && dev.BluetoothAddress==address && dev.DeviceInformation.Pairing.IsPaired;
                lock(gate){
                    if(original!=epoch)return;
                    if(!paired){if(renew)ResetLocked();signal(BadDevice);return;}
                }
                await Discover(dev,id,running,renew);
                if(renew)return;
                if(!running() || Bound)return;
                services=await Link.Run(dev.GetGattServicesForUuidAsync(new Guid("0000180f-0000-1000-8000-00805f9b34fb"),BluetoothCacheMode.Uncached));
                if(Bound || !running())return;
                if(services.Status!=GattCommunicationStatus.Success || services.Services.Count==0){signal(NoBattery);return;}
                var details=await Link.Run(services.Services[0].GetCharacteristicsForUuidAsync(new Guid("00002a19-0000-1000-8000-00805f9b34fb")));
                if(Bound || !running())return;
                if(details.Status!=GattCommunicationStatus.Success || details.Characteristics.Count==0){signal(NoBattery);return;}
                var meter=details.Characteristics[0]; var jitter=new Random();
                for(int i=0;i<5 && !Bound && running();i++){
                    await Task.Delay(jitter.Next(80,176));
                    if(!running() || Bound)return;
                    int token=BeginCheck(meter.AttributeHandle);
                    if(token<0)return;
                    bool ok=false;
                    try {
                        var response=await Link.Run(meter.ReadValueAsync(BluetoothCacheMode.Uncached));
                        ok=response.Status==GattCommunicationStatus.Success && response.Value!=null && response.Value.Length==1;
                        await Task.Delay(340);
                    }finally{EndCheck(token,running() && ok);}
                }
                if(!Bound && running())signal(IncompleteReason());
            }catch{
                lock(gate){
                    if(renew && original==epoch && ++failures>=2)ResetLocked();
                    if(running() && link<0)signal(ReadError);
                }
            }
            finally{
                if(services!=null)foreach(var s in services.Services)try{s.Dispose();}catch{}
                if(dev!=null)try{dev.Dispose();}catch{}
            }
        }
    }
}
