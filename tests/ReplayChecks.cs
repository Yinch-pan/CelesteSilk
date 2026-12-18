using System;
using System.IO;
using System.Globalization;
using CelesteSilk.Movement;
internal static class ReplayChecks
{
    internal static void Run()
    {
        string fixtures=Path.Combine(AppContext.BaseDirectory,"Fixtures");
        Compare(Directory.GetFiles(fixtures,"*.csv"),false);
        Compare(Array.ConvertAll(JellyCases.Names,name=>Path.Combine(fixtures,"Jelly",name+".csv")),true);
    }
    static void Compare(string[] paths,bool jelly)
    {
        int cases=0,frames=0;
        foreach(string path in paths)
        {
            string mode=Path.GetFileNameWithoutExtension(path);
            var world=new ReplayWorld(mode); var motor=new PixelPlayer(); var controls=new CrestInput();
            float x=mode.StartsWith("wall")?176:mode.StartsWith("reverse-")?260:mode=="ground-down-left-dash"?200:40;
            float y=mode is "air-down-dash" or "air-demo" or "ultra"?-70:mode=="fast-fall"?200:-150;
            if(mode=="wall-cornerboost") { x=160; y=-102; } if(mode=="ultra-bunny") y=-70;
            if(JellyCases.Air(mode)) y=60;
            motor.Reset(x,y); if(mode.StartsWith("ultra")) motor.SetVelocity(325,0);
            if(jelly) JellyCases.Setup(motor,mode);
            int frame=0;
            foreach(string line in File.ReadLines(path))
            {
                if(line.StartsWith("frame")) continue;
                var input=jelly?JellyCases.Input(mode,frame):ReplayCases.Input(mode,frame);
                controls.Sample(input.X<0||mode=="opposed-keys"&&frame>=20&&frame<40?1:0,
                    input.X>0?1:0,input.Y<0?1:0,input.Y>0?1:0,.3f,input.JumpHeld,input.JumpPressed,
                    input.DashPressed,input.GrabHeld,input.CrouchDashPressed);
                motor.Tick(controls.Take(),world);
                if(mode=="wall-cornerboost"&&frame==9&&(motor.SpeedX<270||motor.X<=176||motor.Stamina>90))
                    throw new Exception("Cornerboost scenario did not demonstrate momentum retention");
                if(mode=="wavedash"&&frame==25&&(motor.Action!="hyper"||!motor.HasDash))
                    throw new Exception("Wavedash scenario did not demonstrate the jump and refill");
                string[] c=line.Split(',');
                float F(int i)=>float.Parse(c[i],CultureInfo.InvariantCulture);
                bool near(float a,float b)=>Math.Abs(a-b)<=.001f;
                int state=motor.PickingUp?8:motor.State==PlayerMotion.Climb?1:motor.State==PlayerMotion.Dash?2:0;
                if(frame!=(int)F(0)||!near(motor.X,F(1))||!near(-motor.Y,F(2))||!near(motor.SpeedX,F(3))||!near(-motor.SpeedY,F(4))||
                   state!=(int)F(5)||motor.Dashes!=(int)F(6)||Math.Abs(motor.Stamina-F(7))>.01f||
                   motor.Facing!=(int)F(jelly?8:16)||motor.Ducking!=bool.Parse(c[jelly?9:18])||
                   (jelly&&motor.Jelly.Held!=bool.Parse(c[10])))
                    throw new Exception($"Reference trace mismatch: {mode} frame {frame}, action {motor.Action}");
                frame++; frames++;
            }
            if(jelly&&frame!=120) throw new Exception($"Incomplete trace {mode}");
            cases++; Console.WriteLine($"PASS reference trajectory {mode}: {frame} frames");
        }
        if(jelly?(cases!=18||frames!=2160):(cases!=71||frames!=8760)) throw new Exception("Reference fixtures are missing or incomplete");
        Console.WriteLine($"{cases} reference trajectories / {frames} frames passed.");
    }
}
