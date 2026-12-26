using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Linq;
namespace MiTap {
    // User-approved task. No timer, triggers, shell commands, dynamic arguments or stored credentials.
    internal static class KeyAccess {
        internal static string Sid {get{return WindowsIdentity.GetCurrent().User.Value;}}
        static string Name {get{return "MiTapRC003.Keys."+Sid;}}
        static string Home {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"MiTapRC003-"+Sid);}}
        static string Worker {get{return Path.Combine(Home,"MiTap.Keys.exe");}}
        static string Identity {get{return Path.Combine(Home,"identity.txt");}}
        internal static bool Present {get{return File.Exists(Identity) && File.Exists(Worker);}}
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static dynamic Folder(){
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();return service.GetFolder(@"\");
        }
        static bool Matches(dynamic job){
            dynamic def=job.Definition;
            return def.Actions.Count==1 && def.Triggers.Count==0 && Same((string)def.Actions[1].Path,Worker) &&
                String.IsNullOrEmpty((string)def.Actions[1].Arguments) && Same((string)def.Actions[1].WorkingDirectory,Home)
                && (int)def.Principal.RunLevel==1 && (int)def.Principal.LogonType==3;
        }
        internal static bool Ready(){
            try{
                if(!Present || !Same(Provision.Running,Provision.PathToApp) || !Provision.Installed())return false;
                var record=File.ReadAllLines(Identity);
                if(!record.SequenceEqual(new[]{Sid,Provision.Bound(),Provision.Hash(Provision.Running)}))return false;
                var folder=Folder();var task=folder.GetTask(Name);return Matches(task) && (bool)task.Enabled;
            }catch{return false;}
        }
        internal static void Run(){
            dynamic job=Folder().GetTask(Name);
            if(!Matches(job) || !job.Enabled)throw new InvalidOperationException();
            job.Run(null);
        }
        [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder s,ref int length);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        internal static bool IsWorker(uint id){
            IntPtr h=OpenProcess(0x1000,false,id);if(h==IntPtr.Zero)return false;
            try{int length=1024;var b=new StringBuilder(length);return QueryFullProcessImageName(h,0,b,ref length) && Same(b.ToString(),Worker);}
            finally{CloseHandle(h);}
        }
        static void ProtectFolder(){
            var admin=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
            var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
            var user=WindowsIdentity.GetCurrent().User;
            var flags=InheritanceFlags.ObjectInherit|InheritanceFlags.ContainerInherit;
            if(!Directory.Exists(Home)){
                var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);acl.SetOwner(admin);
                foreach(var principal in new[]{admin,system,user}){
                    acl.AddAccessRule(new FileSystemAccessRule(principal,principal==user?FileSystemRights.ReadAndExecute:FileSystemRights.FullControl,
                        flags,PropagationFlags.None,AccessControlType.Allow));
                }
                Directory.CreateDirectory(Home,acl);
            }
            if((File.GetAttributes(Home)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            var rules=Directory.GetAccessControl(Home);
            var owner=rules.GetOwner(typeof(SecurityIdentifier));
            if((!owner.Equals(admin) && !owner.Equals(system)) || !rules.AreAccessRulesProtected)throw new UnauthorizedAccessException();
            foreach(FileSystemAccessRule rule in rules.GetAccessRules(true,true,typeof(SecurityIdentifier))){
                if(rule.AccessControlType!=AccessControlType.Allow || rule.IdentityReference.Equals(admin)||rule.IdentityReference.Equals(system))continue;
                if((rule.FileSystemRights & ~(FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize))!=0)throw new UnauthorizedAccessException();
            }
            foreach(string p in Directory.GetFileSystemEntries(Home))
                if((!Same(p,Worker) && !Same(p,Identity)) || (File.GetAttributes(p)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw new IOException();
        }
        internal static int Setup(string[] args) {
            try{
                if(args.Length!=2 || args[1]!=Sid || !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 10;
                if(!Same(Provision.Running,Provision.PathToApp) || !Provision.Installed())return 11;
                bool remove=args[0]=="--remove-key-task";
                if(!remove && (args[0]!="--enable-key-task" || !ThreeSwitches.Configured || !RemoteId.Valid(Provision.Bound())))return 12;
                dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
                scheduler.Connect();dynamic folder=scheduler.GetFolder(@"\");
                dynamic job=null;
                try{job=folder.GetTask(Name);}
                catch(FileNotFoundException){}
                catch(DirectoryNotFoundException){}
                catch(COMException ex){if((uint)ex.ErrorCode!=0x80070002 && (uint)ex.ErrorCode!=0x80070003)throw;}
                if(job!=null && !Matches(job))return 13;
                if(remove && !Directory.Exists(Home) && job==null)return 0;
                ProtectFolder();
                if(job!=null && (int)job.State==4)return 14;
                if(remove){
                    if(job!=null)folder.DeleteTask(Name,0);
                    if(File.Exists(Worker))File.Delete(Worker);
                    if(File.Exists(Identity))File.Delete(Identity);
                    Directory.Delete(Home,false);
                    return 0;
                }
                var id=Provision.Bound();
                var assembly=Assembly.GetExecutingAssembly();
                string tmp=Path.Combine(Home,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    using(var source=assembly.GetManifestResourceStream("MiTap.Keys.exe"))
                    using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))source.CopyTo(dst);
                    if(File.Exists(Worker))File.Replace(tmp,Worker,null,true);else File.Move(tmp,Worker);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
                File.WriteAllLines(Identity,new[]{Sid,id,Provision.Hash(Provision.Running)},new UTF8Encoding(false));
                // A normal in-place upgrade keeps the existing task and its ACL intact.
                if(job!=null && (bool)job.Enabled)return 0;
                dynamic spec=scheduler.NewTask(0);
                spec.RegistrationInfo.Description="猫猫听写 · 加号、减号与返回键。仅随当前账户的已注册程序按需运行。";
                spec.Principal.UserId=Sid;spec.Principal.LogonType=3;spec.Principal.RunLevel=1;
                spec.Settings.AllowDemandStart=true;spec.Settings.Enabled=true;
                spec.Settings.StopIfGoingOnBatteries=false;spec.Settings.DisallowStartIfOnBatteries=false;
                spec.Settings.ExecutionTimeLimit="PT0S";spec.Settings.MultipleInstances=2;
                dynamic cmd=spec.Actions.Create(0);cmd.Path=Worker;cmd.WorkingDirectory=Home;
                string permissions="D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+Sid+")";
                var result=folder.RegisterTaskDefinition(Name,spec,16|(job==null?2:4),Sid,null,3,permissions);
                return Matches(result)?0:15;
            }catch(COMException ex){return 1000+(ex.ErrorCode&65535);}
            catch(UnauthorizedAccessException){return 16;}
            catch(IOException ex){return 2000+(ex.HResult&65535);}catch{return 18;}
        }
        internal static bool Updatable(string before){
            try{
                if(!Present || !ThreeSwitches.Configured || !RemoteId.Valid(Provision.Bound()))return false;
                if(!File.ReadAllLines(Identity).SequenceEqual(new[]{Sid,Provision.Bound(),before}))return false;
                var job=Folder().GetTask(Name);
                return Matches(job) && (bool)job.Enabled;
            }catch{return false;}
        }
        internal static bool WaitForIdle(){
            var timer=Stopwatch.StartNew();
            var job=Folder().GetTask(Name);
            while(timer.ElapsedMilliseconds<7000){
                if((int)job.State==3)return true;
                System.Threading.Thread.Sleep(150);
            }
            return false;
        }
        internal static async Task<int> Request(bool remove){
            string command=remove?"--remove-key-task":"--enable-key-task";
            if(!Provision.Installed() || !Same(Provision.Hash(Provision.Running),Provision.Hash(Provision.PathToApp)))return 11;
            try{
                var start=new ProcessStartInfo(Provision.PathToApp,command+" "+Sid){
                   UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(Provision.PathToApp)};
                using(var p=Process.Start(start)){await Task.Run(()=>p.WaitForExit()).ConfigureAwait(false);return p.ExitCode;}
            }catch(System.ComponentModel.Win32Exception ex){return ex.NativeErrorCode==1223?1223:19;}
        }
    }
}
