using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace SolidWorksFreeCam
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Pad
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;

        [DllImport("xinput1_4.dll")]
        internal static extern uint XInputGetState(uint slot, out Pad state);
    }

    internal sealed class ViewGesture
    {
        public enum Result { None, Reset, Settings }
        private double? downAt;
        public void Cancel() { downAt=null; }
        public Result Update(bool pressed, bool held, double now) {
            if(pressed) downAt=now;
            if(!downAt.HasValue) return Result.None;
            bool longPress=now-downAt.Value>=.65;
            if(held && !longPress) return Result.None;
            Cancel();
            return longPress ? Result.Settings : Result.Reset;
        }
    }

    internal sealed class Settings
    {
        public enum Action { Toggle, Focus, Isometric, RollLeft, RollRight, FineMove, FineLook, Descend, Ascend, SelectFly, SpeedBoost }
        public enum Button : ushort { DpadUp=1, DpadDown=2, DpadLeft=4, DpadRight=8, Menu=16,
            LeftStick=64, RightStick=128, LB=256, RB=512, A=4096, B=8192, X=16384, Y=32768 }
        private Button[] bindings = {Button.Menu,Button.A,Button.Y,Button.LB,Button.RB,Button.LeftStick,Button.RightStick,Button.DpadDown,Button.DpadUp,Button.X,Button.DpadRight};
        public double Roll = 120;
        public bool Crosshair=true, ShowInfo=true;
        public bool SwapSticks, InvertPitch, InvertYaw, SwapTriggers;
        public Button Binding(Action action) { return bindings[(int)action]; }
        public bool Pressed(Action action, ushort bits) { return (bits & (ushort)Binding(action)) != 0; }
        public void Bind(Action action, Button button) {
            int prior=Array.IndexOf(bindings,button);
            if(prior>=0) bindings[prior]=bindings[(int)action];
            bindings[(int)action]=button;
        }
        public Settings Copy() {
            var copy=(Settings)MemberwiseClone();
            copy.bindings=(Button[])bindings.Clone();
            return copy;
        }
        private static string ConfigPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SolidWorksFreeCam", "FreeCam.ini"); }
        }
        public void Save() {
            var path=ConfigPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid()+".tmp";
            try {
                using(var file=new StreamWriter(temp)) {
                    file.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "Move={0:R}\nLook={1:R}\nRoll={2:R}\nStickDeadzone={3:R}\nTriggerDeadzone={4:R}\nSmoothSeconds={5:R}",
                        Move,Look,Roll,StickZone,TriggerZone,Smooth));
                    file.WriteLine("DpadSpeedPercent="+DpadSpeedPercent.ToString("R",CultureInfo.InvariantCulture));
                    file.WriteLine("ShowInfo="+ShowInfo);
                    file.WriteLine("Crosshair="+Crosshair);
                    file.WriteLine("SwapSticks="+SwapSticks);
                    file.WriteLine("InvertPitch="+InvertPitch);
                    file.WriteLine("InvertYaw="+InvertYaw);
                    file.WriteLine("SwapTriggers="+SwapTriggers);
                    foreach(Action action in Enum.GetValues(typeof(Action)))
                        file.WriteLine("Bind."+action+"="+Binding(action));
                }
                if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        public double DpadSpeedPercent = 35;
        public double Move = 1, Look = 100, StickZone = .16, TriggerZone = .08, Smooth = .065;
        public static Settings Load() {
            var settings = new Settings();
            string path = ConfigPath;
            if (!File.Exists(path)) path=Path.Combine(Path.GetDirectoryName(typeof(Settings).Assembly.Location),"FreeCam.ini");
            if (!File.Exists(path)) return settings;
            foreach (string line in File.ReadAllLines(path)) {
                string[] parts = line.Split('=');
                if(parts.Length!=2) continue;
                string key=parts[0].Trim(), raw=parts[1].Trim();
                Action action;
                Button button;
                if(key.StartsWith("Bind.",StringComparison.OrdinalIgnoreCase) &&
                    Enum.TryParse(key.Substring(5),true,out action) && Enum.IsDefined(typeof(Action),action) &&
                    Enum.TryParse(raw,true,out button) && Enum.IsDefined(typeof(Button),button)) {
                    settings.Bind(action,button); continue;
                }
                bool flag;
                if(bool.TryParse(raw,out flag)) {
                    if(key=="ShowInfo") settings.ShowInfo=flag;
                    if(key=="Crosshair") settings.Crosshair=flag;
                    if(key=="SwapSticks") settings.SwapSticks=flag;
                    if(key=="InvertYaw") settings.InvertYaw=flag;
                    if(key=="InvertPitch") settings.InvertPitch=flag;
                    if(key=="SwapTriggers") settings.SwapTriggers=flag;
                    continue;
                }
                double value;
                if (parts.Length != 2 || !double.TryParse(parts[1],NumberStyles.Float,
                    CultureInfo.InvariantCulture,out value) || double.IsNaN(value) || double.IsInfinity(value)) continue;
                switch (parts[0].Trim().ToLowerInvariant()) {
                    case "dpadspeedpercent": settings.DpadSpeedPercent=Clamp(value,1,200); break;
                    case "move": settings.Move = Clamp(value,.01,100); break;
                    case "look": settings.Look = Clamp(value,1,720); break;
                    case "roll": settings.Roll=Clamp(value,1,720); break;
                    case "stickdeadzone": settings.StickZone = Clamp(value,0,.95); break;
                    case "triggerdeadzone": settings.TriggerZone = Clamp(value,0,.95); break;
                    case "smoothseconds": settings.Smooth = Clamp(value,0,.5); break;
                }
            }
            return settings;
        }
        private static double Clamp(double x,double low,double high) { return Math.Max(low,Math.Min(x,high)); }
    }

    internal sealed class Motion
    {
        private readonly double[] velocity = new double[6];
        private readonly double[] goal = new double[6];
        private readonly double[] travel = new double[6];

        private static void Stick(short x, short y, double zone, out double a, out double b) {
            double length = Math.Sqrt((double)x*x+(double)y*y);
            double strength = Math.Max(0, Math.Min(1,length/32767)-zone)/(1-zone);
            double scale = strength / Math.Max(1,length);
            a = x * scale;
            b = y * scale;
        }
        private static double Trigger(byte v,double zone) { return Math.Max(0,v/255.0-zone)/(1-zone); }
        public bool Neutral(Pad p, Settings s) {
            Read(p,s);
            return Array.TrueForAll(goal,v => v == 0);
        }
        private void Read(Pad p, Settings s) {
            int move=s.SwapSticks?3:0, look=s.SwapSticks?0:3;
            Stick(p.LX,p.LY,s.StickZone,out goal[move],out goal[move+1]);
            Stick(p.RX,p.RY,s.StickZone,out goal[look],out goal[look+1]);
            goal[5] = (Trigger(p.RT,s.TriggerZone)-Trigger(p.LT,s.TriggerZone))*(s.SwapTriggers?-1:1);
            if(s.InvertYaw) goal[3]=-goal[3];
            if(s.InvertPitch) goal[4]=-goal[4];
            int vertical=(s.Pressed(Settings.Action.Ascend,p.Buttons)?1:0)-(s.Pressed(Settings.Action.Descend,p.Buttons)?1:0);
            goal[2]=vertical*s.DpadSpeedPercent/100;
        }
        public void Clear() { Array.Clear(velocity,0,velocity.Length); }
        public bool FineMove { get; private set; }
        public bool FineLook { get; private set; }
        public void ResetModes() { FineMove=false; FineLook=false; }
        public void Buttons(Flight flight, Settings s, ushort pressed) {
            if(s.Pressed(Settings.Action.FineMove,pressed)) FineMove=!FineMove;
            if(s.Pressed(Settings.Action.FineLook,pressed)) FineLook=!FineLook;
            int snap=(s.Pressed(Settings.Action.RollRight,pressed)?1:0)-(s.Pressed(Settings.Action.RollLeft,pressed)?1:0);
            if(snap!=0) {
                velocity[5]=0;
                flight.SnapRoll(snap);
            }
        }
        public void Tick(Flight flight, Pad p, Settings s, double dt) {
            Read(p,s);
            double speed = flight.Speed * s.Move * (FineMove ? .2 : s.Pressed(Settings.Action.SpeedBoost,p.Buttons) ? 4 : 1);
            double lag = s.Smooth;
            double decay = lag == 0 ? 0 : Math.Exp(-dt/lag);
            bool moving = false;
            for (int i=0;i<6;i++) {
                double target = goal[i] * (i<3 ? speed : (i==5?s.Roll:s.Look*(FineLook?.2:1))*Math.PI/180);
                double diff = velocity[i] - target;
                travel[i] = target*dt + diff*lag*(1-decay);
                velocity[i] = target + diff*decay;
                if (Math.Abs(velocity[i]) < 1e-9 && target == 0) velocity[i]=0;
                moving |= Math.Abs(travel[i]) > 1e-12;
            }
            if (moving) flight.Step(travel[0],travel[1],travel[2],travel[3],travel[4],travel[5]);
        }
    }
}
