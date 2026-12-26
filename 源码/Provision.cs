using System;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MiTap {
    internal static class Provision {
        internal const string Site="https://z.weixin.qq.com/";
        internal const string DotNet="https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48";
        const string Package="https://download.z.weixin.qq.com/app/win/WeTypeSetup_3.0.5.10_3.exe";
        const string Expected="1905BCB44C5D20484874EC0651151505AFE5CB217A08798420D324DD384570AB";
#if OFFLINE_REVIEW
        internal static readonly string Local=Path.Combine(Directory.GetCurrentDirectory(),"review-"+Guid.NewGuid().ToString("N"));
        internal static readonly string IconLink=Path.Combine(Local,"Desktop","猫猫听写.lnk");
#else
        static readonly string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static readonly string IconLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"猫猫听写.lnk");
#endif
        internal static readonly string Data=Path.Combine(Local,"MiTapRC003");
        // The installed file name is part of the existing helper and login identity.
        // User-visible names, including the archive entry, use the new product name.
        internal static readonly string PathToApp=Path.Combine(Local,"Programs","MiTap3","小米点按听写.exe");
        internal static readonly string LegacyLink=Path.Combine(Path.GetDirectoryName(IconLink),"小米点按听写.lnk");
        internal static readonly string Running=Assembly.GetExecutingAssembly().Location;
        const string Config="remote-3.txt";
        internal static string Read(string key) {
            try {string path=Path.Combine(Data,key);if(File.Exists(path)&&new FileInfo(path).Length<2048)return File.ReadAllText(path).Trim();}catch{}
            return "";
        }
        internal static void Write(string key,string content) {
            Directory.CreateDirectory(Data);
            string dest=Path.Combine(Data,key), temp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,content,new UTF8Encoding(false));
            try {if(File.Exists(dest))File.Replace(temp,dest,null,true);else File.Move(temp,dest);}
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
        internal static string Bound(){
            var address=Read(Config);
            return RemoteId.Valid(address)?address:"";
        }
        internal static string Short(string address) {return RemoteId.Valid(address)?"尾号 "+address.Substring(8).ToUpperInvariant():"未绑定";}
        internal static void Bind(string value) {
            if(!RemoteId.Valid(value))throw new InvalidDataException("没有可绑定的遥控器。");
            Write(Config,value);RemoteId.Selected=value;
        }
        internal static string Pick(string[] candidates,string chosen,string bound){
            if(RemoteId.Valid(chosen)&&candidates.Contains(chosen))return chosen;
            if(RemoteId.Valid(bound))return bound;
            return candidates.Length==1 && RemoteId.Valid(candidates[0]) ? candidates[0]:"";
        }
        static bool Exists(string root,string file){
            if(String.IsNullOrEmpty(root))return false;
            try{
                var top=Path.Combine(root,"Tencent","WeType");
                return File.Exists(Path.Combine(top,file)) || (Directory.Exists(top) &&
                    Directory.GetDirectories(top).Any(p=>File.Exists(Path.Combine(p,file))));
            }catch{return false;}
        }
        static object Value(RegistryKey reg,string path,string name){
            try{using(var k=reg.OpenSubKey(path))return k==null?null:k.GetValue(name);}catch{return null;}
        }
        internal static bool WeType(){
            foreach(var key in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
                var val=Value(key,@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WeType","DisplayName") as string;
                if(!String.IsNullOrEmpty(val))return true;
            }
            return new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Local}.Any(dir=>Exists(dir,"wetype_server.exe")||Exists(dir,"wetype_update.exe"));
        }
        internal static bool Blocked() {
            const string p=@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
            return (new[]{Value(Registry.LocalMachine,p,"Value"),Value(Registry.CurrentUser,p,"Value"),Value(Registry.CurrentUser,p+@"\NonPackaged","Value")})
                .Any(a=>String.Equals(a as string,"Deny",StringComparison.OrdinalIgnoreCase));
        }
        internal static bool SayAll(){
            try{var ps=Process.GetProcessesByName("sayall-windows-app");foreach(var p in ps)p.Dispose();return ps.Length>0;}
            catch{return true;}
        }
        internal static bool Framework() {
            object val=Value(Registry.LocalMachine,@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full","Release");
            return Environment.Is64BitOperatingSystem && Convert.ToInt32(val)>=528040;
        }
        internal static bool Os(){
            int build;
            return Int32.TryParse(Convert.ToString(Value(Registry.LocalMachine,@"SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber")),out build) && build>=18362;
        }
        internal static bool Cable(string s){
            return !String.IsNullOrEmpty(s) && (s.IndexOf("CABLE Output",StringComparison.OrdinalIgnoreCase)>=0 || s.IndexOf("VB-Audio",StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal static string Hash(string path){
            using(var sha=SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
        }
        internal static bool Installed(){
            try{return File.Exists(PathToApp) && Hash(PathToApp)==Read("registered-3.sha256");}catch{return false;}
        }
        internal static bool Registered { get{return Read("prepared-3.txt")=="ready";} }
#if !KEY_WORKER
        // In-place upgrade of a previously registered, verified copy. Keep the
        // paired address, shortcut, login preference, user actions and switch.
        internal static int Upgrade(string before,Func<int> updateHelper) {
            string folder=Path.GetDirectoryName(PathToApp);
            if(!Registered || !Installed() || Hash(PathToApp)!=before ||
               String.Equals(Running,PathToApp,StringComparison.OrdinalIgnoreCase) ||
               ((File.GetAttributes(folder)|File.GetAttributes(PathToApp)|File.GetAttributes(Data)) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("原程序或注册信息已变化，未更新。");
            string version=Hash(Running);
            string stage=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            string prior=stage+".bak";
            bool replaced=false,success=false;
            try{
                File.Copy(Running,stage);
                if(Hash(stage)!=version || Hash(PathToApp)!=before)throw new IOException("更新文件校验失败。");
                File.Replace(stage,PathToApp,prior,true);replaced=true;
                if(Hash(prior)!=before || Hash(PathToApp)!=version)throw new IOException("替换校验失败。");
                Write("registered-3.sha256",version);
                int code=updateHelper();
                success=code==0;
                return code;
            }finally{
                if(File.Exists(stage))File.Delete(stage);
                if(replaced && !success){
                    if(!File.Exists(prior) || Hash(prior)!=before || Hash(PathToApp)!=version)
                        throw new IOException("程序已被外部修改，保留了备份。");
                    File.Replace(prior,PathToApp,null,true);
                    Write("registered-3.sha256",before);
                }else if(success && File.Exists(prior))File.Delete(prior);
            }
        }
#endif
        static bool OwnedLink(string path) {
            if(!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
            object shell=null,lnk=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                lnk=((dynamic)shell).CreateShortcut(path);
                dynamic item=lnk;
                return String.Equals((string)item.TargetPath,PathToApp,StringComparison.OrdinalIgnoreCase) &&
                    String.IsNullOrEmpty((string)item.Arguments);
            }finally{
                if(lnk!=null && Marshal.IsComObject(lnk))Marshal.FinalReleaseComObject(lnk);
                if(shell!=null && Marshal.IsComObject(shell))Marshal.FinalReleaseComObject(shell);
            }
        }
        internal static void RefreshShortcut() {
            // Respect a missing shortcut and never take over an unrelated entry.
            if(File.Exists(IconLink)?OwnedLink(IconLink):OwnedLink(LegacyLink))DesktopEntry(true);
        }
        static void DesktopEntry(bool create) {
            object app=null,entry=null;
            try{
                if(!File.Exists(IconLink) && OwnedLink(LegacyLink)){
                    if(!create){File.Delete(LegacyLink);return;}
                    File.Move(LegacyLink,IconLink);
                }
                if(File.Exists(IconLink) && (File.GetAttributes(IconLink)&FileAttributes.ReparsePoint)!=0){
                    if(create)throw new IOException("同名链接已保留。");
                    return;
                }
                if(!create && !File.Exists(IconLink))return;
                app=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                entry=((dynamic)app).CreateShortcut(IconLink);
                dynamic shortcut=entry;
                if(File.Exists(IconLink) && (!String.Equals((string)shortcut.TargetPath,PathToApp,StringComparison.OrdinalIgnoreCase) ||
                    !String.IsNullOrEmpty((string)shortcut.Arguments))){
                    if(create)throw new IOException("桌面已有同名的其他快捷方式，已保留。请取消创建快捷方式或先改名。");
                    return;
                }
                if(!create){File.Delete(IconLink);return;}
                shortcut.TargetPath=PathToApp;
                shortcut.WorkingDirectory=Path.GetDirectoryName(PathToApp);
                shortcut.Description="猫猫听写 · 小米遥控器点按听写与按键助手";
                shortcut.IconLocation=PathToApp+",0";
                shortcut.Save();
                if(!File.Exists(IconLink))throw new IOException("快捷方式未创建。");
            }finally{
                if(entry!=null && Marshal.IsComObject(entry))Marshal.FinalReleaseComObject(entry);
                if(app!=null && Marshal.IsComObject(app))Marshal.FinalReleaseComObject(app);
            }
        }
        // 只在点击注册后写当前账户。不覆盖身份不明的同名程序。
        internal static void Register(bool desktop) {
            if(desktop) {
                string current=Hash(Running);
                if(!String.Equals(Running,PathToApp,StringComparison.OrdinalIgnoreCase)) {
                    string folder=Path.GetDirectoryName(PathToApp);
                    Directory.CreateDirectory(folder);
                    if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException("安装目录为链接，请改用便携模式。");
                    bool exists=File.Exists(PathToApp);
                    if(exists && Hash(PathToApp)!=current && !Installed())throw new IOException("同名文件已存在，已保留，请改用便携模式。");
                    if(!exists || Hash(PathToApp)!=current) {
                        string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                        File.Copy(Running,temp);
                        try {
                            if(Hash(temp)!=current)throw new IOException("程序复制校验失败。");
                            if(exists)File.Replace(temp,PathToApp,null,true);else File.Move(temp,PathToApp);
                        }finally{if(File.Exists(temp))File.Delete(temp);}
                    }
                }
                if(Hash(PathToApp)!=current)throw new IOException("未能校验安装副本。");
                Write("registered-3.sha256",current);
                try{DesktopEntry(true);}
                catch(Exception ex){throw new IOException("未创建桌面入口。请取消勾选复制选项，再点注册以便携使用。\n"+ex.Message,ex);}
            }
            Write("prepared-3.txt","ready");
        }
        internal static void Undo(){
            var ours=Installed();
            if(ours)DesktopEntry(false);
            Write(Config,"");RemoteId.Selected="";
            Write("prepared-3.txt","");
            if(ours && !String.Equals(Running,PathToApp,StringComparison.OrdinalIgnoreCase)){
                if(Installed())File.Delete(PathToApp);
                Write("registered-3.sha256","");
            }
        }
        // 仅限用户主动点下载，先校验与微软 WinGet 清单完全一致，安装由本人在腾讯窗口确认。
        internal static async Task<string> Download() {
            string folder=Path.Combine(Path.GetTempPath(),"MiTap-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,"WeTypeSetup_3.0.5.10_3.exe");
            try{
                using(var client=new WebClient()){
                    client.DownloadProgressChanged+=(s,e)=>{if(e.BytesReceived>300L*1024*1024)client.CancelAsync();};
                    await client.DownloadFileTaskAsync(new Uri(Package),file);
                }
                if(await Task.Run(()=>Hash(file))!=Expected)throw new InvalidDataException("安装包与微软清单不符，未打开。");
                return file;
            }catch{if(File.Exists(file))File.Delete(file);throw;}
        }
    }
}
