using System;

namespace CelesteSilk.Movement
{
    // Feet coordinates like PixelPlayer. Only the game owns the delivery and its timer.
    internal sealed class SummitTheo
    {
        internal enum Cue { None, Lift, Throw, Wall, Floor, SoftFloor }
        internal Cue Sound;
        internal bool Active, Held, Armed;
        internal float X,Y,SpeedX,SpeedY;
        float fromX,fromY;
        int delay,floatTicks,impactDelay;
        bool gentle;
        float releaseFeet;
        internal bool HardFall { get; private set; }

        internal void Start(PixelPlayer p)
        {
            Active=Held=true; Armed=false;
            HardFall=false;
            delay=floatTicks=impactDelay=0;
            Sound=Cue.None;
            Attach(p);
        }
        internal void Clear()
        {
            Active=Held=Armed=false;
            Sound=Cue.None;
        }
        internal void RestoreLoose(float x,float y)
        {
            Clear();
            Active=true;
            X=x; Y=releaseFeet=y;
            SpeedX=SpeedY=0;
            delay=floatTicks=impactDelay=0;
            gentle=true;
            HardFall=false;
        }
        internal void Attach(PixelPlayer p)
        {
            float u=p.BodyUnit;
            X=p.X; Y=p.Y+12*u;
            if(p.PickingUp)
            {
                float t=Math.Min(1,(PixelPlayer.PickupDuration-p.PickupFrames)/10f);
                float a=t<.5f?4*t*t*t:1-4*(1-t)*(1-t)*(1-t), b=1-a;
                X+=b*b*fromX+2*a*b*(fromX+Math.Sign(fromX)*2*u);
                Y=p.Y+b*b*fromY+(28*a*b+12*a*a)*u;
            }
            SpeedX=SpeedY=0;
        }
        internal bool Catch(PixelPlayer p,IPixelWorld world)
        {
            if(!Active||Held||delay>0) return false;
            float u=p.BodyUnit,dx=X-p.X,dy=Y-p.Y;
            if(Math.Abs(dx)>=12*u||dy<=-16*u||dy>=p.Height+6*u) return false;
            float middle=p.Y+p.Height*.5f, rise=Y+5*u-middle;
            int n=(int)Math.Ceiling(Math.Max(Math.Abs(dx),Math.Abs(rise))/u);
            for(int i=1;i<=n;i++)
                if(world.Solid(p.X+dx*i/n-u,middle+rise*i/n-u,2*u,2*u)) return false;
            Held=Armed=true;
            fromX=dx; fromY=dy;
            Sound=Cue.Lift;
            return true;
        }
        internal bool Release(PixelPlayer p,IPixelWorld world,int direction)
        {
            // Sweep up from the body. A low tunnel must not launch through its roof.
            float u=p.BodyUnit;
            if(world.Solid(p.X-4*u,p.Y,8*u,10*u)) return false;
            X=p.X; Y=p.Y;
            for(int i=1;i<=12;i++)
            {
                if(world.Solid(X-4*u,p.Y+i*u,8*u,10*u)) break;
                Y=p.Y+i*u;
            }
            Held=Armed=false;
            releaseFeet=p.Y;
            gentle=direction==0;
            SpeedX=direction*200; SpeedY=direction==0?0:80;
            delay=6; floatTicks=direction==0?0:6;
            if(direction!=0) Sound=Cue.Throw;
            return true;
        }
        internal void KnockOff(PixelPlayer p,IPixelWorld world)
        {
            if(!Release(p,world,0)) return;
            SpeedX=-p.Facing*68;
            SpeedY=56;
            delay=15;
            gentle=false;
        }
        static float Approach(float v,float target,float amount) =>
            v<target?Math.Min(v+amount,target):Math.Max(v-amount,target);
        internal void Tick(PixelPlayer p,IPixelWorld world)
        {
            HardFall=false;
            if(!Active||Held) return;
            if(impactDelay>0) impactDelay--;
            if(delay>0) delay--;
            float u=p.BodyUnit,w=8*u,h=10*u;
            const float dt=PixelPlayer.Frame;
            bool Blocked(float x,float y) => world.Solid(x-w/2,y,w,h);
            bool Floor(float y) => Blocked(X,y)||world.OneWay(X-w/2,y,w,h,Y);
            float? water=(world as IPixelWaterWorld)?.FloatHeight(X,Y,u);
            if(water.HasValue&&SpeedY<=0&&Y<=water.Value&&
                !Blocked(X,water.Value))
            {
                if(SpeedY< -35&&impactDelay==0) { Sound=Cue.SoftFloor; impactDelay=8; }
                releaseFeet=Y=water.Value;
                SpeedY=0;
                SpeedX=Approach(SpeedX,0,450*dt);
                floatTicks=0;
            }
            else if(SpeedY<=0&&Floor(Y-.5f*u))
                SpeedX=Approach(SpeedX,0,800*dt);
            else if(delay==0)
            {
                SpeedX=Approach(SpeedX,0,(SpeedY>0?175:350)*dt);
                if(floatTicks>0) floatTicks--;
                else SpeedY=Approach(SpeedY,-200,(Math.Abs(SpeedY)<=30?400:800)*dt);
            }
            // Subdivide at one body pixel, including very small DistanceScale settings.
            float dx=SpeedX*dt,dy=SpeedY*dt;
            int steps=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(dx),Math.Abs(dy))/Math.Min(1,u)));
            dx/=steps; dy/=steps;
            for(int i=0;i<steps;i++)
            {
                if(dx!=0&&Blocked(X+dx,Y))
                {
                    if(Math.Abs(SpeedX)>60&&impactDelay==0) { Sound=Cue.Wall; impactDelay=8; }
                    SpeedX*=-.4f; dx=0;
                }
                X+=dx;
                if(dy<0?Floor(Y+dy):dy>0&&Blocked(X,Y+dy))
                {
                    // Compare to the thrower's feet, excluding the arc of an ordinary toss.
                    if(dy<0)
                    {
                        HardFall=SpeedY<=-175&&releaseFeet-Y>=44*u;
                        releaseFeet=Y;
                    }
                    if(SpeedY< -35&&impactDelay==0)
                    {
                        Sound=gentle||SpeedY> -100?Cue.SoftFloor:Cue.Floor;
                        gentle=false; impactDelay=8;
                    }
                    SpeedY=SpeedY< -140?-SpeedY*.6f:0;
                    dy=0; floatTicks=0;
                }
                Y+=dy;
            }
        }
    }
}
