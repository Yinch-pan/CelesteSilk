using CelesteSilk.Movement;
using UnityEngine;

namespace CelesteSilk
{
    // Observe the native abilities, including their costs and collision branches.
    // A queued exit is delivered once, after native control has been restored.
    internal sealed class Traversal
    {
        readonly Runtime runtime;
        HeroController Hero => runtime.Hero;
        PixelPlayer Motor => runtime.Motor;
        bool soaring,harpoon,travelled;
        bool ringAntic,ringJump;
        float ringY;
        float incomingX,carryX;
        int direction;
        PlayerInput exit;
        internal bool Exiting => exit.DashPressed||exit.JumpPressed||exit.SummonPressed;
        internal bool RingDashPending { get; private set; }
        internal bool WallNeedle { get; private set; }
        internal int HarpoonDirection => harpoon&&travelled?direction:0;
        internal Traversal(Runtime r) { runtime=r; }

        internal void Configure()
        {
            var p=Plugin.Instance!;
            var data=Hero.playerData;
            bool practice=!p.RequireAbilities.Value;
            Motor.SetDashCapacity(!practice&&!data.hasDash?0:data.hasDoubleJump?2:practice?p.DashCount.Value:1);
            Motor.EnableGlide=practice||data.hasBrolly;
            // The native collision flag can refer to the floor or the other
            // wall. UnityPixelWorld checks the actual face of each probe.
            Motor.EnableWallJump=practice||data.hasWalljump;
            Motor.UpdraftSpeed=Hero.cState.inUpdraft&&Hero.fsm_brollyControl!=null?
                Mathf.Abs(Hero.fsm_brollyControl.FsmVariables.FindFsmFloat("Target Updraft Speed")?.Value??0)/runtime.Scale:0;
            var s=Hero.cState;
            Motor.WalkLimit=s.inWalkZone?Hero.GetWalkSpeed()/runtime.Scale:0;
            Motor.InConveyorZone=s.inConveyorZone;
            Motor.ConveyorX=s.inConveyorZone||s.onConveyor?Hero.conveyorSpeed/runtime.Scale:0;
            Motor.WindX=0;
            if(s.inWindRegion&&Motor.EnableGlide)
                foreach(var region in UmbrellaWindRegion.EnumerateActiveRegions())
                    if(region!=null&&region.IsInside) Motor.WindX+=region.SpeedX/runtime.Scale;
        }

        internal void Clear()
        {
            soaring=harpoon=travelled=WallNeedle=false;
            ringAntic=ringJump=RingDashPending=false;
            incomingX=carryX=0; direction=0; exit=default;
        }
        internal void Release(MotionRoute reason)
        {
            Clear();
            WallNeedle=reason==MotionRoute.KeepMomentum&&Motor.State==PlayerMotion.Climb&&Hero!=null&&
                (Hero.harpoonDashFSM?.ActiveStateName=="Take Control"||Hero.silkSpecialFSM?.ActiveStateName=="N Throw Start");
            incomingX=Motor.SpeedX*runtime.Scale;
        }
        internal void Observe(MotionRoute route)
        {
            if(route==MotionRoute.Reset||route==MotionRoute.Inactive) { Clear(); return; }
            if(route==MotionRoute.Pause) return;
            // Normal soar cancellation can queue a native upward bounce.
            // Replace this exit without overriding a damage recoil.
            var s=Hero.cState;
            if(route==MotionRoute.Impact&&soaring&&Exiting&&!s.recoilFrozen&&!s.recoiling&&
               !s.recoilingLeft&&!s.recoilingRight&&!s.castRecoiling&&!s.shroomBouncing&&
               (s.downSpikeBouncing||s.bouncing))
            {
                if(s.downSpikeBouncing) Hero.CancelDownSpikeBounces();
                return;
            }
            if(route==MotionRoute.Impact) { Clear(); return; }
            var jump=Hero.superJumpFSM;
            var state=jump!=null?jump.ActiveStateName:"";
            if((state=="Dashing"||state=="Cancelable")&&Hero.cState.superDashing)
            {
                if(!soaring)
                {
                    Configure();
                    Motor.RefillDashes();
                    soaring=true;
                }
                SampleExit();
                if(Exiting&&state=="Cancelable")
                {
                    jump!.SendEvent("NORM CANCEL");
                    if(Plugin.Instance!.Trace.Value) Plugin.Instance.Report("soar cancel -> "+jump.ActiveStateName);
                }
            }
            else if(soaring&&(state=="Fall Needle Cancel"||state=="Air Cancel"))
            {
                // The game's own Jump/Attack listener can run before our Update.
                SampleExit();
            }
            else if(soaring&&state!="Inactive"&&state!="Regain Control To Idle"&&state!="Reset Effects")
            { soaring=false; exit=default; }

            var needle=Hero.harpoonDashFSM;
            string phase=needle!=null?needle.ActiveStateName:"";
            if(needle!=null&&!soaring&&!Exiting&&IsRingGrip(phase))
                TryRingDash(needle,phase);
            if(ringAntic&&phase=="Ring Jump Antic") ringY=Hero.transform.position.y;
            if(phase=="Antic"||phase=="Throw") harpoon=true;
            if(harpoon&&phase=="Dash")
            {
                float vx=runtime.Body.linearVelocity.x;
                if(Mathf.Abs(vx)>.01f) { travelled=true; direction=vx>0?1:-1; }
            }
            if(phase=="Enemy Bounce"||phase=="Dash To Enemy"||phase=="Ring Dash"||
               phase=="Bounce Up"||phase=="Cancel All"||phase=="Wallslide Cancel")
                harpoon=travelled=WallNeedle=false;
        }
        static bool IsRingGrip(string phase) => phase is "Ring Grab" or "Jump Cancel Window" or
            "Ring Grabbing" or "Ring Turn" or "Turn Cancel" or "Look Up" or "Look Down" or
            "Look Up Rs" or "Look Down Rs" or "Look Up End" or "Look Down End";

