using System;
using CelesteSilk.Movement;
using UnityEngine;
using GlobalEnums;

namespace CelesteSilk
{
    internal enum MotionRoute { Motor, Pause, Inactive, Reset, Script, KeepMomentum, Impact, NativeAction, Displacement }

    internal sealed class Runtime
    {
        internal static Runtime? Current;
        internal readonly HeroController Hero;
        internal readonly PixelPlayer Motor;
        internal readonly Traversal Flight;
        internal SurfaceWaterRegion? DepartingPool;
        readonly CrestInput exitKeys=new CrestInput();
        PlayerInput? queuedExit;
        Vector2Int exitAim;
        internal readonly Rigidbody2D Body;
        internal UnityPixelWorld World { get; private set; }
        internal readonly float BodyUnit;
        internal float Scale { get; private set; }
        // Measured at the hero plane in Tut_01. Never retune on camera zoom.
        internal const float ReferencePixel=.09f;
        float Distance => ReferencePixel*Plugin.Instance!.DistanceScale.Value;
        internal bool Owned { get; private set; }
        // A native animation can take movement control without invalidating
        // the dash count. Reset and respawn wait for a fresh motor snapshot.
        internal bool ShowResources => !RefillOnAcquire&&Enabled&&Hero!=null&&Hero==HeroController.instance&&
            Hero.isActiveAndEnabled&&Hero.cState!=null&&!Hero.cState.dead&&!Hero.cState.hazardDeath&&
            !Hero.cState.hazardRespawning&&!Hero.cState.transitioning;
        internal bool InternalCall { get; private set; }
        internal bool ResolvingContact;
        internal bool RefillOnAcquire=true;
        internal string LastAction="ready";
        readonly Collider2D collider;
        readonly Vector2 originalSize, originalOffset;
        readonly Vector2 feetOffset;
        internal Vector2 FeetOffset => feetOffset;
        readonly BoxCollider2D? hurt;
        readonly Vector2 hurtSize, hurtOffset;
        internal readonly CrouchVisual Pose;
        readonly CloakVisual cloak=new CloakVisual();
        internal readonly TheoDelivery Delivery=new TheoDelivery();
        internal readonly JellyVisual JellyArt=new JellyVisual();
        readonly CrestInput controls=new CrestInput();
        readonly DashStrike strike=new DashStrike();
        internal readonly StrikeVisual Edge=new StrikeVisual();
        readonly DashExhaust exhaust=new DashExhaust();
        internal readonly RefillFlash Refill=new RefillFlash();
        RigidbodyType2D bodyType;
        float gravity;
        MotionClock clock;
        bool fullContacts, pendingRestore;

