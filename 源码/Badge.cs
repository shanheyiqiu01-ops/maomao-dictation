using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Linq;
namespace MiTap {
    // One transparent master for the app, tray, Windows shortcut and project page.
    internal static class Badge {
#if BADGE_BUILD
        static byte[] Frame(BitmapSource art,int n){
            var visual=new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
            // Leave one pixel on small sizes and proportionately more for Explorer.
            int margin=Math.Max(1,(int)Math.Round(n/32.0));
            using(var dc=visual.RenderOpen())
                dc.DrawImage(art,new Rect(margin,margin,n-2*margin,n-2*margin));
            var render=new RenderTargetBitmap(n,n,96,96,PixelFormats.Pbgra32);
            render.Render(visual);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(render));
            using(var stream=new MemoryStream()){
                encoder.Save(stream);return stream.ToArray();
            }
        }
        [STAThread] static void Main(){
            var sizes=new[]{16,20,24,32,40,48,64,80,96,128,192,256};
            BitmapSource art;
            using(var f=File.OpenRead("MaoMaoDictation.png"))
                art=new PngBitmapDecoder(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
            if(art.PixelWidth!=art.PixelHeight || art.PixelWidth<256)throw new InvalidDataException("Expected square artwork.");
            var frames=new List<byte[]>();
            foreach(int n in sizes)frames.Add(Frame(art,n));
            using(var w=new BinaryWriter(File.Create("猫猫听写.ico"))){
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++){
                    w.Write((byte)(sizes[i]%256));w.Write((byte)(sizes[i]%256));w.Write((ushort)0);
                    w.Write((ushort)1);w.Write((ushort)32);w.Write(frames[i].Length);w.Write(offset);offset+=frames[i].Length;
                }
                foreach(var frame in frames)w.Write(frame);
            }
        }
#else
        static readonly Lazy<BitmapFrame[]> frames=new Lazy<BitmapFrame[]>(()=>{
            using(var f=typeof(Badge).Assembly.GetManifestResourceStream("cat.ico")){
                var decoded=new IconBitmapDecoder(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var all=decoded.Frames.OrderBy(x=>x.PixelWidth).ToArray();
                foreach(var pic in all)pic.Freeze();
                return all;
            }
        });
        internal static DrawingImage Draw(bool tiny,bool tile){
            var group=new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group,BitmapScalingMode.HighQuality);
            using(var dc=group.Open()){
                var frame=tiny?frames.Value.First(x=>x.PixelWidth==24):frames.Value.Last();
                var box=new Rect(0,0,128,128);
                dc.DrawRectangle(Brushes.Transparent,null,box);
                dc.DrawImage(frame,box);
            }
            group.Freeze();
            var image=new DrawingImage(group);image.Freeze();return image;
        }
#endif
    }
}