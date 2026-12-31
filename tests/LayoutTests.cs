using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO.MemoryMappedFiles;

namespace BaseFps {
    internal static class Tests {
        static int checks;
        static void Check(bool value,string test){
            if(!value)throw new Exception(test);
            ++checks;
        }
        const string Defaults="[Settings]\r\nOSDLayout=1\r\n[OSDLayout0]\r\nDesc=classic\r\n[OSDLayout1]\r\n"+
            "ValueSizeTag=<S1>:70,71\r\nGroupColorTag=<C0>;<C3>:50,51\r\nValueColorTag=<C4>:50\r\n";
        const string Profile="; Keep this line\r\n[Settings]\r\nSources=+GPU usage,+Framerate,+Frametime,-CPU usage\r\n"+
            "HwPollPeriod=750\r\nOSDLayout=1\r\n[Source Framerate]\r\nShowInOSD=1\r\nGroup=Frames\r\nOSDItemType=0\r\n"+
            "[Monitoring]\r\nOther.dll=1\r\n[OSDLayout1]\r\nGroupColorTag=<C1>;<C2>:50,51\r\n"+
            "ValueSizeTag=<S=85>:50;<S=30>:56\r\nUnitsSizeTag=<S=55>:50\r\nValueAlignmentTag=<A0>;<A>:70,71;<A0>\\r:50,51\r\n"+
            "[Source GPU usage]\r\nGroup=GPU\r\nShowInOSD=1\r\n";
        static Plan Auto(string original){return Layout.Make(original,Defaults,Mode.Automatic,"",false);}
        static Plan Style(string original){return Layout.Make(original,Defaults,Mode.Custom,"x",false,false,true);}
        static void TestPreset(){
            const string one="[Settings]\r\nSources=+GPU temperature,+GPU usage,+GPU power,-GPU core clock,-GPU memory usage,-CPU usage,+Other sensor,-Framerate,-Frametime,-Framerate Avg\r\n"+
                "HwPollPeriod=750\r\nOSDLayout=3\r\n[Source GPU temperature]\r\nShowInOSD=1\r\nGroup=Mine\r\nMaxLimit=95\r\n"+
                "[Source Other sensor]\r\nShowInOSD=1\r\n[OSDLayout3]\r\nFormatHeader=keep\r\n[Monitoring]\r\nOther.dll=1\r\n";
            var p=Style(one);
            var c=new Ini(p.Profile);
            Check(p.Effective==Mode.Automatic && !p.Fallback && p.Group==Preset.Main,"preset uses inline");
            Check(c.Get("Settings","Sources")=="+GPU usage,+GPU temperature,+GPU power,+GPU core clock,+GPU memory usage,+CPU usage,"+
                "+Framerate,+Base FPS,+Frametime,+Framerate Avg,+Other sensor","preset order, missing sensors skipped");
            Check(c.Get("Source GPU temperature","Group")=="GPU" && c.Get("Source GPU temperature","MaxLimit")=="95","preset keeps other sensor settings");
            Check(c.Get("Source Other sensor","ShowInOSD")=="0","preset hides other sensors");
            Check(c.Get("Settings","OSDLayout")=="1" && c.Get("OSDLayout3","FormatHeader")=="keep","preset leaves other layouts");
            Check(c.Get("Settings","HwPollPeriod")=="750" && c.Get("Monitoring","Other.dll")=="1","preset preserves unrelated settings");
            Check(c.Get("OSDLayout1","GroupColorTag").EndsWith("56,B5E") && c.Get("Source Frametime","OSDItemType")=="1","preset styles base FPS and graph");
            Check(Style(p.Profile).Profile==p.Profile && Auto(p.Profile).Profile==p.Profile,"preset idempotence");
            string two=one.Replace("GPU ","GPU1 ").Replace("+GPU1 temperature,","+GPU1 temperature,-GPU2 usage,-GPU2 temperature,-GPU2 power,-GPU2 core clock,-GPU2 memory usage,-GPU2 fan speed,");
            Check(Style(two).Profile.Contains("Sources=+GPU1 usage"),"preset keeps the GPU already shown");
            Check(Style(two.Replace("ShowInOSD=1","ShowInOSD=0")).Profile.Contains("Sources=+GPU2 usage"),"preset picks the GPU with most sensors");
            Check(new Ini(Style("").Profile).Get("Settings","Sources")=="+Framerate,+Base FPS","preset without saved settings");
            Check(Style(one.Replace("OSDLayout=3","OSDLayout=90")).Effective==Mode.Automatic,"preset replaces unknown layout");
            Check(Style(one.Replace("\r\n","\n")).Profile.IndexOf('\r')<0,"preset line endings");
        }
        static void TestUninstall(string root,string file){
            Check(System.Diagnostics.FileVersionInfo.GetVersionInfo(@"out\BaseFPS.dll").FileVersion==
                typeof(Installation).Assembly.GetName().Version.ToString(),"plugin and setup versions match");
            Check(File.ReadAllText(@"src\Setup.manifest").Contains("version=\""+typeof(Installation).Assembly.GetName().Version+"\""),"manifest version matches");
            using(var window=new Setup(new Installation(root)))
                Check(window.Text.Contains(Setup.Release) && window.Controls.OfType<Label>().Any(l=>l.Text.StartsWith("BASEFPS "+Setup.Release+" ")),"setup shows its version");
            byte[] saved=File.ReadAllBytes(file), dll=null;
            // Each placement, starting from a profile that never had BaseFPS.
            foreach(Mode mode in Enum.GetValues(typeof(Mode))){
                File.WriteAllText(file,Profile,Encoding.Unicode);
                var app=new Installation(root);
                app.Commit(mode,"Games",true,null);
                dll=File.ReadAllBytes(app.Plugin);
                var extra=new Ini(new Document(File.ReadAllBytes(file)).Text);
                extra.Set("Settings","Sources",extra.Get("Settings","Sources")+",-Frame gen multiplier,-Base FPS quality");
                extra.Set("Source Base FPS quality","ShowInOSD","0");
                File.WriteAllText(file,extra.ToString(),Encoding.Unicode);
                app=new Installation(root);
                app.Remove();
                string left=File.ReadAllText(file,Encoding.Unicode);
                // Inline placement may leave a copy of Afterburner's own default rule.
                Check((mode==Mode.Automatic?left.Replace("ValueColorTag=<C4>:50\r\n",""):left)==Profile,"uninstall leaves the original profile "+mode);
                Check(!File.Exists(app.Plugin) && !File.Exists(app.Prefs) && !new Installation(root).Installed,"plugin files removed");
                Check(File.ReadAllBytes(Path.Combine(app.Backup,"BaseFPS.dll")).SequenceEqual(dll) &&
                    File.Exists(Path.Combine(app.Backup,"MSIAfterburner.cfg")),"uninstall backup");
                app.Remove();
                Check(File.ReadAllText(file,Encoding.Unicode)==left,"uninstall twice");
            }
            var again=new Installation(root);
            again.Commit(Mode.Automatic,"",false,null);
            Check(again.Installed,"reinstall");
            string styled=Style(Profile).Profile;
            Check(!Layout.Without(styled).Contains("B5E") && !Layout.Without(styled).Contains("Base FPS"),"uninstall after style");
            Check(Layout.Without("")=="","uninstall without settings");
            // A different build with the product name is ours, a file without it is not.
            File.WriteAllBytes(again.Plugin,dll.Concat(new byte[]{1,2,3}).ToArray());
            again.Commit(Mode.Automatic,"",false,null);
            Check(File.ReadAllBytes(again.Plugin).SequenceEqual(dll),"future build recognized");
            File.WriteAllText(again.Plugin,"unrelated plugin");
            string profile=File.ReadAllText(file,Encoding.Unicode);
            bool refused=false;
            try{new Installation(root).Remove();} catch(InvalidOperationException){refused=true;}
            Check(refused && File.ReadAllText(again.Plugin)=="unrelated plugin" && File.ReadAllText(file,Encoding.Unicode)==profile,"unrelated plugin kept");
            File.WriteAllBytes(again.Plugin,dll);
            // A locked plugin must leave everything as it was.
            bool blocked=false;
            using(File.Open(again.Plugin,FileMode.Open,FileAccess.Read,FileShare.Read))
                try{new Installation(root).Remove();}
                catch(IOException){blocked=true;} catch(UnauthorizedAccessException){blocked=true;}
            Check(blocked && File.ReadAllText(file,Encoding.Unicode)==profile && File.Exists(again.Prefs) && File.Exists(again.Plugin),"failed uninstall rolls back");
            File.WriteAllBytes(file,saved);
        }
        static void TestRestore(string root,string file){
            Func<string> read=()=>new Document(File.ReadAllBytes(file)).Text;
            foreach(Mode mode in Enum.GetValues(typeof(Mode))){
                new Installation(root).Commit(mode,"Games",true,null);
                Check(!new Installation(root).CanRestore,"nothing to restore before styling "+mode);
                string before=read();
                new Installation(root).Commit(mode,"Games",true,null,false,true);
                Check(read()!=before && new Installation(root).CanRestore,"style applied over "+mode);
                // Style again, then change placement and an unrelated setting.
                new Installation(root).Commit(Mode.Automatic,"",false,null,false,true);
                new Installation(root).Commit(Mode.Standalone,"",false,null);
                Check(new Installation(root).CanRestore,"first overlay remembered");
                var edited=new Ini(read());
                edited.Set("Settings","HwPollPeriod","333");
                edited.Set("Settings","Sources",edited.Get("Settings","Sources")+",+New sensor");
                File.WriteAllText(file,edited.ToString(),Encoding.Unicode);
                var undo=new Installation(root);
                undo.Commit(Mode.Automatic,"",false,null,false,false,true);
                var now=new Ini(read());
                Check(now.Get("Settings","HwPollPeriod")=="333","restore keeps later settings");
                Check(now.Get("Settings","Sources").EndsWith(",-New sensor"),"restore turns off new sensors");
                now.Set("Settings","HwPollPeriod",new Ini(before).Get("Settings","HwPollPeriod"));
                now.Set("Settings","Sources",now.Get("Settings","Sources").Replace(",-New sensor",""));
                Check(now.ToString()==before,"overlay restored exactly in "+mode);
                Check(new Installation(root).Selected==mode && !new Installation(root).CanRestore,"placement restored "+mode);
                Check(File.Exists(Path.Combine(undo.Backup,"MSIAfterburner.cfg")),"restore makes a backup");
                File.WriteAllText(file,before,Encoding.Unicode);
            }
            // A failed restart must leave the style and its undo in place.
            new Installation(root).Commit(Mode.Automatic,"",false,null,false,true);
            string styled=read();
            bool failed=false;
            try{new Installation(root).Commit(Mode.Automatic,"",false,delegate{throw new IOException("test");},false,false,true);}
            catch(IOException){failed=true;}
            Check(failed && read()==styled && new Installation(root).CanRestore,"failed restore rolls back");
            string prefs=new Installation(root).Prefs, text=File.ReadAllText(prefs);
            File.WriteAllText(prefs,System.Text.RegularExpressions.Regex.Replace(text,"StyleBackup=.*",@"StyleBackup=..\..\elsewhere"));
            Check(!new Installation(root).CanRestore,"unexpected backup name ignored");
            bool refused=false;
            try{new Installation(root).Commit(Mode.Automatic,"",false,null,false,false,true);}
            catch(InvalidOperationException){refused=true;}
            Check(refused && read()==styled,"missing backup refused");
            File.WriteAllText(prefs,text);
            new Installation(root).Commit(Mode.Automatic,"",false,null,false,false,true);
        }
        [STAThread] public static void Main(string[] args){
            var p=Auto(Profile);
            Check(p.Effective==Mode.Automatic && p.Group=="Frames","renamed group");
            Check(p.Profile.Contains("+Framerate,+Base FPS,+Frametime,-CPU usage"),"position");
            Check(p.Profile.Contains("Other.dll=1") && p.Profile.Contains("HwPollPeriod=750") &&
                  p.Profile.Contains("; Keep this line") && p.Profile.Contains("BaseFPS.dll=1"),"preservation");
            Check(p.Profile.Contains("<S=85>:50,B5E;<S=30>:56") && p.Profile.Contains("<S=55>:50,B5E"),"sizes");
            Check(p.Profile.Contains("<C2>:50,51,B5E") && p.Profile.Contains("<C4>:50,B5E"),"color rules");
            Check(p.Profile.Contains("<A>:70,71,B5E;") && p.Profile.Contains(@"<A0>\r:50,51"),"compact alignment");
            Check(Auto(p.Profile).Profile==p.Profile,"inline idempotence");
            Check(Auto(Profile.Replace("Group=Frames","Group=")).Group=="<APP>","default API group");
            Check(Auto(Profile.Replace("OSDLayout=1","OSDLayout=0")).Effective==Mode.Automatic,"classic");
            Check(Auto(Profile.Replace("Group=Frames",@"Group=<APP>\n<S=80>fps")).Group==@"<APP>\n<S=80>fps","rich group");
            foreach(string hidden in new[]{Profile.Replace("ShowInOSD=1","ShowInOSD=0"),
                Profile.Replace("+Framerate","-Framerate"),Profile.Replace("+Framerate,","")}) {
                var enabled=Auto(hidden);
                Check(enabled.EnableTotal && !enabled.Fallback,"inline setup enables total");
                var profile=new Ini(enabled.Profile);
                Check(profile.Get("Settings","Sources").Contains("+Framerate,+Base FPS") &&
                      profile.Get("Source Framerate","ShowInOSD")=="1","visible FPS and base");
                Check(!Auto(enabled.Profile).EnableTotal && Auto(enabled.Profile).Profile==enabled.Profile,"reapply enabled counter");
            }
            foreach(string other in new[]{Profile.Replace("OSDItemType=0","OSDItemType=1"),Profile.Replace("OSDLayout=1","OSDLayout=90"),
                Profile.Replace("<C2>:50,51","<C2>:!unknown")}){
                var fallback=Auto(other);
                Check(fallback.Fallback && fallback.Effective==Mode.Standalone && fallback.Show,"fallback");
                Check(fallback.Profile.Contains("Group=Base\r\n") && !fallback.Profile.Contains("B5E"),"safe fallback");
            }
            var blank=Auto("");
            Check(blank.EnableTotal && new Ini(blank.Profile).Get("Settings","Sources")=="+Framerate,+Base FPS","no saved settings");
            Check(!blank.Profile.Contains("StartWithWindows"),"startup opt-in only");
            var startup=Layout.Make(Profile,Defaults,Mode.Automatic,"",false,true).Profile;
            Check(startup.Contains("StartWithWindows=1") && startup.Contains("StartMinimized=1"),"start minimized");
            string existing=startup.Replace("StartMinimized=1","StartMinimized=0");
            Check(Auto(existing).Profile==existing,"preserve existing startup setting");
            Check(Layout.Make(Profile.Replace("+Framerate","-Framerate"),Defaults,Mode.Custom,"",false).Profile.Contains("-Framerate"),"custom has no forced FPS row");
            Check(!Auto(Profile.Replace("OSDItemType=0","OSDItemType=1")).EnableTotal,"graph preserved");
            using(var mm=MemoryMappedFile.CreateNew(null,32+2*1324))
            using(var view=mm.CreateViewAccessor()){
                view.Write(0,0x4d41484d); view.Write(4,0x20000);view.Write(8,32);view.Write(12,2);view.Write(16,1324);
                view.Write(32+1320,0x50);view.Write(32+1312,1);
                Check(!Requirements.SensorsReady(view,true,true),"missing plugin sensor");
                view.Write(32+1324+1320,0xb5e);view.Write(32+1324+1312,1);
                Check(Requirements.SensorsReady(view,true,true),"idle sensors registered");
                view.Write(32+1312,0);
                Check(!Requirements.SensorsReady(view,true,true),"missing inline total");
                Check(Requirements.SensorsReady(view,false,true),"standalone has no total requirement");
                view.Write(32+1324+1312,0);
                Check(Requirements.SensorsReady(view,false,false),"custom external sensor");
                view.Write(12,8000);
                Check(!Requirements.SensorsReady(view,false,false),"malformed sensor count");
            }
            var separate=Layout.Make(p.Profile,Defaults,Mode.Standalone,"",true);
            Check(separate.Group=="Base" && separate.Profile.Contains("+Frametime,+Base FPS,-CPU usage"),"separate row");
            Check(Layout.Make(separate.Profile,Defaults,Mode.Standalone,"",false).Profile==separate.Profile,"standalone idempotence");
            Check(Auto(separate.Profile).Profile==p.Profile,"return to inline");
            Check(Layout.Make(Profile.Replace("Group=GPU","Group=Base"),Defaults,Mode.Standalone,"",true).Group=="Base FPS","avoid collisions");
            var custom=Layout.Make(Profile,Defaults,Mode.Custom,"Perf",true);
            Check(custom.Show && custom.Profile.Contains("Group=Perf") && !custom.Profile.Contains("B5E"),"custom group");
            var external=Layout.Make(p.Profile,Defaults,Mode.Custom,"",false);
            Check(new Ini(external.Profile).Get("Source Base FPS","ShowInOSD")=="0" &&
                  new Ini(external.Profile).Get("Source Framerate","ShowInOSD")=="1","external OSD");
            Check(Layout.Style("<A=2,3>:50,51;<A>:B5E",true,false)=="<A=2,3>:50,51,B5E","complex tag");
            Check(Layout.Style("<C1>:150,51;X:05",true,false)=="<C1>:150,51;X:05","exact ID");
            TestPreset();
            string root=Path.Combine("out","test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root,"Profiles"));
            Directory.CreateDirectory(Path.Combine(root,"Plugins","Monitoring"));
            string file=Path.Combine(root,"Profiles","MSIAfterburner.cfg");
            File.WriteAllText(Path.Combine(root,"MSIAfterburner.cfg"),Defaults);
            Check(new Requirements(root,root).Problem!=null,"missing dependencies");
            var fresh=new Installation(root);
            Check(!fresh.Installed && fresh.Preview(Mode.Automatic,"Base",false).EnableTotal && !File.Exists(file),"first run preview is read only");
            bool rolledBack=false;
            try{fresh.Commit(Mode.Automatic,"Base",false,delegate{throw new IOException("simulated startup failure");});}
            catch(IOException){rolledBack=true;}
            Check(rolledBack && !File.Exists(file) && !File.Exists(fresh.Plugin) && !File.Exists(fresh.Prefs),"first run rollback");
            bool started=false;
            fresh.Commit(Mode.Automatic,"Base",false,delegate{started=true;},true);
            Check(started && new Installation(root).StartsWithWindows,"closed host launches after installation");
            File.Delete(fresh.Plugin);
            File.Delete(fresh.Prefs);
            File.WriteAllText(file,Profile,Encoding.Unicode);
            byte[] first=File.ReadAllBytes(file);
            var setup=new Installation(root);
            Check(setup.Selected==Mode.Automatic,"initial selection");
            bool failed=false;
            try{setup.Commit(Mode.Automatic,"",false,delegate {throw new IOException("test rollback");});}
            catch(IOException){failed=true;}
            Check(failed && first.SequenceEqual(File.ReadAllBytes(file)) && !File.Exists(setup.Plugin) &&
                !File.Exists(setup.Prefs),"restoration after failure");
            setup.Commit(Mode.Automatic,"",false,null);
            Check(first.SequenceEqual(File.ReadAllBytes(Path.Combine(setup.Backup,"MSIAfterburner.cfg"))),"backup");
            Check(File.ReadAllText(file,Encoding.Unicode)==p.Profile,"UTF16");
            Check(File.ReadAllBytes(setup.Plugin).SequenceEqual(File.ReadAllBytes(@"out\BaseFPS.dll")),"embedded DLL");
            setup.Commit(Mode.Standalone,"",false,null);
            Check(new Installation(root).Selected==Mode.Standalone,"standalone remembered");
            setup.Commit(Mode.Custom,"Games",true,null);
            Check(new Installation(root).CurrentGroup=="Games","custom remembered");
            TestRestore(root,file);
            TestUninstall(root,file);
            byte[] originalPlugin=File.ReadAllBytes(setup.Plugin);
            File.WriteAllText(setup.Plugin,"unrelated plugin");
            bool rejected=false;
            try{setup.Commit(Mode.Automatic,"",false,null);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected && File.ReadAllText(setup.Plugin)=="unrelated plugin","unrecognized DLL protected");
            File.WriteAllBytes(setup.Plugin,originalPlugin);
            if(args.Contains("--local")){
                var installed=new Installation(Installation.FindRoot());
                // The style was made on this PC, so applying it here must not change the look.
                var mine=new Ini(new Document(File.ReadAllBytes(installed.Profile)).Text);
                var styled=new Ini(installed.Preview(Mode.Automatic,"",false,true).Profile);
                foreach(string section in mine.Sections().Where(s=>s=="OSDLayout1"||s.StartsWith("Source ")))
                    foreach(string key in new[]{"ShowInOSD","Group","OSDItemType","FormatHeader","GroupColorTag","ValueColorTag","UnitsColorTag",
                        "ValueAlignmentTag","GraphColorTag","ValueSizeTag","GroupNameSeparator","GroupDataSeparator","GraphWidth"})
                        if(mine.Get(section,key)!=styled.Get(section,key))
                            Console.WriteLine("Style differs: [{0}] {1} {2} -> {3}",section,key,mine.Get(section,key),styled.Get(section,key));
                var deps=new Requirements(installed.Root,Requirements.ServerRoot());
                Check(deps.Problem==null,"validate dependencies");
                Check(new Requirements(installed.Root,root).Problem.Contains("RTSS"),"missing RTSS");
                Console.WriteLine("RTSS running {0}, Base FPS sensor registered {1}",Requirements.ServerRunning(),
                    Requirements.Ready(installed.Preview(Mode.Automatic,"Base",false)));
                // Style and restore a disposable copy of this PC's real profile.
                File.Copy(installed.Profile,file,true);
                var copy=new Installation(root);
                copy.Commit(Mode.Automatic,"",false,null);
                string own=new Document(File.ReadAllBytes(file)).Text;
                new Installation(root).Commit(Mode.Automatic,"",false,null,false,true);
                new Installation(root).Commit(Mode.Automatic,"",false,null,false,false,true);
                Check(new Document(File.ReadAllBytes(file)).Text==own,"own profile restored exactly");
                File.WriteAllText(file,Profile,Encoding.Unicode);
                // Exercise upgrading a disposable copy, never the real installation.
                var testInstall=new Installation(root);
                File.Copy(installed.Plugin,testInstall.Plugin,true);
                var oldDll=File.ReadAllBytes(testInstall.Plugin);
                testInstall.Commit(Mode.Automatic,"Base",false,null);
                Check(File.ReadAllBytes(testInstall.Plugin).SequenceEqual(originalPlugin),"local upgrade");
                Check(oldDll.SequenceEqual(File.ReadAllBytes(Path.Combine(testInstall.Backup,"BaseFPS.dll"))),"upgrade backup");
                var result=installed.Preview(Mode.Automatic,"Base",false);
                var doc=new Document(File.ReadAllBytes(installed.Profile));
                Check(!result.Fallback,"existing inline profile");
                Console.WriteLine("Current profile identical after Auto: "+(result.Profile==doc.Text));
                Check(new Ini(result.Profile).Get("Source Base FPS","Group")==new Ini(doc.Text).Get("Source Framerate","Group"),"live group");
                string bare=doc.Text.Replace("[OSDLayout1]","[UnusedLayout]");
                Check(Layout.Make(bare,new Document(File.ReadAllBytes(installed.Defaults)).Text,Mode.Automatic,"",false)
                    .Profile.Contains("<C2>:50,51,52,53,54,55,56,B5E"),"factory style inheritance");
            }
            if(args.Contains("--preview")){
                Application.EnableVisualStyles();
                string firstRoot=Path.Combine(root,"fresh");
                Directory.CreateDirectory(Path.Combine(firstRoot,"Plugins","Monitoring"));
                File.WriteAllText(Path.Combine(firstRoot,"MSIAfterburner.cfg"),Defaults);
                using(var firstForm=new Setup(new Installation(firstRoot))){
                    firstForm.ShowInTaskbar=false;
                    firstForm.StartPosition=FormStartPosition.Manual;
                    firstForm.Location=new Point(-30000,-30000);
                    firstForm.Show();
                    Application.DoEvents();
                    Check(!firstForm.Controls.OfType<LinkLabel>().Single().Visible,"no uninstall before install");
                    using(var img=new Bitmap(firstForm.Width,firstForm.Height)){
                        firstForm.DrawToBitmap(img,new Rectangle(Point.Empty,firstForm.Size));
                        img.Save("out/FirstRun.png");
                    }
                    firstForm.Close();
                }
                new Installation(root).Commit(Mode.Automatic,"",false,null,false,true);
                using(var form=new Setup(new Installation(root))){
                    form.ShowInTaskbar=false;
                    form.StartPosition=FormStartPosition.Manual;
                    form.Location=new Point(-30000,-30000);
                    form.Show();
                    form.Controls.OfType<CheckBox>().First(b=>b.Text.Contains("style")).Checked=true;
                    Application.DoEvents();
                    var link=form.Controls.OfType<LinkLabel>().Single();
                    Check(link.Visible && !form.Controls.Cast<Control>().Any(c=>c!=link && c.Visible && c.Bounds.IntersectsWith(link.Bounds)),"uninstall link not covered");
                    using(var img=new Bitmap(form.Width,form.Height)){
                        form.DrawToBitmap(img,new Rectangle(Point.Empty,form.Size));
                        img.Save("out/Style.png");
                    }
                    form.Close();
                }
                foreach(Mode mode in Enum.GetValues(typeof(Mode))){
                    setup.Commit(mode,"Games",false,null);
                    using(var form=new Setup(new Installation(root))){
                        form.ShowInTaskbar=false;
                        form.StartPosition=FormStartPosition.Manual;
                        form.Location=new Point(-30000,-30000);
                        form.Show();
                        Application.DoEvents();
                        using(var img=new Bitmap(form.Width,form.Height)){
                            form.DrawToBitmap(img,new Rectangle(Point.Empty,form.Size));
                            img.Save("out/"+mode+".png");
                        }
                        form.Close();
                    }
                }
            }
            Console.WriteLine("{0} layout and installation checks passed",checks);
        }
    }
}
