using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Linq;
namespace MiTap {
    internal sealed partial class Dashboard:Design {
        readonly Dictionary<int,Border> cards=new Dictionary<int,Border>();
        readonly Dictionary<int,Border> keys=new Dictionary<int,Border>();
        readonly Dictionary<int,Path> wires=new Dictionary<int,Path>();
        readonly Dictionary<int,Polygon> tips=new Dictionary<int,Polygon>();
        readonly Dictionary<int,DateTime> recent=new Dictionary<int,DateTime>();
        // 新产品图分辨率 887 × 1774，按实际图中每个键的中心做命中区域。
        static readonly int[] px={335,443,311,355,355,355,550,574,443,443,529,529,529};
        static readonly int[] py={181,305,434,686,840,992,181,434,434,565,686,840,992};
        const double cx=645,top=149,scale=523.0/1670;
        int hover=-1;
        internal static Point Anchor(int i){return new Point(cx+(px[i]-443.5)*scale,top+(py[i]-75)*scale);}
        void Paint(int i) {
            if(!cards.ContainsKey(i))return;
            bool live=recent.ContainsKey(i) && recent[i]>DateTime.UtcNow;
            bool active=i==hover || live;
            string col=live?"#EB8736":Blue;
            cards[i].BorderBrush=C(active?col:"Transparent");
            cards[i].Background=C(live?"#FFF2DF":active?"#ECFAF5":i==6?"#E6F8F1":"Transparent");
            wires[i].Stroke=C(col);wires[i].StrokeThickness=1.7;
            wires[i].Opacity=active?.90:0;
            tips[i].Fill=C(col);tips[i].Visibility=active?Visibility.Visible:Visibility.Hidden;
            keys[i].BorderBrush=C(active?"#F88737":"Transparent");
            keys[i].Background=C(active?"#26FFA041":"Transparent");
        }
        void Hover(int i) {
            int last=hover;hover=i;if(last>=0)Paint(last);if(i>=0)Paint(i);
        }
        void Touch(UIElement c,int i,int slot) {
            c.MouseEnter+=delegate{Hover(i);};
            c.MouseLeave+=delegate{if(hover==i)Hover(-1);};
            c.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;Edit(i,slot);};
        }
        static int RowY(int i){return i<6?126+i*97:117+(i-6)*84;}
        void DrawMap() {
            var p=board;
            p.Children.Clear();cards.Clear();keys.Clear();wires.Clear();tips.Clear();hover=-1;
            var backdrop=Box(p,542,120,206,575,"#DEEFE7",103,"Transparent");
            backdrop.Background=Gradient("#DCF3EA","#FCEEDC",false);
            Box(p,550,129,190,557,"Transparent",95,"#C0FFFFFF");
            foreach(int x in new[]{171,783}){
                var panel=Box(p,x,106,336,603,"White",21,Line);Shadow(panel,13,4,.04);
            }
            At(p,Symbol(6,Green,18),636,125);
            RemotePhoto(p,cx,top,523);
            for(int i=0;i<13;i++) {
                bool left=i<6; var a=Anchor(i);
                double x=left?503:787, y=RowY(i)+37, sign=left?1:-1;
                double end=a.X-sign*(i==8?5:8);
                string curve=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M{0} {1} C{2} {1} {3} {4} {5} {4}",x,y,x+sign*47,cx-sign*94,a.Y,end);
                wires[i]=PathOn(p,curve,"#B3BBCB",1.1);wires[i].Opacity=0.78;
                var triangle=new Polygon{Points=new PointCollection {new Point(x-sign*6,y),new Point(x+sign*1,y-4),new Point(x+sign*1,y+4)},
                    Fill=C("#B3BBCB"),IsHitTestVisible=false};
                p.Children.Add(triangle);tips[i]=triangle;
                double r=i==6||i==0?16:i==8?25:(i==1||i==2||i==7||i==9)?14:21;
                var hit=Box(p,a.X-r,a.Y-r,r*2,r*2,"Transparent",(int)r,"Transparent");
                hit.BorderThickness=new Thickness(2.2);hit.Cursor=Cursors.Hand;hit.ToolTip=KeyName(i)+"  ·  编辑动作";
                keys[i]=hit;Touch(hit,i,0);
            }
            for(int i=0;i<13;i++)Card(i,i<6?179:791,RowY(i));
        }
        static string KeyName(int i){
            if(i==10 || i==11)return Layout.Names[i];
            return i==12?"TV 键":Layout.Names[i]+"键";
        }
        static string Display(string act){
            if(act=="Back")return "Backspace";
            if(act=="Enter")return "Enter";
            if(act=="" || Layout.Direction.Contains(act))return Commands.Label(act);
            if(act=="Win+Down")return "Win + ↓";
            if(act=="Ctrl+Alt+M")return "Ctrl + Alt + M";
            if(act.Contains("+") && act.Length<10)return act.Replace("+"," + ");
            return Commands.Label(act);
        }
        void Card(int i,int x,int y) {
            var b=layout.Items[i];
            if(i!=0 && i!=6 && i!=7)Box(board,x+10,y-(i<6?11:5),300,1,"#E8F0ED",0,"Transparent");
            var card=Box(board,x,y,320,75,"White",13,"Transparent");
            cards[i]=card;
            var inner=new Canvas{Width=318,Height=73};
            card.Child=inner;card.Cursor=Cursors.Hand;Touch(card,i,0);
            bool selected=i==6;
            bool special=Layout.Special.Contains(i);
            string bg=!b.Enabled?"#F0F2F3":selected?Blue:special?"#FFF0DB":"#E9F5F1";
            string fg=!b.Enabled?Muted:selected?"White":special?"#AD6119":Blue;
            Box(inner,10,10,32,32,bg,11,"Transparent");
            At(inner,Symbol(i,fg,18),17,17);
            T(inner,KeyName(i),51,5,102,26,14.5,Ink,true);
            string tag=selected?"点按启停":special?(seen[i]?"已收到":"增强按键"):b.Hold!=0?"按住连发":"";
            if(tag!=""){
                var lab=T(inner,tag,148,5,111,23,11.6,seen[i]?Green:Muted,false);
                lab.TextAlignment=TextAlignment.Right;
                lab.ToolTip=special?"在左侧开启增强按键，查看连接状态。":"点选编辑按键";
            }
            var toggle=Btn(inner,"",266,2,44,29,()=>Flip(i));
            toggle.Content=Switch(b.Enabled);toggle.Background=Brushes.Transparent;toggle.Padding=new Thickness(0);
            toggle.ToolTip=b.Enabled?"暂停这个键的映射":"启用这个键";
            toggle.BorderBrush=Brushes.Transparent;
            if(selected) {
                T(inner,b.Enabled?"微信听写":"听写已关闭",51,33,94,28,13.4,Blue,true);
                T(inner,b.Actions[0]=="voice"?"Ctrl + Shift + Win":Display(b.Actions[0]),144,33,165,28,13.4,Ink,true);
            }else for(int k=0;k<3;k++){
                int j=k;string act=b.Actions[j];
                var cell=Box(inner,47+j*87,31,84,39,"Transparent",7,"Transparent");
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var name=Txt(Layout.Gestures[j],10.8,Muted);
                string label=act==""?"＋":Commands.Names.ContainsKey(act)?Commands.Label(act):Display(act);
                var value=Txt(label,label.Length>7?11.3:12.9,act==""?"#83A29B":b.Enabled?Blue:Muted,act!="");
                name.TextAlignment=value.TextAlignment=TextAlignment.Center;
                stack.Children.Add(name);stack.Children.Add(value);cell.Child=stack;
                cell.ToolTip=Layout.Gestures[j]+"  ·  "+(act==""?"添加动作":Commands.Label(act))+(act!="" && Commands.KeysOf(act)!=null?"   "+act:"");
                cell.MouseEnter+=delegate{cell.Background=C("#D8F2E9");};cell.MouseLeave+=delegate{cell.Background=Brushes.Transparent;};
                cell.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;Edit(i,j);};
            }
            Paint(i);
        }
    }
}
