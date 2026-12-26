using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MiTap {
    internal sealed class Setup:Design {
        internal readonly Canvas Sheet=new Canvas{Width=858,Height=630,Background=Brushes.White};
        readonly TextBlock[] status=new TextBlock[5],badge=new TextBlock[5];
        readonly Button[] tools=new Button[5];
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        readonly ComboBox devices;
        readonly TextBlock result,caption;
        readonly Button install,done,clear;
        readonly CheckBox desktop;
        readonly bool preview;
        bool registered,waiting,polling,wetype,downloading,closed,complete,queued,offered;
        string[] found=new string[0];
        string manual="";
        bool canRun;
        string radio="正在检查蓝牙",report="尚未完成环境检查，请点重新检查。";
        internal bool StartTest;
        public bool Released {get;private set;}
        public Setup(bool mock) {
            preview=mock;Title="首次使用  ·  猫猫听写";
            WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
            WrapWindow(this,Sheet,.78,858,630);
            var side=Box(Sheet,0,0,192,630,"#EDF2F8",0,"Transparent");
            side.Background=Gradient("#EAF1FA","#F7F8FA",false);
            T(Sheet,"猫猫听写",18,32,156,30,19,Ink,true,true);
            T(Sheet,"3.1.2   /   Windows",21,64,150,22,12,Blue,true,true);
            RemotePhoto(Sheet,96,118,379);
            T(Sheet,"点一下开始",14,525,164,26,15,Ink,true,true);
            T(Sheet,"再点一下结束",14,551,164,26,15,Ink,true,true);
            T(Sheet,"一键准备",224,23,370,44,25,Ink,true);
            caption=T(Sheet,"仅为当前 Windows 用户配置。无需注册账号或安装驱动。",225,70,581,24,13,Muted);
            Btn(Sheet,"复制检查结果",570,29,132,32,CopyDetails).FontSize=13;
            clear=Btn(Sheet,"撤销注册",715,29,107,32,Remove);clear.FontSize=13;clear.Foreground=C(Muted);
            string[] rows={"运行环境","小米遥控器","微信输入法","麦克风","语音快捷键"};
            for(int i=0;i<5;i++){
                int n=i;int y=110+73*i;
                Box(Sheet,224,y,600,1,"#E8EBF0",0,"Transparent");
                badge[i]=T(Sheet,(n+1).ToString("00"),225,y+13,32,24,13,Muted,true);
                T(Sheet,rows[i],264,y+9,191,29,15,Ink,true);
                status[i]=T(Sheet,"等待检查",264,y+37,427,25,12.5,Muted);
                tools[i]=Btn(Sheet,new[]{"重新检查","蓝牙配对","官网","声音设置","查看方法"}[i],702,y+19,120,35,()=>Go(n));
                tools[i].FontSize=13;
            }
            devices=At(Sheet,new ComboBox{FontSize=12,Visibility=Visibility.Collapsed,VerticalContentAlignment=VerticalAlignment.Center},389,191,286,31);
            devices.SelectionChanged+=delegate{if(!polling && devices.SelectedIndex>=0 && devices.SelectedIndex<found.Length)manual=found[devices.SelectedIndex];};
            Box(Sheet,224,475,600,1,Line,0,"Transparent");
            desktop=At(Sheet,new CheckBox{Content="复制到此账户的程序目录并创建桌面快捷方式",IsChecked=true,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13},226,483,581,28);
            desktop.ToolTip=mock?"取消勾选可便携使用":Provision.PathToApp;
            result=T(Sheet,"新遥控器请同时长按「主页 + 菜单」，再在蓝牙设置中添加 MI RC。",224,516,606,28,13,Blue,true);
            done=Btn(Sheet,"稍后处理",522,563,122,42,()=>Close());
            install=Btn(Sheet,"一键注册",656,563,168,42,Register,true);
            Btn(Sheet,"隐私权限",224,565,102,38,()=>Open("ms-settings:privacy-microphone")).FontSize=13;
            Btn(Sheet,"重新检查",335,565,102,38,()=>RefreshNow()).FontSize=13;
            if(mock) {
                Mark(0,"Windows 10 / 11 x64   ·   .NET Framework 4.8 或更高版本",false);
                Mark(1,"查找本机配对的小米蓝牙遥控器 2 Pro（RC003）",false);
                Mark(2,"已有输入法会自动跳过安装",false);
                Mark(3,"检查默认录音设备和系统麦克风授权",false);
                Mark(4,"在微信输入法中核对「启动语音输入」及全局快捷键",false);
                return;
            }
            registered=Provision.Registered;
            if(registered){install.Content="重新注册";done.Content="返回按键";clear.Visibility=Visibility.Visible;}
            else clear.Visibility=Visibility.Hidden;
            timer.Tick+=delegate{RefreshNow();};
            Loaded+=delegate{RefreshNow();timer.Start();};
            Closed+=delegate{closed=true;timer.Stop();};
        }
        void CopyDetails(){
            if(preview)return;
            try{Clipboard.SetText(report);MessageBox.Show(this,"已复制检查结果。不包含蓝牙地址、文件路径或转写原文。",Title);}
            catch{MessageBox.Show(this,"剪贴板暂时不可用，请稍后再试。",Title);}
        }
        void Mark(int i,string text,bool? good) {
            status[i].Text=text;status[i].ToolTip=text;
            badge[i].Text=good==true?"✓":(i+1).ToString("00");
            badge[i].Foreground=C(good==true?Green:good==false&&!preview?Orange:Muted);
            status[i].Foreground=C(good==false&&!preview?Orange:Muted);
        }
        void Info(string text,bool warn=false){result.Text=text;result.Foreground=C(warn?Orange:Blue);result.ToolTip=text;}
        void Open(string where) {
            try{Process.Start(new ProcessStartInfo(where){UseShellExecute=true});}catch{MessageBox.Show(this,"未能打开，请手动访问 "+where,Title);}
        }
        void Go(int n) {
            switch(n){
                case 0: if(!Provision.Framework())Open(Provision.DotNet);else RefreshNow();break;
                case 1: Info("选「添加设备 → 蓝牙」，同时长按「主页 + 菜单」，选择 MI RC 或小米遥控器。");Open("ms-settings:bluetooth");break;
                case 2: if(wetype)Open(Provision.Site);else DownloadWeType();break;
                case 3: Open(Provision.Blocked()?"ms-settings:privacy-microphone":"ms-settings:sound");break;
                case 4: MessageBox.Show(this,"在任务栏找到微信输入法，打开「设置 → 语音输入」。\n\n1. 启用「启动语音输入」，查看快捷键并允许全局生效。\n2. 本工具默认用 Ctrl + Shift + Win。若两边不同，在按键页点「语音键」修改。\n3. 选用大疆或电脑麦克风，避免选 CABLE Output。\n\n点按时请使用启动语音输入的快捷键，避开按住说话的快捷键。本工具不会改写微信设置。",Title);break;
            }
        }
        async void DownloadWeType(){
            if(downloading||preview)return;
            if(MessageBox.Show(this,"从腾讯官方服务器下载微信输入法 3.0.5.10？\n校验微软 WinGet 清单的 SHA-256 后打开官方安装窗口。安装与 Windows 授权由你确认。","微信输入法",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            downloading=true;offered=true;tools[2].IsEnabled=false;tools[2].Content="正在下载";
            try{
                string path=await Provision.Download();if(closed){if(File.Exists(path))File.Delete(path);return;}
                Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
                Info("请在微信输入法窗口内完成安装，然后回到这里。");
            }catch{if(!closed){Info("下载、校验或打开失败。可在官网下载安装。",true);
                if(MessageBox.Show(this,"未安装微信输入法，是否打开腾讯官网？",Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes)Open(Provision.Site);}}
            finally{downloading=false;tools[2].IsEnabled=true;RefreshNow();}
        }
        async void RefreshNow() {
            if(preview||closed||polling)return;
            polling=true;
            try{
                var bt=Task.Run(()=>Link.RadioState());
                var x=await Task.Run(()=>{
                    string mic;try{mic=DefaultMic.Name();}catch{mic="未取得设备名称";}
                    return new { Devices=Win.Devices(),OS=Provision.Os(),Fx=Provision.Framework(),IM=Provision.WeType(),
                        Busy=Provision.SayAll(),Mic=mic,Deny=Provision.Blocked() };
                });
                if(await Task.WhenAny(bt,Task.Delay(1000))==bt)radio=await bt;
                else radio="未取得蓝牙开关状态";
                if(closed)return;
                canRun=x.OS && x.Fx;
                Mark(0,!canRun?"请使用 Windows 10 1903 以上 x64 及 .NET Framework 4.8":x.Busy?"运行环境可用，请从托盘退出 SayAll 后再使用":"Windows x64   ·   .NET Framework 4.8+   ·   无需驱动",canRun&&!x.Busy);
                tools[0].Content=!x.Fx?"安装运行库":"重新检查";
                if(!found.SequenceEqual(x.Devices)){
                    found=x.Devices;
                    devices.ItemsSource=found.Select(a=>"小米遥控器  ·  "+Provision.Short(a)).ToArray();
                    if(!found.Contains(manual))manual="";
                    devices.SelectedIndex=Array.IndexOf(found,Provision.Pick(found,manual,RemoteId.Selected));
                }
                devices.Visibility=found.Length>1 || (found.Length==1 && RemoteId.Valid(RemoteId.Selected) && found[0]!=RemoteId.Selected)
                    ? Visibility.Visible:Visibility.Collapsed;
                var pick=Provision.Pick(found,manual,RemoteId.Selected);
                bool present=found.Contains(pick);
                Mark(1,present?"已识别  ·  "+Provision.Short(pick)+(pick==RemoteId.Selected?"  ·  已绑定":"  ·  将绑定这只遥控器"):
                    found.Length>0?"请选择要绑定的遥控器。":radio!="蓝牙已打开"?radio+"，请查看系统蓝牙设置。":
                    RemoteId.Valid(pick)?"已记录  ·  "+Provision.Short(pick)+"，按键唤醒后重连":"蓝牙已打开。新遥控器请长按「主页 + 菜单」配对。",present);
                wetype=x.IM;
                Mark(2,wetype?"已检测到安装记录。请确认已切到微信输入法。":"尚未检测到。可下载腾讯官方安装程序。",wetype);
                if(!downloading)tools[2].Content=wetype?"微信官网":"下载安装";
                bool cable=Provision.Cable(x.Mic),ok=!x.Deny&&!cable&&x.Mic!="未取得设备名称";
                Mark(3,x.Deny?"系统麦克风访问被拒绝，请检查桌面应用权限。":cable?"当前是虚拟输入，请改为实体麦克风。":"系统默认   "+x.Mic,ok);
                tools[3].Content=x.Deny?"麦克风权限":"声音设置";
                Mark(4,"需本人核对启动语音输入和全局生效。默认 Ctrl + Shift + Win。",null);
                if(waiting && present && !closed)Finish(pick);
                report=String.Join("\r\n",new[]{"猫猫听写 3.1.2 · 环境检查",
                    "系统版本  "+(x.OS?"满足":"未确认")+"    64 位与运行库  "+(x.Fx?"满足":"未确认"),
                    "SayAll  "+(x.Busy?"运行或无法检查":"未检测到")+"    "+radio,
                    "匹配的遥控器  "+found.Length+"    注册  "+(registered?"完成":"未完成")+"    已绑定设备接口  "+(found.Contains(RemoteId.Selected)?"存在":"尚未发现"),
                    "微信输入法安装  "+(wetype?"已检测":"未确认")+"    麦克风权限  "+(x.Deny?"拒绝":"未检出明确拒绝"),
                    "默认输入  "+(cable?"虚拟声卡":!ok?"未确认":x.Mic.IndexOf("Wireless Mic Rx",StringComparison.OrdinalIgnoreCase)>=0?"大疆接收器":"其他输入"),
                    "语音快捷键与实际收音请在听写自检中核对。"});
            }catch(Exception e){Info("检查未完成，请重新检查。"+e.Message,true);}
            finally{polling=false;if(queued&&!closed){queued=false;Register();}}
        }
        void Register(){
            if(complete){StartTest=true;Close();return;}
            if(polling){queued=true;Info("正在读取设备，检查后继续注册。");return;}
            if(!canRun){Info("请先完成运行环境准备。",true);return;}
            try{
                if(!waiting){Provision.Register(desktop.IsChecked==true);registered=true;clear.Visibility=Visibility.Visible;}
                var pick=Provision.Pick(found,manual,RemoteId.Selected);
                if(RemoteId.Valid(pick) && found.Contains(pick))Finish(pick);
                else{
                    waiting=true;desktop.IsEnabled=false;done.Content="稍后绑定";install.Content="继续绑定";
                    Info(found.Length>0?"已注册，请在列表中选择要绑定的遥控器。":"已注册。选「添加设备 → 蓝牙」，长按「主页 + 菜单」，选 MI RC 或小米遥控器。");
                    if(found.Length==0)Open("ms-settings:bluetooth");
                }
            }catch(Exception e){Info("未完成注册。"+e.Message,true);MessageBox.Show(this,e.Message,Title);}
        }
        void Finish(string address){
            Provision.Bind(address);waiting=false;Released=false;
            Info("注册完成   ·   "+Provision.Short(address)+(wetype?"   ·   请核对微信快捷键。":"   ·   还需安装微信输入法。"));
            install.Content="开始听写自检";done.Content="直接进入按键";install.IsEnabled=true;
            complete=true;desktop.IsEnabled=false;devices.IsEnabled=false;
            if(!wetype && !offered && !downloading){offered=true;DownloadWeType();}
        }
        void Remove(){
            if(!registered)return;
            if(KeyAccess.Present){MessageBox.Show(this,"请先在「连接」里撤销长期授权，再移除注册。",Title);return;}
            if(MessageBox.Show(this,"解除设备绑定，关闭本工具的登录启动并移除本工具创建的桌面入口？\n保留蓝牙配对、微信输入法和自定义键位。正在运行的程序文件请退出后自行删除。",Title,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            try{Dashboard.RemoveOwnStartup();Provision.Undo();Released=true;Close();}catch(Exception ex){MessageBox.Show(this,ex.Message,Title);}
        }
    }
}
