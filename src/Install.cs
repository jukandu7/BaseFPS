using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace BaseFps {
    internal sealed class Document {
        readonly Encoding encoding;
        readonly byte[] prefix;
        internal readonly string Text;
        internal Document(byte[] bytes) {
            encoding = new[] {Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode}
                .FirstOrDefault(e=>bytes.Take(e.GetPreamble().Length).SequenceEqual(e.GetPreamble()));
            prefix=encoding==null ? new byte[0] : encoding.GetPreamble();
            encoding=Encoding.GetEncoding((encoding ?? Encoding.Default).CodePage,
                EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
            Text=encoding.GetString(bytes,prefix.Length,bytes.Length-prefix.Length);
            if(!bytes.SequenceEqual(Encode(Text)) || Text.Contains("\0"))
                throw new InvalidDataException("The profile encoding could not be preserved.");
        }
        internal byte[] Encode(string text) {return prefix.Concat(encoding.GetBytes(text)).ToArray();}
    }

    internal sealed class Installation {
        internal const string Previous="250115A9C78EDD4E524152DDDE6B3710A5F52B0F127DFD8E7EF6E18A7BB5C1EE";
        internal const string InlineBuild="C419C957BCCEBDFED9570F7E55D7E35C7AEE9AF2DECC214185612DA1D8C15F5A";
        internal const string MarkerBuild="EEE0E27A07119AE431952F0D00EE1E8953303CF8F6BFFB4D7D1B79C672584E89";
        internal readonly string Root,Profile,Plugin,Prefs,Defaults,Executable;
        internal readonly byte[] Payload;
        internal readonly Mode Selected;
        internal readonly string CurrentGroup;
        internal readonly bool CurrentOSD;
        internal string Backup="";
        internal bool NeedsRestart {get {return Process.GetProcessesByName("MSIAfterburner").Length>0;}}
        internal bool Installed {get {return File.Exists(Plugin);}}
        static byte[] Embedded() {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("BaseFPS.dll"))
            using(var memory=new MemoryStream()){
                if(stream==null) throw new InvalidDataException("Missing embedded plugin.");
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }
        internal static string FindRoot() {
            string root=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\MSI\Afterburner","InstallDir",null) as string;
            if(String.IsNullOrWhiteSpace(root)) root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"MSI Afterburner");
            return Path.GetFullPath(root.Trim('"'));
        }
        internal Installation(string root) {
            Root=root;
            Executable=Path.Combine(Root,"MSIAfterburner.exe");
            Profile=Path.Combine(Root,"Profiles","MSIAfterburner.cfg");
            Defaults=Path.Combine(Root,"MSIAfterburner.cfg");
            Plugin=Path.Combine(Root,"Plugins","Monitoring","BaseFPS.dll");
            Prefs=Path.ChangeExtension(Plugin,"cfg");
            if(!File.Exists(Profile)||!File.Exists(Defaults)||!Directory.Exists(Path.GetDirectoryName(Plugin)))
                throw new InvalidOperationException("Install MSI Afterburner and start it once to create your monitoring profile.");
            Payload=Embedded();
            var cfg=new Ini(new Document(File.ReadAllBytes(Profile)).Text);
            var options=new Ini(File.Exists(Prefs)? File.ReadAllText(Prefs,Encoding.UTF8):"");
            Mode chosen;
            if(!Enum.TryParse(options.Get("Display","Mode"),out chosen) || !Enum.IsDefined(typeof(Mode),chosen))
                chosen=Mode.Automatic;
            Selected=chosen;
            CurrentGroup=options.Get("Display","CustomGroup","Base");
            CurrentOSD=options.Get("Display","CustomOSD","0")=="1";
            if(chosen==Mode.Custom){
                CurrentGroup=cfg.Get("Source Base FPS","Group",CurrentGroup);
                CurrentOSD=cfg.Get("Source Base FPS","ShowInOSD","0")=="1";
            }
        }
        internal Plan Preview(Mode mode,string group,bool show) {
            return Layout.Make(new Document(File.ReadAllBytes(Profile)).Text,
                new Document(File.ReadAllBytes(Defaults)).Text,mode,group,show);
        }
        [DllImport("user32.dll", CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr handle,uint msg,IntPtr a,IntPtr b);

        bool CloseHost() {
            var instances=Process.GetProcessesByName("MSIAfterburner");
            if(instances.Length==0) return false;
            if(instances.Length!=1 || !Ini.Eq(instances[0].MainModule.FileName,Executable))
                throw new InvalidOperationException("Close MSI Afterburner and try again.");
            using(var p=instances[0]) {
                IntPtr w=FindWindow(null,"MSI Afterburner ");
                uint id;
                GetWindowThreadProcessId(w,out id);
                if(id!=p.Id || !PostMessage(w,16,IntPtr.Zero,IntPtr.Zero) || !p.WaitForExit(12000))
                    throw new InvalidOperationException("Close the Afterburner settings window and exit Afterburner, then retry.");
            }
            return true;
        }
        void StartHost() {
            using(var p=Process.Start(new ProcessStartInfo(Executable) {
                WorkingDirectory=Root, UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden
            })){
                if(p==null || p.WaitForExit(4000)) throw new InvalidOperationException("Afterburner did not stay open.");
            }
        }
        static string Digest(byte[] data){
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }
        static void RejectLink(string path) {
            if((File.Exists(path)||Directory.Exists(path)) &&
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidOperationException("Setup cannot update a linked path. "+path);
        }
        static void Write(string path,byte[] bytes) {
            if(bytes==null){File.Delete(path);return;}
            if(File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(bytes)) return;
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    stream.Write(bytes,0,bytes.Length);
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
                if(!File.ReadAllBytes(path).SequenceEqual(bytes)) throw new IOException("Could not verify "+path);
            } finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }
        internal Plan Apply(Mode mode,string group,bool show) {
            if(!Ini.Eq(Root,FindRoot()) || !File.Exists(Executable) ||
               !Ini.Eq(FileVersionInfo.GetVersionInfo(Executable).ProductName,"MSIAfterburner"))
                throw new InvalidOperationException("Could not verify the registered MSI Afterburner installation.");
            bool closed=false;
            try {
                closed=CloseHost();
                Plan result=Commit(mode,group,show,closed?(Action)StartHost:null);
                closed=false;
                return result;
            } finally {
                if(closed && !NeedsRestart) StartHost();
            }
        }
        internal Plan Commit(Mode mode,string group,bool show,Action afterWrite) {
            string backups=Path.Combine(Root,"Profiles","BaseFPS Backups");
            var paths=new[]{Plugin,Prefs,Profile};
            foreach(string path in new[]{Root,Path.Combine(Root,"Plugins"),Path.GetDirectoryName(Plugin),
                    Path.GetDirectoryName(Profile),backups}.Concat(paths)) RejectLink(path);
            var before=paths.Select(p=>File.Exists(p)?File.ReadAllBytes(p):null).ToArray();
            if(before[0]!=null && !before[0].SequenceEqual(Payload) &&
                !new[]{Previous,InlineBuild,MarkerBuild}.Contains(Digest(before[0])))
                throw new InvalidOperationException("An unrecognized BaseFPS.dll already exists. Back it up and move it out of the plugin folder first.");
            if(before[1]!=null && !Encoding.UTF8.GetString(before[1]).StartsWith("; BaseFPS display settings"))
                throw new InvalidOperationException("An unrelated BaseFPS.cfg exists. Setup left it untouched.");
            if(group.IndexOfAny(new[]{'\n','\r','\0'})>=0 || group.Length>255)
                throw new ArgumentException("Invalid custom group.");
            var doc=new Document(before[2]);
            var plan=Layout.Make(doc.Text,new Document(File.ReadAllBytes(Defaults)).Text,mode,group,show);
            string prefs="; BaseFPS display settings\r\n[Display]\r\nMode="+mode+
                "\r\nEffective="+plan.Effective+"\r\nCustomGroup="+group.Trim()+"\r\nCustomOSD="+(show?"1":"0")+"\r\n";
            var next=new[]{Payload,Encoding.UTF8.GetBytes(prefs),doc.Encode(plan.Profile)};
            if(Enumerable.Range(0,3).All(i=>before[i]!=null && before[i].SequenceEqual(next[i])))
            {
                if(afterWrite!=null)afterWrite();
                return plan;
            }
            Backup=Path.Combine(backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(Backup);
            for(int i=0;i<3;i++)
                if(before[i]!=null)File.WriteAllBytes(Path.Combine(Backup,Path.GetFileName(paths[i])),before[i]);
            int last=-1;
            try {
                for(int i=0;i<3;i++){
                    if(before[i]==null ? File.Exists(paths[i]) : !File.ReadAllBytes(paths[i]).SequenceEqual(before[i]))
                        throw new IOException("Settings changed during setup. Please retry.");
                    if(before[i]!=null && next[i].SequenceEqual(before[i])) continue;
                    last=i;
                    Write(paths[i],next[i]);
                }
                if(afterWrite!=null) afterWrite();
                return plan;
            } catch {
                for(int i=last;i>=0;i--)
                    if(File.Exists(paths[i]) && File.ReadAllBytes(paths[i]).SequenceEqual(next[i]))
                        Write(paths[i],before[i]);
                throw;
            }
        }
    }
}
