using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows.Forms;
[assembly:AssemblyTitle("一键打包")]
[assembly:AssemblyVersion("3.1.2.0")]
class MakeZip {
    const string Name="猫猫听写.exe",Guide="先读我.txt",Archive="猫猫听写.zip",License="LICENSE";
    static string Digest(Stream stream) {
        using(stream)using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    static bool Check(string archive,string hash,string guide,string license) {
        using(var z=ZipFile.OpenRead(archive)){
            if(z.Entries.Count!=3 || z.GetEntry(Name)==null || z.GetEntry(Guide)==null || z.GetEntry(License)==null)return false;
            if(hash==null)return true;
            return Digest(z.GetEntry(Name).Open())==hash && Digest(z.GetEntry(Guide).Open())==guide && Digest(z.GetEntry(License).Open())==license;
        }
    }
    static void Add(ZipArchive z,string entryName,string path){
        var entry=z.CreateEntry(entryName,CompressionLevel.Optimal);
        using(var w=entry.Open())using(var f=File.OpenRead(path))f.CopyTo(w);
    }
    [STAThread] static int Main(string[] args){
        bool quiet=args.Length==1 && args[0]=="--quiet";
        try{
            string source=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string dir=Directory.GetParent(source).FullName;
            string exe=Path.Combine(source,"小米点按听写.exe"),txt=Path.Combine(source,"先读我.txt");
            string lic=Path.Combine(dir,License); string dest=Path.Combine(dir,Archive),tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".zip");
            if(AssemblyName.GetAssemblyName(exe).Version!=new Version(3,1,2,0))throw new InvalidDataException("请先编译当前版本。");
            string hash=Digest(File.OpenRead(exe)),guide=Digest(File.OpenRead(txt)),license=Digest(File.OpenRead(lic));
            bool exists=File.Exists(dest);
            if(exists && ((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0 || !Check(dest,null,null,null)))
                throw new IOException("已保留同名的其他压缩包，请先将其改名。");
            if(!exists || !Check(dest,hash,guide,license)){
                try{
                    using(var z=ZipFile.Open(tmp,ZipArchiveMode.Create,Encoding.UTF8)){
                        Add(z,Name,exe);Add(z,Guide,txt);Add(z,License,lic);
                    }
                    if(!Check(tmp,hash,guide,license))throw new InvalidDataException("文件校验失败。");
                    if(exists)File.Replace(tmp,dest,null,true);else File.Move(tmp,dest);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            if(!Check(dest,hash,guide,license))throw new InvalidDataException("成品校验失败。");
            if(!quiet)MessageBox.Show("已打包并校验完成。只需发送下面这个文件。\n\n"+dest,"猫猫听写");
            return 0;
        }catch(Exception ex){
            if(!quiet)MessageBox.Show("打包未完成。\n"+ex.Message,"猫猫听写",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}

