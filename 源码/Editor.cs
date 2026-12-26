using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
namespace MiTap {
    internal sealed class Editor:Design {
        internal readonly Layout Draft;
        readonly int id;
        readonly bool speedOnly,voice;
        readonly Canvas sheet=new Canvas{Width=816,Height=592,Background=C(Back)};
        readonly Canvas choices=new Canvas{Width=602,Height=345};
        readonly string[] sections={"基础按键","自定义动作","打开应用","鼠标动作","组合动作","按住行为","按键速度"};
        readonly Button[] sectionsUI=new Button[7], slots=new Button[3];
        readonly List<string> sequence=new List<string>();
        readonly List<CheckBox> modifiers=new List<CheckBox>();
        readonly List<Button> actionButtons=new List<Button>();
        TextBlock help,sub;
        CheckBox enabled;
        int selected,tab;
        ComboBox main;
        Button capture;
        bool listening;
        Binding Row {get{return Draft.Items[id];}}
        internal Canvas Sheet {get{return sheet;}}
        public static Layout Clone(Layout data) {
            return new Layout{DoubleMs=data.DoubleMs,LongMs=data.LongMs,RepeatMs=data.RepeatMs,
                Items=data.Items.Select(b=>b.Copy()).ToArray()};
        }
        public Editor(Layout settings,int key,int slot) {
            id=key;speedOnly=slot<0;voice=id==6;selected=Math.Max(0,slot);
            Draft=Clone(settings);
            WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
            Title=speedOnly?"按键速度":Layout.Names[id]+"键 · 编辑动作";
            WrapWindow(this,sheet,.79,816,592);
            At(sheet,Symbol(speedOnly?15:id,Blue,27),24,23);
            T(sheet,speedOnly?"按键速度":Layout.Names[id]+"键",63,15,246,40,22,Ink,true);
            if(!speedOnly){
                enabled=At(sheet,new CheckBox{Content="启用此键",IsChecked=Row.Enabled,VerticalContentAlignment=VerticalAlignment.Center},678,24,115,28);
                if(!voice)for(int k=0;k<3;k++){
                    int j=k;
                    slots[j]=Btn(sheet,"",23+259*k,69,250,50,()=>{selected=j;ShowTab(SectionFor(Row.Actions[j]));});
                }
            }
            sub=T(sheet,"",25,66,770,56,14,Muted);
            if(!voice && !speedOnly)sub.Visibility=Visibility.Collapsed;
            if(speedOnly)sub.Text="所有普通键共用这组时间。语音键独立处理，不受双击等待时间影响。";
            Box(sheet,21,137,774,357,"White",13);
            Box(sheet,176,152,1,324,Line,0,"Transparent");
            int row=0;
            for(int t=0;t<sections.Length;t++) {
                if((voice && t!=1)||(speedOnly && t!=6))continue;
                int j=t;
                sectionsUI[j]=Btn(sheet,sections[j],32,151+row*47,132,39,()=>ShowTab(j));
                row++;
            }
            At(sheet,choices,185,142);
            help=T(sheet,"",24,496,771,36,12.2,Muted);
            Btn(sheet,speedOnly?"恢复默认时间":"恢复本键默认",22,536,146,37,Reset);
            Btn(sheet,"取消",557,536,105,37,()=>{DialogResult=false;}).IsCancel=true;
            Btn(sheet,"保存",676,536,118,37,Save,true);
            PreviewKeyDown+=Record;
            Deactivated+=delegate{StopListening();};
            ShowTab(speedOnly?6:voice?1:SectionFor(Row.Actions[selected]));
        }
        int SectionFor(string a) {
            if(a.StartsWith("app:")||a.StartsWith("exe:"))return 2;
            if(a.StartsWith("mouse:"))return 3;
            if(a.StartsWith("seq:"))return 4;
            return Commands.Names.ContainsKey(a)?0:1;
        }
        void StopListening(){
            listening=false;if(capture!=null)capture.Content="录入快捷键";
        }
        void Say(string s,bool warn=false) {
            help.Text=s;help.ToolTip=s;help.Foreground=C(warn?Orange:Muted);
        }
        void Reset(){
            if(speedOnly||tab==6){Draft.DoubleMs=300;Draft.LongMs=550;Draft.RepeatMs=110;ShowTab(6);}
            else {Draft.Items[id]=Layout.Default(id);enabled.IsChecked=true;ShowTab(voice?1:SectionFor(Row.Actions[selected]));}
            Say("已恢复默认值，点保存后生效。");
        }
        void Save(){
            if(!speedOnly)Row.Enabled=enabled.IsChecked==true;
            try{Draft.Validate();DialogResult=true;}catch{Say("请检查动作与按住方式是否兼容。",true);}
        }
        void Choose(string a) {
            if(!Commands.Valid(a)){Say("暂不支持该动作。",true);return;}
            Row.Actions[selected]=a;
            if((Row.Hold==1&&!Row.CanRepeat(0)) || (Row.Hold==2&&!Row.CanRepeat(2)) ||
               (Row.Hold>=3 && !Layout.Direction.Contains(Row.Actions[Row.Hold==3?0:2])))Row.Hold=0;
            if(selected==1 && a!="" && Row.Hold==3)Row.Hold=0;
            if(selected==2 && a!="" && (Row.Hold==1||Row.Hold==3))Row.Hold=0;
            enabled.IsChecked=true;
            RefreshSlot();
            Say("已选择  "+Commands.Label(a)+"。点保存后生效。");
        }
        void RefreshSlot(){
            for(int j=0;j<slots.Length;j++)if(slots[j]!=null){
                var s=new Canvas{Width=232,Height=41};
                T(s,Layout.Gestures[j],7,5,48,32,13,selected==j?Blue:Muted);
                string act=Row.Actions[j];
                T(s,Commands.Label(act),60,5,168,32,14,selected==j?Blue:Ink,true);
                slots[j].Content=s;slots[j].ToolTip=Commands.Label(act);Highlight(slots[j],j==selected);
            }
            if(voice)sub.Text="点按启停    /    当前快捷键    "+(Row.Actions[0]=="voice"?"左 Ctrl + 左 Shift + 左 Win":Row.Actions[0]);
            foreach(var b in actionButtons)Highlight(b,Row.Actions[selected]==(string)b.Tag);
        }
        internal void ShowTab(int index) {
            StopListening();capture=null;tab=index;choices.Children.Clear();actionButtons.Clear();
            for(int i=0;i<7;i++)if(sectionsUI[i]!=null){
                var b=sectionsUI[i];Highlight(b,i==tab);
                if(i!=tab)b.BorderBrush=Brushes.Transparent;
            }
            Say(Layout.Special.Contains(id)?"本机收到独立按键报文后才能执行。退出本工具即可恢复原生按键。":
                "普通键可能同时触发 Windows 原生动作。单击与原生按键相同时，不再额外发送。");
            if(index==0)Basic();
            if(index==1)Custom();
            if(index==2)Apps();
            if(index==3)MouseActions();
            if(index==4)Sequence();
            if(index==5)Hold();
            if(index==6)Speed();
            RefreshSlot();
        }
        void Header(string caption,int y){T(choices,caption,16,y,566,24,13,Muted,true);}
        void Presets(string[] items,int y,int columns=5,int step=37) {
            for(int i=0;i<items.Length;i++) {
                string a=items[i];double width=570.0/columns;
                var btn=Btn(choices,Commands.Label(a),16+(i%columns)*width,y+(i/columns)*step,width-6,step-5,()=>Choose(a));
                btn.Tag=a;btn.ToolTip=Commands.KeysOf(a)!=null?Commands.Label(a)+"   "+a:Commands.Label(a);
                btn.FontSize=12.5;actionButtons.Add(btn);
            }
        }
        void Basic(){
            Header("常用与导航",4);
            Presets(new[]{"","Enter","Back","Escape","Space","Tab","Delete","Home","End","Up","Down","Left","Right","PageUp","PageDown","Ctrl+C","Ctrl+V","Ctrl+X","Ctrl+A","Ctrl+Z","Ctrl+Y","Ctrl+S","Ctrl+F","Ctrl+T"},31,6,35);
            Header("系统与媒体",176);
            Presets(new[]{"Win+D","Win+Down","Win+E","Win+Shift+S","Win+V","Alt+Tab","Alt+Left","Alt+Right","Ctrl+W","Ctrl+Shift+Escape","VolumeUp","VolumeDown","VolumeMute","MediaPlayPause","MediaPreviousTrack","MediaNextTrack","MediaStop","voice"},203,5,34);
        }
        static string[] KeyList() {
            return new[]{"无主键","Enter","Escape","Tab","Back","Space","Delete","Insert","Home","End","PageUp","PageDown","Up","Down","Left","Right","PrintScreen","Apps"}
                .Concat(Enumerable.Range(0,26).Select(i=>((char)(65+i)).ToString()))
                .Concat(Enumerable.Range(0,10).Select(i=>"D"+i))
                .Concat(Enumerable.Range(1,24).Select(i=>"F"+i))
                .Concat(new[]{"Oemtilde","OemMinus","Oemplus","Oemcomma","OemPeriod","OemQuestion","OemSemicolon","OemQuotes","OemOpenBrackets","OemCloseBrackets","OemPipe"}).ToArray();
        }
        void Custom(){
            Header(voice?"微信输入法的启停组合键":"选择修饰键和主键，或录入键盘快捷键",9);
            modifiers.Clear();
            string action=Row.Actions[selected]=="voice"?"Ctrl+Shift+Win":Row.Actions[selected];
            var parts=action.Split('+');
            for(int i=0;i<4;i++){
                string m=Commands.Mods[i];
                var check=At(choices,new CheckBox{Content=m,FontSize=15,IsChecked=parts.Contains(m),
                    VerticalContentAlignment=VerticalAlignment.Center},21+128*i,54,110,34);
                modifiers.Add(check);
            }
            T(choices,"主键",18,109,71,36,14,Muted);
            main=At(choices,new ComboBox{ItemsSource=KeyList(),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,MaxDropDownHeight=224},79,108,174,37);
            main.SelectedItem=parts.Last();if(main.SelectedIndex<0)main.SelectedIndex=0;
            capture=Btn(choices,"录入快捷键",264,108,147,37,()=>{
                listening=true;capture.Content="按下快捷键…";capture.Focus();Say("只在此窗口接收。Esc 取消。系统组合键请用上方复选框选择。");
            });
            Btn(choices,"使用此组合",424,108,155,37,UseCustom,true);
            Box(choices,17,170,560,1,Line,0,"Transparent");
            Header("快捷选择",190);
            var options=voice?new[]{"voice","Ctrl+Win","Ctrl+Shift+Space"}:new[]{"Ctrl+Alt+M","Ctrl+Enter","Win+Down","Alt+F4"};
            for(int i=0;i<options.Length;i++){
                string value=options[i];
                string name=value=="voice"?"Ctrl + Shift + Win":value;
                var b=Btn(choices,name,17+i*(563/options.Length),222,555/options.Length-4,38,()=>{Choose(value);ShowTab(1);});
                b.FontSize=13;b.Tag=value;actionButtons.Add(b);
            }
            T(choices,"仅修饰键组合选「无主键」。单独的 F5 由小米语音键使用。",18,279,563,37,13,Muted);
            Say(voice?"这里仅更改发送的快捷键，请与微信输入法设置保持一致。":"点「使用此组合」后再保存。系统保留的快捷键建议手动选择。");
        }
        void UseCustom(){
            StopListening();var parts=modifiers.Where(x=>x.IsChecked==true).Select(x=>(string)x.Content).ToList();
            if(main.SelectedIndex>0)parts.Add((string)main.SelectedItem);
            string a=String.Join("+",parts);
            if(Commands.KeysOf(a)==null){Say("请选择一个有效主键，或至少两枚修饰键。",true);return;}
            Choose(a=="Ctrl+Shift+Win"?"voice":a);
        }
        void Record(object sender,KeyEventArgs e) {
            if(!listening)return;
            e.Handled=true;
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(key==Key.Escape){StopListening();Say("已取消录入。");return;}
            if(key==Key.LeftShift || key==Key.RightShift || key==Key.LeftCtrl ||key==Key.RightCtrl||key==Key.LeftAlt||key==Key.RightAlt||key==Key.LWin||key==Key.RWin)return;
            var mods=Keyboard.Modifiers;
            var flags=new[]{ModifierKeys.Control,ModifierKeys.Shift,ModifierKeys.Alt,ModifierKeys.Windows};
            for(int j=0;j<4;j++)modifiers[j].IsChecked=(mods&flags[j])!=0;
            string k=((System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key)).ToString();
            if(k=="Return")k="Enter";if(k=="Next")k="PageDown";if(k=="Prior")k="PageUp";
            main.SelectedItem=k;
            if(main.SelectedIndex<0){StopListening();Say("这个主键无法录入，请在列表中选择。",true);return;}
            UseCustom();
        }
        void Apps(){
            Header("打开应用",8);
            Presets(Commands.Names.Keys.Where(x=>x.StartsWith("app:")).ToArray(),46,3,48);
            Header("本机程序",207);
            Btn(choices,"选择 .exe 文件",17,245,180,40,()=>{
                var pick=new OpenFileDialog{Title="选择本机程序",Filter="Windows 可执行程序|*.exe",CheckFileExists=true,Multiselect=false};
                if(pick.ShowDialog(this)==true)Choose("exe:"+pick.FileName);
            });
            var txt=T(choices,Row.Actions[selected].StartsWith("exe:")?Row.Actions[selected].Substring(4):"仅打开所选程序，不附带命令行参数。",213,244,362,43,13,Muted);
            txt.ToolTip=txt.Text;
        }
        void MouseActions(){
            Header("在当前鼠标位置执行",10);
            Presets(Commands.Names.Keys.Where(s=>s.StartsWith("mouse:")).ToArray(),53,3,52);
            T(choices,"滚轮和点击可在「按住行为」中开启连发。",16,234,550,46,14,Muted);
        }
        void Sequence(){
            sequence.Clear();var current=Row.Actions[selected];
            if(current.StartsWith("seq:"))sequence.AddRange(current.Substring(4).Split('|'));
            Header("依次执行 2 到 5 个快捷键，每步间隔 100 毫秒",8);
            var preview=Box(choices,15,46,564,68,Sky,9,"Transparent");
            var list=Txt("",15,Blue,true);list.Margin=new Thickness(14,0,14,0);list.TextWrapping=TextWrapping.Wrap;preview.Child=list;
            Action refresh=()=>list.Text=sequence.Count==0?"从下方添加动作":String.Join("   →   ",sequence.Select(Commands.Label));
            refresh();
            var opts=Commands.Names.Keys.Where(x=>x!="voice" && Commands.KeysOf(x)!=null).ToList();
            opts.AddRange(Draft.Items.SelectMany(x=>x.Actions).Where(x=>x!="voice"&&Commands.KeysOf(x)!=null&&!opts.Contains(x)).Distinct());
            var pick=At(choices,new ComboBox{ItemsSource=opts.Select(x=>Commands.Label(x)+"    "+x).ToArray(),SelectedIndex=0,MaxDropDownHeight=180,
                VerticalContentAlignment=VerticalAlignment.Center},16,136,261,37);
            Btn(choices,"添加",284,136,87,37,()=>{if(sequence.Count<5 && pick.SelectedIndex>=0)sequence.Add(opts[pick.SelectedIndex]);refresh();});
            Btn(choices,"撤回一步",379,136,100,37,()=>{if(sequence.Count>0)sequence.RemoveAt(sequence.Count-1);refresh();});
            Btn(choices,"清空",487,136,92,37,()=>{sequence.Clear();refresh();});
            T(choices,"可选择基础动作和已设置的自定义按键。窗口切换时停止后续步骤。",17,196,561,36,13,Muted);
            Btn(choices,"使用组合动作",17,250,180,40,()=>{if(sequence.Count>=2)Choose("seq:"+String.Join("|",sequence));else Say("组合动作至少需要两步。",true);},true);
        }
        void Hold(){
            string[] notes={"按常规单击、双击、长按规则执行","按住约 350 毫秒后重复单击动作","达到长按时间后重复长按动作","按下方向键直至松手","达到长按时间后保持方向键"};
            for(int i=0;i<5;i++){
                int j=i;
                var btn=Btn(choices,Layout.Holds[i],16,12+i*61,174,45,()=>{Row.Hold=j;ShowTab(5);});
                Highlight(btn,Row.Hold==j);
                bool ok=i==0 || (i==1&&Row.CanRepeat(0) && Row.Actions[2]=="") ||
                    (i==2&&Row.CanRepeat(2)) || (i==3&&Layout.Direction.Contains(Row.Actions[0]) && Row.Actions[1]=="" && Row.Actions[2]=="") ||
                    (i==4&&Layout.Direction.Contains(Row.Actions[2]));
                btn.IsEnabled=ok;
                T(choices,notes[i],210,13+i*61,369,43,13,ok?Ink:Muted);
            }
            Say("连发单击需清空长按动作。按住单击方向需清空双击和长按。听写、打开应用和组合动作不连发。");
        }
        void Speed(){
            string[] names={"双击等待","长按判定","连发间隔"};
            int[] val={Draft.DoubleMs,Draft.LongMs,Draft.RepeatMs},lo={160,350,60},hi={600,1200,450};
            for(int i=0;i<3;i++){
                int j=i,y=23+101*i;
                T(choices,names[i],18,y,180,30,15,Ink,true);
                var readout=T(choices,val[i]+" 毫秒",449,y,125,30,14,Blue,true,true);
                var slider=At(choices,new Slider{Minimum=lo[i],Maximum=hi[i],TickFrequency=10,IsSnapToTickEnabled=true,
                    SmallChange=10,LargeChange=50,Value=val[i]},19,y+40,544,37);
                slider.ValueChanged+=delegate{
                    int v=(int)slider.Value;readout.Text=v+" 毫秒";
                    if(j==0)Draft.DoubleMs=v;else if(j==1)Draft.LongMs=v;else Draft.RepeatMs=v;
                };
            }
            Say("仅配置了双击的普通键需要等待。语音键不经过这三个计时器。");
        }
    }
}
