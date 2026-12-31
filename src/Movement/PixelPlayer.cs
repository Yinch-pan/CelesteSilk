using System;

namespace CelesteSilk.Movement
{
    // Feet-centred coordinates; positive Y points up. All distances are Celeste pixels.
    // The host supplies geometry only: no Unity solver velocities enter this simulation.
    public interface IPixelWorld
    {
        bool Solid(float left, float bottom, float width, float height);
        bool OneWay(float left, float bottom, float width, float height, float previousBottom);
        bool OverlapsOneWay(float left,float bottom,float width,float height);
        float? DashPlatformTop(float left,float bottom,float width,float height);
    }

    public struct PlayerInput
    {
        public int X, Y;
        public bool JumpPressed, JumpHeld, DashPressed, GrabHeld, GrabPressed, SummonPressed, CrouchDashPressed, DropPressed, RefillPressed;
        public bool LinkedDash;
    }

    // Optional host adaptation for continuous slopes. Celeste's rectangular
    // reference worlds do not implement this, so their rules stay unchanged.
    public interface IPixelSlopeWorld
    {
        bool TryWalkStep(float x,float y,float height,int direction,out int rise);
    }

    // A solid wall can block movement without supporting a grip or a kick.
    public interface IPixelWallWorld
    {
        bool BlocksWall(float x,float y,float height,int side,int reach);
    }
    public interface IPixelWaterWorld
    {
        float? FloatHeight(float x,float y,float unit);
    }

    public enum PlayerMotion { Normal, Climb, Dash }
    public enum StrikeResult { Hit, Kill, Guard, Parry, Surface, TooEarly, Flyer }

