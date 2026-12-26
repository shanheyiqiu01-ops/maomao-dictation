using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
namespace MiTap {
    internal sealed partial class Dashboard:Design {
        Canvas veil;
        TextBox checkBox;
        TextBlock advice,readThis,timing;
        readonly TextBlock[] rows=new TextBlock[5];
        readonly TextBlock[] labels=new TextBlock[5];
        readonly Stopwatch watch=new Stopwatch();
        readonly DispatcherTimer samples=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(125)};
        Trial test;
        bool readingSample,hasWeType,initial;
        string testHint="";
        internal void BeginTrial(bool extended) {
            if(veil!=null)return;
            if(check!=null)check.Close();
            if(!preview){
                if(!RemoteId.Valid(RemoteId.Selected)){OpenSetup();return;}
                if(ctl.Paused)TogglePause();
                ctl.Cancel();
            }
            test=new Trial(extended);initial=false;testHint="";
            watch.Restart();
            var panel=veil=At(screen,new Canvas{Background=C("#500E1C31")},0,0,1144,774);
            var frame=Box(panel,182,65,780,644,"White",19,"Transparent");Shadow(frame,25,7,.22);
            var sheet=At(panel,new Canvas(),182,65,780,644);
            T(sheet,"听写自检",30,18,200,42,24,Ink,true);
            T(sheet,"本次只检查下方白框和微信收音状态，不保存声音或文字。",30,62,685,26,13,Muted);
            var shortBtn=Btn(sheet,"快速",513,26,97,34,()=>ResetTest(false));
            var longBtn=Btn(sheet,"90 秒",619,26,124,34,()=>ResetTest(true));
            Highlight(shortBtn,!extended);Highlight(longBtn,extended);
            Box(sheet,29,100,719,96,Sky,12,"Transparent");
            T(sheet,"请读这句话",44,109,224,26,12,Blue,true);
            readThis=T(sheet,"",44,139,502,42,22,Ink,true);
            timing=T(sheet,"",530,131,194,46,16,Blue,true);
            timing.TextAlignment=TextAlignment.Right;
            checkBox=At(sheet,new TextBox{Padding=new Thickness(12),FontSize=17,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,BorderThickness=new Thickness(1.3),Background=Brushes.White,
                BorderBrush=C("#7DAAE2"),IsUndoEnabled=false,AllowDrop=false,MaxLength=12000},30,209,718,93);
            InputMethod.SetIsInputMethodEnabled(checkBox,true);
            checkBox.TextChanged+=delegate{if(test!=null)test.Text(checkBox.Text,watch.ElapsedMilliseconds);};
            string[] names={"遥控器信号","启停快捷键","微信收音","麦克风电平","结束与落字"};
            for(int i=0;i<5;i++){
                int y=316+i*36;
                labels[i]=T(sheet,names[i],35,y,145,32,13.5,Muted,true);
                rows[i]=T(sheet,"等待",184,y,551,32,13.5,Ink);
                Box(sheet,33,y+33,709,1,Line,0,"Transparent");
            }
            advice=T(sheet,"",32,503,716,52,14.2,Blue,true);
            advice.TextWrapping=TextWrapping.Wrap;advice.Padding=new Thickness(0,6,0,0);
            Btn(sheet,"一键准备",31,571,114,40,()=>{if(CloseTrial())OpenSetup();});
            Btn(sheet,"声音设置",154,571,109,40,()=>OpenSystem("sound"));
            Btn(sheet,"复制检查结果",273,571,146,40,CopyReport);
            Btn(sheet,"重新检查",481,571,120,40,()=>ResetTest(extended));
            Btn(sheet,"返回按键",611,571,137,40,()=>CloseTrial(),true);
            if(!preview){
                hasWeType=Provision.WeType();
                samples.Tick+=ListenTick;samples.Start();
                Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(checkBox!=null)checkBox.Focus();}));
                ListenTick(null,EventArgs.Empty);
            }
            ShowTrial();
        }
        void CopyReport() {
            if(preview||test==null)return;
            string mic=test.Device==""?"未取得":Provision.Cable(test.Device)?"虚拟输入":
                test.Device.IndexOf("Wireless Mic Rx",StringComparison.OrdinalIgnoreCase)>=0?"大疆接收器":"其他录音设备";
            string value=String.Join("\r\n",new[]{
                "猫猫听写 3.1.2 · "+(test.Long?"90 秒":"快速")+"自检",
                "映射状态  "+state.Text+"    微信输入法安装记录  "+(hasWeType?"已检测到":"未确认"),
                "语音键报告  "+(test.Key>=0?"已收到":"未收到")+"    发送快捷键  "+test.Sent+" 次",
                "微信收音  "+(test.EverActive?"已观察到":"未确认")+"    设备  "+mic,
                "电平  "+(test.Signal?"有信号":"未确认")+"    停止  "+(test.ObservedStop?"已确认":"未确认"),
                "文字标记  "+(test.Match?"已匹配":"未匹配")+"    时长  "+(test.DurationOK?"满足":"未满足"),
                "结论  "+advice.Text
            });
            try{Clipboard.SetText(value);MessageBox.Show(this,"检查结果已复制，不含录音、转写原文和蓝牙地址。","听写自检");}
            catch{MessageBox.Show(this,"剪贴板暂时不可用，请稍后再试。","听写自检");}
            checkBox.Focus();
        }
        bool CloseTrial(){
            if(test==null)return true;
            if(!preview && test.Live && MessageBox.Show(this,"微信输入法仍在收音。离开不会结束听写，建议先点一次小米语音键停止。\n仍要离开吗？","听写自检",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){checkBox.Focus();return false;}
            samples.Stop();samples.Tick-=ListenTick;watch.Stop();
            screen.Children.Remove(veil);veil=null;test=null;checkBox=null;
            return true;
        }
        void ResetTest(bool longer){if(CloseTrial())BeginTrial(longer);}
        bool TestCanSend(){
            if(test==null || !IsActive || !checkBox.IsKeyboardFocusWithin || !initial || test.Blocked)return false;
            return true;
        }
        void ReportTest(bool sent,string text) {
            if(test==null)return;
            test.Command(watch.ElapsedMilliseconds,sent);
            if(!sent)test.Problem=text+"。请核对权限或切换到普通窗口。";
            ShowTrial();
        }
        async void ListenTick(object sender,EventArgs e) {
            if(readingSample || test==null || disposed || !IsVisible)return;
            readingSample=true;var run=test;
            try{
                long before=watch.ElapsedMilliseconds;
                Sample status=await Task.Run(()=>DefaultMic.Observe());
                if(run!=test || disposed)return;
                if(run.First>=0 && before<run.First)return;
                if(before>=run.Stop || run.Stop<0)run.Sampled(status,watch.ElapsedMilliseconds);
                initial=true;ShowTrial();
            }catch{initial=true;}finally{readingSample=false;}
        }
        void MarkStage(int index,bool ok,string text) {
            rows[index].Text=text;rows[index].ToolTip=text;labels[index].Foreground=C(ok?Green:Muted);
            rows[index].Foreground=C(ok?Green:Ink);
        }
        void ShowTrial(){
            if(test==null)return;
            long t=watch.ElapsedMilliseconds;
            bool success=test.Passed(t);
            readThis.Text=test.Long && test.Exposed<0?"先自然说话，第 76 秒显示标记句":test.Marker;
            double secs=test.Start<0?0:Math.Max(0,((test.Stop>=0?test.Stop:t)-test.Start)/1000.0);
            timing.Text=test.Start<0?"等待收音":secs.ToString("0.0")+" 秒  /  "+(test.Long?"90":"3")+" 秒";
            MarkStage(0,test.Key>=0,test.Key>=0?"已识别小米语音键":testHint!=""?testHint:"等待本机绑定的遥控器");
            MarkStage(1,test.Sent==2,test.Sent==0?(layout.Items[6].Actions[0]=="voice"?"Ctrl + Shift + Win":layout.Items[6].Actions[0]):"已发送 "+test.Sent+" 次"+(test.Sent>2?"，请重新检查":""));
            MarkStage(2,test.EverActive,test.EverActive?(test.Live?"正在收音    ":"收音已停止    ")+(test.Device==""?"端点名未取得":test.Device):
                initial&&!test.Valid?"暂时无法读取录音会话":"等待微信输入法打开麦克风");
            MarkStage(3,test.Signal,test.Peak<0?"等待系统提供电平":("本轮峰值  "+(test.Peak*100).ToString("0.00")+"%"+(test.Signal?"":"    未检测到明显声音")));
            MarkStage(4,success,success?"通过，已停止并匹配完整标记句":(test.ObservedStop?"收音已停":"尚未确认停止")+"    ·    "+(test.Match?"已匹配标记句":"等待标记句"));
            string next=test.Advice(t);
            if(!preview){
                if(ctl.Status!=Mode.Ready)next="映射未接手。"+state.Text+"。打开「一键准备」检查冲突和设备绑定。";
                else if(!layout.Items[6].Enabled)next="语音键已关闭。请返回按键页，打开语音键的开关。";
                else if(!checkBox.IsKeyboardFocusWithin && !success)next="请先点击白色输入框再用遥控器。";
                else if(!hasWeType && test.Sent==0)next="未检测到微信输入法安装记录。已安装可切换输入法后直接点按，否则请进「一键准备」。";
                else if(testHint!="" && test.Key<0)next="已收到其他按键，请使用遥控器右上角的语音键。";
                else if(test.Key<0 && t>6500)next="尚未收到语音键。按键唤醒，确认蓝牙已配对并在「一键准备」中绑定正确遥控器。";
            }
            advice.Text=next;advice.Foreground=C(success?Green:Blue);
        }
    }
}