        void TryRingDash(PlayMakerFSM needle,string phase)
        {
            if(!Motor.HasDash||Hero.cState.preventDash||Hero.IsInputBlocked()||
               Hero.cState.isInCutsceneMovement||InteractManager.BlockingInteractable!=null||
               (Plugin.Instance!.RequireAbilities.Value&&!Hero.playerData.hasDash)) return;
            var key=runtime.ReadExit();
            if(!key.DashPressed||key.JumpPressed) return;
            // The ring owns position until EJECT and the native gravity unlock.
            // The motor spends the charge only after ownership has returned.
            RingDashPending=true;
            exit=new PlayerInput{X=key.X,Y=key.Y,DashPressed=true,CrouchDashPressed=key.CrouchDashPressed};
            if(phase is "Ring Grabbing" or "Ring Turn" or "Look Up" or "Look Down")
                needle.SendEvent("FORCE DISCONNECT");
            else
                // The early catch and look transition states lack this event.
                needle.SetState("Force Disconnect");
        }
        internal void PrepareFlip()
        {
            ringAntic=!runtime.Owned&&Runtime.Enabled&&Hero.harpoonDashFSM?.ActiveStateName=="Ring Jump Antic";
            ringJump=false;
            ringY=Hero.transform.position.y;
        }
        internal void ConfirmFlip()
        {
            // The DROP path also queues a flip. The upward exit translates
            // the hero +1.5 units, a drop goes down and a forced exit stays put.
            ringJump=ringAntic&&Hero.cState.jumping&&Hero.transform.position.y>ringY+.5f;
            ringAntic=false;
        }
        void SampleExit()
        {
            if(Exiting) return;
            var key=runtime.ReadExit();
            if(key.DashPressed&&Motor.HasDash)
                exit=new PlayerInput{X=key.X,Y=key.Y,DashPressed=true,CrouchDashPressed=key.CrouchDashPressed};
            else if(key.JumpPressed) exit=new PlayerInput{X=key.X,JumpPressed=true};
            else if(key.SummonPressed&&Motor.EnableGlide) exit=new PlayerInput{SummonPressed=true};
        }
        internal void HarpoonEnd()
        {
            if(!harpoon||!travelled||Hero.cState.onGround||Hero.cState.touchingWall) return;
            float native=runtime.Body.linearVelocity.x;
            if(native*direction<0) return;
            carryX=direction*Mathf.Max(native*direction,incomingX*direction);
        }
        internal void Resume()
        {
            if(ringJump&&!Hero.cState.onGround)
            {
                Motor.LaunchFromRing(Plugin.Instance!.RingJumpSpeed.Value);
                if(Plugin.Instance.Trace.Value) Plugin.Instance.Report("ring-jump vy="+Motor.SpeedY+" dash="+Motor.Dashes);
            }
            if(carryX!=0&&!Hero.cState.onGround&&!Hero.cState.touchingWall&&Motor.SpeedX*carryX>=0&&
               Mathf.Abs(carryX)>Mathf.Abs(Motor.SpeedX*runtime.Scale))
                Motor.SetVelocity(carryX/runtime.Scale,Motor.SpeedY);
            if(Exiting)
            {
                Bridge.ClearMotionQueues(Hero);
                if(exit.JumpPressed) Motor.SoarJump=true;
                runtime.QueueExit(exit);
            }
            Clear();
        }
    }
}
