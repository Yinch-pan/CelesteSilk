namespace CelesteSilk
{
    internal static class Hooks
    {
        static Runtime? Active(HeroController h) => Runtime.Current?.Hero==h?Runtime.Current:null;
        internal static bool DoubleJump(HeroController __instance) =>
            __instance!=HeroController.instance||!Runtime.Enabled;
        internal static bool CanDoubleJump(HeroController __instance,ref bool __result)
        {
            if(DoubleJump(__instance)) return true;
            __result=false;
            return false;
        }
        internal static void HarpoonEnd(HeroController __instance) => Active(__instance)?.Flight.HarpoonEnd();
        internal static void WallState(HeroController __instance,string __0,ref bool __result)
        {
            // The harpoon input and direct Silkspear event bypass ThrowTool.
            // Answer their startup query only. Let the native wall branch
            // choose the kick, facing, silk cost and subsequent hit logic.
            if(__result||__0!="wallSliding") return;
            var r=Active(__instance);
            if(r==null||!r.Owned||r.Motor.State!=Movement.PlayerMotion.Climb||!r.Eligible) return;
            __result=__instance.harpoonDashFSM?.ActiveStateName=="Take Control"||
                __instance.silkSpecialFSM?.ActiveStateName=="N throw Flip?";
        }
        internal static void PrepareFlip(HeroController __instance) => Active(__instance)?.Flight.PrepareFlip();
        internal static void ConfirmFlip(HeroController __instance,bool ___startWithFlipJump)
        {
            if(___startWithFlipJump) Active(__instance)?.Flight.ConfirmFlip();
        }
        // Only intercept the hero's idle Bind listener. Other Cast listeners
        // (including ongoing heals) must receive the original button events.
        internal static bool BindInput(HutongGames.PlayMaker.Actions.ListenForCast __instance)
        {
            var r=Runtime.Current;
            if(r==null||!r.Owned||r.Hero==null||__instance.Fsm.Name!="Bind"||
               __instance.State.Name!="Idle"||__instance.Owner!=r.Hero.gameObject) return true;
            var input=Bridge.Input(r.Hero).inputActions;
            if(!input.Cast.WasPressed||!r.Eligible||r.Motor.MaxDashes==0) return true;
            if(!input.Up.IsPressed&&!Plugin.Instance!.Bindings.Read().Active(MoveKey.Up)) return true;
            r.QueueSilkRefill();
            return false;
        }
        internal static void Input(HeroController __instance,out bool __state)
        {
            __state=false;
            try { __state=Runtime.For(__instance)?.SampleInput()==true; }
            catch(System.Exception ex) { Plugin.Instance!.Fail(ex); }
        }
        internal static void AfterInput(HeroController __instance,bool __state)
        {
            if(__state&&Active(__instance)?.Owned==true) Bridge.ClearMotionQueues(__instance);
            if(Runtime.ReplacesAttack(__instance)) Bridge.AttackQueue(__instance)=false;
        }
        // These are actual native events. Polling airDashed every frame would
        // confuse a grounded reset or our own mirror write with a fresh bounce.
        internal static void RefreshAir(HeroController __instance)
        {
            var r=Active(__instance);
            if(r==null||r.InternalCall||!Runtime.Enabled) return;
            // Pods and balloons enter the native downspike bounce before
            // ResetAirMoves. A plain reset still guarantees just one charge.
            if(__instance.cState.downSpikeBouncing||__instance.harpoonDashFSM?.ActiveStateName=="Ring Grab")
                r.Motor.RefillDashes();
            else r.Motor.RestoreAirDash();
        }
        internal static void SpecialBounce(HeroController __instance)
        {
            var r=Active(__instance);
            if(r!=null&&!r.InternalCall&&Runtime.Enabled) r.Motor.RefillDashes();
        }
        internal static void BalloonBounce()
        {
            if(HeroController.instance!=null) SpecialBounce(HeroController.instance);
        }
        internal static void Bounce(HeroController __instance,bool __0,bool __result)
        { if(__result&&__0) SpecialBounce(__instance); }
        internal static void BeforeHighBounce(HeroController __instance,out bool __state)
            => __state= !__instance.cState.bouncing;
        internal static void HighBounce(HeroController __instance,bool __state)
        { if(__state&&__instance.cState.bouncing) SpecialBounce(__instance); }
        internal static void NativeDash(HeroController __instance,bool __0)
        {
            var r=Active(__instance);
            if(r!=null&&!r.InternalCall&&!r.Owned&&!__0&&__instance.cState.airDashing)
                r.Motor.UseNativeAirDash();
        }
        internal static void Landed(HeroController __instance)
        {
            var r=Active(__instance);
            if(r!=null&&!r.Owned&&!r.InternalCall&&__instance.cState.onGround) r.Motor.NativeLanding();
        }
        // Leave the native action intact for menus, dialogue and the grip.
        // CanAttackAction is shared with tool throws, so gate only needle actions.
        internal static bool NativeSlash(HeroController __instance) => !Runtime.ReplacesAttack(__instance);
        internal static bool NativeCharge(HeroController __instance,ref bool __result,bool ___allowNailChargingWhileRelinquished)
        {
            if(!Runtime.ReplacesAttack(__instance)||
               (__instance.controlReqlinquished&&___allowNailChargingWhileRelinquished)) return true;
            __result=false;
            return false;
        }
        internal static void BeforePhysics(HeroController __instance)
        { try { Runtime.For(__instance)?.BeforePhysics(); } catch(System.Exception ex) { Plugin.Instance!.Fail(ex); } }
        internal static void AfterPhysics(HeroController __instance)
        { try { Active(__instance)?.AfterPhysics(); } catch(System.Exception ex) { Plugin.Instance!.Fail(ex); } }
        // HeroJump also clears InControl's held state. Only suppress that
        // reset when invoking it for this motor's animation and effects.
        internal static bool JumpReset(HeroController __instance)
        { var r=Active(__instance); return r==null||!r.Owned||!r.InternalCall; }
        internal static bool NativeMotion(HeroController __instance)
        { var r=Active(__instance); return r==null||!r.Owned||r.InternalCall; }
        // A native clash still reports its events. The motor already provides
        // the rebound, so avoid applying a second displacement during that call.
        internal static bool NativeRecoil(HeroController __instance) =>
            Active(__instance)?.ResolvingContact!=true;
        internal static bool NativeCapability(HeroController __instance, ref bool __result)
        {
            var r=Active(__instance);
            if(r==null||!r.Owned||r.InternalCall) return true;
            __result=false; return false;
        }
        internal static bool CanDash(HeroController __instance,ref bool __result)
        {
            if(Active(__instance)?.Flight.RingDashPending!=true)
                return NativeCapability(__instance,ref __result);
            __result=false;
            return false;
        }
        // A normal slash resolves facing from move_input at startup. While
        // gripping a wall the motor still needs to face into that same wall.
        internal static void AimWallAttack(HeroController __instance,GlobalEnums.AttackDirection __0,out float? __state)
        {
            __state=null;
            var r=Active(__instance);
            if(__0!=GlobalEnums.AttackDirection.normal||r==null||!r.Owned||!r.Eligible||
                r.Motor.State!=Movement.PlayerMotion.Climb) return;
            __state=__instance.move_input;
            __instance.move_input=-r.Motor.Facing;
        }
        internal static void RestoreMoveInput(HeroController __instance,float? __state)
        {
            if(__state.HasValue) __instance.move_input=__state.Value;
        }
        // ThrowTool reads wallSliding for the spawn point, throw offset,
        // velocity and skill events. Keep it local to the native call so
        // native movement never starts a second wall slide.
        internal static void BeginWallTool(HeroController __instance,out bool __state)
        {
            var r=Active(__instance);
            __state=r!=null&&r.Owned&&r.Motor.State==Movement.PlayerMotion.Climb&&
                !__instance.cState.wallSliding&&r.Eligible;
            if(__state) __instance.cState.wallSliding=true;
        }
        internal static void EndWallTool(HeroController __instance,bool __state)
        {
            if(__state) __instance.cState.wallSliding=false;
        }
        internal static void BeginWallThrowPose(HeroController ___heroCtrl,out bool __state)
        {
            __state=false;
            if(___heroCtrl!=null&&___heroCtrl.cState.isToolThrowing)
                BeginWallTool(___heroCtrl,out __state);
        }
        internal static void EndWallThrowPose(HeroController ___heroCtrl,bool __state) =>
            EndWallTool(___heroCtrl,__state);
        internal static bool Contact(HeroController __instance,UnityEngine.GameObject __0,GlobalEnums.HazardType __3)
        {
            var r=Active(__instance);
            if(r==null) return true;
            if(__3==GlobalEnums.HazardType.ENEMY) return !r.Deflected(__0)&&!r.Bounced(__0);
            return (__3!=GlobalEnums.HazardType.SPIKES&&__3!=GlobalEnums.HazardType.COAL_SPIKES)||!r.Bounced(__0);
        }
        internal static void HardLand(HeroController __instance, ref bool __result)
        { if(Active(__instance)?.Owned==true) __result=false; }
        internal static void Interrupt(HeroController __instance) => Active(__instance)?.Stop(MotionRoute.Script);
        internal static void KeepMomentum(HeroController __instance) => Active(__instance)?.Stop(MotionRoute.KeepMomentum);
        internal static void Reset(HeroController __instance)
            => Active(__instance)?.Stop(MotionRoute.Reset);
    }
}
