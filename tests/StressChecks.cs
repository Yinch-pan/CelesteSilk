using System;
using CelesteSilk.Movement;

internal static class StressChecks
{
    sealed class Arena : IPixelWorld
    {
        public bool Solid(float x,float y,float w,float h) => y<0 || x< -160 || x+w>160 || y+h>180;
        public bool OneWay(float x,float y,float w,float h,float previousBottom)=>false;
        public bool OverlapsOneWay(float x,float y,float w,float h)=>false;
        public float? DashPlatformTop(float x,float y,float w,float h)=>null;
    }
    internal static void Run()
    {
        var world=new Arena();
        for(int seed=0;seed<100;seed++)
        {
            var random=new Random(seed); var a=new PixelPlayer(); var b=new PixelPlayer();
            a.Reset(0,0,0,0,1); b.Reset(0,0,0,0,-1);
            a.SetDashCapacity(seed%2+1); b.SetDashCapacity(seed%2+1);
            PlayerInput input=default;
            for(int frame=0;frame<1800;frame++)
            {
                if(frame%7==0) input=new PlayerInput{X=random.Next(-1,2),Y=random.Next(-1,2),GrabHeld=random.Next(2)==0,JumpHeld=random.Next(2)==0};
                input.JumpPressed=random.Next(15)==0;
                input.DashPressed=random.Next(23)==0;
                input.CrouchDashPressed=random.Next(31)==0;
                var mirror=input; mirror.X=-input.X;
                a.Tick(input,world); b.Tick(mirror,world);
                if(!float.IsFinite(a.X)||!float.IsFinite(a.Y)||!float.IsFinite(a.SpeedX)||!float.IsFinite(a.SpeedY)||a.Overlapping(world)||
                    a.Dashes<0||a.Dashes>a.MaxDashes||!float.IsFinite(a.Stamina))
                    throw new Exception($"Stress invariant seed={seed} frame={frame} action={a.Action} position={a.X},{a.Y} stamina={a.Stamina}");
                if(Math.Abs(a.X+b.X)>.001f||Math.Abs(a.Y-b.Y)>.001f||Math.Abs(a.SpeedX+b.SpeedX)>.001f||
                    Math.Abs(a.SpeedY-b.SpeedY)>.001f||a.State!=b.State||a.Ducking!=b.Ducking||a.Dashes!=b.Dashes||Math.Abs(a.Stamina-b.Stamina)>.001f)
                    throw new Exception($"Mirror mismatch seed={seed} frame={frame}");
            }
        }
        Console.WriteLine("PASS 180000 randomized frames and mirrored counterparts: collisions, finite state, resources, left/right symmetry");
    }
}
