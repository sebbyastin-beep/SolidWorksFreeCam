using System;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SolidWorksFreeCam
{
    internal struct V3
    {
        public readonly double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 Read(object data) {
            double[] v = (double[])data;
            return new V3(v[0], v[1], v[2]);
        }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X+b.X,a.Y+b.Y,a.Z+b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X-b.X,a.Y-b.Y,a.Z-b.Z); }
        public static V3 operator *(V3 a, double k) { return new V3(a.X*k,a.Y*k,a.Z*k); }
        public static V3 Cross(V3 a,V3 b) {
            return new V3(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        }
        public static double Dot(V3 a,V3 b) { return a.X*b.X+a.Y*b.Y+a.Z*b.Z; }
        public double Length { get { return Math.Sqrt(X*X+Y*Y+Z*Z); } }
        public V3 Unit() { return this * (1 / Math.Max(Length, 1e-12)); }
    }

    // Owns only the transient definition. Never edits a document's named camera.
    internal sealed class Flight
    {
        internal readonly ModelView View;
        private readonly MathUtility math;
        private readonly bool perspective;
        private Camera camera;
        private bool attached, checkedMovement, checkedRoll, needsCommit;
        private V3 eye, forward, lastRight;
        private double distance, bank;
        public double BankDegrees { get { return bank*180/Math.PI; } }
        public double Speed { get { return distance * .65; } }

        public Flight(ModelView view, MathUtility math) {
            View = view;
            this.math = math;
            perspective = view.HasPerspective();
        }
        public void Start(ModelDoc2 doc) {
            if (View.Camera != null) throw new InvalidOperationException("Exit the current camera view first.");
            if (!perspective) View.AddPerspective();
            camera = doc.Extension.GetCameraDefinition();
            eye = V3.Read(camera.GetPosition().ArrayData);
            forward = V3.Read(camera.GetViewVector().ArrayData).Unit();
            distance = Math.Max(.001, camera.GetPointOfInterestDistance());
            camera.Type = (int)swCameraType_e.swCameraType_AimedAtTarget;
            camera.PositionType = (int)swCameraPositionType_e.swCameraPosition_Cartesian;
            camera.TargetPointBySelection = false;
            camera.RotationRollBySelection = false;
            camera.RotationRollAngle = 0;
            Step(0,0,0,0,0);
        }
        public void SnapRoll(int direction) {
            const double spacing = Math.PI / 6;
            double index = bank / spacing;
            // Treat roundoff at an exact stop as on-grid, so a second tap always advances.
            double nearest = Math.Round(index);
            if (Math.Abs(index - nearest) < 1e-10) index = nearest;
            double next = direction > 0 ? Math.Floor(index) + 1 : Math.Ceiling(index) - 1;
            Step(0, 0, 0, 0, 0, next * spacing - bank);
        }
        public void Step(double sideways, double ahead, double rise, double turn, double tilt, double roll = 0) {
            bank = Math.IEEERemainder(bank + roll, 2 * Math.PI);
            // The reported up includes the previous roll and the view's model-up preference.
            V3 right=V3.Cross(forward,V3.Read(camera.GetUpVector().ArrayData));
            if(right.Length<1e-8) right=lastRight-forward*V3.Dot(lastRight,forward);
            if(right.Length<1e-8) right=V3.Cross(forward,Math.Abs(forward.Y)<.9?new V3(0,1,0):new V3(1,0,0));
            right=right.Unit();
            V3 up=V3.Cross(right,forward).Unit();
            V3 screenRight=right*Math.Cos(roll)-up*Math.Sin(roll);
            V3 screenUp=up*Math.Cos(roll)+right*Math.Sin(roll);
            V3 yawedForward=forward*Math.Cos(turn)+screenRight*Math.Sin(turn);
            screenRight=screenRight*Math.Cos(turn)-forward*Math.Sin(turn);
            forward=(yawedForward*Math.Cos(tilt)+screenUp*Math.Sin(tilt)).Unit();
            screenUp=V3.Cross(screenRight,forward).Unit();
            lastRight=screenRight;
            eye = eye + screenRight*sideways + forward*ahead + screenUp*rise;
            V3 target = eye + forward*distance;
            bool draw = View.EnableGraphicsUpdate;
            bool verify = draw && attached && !needsCommit &&
                ((roll!=0 && !checkedRoll) || (!checkedMovement && sideways*sideways+ahead*ahead+rise*rise+
                distance*distance*(turn*turn+tilt*tilt)>distance*distance*1e-12));
            V3 probe=target+(right*.21+up*.13)*distance;
            double x=0,y=0,z;
            if(verify) View.ProjectModelPoint(probe.X,probe.Y,probe.Z,out x,out y,out z);
            try {
                View.EnableGraphicsUpdate = false;
                camera.SetPositionCartesian(eye.X, eye.Y, eye.Z);
                camera.TargetPointPosition = (MathPoint)math.CreatePoint(new double[]{target.X,target.Y,target.Z});
                if(roll!=0) camera.RotationRollAngle = bank;
                if (!attached || needsCommit) {
                    View.Camera = camera;
                    attached = true;
                }
            } finally {
                View.EnableGraphicsUpdate = draw;
            }
            if (draw) View.GraphicsRedraw(null);
            if(verify) {
                double afterX,afterY;
                View.ProjectModelPoint(probe.X,probe.Y,probe.Z,out afterX,out afterY,out z);
                if(roll!=0) checkedRoll=true; else checkedMovement=true;
                // Some viewports keep the previous projection after changing a live definition.
                if(Math.Abs(afterX-x)+Math.Abs(afterY-y)<1e-8) {
                    needsCommit=true;
                    try { View.EnableGraphicsUpdate=false; View.Camera=camera; }
                    finally { View.EnableGraphicsUpdate=draw; }
                    View.GraphicsRedraw(null);
                }
            }
        }
        private double travelToHit, travelTime;
        public void CancelApproach() { travelToHit=0; }
        public bool SelectAndApproach(ModelDoc2 doc) {
            CancelApproach();
            V3 forward=V3.Read(camera.GetViewVector().ArrayData).Unit();
            if(!doc.Extension.SelectByRay(eye.X,eye.Y,eye.Z,forward.X,forward.Y,forward.Z,
                1e-9,(int)swSelectType_e.swSelFACES,false,0,0)) return false;
            var manager=(SelectionMgr)doc.SelectionManager;
            double[] point=manager.GetSelectionPoint2(1,-1) as double[];
            if(point==null || point.Length<3)return false;
            V3 offset=V3.Read(point)-eye;
            double depth=offset.X*forward.X+offset.Y*forward.Y+offset.Z*forward.Z;
            if(!(depth>1e-9) || double.IsInfinity(depth))return false;
            travelToHit=depth*.8; // keep one fifth of the original clearance
            travelTime=0;
            return true;
        }
        public bool Approach(double dt) {
            if(travelToHit==0)return false;
            double begin=travelTime;
            travelTime=Math.Min(1,travelTime+dt/.55);
            double delta=Ease(travelTime)-Ease(begin);
            Step(0,travelToHit*delta,0,0,0);
            if(travelTime>=1)CancelApproach();
            return true;
        }
        private static double Ease(double t) { return t*t*(3-2*t); }
        public bool OwnsView() {
            Camera current = View.Camera;
            return camera != null && current != null && current.ID == camera.ID;
        }
        public void End() {
            if (OwnsView())
                View.SetCameraByName("");
            if (!perspective && View.Camera == null && View.HasPerspective()) View.RemovePerspective();
            View.GraphicsRedraw(null);
        }
    }
}
