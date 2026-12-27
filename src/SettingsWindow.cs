using System;
using System.Drawing;
using System.Windows.Forms;

namespace SolidWorksFreeCam
{
    internal sealed class SettingsWindow : Form
    {
        private readonly CheckBox preview = new CheckBox { Text="Live viewport preview", AutoSize=true, Checked=true };
        private readonly Label message = new Label { AutoSize=true, MaximumSize=new Size(325,0) };
        private readonly ComboBox[] mappings = new ComboBox[Enum.GetValues(typeof(Settings.Action)).Length];
        internal readonly Settings Draft;
        internal bool Saved { get; private set; }
        internal bool Preview { get { return preview.Checked; } set { preview.Checked=value; } }
        private bool syncing;
        private readonly CheckBox showInfo;
        internal bool InfoVisible { set { showInfo.Checked=value; } }

        internal SettingsWindow(Settings settings, bool canPreview = true) {
            Draft=settings.Copy();
            Text="Free camera settings";
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.Dpi;
            Font=SystemFonts.MessageBoxFont;
            FormBorderStyle=FormBorderStyle.FixedToolWindow;
            ShowInTaskbar=false;
            ClientSize=new Size(366,450);
            var tabs=new TabControl { Dock=DockStyle.Fill };
            var tuning=Page(tabs,"Movement");
            Number(tuning,"Movement speed (×)",Draft.Move,.01,100,.1,v=>Draft.Move=v);
            Number(tuning,"D-pad speed (% of stick)",Draft.DpadSpeedPercent,1,200,1,v=>Draft.DpadSpeedPercent=v);
            Number(tuning,"Look speed (°/s)",Draft.Look,1,720,5,v=>Draft.Look=v);
            Number(tuning,"Roll speed (°/s)",Draft.Roll,1,720,5,v=>Draft.Roll=v);
            Number(tuning,"Stick deadzone",Draft.StickZone,0,.95,.01,v=>Draft.StickZone=v);
            Number(tuning,"Trigger deadzone",Draft.TriggerZone,0,.95,.01,v=>Draft.TriggerZone=v);
            Number(tuning,"Smoothing (seconds)",Draft.Smooth,0,.5,.005,v=>Draft.Smooth=v);
            var bindings=Page(tabs,"Controls");
            string[] labels={"Toggle camera","Focus model","Isometric view","Snap left 30 degrees","Snap right 30 degrees","Toggle fine movement","Toggle fine look","Descend","Ascend","Select and fly","Fast movement"};
            foreach(Settings.Action action in Enum.GetValues(typeof(Settings.Action))) {
                var picker=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=112 };
                picker.Items.AddRange(Enum.GetNames(typeof(Settings.Button)));
                picker.SelectedItem=Draft.Binding(action).ToString();
                var selected=action;
                picker.SelectedIndexChanged+=(sender,e)=>{
                    if(syncing)return;
                    Draft.Bind(selected,(Settings.Button)Enum.Parse(typeof(Settings.Button),(string)picker.SelectedItem));
                    syncing=true;
                    foreach(Settings.Action a in Enum.GetValues(typeof(Settings.Action))) mappings[(int)a].SelectedItem=Draft.Binding(a).ToString();
                    syncing=false;
                };
                mappings[(int)action]=picker;
                Row(bindings,labels[(int)action],picker);
            }
            Option(bindings,"Swap movement and look sticks",Draft.SwapSticks,v=>Draft.SwapSticks=v);
            Option(bindings,"Invert horizontal look",Draft.InvertYaw,v=>Draft.InvertYaw=v);
            Option(bindings,"Invert vertical look",Draft.InvertPitch,v=>Draft.InvertPitch=v);
            showInfo=Option(tuning,"Show flight info window",Draft.ShowInfo,v=>Draft.ShowInfo=v);
            Option(tuning,"Show aiming crosshair",Draft.Crosshair,v=>Draft.Crosshair=v);
            Option(bindings,"Swap left and right roll triggers",Draft.SwapTriggers,v=>Draft.SwapTriggers=v);

            var bottom=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=109, Padding=new Padding(10,4,4,4),
                FlowDirection=FlowDirection.TopDown,WrapContents=false };
            bottom.Controls.Add(preview);
            preview.Enabled=canPreview;
            preview.Checked=canPreview;
            message.Text=canPreview ? "Try the controller on the model beside this window." : "Live preview needs a connected controller and an available modeling view.";
            bottom.Controls.Add(message);
            var buttons=new FlowLayoutPanel { AutoSize=true, WrapContents=false };
            var save=new Button { Text="Save", AutoSize=true };
            var cancel=new Button {Text="Cancel", AutoSize=true};
            save.Click+=(sender,e)=>{
                try { Draft.Save(); Saved=true; Close(); }
                catch(Exception ex) { MessageBox.Show(this,ex.Message,"Could not save settings"); }
            };
            cancel.Click+=(sender,e)=>Close();
            buttons.Controls.Add(save); buttons.Controls.Add(cancel); bottom.Controls.Add(buttons);
            Controls.Add(tabs); Controls.Add(bottom);
            AcceptButton=save; CancelButton=cancel;
        }
        private static TableLayoutPanel Page(TabControl tabs,string name) {
            var page=new TabPage(name) { AutoScroll=true };
            var table=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=2, Padding=new Padding(9) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,60));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,40));
            page.Controls.Add(table); tabs.TabPages.Add(page); return table;
        }
        private static void Row(TableLayoutPanel table,string label,Control field) {
            int row=table.RowCount++;
            table.Controls.Add(new Label {Text=label, AutoSize=true, Anchor=AnchorStyles.Left},0,row);
            table.Controls.Add(field,1,row);
        }
        private static void Number(TableLayoutPanel t,string label,double initial,double min,double max,double step,Action<double> changed) {
            var n=new NumericUpDown { Minimum=(decimal)min,Maximum=(decimal)max,Increment=(decimal)step,
                DecimalPlaces=step>=1?0:(step<.01?3:2),Value=(decimal)initial, Width=100 };
            n.ValueChanged+=(sender,e)=>changed((double)n.Value);
            Row(t,label,n);
        }
        private static CheckBox Option(TableLayoutPanel t,string label,bool initial,Action<bool> changed) {
            var box=new CheckBox { Text=label,AutoSize=true,Checked=initial };
            box.CheckedChanged+=(sender,e)=>changed(box.Checked);
            t.Controls.Add(box,0,t.RowCount++); t.SetColumnSpan(box,2);
            return box;
        }
    }
}