    public sealed class PixelPlayer
    {
        // FNA's 60 Hz GameTime is a 166667-tick TimeSpan, converted to seconds.
        public const float Frame = .0166667f;
        public float X { get; private set; }
        public float Y { get; private set; }
        public float SpeedX { get; private set; }
        public float SpeedY { get; private set; }
        internal bool Swimming;
        internal float SwimFlow;
        bool waterDash;
        public int Facing { get; private set; } = 1;
        public bool Ducking { get; private set; }
        public bool Grounded { get; private set; }
        public int MaxDashes { get; private set; } = 1;
        public int Dashes { get; private set; } = 1;
        public bool HasDash => Dashes>0;
        public float Stamina { get; private set; } = 110;
        public float CheckStamina => Stamina+(wallBoost>0?27.5f:0);
        public PlayerMotion State { get; private set; }
        public bool Dashing => State == PlayerMotion.Dash;
        public bool Frozen => freeze > 0;
        public bool WaitingForAim => launchPending;
        public bool BufferedDash => dashBuffer>0;
        public const float AttackSpeed=240, PierceSpeed=360;
        int recoilTicks;
        int springAim,springExit;
        float springJumpTime;
        bool jumpAtContact,springHyper;
        internal bool SpringJumpPending => springJumpTime>0;
        public bool CanStrike => Dashing ? !launchPending&&(SpeedX*dashX+SpeedY*dashY)>0 :
            State==PlayerMotion.Normal&&!Carrying&&recoilTicks==0&&Math.Abs(SpeedX)>=AttackSpeed;
        public float StrikeX => Dashing?dashX:Math.Sign(SpeedX);
        public float StrikeY => Dashing?dashY:0;
        // A solid can stop the dash in its launch tick. Keep its incoming
        // direction for environment contacts only, never for enemy damage.
        internal float ContactX,ContactY;
        public bool CanPierce => CanStrike&&StrikeY>=0&&Math.Abs(SpeedX)>=PierceSpeed;
        public float StrikeMultiplier => 1+Math.Min(2,Math.Max(0,Math.Abs(SpeedX)-AttackSpeed)/160);
        public bool HitStop { get; private set; }
        // Sweep the leading edge before velocity movement can clip the dash.
        internal Func<(float X,float Y)?>? TryPogoContact;
        public float PogoSpeed=225;
        // Only hard surfaces use the contact normal. A flat floor preserves
        // part of the approach. On a curved edge never carry speed inward.
        internal (float X,float Y) ObstacleLaunch(float nx,float ny)
        {
            if(ny>.985f)
                return (Math.Clamp(SpeedX*.5f,-PogoSpeed*.45f,PogoSpeed*.45f),PogoSpeed);
            // Lift along a side, tapering to a short downward kick underneath.
            float lift=ny>=0?Math.Min(1,.65f+.5f*ny):.65f*nx*nx+.55f*ny;
            return (.9f*nx*PogoSpeed,lift*PogoSpeed);
        }
        internal void BounceSurface(float incomingX,bool hitStop=false) =>
            LaunchRebound((Math.Sign(incomingX)*PogoSpeed,PogoSpeed),hitStop);
        internal void HeartContact(float dx,float dy,bool collect)
        {
            if(collect)
            {
                // The collection sequence suspends the dash, without a point bounce.
                HitStop=true;
                Action="heart";
                return;
            }
            else
            {
                // Celeste uses down-positive coordinates. The shallow-angle band
                // therefore runs from -0.4 through +0.2 in this motor.
                float distance=(float)Math.Sqrt(dx*dx+dy*dy);
                float ny=distance==0?0:dy/distance;
                float vx=distance==0?0:330*dx/distance;
                SpeedX=vx==0?-Facing*100:Math.Sign(vx)*Math.Max(100,Math.Abs(vx));
                SpeedY=ny>=-.4f&&ny<.2f?44:220*ny;
                if(Dashing) State=PlayerMotion.Normal;
                Grounded=false;
                Action="heart-bump";
                RefillDashes();
            }
            Stamina=110;
        }
        void LaunchRebound((float X,float Y) launch,bool hitStop)
        {
            SpeedX=launch.X;
            SpeedY=launch.Y;
            Dashes=MaxDashes;
            ContactX=ContactY=0;
            FinishRebound("pogo",hitStop);
        }
        internal bool ReboundFromObject(float springHeight=0)
        {
            // Use the incoming unit vector recorded before a solid stopped us.
            if(ContactX==0&&ContactY==0) return false;
            if(springHeight>0)
            {
                // Both diagonals keep the incoming side and full horizontal speed.
                SpeedX=Math.Sign(ContactX)*PogoSpeed;
                // Normal applies gravity before moving, including the first
                // recoil tick. Compensate half a tick when targeting an apex.
                const float gravity=900;
                SpeedY=(float)Math.Sqrt(2*gravity*springHeight)+gravity*Frame*.5f;
            }
            else
            {
                // Death cocoons still reflect the incoming needle.
                SpeedX=-ContactX*PogoSpeed;
                SpeedY=-ContactY*PogoSpeed;
            }
            int aim=Math.Sign(ContactX);
            bool diagonal=aim!=0&&ContactY!=0;
            // Speed attacks also report a horizontal contact. Only a live
            // horizontal dash can set up a Super on a spring.
            bool horizontal=Dashing&&aim!=0&&ContactY==0;
            bool upward=aim==0&&ContactY>0&&EnableWallJump;
            // Save the natural cancellation window before the rebound ends
            // the dash. Dash checks jump even on its last (zero timer) tick.
            // Wallbounce instead checks the attack timer after decrementing it.
            float remaining=upward?Math.Max(8*Frame,Down(attack)):Math.Max(6*Frame,dashTime+Frame);
            ContactX=ContactY=0;
            Dashes=MaxDashes;
            FinishRebound("spring",false);
            if(springHeight>0&&(horizontal||diagonal||upward))
            {
                springAim=aim;
                springHyper=diagonal;
                springExit=upward?Facing:aim;
                springJumpTime=remaining;
                if(jumpAtContact) TrySpringJump();
            }
            return true;
        }
        bool TrySpringJump()
        {
            if(!CanStand()||(springAim==0&&!EnableWallJump)) return false;
            // A neutral jump follows the rebound. Explicit input can reverse it.
            Facing=input.X!=0?input.X:springExit;
            recoilTicks=0;
            if(springAim==0) WallBounce(Facing);
            else DashJump(springHyper);
            return true;
        }
        public bool Rebound() => ResolveStrike(StrikeResult.Hit);
        public bool ResolveStrike(StrikeResult result)
        {
            if(!CanStrike) return false;
            bool kill=result==StrikeResult.Kill;
            if(result==StrikeResult.Surface)
            {
                LaunchRebound(ObstacleLaunch(-StrikeX,-StrikeY),false);
                return true;
            }
            if(result==StrikeResult.Flyer)
            {
                BounceSurface(StrikeX,true);
                return true;
            }
            bool early=result==StrikeResult.TooEarly;
            bool defended=result==StrikeResult.Guard||result==StrikeResult.Parry;
            if(kill&&CanPierce)
            {
                Dashes=MaxDashes;
                Action="pierce";
                return true;
            }
            int x=Math.Sign(StrikeX),y=Math.Sign(StrikeY);
            float boost=(StrikeMultiplier-1)*.5f;
            if(y<0) { SpeedX*=.5f; SpeedY=PogoSpeed; }
            else if(y>0)
            {
                SpeedX=-x*(110+50*boost);
                SpeedY=x==0?-100-50*boost:-60-40*boost;
            }
            else { SpeedX=-x*(135+65*boost); SpeedY=80+40*boost; }
            if(!early) Dashes=kill||(y<0&&!defended)?MaxDashes:Math.Min(MaxDashes,Dashes+1);
            FinishRebound(early?"too-early":result==StrikeResult.Guard?"guard":result==StrikeResult.Parry?"parry":"rebound",!early);
            return true;
        }
        void FinishRebound(string action,bool hitStop)
        {
            State=PlayerMotion.Normal;
            Grounded=false;
            attack=refill=variable=grace=retainTime=forceTime=dashTime=wallBoost=0;
            Landed=Jumped=false; Fold(); fallLimit=160;
            rx=ry=0;
            cooldown=Frame*3;
            recoilTicks=3; springJumpTime=0;
            HitStop=hitStop;
            dashX=dashY=0; autoJump=false; hopWait=0;
            Action=action;
        }
        public bool DashAttacking => attack > 0;
        public bool EnableWallJump = true;
        public bool EnableGlide;
        public readonly SummitJelly Jelly=new SummitJelly();
        internal readonly SummitTheo Theo=new SummitTheo();
        bool Carrying => Jelly.Held||Theo.Held;
        internal void DropOnDamage(IPixelWorld world)
        {
            if(!Theo.Held) return;
            Theo.KnockOff(this,world);
            if(Theo.Held) return;
            if(PickingUp) { SpeedX=pickupX; SpeedY=beforePickupY; }
            PickupFrames=holdFrames=0;
        }
        internal void SetDelivery(bool active)
        {
            if(active==Theo.Active) return;
            if(active)
            {
                ClearJelly();
                Theo.Start(this);
            }
            else
            {
                if(Theo.Held)
                {
                    if(PickingUp) { SpeedX=pickupX; SpeedY=beforePickupY; }
                    PickupFrames=holdFrames=0;
                }
                Theo.Clear();
            }
        }
        bool summonQueued;
        internal const int PickupDuration=12;
        internal int PickupFrames { get; private set; }
        public bool PickingUp => PickupFrames>0;
        int holdFrames;
        float pickupX,pickupY,beforePickupY;
        bool pickupBump,canDropOnGround;
        internal void ClearJelly()
        {
            Jelly.Clear();
            if(!Theo.Held) PickupFrames=holdFrames=0;
            summonQueued=false;
            Fold();
        }
        public bool Gliding { get; private set; }
        public float UpdraftSpeed;
        internal float WindX,ConveyorX,WalkLimit;
        internal bool InConveyorZone;
        int bumpTicks;
        float bumpSpeed;
        void ArmBump(float speed)
        {
            bumpSpeed=speed;
            bumpTicks=EnableGlide&&speed>0?12:0;
        }
        void Fold()
        {
            Gliding=false;
            bumpTicks=0;
        }
        internal void RefillDashes()
        {
            Dashes=MaxDashes;
            cooldown=refill=0;
        }
        // The native flip already moved the hero off the ring and played
        // its animation. Carry the impulse into the motor without a second jump.
        internal void LaunchFromRing(float speed)
        {
            SpeedY=Math.Max(SpeedY,speed);
            variableSpeed=SpeedY;
            variable=.10f;
            autoJump=false;
            jumpBuffer=grace=0;
            Grounded=false;
        }
        internal bool SoarJump;
        void ExitSoar()
        {
            Fold();
            SoarJump=false;
            int wall=EnableWallJump&&CanStand()?JumpWall(5):0;
            int x=wall!=0?-wall:input.X;
            if(x!=0) Facing=x;
            if(wall!=0) WallBounce(x);
            else Jump("soar-jump",170*x,160,.25f,true);
        }
        // The reference harness leaves both at one. Summit's map settings
        // affect sustained jumps and climbing, never dash or launch windows.
        public float HeldJumpScale=1, ClimbScale=1;
        public float ClimbRemainder => State==PlayerMotion.Climb?ry:0;
        public bool NeutralDashAwayFromWall;
        private int wallDashFallback;
        public bool Jumped { get; private set; }
        public bool DashStarted { get; private set; }
        public bool Landed { get; private set; }
        public string Action { get; private set; } = "";
        // Hosts may retain a larger native body. Velocities, corner correction
        // distances and grace windows stay in reference pixels and ticks.
        public float BodyUnit { get; private set; }
        internal void SetBodyUnit(float value) => BodyUnit=value;
        public float HalfWidth => 4*BodyUnit;
        public float Height => (Ducking ? 6 : 11)*BodyUnit;
        public PixelPlayer(float bodyUnit=1) { BodyUnit=bodyUnit; }
        public float LiftX, LiftY;
        private float rx, ry, grace, jumpBuffer, dashBuffer, variable, variableSpeed;
        private float cooldown, refill, dashTime, freeze, attack, dashX, dashY, beforeDashX;
        private float wallSlide = 1.2f, wallBoost, forceTime, climbWait, retainTime, retainedX;
        private float fallLimit = 160, dropTime, dropFromY, lastLiftX, lastLiftY, liftGrace;
        private int forceX, wallBoostDir, hopWait, previousMove;
        private bool dashOnGround, launchPending, demoPending, autoJump;
        private PlayerInput input;
        private IPixelWorld world = null!;

