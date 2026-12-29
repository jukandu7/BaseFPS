using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace BaseFps {
    internal sealed class Setup : Form {
        readonly Installation app;
        readonly RadioButton[] choices=new RadioButton[3];
        readonly TextBox group=new TextBox();
        readonly CheckBox show=new CheckBox();
        readonly Button apply=new Button();
        readonly Panel preview=new Panel();
        readonly Label note;
        readonly Color ink=Color.FromArgb(23,35,49), muted=Color.FromArgb(68,85,101),
                          accent=Color.FromArgb(0,105,83);
        Plan plan;
        Mode Selection {
            get {return choices[1].Checked ? Mode.Standalone : (choices[2].Checked?Mode.Custom:Mode.Automatic);}
        }
        Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
            var c=new Label{Text=text,ForeColor=color,AutoEllipsis=true,UseMnemonic=false,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            c.SetBounds(x,y,w,h);
            Controls.Add(c);
            return c;
        }
        internal Setup(Installation installation){
            app=installation;
            SuspendLayout();
            Text="BaseFPS  /  MSI Afterburner";
            Font=new Font("Segoe UI",10);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            BackColor=Color.White;
            ForeColor=ink;
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            ShowIcon=false;
            ClientSize=new Size(558,602);
            Caption(app.Installed?"BASEFPS   /   DISPLAY SETTINGS":"BASEFPS   /   PLUGIN SETUP",24,18,502,21,9,accent,true);
            Caption("Where should base FPS appear?",23,42,521,40,19,ink,true);
            string[] titles={"Automatic inline","Standalone","Custom"};
            string[] details={"Match the current FPS row. Use a separate row if needed.",
                "Show the base rate on its own line when frame generation is detected.",
                "Choose a group or let RTSS OverlayEditor place the sensor."};
            for(int n=0;n<3;n++){
                int y=96+61*n;
                var r=choices[n]=new RadioButton{Text=titles[n],Font=new Font("Segoe UI",11,FontStyle.Bold)};
                r.SetBounds(27,y,483,26);
                Controls.Add(r);
                Caption(details[n],45,y+26,498,24,10,muted);
            }
            show.Text="Show in Afterburner OSD";
            show.SetBounds(46,276,214,29);
            show.Checked=app.CurrentOSD;
            Controls.Add(show);
            Caption("Group",270,281,48,26,10,muted);
            group.AccessibleName="Afterburner group";
            group.SetBounds(325,277,207,28);
            group.MaxLength=255;
            group.Text=app.CurrentGroup;
            Controls.Add(group);
            preview.SetBounds(26,325,506,102);
            preview.BackColor=ink;
            preview.Paint+=DrawExample;
            Controls.Add(preview);
            note=Caption("",24,439,510,54,10,accent);
            Caption("Setup backs up your profile and restarts Afterburner if it is running.",24,503,511,33,9,muted);
            var cancel=new Button{Text="Cancel",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
            cancel.FlatAppearance.BorderColor=Color.LightGray;
            cancel.SetBounds(246,544,102,38);
            Controls.Add(cancel);
            apply.SetBounds(358,544,174,38);
            apply.Text=app.Installed?"Apply settings":"Install plugin";
            apply.BackColor=accent;
            apply.ForeColor=Color.White;
            apply.FlatStyle=FlatStyle.Flat;
            apply.FlatAppearance.BorderSize=0;
            apply.Font=new Font("Segoe UI",10,FontStyle.Bold);
            Controls.Add(apply);
            AcceptButton=apply; CancelButton=cancel;
            choices[(int)app.Selected].Checked=true;
            foreach(var r in choices) r.CheckedChanged+=delegate{RefreshPlan();};
            show.CheckedChanged+=delegate{RefreshPlan();};
            group.TextChanged+=delegate{RefreshPlan();};
            apply.Click+=Apply;
            RefreshPlan();
            ResumeLayout(true);
        }
        void RefreshPlan(){
            show.Enabled=Selection==Mode.Custom;
            group.Enabled=show.Enabled && show.Checked;
            try {
                plan=app.Preview(Selection,group.Text,show.Checked);
                apply.Enabled=true;
                note.ForeColor=plan.Fallback?Color.SaddleBrown:accent;
                note.Text=plan.Fallback ? plan.Reason+" Setup will use Standalone." :
                    Selection==Mode.Automatic ? "The base number will follow your FPS font size and colors. Reapply after switching layouts." :
                    Selection==Mode.Standalone ? "The existing FPS row stays in place. Base FPS gets a separate group." :
                    show.Checked ? "You can fine-tune this group in Afterburner’s Monitoring tab." :
                    "Add Base FPS as an MSI Afterburner data source in RTSS OverlayEditor. The plugin will not add its own row.";
            } catch(Exception ex) {plan=null;apply.Enabled=false; note.ForeColor=Color.Firebrick;note.Text=ex.Message;}
            preview.Invalidate();
        }
        void DrawExample(object sender,PaintEventArgs e){
            var g=e.Graphics;
            float scale=preview.ClientSize.Width/506f;
            using(var small=new Font("Segoe UI",8,FontStyle.Bold))
            using(var number=new Font("Consolas",14,FontStyle.Bold))
            using(var green=new SolidBrush(Color.FromArgb(93,238,184)))
            using(var grey=new SolidBrush(Color.FromArgb(171,193,211))){
                g.DrawString("EXAMPLE   /   FRAME GENERATION ON",small,grey,15*scale,10*scale);
                if(plan==null)return;
                bool separate=plan.Effective==Mode.Standalone || plan.Effective==Mode.Custom && plan.Show;
                int y=separate?33:46;
                g.DrawString("FPS",number,green,15*scale,y*scale);
                g.DrawString("120 FPS",number,Brushes.White,147*scale,y*scale);
                if(!plan.Show)g.DrawString("Base FPS via RTSS",Font,grey,302*scale,49*scale);
                else if(!separate)g.DrawString("40 BASE",number,green,302*scale,y*scale);
                else {
                    string label=Regex.Replace(plan.Group,@"<[^>]*>","").Replace(@"\n"," ");
                    if(label.Length>10)label=label.Substring(0,9)+"…";
                    g.DrawString(label,number,green,15*scale,63*scale);
                    g.DrawString(plan.Effective==Mode.Standalone?" 40 FPS":" 40 BASE",number,Brushes.White,147*scale,63*scale);
                }
            }
        }
        void Apply(object sender,EventArgs e){
            if(plan==null)return;
            Enabled=false; UseWaitCursor=true;
            try {
                var result=app.Apply(Selection,group.Text,show.Checked);
                string where=result.Effective==Mode.Automatic?"Automatic inline":result.Effective.ToString();
                MessageBox.Show(this,"BaseFPS is ready. Selected placement  •  "+where+
                    (result.Fallback?"\n"+result.Reason:"")+
                    (app.Backup==""?"":"\n\nBackup folder\n"+app.Backup)+
                    "\n\nRun this setup again to change modes.","BaseFPS",MessageBoxButtons.OK,MessageBoxIcon.Information);
                Close();
            } catch(Exception ex) {
                MessageBox.Show(this,ex.Message+(app.Backup==""?"":"\n\nBackup folder\n"+app.Backup),
                    "BaseFPS setup",MessageBoxButtons.OK,MessageBoxIcon.Error);
            } finally {if(!IsDisposed){Enabled=true;UseWaitCursor=false;}}
        }
        [STAThread] static int Main(string[] args){
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool auto=args.Length==1 && args[0]=="--apply-automatic";
            try {
                var target=new Installation(Installation.FindRoot());
                if(auto){
                    var result=target.Apply(Mode.Automatic,target.CurrentGroup,target.CurrentOSD);
                    return result.Fallback?2:0;
                }
                Application.Run(new Setup(target));
                return 0;
            } catch(Exception ex) {
                if(!auto) MessageBox.Show(ex.Message,"BaseFPS setup",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
