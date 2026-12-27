using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SolidWorksFreeCam
{
    // A tiny clipped child window follows the viewport, including split views.
    // HTTRANSPARENT lets the modeling area receive mouse hits through the mark.
    internal sealed class AimMark : Control
    {
        private readonly IntPtr viewport;
        private int lastX=int.MinValue, lastY=int.MinValue;
        private bool shown;
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd,int command);

        public AimMark(long hwnd) {
            viewport=new IntPtr(hwnd);
            Size=new Size(19,19);
            BackColor=Color.FromArgb(30,30,30);
            var shape=new Region(); shape.MakeEmpty();
            shape.Union(new Rectangle(0,8,7,3)); shape.Union(new Rectangle(12,8,7,3));
            shape.Union(new Rectangle(8,0,3,7)); shape.Union(new Rectangle(8,12,3,7));
            Region=shape;
            SetStyle(ControlStyles.Selectable,false);
        }
        protected override CreateParams CreateParams {
            get {
                var p=base.CreateParams;
                p.Parent=viewport;
                p.Style=(p.Style | 0x40000000 | 0x08000000) & ~0x10000000; // child, disabled, initially hidden
                p.ExStyle |= 0x08000000; // no activation
                return p;
            }
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x84) { m.Result=new IntPtr(-1); return; }
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var p=Pens.White;
            e.Graphics.DrawLine(p,1,9,5,9); e.Graphics.DrawLine(p,13,9,17,9);
            e.Graphics.DrawLine(p,9,1,9,5); e.Graphics.DrawLine(p,9,13,9,17);
        }
        public void Display(bool enabled) {
            Rect r;
            if(!enabled || !GetClientRect(viewport,out r) || r.Right<19 || r.Bottom<19) {
                if(shown) ShowWindow(Handle,0);
                shown=false; return;
            }
            int x=r.Right/2-9,y=r.Bottom/2-9;
            if(!shown || x!=lastX || y!=lastY) {
                shown=SetWindowPos(Handle,IntPtr.Zero,x,y,19,19,0x50); // show without activation
                lastX=x; lastY=y;
            }
        }
    }
}
