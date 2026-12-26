using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Windows.Media.Effects;

namespace MiTap {
    internal abstract class Design : Window {
        internal const string Ink="#193E40", Muted="#567370", Blue="#007C70", Sky="#DDF5EE", Back="#F3F8F6", Line="#DCEAE5", Orange="#A95A14", Green="#087D59";
        internal static SolidColorBrush C(string value) {
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));brush.Freeze();return brush;
        }
        internal static LinearGradientBrush Gradient(string start,string end,bool horizontal) {
            return new LinearGradientBrush(C(start).Color,C(end).Color,horizontal?0:90);
        }
        static ControlTemplate style;
        protected Design() {
            FontFamily=new FontFamily("Microsoft YaHei UI, Segoe UI");FontSize=14;
            Foreground=C(Ink);Background=C(Back);Icon=Badge.Draw(false,true);
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
            if(style==null)style=(ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><Border x:Name='box' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='7' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.83'/><Setter TargetName='box' Property='BorderBrush' Value='#719CF1'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='box' Property='BorderBrush' Value='#326CDF'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='box' Property='Opacity' Value='0.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='box' Property='Opacity' Value='0.44'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        }
        internal static T At<T>(Canvas c,T obj,double x,double y,double w=-1,double h=-1) where T:FrameworkElement {
            Canvas.SetLeft(obj,x);Canvas.SetTop(obj,y);
            if(w>=0)obj.Width=w;if(h>=0)obj.Height=h;
            c.Children.Add(obj);return obj;
        }
        internal static TextBlock Txt(string text,double size=14,string color=Ink,bool bold=false) {
            return new TextBlock{Text=text,FontSize=size,Foreground=C(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis};
        }
        internal static TextBlock T(Canvas canvas,string text,double x,double y,double w,double h,double size=14,string color=Ink,bool bold=false, bool center=false) {
            var t=At(canvas,Txt(text,size,color,bold),x,y,w,h);
            t.TextAlignment=center?TextAlignment.Center:TextAlignment.Left;
            t.Padding=new Thickness(0,Math.Max(0,(h-size*1.43)/2),0,0);return t;
        }
        internal static Border Box(Canvas canvas,double x,double y,double w,double h,string bg="White",int r=14,string edge=Line){
            return At(canvas,new Border{Background=C(bg),CornerRadius=new CornerRadius(r),BorderThickness=new Thickness(edge=="Transparent"?0:1),BorderBrush=C(edge)},x,y,w,h);
        }
        internal static Button B(string text,Action act,bool primary=false) {
            var b=new Button{Content=text,Template=style,Cursor=Cursors.Hand,Padding=new Thickness(6,1,6,1),BorderThickness=new Thickness(1),
                FontWeight=FontWeights.SemiBold,Background=C(primary?Blue:"White"),BorderBrush=C(primary?Blue:Line),Foreground=C(primary?"White":Ink)};
            if(act!=null)b.Click+=delegate{act();};return b;
        }
        internal static Button Btn(Canvas c,string title,double x,double y,double w,double h,Action f,bool primary=false) {
            return At(c,B(title,f,primary),x,y,w,h);
        }
        internal static void Highlight(Button b,bool chosen) {
            b.Foreground=C(chosen?Blue:Ink);b.BorderBrush=C(chosen?"#91CFC1":Line);b.Background=C(chosen?Sky:"White");
            b.FontWeight=chosen?FontWeights.Bold:FontWeights.Normal;
        }
        internal static void Shadow(UIElement control,int softness=12,double depth=3,double alpha=0.1) {
            control.Effect=new DropShadowEffect{BlurRadius=softness,ShadowDepth=depth,Direction=270,Color=C("#132A48").Color,Opacity=alpha};
        }
        internal static Path PathOn(Canvas c,string data,string color,double stroke=1.6) {
            var p=new Path{Data=Geometry.Parse(data),Stroke=C(color),StrokeThickness=stroke,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round, IsHitTestVisible=false};c.Children.Add(p);return p;
        }
        internal static Canvas Symbol(int id,string color,double dimension) {
            string[] lines={
                "M12 2 L12 11 M6 5 A9 9 0 1 0 18 5",
                "M5 15 L12 8 L19 15","M15 5 L8 12 L15 19",
                "M9 4 L3 10 9 16 M4 10 L15 10 A5 5 0 0 1 15 20 L11 20",
                "M3 11 L12 3 21 11 M5 10 L5 20 10 20 10 14 14 14 14 20 19 20 19 10",
                "M4 6 L20 6 M4 12 L20 12 M4 18 L20 18",
                "M8 6 A4 4 0 0 1 16 6 L16 11 A4 4 0 0 1 8 11 Z M5 11 A7 7 0 0 0 19 11 M12 18 L12 22 M9 22 L15 22",
                "M9 5 L16 12 L9 19","M4 12 A8 8 0 1 0 20 12 A8 8 0 1 0 4 12 M8 12 L11 15 16 9",
                "M5 9 L12 16 19 9","M4 12 L20 12 M12 4 L12 20","M4 12 L20 12",
                "M4 5 L20 5 Q22 5 22 7 L22 16 Q22 18 20 18 L4 18 Q2 18 2 16 L2 7 Q2 5 4 5 Z M9 21 L15 21",
                "M6 2 H18 Q20 2 20 4 V20 Q20 22 18 22 H6 Q4 22 4 20 V4 Q4 2 6 2 Z M8 8 A4 4 0 1 0 16 8 A4 4 0 1 0 8 8 M8 16 H9 M15 16 H16",
                "M4 4 L19 17 11 23 11 1 19 7 4 20",
                "M4 9 A9 9 0 0 1 20 8 L21 10 M16 10 H21 V5 M20 15 A9 9 0 0 1 4 16 L3 14 M3 19 V14 H8",
                "M4 7 L12 3 20 7 V15 L12 21 4 15Z M4 7 L12 12 20 7 M12 12 V21 M8 5 L16 10",
                "M2 12 H6 L9 5 13 19 16 11 H22",
                "M4 4 H20 V20 H4Z M7 12 L11 16 17 8",
                "M13 2 L4 14 H11 L10 22 20 9 13 10Z",
                "M4 15 V19 H20 V15 M12 3 V14 M7 9 L12 14 17 9",
                "M8 5 V19 M16 5 V19"
            };
            var a=new Canvas{Width=24,Height=24,IsHitTestVisible=false};
            PathOn(a,lines[id],color,id==6?2.1:1.9);
            a.LayoutTransform=new ScaleTransform(dimension/24,dimension/24);return a;
        }
        internal static Canvas Switch(bool active) {
            Canvas c=new Canvas{Width=32,Height=18};Box(c,0,0,32,18,active?Blue:"#CED5DF",9,"Transparent");
            Box(c,active?16:2,2,14,14,"White",7,"Transparent");return c;
        }
        internal static readonly Lazy<System.Windows.Media.Imaging.BitmapImage> Photo=new Lazy<System.Windows.Media.Imaging.BitmapImage>(()=>{
            var im=new System.Windows.Media.Imaging.BitmapImage();
            using(var stream=typeof(Design).Assembly.GetManifestResourceStream("remote.png")){
                im.BeginInit();im.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                im.StreamSource=stream;im.EndInit();im.Freeze();
            }
            return im;
        });
        internal static Image RemotePhoto(Canvas p,double center,double y,double height) {
            double scale=height/1670.0;
            var im=At(p,new Image{Source=Photo.Value,Stretch=Stretch.Fill,IsHitTestVisible=false},
                center-443.5*scale,y-75*scale,887*scale,1774*scale);
            RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
            Shadow(im,12,6,0.12);
            return im;
        }
        internal static void WrapWindow(Window win,Canvas c,double min,double maxWidth,double maxHeight) {
            win.Content=new Viewbox{Child=c,Stretch=Stretch.Uniform};
            var work=SystemParameters.WorkArea;
            double ratio=Math.Min(1.05,Math.Min((work.Width-24)/maxWidth,(work.Height-52)/maxHeight));
            win.Width=Math.Round(maxWidth*ratio)+14;win.Height=Math.Round(maxHeight*ratio)+38;
            win.MinWidth=Math.Min(win.Width,maxWidth*min);win.MinHeight=Math.Min(win.Height,maxHeight*min);
        }
    }
}
