using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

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
            foreach(string other in new[]{Profile.Replace("ShowInOSD=1","ShowInOSD=0"),
                Profile.Replace("+Framerate","-Framerate"),Profile.Replace("+Framerate,",""),
                Profile.Replace("OSDItemType=0","OSDItemType=1"),Profile.Replace("OSDLayout=1","OSDLayout=90"),
                Profile.Replace("<C2>:50,51","<C2>:!unknown")}){
                var fallback=Auto(other);
                Check(fallback.Fallback && fallback.Effective==Mode.Standalone && fallback.Show,"fallback");
                Check(fallback.Profile.Contains("Group=Base\r\n") && !fallback.Profile.Contains("B5E"),"safe fallback");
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
            string root=Path.Combine("out","test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root,"Profiles"));
            Directory.CreateDirectory(Path.Combine(root,"Plugins","Monitoring"));
            string file=Path.Combine(root,"Profiles","MSIAfterburner.cfg");
            File.WriteAllText(Path.Combine(root,"MSIAfterburner.cfg"),Defaults);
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
            byte[] originalPlugin=File.ReadAllBytes(setup.Plugin);
            File.WriteAllText(setup.Plugin,"unrelated plugin");
            bool rejected=false;
            try{setup.Commit(Mode.Automatic,"",false,null);}
            catch(InvalidOperationException){rejected=true;}
            Check(rejected && File.ReadAllText(setup.Plugin)=="unrelated plugin","unrecognized DLL protected");
            File.WriteAllBytes(setup.Plugin,originalPlugin);
            if(args.Contains("--local")){
                var installed=new Installation(Installation.FindRoot());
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
