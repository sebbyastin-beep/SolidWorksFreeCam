using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SolidWorksFreeCam
{
    internal sealed class FlightInfo : Form
    {
        private readonly Label state = new Label { AutoSize=true };
        private readonly Label pose = new Label { AutoSize=true };
        private readonly Label pad = new Label { AutoSize=true };
        private bool positioned;

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        protected override bool ShowWithoutActivation { get { return true; } }

        internal FlightInfo(Action openSettings, Action hideInfo) {
            Text="FreeCam flight info";
            Font=SystemFonts.MessageBoxFont;
            AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedToolWindow;
            StartPosition=FormStartPosition.Manual;
            ControlBox=false;
            ShowInTaskbar=false;
            AutoSize=true;
            AutoSizeMode=AutoSizeMode.GrowAndShrink;
            var table=new TableLayoutPanel { AutoSize=true, ColumnCount=3, RowCount=3,
                Padding=new Padding(8), Dock=DockStyle.Fill };
            var button=new Button { Text="Settings…", AutoSize=true, Anchor=AnchorStyles.Right };
            button.Click+=(sender,e)=>openSettings();
            var hide=new Button { Text="Hide", AutoSize=true, Anchor=AnchorStyles.Right };
            hide.Click+=(sender,e)=>hideInfo();
            table.Controls.Add(hide,2,0);
            table.Controls.Add(state,0,0); table.Controls.Add(button,1,0);
            table.Controls.Add(pose,0,1); table.SetColumnSpan(pose,3);
            table.Controls.Add(pad,0,2); table.SetColumnSpan(pad,3);
            state.Anchor=AnchorStyles.Left;
            Controls.Add(table);
        }
        internal void RefreshInfo(IWin32Window owner,string mode,int slot,double bank,Motion motion) {
            state.Text=mode;
            pose.Text=string.Format("Roll {0,4:0}°   ·   Move {1}   ·   Look {2}",bank,
                motion.FineMove?"fine":"normal",motion.FineLook?"fine":"normal");
            pad.Text=slot<0?"Controller disconnected":"Controller connected";
            if(Visible)return;
            if(!positioned) {
                Rect frame;
                var area=Screen.FromHandle(owner.Handle).WorkingArea;
                if(GetWindowRect(owner.Handle,out frame))
                    Location=new Point(Math.Max(area.Left,Math.Min(frame.Right-Width-50,area.Right-Width)),
                        Math.Max(area.Top,Math.Min(frame.Top+150,area.Bottom-Height)));
                positioned=true;
            }
            Show(owner);
        }
    }
}
