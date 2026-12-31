using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BaseFps {
    // Optional overlay style. It restyles the user's own sensors, so nothing
    // depends on the hardware of the PC where the style was made.
    internal static class Preset {
        internal const string Main=@"<C=FF808080><S=70><APP>\n<C=FF00FF00><S=100>FPS";
        const string Section="OSDLayout1";
        static readonly string[,] Style={
            {"FormatHeader","<C0=00FF40><C1=FF8000><C2=00FF00><C3=808080><C4=FFFFFF><C250=FFFF00><A0=-4><A1=5><S0=-50><S1=50>"},
            {"ValueAlignmentTag",@"<A0>;<A>:70,71,72,74,75;<A0>\r:50,51,52,53,54,55,56"},
            {"UnitsAlignmentTag","<A1>"},
            {"GroupColorTag","<C0>;<C1>:80,90,91,92,93,A0,F1,F2,F3,F4,F5,F6,F7,FF,100;<C2>:50,51,52,53,54,55,56"},
            {"ValueColorTag","<C4>:50,51,52,54,56,53,55"},
            {"AlarmColorTag","<C3>"},
            {"UnitsColorTag","<C2>:50,53,55;<C4>:51,52,54,56"},
            {"GraphColorTag","<C0>;<C1>:80,90,91,92,93,A0,F1,F2,F3,F4,F5,F6,F7,FF,100;<C2>:50,51,52,53,54,55,56"},
            {"GroupSizeTag",""},
            {"IndexSizeTag","<S0>"},
            {"ValueSizeTag","<S1>:70,71,72,74,75"},
            {"UnitsSizeTag","<S1>"},
            {"GraphSizeTag","<S1>"},
            {"PrologSeparator","\"\""},
            {"Prolog0Separator","\"\""},
            {"Prolog1Separator","\"\""},
            {"Prolog2Separator","\"\""},
            {"GroupDataSeparator","\" \""},
            {"GroupNameSeparator","\"\\t \""},
            {"EpilogSeparator","\"\""},
            {"GroupSeparator",""},
            {"GraphSeparator",""},
            {"GraphWidth","-10"},
            {"GraphWidthEmbedded","-4"},
            {"GraphHeight","-2"},
            {"GraphMargin","1"},
            {"GraphStyle","0"},
            {"GraphLabel","3"},
            {"GraphPlacement","2"}
        };
        // Sensor, group, item type (1 is a graph). # is the chosen GPU.
        static readonly string[,] Sensors={
            {"# usage","GPU","0"},{"# temperature","GPU","0"},{"# power","GPU","0"},{"# core clock","GPU","0"},
            {"# memory usage","VRAM","0"},{"CPU usage","CPU","0"},{"CPU temperature","CPU","0"},{"RAM usage","","0"},
            {"Framerate",Main,"0"},{"Frametime","","1"},{"Framerate Avg","AVG","0"},{"Framerate 1% Low","1%","0"}
        };
        static string Name(string token) {return token.Trim().TrimStart('+','-');}

        // Afterburner names sensors "GPU usage" with one GPU and "GPU2 usage"
        // with several. Prefer the GPU already on the overlay, then the one
        // with the most sensors, which is normally the graphics card in use.
        internal static string Gpu(Ini cfg,IList<string> list) {
            var found=new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
            foreach(string token in list) {
                var m=Regex.Match(Name(token),@"^(GPU\d*) (.+)$",RegexOptions.IgnoreCase);
                if(!m.Success) continue;
                string gpu=m.Groups[1].Value;
                if(!found.ContainsKey(gpu)) found[gpu]=new int[2];
                if(token.Trim().StartsWith("+") && cfg.Get("Source "+Name(token),"ShowInOSD")=="1") found[gpu][0]++;
                found[gpu][1]++;
            }
            return found.OrderByDescending(p=>p.Value[0]).ThenByDescending(p=>p.Value[1])
                .ThenBy(p=>p.Key,StringComparer.OrdinalIgnoreCase).Select(p=>p.Key).FirstOrDefault() ?? "GPU";
        }

        // Puts back what Apply changed and leaves every other current setting alone.
        internal static string Restore(string current,string saved) {
            var cfg=new Ini(current);
            var old=new Ini(saved);
            Action<string,string> copy=delegate(string section,string key) {
                string value=old.Get(section,key,null);
                if(value==null) cfg.Remove(section,key); else cfg.Set(section,key,value);
            };
            var list=old.Get("Settings","Sources").Split(',').Where(s=>s.Trim().Length>0).ToList();
            // Sensors that appeared since then stay available but off.
            foreach(string token in cfg.Get("Settings","Sources").Split(',').Where(s=>s.Trim().Length>0))
                if(!list.Any(s=>Ini.Eq(Name(s),Name(token)))) list.Add("-"+Name(token));
            cfg.Set("Settings","Sources",string.Join(",",list));
            copy("Settings","OSDLayout");
            for(int i=0;i<Style.GetLength(0);i++) copy(Section,Style[i,0]);
            foreach(string section in cfg.Sections().Concat(old.Sections())
                    .Where(s=>s.StartsWith("Source ",StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                foreach(string key in new[]{"ShowInOSD","Group","Name","OSDItemType"}) copy(section,key);
            return cfg.ToString();
        }

        internal static string Apply(string original) {
            var cfg=new Ini(original);
            var list=cfg.Get("Settings","Sources").Split(',').Where(s=>s.Trim().Length>0).ToList();
            string gpu=Gpu(cfg,list);
            var chosen=new List<string>();
            for(int i=0;i<Sensors.GetLength(0);i++) {
                string name=Sensors[i,0].Replace("#",gpu);
                int index=list.FindIndex(s=>Ini.Eq(Name(s),name));
                // Only the total FPS is added when absent. Afterburner always provides it.
                if(index<0 && name!="Framerate") continue;
                if(index>=0) {name=Name(list[index]); list.RemoveAt(index);}
                chosen.Add("+"+name);
                cfg.Set("Source "+name,"ShowInOSD","1");
                cfg.Set("Source "+name,"Group",Sensors[i,1]);
                cfg.Set("Source "+name,"Name","");
                cfg.Set("Source "+name,"OSDItemType",Sensors[i,2]);
            }
            // Other sensors keep being monitored but leave the overlay.
            foreach(string token in list) {
                string section="Source "+Name(token);
                if(!Ini.Eq(Name(token),"Base FPS") && cfg.Get(section,"ShowInOSD","0")!="0") cfg.Set(section,"ShowInOSD","0");
            }
            cfg.Set("Settings","Sources",string.Join(",",chosen.Concat(list)));
            cfg.Set("Settings","OSDLayout","1");
            for(int i=0;i<Style.GetLength(0);i++) cfg.Set(Section,Style[i,0],Style[i,1]);
            return cfg.ToString();
        }
    }
}