        // A temporary handoff ends techniques, not the remaining resource timers.
        // Only age them once the host has found a valid place to resume.
        internal void ElapseNativeTime(float seconds)
        {
            seconds=Math.Max(0,seconds);
            cooldown=Math.Max(0,cooldown-seconds);
            refill=Math.Max(0,refill-seconds);
        }
        internal void RestoreAirDash() => Dashes=Math.Min(MaxDashes,Math.Max(1,Dashes));
        // Unlike a spring, a paid charge does not reset dash timers.
        internal void AddDashCharge() => Dashes=Math.Min(MaxDashes,Dashes+1);
        internal void UseNativeAirDash() => Dashes=Math.Max(0,Dashes-1);
        internal void NativeLanding() { Dashes=MaxDashes; Stamina=110; }
        internal bool DashBlocked;
        public void Reset(float x, float y, float vx = 0, float vy = 0, int facing = 1, bool refillDash = true)
        {
            Swimming=waterDash=false; SwimFlow=0;
            X=x; Y=y; SpeedX=vx; SpeedY=vy; Facing=facing<0?-1:1;
            State=PlayerMotion.Normal; Ducking=false; Grounded=false;
            if (refillDash) { NativeLanding(); cooldown=refill=0; }
            rx=ry=grace=jumpBuffer=dashBuffer=variable=dashTime=freeze=attack=0;
            wallBoost=forceTime=climbWait=retainTime=dropTime=liftGrace=0;
            lastLiftX=lastLiftY=0; wallSlide=1.2f; fallLimit=160; hopWait=previousMove=0;
            LiftX=LiftY=0;
            // A brief native action should not teleport a loose delivery.
            if(refillDash||Theo.Held) Theo.Clear();
            ClearJelly(); UpdraftSpeed=0;
            WindX=ConveyorX=WalkLimit=0; InConveyorZone=false;
            SoarJump=false;
            recoilTicks=0; HitStop=false; ContactX=ContactY=0;
            Jumped=DashStarted=Landed=DashBlocked=false; Action="";
            launchPending=demoPending=autoJump=false; ClearInput();
        }

