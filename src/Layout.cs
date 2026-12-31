using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BaseFps {
    internal enum Mode { Automatic, Standalone, Custom }

    // Preserve section order, whitespace, comments, line endings and encoding.
    internal sealed class Ini {
        readonly List<string> lines;
        readonly string newline;
        readonly bool trailing;
        static readonly Regex Header = new Regex(@"^\s*\[([^\]]+)\]\s*$");
        internal Ini(string text) {
            newline = text.Contains("\r\n") ? "\r\n" : "\n";
            trailing = text.Length == 0 || text.EndsWith("\n");
            lines = Regex.Split(text, @"\r?\n").ToList();
            if (trailing) lines.RemoveAt(lines.Count-1);
        }
        internal static bool Eq(string a, string b) {
            return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        }
        internal IEnumerable<string> Sections() {
            foreach (string line in lines) {
                Match m = Header.Match(line);
                if (m.Success) yield return m.Groups[1].Value.Trim();
            }
        }
        int Find(string section, string key, out int end) {
            bool inside=false;
            int found=-1;
            end=-1;
            for (int i=0;i<lines.Count;i++) {
                var m=Header.Match(lines[i]);
                if (m.Success) {
                    inside=Eq(m.Groups[1].Value.Trim(),section);
                    if (inside) {
                        if (end>=0) throw new InvalidOperationException("Duplicate section ["+section+"].");
                        end=i+1;
                    }
                    continue;
                }
                if (!inside) continue;
                string line=lines[i];
                int split=line.IndexOf('=');
                if (split<1 || line.TrimStart().StartsWith(";")) continue;
                end=i+1;
                if (!Eq(line.Substring(0,split).Trim(),key)) continue;
                if (found>=0) throw new InvalidOperationException("Duplicate setting "+key+" in ["+section+"].");
                found=i;
            }
            return found;
        }
        internal string Get(string section,string key,string fallback="") {
            int end;
            int pos=Find(section,key,out end);
            return pos<0 ? fallback : lines[pos].Substring(lines[pos].IndexOf('=')+1).Trim();
        }
        internal void Set(string section,string key,string value) {
            if (value.IndexOfAny(new[]{'\r','\n','\0'})>=0) throw new ArgumentException("Invalid line break.");
            int end;
            int pos=Find(section,key,out end);
            if (pos>=0) {
                string line=lines[pos];
                int start=line.IndexOf('=')+1;
                while(start<line.Length && Char.IsWhiteSpace(line[start])) start++;
                if (line.Substring(start).TrimEnd()!=value) lines[pos]=line.Substring(0,start)+value;
            } else {
                if (end<0) {lines.Add("["+section+"]"); end=lines.Count;}
                lines.Insert(end,key+"="+value);
            }
        }
        internal void RemoveSection(string section) {
            int head=lines.FindIndex(l=>{var m=Header.Match(l);return m.Success && Eq(m.Groups[1].Value.Trim(),section);});
            if(head<0) return;
            int end=head+1;
            while(end<lines.Count && !Header.IsMatch(lines[end])) end++;
            lines.RemoveRange(head,end-head);
        }
        // Drops the section header too when nothing else is left in it.
        internal void Remove(string section,string key) {
            int end;
            int pos=Find(section,key,out end);
            if(pos<0) return;
            lines.RemoveAt(pos);
            int head=lines.FindIndex(l=>{var m=Header.Match(l);return m.Success && Eq(m.Groups[1].Value.Trim(),section);});
            if(head==lines.Count-1 || Header.IsMatch(lines[head+1])) lines.RemoveAt(head);
        }
        public override string ToString() {
            return string.Join(newline,lines)+(trailing ? newline : "");
        }
    }

    internal sealed class Plan {
        internal string Profile, Reason, Group;
        internal Mode Effective;
        internal bool Show, EnableTotal;
        internal bool Fallback { get { return Reason.Length>0; } }
    }

    internal static class Layout {
        static readonly string[] Own={"Base FPS","Frame gen multiplier","Base FPS quality"};
        // Takes BaseFPS out of a profile and leaves everything else as it is.
        // A layout rule that setup copied from Afterburner's defaults stays: it
        // changes nothing, and it could just as well have been the user's own.
        internal static string Without(string original) {
            if(original.Length==0) return original;
            var cfg=new Ini(original);
            string all=cfg.Get("Settings","Sources",null);
            if(all!=null) cfg.Set("Settings","Sources",string.Join(",",all.Split(',').Where(s=>!Own.Any(o=>IsSource(s,o)))));
            foreach(string own in Own) cfg.RemoveSection("Source "+own);
            cfg.Remove("Monitoring","BaseFPS.dll");
            foreach(string section in cfg.Sections().Where(s=>Regex.IsMatch(s,@"^OSDLayout\d+$",RegexOptions.IgnoreCase)).ToList())
                foreach(string key in Styles) {
                    string old=cfg.Get(section,key,null);
                    if(old==null || old.IndexOf(Id,StringComparison.OrdinalIgnoreCase)<0) continue;
                    try {cfg.Set(section,key,Style(old,false,false));}
                    catch(FormatException) {} // Not written by setup.
                }
            return cfg.ToString();
        }
        const string Source="Source Base FPS", Main="Source Framerate", Id="B5E";
        static readonly string[] Styles={"GroupColorTag","GroupSizeTag","ValueColorTag",
            "UnitsColorTag","ValueSizeTag","UnitsSizeTag","ValueAlignmentTag","UnitsAlignmentTag"};
        static bool IsSource(string token,string name) {
            return Ini.Eq(token.Trim().TrimStart('+','-'),name);
        }

        // Afterburner selectors are hex sensor IDs. Keep all unrelated selectors
        // intact. The text within a tag may itself include commas.
        internal static string Style(string rule,bool mirror,bool alignment) {
            if (String.IsNullOrEmpty(rule)) return rule;
            var result=new List<string>();
            bool compact=false;
            foreach(string part in rule.Split(';')) {
                int split=part.LastIndexOf(':');
                if (split<0) {result.Add(part); continue;}
                string tag=part.Substring(0,split);
                var ids=part.Substring(split+1).Split(',').ToList();
                if(ids.Any(s=>!Regex.IsMatch(s.Trim(),@"^[a-fA-F0-9]{1,8}$")))
                    throw new FormatException("Unknown sensor tag syntax.");
                bool match=ids.Any(s=>Ini.Eq(s.Trim(),"50"));
                ids.RemoveAll(s=>Ini.Eq(s.Trim(),Id));
                if(mirror && match) {
                    // The built-in FPS counter reserves a full numeric column.
                    // Avoid applying that extra leading column to the second value.
                    if(alignment && tag==@"<A0>\r") compact=true;
                    else ids.Add(Id);
                }
                if(ids.Count>0) result.Add(tag+":"+string.Join(",",ids));
            }
            if (compact) {
                int i=result.FindIndex(s=>s.StartsWith("<A>:",StringComparison.Ordinal));
                if(i<0) result.Add("<A>:"+Id);
                else result[i]+=","+Id;
            }
            return string.Join(";",result);
        }

        internal static Plan Make(string original,string defaults,Mode mode,string custom,bool manualOSD,bool startAtLogin=false,bool preset=false) {
            var cfg=new Ini(original);
            var def=new Ini(defaults);
            var list=cfg.Get("Settings","Sources").Split(',').Where(s=>s.Trim().Length>0).ToList();
            if(list.Count==0 && original.Length>0 && !cfg.Sections().Any(s=>Ini.Eq(s,"Settings")))
                throw new InvalidOperationException("Afterburner could not read the monitoring profile. Check its format before retrying.");
            if(preset) return Make(Preset.Apply(original),defaults,Mode.Automatic,custom,manualOSD,startAtLogin);
            int oldIndex=list.FindIndex(s=>IsSource(s,"Base FPS"));
            list.RemoveAll(s=>IsSource(s,"Base FPS"));
            int index=list.FindIndex(s=>IsSource(s,"Framerate"));
            string number=cfg.Get("Settings","OSDLayout",def.Get("Settings","OSDLayout","1"));
            string section="OSDLayout"+number;
            string group=cfg.Get(Main,"Group");
            if (group.Length==0) group="<APP>";
            string reason="";
            var edits=new Dictionary<string,string>();
            if (mode==Mode.Automatic) {
                if(cfg.Get(Main,"OSDItemType","0")!="0")
                    reason="Framerate uses a graph or a mixed display.";
                else if(!Regex.IsMatch(number,@"^\d{1,3}$") ||
                        (!def.Sections().Any(s=>Ini.Eq(s,section)) && !cfg.Sections().Any(s=>Ini.Eq(s,section))))
                    reason="The active layout is unknown.";
                else if(group.Length>255 || group.Contains("<FR>") || group.Contains("<OBJ>"))
                    reason="This FPS group uses a custom embedded counter.";
                else {
                    try {
                        foreach (string key in Styles) {
                            string old=cfg.Get(section,key,def.Get(section,key));
                            string next=Style(old,true,key=="ValueAlignmentTag");
                            if(next!=old) edits[key]=next;
                        }
                    } catch(FormatException) {reason="This layout uses an unfamiliar formatting rule.";}
                }
            }
            Mode actual=reason.Length==0 ? mode : Mode.Standalone;
            bool enableTotal=false;
            if(actual==Mode.Automatic) {
                enableTotal=index<0 || list[index].TrimStart().StartsWith("-") || cfg.Get(Main,"ShowInOSD")!="1";
                if(index<0) {
                    index=list.FindLastIndex(s=>!s.TrimStart().StartsWith("-"))+1;
                    list.Insert(index,"+Framerate");
                } else if(list[index].TrimStart().StartsWith("-")) list[index]="+Framerate";
                if(enableTotal) cfg.Set(Main,"ShowInOSD","1");
                foreach(var edit in edits) cfg.Set(section,edit.Key,edit.Value);
            } else if(actual==Mode.Standalone) {
                // A distinct group prevents a merge even if someone already has a "Base" group.
                var groups=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string s in cfg.Sections().Where(s=>s.StartsWith("Source ",StringComparison.OrdinalIgnoreCase)
                    && !Ini.Eq(s,Source))) groups.Add(cfg.Get(s,"Group"));
                group="Base";
                for(int k=1;groups.Contains(group);k++) group=k==1 ? "Base FPS" : "Base "+k;
            } else {
                group=(custom ?? "").Trim();
                if(group.Length==0) group="Base";
                if(group.Length>255 || group.IndexOfAny(new[]{'\r','\n','\0'})>=0)
                    throw new ArgumentException("Use a group name of up to 255 characters on one line.");
            }
            bool show=actual!=Mode.Custom || manualOSD;
            int insert=actual==Mode.Automatic ? index+1 :
                (actual==Mode.Custom && oldIndex>=0 ? Math.Min(oldIndex,list.Count) : list.FindLastIndex(s=>!s.TrimStart().StartsWith("-"))+1);
            list.Insert(insert,"+Base FPS");
            cfg.Set("Settings","Sources",string.Join(",",list));
            if(startAtLogin && cfg.Get("Settings","StartWithWindows","0")!="1") {
                cfg.Set("Settings","StartWithWindows","1");
                cfg.Set("Settings","StartMinimized","1");
            }
            cfg.Set("Monitoring","BaseFPS.dll","1");
            cfg.Set(Source,"ShowInOSD",show?"1":"0");
            cfg.Set(Source,"Group",group);
            if(actual!=Mode.Custom || cfg.Get(Source,"OSDItemType").Length==0)
                cfg.Set(Source,"OSDItemType","0");
            return new Plan {Profile=cfg.ToString(), Group=group, Reason=reason, Effective=actual, Show=show, EnableTotal=enableTotal};
        }
    }
}
