using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swpublished;
using SolidWorks.Interop.swconst;

[assembly: ComVisible(false)]
namespace SolidWorksFreeCam
{
    [ComVisible(true), Guid("648B2C25-9FBA-4A94-BD31-8C836EB79D05"), ProgId("SolidWorksFreeCam.Addin"), ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class Addin : ISwAddin
    {
        private SldWorks app;
        private Timer timer;
        private readonly Stopwatch watch = new Stopwatch();
        private readonly Motion motion = new Motion();
        private readonly ViewGesture viewGesture=new ViewGesture();
        private Flight flight;
        private AimMark aim;
        private Settings settings = new Settings();
        private SettingsWindow editor;
        private OwnerWindow owner;
        private FlightInfo info;
        private NotifyIcon hiddenIcon;
        private double nextInfoUpdate;
        private bool foregroundActive;
        private uint pid;
        private int slot = -1;
        private ushort previous;
        private double last;
        private bool baseline = true, waitNeutral, busy;

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        public bool ConnectToSW(object sw, int cookie) {
            app = (SldWorks)sw;
            settings=Settings.Load();
            // All input arrives through the UI timer. There are no command callbacks
            // for SOLIDWORKS to dispatch.
            TraceState("Connected to SOLIDWORKS");
            pid = (uint)Process.GetCurrentProcess().Id;
            owner=new OwnerWindow(app.IFrameObject().GetHWndx64());
            info=new FlightInfo(()=>OpenSettings(app.IActiveDoc2),()=>SetInfoVisibility(false));
            hiddenIcon=new NotifyIcon { Icon=System.Drawing.SystemIcons.Application,
                Text="SolidWorksFreeCam - click to show flight info" };
            hiddenIcon.MouseClick+=(sender,e)=>{ if(e.Button==MouseButtons.Left) SetInfoVisibility(true); };
            watch.Restart();
            timer = new Timer { Interval = 120 };
            timer.Tick += Update;
            timer.Start();
            Status("Ready. "+settings.Binding(Settings.Action.Toggle)+" toggles flight. Tap View to reset or hold for settings.");
            return true;
        }
        public bool DisconnectFromSW() {
            if(hiddenIcon!=null) { hiddenIcon.Dispose(); hiddenIcon=null; }
            if(info!=null) { info.Dispose(); info=null; }
            if (timer != null) { timer.Stop(); timer.Dispose(); timer=null; }
            if(editor!=null) editor.Close();
            try { Stop(); } catch (COMException) { }
            app = null;
            return true;
        }
        private static void TraceState(string message) {
            try {
                File.AppendAllText(Path.Combine(Path.GetTempPath(),"SolidWorksFreeCam.log"),
                    DateTime.Now.ToString("s")+" "+message+System.Environment.NewLine);
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private void Status(string text) {
            TraceState(text);
            app.IFrameObject().SetStatusBarText("SolidWorksFreeCam | " + text);
        }
        private void Suspend() {
            if(aim!=null) aim.Display(false);
            if(flight!=null) flight.CancelApproach();
            viewGesture.Cancel();
            baseline=true;
            waitNeutral=true;
            motion.Clear();
        }
        private void Stop() {
            viewGesture.Cancel();
            if(aim!=null) { aim.Dispose(); aim=null; }
            motion.ResetModes();
            Flight old=flight;
            flight=null;
            motion.Clear();
            if (old!=null) old.End();
        }
        private void Start(ModelDoc2 doc) {
            ModelView view=doc.IActiveView;
            if (view.Camera!=null) { Status("Leave the active camera view before enabling."); return; }
            flight=new Flight(view,(MathUtility)app.GetMathUtility());
            flight.Start(doc);
            aim=new AimMark(view.GetViewHWndx64());
            motion.Clear();
            waitNeutral=true;
            Status("Free camera enabled.");
        }
        private sealed class OwnerWindow : IWin32Window {
            public IntPtr Handle { get; private set; }
            public OwnerWindow(long handle) { Handle=new IntPtr(handle); }
        }
        private void SetInfoVisibility(bool visible) {
            settings.ShowInfo=visible;
            if(editor!=null) editor.InfoVisible=visible;
            if(!visible) info.Hide();
            hiddenIcon.Visible=!visible;
            nextInfoUpdate=0;
            try { settings.Save(); }
            catch(IOException ex) { Status("Could not save flight info visibility. "+ex.Message); }
            catch(UnauthorizedAccessException ex) { Status("Could not save flight info visibility. "+ex.Message); }
        }
        private void OpenSettings(ModelDoc2 doc) {
            if(editor!=null) { editor.Activate(); return; }
            bool wasFlying=flight!=null;
            if(!wasFlying && slot>=0 && doc!=null && (doc.GetType()==(int)swDocumentTypes_e.swDocPART ||
                doc.GetType()==(int)swDocumentTypes_e.swDocASSEMBLY) && doc.IActiveView.Camera==null) Start(doc);
            var window=new SettingsWindow(settings,flight!=null);
            editor=window;
            var screen=Screen.FromHandle(owner.Handle).WorkingArea;
            window.Location=new System.Drawing.Point(screen.Left+24,screen.Top+64);
            window.FormClosed+=(sender,e)=>{
                editor=null;
                if(window.Saved) settings=window.Draft;
                Suspend();
                if(!wasFlying) Stop();
            };
            Suspend();
            window.Show(owner);
        }
        private void Update(object sender,EventArgs args) {
            if (busy) return;
            busy=true;
            try {
                Poll();
                double now=watch.Elapsed.TotalSeconds;
                if(info!=null && now>=nextInfoUpdate) {
                    nextInfoUpdate=now+.2;
                    var profile=editor==null?settings:editor.Draft;
                    hiddenIcon.Visible=!profile.ShowInfo;
                    if(!profile.ShowInfo) { if(info.Visible) info.Hide(); }
                    else {
                        string mode=flight==null?"Flight off":!foregroundActive?"Flight paused":
                            editor!=null && !editor.Preview?"Preview paused":"Flight on";
                        info.RefreshInfo(owner,mode,slot,flight==null?0:flight.BankDegrees,motion);
                    }
                }
            }
            catch (Exception ex) {
                try { Stop(); } catch (COMException) { }
                Suspend();
                try { Status("Paused. " + ex.Message); } catch (COMException) { }
            }
            finally { busy=false; }
        }
        private void Poll() {
            double now=watch.Elapsed.TotalSeconds;
            double dt=Math.Min(.05,Math.Max(0,now-last));
            last=now;
            uint foreground;
            GetWindowThreadProcessId(GetForegroundWindow(),out foreground);
            foregroundActive=foreground==pid;
            if (!foregroundActive) { Suspend(); timer.Interval=120; return; }

            Pad pad=new Pad();
            if (slot<0) {
                for (uint i=0;i<4;i++)
                    if (Pad.XInputGetState(i,out pad)==0) { slot=(int)i; break; }
                if (slot<0) { timer.Interval=500; return; }
                Suspend();
            }
            else if (Pad.XInputGetState((uint)slot,out pad)!=0) {
                slot=-1;
                if(editor!=null) editor.Close();
                Stop();
                Suspend();
                Status("Controller disconnected. Reconnect and press Menu.");
                return;
            }
            timer.Interval=flight==null ? 40 : 15;
            ushort pressed=(ushort)(pad.Buttons & ~previous);
            previous=pad.Buttons;
            if (baseline) { baseline=false; return; }
            Settings active=editor==null?settings:editor.Draft;
            bool menu=active.Pressed(Settings.Action.Toggle,pressed);
            var gesture=viewGesture.Update((pressed & 0x20)!=0,(pad.Buttons & 0x20)!=0,now);
            bool reset=gesture==ViewGesture.Result.Reset;
            bool openSettings=gesture==ViewGesture.Result.Settings;
            if (menu) TraceState("Menu pressed");
            if (flight==null && !menu && !openSettings && !reset) return;
            ModelDoc2 doc=app.IActiveDoc2;
            if (doc==null || (doc.GetType()!=(int)swDocumentTypes_e.swDocPART &&
                doc.GetType()!=(int)swDocumentTypes_e.swDocASSEMBLY)) { if(editor!=null) editor.Close(); Stop(); return; }
            if (flight!=null && (!Object.Equals(flight.View,doc.IActiveView) || !flight.OwnsView())) {
                if(editor!=null)editor.Close();
                Stop(); Status("View changed. Press "+settings.Binding(Settings.Action.Toggle)+" to enable here."); return;
            }
            if(aim!=null) aim.Display(active.Crosshair && (editor==null || editor.Preview));
            if(openSettings) {
                if(editor==null) OpenSettings(doc); else editor.Activate();
                return;
            }
            if(editor!=null && menu) { editor.Preview=!editor.Preview; Suspend(); return; }
            if(editor!=null && !editor.Preview) { motion.Clear(); waitNeutral=true; return; }
            if (menu) {
                if (flight==null) Start(doc);
                else { Stop(); Status("Free camera disabled."); }
                return;
            }
            bool isometric=reset || active.Pressed(Settings.Action.Isometric,pressed);
            if (active.Pressed(Settings.Action.Focus,pressed) || isometric) {
                bool resume=flight!=null;
                if(!resume && doc.IActiveView.Camera!=null) { Status("Leave the active camera view before resetting."); return; }
                Stop();
                if (isometric) doc.ShowNamedView2("",(int)swStandardViews_e.swIsometricView);
                doc.ViewZoomtofit2();
                if(resume) Start(doc);
                return;
            }
            if (waitNeutral) { waitNeutral=!motion.Neutral(pad,active); return; }
            motion.Buttons(flight,active,pressed);
            if(active.Pressed(Settings.Action.FineMove,pressed) || active.Pressed(Settings.Action.FineLook,pressed))
                Status("Fine movement "+(motion.FineMove?"on":"off")+", fine look "+(motion.FineLook?"on":"off")+".");
            if(active.Pressed(Settings.Action.SelectFly,pressed)) {
                motion.Clear();
                if(!flight.SelectAndApproach(doc)) Status("No face under crosshair.");
                return;
            }
            if(pressed!=0 || !motion.Neutral(pad,active)) flight.CancelApproach();
            if(flight.Approach(dt)) return;
            motion.Tick(flight,pad,active,dt);
        }
    }
}