        public void SetDashCapacity(int capacity)
        {
            capacity=Math.Max(0,Math.Min(2,capacity));
            if(capacity==MaxDashes) return;
            Dashes=Math.Min(capacity,Dashes+Math.Max(0,capacity-MaxDashes));
            MaxDashes=capacity;
            dashBuffer=0; demoPending=false;
        }
        public void ClearInput() { input=default; jumpBuffer=dashBuffer=springJumpTime=0; demoPending=jumpAtContact=false; }
        public void Relocate(float x, float y) { X=x; Y=y; rx=ry=0; }
        public void Carry(float x,float y) { X+=x; Y+=y; }
        internal void DuckOnLift() => Ducking=true;
        public void SetVelocity(float x, float y) { SpeedX=x; SpeedY=y; }
        public void DropThrough() { dropTime=.25f; dropFromY=Y; grace=0; Grounded=false; }
        private bool PlatformsAt(float y) => dropTime<=0 || y<dropFromY;
        // Doloc keyboard adapter extension: consume down+jump only on a one-way
        // support, never during a dash (where the same chord can be a hyper).
        public bool TryDropThrough(IPixelWorld geometry)
        {
            if(State!=PlayerMotion.Normal || !Grounded || SpeedY>0 ||
               geometry.Solid(X-HalfWidth,Y-1,2*HalfWidth,Height) ||
               !geometry.OneWay(X-HalfWidth,Y-1,2*HalfWidth,Height,Y)) return false;
            DropThrough();
            jumpBuffer=variable=0; autoJump=false; SpeedY=Math.Min(0,SpeedY);
            return true;
        }
        public void CompleteHostFreeze() { freeze=0; }
        public bool Overlapping(IPixelWorld geometry) => geometry.Solid(X-HalfWidth,Y,2*HalfWidth,Height);
        // Bounded spawn/handoff repair only; never used to ignore a movement collision.
        public bool TryFit(IPixelWorld geometry,int harpoonDirection=0)
        {
            if(!Overlapping(geometry)) return true;
            if(!geometry.Solid(X-HalfWidth,Y,2*HalfWidth,6*BodyUnit)) { Ducking=true; return true; }
            // A native harpoon can stop half a world unit inside its target.
            // Back out along the incoming path only with the rear half clear.
            // Never advance through a wall or move more than half a body width.
            if(harpoonDirection!=0&&!geometry.Solid(harpoonDirection>0?X-HalfWidth:X,Y,HalfWidth,Height))
            {
                for(int i=1;i<=Math.Ceiling(HalfWidth);i++)
                {
                    float x=X-Math.Sign(harpoonDirection)*Math.Min(i,HalfWidth);
                    if(!geometry.Solid(x-HalfWidth,Y,2*HalfWidth,Height)) { Relocate(x,Y); return true; }
                }
            }
            for(int distance=1;distance<=4;distance++)
            {
                if(!geometry.Solid(X-HalfWidth,Y+distance,2*HalfWidth,Height)) { Relocate(X,Y+distance); return true; }
                for(int sign=-1;sign<=1;sign+=2)
                    if(!geometry.Solid(X-HalfWidth+distance*sign,Y,2*HalfWidth,Height)) { Relocate(X+distance*sign,Y); return true; }
            }
            return false;
        }

        public void Tick(PlayerInput next, IPixelWorld geometry)
        {
            world=geometry; input=next; input.X=Math.Sign(input.X); input.Y=Math.Sign(input.Y);
            Jumped=DashStarted=Landed=HitStop=false; Action="";
            Theo.Sound=SummitTheo.Cue.None;
            ContactX=ContactY=0;
            if(!EnableGlide) ClearJelly();
            else if(input.SummonPressed&&!Theo.Held)
            {
                if(Jelly.Active)
                {
                    // Wearing it again cancels pickup without applying the
                    // pending boost, throwing it, or consuming another grab.
                    if(PickingUp) { SpeedX=pickupX; SpeedY=beforePickupY; }
                    ClearJelly();
                    Action="cloak-wear";
                }
                else summonQueued=!summonQueued;
            }
            if(input.JumpPressed) jumpBuffer=.08f;
            if(DashBlocked) { dashBuffer=0; demoPending=false; }
            else if(!Dashing && MaxDashes>0 && (input.DashPressed || input.CrouchDashPressed)) { dashBuffer=.08f; demoPending=input.CrouchDashPressed; }
            // Input buffers survive the three-frame dash freeze, as in the original engine.
            if(freeze>0) { freeze=Down(freeze); return; }
            Jelly.Tick(this,world);
            Theo.Tick(this,world);
            if(holdFrames>0) holdFrames--;
            if(Theo.Held&&(input.GrabHeld||input.GrabPressed)) Theo.Armed=true;
            if(Carrying&&holdFrames==0&&!input.GrabHeld)
            {
                int direction=input.Y<0?0:input.X==0?Facing:input.X;
                if(Theo.Held)
                {
                    if(Theo.Armed&&Theo.Release(this,world,direction))
                    {
                        SpeedX-=80*direction;
                        Action=direction==0?"theo-drop":"theo-throw";
                    }
                }
                else
                {
                    Jelly.Release(this,world,direction);
                    SpeedX-=80*direction;
                    Gliding=false; Action=input.Y<0?"jelly-drop":"jelly-throw";
                }
            }
            if(summonQueued&&!Dashing)
            {
                summonQueued=false;
                Jelly.Summon(this); Action="jelly-summon";
            }
            dropTime=Down(dropTime);
            if(input.DropPressed) DropThrough();
            bool wasGrounded=Grounded;
            Grounded=!Swimming&&SpeedY<=0 && GroundAt(X,Y);
            Landed=Grounded&&!wasGrounded;
            if(Grounded)
            {
                Fold();
                grace=.1f; wallSlide=1.2f; Stamina=110; autoJump=false;
            }
            else grace=Down(grace);
            if(refill>0) refill=Down(refill);
            else if(Grounded||Swimming&&!Dashing) Dashes=MaxDashes;
            cooldown=Down(cooldown); attack=Down(attack);
            if(!PickingUp) variable=Down(variable);
            if(LiftX!=0 || LiftY!=0) { lastLiftX=LiftX; lastLiftY=LiftY; liftGrace=.1f; }
            else if((liftGrace=Down(liftGrace))<=0) lastLiftX=lastLiftY=0;
            if(State==PlayerMotion.Normal && wasGrounded && !Grounded && SpeedY<=0 && BoostY>0)
                SpeedY=BoostY;
            if(wallBoost>0)
            {
                wallBoost=Down(wallBoost);
                // Player.Update checks wall-boost before refreshing moveX for this frame.
                if(previousMove==wallBoostDir) { SpeedX=130*previousMove; Stamina+=27.5f; wallBoost=0; Action="wall-boost"; }
            }
            int move=forceTime>0?forceX:input.X;
            previousMove=move;
            forceTime=Down(forceTime);
            if(State!=PlayerMotion.Climb && move!=0) Facing=move;
            if(retainTime>0)
            {
                if(Math.Sign(SpeedX)==-Math.Sign(retainedX)) retainTime=0;
                else if(!SolidAt(X+Math.Sign(retainedX),Y))
                { SpeedX=retainedX; retainTime=0; }
                else retainTime=Down(retainTime);
            }
            if(hopWait!=0)
            {
                if(SpeedY<0||Math.Sign(SpeedX)==-hopWait) hopWait=0;
                else if(!SolidAt(X+hopWait,Y)) { SpeedX=hopWait*100; hopWait=0; }
            }
            bool hadBump=bumpTicks>0;
            if(PickingUp)
            {
                if(--PickupFrames==0)
                {
                    SpeedX=pickupX; SpeedY=pickupY;
                    Gliding=Jelly.Held&&!Grounded;
                    Action=Theo.Held?"theo-carry":pickupBump?"jelly-bump":"jelly-carry";
                }
            }
            else if(SoarJump) ExitSoar();
            else if(launchPending) LaunchDash();
            else if(State==PlayerMotion.Climb) Climb();
            else if(State==PlayerMotion.Dash) Dash();
            else if(Swimming) Swim(move);
            else Normal(move);
            if(hadBump&&bumpTicks>0&&!Jumped) bumpTicks--;
            if(!Frozen&&!PickingUp)
            {
                if(Dashing&&CanStrike&&TryPogoContact?.Invoke() is { } launch)
                    LaunchRebound(launch,false);
                // Original post-state assists run before velocity movement.
                if(!Grounded && SpeedY>=0 && (State!=PlayerMotion.Climb||input.Y>0) &&
                    PlatformsAt(Y) && world.OverlapsOneWay(X-HalfWidth,Y,2*HalfWidth,Height))
                    MoveV(40*Frame);
                if(!Swimming&&!Grounded && DashAttacking && dashY==0 && GroundAt(X,Y-2))
                    for(int i=0;i<3&&!GroundAt(X,Y);i++) Y--;
                if(!Grounded && SpeedY<0 && grace<=0 && CanStand()) Ducking=false;
                // The host resolves fruit contacts after Finish ages the
                // input buffers. Use the same press that Dash saw this tick.
                if(CanStrike) { ContactX=StrikeX; ContactY=StrikeY; jumpAtContact=jumpBuffer>0; }
                Move();
            }
            if(Jelly.Held) Jelly.Attach(this);
            if(Theo.Held) Theo.Attach(this);
            Finish();
        }

