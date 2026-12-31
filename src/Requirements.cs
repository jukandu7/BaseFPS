using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using Microsoft.Win32;

namespace BaseFps {
    internal sealed class Requirements {
        internal const string Download="https://www.msi.com/Landing/afterburner/graphics-cards";
        internal readonly string Server;
        internal readonly string Problem;
        internal readonly bool NeedsInstall;

        internal static string ServerRoot() {
            var path=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Unwinder\RTSS","InstallDir",null) as string;
            if(String.IsNullOrWhiteSpace(path))
                path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"RivaTuner Statistics Server");
            return Path.GetFullPath(path.Trim('"'));
        }
        static bool Verified(string executable,string product) {
            if(!File.Exists(executable)) return false;
            Installation.RejectLink(Path.GetDirectoryName(executable));
            Installation.RejectLink(executable);
            return Ini.Eq(FileVersionInfo.GetVersionInfo(executable).ProductName,product);
        }
        internal Requirements(string root,string serverRoot) {
            Server=Path.Combine(serverRoot,"RTSS.exe");
            if(!Verified(Path.Combine(root,"MSIAfterburner.exe"),"MSIAfterburner") ||
               !File.Exists(Path.Combine(root,"MSIAfterburner.cfg")) ||
               !Directory.Exists(Path.Combine(root,"Plugins","Monitoring"))) {
                NeedsInstall=true;
                Problem="MSI Afterburner is not installed, or its installation is incomplete.\n\nBaseFPS needs MSI Afterburner and RivaTuner Statistics Server (RTSS). Both are free and come in the same installer. Keep RTSS selected when it asks.";
            } else if(!Verified(Server,"RTSS")) {
                NeedsInstall=true;
                Problem="RivaTuner Statistics Server (RTSS) is missing or could not be verified.\n\nIt comes with the MSI Afterburner installer. Run that installer again and keep RTSS selected.";
            } else {
                string path=Path.Combine(serverRoot,"Profiles","Global");
                if(File.Exists(path)) {
                    var global=new Ini(new Document(File.ReadAllBytes(path)).Text);
                    if(global.Get("OSD","EnableOSD")=="0")
                        Problem="Turn on Show On-Screen Display in RTSS, then click Retry. Your RTSS preferences have been preserved.";
                    else if(global.Get("Hooking","EnableHooking")=="0")
                        Problem="Application detection is disabled in RTSS. Enable detection in RTSS, then click Retry.";
                }
            }
        }
        // The page opens in the user's normal browser, not as administrator.
        internal static void OpenDownload() {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.Windows),"explorer.exe"),"\""+Download+"\"") {UseShellExecute=false}).Dispose();
        }
        internal void Check() {
            if(Problem!=null) throw new InvalidOperationException(Problem);
        }
        internal static bool ServerRunning() {
            var processes=Process.GetProcessesByName("RTSS");
            try {
                using(var current=Process.GetCurrentProcess()){
                    foreach(var p in processes)
                        try {if(p.SessionId==current.SessionId)return true;}
                        catch(InvalidOperationException) {} // Closed between enumeration and lookup.
                }
                return false;
            } finally {foreach(var p in processes)p.Dispose();}
        }
        internal void EnsureServer() {
            Check();
            if(ServerRunning()) return;
            if(!Verified(Server,"RTSS")) throw new InvalidOperationException("Could not verify the RTSS installation.");
            using(var p=Process.Start(new ProcessStartInfo(Server) {
                UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Server),
                WindowStyle=ProcessWindowStyle.Hidden
            })) {
                if(p==null || (p.WaitForExit(1500) && !ServerRunning()))
                    throw new InvalidOperationException("RTSS could not start. Check its installation and retry.");
            }
        }
        // Read the sensor registration, not the value. An idle game produces
        // no FPS value even when the installation is completely healthy.
        internal static bool SensorsReady(MemoryMappedViewAccessor view, bool inline, bool osd) {
            if(view.Capacity<32 || view.ReadUInt32(0)!=0x4d41484d ||
               view.ReadUInt32(4)>>16!=2) return false;
            long offset=view.ReadUInt32(8),count=view.ReadUInt32(12),stride=view.ReadUInt32(16);
            if(offset<32 || offset>view.Capacity || stride<1324 ||
               count>4096 || count>(view.Capacity-offset)/stride) return false;
            bool total=false,baseFps=false;
            for(long i=0;i<count;i++,offset+=stride) {
                uint id=view.ReadUInt32(offset+1320);
                bool visible=(view.ReadUInt32(offset+1312)&1)!=0;
                if(id==0x50 && visible)total=true;
                if(id==0xb5e && visible==osd)baseFps=true;
            }
            return baseFps && (!inline || total);
        }
        internal static bool Ready(Plan plan) {
            try {
                using(var file=MemoryMappedFile.OpenExisting("MAHMSharedMemory",MemoryMappedFileRights.Read))
                using(var view=file.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read))
                    return SensorsReady(view,plan.Effective==Mode.Automatic,plan.Show);
            } catch(IOException) {return false;}
              catch(UnauthorizedAccessException) {return false;}
        }
        internal static bool WaitForOverlay(Plan plan) {
            for(int i=0;i<20;i++) {
                if(Ready(plan) && ServerRunning())return true;
                Thread.Sleep(250);
            }
            return false;
        }
    }
}
