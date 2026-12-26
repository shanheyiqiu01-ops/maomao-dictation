using System;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
namespace MiTap {
    // 仅访问已配对的那只遥控器。只读标准电池服务，不打开小米的音频特征。
    internal sealed class Link : IDisposable {
        internal static Task<T> Run<T>(Windows.Foundation.IAsyncOperation<T> op) {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            op.Completed=(completed,status)=>{
                try { tcs.TrySetResult(completed.GetResults()); }
                catch(Exception ex) { tcs.TrySetException(ex); }
            };
            return tcs.Task;
        }
        internal static async Task<string> RadioState(){
            try{
                var a=await Run(BluetoothAdapter.GetDefaultAsync());
                if(a==null)return "未检测到蓝牙适配器";
                if(!a.IsLowEnergySupported)return "适配器未报告低功耗蓝牙支持";
                var r=await Run(a.GetRadioAsync());
                if(r==null)return "未取得蓝牙开关状态";
                switch(r.State){
                    case Windows.Devices.Radios.RadioState.On:return "蓝牙已打开";
                    case Windows.Devices.Radios.RadioState.Off:return "系统蓝牙已关闭";
                    case Windows.Devices.Radios.RadioState.Disabled:return "系统蓝牙已禁用";
                }
            }catch{}
            return "未取得蓝牙开关状态";
        }
        BluetoothLEDevice device;
        int disconnects;
        public int Disconnects {get{return System.Threading.Volatile.Read(ref disconnects);}}
        void OnConnectionChanged(BluetoothLEDevice source,object args){
            try{
                if(Object.ReferenceEquals(device,source) && source.ConnectionStatus==BluetoothConnectionStatus.Disconnected)
                    System.Threading.Interlocked.Increment(ref disconnects);
            }catch{}
        }
        GattSession session;
        int generation;
        public bool Busy, Wanted;
        public string Hint = "等待检查已配对的设备";
        public int Battery = -1;
        public bool Online {
            get { try {return device!=null && device.ConnectionStatus==BluetoothConnectionStatus.Connected;} catch {return false;} }
        }
        public bool Known { get {return device!=null;} }
        public static bool Match(string address) {
            string s=Regex.Replace(address??"","[^0-9a-fA-F]","").ToLowerInvariant();
            if(s.Length!=12) return false;
            return RemoteId.Valid(s) && s==RemoteId.Selected;
        }
        public async Task Connect(bool force) {
            if (Busy && !force) return;
            if (force) Dispose();
            int id=++generation;
            Wanted=true;Busy=true;
            Hint="正在查找已配对的小米遥控器…";
            try {
                bool opening=device==null;
                if (opening) {
                    const string addressKey="System.Devices.Aep.DeviceAddress";
                    var devices = await Run(DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),new string[]{addressKey}));
                    if(id!=generation) return;
                    foreach(var entry in devices) {
                        object addr;
                        bool hit = entry.Properties.TryGetValue(addressKey,out addr) && Match(addr as string);
                        if (!hit) foreach (Match m in Regex.Matches(entry.Id,@"(?i)(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}|(?<![0-9a-f])[0-9a-f]{12}(?![0-9a-f])")) if(Match(m.Value)) { hit=true;break; }
                        if (!hit) continue;
                        var dev = await Run(BluetoothLEDevice.FromIdAsync(entry.Id));
                        if(id!=generation) { if(dev!=null)dev.Dispose();return; }
                        if (dev!=null && Match(dev.BluetoothAddress.ToString("X12"))) {device=dev;break;}
                        if(dev!=null)dev.Dispose();
                    }
                }
                if(device==null) {
                    ulong address=Win.HidAddress();
                    if(address!=0) {
                        var d=await Run(BluetoothLEDevice.FromBluetoothAddressAsync(address));
                        if(id!=generation){if(d!=null)d.Dispose();return;}
                        if(d!=null && d.DeviceInformation.Pairing.IsPaired && Match(d.BluetoothAddress.ToString("X12")))device=d;
                        else if(d!=null)d.Dispose();
                    }
                }
                if (device==null) { Hint="未找到原配对，请打开系统蓝牙核对 MI RC。";return; }
                if(opening)try{device.ConnectionStatusChanged+=OnConnectionChanged;}catch{}
                Hint="已找到配对，等待遥控器唤醒。";
                if(session==null) {
                    try {
                        var s=await Run(GattSession.FromDeviceIdAsync(device.BluetoothDeviceId));
                        if(id!=generation) { if(s!=null)s.Dispose();return; }
                        session=s;
                        if(session!=null && session.CanMaintainConnection)session.MaintainConnection=true;
                    } catch { if(id!=generation)return; }
                }
                if(id!=generation)return;
                Hint="按一下遥控器唤醒，Windows 会尝试重连。";
                var result=await Run(device.GetGattServicesForUuidAsync(new Guid("0000180f-0000-1000-8000-00805f9b34fb"),BluetoothCacheMode.Uncached));
                if(result.Status==GattCommunicationStatus.Success) {
                    try {
                        foreach (var svc in result.Services) {
                            if(id!=generation)return;
                            var info=await Run(svc.GetCharacteristicsForUuidAsync(new Guid("00002a19-0000-1000-8000-00805f9b34fb")));
                            if(id!=generation)return;
                            if(info.Status!=GattCommunicationStatus.Success || info.Characteristics.Count==0)continue;
                            var read=await Run(info.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached));
                            if(id!=generation)return;
                            if(read.Status==GattCommunicationStatus.Success && read.Value.Length>0) {
                                using(var reader=DataReader.FromBuffer(read.Value)) {
                                    int val=reader.ReadByte(); if(val<=100) Battery=val;
                                }
                                break;
                            }
                        }
                    } finally { foreach (var svc in result.Services) svc.Dispose(); }
                }
            } catch { if(id==generation)Hint="蓝牙状态读取受限，仍可通过系统已配对的键盘接口接收按键。"; }
            finally { if(id==generation)Busy=false; }
        }
        public void Dispose() {
            generation++; Busy=Wanted=false; Battery=-1;
            try { if(session!=null){session.MaintainConnection=false;session.Dispose();} }catch {}
            try { if(device!=null)device.ConnectionStatusChanged-=OnConnectionChanged; }catch{}
            try { if(device!=null)device.Dispose(); }catch {}
            session=null;device=null;Hint="已释放连接。系统蓝牙配对仍保留。";
        }
    }
}
