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
        internal const string Release100="C8457F7B461D6B8B7C63AEAFDFB54A4CE88F8D8F758B8126250B829C908617B5";
        internal const string ClockBuild="8B65FB8B7710DC59657926AE15342534C9DB8015DF035489A0A6B3E1BB282F48";
        internal const string Release130="2D303AF36EE581E69A1D7C948A5C9B9AD441A38DA99C1C231A40A13A142EF48E";
        internal const string Release120="2F0683B89E912EB3FF8A0C4701981FD15CB02CDFE8CFAC77958E1D687835C006";
        internal readonly string Root,Profile,Plugin,Prefs,Defaults,Executable;
        internal readonly byte[] Payload;
        internal readonly Mode Selected;
        internal readonly string CurrentGroup;
        internal readonly bool CurrentOSD;
        internal readonly bool StartsWithWindows;
        internal bool Confirmed;
        internal string Backup="";
        readonly string styleBackup; // Folder with the overlay from before the style.
        string Backups {get {return Path.Combine(Root,"Profiles","BaseFPS Backups");}}
        internal bool CanRestore {get {return SavedOverlay(styleBackup)!=null;}}
        string SavedOverlay(string name) {
            if(name==null || !System.Text.RegularExpressions.Regex.IsMatch(name,@"\A\d{8}-\d{6}-[0-9a-f]{6}\z")) return null;
            string path=Path.Combine(Backups,name,"MSIAfterburner.cfg");
            return File.Exists(path)?path:null;
        }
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
            if(!File.Exists(Defaults)||!Directory.Exists(Path.GetDirectoryName(Plugin)))
                throw new InvalidOperationException("Install MSI Afterburner with RTSS and run setup again.");
            Payload=Embedded();
            var cfg=new Ini(ProfileText());
            StartsWithWindows=cfg.Get("Settings","StartWithWindows","0")=="1";
            var options=new Ini(File.Exists(Prefs)? File.ReadAllText(Prefs,Encoding.UTF8):"");
            Mode chosen;
            if(!Enum.TryParse(options.Get("Display","Mode"),out chosen) || !Enum.IsDefined(typeof(Mode),chosen))
                chosen=Mode.Automatic;
            Selected=chosen;
            CurrentGroup=options.Get("Display","CustomGroup","Base");
            CurrentOSD=options.Get("Display","CustomOSD","0")=="1";
            styleBackup=options.Get("Display","StyleBackup");
            if(chosen==Mode.Custom){
                CurrentGroup=cfg.Get("Source Base FPS","Group",CurrentGroup);
                CurrentOSD=cfg.Get("Source Base FPS","ShowInOSD","0")=="1";
            }
        }
        string ProfileText() {
            return File.Exists(Profile) ? new Document(File.ReadAllBytes(Profile)).Text : "";
        }
        internal Plan Preview(Mode mode,string group,bool show,bool preset=false) {
            return Layout.Make(ProfileText(),
                new Document(File.ReadAllBytes(Defaults)).Text,mode,group,show,false,preset);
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
        internal static void RejectLink(string path) {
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
        internal Plan Apply(Mode mode,string group,bool show,bool startAtLogin=false,bool preset=false,bool restore=false) {
            if(!Ini.Eq(Root,FindRoot()))
                throw new InvalidOperationException("Could not verify the registered MSI Afterburner installation.");
            var requirements=new Requirements(Root,Requirements.ServerRoot());
            requirements.Check();
            RejectLink(Path.GetDirectoryName(Profile));
            RejectLink(Profile);
            var defaults=new Ini(new Document(File.ReadAllBytes(Defaults)).Text);
            var current=new Ini(ProfileText());
            if(current.Get("Monitoring","EnablePlugins",defaults.Get("Monitoring","EnablePlugins","1"))=="0" ||
               current.Get("Settings","EnableServer",defaults.Get("Settings","EnableServer","1"))=="0")
                throw new InvalidOperationException("Enable monitoring plugins and RTSS support in Afterburner before installing BaseFPS.");
            Confirmed=false;
            // Let Afterburner create its hardware-specific source list first.
            if(!NeedsRestart && current.Get("Settings","Sources").Length==0) StartHost();
            bool closed=false;
            try {
                closed=CloseHost();
                if(!Directory.Exists(Path.GetDirectoryName(Profile)))
                    Directory.CreateDirectory(Path.GetDirectoryName(Profile));
                Plan result=Commit(mode,group,show,delegate {
                    requirements.EnsureServer();
                    StartHost();
                },startAtLogin,preset,restore);
                closed=false;
                Confirmed=Requirements.WaitForOverlay(result);
                return result;
            } finally {
                if(closed && !NeedsRestart) StartHost();
            }
        }
        // Plugins from 1.3.1 on carry a product name. The list covers older ones.
        bool Recognized(byte[] dll) {
            return dll.SequenceEqual(Payload) ||
                Ini.Eq(FileVersionInfo.GetVersionInfo(Plugin).ProductName,"BaseFPS") ||
                new[]{Previous,InlineBuild,MarkerBuild,Release100,ClockBuild,Release120,Release130}.Contains(Digest(dll));
        }
        internal void Uninstall() {
            if(!Ini.Eq(Root,FindRoot()))
                throw new InvalidOperationException("Could not verify the registered MSI Afterburner installation.");
            bool closed=false;
            try {
                closed=CloseHost();
                Remove();
            } finally {
                if(closed && !NeedsRestart) StartHost();
            }
        }
        // Backs up and removes the plugin, its settings and its overlay entry.
        internal void Remove() {
            var paths=new[]{Profile,Prefs,Plugin};
            foreach(string path in new[]{Root,Path.Combine(Root,"Plugins"),Path.GetDirectoryName(Plugin),
                    Path.GetDirectoryName(Profile),Backups}.Concat(paths)) RejectLink(path);
            var before=paths.Select(p=>File.Exists(p)?File.ReadAllBytes(p):null).ToArray();
            if(before[2]!=null && !Recognized(before[2]))
                throw new InvalidOperationException("The installed BaseFPS.dll was not recognized, so nothing was removed.");
            if(before[1]!=null && !Encoding.UTF8.GetString(before[1]).StartsWith("; BaseFPS display settings"))
                throw new InvalidOperationException("An unrelated BaseFPS.cfg exists. Nothing was removed.");
            byte[] clean=null;
            if(before[0]!=null) {
                var doc=new Document(before[0]);
                clean=doc.Encode(Layout.Without(doc.Text));
            }
            Backup=Path.Combine(Backups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(Backup);
            for(int i=0;i<3;i++)
                if(before[i]!=null) File.WriteAllBytes(Path.Combine(Backup,Path.GetFileName(paths[i])),before[i]);
            int last=-1;
            try {
                var next=new[]{clean,null,null};
                for(int i=0;i<3;i++) {
                    if(before[i]==null) continue;
                    last=i;
                    Write(paths[i],next[i]);
                }
            } catch {
                for(int i=last;i>=0;i--) if(before[i]!=null) Write(paths[i],before[i]);
                throw;
            }
        }
        internal Plan Commit(Mode mode,string group,bool show,Action afterWrite,bool startAtLogin=false,bool preset=false,bool restore=false) {
            if(preset) mode=Mode.Automatic;
            string backups=Backups;
            var paths=new[]{Plugin,Prefs,Profile};
            foreach(string path in new[]{Root,Path.Combine(Root,"Plugins"),Path.GetDirectoryName(Plugin),
                    Path.GetDirectoryName(Profile),backups}.Concat(paths)) RejectLink(path);
            var before=paths.Select(p=>File.Exists(p)?File.ReadAllBytes(p):null).ToArray();
            if(before[0]!=null && !Recognized(before[0]))
                throw new InvalidOperationException("An unrecognized BaseFPS.dll already exists. Back it up and move it out of the plugin folder first.");
            if(before[1]!=null && !Encoding.UTF8.GetString(before[1]).StartsWith("; BaseFPS display settings"))
                throw new InvalidOperationException("An unrelated BaseFPS.cfg exists. Setup left it untouched.");
            if(group.IndexOfAny(new[]{'\n','\r','\0'})>=0 || group.Length>255)
                throw new ArgumentException("Invalid custom group.");
            var doc=new Document(before[2] ?? new byte[0]);
            string source=doc.Text, keep=CanRestore?styleBackup:"";
            string folder=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            if(restore) {
                string saved=SavedOverlay(styleBackup);
                if(saved==null) throw new InvalidOperationException("The previous overlay is no longer in the backup folder.");
                RejectLink(Path.GetDirectoryName(saved));
                RejectLink(saved);
                source=Preset.Restore(doc.Text,new Document(File.ReadAllBytes(saved)).Text);
                // Put Base FPS back where it was. Before the first install that is nowhere, so use the default.
                string savedPrefs=Path.Combine(Path.GetDirectoryName(saved),"BaseFPS.cfg");
                var options=new Ini(File.Exists(savedPrefs)?File.ReadAllText(savedPrefs,Encoding.UTF8):"");
                if(!Enum.TryParse(options.Get("Display","Mode"),out mode) || !Enum.IsDefined(typeof(Mode),mode)) mode=Mode.Automatic;
                group=options.Get("Display","CustomGroup","Base");
                show=options.Get("Display","CustomOSD","0")=="1";
                if(mode==Mode.Custom) {
                    var overlay=new Ini(source);
                    group=overlay.Get("Source Base FPS","Group",group);
                    show=overlay.Get("Source Base FPS","ShowInOSD","0")=="1";
                }
                keep="";
            } else if(preset && keep=="" && before[2]!=null) keep=folder;
            var plan=Layout.Make(source,new Document(File.ReadAllBytes(Defaults)).Text,mode,group,show,startAtLogin,preset);
            string prefs="; BaseFPS display settings\r\n[Display]\r\nMode="+mode+
                "\r\nEffective="+plan.Effective+"\r\nCustomGroup="+group.Trim()+"\r\nCustomOSD="+(show?"1":"0")+"\r\n"+
                (keep==""?"":"StyleBackup="+keep+"\r\n");
            var next=new[]{Payload,Encoding.UTF8.GetBytes(prefs),doc.Encode(plan.Profile)};
            if(Enumerable.Range(0,3).All(i=>before[i]!=null && before[i].SequenceEqual(next[i])))
            {
                if(afterWrite!=null)afterWrite();
                return plan;
            }
            Backup=Path.Combine(backups,folder);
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