        // Silksong pools are surface-only. The host supplies the water line
        // and flow, while jumps and directional dashes use the normal motor.
        void Swim(int move)
        {
            Stamina=110; grace=variable=0; autoJump=false; Gliding=false;
            SpeedY=0;
            if(CanStand()) Ducking=false;
            if(Theo.Active&&TryPickup(true)) return;
            if(CanDash()) { BeginDash(); return; }
            float target=move*(Theo.Held?70:80)*(input.Y!=0?.70710678f:1);
            float rate=Math.Abs(SpeedX)>80&&Math.Sign(SpeedX)==move?400:600;
            SpeedX=Approach(SpeedX,target,rate*Frame);
            if(jumpBuffer>0&&CanStand())
            {
                Swimming=false;
                Jump("jump",SpeedX+40*move,105,.2f,false);
                variableSpeed=SpeedY;
            }
        }
        private void Normal(int move)
        {
            if(SpringJumpPending)
            {
                if(Grounded||SpeedY<=0||(springAim==0&&!EnableWallJump)) springJumpTime=0;
                else if(jumpBuffer>0&&TrySpringJump()) return;
                else springJumpTime=Down(springJumpTime);
            }
            if(recoilTicks>0)
            {
                recoilTicks--;
                if(CanDash()) { BeginDash(); return; }
                if(!Grounded) { SpeedY=Approach(SpeedY,-160,900*Frame); return; }
                recoilTicks=0;
            }
            // A reachable delivery at the base of a wall takes priority over climbing.
            if(Theo.Active&&TryPickup(true)) return;
            if(!Carrying && EnableWallJump && input.GrabHeld && Stamina+(wallBoost>0?27.5f:0)>=20 && !Ducking &&
               SpeedY<=0 && Math.Sign(SpeedX)!=-Facing)
            {
                if(SolidAt(X+Facing*2,Y))
                {
                    if(!BlocksWall(Facing,2,Y)) { BeginClimb(); return; }
                }
                else if(input.Y>=0)
                    for(int up=1;up<=2;up++)
                        if(!SolidAt(X,Y+up)&&SolidAt(X+Facing*2,Y+up)&&!BlocksWall(Facing,2,Y+up))
                        { Y+=up; BeginClimb(); return; }
            }
            if(Jelly.Active&&TryPickup()) return;
            if(CanDash()) { BeginDash(); return; }
            Gliding=Jelly.Held&&!Grounded;
            if(Grounded)
            {
                if(Jelly.Held&&input.Y>=0) canDropOnGround=true;
                if(Jelly.Held&&input.Y<0&&canDropOnGround)
                {
                    Jelly.Release(this,world,0);
                    Action="jelly-drop";
                }
                if(input.Y<0&&!Carrying) Ducking=true;
                else if(CanStand()) Ducking=false;
                else if(SpeedX==0)
                    for(int i=4;i>0;i--)
                    {
                        int dir=CanStand(X+i,Y)?1:CanStand(X-i,Y)?-1:0;
                        if(dir!=0) { MoveH(dir*50*Frame); break; }
                    }
            }
            else canDropOnGround=false;
            if(Ducking&&Grounded) SpeedX=Approach(SpeedX,0,500*Frame);
            else
            {
                float run=Grounded&&WalkLimit>0?WalkLimit:Theo.Held?70:Gliding?108:90;
                float accel=Math.Abs(SpeedX)>run&&Math.Sign(SpeedX)==move?400:1000;
                SpeedX=Grounded&&WalkLimit>0?move*run:Approach(SpeedX,move*run,accel*(Grounded?1:Gliding?.325f:.65f)*Frame);
            }
            float target=Jelly.Held?(input.Y<0?120:input.Y>0?24:40):(input.Y<0&&SpeedY<=-160?240:160);
            fallLimit=Approach(fallLimit,target,300*Frame);
            if(!Grounded)
            {
                float limit=fallLimit;
                if(!Gliding&&EnableWallJump&&SpeedY<=0&&wallSlide>0&&input.Y>=0&&CanStand()&&
                    (move==Facing||(move==0&&input.GrabHeld))&&SolidAt(X+Facing,Y)&&!BlocksWall(Facing,1,Y))
                { Ducking=false; limit=160+(20-160)*(wallSlide/1.2f); wallSlide=Down(wallSlide); }
                if(Gliding&&UpdraftSpeed>0&&input.Y>=0)
                    SpeedY=Approach(SpeedY,UpdraftSpeed*(input.Y>0?1.2f:1),600*Frame);
                else SpeedY=Approach(SpeedY,-limit,(Gliding?450:900)*(Math.Abs(SpeedY)<40&&(input.JumpHeld||autoJump)?.5f:1)*Frame);
            }
            if(variable>0)
            {
                if(input.JumpHeld||autoJump) SpeedY=Math.Max(SpeedY,variableSpeed);
                else variable=0;
            }
            if(jumpBuffer>0)
            {
                if(grace>0) Jump("jump",SpeedX+40*move,105,.2f,false);
                else TryWallJump(false);
            }
        }

