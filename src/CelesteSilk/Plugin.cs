using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace CelesteSilk
{
    [BepInPlugin(Id,"Celeste Silk","0.7.9.11")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id="yinch.celestesilk";
        internal static Plugin? Instance;
        internal ConfigEntry<bool> Enabled=null!, RequireAbilities=null!, Hud=null!, Trace=null!, DashOnly=null!;
        internal ConfigEntry<int> DashCount=null!, DashRefillCost=null!;
        internal ConfigEntry<float> PogoSpeed=null!, RingJumpSpeed=null!;
        internal ConfigEntry<float> SameTargetInterval=null!;
        internal ConfigEntry<bool> TheoEnabled=null!;
        internal ConfigEntry<KeyCode> TheoPracticeKey=null!;
        internal ConfigEntry<float> TheoVolume=null!;
        internal ConfigEntry<bool> VoiceEnabled=null!, CloakColors=null!;
        internal ConfigEntry<float> VoiceVolume=null!, RefillVolume=null!;
        internal readonly RefillSound RefillSound=new();
        internal SummitHeart Heart=null!;
        internal ConfigEntry<KeyCode> ToggleKey=null!;
        internal CrestBindings Bindings=null!;
        internal ConfigEntry<float> DeadZone=null!, FreezeTime=null!, DistanceScale=null!;
        internal ConfigEntry<float> HeldJumpScale=null!, ClimbScale=null!;
        Harmony? harmony;
        internal void Report(string message) => Logger.LogInfo(message);
        private void Awake()
        {
            Instance=this;
            Heart=new SummitHeart(Config);
            TheoEnabled=Config.Bind("Delivery","TheoCrystal",true,"Carry and throw active courier deliveries with Grab, including ordinary supplies and the rasher.");
            TheoPracticeKey=Config.Bind("Delivery","TheoPracticeKey",KeyCode.F9,
                    "没有送货时召唤或收起练习包裹。Toggle a practice parcel outside deliveries.");
            TheoVolume=Config.Bind("Audio","TheoVolume",.6f,new ConfigDescription("Parcel pickup, throw and impact sounds.",new AcceptableValueRange<float>(0,1)));
            Enabled=Config.Bind("General","Enabled",true,"Enable Madeline crest movement and dash strikes. Toggle at runtime with ToggleKey.");
            RequireAbilities=Config.Bind("General","RequireAbilities",true,"Require dash, double jump, wall and glide unlocks. Practice does not unlock native skills.");
            Hud=Config.Bind("General","ShowHUD",true,"Show the Madeline frame, dash crystals and climbing stamina around the native silk orb.");
            CloakColors=Config.Bind("General","CloakColors",true,"Show remaining Madeline dashes on the cloak. Blue for empty, red for one, pink for two.");
            VoiceEnabled=Config.Bind("Audio","NeedolinVoice",true,"Use optional local WAVs for the three Madeline Needolin actions. Missing files keep their native audio.");
            VoiceVolume=Config.Bind("Audio","VoiceVolume",.75f,new ConfigDescription("Needolin voice volume on the next performance.",new AcceptableValueRange<float>(0f,1f)));
            RefillVolume=Config.Bind("Audio","RefillVolume",.7f,new ConfigDescription("Crystal sound on a successful silk refill. Set to zero to mute.",new AcceptableValueRange<float>(0f,1f)));
            RefillSound.Load(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Info.Location)!,"DashRefill.wav"));
            Trace=Config.Bind("Diagnostics","LogTechniques",false,"Log movement events.");
            DashOnly=Config.Bind("Combat","DashOnly",true,"Madeline uses the attack button for climbing and the dash button for combat. Disable to restore slashes. Requires dash access.");
            SameTargetInterval=Config.Bind("Combat","SameTargetInterval",.35f,new ConfigDescription(
                "Seconds between damaging Madeline strikes on the same enemy. Early contacts bounce without damage, silk or a dash refund.",
                new AcceptableValueRange<float>(.10f,.80f)));
            DistanceScale=Config.Bind("Movement","DistanceScale",1f,new ConfigDescription("World distance per Celeste pixel relative to the 180-pixel camera height. Changes apply on the next movement handoff.",new AcceptableValueRange<float>(.75f,1.5f)));
            HeldJumpScale=Config.Bind("Movement","HeldJumpScale",1.25f,new ConfigDescription("Sustained rise speed for ordinary and wall jumps. 1 restores reference height. Includes wallbounces.",new AcceptableValueRange<float>(1,1.6f)));
            ClimbScale=Config.Bind("Movement","ClimbScale",1.6f,new ConfigDescription("Upward climb speed and grip response. 1 restores reference timing.",new AcceptableValueRange<float>(1,2.25f)));
            DashCount=Config.Bind("Movement","DashCount",1,new ConfigDescription("Practice capacity before double jump. Unlocking double jump grants two dashes automatically.",new AcceptableValueRange<int>(1,2)));
            ToggleKey=Config.Bind("General","ToggleKey",KeyCode.F8,"Toggle and save enabled setting.");
            Bindings=new CrestBindings(Config);
            PogoSpeed=Config.Bind("Movement","PogoSpeed",225f,new ConfigDescription("Downward strike rebound speed, cocoon reflection speed and horizontal spring speed (pixels/s). Springs use their own rise heights.",new AcceptableValueRange<float>(145f,320f)));
            RingJumpSpeed=Config.Bind("Movement","RingJumpSpeed",180f,new ConfigDescription("Upward speed when jumping off a harpoon ring (pixels/s). Hold jump for a higher exit.",new AcceptableValueRange<float>(120f,260f)));
            DashRefillCost=Config.Bind("Movement","DashRefillCost",3,new ConfigDescription("Silk spent per dash charge with Up + Bind.",new AcceptableValueRange<int>(1,9)));
            DeadZone=Config.Bind("Input","DeadZone",.3f,new ConfigDescription("Minimum directional input.",new AcceptableValueRange<float>(.1f,.8f)));
            FreezeTime=Config.Bind("Movement","DashFreeze",.05f,new ConfigDescription("Dash aim time in seconds. Set to 0.05 for classic timing.",new AcceptableValueRange<float>(0,.08f)));
            // Older default was two ticks. Keep custom choices, including zero.
            var upgraded=Config.Bind("Migration","AimTiming040",false,"Applied the 0.4.0 aim timing migration.");
            if(!upgraded.Value)
            {
                if(Mathf.Abs(FreezeTime.Value-.03333f)<.000001f) FreezeTime.Value=.05f;
                upgraded.Value=true;
            }
            try
            {
                Bridge.Validate(); harmony=new Harmony(Id);
                SummitCrest.Install(harmony);
                TheoDelivery.Install(harmony);
                SurfaceSwim.Install(harmony);
                try
                {
                    harmony.Patch(AccessTools.Method(typeof(OverrideNeedolinLoop),nameof(OverrideNeedolinLoop.StartSyncedAudio)),
                        prefix:new HarmonyMethod(typeof(NeedolinVoice),nameof(NeedolinVoice.SelectClip)));
                    harmony.Patch(AccessTools.Method(typeof(HutongGames.PlayMaker.Actions.SetAudioClip),"OnEnter"),
                        prefix:new HarmonyMethod(typeof(NeedolinVoice),nameof(NeedolinVoice.SelectDirectionalClip)),
                        finalizer:new HarmonyMethod(typeof(NeedolinVoice),nameof(NeedolinVoice.RestoreDirectionalClip)));
                    harmony.Patch(AccessTools.Method(typeof(HutongGames.PlayMaker.Actions.AudioPlaySynced),"OnEnter"),
                        prefix:new HarmonyMethod(typeof(NeedolinVoice),nameof(NeedolinVoice.SyncDirectionalAudio)));
                }
                catch(Exception ex) { Logger.LogWarning("Needolin voice unavailable. "+ex.Message); }
                Patch("LookForQueueInput",nameof(Hooks.Input),nameof(Hooks.AfterInput));
                harmony.Patch(AccessTools.Method(typeof(HutongGames.PlayMaker.Actions.ListenForCast),"CheckForInput"),
                    prefix:new HarmonyMethod(typeof(Hooks),nameof(Hooks.BindInput)));
                Patch("FixedUpdate",nameof(Hooks.BeforePhysics),nameof(Hooks.AfterPhysics));
                foreach(string name in new[]{"HeroDashPressed","Dash","Jump","JumpReleased","DoWallJump","FallCheck"})
                    Patch(name,nameof(Hooks.NativeMotion));
                Patch("DoubleJump",nameof(Hooks.DoubleJump));
                Patch("DoDoubleJump",nameof(Hooks.DoubleJump));
                Patch("CanDoubleJump",nameof(Hooks.CanDoubleJump),null,typeof(bool));
                Patch("HarpoonDashEnd",null,nameof(Hooks.HarpoonEnd));
                Patch("GetState",null,nameof(Hooks.WallState),typeof(string));
                Patch("SetStartWithFlipJump",null,nameof(Hooks.PrepareFlip));
                Patch("HeroJumpNoEffect",null,nameof(Hooks.ConfirmFlip));
                foreach(string name in new[]{"DoAttack","SetStartWithAttack"})
                    Patch(name,nameof(Hooks.NativeSlash));
                foreach(string name in new[]{"CanNailCharge","CanNailArt"})
                    Patch(name,nameof(Hooks.NativeCharge));
                Patch("ClearJumpInputState",nameof(Hooks.JumpReset));
                Patch("DoMovement",nameof(Hooks.NativeMotion),null,typeof(bool));
                foreach(string name in new[]{"RecoilLeft","RecoilRight","RecoilDown","RecoilLeftLong","RecoilRightLong"})
                    Patch(name,nameof(Hooks.NativeRecoil));
                // The pixel solver already handles slopes. Native ShoveOff
                // displaces the transform and looks like a scripted teleport.
                Patch("ShoveOff",nameof(Hooks.NativeMotion));
                Patch("BeginWallSlide",nameof(Hooks.NativeMotion),null,typeof(bool));
                Patch("CanDash",nameof(Hooks.CanDash));
                foreach(string name in new[]{"CanJump","CanInfiniteAirJump","TryQueueWallJumpInterrupt","CanWallSlide"})
                    Patch(name,nameof(Hooks.NativeCapability));
                foreach(string name in new[]{"CanWallJump","CanFloat"})
                    Patch(name,nameof(Hooks.NativeCapability),null,typeof(bool));
                harmony.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage"),new HarmonyMethod(typeof(Hooks),nameof(Hooks.Contact)));
                harmony.Patch(AccessTools.Method(typeof(HealthManager),"Die",new[]{typeof(float?),typeof(AttackTypes),
                    typeof(NailElements),typeof(GameObject),typeof(bool),typeof(float),typeof(bool),typeof(bool)}),
                    prefix:new HarmonyMethod(typeof(NativeStrike),nameof(NativeStrike.ObserveZero)));
                harmony.Patch(AccessTools.Method(typeof(HeroController),"Attack",new[]{typeof(GlobalEnums.AttackDirection)}),
                    prefix:new HarmonyMethod(typeof(Hooks),nameof(Hooks.AimWallAttack)),
                    finalizer:new HarmonyMethod(typeof(Hooks),nameof(Hooks.RestoreMoveInput)));
                harmony.Patch(AccessTools.Method(typeof(HeroController),"ThrowTool",new[]{typeof(bool)}),
                    prefix:new HarmonyMethod(typeof(Hooks),nameof(Hooks.BeginWallTool)),
                    finalizer:new HarmonyMethod(typeof(Hooks),nameof(Hooks.EndWallTool)));
                harmony.Patch(AccessTools.Method(typeof(HeroController),"WallKickoff",Type.EmptyTypes),
                    prefix:new HarmonyMethod(typeof(Hooks),nameof(Hooks.BeginWallTool)),
                    finalizer:new HarmonyMethod(typeof(Hooks),nameof(Hooks.EndWallTool)));
                harmony.Patch(AccessTools.Method(typeof(HeroAnimationController),"UpdateAnimation",Type.EmptyTypes),
                    prefix:new HarmonyMethod(typeof(Hooks),nameof(Hooks.BeginWallThrowPose)),
                    finalizer:new HarmonyMethod(typeof(Hooks),nameof(Hooks.EndWallThrowPose)));
                Patch("ShouldHardLand",null,nameof(Hooks.HardLand),typeof(GameObject));
                Patch("ResetAirMoves",null,nameof(Hooks.RefreshAir));
                Patch("ShroomBounce",null,nameof(Hooks.SpecialBounce));
                Patch("Bounce",null,nameof(Hooks.Bounce),typeof(bool));
                Patch("BounceHigh",nameof(Hooks.BeforeHighBounce),nameof(Hooks.HighBounce));
                Patch("HeroDash",null,nameof(Hooks.NativeDash),typeof(bool));
                Patch("BackOnGround",null,nameof(Hooks.Landed),typeof(bool));
                Patch("ResetState",nameof(Hooks.Reset));
                Patch("RelinquishControlNotVelocity",nameof(Hooks.KeepMomentum));
                foreach(string name in new[]{"RelinquishControl","OnDisable"}) Patch(name,nameof(Hooks.Interrupt));
                Enabled.SettingChanged+=(_,__)=>{ if(!Enabled.Value) Runtime.Current?.Stop(); };
                Logger.LogInfo("Celeste Silk 0.7.9.11 ready; Madeline crest hooks installed.");
#if DEVELOPER_TESTS
                var args=Environment.GetCommandLineArgs();
                int index=Array.IndexOf(args,"-celestesilk-fixture");
                if(index>=0&&index+1<args.Length)
                {
                    harmony.Patch(AccessTools.PropertyGetter(typeof(CheatManager),"AllowSaving"),
                        prefix:new HarmonyMethod(typeof(IntegrationHarness),nameof(IntegrationHarness.BlockSave)));
                    harmony.Patch(AccessTools.Method(typeof(StartManager),"CheckIsLanguageSet"),
                        postfix:new HarmonyMethod(typeof(IntegrationHarness),nameof(IntegrationHarness.UseSystemLanguage)));
                    StartCoroutine(IntegrationHarness.Fixture(this,args[index+1]));
                }
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-celestesilk-save-audit")>=0) StartCoroutine(IntegrationHarness.RunSaves(this));
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-celestesilk-selftest")>=0) StartCoroutine(IntegrationHarness.Run(this));
#endif
            }
            catch(Exception ex)
            { harmony?.UnpatchSelf(); Enabled.Value=false; Logger.LogError("Unsupported game API; hooks removed. "+ex); }
        }
        void Patch(string name,string? prefix,string? postfix=null,params Type[] args)
        {
            MethodInfo method=AccessTools.Method(typeof(HeroController),name,args)??throw new MissingMethodException(typeof(HeroController).Name,name);
            harmony!.Patch(method,prefix==null?null:new HarmonyMethod(typeof(Hooks),prefix),postfix==null?null:new HarmonyMethod(typeof(Hooks),postfix));
        }
        void Update()
        {
            if(Runtime.Current!=null&&Runtime.Current.Hero==null)
            { Runtime.Current.Dispose(); Runtime.Current=null; }
            if(!Bindings.Capturing&&ToggleKey.Value!=KeyCode.None&&Input.GetKeyDown(ToggleKey.Value)) Enabled.Value=!Enabled.Value;
            try
            {
                var r=Runtime.Current;
                r?.Update();
                Heart.Update(r);
                if(r!=null&&!Bindings.Capturing&&!Heart.HoldInput&&
                    TheoPracticeKey.Value!=KeyCode.None&&TheoPracticeKey.Value!=ToggleKey.Value&&
                    Input.GetKeyDown(TheoPracticeKey.Value))
                    r.Delivery.TogglePractice(r);
            }
            catch(Exception ex) { Fail(ex); }
        }
        void LateUpdate()
        {
            try { Runtime.Current?.LateUpdate(); }
            catch(Exception ex) { Fail(ex); }
            if(!Hud.Value||!Runtime.Enabled||Runtime.Current?.ShowResources!=true)
            { hudArt?.Hide(); return; }
            (hudArt??=new SummitHud()).Draw(Runtime.Current);
        }
        internal void Fail(Exception ex)
        {
            Heart?.Dispose();
            Enabled.Value=false;
            try { Runtime.Current?.Stop(); } finally { Logger.LogError(ex); }
        }
        SummitHud? hudArt;
        void OnGUI() => Heart?.Overlay();
        void OnDestroy() { Heart?.Dispose(); hudArt?.Dispose(); Runtime.Current?.Dispose(); RefillSound.Dispose(); NeedolinVoice.Dispose(); SummitCrest.Remove(); harmony?.UnpatchSelf(); Instance=null; }
    }
}
