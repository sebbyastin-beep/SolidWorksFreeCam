using System;
using Environment = System.Environment;
using SolidWorksFreeCam;
using System.IO;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class CameraProbe
{
    [STAThread]
    static int Main(string[] args)
    {
        SldWorks sw = null;
        ModelDoc2 part = null;
        string sample = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".sldprt");
        try {
            if (args.Length == 1 && args[0] == "--controller") {
                bool found = false;
                for (uint i=0;i<4;i++) {
                    Pad detected;
                    uint result=Pad.XInputGetState(i,out detected);
                    Console.WriteLine("Slot {0}: {1}",i,result==0 ? "connected" : result.ToString());
                    found |= result==0;
                }
                return found ? 0 : 2;
            }
            var gesture=new ViewGesture();
            gesture.Update(true,true,0);
            Check(gesture.Update(false,false,.15)==ViewGesture.Result.Reset,"View tap resets");
            gesture.Update(true,true,1);
            Check(gesture.Update(false,true,1.7)==ViewGesture.Result.Settings &&
                gesture.Update(false,false,1.8)==ViewGesture.Result.None,"hold opens settings once without reset");
            gesture.Update(true,true,2); gesture.Cancel();
            Check(gesture.Update(false,false,2.2)==ViewGesture.Result.None,"interrupted tap discarded");
            sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application.34", true));
            sw.Visible = true;
            Console.WriteLine("Revision " + sw.RevisionNumber());
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"SOLIDWORKS Corp\SOLIDWORKS\data\feature wizard\shaftcutnormal.sldprt"),sample);
            int errors=0,warnings=0;
            part = sw.OpenDoc6(sample,1,3,"",ref errors,ref warnings);
            if (part == null) throw new Exception("Could not create test part");
            part.ShowNamedView2("",7);
            part.ViewZoomtofit2();
            ModelView view = part.IActiveView;
            var flight = new Flight(view, (MathUtility)sw.GetMathUtility());
            flight.Start(part);
            V3 initial = Eye(part), direction = Direction(part);
            V3 initialUp=V3.Read(view.Camera.GetUpVector().ArrayData).Unit();
            V3 initialRight=V3.Cross(direction,initialUp).Unit();
            flight.Step(0,0,0,.25,.10);
            Check((Eye(part)-initial).Length < 1e-7, "fixed eye during look");
            V3 forward = Direction(part);
            Check((direction-forward).Length > .1, "changed look direction");
            Check(Math.Abs(V3.Dot(forward,initialUp)-Math.Sin(.10))<1e-7, "upward pitch");
            Check(Math.Abs(V3.Dot(forward,initialRight)-Math.Sin(.25)*Math.Cos(.10))<1e-7, "rightward yaw");
            double step = flight.Speed * .05;
            V3 right = V3.Cross(forward,V3.Read(view.Camera.GetUpVector().ArrayData)).Unit();
            V3 near = initial + forward*(step*5) + right*step;
            V3 far = initial + forward*(step*10) + right*(step*2);
            double separation = Project(view,near)-Project(view,far);
            Console.WriteLine("Before X " + Project(view,near) + " / " + Project(view,far) + " step " + step + " perspective " + view.HasPerspective() + " fov " + view.Camera.FieldOfViewAngle);
            flight.Step(0,step,0,0,0);
            Check((Eye(part)-initial-forward*step).Length < 1e-7, "camera-local dolly");
            Check((forward-Direction(part)).Length < 1e-7, "constant heading during translation");
            var deadline=System.Diagnostics.Stopwatch.StartNew();
            while(Math.Abs(Project(view,near)-Project(view,far)-separation)<=1e-4 && deadline.ElapsedMilliseconds<1000)
                System.Threading.Thread.Sleep(15);
            Console.WriteLine("After X "+Project(view,near)+" / "+Project(view,far));
            bool parallax=Math.Abs(Project(view,near)-Project(view,far)-separation)>1e-4;
            V3 before = Eye(part);
            var motion = new Motion();
            var settings = new Settings { Smooth = 0 };
            motion.Tick(flight,new Pad { LX=32767, Buttons=(ushort)Settings.Button.DpadUp },settings,.025);
            double stride = flight.Speed * .025;
            V3 levelUp=V3.Read(view.Camera.GetUpVector().ArrayData).Unit();
            Check((Eye(part)-before-right*stride-levelUp*(stride*.35)).Length<1e-7,
                "stick strafe at full speed plus screen-up D-pad movement at default 35 percent");
            before = Eye(part);
            settings.Smooth = .065;
            motion.Buttons(flight,settings,(ushort)Settings.Button.LeftStick);
            Check(motion.FineMove && !motion.FineLook,"left stick click independently toggles fine movement");
            Pad pad = new Pad { LY=32767 };
            motion.Clear();
            for (int i=0;i<10;i++) motion.Tick(flight,pad,settings,.01);
            V3 smallSteps = Eye(part)-before;
            before=Eye(part);
            motion.Clear();
            for (int i=0;i<2;i++) motion.Tick(flight,pad,settings,.05);
            Check((Eye(part)-before-smallSteps).Length<1e-7 && smallSteps.Length>0,
                "smoothed precision movement at two tick rates");
            Check(flight.OwnsView(), "active transient camera");
            before=Eye(part);
            var originalUp=V3.Read(view.Camera.GetUpVector().ArrayData).Unit();
            motion.Clear(); settings.Smooth=0; settings.Roll=180;
            motion.Buttons(flight,settings,(ushort)Settings.Button.RB);
            for(int i=0;i<3;i++) motion.Tick(flight,new Pad {Buttons=(ushort)Settings.Button.RB},settings,.05);
            Check(Math.Abs(view.Camera.RotationRollAngle-Math.PI/6)<1e-6,"one 30 degree snap while bumper held");
            motion.Buttons(flight,settings,(ushort)Settings.Button.LB);
            // Start at 38 degrees with residual analog roll velocity, then release and tap.
            settings.Smooth=.065;
            motion.Tick(flight,new Pad {RT=128},settings,.05);
            flight.Step(0,0,0,0,0,(38-flight.BankDegrees)*Math.PI/180);
            motion.Buttons(flight,settings,(ushort)Settings.Button.LB);
            motion.Tick(flight,new Pad(),settings,.05);
            CheckRoll(view,30,"38 left reaches and holds 30 after trigger release");
            motion.Buttons(flight,settings,(ushort)Settings.Button.LB);
            CheckRoll(view,0,"second left reaches zero");
            flight.Step(0,0,0,0,0,38*Math.PI/180);
            motion.Buttons(flight,settings,(ushort)Settings.Button.RB);
            CheckRoll(view,60,"38 right reaches 60");
            flight.Step(0,0,0,0,0,-98*Math.PI/180);
            motion.Buttons(flight,settings,(ushort)Settings.Button.RB);
            CheckRoll(view,-30,"negative roll snaps toward zero");
            flight.Step(0,0,0,0,0,210*Math.PI/180);
            motion.Buttons(flight,settings,(ushort)Settings.Button.RB);
            CheckRoll(view,-150,"right snap wraps past 180");
            flight.Step(0,0,0,0,0,-flight.BankDegrees*Math.PI/180);
            settings.Smooth=0;
            var bumper=new Pad { RT=255 };
            for(int i=0;i<10;i++) motion.Tick(flight,bumper,settings,.05);
            V3 bankedUp=V3.Read(view.Camera.GetUpVector().ArrayData).Unit();
            Console.WriteLine("Bank errors right {0}, left {1}, unchanged {2}, roll radians {3}",(bankedUp-right).Length,(bankedUp+right).Length,(bankedUp-originalUp).Length,view.Camera.RotationRollAngle);
            Check((bankedUp-right).Length<1e-6,"right bank tips camera up toward screen right");
            V3 bankedStart=Eye(part);
            double fineStride=flight.Speed*.2*.05;
            motion.Tick(flight,new Pad {Buttons=(ushort)Settings.Button.DpadUp},settings,.05);
            Check((Eye(part)-bankedStart-bankedUp*(fineStride*.35)).Length<1e-7,"banked D-pad up follows camera up at fine speed");
            settings.DpadSpeedPercent=70;
            motion.Tick(flight,new Pad {Buttons=(ushort)Settings.Button.DpadDown},settings,.025);
            Check((Eye(part)-bankedStart).Length<1e-7,"banked D-pad down reverses up with adjustable speed");
            for(int i=0;i<30;i++) motion.Tick(flight,bumper,settings,.05);
            Check((Eye(part)-before).Length<1e-7 && (Direction(part)-forward).Length<1e-7 &&
                (V3.Read(view.Camera.GetUpVector().ArrayData).Unit()-originalUp).Length<1e-6,"360 degree barrel roll about fixed eye and heading");
            flight.End();
            Check(parallax,"perspective parallax");
            Check(view.Camera == null && part.Extension.GetCameraCount()==0, "camera detached; zero saved cameras");
            part.ShowNamedView2("",(int)swStandardViews_e.swIsometricView);
            part.ViewZoomtofit2();
            flight = new Flight(view,(MathUtility)sw.GetMathUtility());
            flight.Start(part);
            Check(flight.OwnsView(), "re-enter after isometric and zoom to fit");
            Check(flight.SelectAndApproach(part),"pick face along crosshair ray");
            var pick=V3.Read(((SelectionMgr)part.SelectionManager).GetSelectionPoint2(1,-1));
            double originalGap=(pick-Eye(part)).Length;
            for(int i=0;i<12;i++)flight.Approach(.05);
            Check(Math.Abs((pick-Eye(part)).Length-originalGap*.2)<1e-6,"approach selected face with clearance");
            motion.Buttons(flight,settings,(ushort)Settings.Button.RightStick);
            Check(motion.FineLook && motion.FineMove,"right stick click independently toggles fine look");
            double beforeBank=view.Camera.RotationRollAngle;
            motion.Tick(flight,new Pad { LT=128 },settings,.05);
            double half=(128/255.0-settings.TriggerZone)/(1-settings.TriggerZone);
            Check(Math.Abs(view.Camera.RotationRollAngle-beforeBank+half*settings.Roll*Math.PI/180*.05)<1e-6,"partial trigger pressure scales left roll");
            flight.Step(0,0,0,0,0,-view.Camera.RotationRollAngle);
            settings.InvertYaw=true; settings.InvertPitch=true; settings.SwapSticks=true; motion.Clear();
            V3 startLook=Direction(part);
            motion.Tick(flight,new Pad { LX=16000,LY=16000 },settings,.05);
            V3 inverted=Direction(part);
            double yawDelta=Math.IEEERemainder(Math.Atan2(inverted.X,-inverted.Z)-Math.Atan2(startLook.X,-startLook.Z),2*Math.PI);
            Check(yawDelta<0 && inverted.Y<startLook.Y,"inverted horizontal and vertical look on swapped stick");
            settings.SwapSticks=false; settings.InvertPitch=false; settings.InvertYaw=false;
            foreach(int bank in new int[]{0,30,90,-90}) {
                flight.Step(0,0,0,0,0,(bank-flight.BankDegrees)*Math.PI/180);
                V3 f=Direction(part), u=V3.Read(view.Camera.GetUpVector().ArrayData).Unit(), r=V3.Cross(f,u).Unit();
                motion.Tick(flight,new Pad{RX=32767},settings,.03);
                V3 result=Direction(part);
                Check(V3.Dot(result,r)>0 && Math.Abs(V3.Dot(result,u))<1e-7,"RX moves only screen-right at bank "+bank);
                f=result; u=V3.Read(view.Camera.GetUpVector().ArrayData).Unit(); r=V3.Cross(f,u).Unit();
                motion.Tick(flight,new Pad{RY=32767},settings,.03); result=Direction(part);
                Check(V3.Dot(result,u)>0 && Math.Abs(V3.Dot(result,r))<1e-7,"RY moves only screen-up at bank "+bank);
            }
            flight.End();
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (part != null) sw.CloseDoc(part.GetTitle()); if (File.Exists(sample)) File.Delete(sample); }
    }
    static void CheckRoll(ModelView view,double degrees,string name) {
        double delta=view.Camera.RotationRollAngle-degrees*Math.PI/180;
        Check(Math.Abs(Math.IEEERemainder(delta,2*Math.PI))<1e-7,name);
    }
    static V3 Eye(ModelDoc2 doc) { return V3.Read(doc.Extension.GetCameraDefinition().GetPosition().ArrayData); }
    static V3 Direction(ModelDoc2 doc) { return V3.Read(doc.Extension.GetCameraDefinition().GetViewVector().ArrayData).Unit(); }
    static double Project(ModelView view, V3 p) {
        double x,y,z;
        view.ProjectModelPoint(p.X,p.Y,p.Z,out x,out y,out z);
        return x;
    }
    static void Check(bool ok, string name) {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }
}