        bool TryPickup(bool theoOnly=false)
        {
            if(Carrying||!input.GrabHeld||CheckStamina<20||(Ducking&&(!Dashing||!CanStand()))) return false;
            bool theo=Theo.Catch(this,world);
            if(!theo&&(theoOnly||!Jelly.Catch(this,world))) return false;
            if(theo) ClearJelly();
            // Capture momentum on contact. Only the holder pauses, not the scene or input buffers.
            pickupX=SpeedX;
            beforePickupY=SpeedY;
            pickupY=theo?Math.Max(0,SpeedY):SpeedY>0?Math.Max(105,SpeedY):0;
            pickupBump=!theo&&bumpTicks>0;
            if(pickupBump) pickupY=Math.Max(pickupY,bumpSpeed);
            PickupFrames=PickupDuration; holdFrames=21;
            springJumpTime=0;
            State=PlayerMotion.Normal; Ducking=canDropOnGround=false;
            SpeedX=SpeedY=attack=dashTime=retainTime=wallBoost=0;
            Fold(); Action=theo?"theo-grab":"jelly-grab";
            return true;
        }
        private bool CanDash() => !Carrying&&dashBuffer>0&&HasDash&&cooldown<=0;
        private void BeginDash()
        {
            waterDash=Swimming;
            springJumpTime=0;
            Fold();
            wallBoost=retainTime=0; hopWait=0;
            wallDashFallback=NeutralDashAwayFromWall&&State==PlayerMotion.Climb?-Facing:0;
            beforeDashX=SpeedX+BoostX; dashOnGround=Grounded;
            State=PlayerMotion.Dash; freeze=.05f; launchPending=true;
            cooldown=.2f; refill=.1f; attack=.3f; wallSlide=1.2f;
            SpeedX=SpeedY=dashX=dashY=0; Dashes--;
            if(!Grounded&&Ducking&&CanStand()) Ducking=false;
            else if(!Ducking&&(demoPending||input.Y<0)) Ducking=true;
            dashBuffer=0; DashStarted=true; Action="dash-freeze";
        }
        private void LaunchDash()
        {
            launchPending=false; demoPending=false;
            int ax=input.X, ay=input.Y;
            if(waterDash&&ay<0) ay=0;
            if(ax==0&&ay==0) ax=wallDashFallback!=0?wallDashFallback:Facing;
            float norm=ax!=0&&ay!=0?.70710678118f:1;
            dashX=ax*norm; dashY=ay*norm; SpeedX=dashX*240; SpeedY=dashY*240;
            if(Math.Sign(beforeDashX)==Math.Sign(SpeedX)&&Math.Abs(beforeDashX)>Math.Abs(SpeedX)) SpeedX=beforeDashX;
            if(waterDash)
            {
                SpeedX*=.75f; SpeedY*=.75f;
                if(ay>0) Swimming=false;
            }
            if(ax!=0) Facing=ax;
            dashTime=.15f;
            if(Grounded&&dashX!=0&&dashY<0) Slide();
            Action="dash";
            // Buffered jumps cancel on the launch tick, before any dash displacement.
            Dash(true);
        }
        private void Dash(bool launching=false)
        {
            if(!launching&&TryPickup()) return;
            if(Math.Abs(dashY)<.1f&&PlatformsAt(Y))
            {
                float? top=world.DashPlatformTop(X-HalfWidth,Y,2*HalfWidth,Height);
                if(top.HasValue && top.Value>Y && top.Value-Y<=6 && !SolidAt(X,top.Value))
                    Y=top.Value;
            }
            if(jumpBuffer>0&&CanStand())
            {
                if((launching||Math.Abs(dashY)<.1f)&&grace>0)
                {
                    DashJump(Ducking);
                    return;
                }
                if(TryWallJump(true)) return;
            }
            if(launching) return;
            // Monocle's coroutine resumes on the update AFTER its wait expires.
            if(dashTime>0) dashTime=Down(dashTime);
            else
            {
                if(dashY>=0) { SpeedX=dashX*160; SpeedY=dashY*160; }
                if(SpeedY>0) SpeedY*=.75f;
                State=PlayerMotion.Normal; fallLimit=160; autoJump=true;
                if(EnableGlide&&!Grounded&&attack>0&&dashY>0) ArmBump(dashX==0?240:170);
            }
        }
        private void Slide()
        {
            dashX=Math.Sign(dashX); dashY=0; SpeedX*=1.2f; SpeedY=0;
            Ducking=true; Action="dash-slide";
        }
        private bool BlocksWall(int side,int reach,float y) =>
            world is IPixelWallWorld walls&&walls.BlocksWall(X,y,Height,side,reach);
        private int JumpWall(int reach) =>
            SolidAt(X+reach,Y)&&!BlocksWall(1,reach,Y)?1:
            SolidAt(X-reach,Y)&&!BlocksWall(-1,reach,Y)?-1:0;
        private bool TryWallJump(bool inDash)
        {
            if(!EnableWallJump||!CanStand()) return false;
            bool bounce=DashAttacking&&Math.Abs(dashX)<=.2f&&dashY>=.75f;
            int distance=bounce?5:3;
            int wall=JumpWall(distance);
            if(wall==0) return false;
            bool climbJump=!Carrying&&Facing==wall&&input.GrabHeld&&Stamina>0;
            if(bounce && (inDash||!climbJump))
                WallBounce(-wall);
            else if(climbJump)
                ClimbJump();
            else
            {
                Jump("wall-jump",-wall*130,105,.2f,true);
                if(input.X!=0) { forceX=-wall; forceTime=.16f; }
            }
            return true;
        }
        private void WallBounce(int side)
        {
            Jump("wallbounce",side*170,160,.25f,true);
            variableSpeed+=160*(HeldJumpScale-1);
        }
        private void DashJump(bool hyper)
        {
            Jump(hyper?"hyper":"super",260*Facing,105,.2f,true);
            if(hyper) { SpeedX*=1.25f; SpeedY*=.5f; variableSpeed=SpeedY; }
        }
        private void Jump(string action,float vx,float vy,float duration,bool unduck)
        {
            springJumpTime=0;
            Fold();
            ArmBump(action=="wallbounce"?240:action=="hyper"?133:action=="super"?170:0);
            State=PlayerMotion.Normal;
            if(!Jelly.Held) fallLimit=160;
            SpeedX=vx+BoostX; SpeedY=vy+BoostY;
            if(unduck) Ducking=false;
            variableSpeed=SpeedY; variable=duration; jumpBuffer=grace=attack=wallBoost=0;
            if(!Jelly.Held&&(action=="jump"||action=="wall-jump"||action=="climb-jump"))
                variableSpeed+=vy*(HeldJumpScale-1);
            wallSlide=1.2f; autoJump=false; Jumped=true; Action=action; Grounded=false;
        }
        private void BeginClimb()
        {
            Fold();
            State=PlayerMotion.Climb; Ducking=false; SpeedX=0; SpeedY*=.2f;
            wallSlide=1.2f; climbWait=.1f/ClimbScale; wallBoost=0; autoJump=false; retainTime=0;
            if(world is IPixelSlopeWorld)
            {
                rx=0;
                AlignWall();
            }
            else for(int i=0;i<2&&!SolidAt(X+Facing,Y);i++) X+=Facing;
            Action="grab";
        }
        // Keep a narrow clearance from a continuous surface, including
        // zero-thickness edge colliders. Never step through a blocked pose.
        private bool AlignWall()
        {
            if(SolidAt(X+Facing*.2f,Y)) return true;
            if(!SolidAt(X+Facing*2,Y)) return false;
            float free=0,blocked=2;
            for(int i=0;i<7;i++)
            {
                float mid=(free+blocked)*.5f;
                if(SolidAt(X+Facing*mid,Y)) blocked=mid; else free=mid;
            }
            X+=Facing*Math.Max(0,free-.12f);
            return true;
        }
        // At a small seam, move away from the wall by at most one pixel.
        // Both ends of the lateral move and the next vertical step must fit.
        private bool ClimbClearance(float nextY,out float nextX)
        {
            nextX=X;
            if(SolidAt(X,nextY))
            {
                if(world is not IPixelSlopeWorld) return false;
                for(int i=1;i<=8;i++)
                {
                    float x=X-Facing*(i*.125f);
                    if(SolidAt(x,Y)) break;
                    if(!SolidAt(x,nextY)) { nextX=x; break; }
                }
                if(nextX==X) return false;
            }
            // Stop on the last usable pixel. Otherwise holding up would
            // repeatedly release and regrab the ordinary wall below the seam.
            return nextY<=Y||world is not IPixelWallWorld walls||
                !walls.BlocksWall(nextX,nextY,Height,Facing,2);
        }
        private void ClimbJump()
        {
            if(!Grounded) Stamina-=27.5f;
            Jump("climb-jump",SpeedX+40*input.X,105,.2f,true);
            if(input.X==0) { wallBoostDir=-Facing; wallBoost=.2f; }
        }
        private void Climb()
        {
            // Recheck before consuming jump or attempting a ledge hop. A dash
            // on the release tick still uses the outward neutral direction.
            if(!EnableWallJump||BlocksWall(Facing,2,Y))
            {
                if(CanDash()) { BeginDash(); return; }
                ReleaseClimb();
                SpeedY=Math.Min(0,SpeedY);
                ry=Math.Min(0,ry);
                variable=0;
                return;
            }
            climbWait=Down(climbWait);
            if(jumpBuffer>0&&CanStand())
            {
                if(input.X==-Facing)
                {
                    Jump("wall-jump",-Facing*130,105,.2f,true);
                    forceX=-Facing; forceTime=.16f;
                }
                else ClimbJump();
                return;
            }
            if(CanDash()) { BeginDash(); return; }
            if(!input.GrabHeld) { ReleaseClimb(); return; }
            bool attached=world is IPixelSlopeWorld?AlignWall():SolidAt(X+Facing,Y);
            if(!attached)
            {
                if(SpeedY>0) Hop();
                else ReleaseClimb();
                return;
            }
            float target=0; int cost=0;
            if(climbWait<=0)
            {
                if(input.Y>0)
                {
                    target=45*ClimbScale; cost=1;
                    if(!ClimbClearance(Y+1,out _)) { target=0; cost=0; SpeedY=Math.Min(0,SpeedY); }
                    else if(Slip()) { Hop(); return; }
                }
                else if(input.Y<0) { target=Grounded?0:-80; cost=Grounded?0:-1; }
                if(cost==0&&Slip()) target=-30;
            }
            else if(Slip()) target=-30;
            SpeedY=Approach(SpeedY,target,900*ClimbScale*Frame);
            if(input.Y>=0&&SpeedY<0&&!SolidAt(X+Facing,Y-1)) SpeedY=0;
            if(climbWait<=0) Stamina-= (cost>0?45.454544f:cost==0?10:0)*Frame;
            if(Stamina<=0) ReleaseClimb();
        }
        private bool Slip()
        {
            // An EdgeCollider2D has no interior for a point probe. Only hop
            // if the entire standing body can clear the lip within six pixels.
            if(world is IPixelSlopeWorld)
                return !SolidAt(X+Facing*2,Y+6)&&!SolidAt(X,Y+6);
            float edge=X+Facing*HalfWidth;
            float probe=edge+(Facing>0?0:-1);
            return !world.Solid(probe,Y+7-.001f,.001f,.001f)&&
                   !world.Solid(probe,Y+Height-.001f,.001f,.001f);
        }
        private void Hop()
        {
            State=PlayerMotion.Normal; fallLimit=160; SpeedY=Math.Max(SpeedY,120);
            if(SolidAt(X+Facing,Y)) { hopWait=Facing; SpeedX=0; }
            else SpeedX=Facing*100;
            forceX=0; forceTime=.2f; Action="climb-hop";
        }
        private void ReleaseClimb() { State=PlayerMotion.Normal; fallLimit=160; SpeedX+=BoostX; SpeedY+=BoostY; retainTime=0; }
        private float BoostX => Math.Max(-250,Math.Min(250,lastLiftX+(Grounded?ConveyorX:0)));
        private float BoostY => Math.Max(0,Math.Min(130,lastLiftY));

