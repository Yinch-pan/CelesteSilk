using System;

namespace CelesteSilk.Movement
{
    // One local, non-damaging carryable. Coordinates use the same feet-based
    // world as PixelPlayer. A loose jelly moves independently of the hero.
    public sealed class SummitJelly
    {
        public bool Active { get; private set; }
        public bool Held { get; private set; }
        public float X { get; private set; }
        public float Y { get; private set; }
        public float SpeedX { get; private set; }
        public float SpeedY { get; private set; }
        int pickupDelay,releaseFloat;
        float catchX,catchY;

        internal void Clear()
        {
            Active=Held=false;
            SpeedX=SpeedY=0; pickupDelay=releaseFloat=0;
        }
        internal void Summon(PixelPlayer player)
        {
            if(Held) return;
            Clear();
            Active=true;
            X=player.X; Y=player.Y+player.Height*.7f;
            // Keep a running or falling player within reach for a few ticks.
            SpeedX=player.SpeedX; SpeedY=player.SpeedY;
        }
        internal void Attach(PixelPlayer player)
        {
            X=player.X; Y=player.Y+player.Height+player.BodyUnit*5.9f;
            if(player.PickingUp)
            {
                float t=Math.Min(1,(PixelPlayer.PickupDuration-player.PickupFrames)/10f);
                float ease=t*t*(3-2*t);
                X+=(catchX-X)*(1-ease); Y+=(catchY-Y)*(1-ease);
            }
            SpeedX=player.SpeedX; SpeedY=player.SpeedY;
        }
        internal bool Catch(PixelPlayer player,IPixelWorld world)
        {
            if(!Active||Held||pickupDelay>0) return false;
            float u=player.BodyUnit;
            float x=player.X,y=player.Y+player.Height*.65f;
            // Measure from the loose bell's lower anchor in body pixels.
            float gap=(Y-player.Y)/u-7.7f;
            if(Math.Abs(X-x)>=14*u||gap< -12||Math.Round(gap)>=17) return false;
            // Test the whole path, including thin terrain between the two.
            int steps=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(X-x),Math.Abs(Y-y))/u));
            for(int i=1;i<=steps;i++)
                if(world.Solid(x+(X-x)*i/steps-u,y+(Y-y)*i/steps-u,2*u,2*u)) return false;
            catchX=X; catchY=Y; Held=true;
            return true;
        }
        internal void Release(PixelPlayer player,IPixelWorld world,int throwDirection)
        {
            if(!Held) return;
            Held=false;
            // Start at hand height, then find the highest free point below
            // the carried bell. Never throw through a low ceiling.
            X=player.X; Y=player.Y+player.Height*.7f;
            float u=player.BodyUnit;
            for(int i=0;i<8&&Y+u<=player.Y+player.Height+u*5;i++)
            {
                if(world.Solid(X-2*u,Y-u,4*u,4*u)) break;
                Y+=u;
            }
            SpeedX=throwDirection*100; SpeedY=throwDirection==0?0:40;
            releaseFloat=4;
            pickupDelay=18;
        }
        internal void Tick(PixelPlayer p,IPixelWorld world)
        {
            if(!Active||Held) return;
            if(pickupDelay>0) pickupDelay--;
            float u=p.BodyUnit;
            if(Math.Abs(X-p.X)>300||Math.Abs(Y-p.Y)>220) { Clear(); return; }
            if(releaseFloat>0) releaseFloat--;
            else
            {
                SpeedX=Approach(SpeedX,0,(SpeedY>0?40:80)*PixelPlayer.Frame);
                SpeedY=Approach(SpeedY,-30,(Math.Abs(SpeedY)<30?100:200)*PixelPlayer.Frame);
            }
            float radius=Math.Min(2*u,p.Height*.25f);
            float dx=SpeedX*PixelPlayer.Frame,dy=SpeedY*PixelPlayer.Frame;
            int steps=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(dx),Math.Abs(dy))));
            dx/=steps; dy/=steps;
            for(int i=0;i<steps;i++)
            {
                if(dx!=0&&world.Solid(X+dx-radius,Y-radius,2*radius,2*radius)) SpeedX=dx=0;
                X+=dx;
                if(world.Solid(X-radius,Y+dy-radius,2*radius,2*radius)||
                    (dy<0&&world.OneWay(X-radius,Y+dy-radius,2*radius,2*radius,Y-radius))) SpeedY=dy=0;
                Y+=dy;
            }
        }
        static float Approach(float v,float target,float amount) =>
            v<target?Math.Min(v+amount,target):Math.Max(v-amount,target);
    }
}
