using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using System.Reflection;
[assembly: AssemblyTitle("猫猫听写")]
[assembly: AssemblyProduct("猫猫听写 · 小米遥控器点按听写与按键助手")]
[assembly: AssemblyVersion("3.1.2.0")]
[assembly: AssemblyFileVersion("3.1.2.0")]
namespace MiTap {
    internal static class Program {
        internal static EventWaitHandle RevealApp;
        const string Single=@"Local\MiTap_RC003_WeType_EB79D5AF";
        static void LaunchInstalled(string expected){
            if(!Provision.Installed() || Provision.Hash(Provision.PathToApp)!=expected)
                throw new IOException("本机程序已变化，请检查安装目录。");
            using(var p=Process.Start(new ProcessStartInfo(Provision.PathToApp){
                WorkingDirectory=Path.GetDirectoryName(Provision.PathToApp),UseShellExecute=false
            })){}
        }
        static bool OfferUpgrade(){
            if(String.Equals(Provision.Running,Provision.PathToApp,StringComparison.OrdinalIgnoreCase) ||
               !Provision.Registered || !Provision.Installed())return false;
            string before=Provision.Hash(Provision.PathToApp), after=Provision.Hash(Provision.Running);
            if(before==after){LaunchInstalled(after);return true;}
            var local=AssemblyName.GetAssemblyName(Provision.PathToApp);
            var package=Assembly.GetExecutingAssembly().GetName();
            if(local.Name!=package.Name || local.Version>=package.Version || !KeyAccess.Updatable(before))return false;
            const string title="猫猫听写 · 更新到 3.1.2";
            const string prompt="如旧版还在运行，请先右键任务栏托盘里的猫咪，选「退出」。\n\n点「确定」更新本机程序和按键助手。保留遥控器、键位、增强开关和登录启动设置。\n\nWindows 将请求一次管理员确认。取消将保留旧版。";
            if(MessageBox.Show(prompt,title,MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return true;
            int code;
            using(var guard=new Mutex(false,Single)){
                bool acquired;
                try{acquired=guard.WaitOne(2000);}catch(AbandonedMutexException){acquired=true;}
                if(!acquired){
                    MessageBox.Show("旧版仍在运行，未更改任何设置。请从托盘退出后再次打开新版。",title);return true;
                }
                try{
                    if(!KeyAccess.Updatable(before) || !KeyAccess.WaitForIdle()){
                        MessageBox.Show("原助手尚未退出或授权已变化，未更新。请稍后再试。",title);return true;
                    }
                    code=Provision.Upgrade(before,()=>KeyAccess.Request(false).GetAwaiter().GetResult());
                }finally{guard.ReleaseMutex();}
            }
            if(code!=0)MessageBox.Show(code==1223?"已取消，继续运行原来的版本。":"未能更新按键助手，主程序已回退（"+code+"）。",title);
            if(code==0){
                try{Provision.RefreshShortcut();}
                catch{MessageBox.Show("程序已更新，桌面快捷方式未能刷新。可在「一键准备」里重新注册。",title);}
            }
            LaunchInstalled(code==0?after:before);
            return true;
        }
        [STAThread]public static void Main(string[] args){
            if(args.Length>0 && (args[0]=="--enable-key-task" || args[0]=="--remove-key-task")){
                Environment.ExitCode=KeyAccess.Setup(args);return;
            }
            if(args.Length>0 && args[0]=="--rc003-extra"){Environment.ExitCode=ExtraKeys.Child(args);return;}
            if(args.Length==0){
                try{if(OfferUpgrade())return;}
                catch(Exception error){MessageBox.Show(error.Message,"猫猫听写 · 更新未完成");return;}
            }
            bool first;
            using(var ev=RevealApp=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\MiTap_Show_75A0EE88_3"))
            using(var guard=new Mutex(true,Single,out first)){
                if(!first){if(!args.Contains("--tray"))ev.Set();return;}
                try{
                    bool trouble=false;Layout map;
                    try{map=Layout.Read(Layout.Current);}catch{map=new Layout();trouble=true;}
                    RemoteId.Selected=Provision.Bound();
                    var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                    var win=new Dashboard(map,args.Contains("--tray"),false);
                    if(args.Contains("--check-keys") && Provision.Registered && RemoteId.Valid(RemoteId.Selected)){
                        bool firstCheck=true;
                        win.ContentRendered+=delegate{if(firstCheck){firstCheck=false;win.Dispatcher.BeginInvoke(new Action(win.OpenKeyCheck));}};
                    }
                    if(trouble)MessageBox.Show("本地配置没有通过检查，将使用出厂映射。原文件尚未修改。","猫猫听写");
                    app.Run(win);
                } catch(Exception e){MessageBox.Show(e.Message,"猫猫听写 · 无法打开");}
                finally{guard.ReleaseMutex();}
            }
        }
    }
    internal sealed partial class Dashboard:Design {
        internal readonly Layout layout;
        readonly Canvas screen=new Canvas{Width=1144,Height=774,Background=C(Back)};
        readonly Canvas board=new Canvas{Width=1144,Height=774},connect=new Canvas{Width=1144,Height=774};
        public Canvas Screen {get{return screen;}}
        readonly Link link=new Link();
        readonly bool[] seen=new bool[13];
        readonly DispatcherTimer heartbeat=new DispatcherTimer(), tick=new DispatcherTimer();
        Controller ctl;
        ExtraKeys extra;
        SwitchCheck check;
        Button extraButton;
        TextBlock extraState;
        Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        Forms.ToolStripMenuItem pauseMenu,startMenu;
        Button keysNav,connNav,quick,pause,linkBtn,actionButton;
        TextBlock title,banner,last,state,btName,btHint,battery,port,mic,voiceHint,sourceHint,count,three,connectionText;
        bool disposed,editOpen,hidPresent,started,hdPolling,preview,hiddenStart;
        string inputName="正在读取…";
        DateTime lastTap=DateTime.MinValue;
        int cycles;
        const string Startup=@"Software\Microsoft\Windows\CurrentVersion\Run",RunName="MiTap_RC003_WeType";
        public Dashboard(Layout l,bool background,bool design) {
            layout=l;hiddenStart=background;preview=design;Title="猫猫听写  3.1.2";
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WrapWindow(this,screen,.71,1144,774);
            BuildShell();DrawMap();ConnectionPage();Navigate(false);
            if(preview){inputName="界面预览，未读取录音设备";UpdateUI();return;}
            SourceInitialized+=Init;
            Closing+=(s,e)=>{
                if(!quitForReal && tray!=null && Provision.Registered){
                    e.Cancel=true;
                    if(check!=null)check.Close();
                    Hide();
                }
            };
            Closed+=delegate{Shutdown();};
            StateChanged+=delegate{if(WindowState==WindowState.Minimized)Hide();};
            Activated+=delegate{if(ctl!=null)ctl.Cancel();};
            bool firstShow=true;
            ContentRendered+=delegate{
                if(!firstShow)return;firstShow=false;
                if(!Provision.Registered || !RemoteId.Valid(RemoteId.Selected))Dispatcher.BeginInvoke(new Action(OpenSetup));
                else if(hiddenStart){hiddenStart=false; Hide();}
            };
        }
        TextBlock deviceStatus,devicePower;
        Border signal,cellLevel;
        Button autoButton;
        bool autoStart,autoExtra,requestAuto,loadingAccess;
        int retryAfter;
        int reconnectDelay=2,disconnects,verified;
        bool onlineBefore;
        bool pausedByUser,locked;
        bool quitForReal;
        TextBlock loginHint;
        Button installExtra;
        void BuildShell(){
            screen.Background=C(Back);
            var rail=Box(screen,0,0,149,774,"White",0,"Transparent");
            rail.Background=Gradient("#F0FCF8","#FFFFFF",false);
            Box(screen,148,0,1,774,Line,0,"Transparent");
            At(screen,new Image{Source=Badge.Draw(false,false),IsHitTestVisible=false},39,7,72,72);
            T(screen,"猫猫听写",5,80,139,29,18,Ink,true,true);
            T(screen,"3.1.2",6,104,137,19,11.8,Muted,true,true);
            keysNav=Btn(screen,"",11,146,126,43,()=>Navigate(false));
            connNav=Btn(screen,"",11,197,126,43,()=>Navigate(true));
            Box(screen,20,259,108,1,Line,0,"Transparent");
            T(screen,"工具",27,275,92,24,12,Muted,true);
            RailAction("一键准备",16,305,OpenSetup);
            RailAction("听写自检",17,350,()=>BeginTrial(false));
            RailAction("按键自检",18,395,OpenKeyCheck);
            Box(screen,13,456,122,89,"#F1F9F6",14,Line);
            extraButton=Btn(screen,"",16,460,116,43,()=>ToggleExtra(false));
            extraButton.Padding=new Thickness(0);
            extraState=T(screen,"待开启",17,505,114,26,12,Muted,true,true);
            autoButton=Btn(screen,"",13,552,122,40,ChangeStart);
            autoButton.Padding=new Thickness(0);
            Box(screen,21,612,108,1,Line,0,"Transparent");
            state=T(screen,"准备中",4,626,140,31,12.5,Muted,true,true);
            pause=Btn(screen,"暂停映射",15,664,119,39,TogglePause);pause.FontSize=13;
            var hide=Btn(screen,"收起到托盘",14,714,121,39,Hide,true);hide.FontSize=13;
            title=T(screen,"按键映射",178,16,363,41,25.5,Ink,true);
            banner=T(screen,"",179,57,549,27,13.4,Muted);
            var deviceBox=Box(screen,745,16,373,72,"White",18,Line);
            Shadow(deviceBox,9,3,.038);
            quick=Btn(screen,"",751,21,238,62,()=>Navigate(true));
            var info=new Canvas{Width=232,Height=60};
            Box(info,6,10,40,40,Sky,13,"Transparent");
            At(info,Symbol(14,Blue,22),15,19);
            T(info,"小米遥控器 2 Pro",56,2,171,29,14.2,Ink,true);
            signal=Box(info,57,39,7,7,"#89A09B",4,"Transparent");
            deviceStatus=T(info,"待连接",70,29,70,26,12,Muted);
            Box(info,135,37,20,11,"Transparent",3,Muted);
            Box(info,156,40,2,5,Muted,1,"Transparent");
            cellLevel=Box(info,137,39,16,7,Muted,1,"Transparent");
            cellLevel.Visibility=Visibility.Hidden;
            devicePower=T(info,"—",163,29,61,26,12,Muted);
            quick.BorderBrush=quick.Background=Brushes.Transparent;quick.Padding=new Thickness(0);
            quick.Content=info;quick.ToolTip="查看遥控器、按键与录音设备";
            actionButton=Btn(screen,"重新连接",1000,34,103,36,()=>ConnectNow(true));actionButton.FontSize=13;
            actionButton.Foreground=C(Blue);actionButton.Background=C(Sky);actionButton.BorderBrush=Brushes.Transparent;
            At(screen,board,0,0);At(screen,connect,0,0);
            Box(screen,175,722,940,1,Line,0,"Transparent");
            last=T(screen,"选择遥控器上的按键或右侧动作，设置单击、双击和长按。",177,730,590,31,12.8,Muted);
            count=T(screen,"",770,729,207,31,12,Muted,false,true);
            var speed=Btn(screen,"按键速度",995,729,119,33,()=>Edit(1,-1));speed.FontSize=12.5;
        }
        void RailAction(string name,int icon,int y,Action click){
            var b=Btn(screen,"",11,y,126,41,click);
            Nav(b,icon,name,false);
        }
        void Nav(Button btn,int icon,string name,bool chosen){
            var c=new Canvas{Width=101,Height=28};
            At(c,Symbol(icon,chosen?Blue:Muted,18),3,5);
            T(c,name,33,0,69,28,14,chosen?Blue:Ink,true);
            btn.Content=c;btn.BorderBrush=Brushes.Transparent;btn.Background=C(chosen?"#D6F4EA":"Transparent");
        }
        void SwitchLabel(Button button,string text,bool active){
            if((string)button.Tag==text+active)return;
            button.Tag=text+active;
            var c=new Canvas{Width=106,Height=30};
            T(c,text,0,1,72,28,13.3,Ink,true);
            At(c,Switch(active),73,6);
            button.Content=c;button.BorderBrush=button.Background=Brushes.Transparent;
        }
        internal void Navigate(bool devices) {
            board.Visibility=devices?Visibility.Collapsed:Visibility.Visible;
            connect.Visibility=devices?Visibility.Visible:Visibility.Collapsed;
            title.Text=devices?"连接":"按键映射";
            Nav(keysNav,13,"按键",!devices);Nav(connNav,14,"连接",devices);
            banner.Text=devices?"管理这只遥控器和微信输入法使用的录音设备":"点选遥控器或下方动作格进行设置";
            UpdateUI();
        }
        void ConnectionPage(){
            var p=connect;
            p.RenderTransform=new TranslateTransform(-13,13);
            Box(p,190,103,932,216);
            Box(p,215,128,47,47,Sky,13,"Transparent");At(p,Symbol(14,Blue,26),225,138);
            T(p,"小米蓝牙语音遥控器 2 Pro",279,122,447,37,19,Ink,true);
            btName=T(p,"RC003",280,158,466,27,13,Muted);
            battery=T(p,"电量未取得",887,132,206,34,16,Green,true);battery.TextAlignment=TextAlignment.Right;
            Box(p,216,196,877,1,Line,0,"Transparent");
            btHint=T(p,"",217,207,870,31,14,Ink);
            port=T(p,"",217,251,438,37,13,Muted);
            Btn(p,"系统蓝牙",662,250,126,37,()=>OpenSystem("bluetooth"));
            Btn(p,"重新查找",798,250,126,37,()=>ConnectNow(true));
            linkBtn=Btn(p,"释放连接",935,250,161,37,()=>{if(link.Wanted){ctl.Pause(true);link.Dispose();Write("已暂停映射并释放蓝牙会话");UpdateUI();}else ConnectNow(true);});
            Box(p,190,337,932,209);
            Box(p,215,362,47,47,"#E4F6EF",13,"Transparent");At(p,Symbol(6,Green,26),225,372);
            T(p,"微信输入法听写",279,356,378,36,19,Ink,true);
            voiceHint=T(p,"",280,389,640,30,13,Muted);
            Btn(p,"语音快捷键",935,366,161,37,()=>Edit(6,0));
            Box(p,216,431,877,1,Line,0,"Transparent");
            mic=T(p,"",216,445,691,34,16,Ink,true);
            sourceHint=T(p,"",216,480,714,45,13,Muted);
            Btn(p,"系统声音",935,456,161,37,()=>OpenSystem("sound"));
            Box(p,190,564,932,137);
            T(p,"增强按键",216,573,111,31,17,Ink,true);
            loginHint=T(p,"",330,573,534,31,13,Green,true);
            installExtra=Btn(p,"一次授权",927,579,163,40,ConfigureAccess,true);
            three=T(p,"",216,607,702,32,14,Ink);
            connectionText=T(p,"",216,652,878,30,13,Muted);
        }
        void OpenSystem(string uri) {
            try{Process.Start(new ProcessStartInfo("ms-settings:"+uri){UseShellExecute=true});}
            catch{Write("请在 Windows 设置中打开蓝牙或声音。");}
        }
        void Write(string msg) {last.Text=msg;last.ToolTip=msg;}
        void Observed(int id,bool down) {
            if(check!=null)check.Seen(id,down);
            lastTap=DateTime.UtcNow;
            if(test!=null){if(id==6)test.KeySeen(watch.ElapsedMilliseconds);else testHint="收到"+KeyName(id);ShowTrial();}
            if(!seen[id]){seen[id]=true;if(Layout.Special.Contains(id))DrawMap();}
            recent[id]=lastTap.AddMilliseconds(down?2200:270);
            Paint(id);
            if(IsActive || editOpen)Write("已识别  ·  "+Layout.Names[id]+"键    "+(down?"按下":"松开")+"     "+DateTime.Now.ToString("HH:mm:ss"));
        }
        void UpdateUI(){
            bool ready=ctl!=null && ctl.Status==Mode.Ready;
            bool unbound=!RemoteId.Valid(RemoteId.Selected);
            string status=preview?"界面预览":ctl==null?"准备中":ctl.Status==Mode.Busy?"等待 SayAll 退出":
                ctl.Paused?"映射已暂停":unbound?"等待注册":ready?"映射已就绪":ctl.Status==Mode.HotkeyConflict?"F5 已被占用":"等待设备接口";
            state.Text=status;state.Foreground=C(ready?Green:Orange);
            pause.Content=unbound?"绑定设备":ctl!=null && ctl.Paused?"恢复映射":"暂停映射";
            if(pauseMenu!=null)pauseMenu.Text=(string)pause.Content;
            if(tray!=null && tray.Text!="猫猫听写 · "+status)tray.Text="猫猫听写 · "+status;
            bool active=(DateTime.UtcNow-lastTap).TotalSeconds<9;
            bool online=link.Online;
            string radio=online?"已连接":active?"已收到按键":link.Busy?"正在连接":hidPresent?"接口可用":link.Known?"待唤醒":"待连接";
            string level=link.Battery<0?"电量未取得":(online?"电量 ":"上次电量 ")+link.Battery+"%";
            deviceStatus.Text=unbound?"未绑定":radio;signal.Background=C(online||active?Green:"#98A5B5");
            devicePower.Text=(link.Battery<0||!online)?"—":link.Battery+"%";
            cellLevel.Visibility=(link.Battery<0||!online)?Visibility.Hidden:Visibility.Visible;cellLevel.Width=Math.Max(0,16*link.Battery/100.0);
            bool busy=ctl!=null && ctl.Status==Mode.Busy;
            actionButton.Content=unbound?"绑定设备":busy?"查看冲突":ctl!=null && ctl.Paused?"恢复连接":link.Busy?"重新查找":online?"刷新连接":"连接遥控器";
            if(unbound&&!preview)banner.Text="首次使用请点「一键准备」，完成本机注册并绑定遥控器。";
            else if(busy)banner.Text="右键托盘「无线麦 SayAll」选择退出，这里将自动接手。";
            else if(ctl!=null && ctl.Status==Mode.HotkeyConflict)banner.Text="裸 F5 被其他程序占用，请先退出其他映射工具。";
            else banner.Text=connect.Visibility==Visibility.Visible?"管理这只遥控器和微信输入法使用的录音设备":"点选遥控器或下方动作格进行设置";
            banner.Foreground=C(busy||(!ready && ctl!=null && !ctl.Paused)?Orange:Muted);
            btName.Text="RC003     /     MI RC     ·     "+radio;
            battery.Text=level;
            port.Text="Windows 按键接口    "+(hidPresent?"已枚举":"未枚举")+"      ·      "+(link.Wanted?"自动重连已启用":"本工具未保持连接");
            btHint.Text=busy?"请先退出 SayAll，防止两个程序同时发送快捷键。":online?"蓝牙已连接。仅接收按键，不使用遥控器的音频。":link.Hint;
            linkBtn.Content=link.Wanted?"释放连接":"连接遥控器";
            mic.Text="系统默认录音    "+inputName;mic.ToolTip=mic.Text;
            bool rx=inputName.IndexOf("Wireless Mic Rx",StringComparison.OrdinalIgnoreCase)>=0;
            sourceHint.Text=rx?"系统默认录音为大疆接收器。微信若单独指定麦克风，以微信设置为准。":"使用大疆时请确认默认输入为 Wireless Mic Rx。本程序不会自动更换麦克风。";
            voiceHint.Text=layout.Items[6].Enabled?"点按一次开始，再点一次结束     ·     "+(layout.Items[6].Actions[0]=="voice"?"Ctrl + Shift + Win":layout.Items[6].Actions[0]):"语音键映射已关闭";
            three.Text=String.Join("          ",Layout.Special.Select(i=>Layout.Names[i]+"    "+(seen[i]?"已收到":"待识别")));
            bool enabled=extra!=null&&extra.Active, valid=enabled&&extra.Bound;
            SwitchLabel(extraButton,"增强按键",enabled || requestAuto);
            SwitchLabel(autoButton,"登录启动",autoStart);
            autoButton.ToolTip="登录 Windows 后自动收起到托盘";
            loginHint.Text=autoExtra?"本机已授权，按需自动连接":"一次配置后，登录时可自动接管加减键与返回键";
            installExtra.Content=loadingAccess?"正在配置…":autoExtra?"撤销长期授权":!preview && KeyAccess.Present?"更新授权":"一次授权";
            installExtra.IsEnabled=!loadingAccess;
            extraButton.IsEnabled=enabled||ready||preview;
            extraState.Text=valid?"已开启":extra!=null && extra.Recovering && requestAuto?"自动恢复中":enabled?"正在连接":autoExtra && requestAuto?"等待连接":"已关闭";
            extraState.Foreground=C(valid?Green:Muted);
            string health=extra==null?"识别加减键与返回键":extra.Hint;
            if(valid)health+=" · 本次运行已核对 "+extra.Verifications+" 次，恢复 "+extra.Recoveries+" 次";
            extraButton.ToolTip=health;
            System.Windows.Automation.AutomationProperties.SetHelpText(extraState,health);
            connectionText.Text=(extra==null?"增强按键未开启":extra.Hint)+"。点「按键自检」可核对按下、松开和前台动作。";
            if(check!=null)check.UpdateState();
            count.Text=(ctl==null?0:ctl.Sent)+" 次发送   ·   "+seen.Count(x=>x)+" / 13 键";
        }
        internal void OpenKeyCheck(){
            if(preview||disposed||editOpen||ctl==null)return;
            if(check!=null){check.Activate();return;}
            if(test!=null && !CloseTrial())return;
            ctl.Cancel();
            var w=new SwitchCheck(extra,()=>ToggleExtra(true),()=>ctl.Status==Mode.Ready){Owner=this};
            check=w;
            w.SourceInitialized+=delegate{ctl.CheckTarget=new WindowInteropHelper(w).Handle;};
            w.Closed+=delegate{ctl.Cancel();ctl.CheckTarget=IntPtr.Zero;check=null;Write(w.Summary());};
            w.Show();w.Activate();
        }
        void ToggleExtra(bool explained){
            if(disposed || extra==null)return;
            if(extra.Active || (!explained && requestAuto && autoExtra)){
                requestAuto=false;if(autoExtra)Provision.Write("extra-enabled.txt","off");
                extra.Stop("已关闭增强按键");return;
            }
            ctl.Update();
            if(ctl.Status!=Mode.Ready){Write("请先恢复映射并确认已绑定设备。");UpdateUI();return;}
            if(autoExtra){requestAuto=true;Provision.Write("extra-enabled.txt","on");retryAfter=cycles+2;extra.Start(true);return;}
            if(!explained && ThreeSwitches.Configured && MessageBox.Show(this,
                    "仅为本次运行开启加号、减号和返回键识别。Windows 将请求管理员授权。\n\n蓝牙诊断会短暂接触其他蓝牙事件，仅处理绑定遥控器的三个键，不保存、不上传原始数据，不改变系统日志设置。\n\n是否开启？",
                    "增强按键",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            extra.Start();
            if(check!=null)check.Activate();
        }
        void RefreshAccess(){
            try{
                autoStart=StartupEnabled();
                autoExtra=KeyAccess.Ready();
                requestAuto=autoExtra && Provision.Read("extra-enabled.txt")!="off";
                retryAfter=cycles;
            }catch{autoExtra=requestAuto=false;}
        }
        async void ConfigureAccess(){
            if(preview||loadingAccess||disposed)return;
            if(!Provision.Installed() || !String.Equals(Provision.Running,Provision.PathToApp,StringComparison.OrdinalIgnoreCase)){
                MessageBox.Show(this,"请先用「一键准备」注册，退出后从桌面快捷方式打开。","增强按键");return;
            }
            bool remove=autoExtra;
            if(!remove && KeyAccess.Present){
                var choice=MessageBox.Show(this,"检测到旧授权。点「是」更新绑定，点「否」移除授权。",Title,MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                if(choice==MessageBoxResult.Cancel)return;
                remove=choice==MessageBoxResult.No;
            }
            if(!remove && !ThreeSwitches.Configured){
                MessageBox.Show(this,"此电脑没有可用的完整蓝牙报告。已保留普通按键和听写，未改变系统日志设置。","增强按键");return;
            }
            if(MessageBox.Show(this,remove?"移除本账户的按键任务和辅助程序？普通按键和听写将继续工作。":
                "允许为此账户安装增强按键助手？\n\nWindows 将请求一次管理员确认。任务只在本程序运行并开启增强时启动固定的助手，处理绑定遥控器的加、减和返回键。\n\n蓝牙诊断可能短暂接触其他设备事件。原始数据不保存、不上传。可在这里撤销。","增强按键",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            loadingAccess=true;requestAuto=false;
            if(extra.Active)extra.Stop("正在配置增强按键");
            UpdateUI();
            try{
                await Task.Delay(900);
                int code=await KeyAccess.Request(remove);
                if(code==0)Provision.Write("extra-enabled.txt",remove?"off":"on");
                Write(code==0?(remove?"长期授权已撤销":"一次授权完成，正在自动连接"):code==1223?"已取消授权":"未完成配置，请核对账户权限或稍后再试（"+code+"）");
            }catch{Write("配置未完成，请检查 Windows 任务计划程序。");}
            finally{loadingAccess=false;if(!disposed){RefreshAccess();Pulse();}}
        }
        async void Scan() {
            if(disposed||preview||hdPolling)return;hdPolling=true;
            try {
                hidPresent=await Task.Run(()=>Win.HasKeyboard());
                if(!disposed && IsVisible)inputName=await Task.Run(()=>DefaultMic.Name());
            } catch {inputName="未取得设备名称";} finally {hdPolling=false;}
            if(!disposed)UpdateUI();
        }
        async void ConnectNow(bool force){
            if(preview||disposed||ctl==null)return;
            if(!RemoteId.Valid(RemoteId.Selected)){if(force)OpenSetup();return;}
            if(force && !locked){pausedByUser=false;ctl.Pause(false);}
            if(ctl.Status!=Mode.Ready){
                if(force){Navigate(true);Write("未接手按键，请查看当前映射状态。");}return;
            }
            Scan();
            try{var task=link.Connect(force);UpdateUI();await task;}
            catch{link.Hint="暂时不能读取蓝牙信息，仍可使用已经配对的键盘接口。";}
            if(!disposed)UpdateUI();
        }
        void TogglePause(){
            if(ctl==null||locked)return;
            if(!RemoteId.Valid(RemoteId.Selected)){OpenSetup();return;}
            ctl.Pause(!ctl.Paused);
            pausedByUser=ctl.Paused;
            if(ctl.Paused){link.Dispose();if(extra.Active)extra.Stop("已暂停增强按键");}
            else {retryAfter=cycles;ConnectNow(false);}
            UpdateUI();
        }
        void Pulse() {
            if(disposed)return;
            ctl.Update(); cycles++;
            if(!locked && Program.RevealApp!=null && Program.RevealApp.WaitOne(0))Reveal(false);
            if(extra!=null){
                extra.Watch();
                if(extra.Active && ctl.Status!=Mode.Ready)extra.Stop("映射已暂停，增强按键已关闭");
                bool online=link.Online;
                int losses=link.Disconnects;
                bool changed=disconnects!=losses || (onlineBefore && !online && link.Known);
                if(!locked && !loadingAccess && autoExtra && requestAuto && ctl.Status==Mode.Ready){
                    // WinRT observes disconnections independently of the diagnostic stream.
                    // A new proof since the last pulse already covers a fast reconnection.
                    if(changed && extra.Bound && verified==extra.Verifications){
                        extra.Stop("蓝牙连接变化，正在重新核对",true);retryAfter=cycles+1;
                    }
                    if(online && !onlineBefore && !extra.Active && !changed)retryAfter=cycles;
                }
                onlineBefore=online;disconnects=losses;verified=extra.Verifications;
                if(extra.Bound){reconnectDelay=2;retryAfter=cycles;}
                if(!locked && !loadingAccess && autoExtra && requestAuto && !extra.Active && ctl.Status==Mode.Ready && cycles>=retryAfter && (link.Online || hidPresent)){
                    retryAfter=cycles+reconnectDelay;reconnectDelay=Math.Min(12,reconnectDelay*2);extra.Start(true);
                }
            }
            if(ctl.Status!=Mode.Ready && link.Wanted)link.Dispose();
            if(ctl.Status==Mode.Ready && (!link.Wanted || (!link.Busy && cycles%(link.Online?180:22)==0)))ConnectNow(false);
            if(cycles%5==0 && (IsVisible || !hidPresent || (!extra.Bound && requestAuto)))Scan();
            UpdateUI();
        }
        void Tick(){
            if(disposed)return;
            ctl.Poll();
            foreach(int id in recent.Keys.ToArray())if(recent[id]<DateTime.UtcNow){recent.Remove(id);Paint(id);}
        }
        IntPtr Receive(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled) {
            if(ctl!=null && !disposed && (msg==Win.Input || msg==Win.DeviceChange || msg==Win.Hotkey || msg==0x218)){
                try{
                    ctl.Message(msg,w,l);
                    if(msg==0x218 && w.ToInt64()==4){
                        link.Dispose();
                        if(extra!=null && extra.Active)extra.Stop(requestAuto?"休眠期间暂停，唤醒后自动恢复":"休眠期间暂停，唤醒后请重新开启");
                    }
                    if(msg==0x218 && (w.ToInt64()==7 || w.ToInt64()==18 || w.ToInt64()==6)){
                        retryAfter=cycles;reconnectDelay=2;
                    }
                }
                catch{ctl.Pause(true);Write("按键处理异常，已暂停。");}
            }
            return IntPtr.Zero;
        }
        void Init(object sender,EventArgs e) {
            if(started)return;started=true;
            IntPtr h=new WindowInteropHelper(this).Handle;
            ctl=new Controller(h,layout,(id,n)=>Write((id<0?"":Layout.Names[id]+"键    ")+n),Observed,()=>test!=null||IsActive||editOpen||(menu!=null&&menu.Visible));
            ctl.TestVoice=TestCanSend;ctl.TestReport=ReportTest;
            extra=new ExtraKeys(mask=>ctl.Extra(mask),()=>{
                if(!disposed){ctl.SetExtra(extra.Bound);Write(extra.Hint);UpdateUI();}
            });
            HwndSource.FromHwnd(h).AddHook(Receive);
            SetupTray();RefreshAccess();
            SystemEvents.SessionSwitch+=SessionChanged;
            heartbeat.Interval=TimeSpan.FromMilliseconds(1150);heartbeat.Tick+=delegate{Pulse();};
            tick.Interval=TimeSpan.FromMilliseconds(25);tick.Tick+=delegate{Tick();};
            Pulse();Scan();heartbeat.Start();tick.Start();
        }
        void SetupTray(){
            menu=new Forms.ContextMenuStrip();
            menu.Items.Add("按键映射",null,delegate{Reveal(false);});
            menu.Items.Add("连接",null,delegate{Reveal(true);});
            menu.Items.Add("一键准备",null,delegate{Reveal(false);OpenSetup();});
            menu.Items.Add("按键自检",null,delegate{Reveal(false);OpenKeyCheck();});
            pauseMenu=(Forms.ToolStripMenuItem)menu.Items.Add("暂停映射",null,delegate{TogglePause();});
            startMenu=(Forms.ToolStripMenuItem)menu.Items.Add("登录时启动",null,delegate{ChangeStart();});
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出",null,delegate{quitForReal=true;Close();});
            menu.Opening+=delegate{try{startMenu.Checked=StartupEnabled();}catch{startMenu.Enabled=false;}};
            tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                Text=Title,ContextMenuStrip=menu,Visible=true};
            tray.DoubleClick+=delegate{Reveal(false);};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal(false);};
        }
        void SessionChanged(object sender,SessionSwitchEventArgs e){
            if(disposed)return;
            Dispatcher.BeginInvoke(new Action(()=>{
                if(disposed)return;
                if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.ConsoleDisconnect){
                    locked=true;ctl.Pause(true);link.Dispose();
                    if(extra.Active)extra.Stop("锁屏期间已暂停");
                }else if(e.Reason==SessionSwitchReason.SessionUnlock || e.Reason==SessionSwitchReason.ConsoleConnect){
                    locked=false;retryAfter=cycles;reconnectDelay=2;ctl.Pause(pausedByUser);Pulse();Scan();
                }
            }));
        }
        void Reveal(bool device) {if(editOpen)return;Show();WindowState=WindowState.Normal;Activate();Navigate(device);Scan();}
        static string Command { get{return "\""+(Provision.Installed()?Provision.PathToApp:Provision.Running)+"\" --tray";} }
        static bool StartupEnabled(){
            using(var k=Registry.CurrentUser.OpenSubKey(Startup))return k!=null && String.Equals(k.GetValue(RunName) as string,Command,StringComparison.OrdinalIgnoreCase);
        }
        void ChangeStart(){
            try{
                bool was=StartupEnabled();
                if(!was && MessageBox.Show("是否在登录 Windows 后启动本工具？SayAll 也在运行时，本工具会让出按键。",Title,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                using(var k=Registry.CurrentUser.CreateSubKey(Startup)){
                    if(was)k.DeleteValue(RunName,false);
                    else if(k.GetValue(RunName)==null)k.SetValue(RunName,Command);
                    else throw new InvalidOperationException("已存在同名的其他启动项，已保留。");
                }
                startMenu.Checked=autoStart=StartupEnabled();UpdateUI();
            }catch(Exception ex){MessageBox.Show(ex.Message,Title);}
        }
        internal static void RemoveOwnStartup(){
            if(!StartupEnabled())return;
            using(var k=Registry.CurrentUser.OpenSubKey(Startup,true)){
                if(k!=null && String.Equals(k.GetValue(RunName) as string,Command,StringComparison.OrdinalIgnoreCase))k.DeleteValue(RunName,false);
            }
        }
        void OpenSetup(){
            if(preview||disposed||editOpen||ctl==null)return;
            if(check!=null)check.Close();
            if(extra!=null && extra.Active)extra.Stop("注册时已关闭增强按键");
            if(test!=null&&!CloseTrial())return;
            editOpen=true;ctl.Pause(true);link.Dispose();
            string prior=RemoteId.Selected;bool launchTrial=false;
            try{
                var setup=new Setup(false){Owner=this};setup.ShowDialog();launchTrial=setup.StartTest;
                if(prior!=RemoteId.Selected){
                    Array.Clear(seen,0,seen.Length);recent.Clear();lastTap=DateTime.MinValue;
                    DrawMap();
                }
                Write(setup.Released?"已解除本机注册。":RemoteId.Valid(RemoteId.Selected)?"已绑定遥控器  ·  "+Provision.Short(RemoteId.Selected):"暂未绑定。按「一键准备」配对并注册。");
            }finally{editOpen=false;ctl.Pause(pausedByUser||locked);RefreshAccess();Pulse();Scan();}
            if(launchTrial)BeginTrial(false);
        }
        void Shutdown(){
            disposed=true;samples.Stop();tick.Stop();heartbeat.Stop();
            SystemEvents.SessionSwitch-=SessionChanged;
            if(check!=null)check.Close();
            if(extra!=null)extra.Dispose();
            if(ctl!=null)ctl.Dispose();link.Dispose();
            if(tray!=null){tray.Visible=false;tray.Dispose();} if(menu!=null)menu.Dispose();
        }
        void Edit(int id,int slot){
            if(preview||editOpen)return;editOpen=true;ctl.Cancel();
            try{
                var editor=new Editor(layout,id,slot){Owner=this};
                if(editor.ShowDialog()!=true)return;
                Commit(editor.Draft);
            }finally{editOpen=false;}
        }
        void Flip(int i){
            if(preview)return;
            var copy=Editor.Clone(layout);
            copy.Items[i].Enabled=!copy.Items[i].Enabled;Commit(copy);
        }
        void Commit(Layout next){
            try{
                next.Save(Layout.FileName);ctl.Cancel();
                layout.Items=next.Items;layout.DoubleMs=next.DoubleMs;layout.RepeatMs=next.RepeatMs;layout.LongMs=next.LongMs;
                ctl.Update();DrawMap();UpdateUI();Write(ctl.Status==Mode.Ready?"已保存到本机，新的按键动作已生效。":"已保存到本机，映射恢复后生效。");
            }catch(Exception ex){MessageBox.Show(this,"保存失败，仍使用原来的配置。\n"+ex.Message,Title);}
        }
    }
}
