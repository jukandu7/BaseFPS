using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace BaseFps {
    internal sealed class Setup : Form {
        readonly Installation app;
        readonly ComboBox placement=new ComboBox();
        readonly CheckBox login=new CheckBox();
        readonly CheckBox style=new CheckBox();
        readonly TextBox group=new TextBox();
        readonly CheckBox show=new CheckBox();
        readonly Button apply=new Button();
        readonly Button cancel=new Button();
        readonly Button restore=new Button();
        readonly LinkLabel remove=new LinkLabel();
        readonly Panel preview=new Panel();
        readonly Label note;
        readonly Color ink=Color.FromArgb(23,35,49), muted=Color.FromArgb(68,85,101),
                          accent=Color.FromArgb(0,105,83);
        Plan plan;
        bool applying;
        Mode Selection {
            get {return (Mode)placement.SelectedIndex;}
        }
        Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
            var c=new Label{Text=text,ForeColor=color,AutoEllipsis=true,UseMnemonic=false,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            c.SetBounds(x,y,w,h);
            Controls.Add(c);
            return c;
        }
        // Taken from the build, see Version.cs.
        internal static readonly string Release=typeof(Setup).Assembly.GetName().Version.ToString(3);
        internal Setup(Installation installation){
            app=installation;
            SuspendLayout();
            Text="BaseFPS "+Release+"  /  MSI Afterburner";
            Font=new Font("Segoe UI",10);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            BackColor=Color.White;
            ForeColor=ink;
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            ShowIcon=false;
            ClientSize=new Size(558,560);
            Caption("BASEFPS "+Release+(app.Installed?"   /   DISPLAY SETTINGS":"   /   PLUGIN SETUP"),24,18,400,21,9,accent,true);
            Caption(app.Installed?"Base FPS display":"Add Base FPS to Afterburner",23,44,510,40,19,ink,true);
            Caption("Placement",24,99,123,28,10,ink,true);
            placement.SetBounds(154,96,378,30);
            placement.DropDownStyle=ComboBoxStyle.DropDownList;
            placement.AccessibleName="Placement";
            placement.Items.AddRange(new object[]{"Automatic inline (recommended)","Standalone row","Custom"});
            placement.SelectedIndex=(int)app.Selected;
            Controls.Add(placement);
            show.Text="Show in Afterburner OSD";
            show.SetBounds(26,256,221,29);
            show.Checked=app.CurrentOSD;
            Controls.Add(show);
            var label=Caption("Group",258,261,61,26,10,muted);
            group.AccessibleName="Afterburner group";
            group.SetBounds(325,257,207,28);
            group.MaxLength=255;
            group.Text=app.CurrentGroup;
            Controls.Add(group);
            preview.SetBounds(26,142,506,102);
            preview.BackColor=ink;
            preview.Paint+=DrawExample;
            Controls.Add(preview);
            note=Caption("",24,299,510,54,10,accent);
            style.Text="Use the BaseFPS creator’s overlay style (optional)";
            style.SetBounds(26,352,502,30);
            Controls.Add(style);
            login.Text=app.StartsWithWindows ? "Afterburner already starts with Windows" :
                "Start Afterburner minimized when I sign in";
            login.SetBounds(26,384,502,30);
            login.Checked=app.StartsWithWindows;
            login.Enabled=!app.StartsWithWindows;
            Controls.Add(login);
            Caption("Setup backs up your settings, starts RTSS and opens or restarts Afterburner. Both programs must stay open for the overlay.",24,424,511,57,10,muted);
            cancel.Text="Cancel";
            cancel.DialogResult=DialogResult.Cancel;
            cancel.FlatStyle=FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor=Color.LightGray;
            cancel.SetBounds(218,497,102,40);
            Controls.Add(cancel);
            remove.Text="Uninstall";
            remove.LinkColor=remove.ActiveLinkColor=muted;
            remove.TextAlign=ContentAlignment.TopRight;
            remove.SetBounds(432,18,100,22);
            remove.Visible=app.Installed;
            remove.LinkClicked+=Uninstall;
            Controls.Add(remove);
            restore.Text="Restore previous overlay";
            restore.FlatStyle=FlatStyle.Flat;
            restore.FlatAppearance.BorderColor=Color.LightGray;
            restore.SetBounds(26,497,180,40);
            restore.Visible=app.CanRestore;
            restore.Click+=Restore;
            Controls.Add(restore);
            apply.SetBounds(332,497,200,40);
            apply.Text=app.Installed?"Apply settings":"Install BaseFPS";
            apply.BackColor=accent;
            apply.ForeColor=Color.White;
            apply.FlatStyle=FlatStyle.Flat;
            apply.FlatAppearance.BorderSize=0;
            apply.Font=new Font("Segoe UI",10,FontStyle.Bold);
            Controls.Add(apply);
            AcceptButton=apply; CancelButton=cancel;
            Action update=delegate{
                bool custom=Selection==Mode.Custom && !style.Checked;
                placement.Enabled=!style.Checked;
                label.Visible=group.Visible=show.Visible=custom;
                if(!custom) {
                    note.Top=preview.Bottom+(int)(16*preview.Width/506f);
                    note.Height=style.Top-note.Top;
                } else {
                    note.Top=show.Bottom+(int)(10*preview.Width/506f);
                    note.Height=style.Top-note.Top;
                }
                RefreshPlan();
            };
            placement.SelectedIndexChanged+=delegate{update();};
            style.CheckedChanged+=delegate{update();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(applying)e.Cancel=true;};
            show.CheckedChanged+=delegate{RefreshPlan();};
            group.TextChanged+=delegate{RefreshPlan();};
            apply.Click+=Apply;
            update();
            ResumeLayout(true);
        }
        void RefreshPlan(){
            show.Enabled=Selection==Mode.Custom;
            group.Enabled=show.Enabled && show.Checked;
            try {
                plan=app.Preview(Selection,group.Text,show.Checked,style.Checked);
                apply.Enabled=true;
                note.ForeColor=plan.Fallback?Color.SaddleBrown:accent;
                if(style.Checked && !plan.Fallback)
                    note.Text="Replaces your overlay’s colors, order and visible stats with this style. Your current settings are backed up first. "+
                        "Stats your PC does not provide are skipped. Text size, font and position stay as set in RTSS.";
                else note.Text=plan.Fallback ? plan.Reason+" Setup will use Standalone." :
                    Selection==Mode.Automatic ? (plan.EnableTotal ?
                    "Setup will turn on the FPS counter and show base FPS beside it when frame generation is detected." :
                    "Base FPS will match your existing FPS row. It appears when the plugin detects frame generation.") :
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
                if(style.Checked && !plan.Fallback){DrawStyle(g,scale);return;}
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
        void DrawStyle(Graphics g,float scale){
            // Sample values in the style's own colors.
            string[,] rows={{"GPU","97 %  61 °C  240 W  2800 MHz"},{"VRAM","8200 MB"},{"CPU","45 %  62 °C"},{"RAM","14200 MB"}};
            using(var font=new Font("Consolas",9,FontStyle.Bold))
            using(var name=new SolidBrush(Color.FromArgb(0,255,64)))
            using(var orange=new SolidBrush(Color.FromArgb(255,128,0)))
            using(var fps=new SolidBrush(Color.FromArgb(0,255,0))){
                for(int i=0;i<4;i++){
                    float y=(28+17*i)*scale;
                    g.DrawString(rows[i,0],font,i<2?name:orange,15*scale,y);
                    g.DrawString(rows[i,1],font,orange,56*scale,y);
                }
                string[,] frames={{"FPS","120","FPS"},{"AVG","118","FPS"},{"1%","96","FPS"}};
                for(int i=0;i<3;i++){
                    float y=(28+17*i)*scale;
                    g.DrawString(frames[i,0],font,fps,300*scale,y);
                    g.DrawString(frames[i,1],font,Brushes.White,340*scale,y);
                    g.DrawString(frames[i,2],font,i==0?fps:Brushes.White,370*scale,y);
                }
                g.DrawString("60",font,Brushes.White,410*scale,28*scale);
                g.DrawString("BASE",font,fps,432*scale,28*scale);
            }
        }
        async void Uninstall(object sender,EventArgs e){
            if(applying || MessageBox.Show(this,"Remove BaseFPS from MSI Afterburner?\n\n"+
                (app.CanRestore?"The creator’s overlay style stays. To undo it, click No and use Restore previous overlay first.\n\n":
                "The rest of your overlay stays as it is. ")+"Your settings are backed up and Afterburner will restart if it is open.",
                "Uninstall BaseFPS",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            applying=true;
            Enabled=false; UseWaitCursor=true;
            try {
                await Task.Run(()=>app.Uninstall());
                MessageBox.Show(this,"BaseFPS has been removed.\n\nMSI Afterburner and RTSS are still installed.\n\nBackup folder\n"+app.Backup,
                    "Uninstall BaseFPS",MessageBoxButtons.OK,MessageBoxIcon.Information);
                applying=false;
                Close();
            } catch(Exception ex) {
                MessageBox.Show(this,ex.Message,"Uninstall BaseFPS",MessageBoxButtons.OK,MessageBoxIcon.Error);
            } finally {applying=false;if(!IsDisposed){Enabled=true;UseWaitCursor=false;}}
        }
        void Restore(object sender,EventArgs e){
            if(applying || MessageBox.Show(this,"Bring back the overlay you had before the creator’s style?\n\n"+
                "This restores your colors, order and visible stats. Base FPS stays installed. Afterburner will restart.",
                "BaseFPS setup",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            Run(restore,"Restoring…",()=>app.Apply(Mode.Automatic,"",false,false,false,true),"Your previous overlay is back.");
        }
        void Apply(object sender,EventArgs e){
            if(plan==null || applying)return;
            var mode=Selection;
            string custom=group.Text;
            bool osd=show.Checked,start=login.Checked && login.Enabled,preset=style.Checked;
            Run(apply,"Setting up…",()=>app.Apply(mode,custom,osd,start,preset),"BaseFPS is ready.");
        }
        async void Run(Button button,string busy,Func<Plan> work,string done){
            string old=button.Text;
            applying=true;
            Enabled=false; UseWaitCursor=true;button.Text=busy;
            try {
                var result=await Task.Run(work);
                string where=result.Effective==Mode.Automatic?"Automatic inline":result.Effective.ToString();
                string status=app.Confirmed?done+"  •  "+where:
                    "BaseFPS is installed, but setup could not confirm the overlay. Check that RTSS is running and Base FPS is enabled in Afterburner’s Monitoring tab.";
                MessageBox.Show(this,status+
                    (result.Fallback?"\n"+result.Reason:"")+
                    (app.Backup==""?"":"\n\nBackup folder\n"+app.Backup)+
                    "\n\nRun this setup again to change modes.","BaseFPS",MessageBoxButtons.OK,
                    app.Confirmed?MessageBoxIcon.Information:MessageBoxIcon.Warning);
                applying=false;
                Close();
            } catch(Exception ex) {
                MessageBox.Show(this,ex.Message+(app.Backup==""?"":"\n\nBackup folder\n"+app.Backup),
                    "BaseFPS setup",MessageBoxButtons.OK,MessageBoxIcon.Error);
            } finally {applying=false;if(!IsDisposed){Enabled=true;UseWaitCursor=false;button.Text=old;}}
        }
        [STAThread] static int Main(string[] args){
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool auto=args.Length==1 && args[0]=="--apply-automatic";
            try {
                string root=Installation.FindRoot();
                var requirements=new Requirements(root,Requirements.ServerRoot());
                while(requirements.Problem!=null){
                    if(auto) return 1;
                    string next=requirements.Problem;
                    if(requirements.NeedsInstall){
                        if(MessageBox.Show(next+"\n\nOpen the official MSI download page now?","BaseFPS setup",
                           MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes) return 1;
                        Requirements.OpenDownload();
                        next="Install MSI Afterburner with RTSS from the page that just opened.\n\nWhen it has finished, click Retry to continue with BaseFPS.";
                    }
                    if(MessageBox.Show(next,"BaseFPS setup",MessageBoxButtons.RetryCancel,
                       MessageBoxIcon.Information)!=DialogResult.Retry) return 1;
                    root=Installation.FindRoot();
                    requirements=new Requirements(root,Requirements.ServerRoot());
                }
                var target=new Installation(root);
                if(auto){
                    var result=target.Apply(Mode.Automatic,target.CurrentGroup,target.CurrentOSD);
                    return !target.Confirmed?3:result.Fallback?2:0;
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
