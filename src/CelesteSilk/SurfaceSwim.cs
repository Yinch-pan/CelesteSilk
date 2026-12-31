using System;
using HarmonyLib;
using UnityEngine;

namespace CelesteSilk
{
    // Keep the water controller's animation, splashes, hazard handling and
    // surface alignment. Only replace locomotion in ordinary horizontal pools.
    internal static class SurfaceSwim
    {
        static readonly AccessTools.FieldRef<HeroWaterController,SurfaceWaterRegion> Region=
            AccessTools.FieldRefAccess<HeroWaterController,SurfaceWaterRegion>("insideRegion");
        static readonly AccessTools.FieldRef<HeroWaterController,bool> Locked=
            AccessTools.FieldRefAccess<HeroWaterController,bool>("isRoarLocked");
        static readonly AccessTools.FieldRef<HeroWaterController,double> EntryDelay=
            AccessTools.FieldRefAccess<HeroWaterController,double>("entryDelayTime");
        static readonly AccessTools.FieldRef<HeroWaterController,bool> Queued=
            AccessTools.FieldRefAccess<HeroWaterController,bool>("isJumpQueued");
        static readonly Action<HeroWaterController,bool,bool> Leave=
            AccessTools.MethodDelegate<Action<HeroWaterController,bool,bool>>(
                AccessTools.Method(typeof(HeroWaterController),"ExitedWater"));

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HeroWaterController),"EnteredWater"),
                prefix:new HarmonyMethod(typeof(SurfaceSwim),nameof(CanEnter)));
            foreach(string method in new[]{"TryDoJump","CanDash","UpdateMoveVelocity"})
                harmony.Patch(AccessTools.Method(typeof(HeroWaterController),method),
                    prefix:new HarmonyMethod(typeof(SurfaceSwim),nameof(UseNative)));
        }
        static bool CanEnter(HeroWaterController __instance)
        {
            var r=Runtime.Current;
            if(r==null||!r.Owned||!Runtime.Enabled||r.Hero.WaterCtrl!=__instance||
               r.DepartingPool==null||Region(__instance)!=r.DepartingPool) return true;
            // Native re-entry compares two interpolated positions. During a
            // kinematic launch the trigger may still overlap on the way up.
            if(r.Motor.SpeedY>0||r.Body.position.y>r.DepartingPool.HeroSurfaceY+.01f) return false;
            r.DepartingPool=null;
            return true;
        }
        static bool UseNative(HeroWaterController __instance)
        {
            var r=Runtime.Current;
            return r==null||!r.Owned||r.Hero.WaterCtrl!=__instance||!r.Eligible||!Active(r.Hero);
        }
        internal static bool Active(HeroController hero)
        {
            if(!hero.cState.swimming||hero.cState.isInCutsceneMovement||
               InteractManager.BlockingInteractable!=null) return false;
            var ctrl=hero.WaterCtrl;
            if(ctrl==null||!ctrl.IsInWater||Locked(ctrl)) return false;
            var pool=Region(ctrl);
            return pool!=null&&!pool.IsAngled&&!pool.IsFlowHazard;
        }
        internal static void Prepare(Runtime r)
        {
            var m=r.Motor;
            if(r.DepartingPool!=null&&!r.Hero.WaterCtrl.IsInWater) r.DepartingPool=null;
            m.Swimming=Active(r.Hero);
            m.SwimFlow=m.Swimming?Region(r.Hero.WaterCtrl).FlowSpeed/r.Scale:0;
        }
        internal static void TakeOff(Runtime r)
        {
            var hero=r.Hero;
            var ctrl=hero.WaterCtrl;
            r.DepartingPool=Region(ctrl);
            EntryDelay(ctrl)=Time.timeAsDouble+.05;
            Queued(ctrl)=false;
            hero.ResetInputQueues();
            Leave(ctrl,true,false);
        }
    }
}
