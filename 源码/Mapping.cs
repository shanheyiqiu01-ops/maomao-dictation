using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace MiTap {
    public sealed class Binding {
        public bool Enabled=true;
        public string[] Actions = {"","",""};
        public int Hold;
        public Binding() {}
        public Binding(string single,string longer,int hold) {Actions[0]=single;Actions[2]=longer;Hold=hold;}
        public Binding Copy(){return new Binding{Enabled=Enabled,Hold=Hold,Actions=(string[])Actions.Clone()};}
        public bool HasLong { get { return Actions[2]!="" || Hold!=0; } }
        public bool CanRepeat(int i) {
            string a=Actions[i];
            return a!="" && a!="voice" && !a.StartsWith("app:") && !a.StartsWith("exe:") && !a.StartsWith("seq:");
        }
    }
    public sealed class Layout {
        public static readonly string[] Names={"电源","向上","向左","返回","主页","菜单","语音","向右","确定","向下","音量 +","音量 −","电视"};
        public static readonly string[] Defaults={"app:chatgpt","Up","Left","Back","Win+D","Ctrl+Alt+M","voice","Right","Enter","Down","Ctrl+C","Ctrl+V","Win+Down"};
        public static readonly string[] Native={"Sleep","Up","Left","BrowserBack","Home","Apps","","Right","Enter","Down","VolumeUp","VolumeDown","Oemtilde"};
        public static readonly string[] Gestures={"单击","双击","长按"};
        public static readonly string[] Holds={"执行一次","重复单击动作","重复长按动作","按住单击方向","长按后保持方向"};
        public static readonly string[] Direction={"Left","Right","Up","Down"};
        public static readonly int[] Special={3,10,11};
        public int DoubleMs=300,LongMs=550,RepeatMs=110;
        public Binding[] Items=Enumerable.Range(0,13).Select(Default).ToArray();
        public static Binding Default(int id) {
            string single = Defaults[id];
            return new Binding(single,id==9?"Down":id==10?"Up":"",id==3?1:0);
        }
        public static int KeyId(ushort vk,ushort scan,ushort flags) {
            if(vk==0xff) switch(scan){case 0x5e:return 0;case 0x6a:return 3;case 0x30:return 10;case 0x2e:return 11;}
            switch(vk) {
                case 0x5f:return 0;case 0x26:return 1;case 0x25:return 2;case 0xa6:return 3;
                case 0x24:return 4;case 0x5d:return 5;case 0x74:return 6;case 0x27:return 7;
                case 0x0d:return 8;case 0x28:return 9;case 0xaf:return 10;case 0xae:return 11;case 0xc0:return 12;
                default:return -1;
            }
        }
        public static int Usage(int usage) {
            switch(usage) {
                case 0x66:return 0;case 0x52:return 1;case 0x50:return 2;case 0xf1:return 3;
                case 0x4a:return 4;case 0x65:return 5;case 0x4f:return 7;case 0x28:return 8;
                case 0x51:return 9;case 0x80:return 10;case 0x81:return 11;case 0x35:return 12;
                default:return -1;
            }
        }
        public void Validate() {
            if(Items==null || Items.Length!=13 || DoubleMs<160 || DoubleMs>600 ||
                LongMs<350 || LongMs>1200 || RepeatMs<60 || RepeatMs>450) throw new InvalidDataException();
            for(int i=0;i<13;i++) {
                Binding b=Items[i];
                if(b==null || b.Actions==null || b.Actions.Length!=3 || b.Hold<0 || b.Hold>4 ||
                    b.Actions.Any(x=>!Commands.Valid(x))) throw new InvalidDataException();
                if(i==6 && (b.Hold!=0 || b.Actions[1]!="" || b.Actions[2]!="" ||
                    (b.Actions[0]!="voice" && Commands.KeysOf(b.Actions[0])==null)))throw new InvalidDataException();
                if((b.Hold==1&&!b.CanRepeat(0))||(b.Hold==2&&!b.CanRepeat(2))||
                    (b.Hold>2 && !Direction.Contains(b.Actions[b.Hold==3?0:2])))throw new InvalidDataException();
            }
        }
        public static string FileName { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiTapRC003","buttons-v3.json");} }
        public static string Current {get {string old=Path.Combine(Path.GetDirectoryName(FileName),"buttons-v2.json");return !File.Exists(FileName)&&File.Exists(old)?old:FileName;}}
        public static Layout Read(string file) {
            if(!File.Exists(file))return new Layout();
            if(new FileInfo(file).Length>100000)throw new InvalidDataException();
            var map = new JavaScriptSerializer().Deserialize<Layout>(File.ReadAllText(file));
            map.Validate();return map;
        }
        public void Save(string file) {
            Validate();Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp=file+".new";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this));
            if(File.Exists(file))File.Replace(temp,file,file+".bak",true);else File.Move(temp,file);
        }
    }
    internal static class Commands {
        internal static readonly Dictionary<string,string> Names=new Dictionary<string,string> {
            {"","不执行"},{"voice","微信听写"},{"Return","回车"},{"Enter","回车"},{"Back","退格"},{"Tab","Tab"},{"Space","空格"},
            {"Escape","Esc"},{"Delete","删除"},{"Home","Home"},{"End","End"},{"PageUp","Page Up"},{"PageDown","Page Down"},
            {"Up","↑"},{"Down","↓"},{"Left","←"},{"Right","→"},{"Ctrl+C","复制"},{"Ctrl+V","粘贴"},{"Ctrl+X","剪切"},{"Ctrl+A","全选"},
            {"Ctrl+Z","撤销"},{"Ctrl+Y","重做"},{"Ctrl+S","保存"},{"Ctrl+F","查找"},{"Ctrl+T","新标签页"},{"Ctrl+W","关闭标签页"},
            {"Win+D","显示桌面"},{"Win+Down","缩小窗口"},{"Win+E","资源管理器"},{"Win+Shift+S","截图"},{"Win+V","剪贴板"},
            {"Alt+Tab","切换窗口"},{"Alt+Left","后退"},{"Alt+Right","前进"},{"Ctrl+Shift+Escape","任务管理器"},
            {"VolumeUp","提高音量"},{"VolumeDown","降低音量"},{"VolumeMute","静音"},{"MediaPlayPause","播放 / 暂停"},
            {"MediaPreviousTrack","上一首"},{"MediaNextTrack","下一首"},{"MediaStop","停止播放"},
            {"mouse:left","鼠标左键"},{"mouse:right","鼠标右键"},{"mouse:middle","鼠标中键"},{"mouse:double","双击左键"},
            {"mouse:up","滚轮向上"},{"mouse:down","滚轮向下"},{"mouse:back","鼠标后退"},{"mouse:forward","鼠标前进"},
            {"app:chatgpt","ChatGPT"},{"app:notepad","记事本"},{"app:calc","计算器"},{"app:explorer","文件资源管理器"},
            {"app:paint","画图"},{"app:edge","Edge"},{"app:settings","系统设置"}
        };
        internal static readonly string[] Mods={"Ctrl","Shift","Alt","Win"};
        internal static readonly int[] ModCodes={162,160,164,91};
        internal static string Label(string s) {
            if(Names.ContainsKey(s))return Names[s];
            if(s.StartsWith("exe:"))return Path.GetFileNameWithoutExtension(s.Substring(4));
            if(s.StartsWith("seq:"))return String.Join(" → ",s.Substring(4).Split('|').Select(Label));
            return s;
        }
        internal static ushort[] KeysOf(string s) {
            if(String.IsNullOrEmpty(s))return null;
            if(s=="voice")return new ushort[]{162,160,91};
            string[] parts=s.Split('+');
            if(parts.Length>5)return null;
            List<ushort> keys=new List<ushort>();
            for(int i=0;i<parts.Length;i++) {
                int mod=Array.IndexOf(Mods,parts[i]);
                if(mod>=0) {
                    ushort v=(ushort)ModCodes[mod]; if(keys.Contains(v))return null;
                    keys.Add(v);
                } else {
                    Keys k;
                    if(i!=parts.Length-1 || !Enum.IsDefined(typeof(Keys),parts[i]) || !Enum.TryParse(parts[i],out k)
                        ||(int)k<8 || (int)k>254 || k==Keys.Sleep || k==Keys.LWin || k==Keys.RWin ||
                        k==Keys.ControlKey || k==Keys.Menu || k==Keys.ShiftKey || ((int)k>=160 && (int)k<=165))return null;
                    if(k==Keys.F5 && parts.Length==1)return null;
                    keys.Add((ushort)k);
                }
            }
            return keys.Count==1 && Mods.Contains(parts[0])?null:keys.ToArray();
        }
        internal static bool Valid(string s) {
            if(s==null || s.Length>1024)return false;
            if(Names.ContainsKey(s))return true;
            if(s.StartsWith("exe:")) {
                string f=s.Substring(4);
                return f.Length>6 && Char.IsLetter(f[0]) && f[1]==':' && f[2]=='\\' && f.IndexOfAny(Path.GetInvalidPathChars())<0
                    && String.Equals(Path.GetExtension(f),".exe",StringComparison.OrdinalIgnoreCase);
            }
            if(s.StartsWith("seq:")){
                var parts=s.Substring(4).Split('|');
                return parts.Length>=2 && parts.Length<=5 && parts.All(p=>p!="voice" && KeysOf(p)!=null);
            }
            return KeysOf(s)!=null;
        }
    }
}