        private bool SolidAt(float x,float y) => world.Solid(x-HalfWidth,y,2*HalfWidth,Height);
        private bool CanStand() => CanStand(X,Y);
        private bool CanStand(float x,float y) => !world.Solid(x-HalfWidth,y,2*HalfWidth,11*BodyUnit);
        private bool GroundAt(float x,float y) => SolidAt(x,y-1)||
            (PlatformsAt(y)&&world.OneWay(x-HalfWidth,y-1,2*HalfWidth,Height,y));
        private void Move()
        {
            float drift=Gliding?WindX:0;
            if(Swimming) drift+=SwimFlow;
            if(InConveyorZone||Grounded&&!Dashing) drift+=ConveyorX;
            MoveH((SpeedX+drift)*Frame);
            MoveV(SpeedY*Frame);
        }
        private void MoveH(float amount)
        {
            rx+=amount; int pixels=(int)Math.Round(rx,MidpointRounding.ToEven); rx-=pixels;
            int dir=Math.Sign(pixels);
            for(int i=0;i<Math.Abs(pixels);i++)
            {
                if(!SolidAt(X+dir,Y)) { X+=dir; continue; }
                if(Grounded&&!Dashing&&world is IPixelSlopeWorld slope&&slope.TryWalkStep(X,Y,Height,dir,out int rise))
                { X+=dir; Y+=rise; continue; }
                rx=0;
                if(Dashing)
                {
                    if(Grounded&&!world.Solid(X+dir-HalfWidth,Y,2*HalfWidth,6*BodyUnit)) { Ducking=true; return; }
                    if(SpeedY==0&&SpeedX!=0)
                    {
                        for(int offset=1;offset<=4;offset++)
                            for(int sign=-1;sign<=1;sign+=2)
                                if(!SolidAt(X+dir,Y+offset*sign)&&SolidAt(X+dir,Y+(offset-1)*sign))
                                { Y+=offset*sign; X+=dir; return; }
                    }
                }
                bumpTicks=0;
                if(retainTime<=0) { retainedX=SpeedX; retainTime=.06f; }
                SpeedX=0; attack=0; rx=0; return;
            }
        }
        private void MoveV(float amount)
        {
            ry+=amount; int pixels=(int)Math.Round(ry,MidpointRounding.ToEven); ry-=pixels;
            int dir=Math.Sign(pixels);
            for(int i=0;i<Math.Abs(pixels);i++)
            {
                if(State==PlayerMotion.Climb&&world is IPixelSlopeWorld)
                {
                    if(!ClimbClearance(Y+dir,out float nextX)||
                       (dir<0&&PlatformsAt(Y)&&world.OneWay(nextX-HalfWidth,Y-1,2*HalfWidth,Height,Y)))
                    { ry=SpeedY=0; return; }
                    X=nextX; Y+=dir;
                    continue;
                }
                bool blocked=SolidAt(X,Y+dir)||(dir<0&&PlatformsAt(Y)&&world.OneWay(X-HalfWidth,Y-1,2*HalfWidth,Height,Y));
                if(!blocked) { Y+=dir; continue; }
                ry=0;
                if(dir>0)
                {
                    int max=DashAttacking&&Math.Abs(SpeedX)<.01f?5:4;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        if(sign<0&&SpeedX>.01f||sign>0&&SpeedX<-.01f) continue;
                        for(int j=1;j<=max;j++)
                            if(!SolidAt(X+j*sign,Y+1))
                            { X+=j*sign; Y++; return; }
                    }
                    if(variable<.15f) variable=0;
                }
                else
                {
                    if(Dashing&&!dashOnGround)
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            if(sign<0&&SpeedX>.01f||sign>0&&SpeedX<-.01f) continue;
                            for(int j=1;j<=4;j++)
                                if(!GroundAt(X+j*sign,Y)&&!SolidAt(X+j*sign,Y))
                                { X+=j*sign; Y--; return; }
                        }
                    if(dashX!=0&&dashY<0&&SpeedY<0) Slide();
                    Landed=!Grounded;
                }
                Fold();
                SpeedY=0; attack=0; ry=0; return;
            }
        }
        private void Finish() { jumpBuffer=Down(jumpBuffer); dashBuffer=Down(dashBuffer); }
        private static float Down(float t) => t<=Frame+.000001f?0:t-Frame;
        private static float Approach(float v,float target,float amount) =>
            v<target?Math.Min(v+amount,target):Math.Max(v-amount,target);
    }
}
