using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CelesteSilk
{
    internal static class Bridge
    {
        internal static readonly AccessTools.FieldRef<HeroController, InputHandler> Input = AccessTools.FieldRefAccess<HeroController, InputHandler>("inputHandler");
        internal static readonly AccessTools.FieldRef<HeroController, bool> AirDashed = AccessTools.FieldRefAccess<HeroController, bool>("airDashed");
        internal static readonly AccessTools.FieldRef<HeroController, bool> DownDash = AccessTools.FieldRefAccess<HeroController, bool>("dashingDown");
        internal static readonly AccessTools.FieldRef<HeroController, float> Cooldown = AccessTools.FieldRefAccess<HeroController, float>("dashCooldownTimer");
        internal static readonly AccessTools.FieldRef<HeroController,bool> AttackQueue=Flag("attackQueuing");
        internal static void ClearMotionQueues(HeroController hero)
        {
            JumpQueue(hero)=DoubleQueue(hero)=DashQueue(hero)=WallQueue(hero)=ReleaseQueue(hero)=false;
        }
        static AccessTools.FieldRef<HeroController,bool> Flag(string name) => AccessTools.FieldRefAccess<HeroController,bool>(name);
        static readonly AccessTools.FieldRef<HeroController,bool> JumpQueue=Flag("jumpQueuing"),DoubleQueue=Flag("doubleJumpQueuing"),
            DashQueue=Flag("dashQueuing"),WallQueue=Flag("queuedWallJumpInterrupt"),ReleaseQueue=Flag("jumpReleaseQueuing");
        private static readonly MethodInfo Dash = Need("HeroDash", typeof(bool));
        private static readonly MethodInfo Jump = Need("HeroJump", typeof(bool));
        private static readonly MethodInfo Cancel = Need("CancelDash", typeof(bool));
        private static readonly MethodInfo Airborne = Need("BecomeAirborne");
        private static readonly MethodInfo WallCancel = Need("CancelWallsliding");
        private static readonly MethodInfo State = Need("SetState", typeof(GlobalEnums.ActorStates));
        private static readonly MethodInfo Ground = Need("BackOnGround", typeof(bool));
        private static readonly object[] Yes = { true }, No = { false };
        private static MethodInfo Need(string name, params Type[] args) =>
            AccessTools.Method(typeof(HeroController), name, args) ?? throw new MissingMethodException(name);
        internal static void Validate() { _ = Dash; _ = Jump; _ = Cancel; _ = Airborne; _ = WallCancel; }
        internal static void StartDash(HeroController h) => Dash.Invoke(h, No);
        internal static void StartJump(HeroController h) => Jump.Invoke(h, No);
        internal static void CancelDash(HeroController h,bool cancelSprint=true) => Cancel.Invoke(h, cancelSprint?Yes:No);
        internal static void BecomeAirborne(HeroController h) => Airborne.Invoke(h, null);
        internal static void CancelWall(HeroController h) => WallCancel.Invoke(h, null);
        internal static void SetState(HeroController h, GlobalEnums.ActorStates state) => State.Invoke(h, new object[] { state });
        internal static void Land(HeroController h) => Ground.Invoke(h, No);
    }
}