        int sampleFrame=-1;
        double releasedAt;
        internal MotionRoute LastRelease { get; private set; } = MotionRoute.Inactive;
        Vector2 lastPosition;
        TimeManager.TimeControlInstance? freeze;
#if DEVELOPER_TESTS
        internal PlayerInput? TestInput;
        internal bool TestSummon;
        internal bool TestNoFreeze;
        internal int TestLimit=int.MaxValue;
        internal int TestTicks,TestImpactTick,TestDashTick;
        internal int TestReleases;
#endif
        internal static bool Enabled => Plugin.Instance!=null&&Plugin.Instance.Enabled.Value&&
            PlayerData.HasInstance&&PlayerData.instance.CurrentCrestID==SummitCrest.Id;
        // An early save with progression gates must still have a way to fight.
        // A spent dash, in contrast, must never turn a grab into a slash.
        internal static bool ReplacesAttack(HeroController h) =>
            Enabled&&Plugin.Instance!.DashOnly.Value&&h!=null&&h==HeroController.instance&&
            (!Plugin.Instance.RequireAbilities.Value||PlayerData.instance.hasDash);
        internal static Runtime? For(HeroController h)
        {
            if(h==null||h!=HeroController.instance||!h.isActiveAndEnabled||h.cState==null) return null;
            if(Current?.Hero==h) return Current;
            if(!Enabled||h.AnimCtrl==null||h.AnimCtrl.animator==null||h.AnimCtrl.animator.Sprite==null||
               h.GetComponent<Rigidbody2D>()==null||Bridge.Input(h)==null) return null;
            Current?.Dispose(); Current=new Runtime(h); return Current;
        }
        Runtime(HeroController h)
        {
            Hero=h; Body=h.GetComponent<Rigidbody2D>(); collider=h.GetComponent<Collider2D>();
            originalOffset=collider.offset;
            originalSize=Size(collider);
            BodyUnit=collider.bounds.size.y/11f;
            Scale=Distance;
            Motor=new PixelPlayer(BodyUnit/Scale);
            Motor.TryPogoContact=()=>strike.TryPogo(this);
            Flight=new Traversal(this);
            feetOffset=new Vector2(collider.bounds.center.x-Body.position.x,collider.bounds.min.y-Body.position.y);
            hurt=h.GetComponentInChildren<HeroBox>()?.GetComponent<BoxCollider2D>();
            if(hurt!=null) { hurtSize=hurt.size; hurtOffset=hurt.offset; }
            World=new UnityPixelWorld(Body,Scale,Motor.HalfWidth); Pose=new CrouchVisual(h);
            // Release before the game freezes gravity or pins the dead body.
            // Waiting for cState.dead would restore our old physics over theirs.
            h.OnDeath+=ReleaseForDeath;
            h.OnHazardDeath+=ReleaseForDeath;
            Camera.onPreCull+=BeforeRender;
            Camera.onPostRender+=exhaust.Restore;
        }
        // Some native clips select a new tk2d atlas after our LateUpdate.
        void BeforeRender(Camera camera)
        {
            if(Hero!=null&&(camera.cullingMask&(1<<Hero.gameObject.layer))!=0)
                cloak.Draw(this);
            exhaust.Draw(camera);
        }
        void ReleaseForDeath() => Stop(MotionRoute.Reset);
        static Vector2 Size(Collider2D c) => c is BoxCollider2D b?b.size:c is CapsuleCollider2D p?p.size:
            throw new NotSupportedException("Unsupported hero collider: "+c.GetType().Name);
        static void SetSize(Collider2D c,Vector2 value)
        { if(c is BoxCollider2D b) b.size=value; else if(c is CapsuleCollider2D p) p.size=value; }
        internal MotionRoute Route
        {
            get
            {
                if(Hero==null||Hero!=HeroController.instance||!Hero.isActiveAndEnabled||Hero.cState==null) return MotionRoute.Inactive;
                var s=Hero.cState;
                if(s.dead||s.hazardDeath||s.hazardRespawning||s.transitioning) return MotionRoute.Reset;
                if(!Enabled) return MotionRoute.Inactive;
                if(Hero.IsPaused()) return MotionRoute.Pause;
                if(s.recoiling||s.recoilingLeft||s.recoilingRight||s.recoilFrozen||s.castRecoiling||
                   s.bouncing||s.shroomBouncing||s.downSpikeBouncing) return MotionRoute.Impact;
                if(SurfaceSwim.Active(Hero)) return MotionRoute.Motor;
                if(!Hero.acceptingInput||Hero.controlReqlinquished||Hero.hero_state==ActorStates.no_input||
                   Hero.IsInputBlocked()||InteractManager.BlockingInteractable!=null||s.isInCutsceneMovement)
                    return MotionRoute.Script;
                if(s.swimming||SlideSurface.IsHeroSliding||s.onConveyorV||s.superDashing||s.backDashing||s.downSpiking||s.downSpikeAntic||s.downSpikeRecovery||
                   s.floating||s.doubleJumping||s.casting||s.isBinding||s.whipLashing||s.evading||s.mantling||
                   s.wallScrambling||s.shuttleCock||s.isSprinting||s.isBackSprinting||s.isBackScuttling||
                   s.isInCancelableFSMMove||(!Owned&&s.dashing)||Hero.hero_state==ActorStates.hard_landing||
                   Hero.hero_state==ActorStates.dash_landing) return MotionRoute.NativeAction;
                return MotionRoute.Motor;
            }
        }
        internal bool Eligible => Route==MotionRoute.Motor;
        bool CanRun()
        {
            var route=Route;
            if(route==MotionRoute.Motor) return true;
            if(route==MotionRoute.Pause)
            {
                controls.Clear();
                if(freeze!=null) ReleaseFreeze();
            }
            else
            {
                if(Owned) Stop(route);
                if(route==MotionRoute.Reset) { RefillOnAcquire=true; Delivery.EndPractice(this); }
                Flight.Observe(route);
            }
            return false;
        }
        internal bool SampleInput()
        {
            if(Plugin.Instance!.Heart.HoldInput) { controls.Clear(); return false; }
            // A native input poll must not be replayed by LateUpdate if control
            // changes before the next simulation tick.
            if(!CanRun()||!Owned) { sampleFrame=Time.frameCount; return false; }
            if(sampleFrame==Time.frameCount) return true;
            sampleFrame=Time.frameCount;
            Read(controls);
            return true;
        }
        internal void QueueExit(PlayerInput input) => queuedExit=input;
        internal PlayerInput ReadExit()
        {
            Read(exitKeys);
            var result=exitKeys.Take();
#if DEVELOPER_TESTS
            if(TestSummon) { result.SummonPressed=true; TestSummon=false; }
#endif
            result.DashPressed|=result.CrouchDashPressed;
            return result;
        }
        void Read(CrestInput target)
        {
            var a=Bridge.Input(Hero).inputActions;
            var p=Plugin.Instance!;
            var keys=p.Bindings.Read();
            if(keys.Down(MoveKey.Refill)) target.QueueRefill();
            target.Sample(keys.Axis(MoveKey.Left,a.Left.Value),keys.Axis(MoveKey.Right,a.Right.Value),
                keys.Axis(MoveKey.Down,a.Down.Value),keys.Axis(MoveKey.Up,a.Up.Value),p.DeadZone.Value,
                a.Jump.IsPressed||keys.Active(MoveKey.Jump),a.Jump.WasPressed||keys.Down(MoveKey.Jump),
                a.Dash.WasPressed||keys.Down(MoveKey.Dash),keys.Active(MoveKey.Grab)||(a.Attack.IsPressed&&ReplacesAttack(Hero)),
                keys.Down(MoveKey.CrouchDash),keys.Down(MoveKey.Grab)||(a.Attack.WasPressed&&ReplacesAttack(Hero)),
                keys.Down(MoveKey.Cloak),keys.LinkedDash);
        }
        internal void QueueSilkRefill() => controls.QueueRefill();
        internal void TrySilkRefill()
        {
            if(!Owned||!Eligible) return;
            var s=Hero.cState;
            var pd=Hero.playerData;
            int cost=Plugin.Instance!.DashRefillCost.Value;
            if(Motor.Dashes>=Motor.MaxDashes||Motor.Grounded||Motor.Landed||Motor.DashStarted||
               Motor.DashBlocked||s.preventDash||s.isToolThrowing||s.isUsingSilkSkill||
               ToolItemManager.ActiveState!=ToolsActiveStates.Active||pd.disableSilkAbilities||pd.silk<cost) return;
            int before=pd.silk;
            Hero.TakeSilk(cost);
            if(before-pd.silk!=cost) return;
            Motor.AddDashCharge();
            Refill.Play(Motor.Dashes);
            Plugin.Instance.RefillSound.Play(Hero,Plugin.Instance.RefillVolume.Value);
        }
        internal void Update()
        {
            // Keep the current cloak and crouch renderer together until Draw
            // switches them in LateUpdate.
            CanRun();
            if(!Owned&&pendingRestore&&Hero!=null) RestoreShape();
        }
        bool Acquire()
        {
            if(!Eligible) return false;
            int approach=Flight.HarpoonDirection;
            if(pendingRestore&&!RestoreShape()&&approach==0) return false;
            if(Scale!=Distance)
            {
                Scale=Distance;
                Motor.SetBodyUnit(BodyUnit/Scale);
                World=new UnityPixelWorld(Body,Scale,Motor.HalfWidth);
            }
            Vector2 feet=Body.position+feetOffset, velocity=Body.linearVelocity;
            Motor.Reset(feet.x/Scale,feet.y/Scale,velocity.x/Scale,velocity.y/Scale,Hero.cState.facingRight?1:-1,RefillOnAcquire);
            if(!Motor.TryFit(World,approach)) return false;
            pendingRestore=false;
            Flight.Configure();
            Flight.Resume();
            if(!RefillOnAcquire) Motor.ElapseNativeTime((float)(Time.timeAsDouble-releasedAt));
            World.ResetTransport();
            RefillOnAcquire=false;
            bodyType=Body.bodyType; gravity=Body.gravityScale; fullContacts=Body.useFullKinematicContacts;
            Owned=true; Body.bodyType=RigidbodyType2D.Kinematic; Body.useFullKinematicContacts=true;
            InternalCall=true;
            try { if(Hero.cState.wallSliding) Bridge.CancelWall(Hero); }
            finally { InternalCall=false; }
            TraceControl("resume after "+LastRelease);
            clock=default; lastPosition=Body.position;
            return true;
        }
        internal void BeforePhysics()
        {
            if(!CanRun()) return;
            if(!Owned&&!Acquire()) return;
            if(Displaced()) return;
            if(!World.Transport(Motor,Time.fixedDeltaTime))
            {
                // No standing or crouched space. Let native physics resolve
                // the squeeze without writing an embedded position.
                Stop(MotionRoute.Displacement);
                return;
            }
            Apply();
        }
        // Advance after input polling, even on frames without a 50 Hz physics update.
        // FixedUpdate owns platform deltas and synchronization, never the motor clock.
        void Advance()
        {
            if(!SampleInput()||Displaced()) return;
            Motor.NeutralDashAwayFromWall=ReplacesAttack(Hero);
            Motor.HeldJumpScale=Plugin.Instance!.HeldJumpScale.Value;
            Motor.PogoSpeed=Plugin.Instance.PogoSpeed.Value;
            Motor.ClimbScale=Plugin.Instance.ClimbScale.Value;
            Flight.Configure();
            Delivery.Sync(this);
            Motor.DashBlocked=Hero.cState.preventDash;
            if(freeze!=null)
            {
                clock.Advance(Mathf.Min(Time.unscaledDeltaTime,Time.maximumDeltaTime));
                if(clock.Paused) return;
                ReleaseFreeze();
            }
            else clock.Advance(Time.deltaTime);
            while(clock.Take())
            {
#if DEVELOPER_TESTS
                if(TestTicks>=TestLimit) { clock=default; break; }
#endif
                PlayerInput next=controls.Take();
#if DEVELOPER_TESTS
                if(TestInput.HasValue) next=TestInput.Value;
#endif
                if(!Motor.Dashing&&(next.DashPressed||next.CrouchDashPressed))
                    exitAim=next.LinkedDash?new Vector2Int(next.X,next.Y):default;
                if(queuedExit.HasValue)
                {
                    next=queuedExit.Value; queuedExit=null;
                    if(next.SummonPressed) next.GrabHeld=ReadExit().GrabHeld;
                    if(next.DashPressed) exitAim=new Vector2Int(next.X,next.Y);
                }
                // A shared direction/dash tap or traversal exit can end before launch.
                // Keep its direction through the freeze unless the player re-aims.
                if(Motor.WaitingForAim&&exitAim!=Vector2Int.zero)
                {
                    if(next.X==0&&next.Y==0) { next.X=exitAim.x; next.Y=exitAim.y; }
                    else exitAim=new Vector2Int(next.X,next.Y);
                }
                bool wasDash=Motor.Dashing, aiming=Motor.WaitingForAim;
                float startX=Motor.X,startY=Motor.Y;
                SurfaceSwim.Prepare(this);
                bool inWater=Motor.Swimming;
                Motor.Tick(next,World);
                if(inWater&&!Motor.Swimming) SurfaceSwim.TakeOff(this);
                Delivery.Track(this);
                Delivery.Play(Motor.Theo.Sound);
                Delivery.CheckImpact(this);
                if(!Motor.WaitingForAim&&!Motor.BufferedDash) exitAim=default;
                strike.Sweep(this,startX,startY);
                if(!Owned||!CanRun()) return;
                bool collected=Plugin.Instance.Heart.Touch(this,startX,startY);
                // Let landing and native contact rewards settle before charging.
                if(next.RefillPressed) TrySilkRefill();
#if DEVELOPER_TESTS
                TestTicks++;
                if(Motor.HitStop||Motor.Action=="pogo") TestImpactTick=TestTicks;
                if(Motor.DashStarted) TestDashTick=TestTicks;
                if(TestInput.HasValue) { var t=TestInput.Value; t.JumpPressed=t.DashPressed=t.CrouchDashPressed=t.GrabPressed=t.SummonPressed=t.RefillPressed=false; TestInput=t; }
#endif
                InternalCall=true;
                try
                {
                    if(wasDash&&!Motor.Dashing) Bridge.CancelDash(Hero);
                    if(Motor.Jumped) Bridge.StartJump(Hero);
                    if(Motor.DashStarted)
                    {
                        var fx=Hero.cState.onGround?Hero.dashBurstPrefab:Hero.airDashEffect;
                        Bridge.StartDash(Hero);
                        Bridge.DownDash(Hero)=false;
                        exhaust.Begin(fx,next.X,next.Y);
                    }
                    else if(aiming&&!Motor.WaitingForAim)
                        exhaust.Aim(Motor.StrikeX,Motor.StrikeY);
                    if(Motor.Landed) Bridge.Land(Hero);
                }
                finally { InternalCall=false; }
                if(!Owned||!CanRun()) return;
                if(Motor.Action.Length>0)
                {
                    LastAction=Motor.Action;
                    if(Plugin.Instance.Trace.Value) Plugin.Instance.Report(Motor.Action+" v="+Motor.SpeedX+","+Motor.SpeedY+" dash="+Motor.Dashes);
                }
                if(Motor.DashStarted||Motor.HitStop)
                {
#if DEVELOPER_TESTS
                    if(TestNoFreeze) continue;
#endif
                    clock.Freeze(collected?.2f:Motor.HitStop?.05f:Plugin.Instance.FreezeTime.Value);
                    if(!clock.Paused) { Motor.CompleteHostFreeze(); continue; }
                    freeze=TimeManager.CreateTimeControl(1f); freeze.TimeScale=0;
                    break;
                }
            }
            Apply();
            var pos=Body.position;
            Hero.transform.position=new Vector3(pos.x,pos.y,Hero.transform.position.z);
        }
        internal void AfterPhysics()
        {
            if(!CanRun()||!Owned) return;
            // Sweep the zone offset at motor frequency instead of applying it twice.
            if(Hero.cState.inConveyorZone&&
               (Body.position-lastPosition-Vector2.right*(Hero.conveyorSpeed*Time.fixedDeltaTime)).sqrMagnitude<.000001f)
            { Apply(); return; }
            if(!Displaced()) Apply();
        }
        bool Displaced([System.Runtime.CompilerServices.CallerMemberName] string phase="")
        {
            // Check both sides of FixedUpdate: a script can move the body
            // inside the native update, before the next input poll.
            var delta=(Body.position-lastPosition)/Scale;
            if(delta.sqrMagnitude<=.25f) return false;
            // A collision callback may lift the body at a ramp seam. Only
            // ignore a small vertical correction on a verified walkable step.
            if(Motor.State==PlayerMotion.Normal&&Motor.Grounded&&Mathf.Abs(delta.x)<=.5f&&
               delta.y>0&&delta.y<=2&&World.TryWalkStep(Motor.X,Motor.Y,Motor.Height,Motor.Facing,out _))
                return false;
            if(Plugin.Instance?.Trace.Value==true)
                Plugin.Instance.Report("displacement in "+phase+" deltaPx="+delta+" motor="+Motor.State+" grounded="+Motor.Grounded);
            Stop(MotionRoute.Displacement);
            return true;
        }
        void Apply()
        {
            Body.gravityScale=0; Body.linearVelocity=Vector2.zero;
            Body.position=new Vector2(Motor.X*Scale,Motor.Y*Scale)-feetOffset;
            lastPosition=Body.position;
            if(!Hero.cState.attacking)
            {
                if(Motor.Facing>0) Hero.FaceRight(); else Hero.FaceLeft();
            }
            var s=Hero.cState;
            s.onGround=Motor.Grounded; s.jumping=!Motor.Grounded&&Motor.SpeedY>0;
            s.falling=!Motor.Grounded&&Motor.SpeedY<0; s.dashing=Motor.Dashing;
            s.airDashing=Motor.Dashing&&!Motor.Grounded;
            s.wallSliding=false;
            Bridge.AirDashed(Hero)=!Motor.HasDash;
            InternalCall=true;
            try { if(!s.swimming) Bridge.SetState(Hero,Motor.Grounded?(Mathf.Abs(Motor.SpeedX)>1?ActorStates.running:ActorStates.idle):ActorStates.airborne); }
            finally { InternalCall=false; }
            ApplyShape();
        }
        internal void ApplyShape()
        {
            ApplyShapeAt(new Vector2(Motor.X*Scale,Motor.Y*Scale),Motor.Height,Motor.Ducking);
        }
        void ApplyShapeAt(Vector2 feet,float height,bool duck)
        {
            var lossy=collider.transform.lossyScale;
            Vector2 size=new Vector2(8*BodyUnit/Mathf.Abs(lossy.x),height*Scale/Mathf.Abs(lossy.y));
            SetSize(collider,size);
            var center=new Vector3(feet.x,feet.y+height/2*Scale,collider.transform.position.z);
            collider.offset=collider.transform.InverseTransformPoint(center);
            if(hurt!=null)
            {
                var hs=hurt.transform.lossyScale;
                float hurtHeight=duck?4:9;
                hurt.size=new Vector2(8*BodyUnit/Mathf.Abs(hs.x),hurtHeight*BodyUnit/Mathf.Abs(hs.y));
                hurt.offset=hurt.transform.InverseTransformPoint(new Vector3(feet.x,feet.y+(2+hurtHeight/2)*BodyUnit,hurt.transform.position.z));
            }
        }
        internal void LateUpdate()
        {
            if(Hero==null) return;
            if(Owned) Advance();
            else Delivery.NativeSwim(this);
            if(Owned) { ApplyShape(); Edge.Draw(this); }
            else if(pendingRestore) ApplyShapeAt(Body.position+feetOffset,6*Motor.BodyUnit,true);
            Pose.Draw(this,pendingRestore);
            cloak.Draw(this);
            JellyArt.Draw(this);
            Delivery.Draw(this);
            Refill.Draw(this);
        }
        void ReleaseFreeze()
        { freeze?.Release(); freeze=null; clock.EndPause(); Motor.CompleteHostFreeze(); }
        void TraceControl(string change)
        {
            if(Plugin.Instance?.Trace.Value==true)
                Plugin.Instance.Report("control "+change+" frame="+Time.frameCount+" dash="+Motor.Dashes+
                    " stamina="+Motor.Stamina+" velocity="+(Body!=null?Body.linearVelocity:Vector2.zero));
        }
        internal void Stop(MotionRoute reason=MotionRoute.Inactive)
        {
            if(InternalCall) return;
            if(reason==MotionRoute.Reset) { RefillOnAcquire=true; Flight.Clear(); }
            if(reason==MotionRoute.Reset||reason==MotionRoute.Inactive)
            {
                Delivery.EndPractice(this);
                cloak.Restore();
            }
            if(!Owned) return;
            Flight.Release(reason); queuedExit=null; exitKeys.Clear(); exitAim=default;
#if DEVELOPER_TESTS
            TestReleases++;
#endif
            LastRelease=reason;
            releasedAt=Time.timeAsDouble;
            sampleFrame=Time.frameCount;
            ReleaseFreeze();
            controls.Clear(); Motor.ClearInput(); clock=default;
            strike.Clear(); Edge.Hide(); Refill.Hide(); exhaust.Clear();
            Motor.ClearJelly(); JellyArt.Hide();
            Owned=false;
            if(Hero!=null&&Motor.Dashing&&Hero.cState.dashing)
            {
                InternalCall=true;
                try { Bridge.CancelDash(Hero,false); }
                finally { InternalCall=false; }
            }
            if(Body!=null)
            {
                // Native actions can deliberately set zero. Only export motor
                // momentum on opt-out or an explicit request to keep velocity.
                Vector2 handoffVelocity=Body.linearVelocity;
                if(handoffVelocity==Vector2.zero&&(reason==MotionRoute.Inactive||reason==MotionRoute.KeepMomentum))
                    handoffVelocity=new Vector2(Motor.SpeedX,Motor.SpeedY)*Scale;
                Body.bodyType=bodyType; Body.useFullKinematicContacts=fullContacts; Body.gravityScale=gravity;
                Body.linearVelocity=handoffVelocity;
            }
            if(Hero!=null)
            {
                pendingRestore=true; RestoreShape();
            }
            TraceControl("release "+reason);
            Pose.Reset();
            if(reason!=MotionRoute.Inactive&&reason!=MotionRoute.Reset) cloak.Draw(this);
        }
        bool RestoreShape()
        {
            float w=originalSize.x*Mathf.Abs(collider.transform.lossyScale.x)/Scale;
            float h=originalSize.y*Mathf.Abs(collider.transform.lossyScale.y)/Scale;
            Vector2 center=collider.transform.TransformPoint(originalOffset);
            if(World.Solid(center.x/Scale-w/2,center.y/Scale-h/2,w,h)) return false;
            SetSize(collider,originalSize); collider.offset=originalOffset;
            if(hurt!=null) { hurt.size=hurtSize; hurt.offset=hurtOffset; }
            pendingRestore=false; return true;
        }
        internal bool Deflected(GameObject source) => Owned&&Enabled&&strike.Deflected(source);
        internal bool Bounced(GameObject source) => Owned&&Enabled&&strike.Bounced(source);
        internal void Dispose()
        {
            Camera.onPreCull-=BeforeRender;
            Camera.onPostRender-=exhaust.Restore;
            if(Hero!=null) { Hero.OnDeath-=ReleaseForDeath; Hero.OnHazardDeath-=ReleaseForDeath; }
            Stop(); strike.Dispose(); cloak.Dispose(); Pose.Dispose(); Edge.Dispose(); JellyArt.Dispose();
            Delivery.Dispose(this); Refill.Dispose();
        }
    }
}
