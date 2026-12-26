using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
namespace MiTap {
    // This window consumes the test shortcuts, without reading or writing clipboard data.
    internal sealed class SwitchCheck:Design {
        readonly int[] ids={1,9,10,11,2,7,3};
        readonly string[] labels={"向上","向下","＋   复制","−    粘贴","向左","向右","返回"};
        readonly string[] actions={"↑","↓","Ctrl + C","Ctrl + V","←","→","退格"};
        readonly int[] press=new int[7],release=new int[7],received=new int[7];
        readonly TextBlock[] edges=new TextBlock[7],front=new TextBlock[7];
        readonly ExtraKeys extra;
        readonly Func<bool> ready;
        readonly TextBlock hint,summary,step;
        readonly Button toggle;
        internal readonly Canvas Sheet=new Canvas{Width=480,Height=590,Background=C(Back)};
        internal SwitchCheck(ExtraKeys e,Action action,Func<bool> active){
            extra=e;ready=active;Title="猫猫听写 · 按键自检";
            Topmost=true;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=true;
            WindowStartupLocation=WindowStartupLocation.Manual;
            WrapWindow(this,Sheet,.76,480,590);
            Left=Math.Max(SystemParameters.WorkArea.Left,SystemParameters.WorkArea.Right-Width-16);
            Top=SystemParameters.WorkArea.Top+8;
            var p=Sheet;
            T(p,"按键自检",21,12,230,37,21,Ink,true);
            toggle=Btn(p,"开启增强",336,15,124,35,action,true);toggle.FontSize=13.5;
            toggle.Focusable=false;
            hint=T(p,"",22,51,438,29,13.4,Blue,true);
            AutomationProperties.SetAutomationId(hint,"KeyState");
            Box(p,20,87,440,90,"#E6EFF8",10,"Transparent");
            T(p,"在「连接」可配置一次授权。蓝牙诊断可能短暂接触",32,95,420,23,12.8,Ink);
            T(p,"其他设备的事件。仅识别绑定遥控器的加减键和返回键，",32,120,420,23,12.8,Ink);
            T(p,"不保存或上传原始数据，不更改系统日志设置。",32,145,420,23,12.8,Ink);
            step=T(p,"",22,185,441,35,14.2,Ink,true);
            Box(p,20,225,440,268);
            T(p,"按键",36,230,106,31,12.5,Muted,true);
            T(p,"按下 / 松开",162,230,107,31,12.5,Muted,true);
            T(p,"前台收到的动作",292,230,155,31,12.5,Muted,true);
            for(int i=0;i<ids.Length;i++){
                int y=261+i*32;
                Box(p,36,y,405,1,Line,0,"Transparent");
                T(p,labels[i],36,y,112,31,13.4,Ink,true);
                edges[i]=T(p,"等待",162,y,114,31,13.3,Muted);
                front[i]=T(p,"—",292,y,152,31,13.3,Muted);
                AutomationProperties.SetAutomationId(edges[i],"Edge"+ids[i]);
                AutomationProperties.SetAutomationId(front[i],"Action"+ids[i]);
            }
            summary=T(p,"",22,498,440,29,12.8,Muted);
            T(p,"仅核对动作，不读取剪贴板。",22,534,220,36,12,Muted);
            var clear=Btn(p,"清零",248,535,85,35,()=>{foreach(var a in new[]{press,release,received})Array.Clear(a,0,a.Length);RefreshRows();});
            var close=Btn(p,"完成",345,535,114,35,Close,true);
            clear.Focusable=close.Focusable=false;
            PreviewKeyDown+=OnKey;
            Activated+=delegate{UpdateState();};
            Deactivated+=delegate{UpdateState();};
            RefreshRows();UpdateState();
        }
        internal void UpdateState(){
            bool active=extra!=null && extra.Active,ok=ready();
            toggle.Content=active?"增强已开":"开启增强";
            toggle.ToolTip=active?"增强已开启。点击可关闭。":"点击开启增强";
            Highlight(toggle,active);
            toggle.IsEnabled=active || ok;
            hint.Text=!ok?"映射未就绪，请先查看主窗口":extra==null?"增强按键未开启":extra.Hint;
            hint.Foreground=C(active && extra.Bound?Green:ok?Blue:Orange);
            step.Text=!IsActive&&IsVisible?"请点一下这个窗口，让它保持在前台。":
                active && !extra.Bound?"轻按方向键唤醒，等待核对遥控器。":
                active?"依次轻按 ↑、↓、＋、− ，各一次，松开后看计数。":"轻按方向键。加减键未响应时，点右上角「开启增强」。";
        }
        void OnKey(object sender,KeyEventArgs e){
            int i=-1;
            var mods=Keyboard.Modifiers;
            if(mods==ModifierKeys.Control){
                if(e.Key==Key.C)i=2;
                if(e.Key==Key.V)i=3;
            }else if(mods==ModifierKeys.None){
                switch(e.Key){
                    case Key.Up:i=0;break;
                    case Key.Down:i=1;break;
                    case Key.Left:i=4;break;
                    case Key.Right:i=5;break;
                    case Key.Back:i=6;break;
                    case Key.Escape:e.Handled=true;Close();return;
                }
            }
            if(i>=0 && IsActive){e.Handled=true;if(!e.IsRepeat){received[i]++;RefreshRows();}}
        }
        internal void Seen(int id,bool down){
            if(!IsActive)return;
            int i=Array.IndexOf(ids,id);if(i<0)return;
            if(down)press[i]++;else release[i]++;
            RefreshRows();
        }
        bool Match(int i){return press[i]>0 && press[i]==release[i] && press[i]==received[i];}
        internal string Summary(){
            return "按键自检   "+String.Join("    ",Enumerable.Range(0,7).Select(i=>labels[i].Split(' ')[0]+" "+press[i]+"/"+release[i]+"/"+received[i]));
        }
        void RefreshRows(){
            for(int i=0;i<7;i++){
                edges[i].Text=press[i]+release[i]==0?"等待":press[i]+" / "+release[i];
                edges[i].Foreground=C(press[i]==0?Muted:release[i]==press[i]?Green:Orange);
                front[i].Text=received[i]==0?"—":actions[i]+"   × "+received[i];
                front[i].Foreground=C(Match(i)?Green:received[i]==0?Muted:Orange);
            }
            bool ok=Enumerable.Range(0,4).All(Match);
            summary.Text=ok?"上下键和复制、粘贴均已在本窗口收到，次数一致。":
                "轻点一次时，按下、松开和前台动作应各增加一次。";
            summary.Foreground=C(ok?Green:Muted);
        }
    }
}
