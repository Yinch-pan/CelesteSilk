// Developer-only integration tests. Never packaged in the release DLL.
using System.Collections;
using System.IO;
using CelesteSilk.Movement;
using UnityEngine;
using PM=HutongGames.PlayMaker;
using Q=QuestPlaymakerActions;
namespace CelesteSilk
{
    internal static partial class IntegrationHarness
    {
        static int passed,failed;
        static Plugin plugin=null!;
        static void Check(bool ok,string message) { if(ok) passed++; else failed++; plugin.Report("SELFTEST "+(ok?"PASS ":"FAIL ")+message); }
        static GameObject Box(string name,Vector2 center,Vector2 size)
        {
            var o=new GameObject("CelesteSilk test "+name); o.layer=8; o.transform.position=center;
            o.AddComponent<BoxCollider2D>().size=size; return o;
        }
        static IEnumerator Steps(Runtime r,int count,PlayerInput input)
        {
            r.TestInput=input;
            r.TestLimit=r.TestTicks+count;
            float until=Time.realtimeSinceStartup+4;
            while(r.TestTicks<r.TestLimit&&Time.realtimeSinceStartup<until) yield return null;
            if(r.TestTicks<r.TestLimit) throw new System.TimeoutException("Motor stopped at "+r.TestTicks+" "+r.LastAction);
            r.TestLimit=int.MaxValue;
        }
        static void CheckUpDash(GameObject effect)
        {
            var t=effect.transform;
            var position=t.localPosition;
            var rotation=t.localRotation;
            var camera=new GameObject("Dash exhaust test").AddComponent<Camera>();
            camera.enabled=false;
            var target=RenderTexture.GetTemporary(16,16,16);
            bool upright=false;
            void Observe(Camera c)
            {
                if(c==camera) upright=Quaternion.Angle(t.localRotation,Quaternion.Euler(0,0,-90))<.1f;
            }
            Camera.onPreRender+=Observe;
            try
            {
                camera.targetTexture=target;
                camera.Render();
                Check(upright&&t.localPosition==position&&t.localRotation==rotation,
                    effect.name+" points down only while rendering an upward dash");
            }
            finally
            {
                Camera.onPreRender-=Observe;
                camera.targetTexture=null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(camera.gameObject);
            }
        }
        // Exercise real scene geometry without moving the player's body.
        static void CheckSceneWalls(Runtime r)
        {
            int tested=0,stable=0;
            float unit=r.Scale;
            var actor=new PixelPlayer(r.Motor.BodyUnit){ClimbScale=plugin.ClimbScale.Value};
            foreach(var edge in Resources.FindObjectsOfTypeAll<EdgeCollider2D>())
            {
                if(!edge.isActiveAndEnabled||edge.isTrigger||!edge.gameObject.scene.IsValid()||
                   ((1<<edge.gameObject.layer)&8448)==0) continue;
                var points=edge.points;
                for(int i=1;i<points.Length&&tested<16;i++)
                {
                    Vector2 a=edge.transform.TransformPoint(points[i-1]+edge.offset);
                    Vector2 b=edge.transform.TransformPoint(points[i]+edge.offset);
                    if(Mathf.Abs(a.x-b.x)>.001f||Mathf.Abs(a.y-b.y)<unit*(actor.Height+26)) continue;
                    foreach(int side in new[]{-1,1})
                    {
                        float x=a.x/unit-side*(actor.HalfWidth+.6f);
                        float y=Mathf.Min(a.y,b.y)/unit+2;
                        if(r.World.Solid(x-actor.HalfWidth,y,2*actor.HalfWidth,actor.Height+23)) continue;
                        actor.Reset(x,y,0,0,side);
                        var grip=new PlayerInput{X=side,Y=1,GrabHeld=true};
                        actor.Tick(grip,r.World);
                        if(actor.State!=PlayerMotion.Climb) continue;
                        tested++;
                        int hops=0;
                        for(int t=1;t<20;t++)
                        {
                            actor.Tick(grip,r.World);
                            if(actor.Action=="climb-hop") hops++;
                        }
                        if(hops==0&&actor.State==PlayerMotion.Climb&&actor.Y>y+10) stable++;
                    }
                }
                if(tested>=16) break;
            }
            plugin.Report("SELFTEST native vertical edges tested="+tested+" stable="+stable);
            if(tested>0) Check(tested==stable,"grip remains stable on sampled native vertical edges");
        }
        static IEnumerator Place(Runtime r,Vector2 position)
        {
            r.Stop();
            r.Hero.transform.position=new Vector3(position.x,position.y,r.Hero.transform.position.z);
            r.Body.position=position; r.Body.linearVelocity=Vector2.zero; r.RefillOnAcquire=true;
            r.TestInput=default(PlayerInput); Physics2D.SyncTransforms();
            yield return Steps(r,3,default);
            if(!r.Owned) plugin.Report("SELFTEST PLACE ownership unavailable eligible="+r.Eligible+" body="+r.Body.position+" target="+position+" state="+r.Hero.hero_state+" input="+r.Hero.acceptingInput+" blocked="+r.Hero.IsInputBlocked()+" overlaps="+r.World.Explain(r.Motor.X-4,r.Motor.Y,8,r.Motor.Height));
        }
        // Sample the actual InControl action without leaving a held key behind.
        static PlayerInput AttackSample(Runtime r,bool down,bool wasDown)
            => ActionSample(r,Bridge.Input(r.Hero).inputActions.Attack,down,wasDown);
        static PlayerInput ActionSample(Runtime r,InControl.PlayerAction action,bool down,bool wasDown,
            params InControl.PlayerAction[] directions)
        {
            var current=HarmonyLib.AccessTools.Field(typeof(InControl.OneAxisInputControl),"thisState");
            var last=HarmonyLib.AccessTools.Field(typeof(InControl.OneAxisInputControl),"lastState");
            var frame=HarmonyLib.AccessTools.Field(typeof(Runtime),"sampleFrame");
            var controls=(CrestInput)HarmonyLib.AccessTools.Field(typeof(Runtime),"controls").GetValue(r);
            object savedCurrent=current.GetValue(action),savedLast=last.GetValue(action),savedFrame=frame.GetValue(r);
            var savedDirections=System.Array.ConvertAll(directions,d=>current.GetValue(d));
            try
            {
                foreach(var d in directions) current.SetValue(d,new InControl.InputControlState{State=true,Value=1});
                current.SetValue(action,new InControl.InputControlState{State=down,Value=down?1:0});
                last.SetValue(action,new InControl.InputControlState{State=wasDown,Value=wasDown?1:0});
                frame.SetValue(r,-1);
                if(action==Bridge.Input(r.Hero).inputActions.Cast)
                {
                    var bind=PlayMakerFSM.FindFsmOnGameObject(r.Hero.gameObject,"Bind");
                    var listener=System.Array.Find(bind.Fsm.ActiveState.Actions,a=>a is HutongGames.PlayMaker.Actions.ListenForCast);
                    listener.OnUpdate();
                }
                HarmonyLib.AccessTools.Method(typeof(HeroController),"LookForQueueInput").Invoke(r.Hero,null);
                var first=controls.Take();
                r.SampleInput();
                var second=controls.Take();
                if(second.JumpPressed||second.DashPressed||second.GrabPressed||second.RefillPressed) throw new System.Exception("Repeated input edge");
                return first;
            }
            finally
            {
                current.SetValue(action,savedCurrent); last.SetValue(action,savedLast);
                for(int i=0;i<directions.Length;i++) current.SetValue(directions[i],savedDirections[i]);
                frame.SetValue(r,savedFrame); controls.Clear();
            }
        }
        internal static void UseSystemLanguage(ref bool __result) => __result=true;
        internal static bool BlockSave(ref bool __result) { __result=false; return false; }
        static IEnumerator TestCrestVisuals(Plugin p,Runtime r)
        {
            int count=p.DashCount.Value;
            bool hud=p.Hud.Value,colors=p.CloakColors.Value;
            var hero=r.Hero.AnimCtrl.animator.Sprite.GetComponent<MeshRenderer>();
            try
            {
                p.Hud.Value=p.CloakColors.Value=true;
                p.DashCount.Value=2;
                yield return Steps(r,3,default);
                var trim=GameObject.Find("Summit orb trim");
                Check(trim!=null&&trim.transform.parent.GetComponent<BindOrbHudFrame>()!=null,
                    "dash and stamina art follows the native silk orb");
                if(trim==null) yield break;
                var emblem=trim.transform.Find("Summit crest").GetComponent<SpriteRenderer>();
                Check(emblem.sprite!=null&&emblem.sprite==SummitCrest.Orb&&
                    emblem.sprite!=ToolItemManager.GetCrestByName(SummitCrest.Id).CrestSprite,
                    "dedicated Summit frame surrounds the native orb independently of the crystals");
                var first=trim.transform.Find("Dash").GetComponent<SpriteRenderer>();
                var second=trim.transform.Find("Second dash").GetComponent<SpriteRenderer>();
                var charged=first.sprite;
                Check(first.enabled&&second.enabled&&second.sprite==charged&&
                    hero.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT")&&hero.sharedMaterial.GetFloat("_HueShift")<0,
                    "double dash shows two crystals and a pink cloak");
                bool binding=r.Hero.cState.isBinding;
                try
                {
                    r.Hero.cState.isBinding=true;
                    r.Update(); r.LateUpdate();
                    Check(!r.Owned&&r.ShowResources&&hero.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT")&&
                        hero.sharedMaterial.GetFloat("_HueShift")<0,"native binding preserves two-charge pink");
                    r.Motor.UseNativeAirDash();
                    r.LateUpdate();
                    Check(!hero.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT"),"native one-charge update restores red");
                    var atlas=hero.sharedMaterial;
                    r.Motor.UseNativeAirDash();
                    r.LateUpdate();
                    Check(hero.sharedMaterial.GetFloat("_HueShift")>0,"spent native charge turns cloak blue");
                    hero.sharedMaterial=atlas;
                    r.LateUpdate();
                    Check(hero.sharedMaterial!=atlas&&!atlas.IsKeywordEnabled("CAN_HUESHIFT")&&
                        hero.sharedMaterial.GetFloat("_HueShift")>0,"atlas change reapplies blue without dyeing shared assets");
                    p.Enabled.Value=false;
                    Check(hero.sharedMaterial==atlas,"disable while native action owns control restores original material");
                }
                finally { r.Hero.cState.isBinding=binding; p.Enabled.Value=true; }
                p.DashCount.Value=1;
                yield return Steps(r,2,default);
                Check(!second.enabled&&first.sprite==charged&&!hero.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT"),
                    "one dash restores native red and a single crystal");
                yield return Steps(r,1,new PlayerInput{X=1,CrouchDashPressed=true});
                var pose=r.Pose.CurrentRenderer;
                Check(r.Pose.Current==CrouchVisual.Phase.Sliding&&pose!=hero&&pose.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT")&&
                    pose.sharedMaterial.GetFloat("_HueShift")>0&&first.sprite!=charged,
                    "spent dash switches the crouch pose to blue and empties the crystal");
                p.Hud.Value=false;
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(!trim.activeSelf&&pose==r.Pose.CurrentRenderer&&pose.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT"),
                    "hiding the orb trim preserves cloak colors");
                p.CloakColors.Value=false;
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(!pose.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT")&&!hero.sharedMaterial.IsKeywordEnabled("CAN_HUESHIFT"),
                    "turning off cloak colors restores both renderers");
            }
            finally
            {
                p.Hud.Value=hud; p.CloakColors.Value=colors; p.DashCount.Value=count;
            }
        }
        static void TestBindings(Plugin p)
        {
            string path=Path.Combine(Path.GetTempPath(),System.Guid.NewGuid()+".cfg");
            try
            {
                File.WriteAllText(path,"[Input]\nGrabKey = Z\nGrabAlt = V\nDashAlt = V\nCrouchDashKey = Semicolon\n");
                var keys=new CrestBindings(new BepInEx.Configuration.ConfigFile(path,false));
                bool V(KeyCode k) => k==KeyCode.V;
                var sample=keys.Sample(V,V);
                Check(sample.Active(MoveKey.Grab)&&sample.Down(MoveKey.Dash)&&!sample.LinkedDash&&
                      keys[MoveKey.CrouchDash].Value=="Semicolon","migrate primary and alternate keys");
                keys[MoveKey.Down].Value="V, E, R, T, V";
                sample=keys.Sample(V,V);
                Check(sample.LinkedDash&&sample.Axis(MoveKey.Down,0)==1&&sample.Down(MoveKey.Dash)&&
                    sample.Down(MoveKey.Grab),"one key drives three actions including down + dash");
                sample=keys.Sample(k=>k==KeyCode.T,k=>false);
                Check(sample.Active(MoveKey.Down)&&sample.Pressed==0,"fourth binding holds direction without repeated presses");
                keys[MoveKey.Refill].Value="T";
                sample=keys.Sample(k=>k==KeyCode.T,k=>k==KeyCode.T);
                Check(sample.Down(MoveKey.Refill)&&sample.Active(MoveKey.Down)&&!sample.LinkedDash,"silk refill shares keys without a dash");
                keys[MoveKey.Grab].Value="Z";
                keys=new CrestBindings(new BepInEx.Configuration.ConfigFile(path,false));
                sample=keys.Sample(V,V);
                Check(!sample.Active(MoveKey.Grab)&&sample.LinkedDash,"removed alternate stays removed across reload");
                var type=System.Type.GetType("ConfigurationManager.ConfigSettingEntry, ConfigurationManager");
                if(type!=null)
                {
                    var setting=System.Activator.CreateInstance(type,p.Bindings[MoveKey.Down],p);
                    Check(type.GetProperty("CustomHotkeyDrawer")!.GetValue(setting) is System.Delegate&&
                        type.GetProperty("DispName")!.GetValue(setting) as string=="向下 / Down","F1 discovers the binding editor");
                }
            }
            finally { File.Delete(path); }
        }
        static void TestVoice(Plugin p,HeroController h)
        {
            var go=new GameObject("Summit voice test");
            var source=go.AddComponent<AudioSource>();
            source.mute=true;
            var silent=AudioClip.Create("hornet_needolin_general_02",2205,1,22050,false);
            bool active=p.VoiceEnabled.Value,memory=h.cState.needolinPlayingMemory;
            float volume=p.VoiceVolume.Value;
            string path=Path.Combine(Path.GetTempPath(),"Summit-"+System.Guid.NewGuid().ToString("N")+".wav");
            NeedolinVoice.TestFile=path;
            try
            {
                p.VoiceEnabled.Value=true;
                p.VoiceVolume.Value=1;
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip==silent,"missing file keeps the original clip");
                File.WriteAllBytes(path,new byte[12]);
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip==silent,"truncated file preserves original sound");
                using(var sample=typeof(IntegrationHarness).Assembly.GetManifestResourceStream("CelesteSilk.TestVoice.wav"))
                using(var output=File.Create(path)) sample!.CopyTo(output);
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                var clip=source.clip;
                Check(clip!=null&&clip!=silent&&clip.name=="Madeline Needolin"&&clip.length>7&&source.loop,
                    "native loop loads the new local voice without restarting");
                var data=new float[8192];
                float Peak()
                {
                    if(clip==null||!clip.GetData(data,0)) return 0;
                    float peak=0;
                    foreach(float x in data) peak=Mathf.Max(peak,Mathf.Abs(x));
                    return peak;
                }
                float full=Peak();
                p.VoiceVolume.Value=.5f;
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(full>.05f&&full<1&&Mathf.Abs(Peak()-.5f*full)<.001f&&source.clip==clip&&source.mute,
                    "voice level scales PCM without changing the source or duplicating the clip");
                h.cState.needolinPlayingMemory=true;
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip==silent,"memory performance keeps its original clip");
                h.cState.needolinPlayingMemory=false;
                p.VoiceEnabled.Value=false;
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip==silent,"voice setting restores original clip");
                p.VoiceEnabled.Value=true;
                using(var output=new BinaryWriter(File.Create(path)))
                {
                    output.Write(0x46464952); output.Write(48+4000); output.Write(0x45564157);
                    output.Write(0x4b4e554a); output.Write(3); output.Write(0);
                    output.Write(0x20746d66); output.Write(16); output.Write((short)1); output.Write((short)2);
                    output.Write(48000); output.Write(192000); output.Write((short)4); output.Write((short)16);
                    output.Write(0x61746164); output.Write(4000); output.Write(new byte[4000]);
                }
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip!=null&&source.clip.channels==2&&source.clip.frequency==48000&&source.clip.samples==1000,
                    "replacing a mono WAV with stereo and a padded extra chunk updates the clip");
                File.Delete(path);
                OverrideNeedolinLoop.StartSyncedAudio(source,silent);
                Check(source.clip==silent,"removing the local file restores the original clip");
            }
            finally
            {
                NeedolinVoice.TestFile=null;
                NeedolinVoice.Dispose();
                File.Delete(path);
                h.cState.needolinPlayingMemory=memory;
                p.VoiceEnabled.Value=active;
                p.VoiceVolume.Value=volume;
                source.Stop();
                Object.Destroy(go);
                Object.Destroy(silent);
            }
        }
        internal static IEnumerator Fixture(Plugin p,string file)
        {
            while(GameManager.UnsafeInstance==null||GameManager.UnsafeInstance.GameState!=GlobalEnums.GameState.MAIN_MENU)
                yield return null;
            yield return new WaitForSecondsRealtime(3);
            var gm=GameManager.instance;
            var save=SaveDataUtility.DeserializeSaveData<SaveGameData>(gm.GetJsonForSaveBytes(System.IO.File.ReadAllBytes(file)));
            string vanillaCrest=save.playerData.CurrentCrestID;
            save.playerData.respawnType=0;
            gm.LoadGameFromUI(4,save);
            if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-water")>=0)
                yield return WaterRoom(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-courier")>=0)
                yield return SuppliesRoom(p,true);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-supplies")>=0)
                yield return SuppliesRoom(p);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-theo")>=0)
                yield return TheoRoom(p);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-heart")>=0)
                yield return HeartRoom(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-early")>=0)
                yield return Early(p,gm,vanillaCrest);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-flow")>=0)
                yield return Flow(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-bossprobe")>=0)
                yield return BossProbe(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-guard")>=0)
                yield return GuardRoom(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-spikes")>=0)
                yield return SpikeRoom(p,gm);
            else if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-audio")>=0) yield return NeedolinSmoke(p);
            else yield return Run(p);
            yield return GameManager.instance.ReturnToMainMenu(false);
            Application.Quit();
        }
        static InControl.PlayerAction? smokeNeedolin, smokeUp, smokeDown;
        static bool OnBack(Runtime r)
        {
            if(!r.Delivery.Visible||!r.Motor.Theo.Held) return false;
            var center=r.Delivery.ShownBounds.center;
            var body=r.Pose.CurrentRenderer;
            float side=(center.x-r.Motor.X*r.Scale)*(r.Hero.cState.facingRight?-1:1)/r.BodyUnit;
            float height=(center.y-r.Motor.Y*r.Scale)/r.BodyUnit;
            return body.enabled&&!body.forceRenderingOff&&center.z>body.transform.position.z&&
                side>2&&side<5&&height>5&&height<10;
        }
        static bool Loose(Runtime r)
        {
            var t=r.Motor.Theo;
            if(t.Held||!r.Delivery.Visible) return false;
            var box=r.Delivery.ShownBounds;
            return Mathf.Abs(box.center.x-t.X*r.Scale)<.01f&&Mathf.Abs(box.min.y-t.Y*r.Scale)<.01f;
        }
        static System.Func<bool> TrackCargo(Runtime r)
        {
            var renderer=r.Delivery.ShownRenderer;
            if(renderer==null) return ()=>false;
            var icon=renderer.sprite;
            var material=renderer.sharedMaterial;
            float size=Mathf.Abs(renderer.transform.lossyScale.x);
            return ()=>
            {
                var hero=r.Pose.CurrentRenderer;
                if(renderer==null||r.Delivery.ShownRenderer!=renderer) return false;
                var scale=renderer.transform.lossyScale;
                float depth=renderer.transform.position.z-hero.transform.position.z;
                return renderer.sprite==icon&&renderer.sharedMaterial==material&&
                    renderer.sortingLayerID==hero.sortingLayerID&&renderer.sortingOrder==hero.sortingOrder&&
                    depth>0&&depth<.03f&&Mathf.Abs(Mathf.Abs(scale.x)-size)<.001f&&
                    Mathf.Abs(Mathf.Abs(scale.y)-size)<.001f;
            };
        }
        static bool SkipCourierPersistence()=>false;
        static IEnumerator WaterRoom(Plugin p,GameManager gm)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSecondsRealtime(1);
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            while(Runtime.Current?.Owned!=true) yield return null;
            var r=Runtime.Current!;
            var t=r.Motor.Theo;
            var hero=r.Hero;
            var ctrl=hero.WaterCtrl;
            var quest=QuestManager.GetQuest("Courier Delivery Songclave");
            var bag=(DeliveryQuestItem)quest.Targets[0].Counter;
            quest.BeginQuest(null,false);
            bag.Collect(quest.Targets[0].Count,false);
            var start=new Vector2(-40,-32);
            var origin=gm.sceneName;
            var gate="right1";
            p.Report("WATER room="+origin+" gate="+gate);
            var pool=Box("pool",start-Vector2.up*.4f,new Vector2(50,2));
            var col=pool.GetComponent<BoxCollider2D>();
            pool.layer=0;
            col.isTrigger=true;
            col.offset=Vector2.down;
            Physics2D.IgnoreCollision(col,hero.GetComponent<Collider2D>());
            // Supply the trigger without requiring a room-specific splash prefab.
            var guard=new HarmonyLib.Harmony("celestesilk.fixture.water");
            var awake=HarmonyLib.AccessTools.Method(typeof(SurfaceWaterRegion),"Awake");
            guard.Patch(awake,prefix:new HarmonyLib.HarmonyMethod(typeof(IntegrationHarness),nameof(SkipCourierPersistence)));
            var region=pool.AddComponent<SurfaceWaterRegion>();
            guard.Unpatch(awake,HarmonyLib.HarmonyPatchType.Prefix,guard.Id);
            yield return Place(r,start);
            ctrl.EnterWaterRegion(region);
            yield return Steps(r,25,default);
            Check(hero.cState.swimming&&r.Motor.Swimming&&r.Owned&&t.Held,"water controller shares surface with motor");
            yield return Steps(r,2,new PlayerInput{GrabHeld=true});
            yield return Steps(r,1,new PlayerInput{X=1});
            float throwY=t.Y;
            yield return Steps(r,105,default);
            p.Report($"WATER y={t.Y*r.Scale} line={pool.transform.position.y} feet={r.Motor.Y*r.Scale} held={t.Held} v={t.SpeedX},{t.SpeedY}");
            Check(!t.Held&&t.Y<throwY&&t.SpeedY==0&&Mathf.Abs(t.Y*r.Scale-pool.transform.position.y+2*r.BodyUnit)<.1f,
                "parcel thrown while swimming lands on the water");
            int dash=r.Motor.Dashes;
            yield return Steps(r,1,new PlayerInput{DashPressed=true,Y=1});
            yield return Steps(r,1,new PlayerInput{Y=1});
            p.Report($"WATER dash={r.Motor.SpeedY} state={ctrl.CurrentState} charges={r.Motor.Dashes}");
            Check(!hero.cState.swimming&&r.Motor.Dashing&&r.Motor.SpeedY==180&&r.Motor.Dashes==dash-1,
                "swim dash launches upwards with a spent charge");
            yield return Steps(r,15,default);
            Check(r.Body.position.y>start.y+2,"up dash clears surface pin");
            ctrl.ExitWaterRegion();
            yield return Place(r,start);
            ctrl.EnterWaterRegion(region);
            yield return Steps(r,20,default);
            yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
            Check(!hero.cState.swimming&&r.Motor.SpeedY==105&&r.Motor.Jumped,"swim jump uses the normal jump impulse");
            yield return Steps(r,8,new PlayerInput{JumpHeld=true});
            Check(r.Body.position.y>start.y+1&&r.Motor.SpeedY==105,"held jump clears water");
            ctrl.ExitWaterRegion();
            yield return Place(r,start);
            ctrl.EnterWaterRegion(region);
            yield return Steps(r,20,default);
            for(int i=0;i<135&&!t.Held;i++)
                yield return Steps(r,1,new PlayerInput{X=System.Math.Sign(t.X-r.Motor.X),GrabHeld=true});
            Check(t.Held&&hero.cState.swimming&&quest.CanComplete,"swim to a floating parcel and recover it");
            yield return Steps(r,24,new PlayerInput{GrabHeld=true});
            yield return Steps(r,1,new PlayerInput{Y=-1});
            yield return Steps(r,60,default);
            Check(!t.Held&&t.SpeedY==0&&bag.CollectedAmount==quest.Targets[0].Count,"gentle release floats without damage");
            ctrl.ExitWaterRegion();
            Object.Destroy(pool);
            var floor=Box("floor",start+r.FeetOffset-Vector2.up*.5f,new Vector2(100,1));
            yield return Place(r,start);
            yield return Steps(r,30,default);
            float x=t.X;
            Check(t.Active&&!t.Held,"loose item survives same-room reset");
            yield return Place(r,start+Vector2.left*32);
            Check(t.Active&&!t.Held&&t.X==x,"long distance no longer recalls a loose order");
            gm.ChangeToScene(SummitHeart.Room,"left1",0);
            while(gm.sceneName!=SummitHeart.Room||!Ready()||Runtime.Current?.Owned!=true) yield return null;
            r=Runtime.Current!;
            yield return Steps(r,5,default);
            Check(!r.Motor.Theo.Active&&!r.Delivery.Visible&&!quest.CanComplete&&bag.CollectedAmount>0,
                "empty-handed transition leaves cargo and hand-in behind");
            yield return new WaitForSecondsRealtime(2);
            gm.ChangeToScene(origin,gate,0);
            float until=Time.realtimeSinceStartup+16;
            while((gm.sceneName!=origin||!Ready()||Runtime.Current?.Owned!=true)&&Time.realtimeSinceStartup<until) yield return null;
            p.Report($"WATER return={gm.sceneName} ready={Ready()} route={Runtime.Current?.Route}");
            r=Runtime.Current!;
            t=r.Motor.Theo;
            yield return Steps(r,4,default);
            Check(t.Active&&!t.Held&&Mathf.Abs(t.X-x)<1,"return restores the loose item in the original room");
            Box("return floor",start+r.FeetOffset-Vector2.up*.5f,new Vector2(100,1));
            yield return Place(r,new Vector2(t.X*r.Scale,start.y));
            yield return Steps(r,4,new PlayerInput{GrabHeld=true});
            Check(t.Held&&quest.CanComplete,"retrieval after returning unlocks hand-in");
            p.Report("WATER COMPLETE passed="+passed+" failed="+failed);
        }
        static IEnumerator SuppliesRoom(Plugin p,bool dialogue=false)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSecondsRealtime(1);
            var quest=QuestManager.GetQuest("Courier Delivery Songclave");
            var bag=(DeliveryQuestItem)quest.Targets[0].Counter;
            bool loaded=bag.CollectedAmount>0;
            if(!loaded)
            {
                ToolItemManager.SetEquippedCrest(SummitCrest.Id);
                ToolItemManager.SendEquippedChangedEvent(true);
            }
            while(Runtime.Current==null||!Runtime.Current.Owned) yield return null;
            var r=Runtime.Current!;
            var t=r.Motor.Theo;
            if(!loaded)
            {
                if(CheatManager.AllowSaving) throw new System.Exception("Fixture saving must be off");
                var guard=new HarmonyLib.Harmony("celestesilk.fixture.courier");
                foreach(var method in typeof(GameManager).GetMethods(System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic))
                    if(method.Name=="AwardAchievement"||method.Name=="QueueAchievement"||method.Name=="QueueSaveGame")
                        guard.Patch(method,prefix:new HarmonyLib.HarmonyMethod(typeof(IntegrationHarness),nameof(SkipCourierPersistence)));
                Check(!t.Active,"no delivery before accepting ordinary supplies");
                quest.BeginQuest(null,false);
                bag.Collect(quest.Targets[0].Count,false);
            }
            yield return Steps(r,5,default);
            int count=bag.CollectedAmount;
            Check(t.Held&&r.Delivery.Visible&&count>0&&quest.IsAccepted,
                (loaded?"loaded":"new")+" Songclave supplies show carried parcel, durability="+count);
            Check(r.Delivery.ShownSprite==bag.GetIcon(CollectableItem.ReadSource.Inventory),"ordinary delivery uses native bag sprite");
            bool timed=false;
            foreach(var timer in r.Hero.GetDeliveryTimers()) timed|=timer.Item.Item==bag;
            Check(!timed,"ordinary supplies remain untimed");
            var start=new Vector2(-40,-32);
            var floor=Box("supplies",start+r.FeetOffset-Vector2.up*.5f,new Vector2(44,1));
            yield return Place(r,start);
            yield return Steps(r,14,default);
            Check(OnBack(r),"ordinary parcel rests on the back");
            if(dialogue)
            {
                if(loaded||CheatManager.AllowSaving) throw new System.Exception("Use a fresh, no-save courier fixture");
                yield return CourierDialogue(r,quest,bag,count);
                p.Report("COURIER COMPLETE passed="+passed+" failed="+failed);
                yield break;
            }
            var sameParcel=TrackCargo(r);
            r.Delivery.TogglePractice(r);
            yield return Steps(r,2,new PlayerInput{GrabHeld=true});
            yield return Steps(r,1,new PlayerInput{X=1});
            Check(!t.Held&&t.SpeedX==200&&t.SpeedY==80,"F9 leaves real cargo throwable");
            Check(sameParcel(),"ordinary parcel retains size and depth on release");
            yield return Steps(r,105,default);
            Check(Loose(r)&&sameParcel(),"grounded parcel keeps the same sprite and layer");
            if(!loaded)
            {
                r.Stop(MotionRoute.Impact);
                r.Delivery.Draw(r);
                Check(r.Delivery.Visible,"loose parcel remains visible during native recoil");
                yield return Steps(r,4,default);
                bool finished=false;
                Check(!quest.CanComplete&&!quest.GetIsReadyToTurnIn(false)&&
                    !quest.TryEndQuest(()=>finished=true,true,true,false)&&finished&&bag.CollectedAmount==count,
                    "a grounded full parcel blocks even forced hand-in and releases the dialogue");
                int hp=PlayerData.instance.health;
                r.Hero.TakeQuickDamage(1,false);
                yield return Steps(r,100,default);
                Check(PlayerData.instance.health==hp-1&&bag.CollectedAmount==count&&!t.Held,
                    "carrier damage does not touch a loose parcel");
            }
            for(int i=0;i<100&&!t.Held;i++)
                yield return Steps(r,1,new PlayerInput{GrabHeld=true,X=1});
            Check(t.Held&&bag.CollectedAmount==count,"catch keeps ordinary cargo durability");
            Check(OnBack(r),"ordinary parcel returns to the back after a catch");
            Check(sameParcel(),"catch reuses the same parcel renderer");
            if(loaded) bag.Take(count,false);
            else
            {
                var grab=new PlayerInput{GrabHeld=true};
                yield return Steps(r,20,grab);
                Check(quest.GetIsReadyToTurnIn(false),"carried full parcel is ready for turn-in");
                r.Hero.TakeQuickDamage(1,false);
                yield return Steps(r,95,default);
                Check(Loose(r)&&bag.CollectedAmount==count-1&&!quest.CanComplete,"a hit costs one point and drops the parcel");
                var trap=Box("cargo hazard",new Vector2(t.X,t.Y)*r.Scale+Vector2.up*4*r.BodyUnit,Vector2.one*.25f);
                trap.layer=0;
                trap.GetComponent<BoxCollider2D>().isTrigger=true;
                var damage=trap.AddComponent<DamageHero>();
                damage.hazardType=GlobalEnums.HazardType.SPIKES;
                damage.damageDealt=1;
                Physics2D.SyncTransforms();
                yield return Steps(r,55,default);
                Check(bag.CollectedAmount==count-2,"continuous contact with spikes costs one point");
                Object.Destroy(trap);
                for(int i=0;i<100&&!t.Held;i++)
                    yield return Steps(r,1,new PlayerInput{GrabHeld=true,X=System.Math.Sign(t.X-r.Motor.X)});
                yield return Steps(r,18,grab);
                Check(t.Held&&quest.GetIsReadyToTurnIn(false)&&bag.CollectedAmount==count-2,
                    "recovered damaged parcel is deliverable without restoring its durability");
                Check(quest.TryEndQuest(null,true,false,false)&&quest.IsCompleted&&bag.CollectedAmount==0,
                    "native hand-in consumes the damaged parcel");
            }
            yield return Steps(r,4,default);
            Check(!t.Active&&!r.Delivery.Visible,"empty quest counter clears parcel");
            Object.Destroy(floor);
            p.Report("SUPPLIES COMPLETE passed="+passed+" failed="+failed);
        }
        static PM.Fsm? receiver;
        static string? receiverEvent;
        static bool CaptureReceiverEvent(PM.Fsm __instance,PM.FsmEvent __0)
        {
            if(receiver==null||receiver!=__instance) return true;
            receiverEvent=__0?.Name;
            return false;
        }
        static IEnumerator CourierDialogue(Runtime r,FullQuestBase quest,DeliveryQuestItem bag,int count)
        {
            var gm=GameManager.instance;
            IEnumerator Go(string scene,string gate)
            {
                gm.ChangeToScene(scene,gate,0);
                float end=Time.realtimeSinceStartup+24;
                while(gm.sceneName!=scene||!Ready()||Runtime.Current?.Owned!=true)
                {
                    if(Time.realtimeSinceStartup>end) throw new System.TimeoutException(scene);
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(2);
                r=Runtime.Current!;
            }
            PM.Fsm Dialogue(string name)
            {
                var brain=System.Array.Find(Resources.FindObjectsOfTypeAll<PlayMakerFSM>(),b=>b!=null&&
                    b.gameObject.scene.name==gm.sceneName&&b.FsmName=="Dialogue"&&b.name==name);
                var fsm=brain.Fsm;
                if(!fsm.Initialized) fsm.Init(brain);
                return fsm;
            }
            IEnumerator Drop()
            {
                yield return Steps(r,2,new PlayerInput{GrabHeld=true});
                yield return Steps(r,1,new PlayerInput{Y=-1});
                yield return Steps(r,45,default);
            }
            foreach(var entry in DeliveryQuestItem.GetActiveItems())
                if(entry.Item==bag) DeliveryQuestItem.TakeHitForItem(entry,true,1);
            yield return Steps(r,4,default);
            yield return Drop();
            Check(!r.Motor.Theo.Held&&bag.CollectedAmount==count-1,"damaged order left behind");
            yield return Go("Belltown","left3");
            var sender=Dialogue("Couriers Quest Giver");
            sender.Start();
            IEnumerator Answer(bool yes)
            {
                sender.SetState("In Progress");
                yield return new WaitForSecondsRealtime(1);
                var box=(DialogueYesNoBox)HarmonyLib.AccessTools.Field(typeof(DialogueYesNoBox),"_instance").GetValue(null);
                Check(sender.ActiveState.Name=="In Progress"&&box.gameObject.activeInHierarchy,"native recovery prompt opens");
                if(yes) box.SelectYes(); else box.SelectNo();
                yield return new WaitForSecondsRealtime(1.3f);
                Check(sender.ActiveState.Name=="Idle"&&r.Motor.Theo.Held==yes,"return to idle after recovery choice "+yes);
            }
            yield return Answer(false);
            Check(!r.Motor.Theo.Active&&!quest.CanComplete,"declining leaves the original parcel behind");
            yield return Answer(true);
            Check(bag.CollectedAmount==count-1&&quest.CanComplete,"accepting recovers the same damaged order");
            yield return Go("Song_Enclave","left1");
            var fsm=Dialogue("Enclave Caretaker");
            T Action<T>(string name) where T:PM.FsmStateAction
            {
                var state=System.Array.Find(fsm.States,s=>s.Name==name);
                var action=(T)System.Array.Find(state.Actions,a=>a is T);
                action.Init(state);
                return action;
            }
            var check=Action<Q.CheckQuestStateV2>("Delivery?");
            var finish=Action<Q.EndQuest>("Delivery Quest End");
            var reward=Action<Q.GetQuestRewardV2>("Delivery Quest Reward");
            var pay=Action<PM.Actions.SavedItemGetV2>("Delivery Quest Reward");
            pay.ShowPopup=new PM.FsmBool{Value=false};
            var hook=new HarmonyLib.Harmony("celestesilk.fixture.receiver");
            hook.Patch(HarmonyLib.AccessTools.Method(typeof(PM.Fsm),"Event",new[]{typeof(PM.FsmEvent)}),
                prefix:new HarmonyLib.HarmonyMethod(typeof(IntegrationHarness),nameof(CaptureReceiverEvent)));
            bool OffersDelivery()
            {
                receiverEvent=null;
                receiver=fsm;
                try { check.OnEnter(); }
                finally { receiver=null; }
                return receiverEvent=="DELIVERY";
            }
            var pos=new Vector2(-40,-32);
            Box("receiver",pos+r.FeetOffset-Vector2.up*.5f,new Vector2(44,1));
            yield return Place(r,pos);
            yield return Drop();
            Check(!r.Motor.Theo.Held&&!OffersDelivery(),"empty-handed player stays out of delivery dialogue");
            int balance=PlayerData.instance.geo;
            finish.OnEnter();
            reward.StoreReward.Value=quest.RewardItem;
            reward.StoreAmount.Value=99;
            reward.OnEnter();
            pay.OnEnter();
            Check(!quest.IsCompleted&&bag.CollectedAmount==count-1&&reward.StoreReward.Value==null&&
                reward.StoreAmount.Value==0&&PlayerData.instance.geo==balance,"forced hand-in cannot pay");
            yield return Steps(r,20,new PlayerInput{GrabHeld=true});
            Check(r.Motor.Theo.Held&&OffersDelivery(),"recovered parcel unlocks delivery dialogue");
            // Mirror the receiver's action, disabling the completion popup in the fixture.
            var handin=new Q.EndQuestV2{Quest=finish.Quest,ConsumeCurrency=finish.ConsumeCurrency,
                ShowPrompt=new PM.FsmBool{Value=false}};
            handin.Init(finish.State);
            handin.OnEnter();
            reward.OnEnter();
            Check(quest.IsCompleted&&bag.CollectedAmount==0&&reward.StoreReward.Value==quest.RewardItem&&
                reward.StoreAmount.Value==quest.RewardCount,"native hand-in consumes the damaged parcel and releases its reward");
            pay.OnEnter();
            yield return new WaitForSecondsRealtime(2);
            int paid=PlayerData.instance.geo;
            Check(paid-balance==quest.RewardCount,"quest payment credited "+(paid-balance)+" of "+quest.RewardCount);
            reward.OnEnter();
            pay.OnEnter();
            yield return new WaitForSecondsRealtime(1);
            Check(reward.StoreReward.Value==null&&reward.StoreAmount.Value==0&&PlayerData.instance.geo==paid,
                "replayed reward action cannot pay twice");

            yield return Go("Belltown","left3");
            sender=Dialogue("Couriers Quest Giver");
            sender.Start();
            Box("courier",pos+r.FeetOffset-Vector2.up*.5f,new Vector2(44,1));
            yield return Place(r,pos);
            var meat=System.Array.Find(Resources.FindObjectsOfTypeAll<DeliveryQuestItemStandalone>(),
                o=>o.name=="Courier Supplies Gourmand");
            float Remaining()
            {
                foreach(var timer in r.Hero.GetDeliveryTimers())
                    if(timer.Item.Item==meat) return timer.TimeLeft;
                return -1;
            }
            meat.Collect(meat.TargetCount,false);
            yield return Steps(r,5,default);
            foreach(var entry in DeliveryQuestItem.GetActiveItems())
                if(entry.Item==meat) DeliveryQuestItem.TakeHitForItem(entry,false,1);
            yield return Drop();
            float remaining=Remaining();
            int portions=meat.CollectedAmount;
            yield return Answer(true);
            Check(r.Motor.Theo.Held&&portions==meat.CollectedAmount&&Remaining()>0&&Remaining()<remaining,
                "rasher recovery preserves missing portions and continues the timer");
        }
        static IEnumerator TheoRoom(Plugin p)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSecondsRealtime(1);
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            while(Runtime.Current==null||!Runtime.Current.Owned) yield return null;
            var r=Runtime.Current!;
            var t=r.Motor.Theo;
            var meat=System.Array.Find(Resources.FindObjectsOfTypeAll<DeliveryQuestItemStandalone>(),
                o=>o.name=="Courier Supplies Gourmand");
            Check(meat!=null,"native rasher available");
            if(meat==null) yield break;
            Check(!t.Active,"no cargo without the rasher");
            var start=new Vector2(-40,-32);
            var floor=Box("delivery",start+r.FeetOffset-Vector2.up*.5f,new Vector2(44,1));
            yield return Place(r,start);
            int count=meat.TargetCount;
            float Remaining()
            {
                foreach(var timer in r.Hero.GetDeliveryTimers())
                    if(timer.Item.Item==meat) return timer.TimeLeft;
                return -1;
            }
            var bag=(DeliveryQuestItem)CollectableItemManager.GetItemByName("Courier Supplies");
            Check(p.TheoPracticeKey.Value==KeyCode.F9,"fresh config binds practice to F9");
            r.Delivery.TogglePractice(r);
            yield return Steps(r,3,default);
            Check(t.Held&&r.Delivery.Visible&&meat.CollectedAmount==0&&Remaining()<0,
                "practice summons without inventory or timer");
            Check(r.Delivery.ShownSprite==bag.GetIcon(CollectableItem.ReadSource.Inventory)&&bag.CollectedAmount==0,"practice uses native parcel art only");
            if(r.Delivery.HasSounds) Check(r.Delivery.LastSound=="lift","practice plays the Theo pickup");
            Check(OnBack(r),"practice starts with the parcel on the back");
            yield return Steps(r,12,default);
            Check(OnBack(r),"idle keeps native sprite and back position");
            var samePractice=TrackCargo(r);
            Check(!r.Pose.Visible,"stationary courier keeps the normal idle animation");
            yield return Steps(r,8,new PlayerInput{X=-1});
            Check(!r.Hero.cState.facingRight&&OnBack(r),"parcel follows left turn");
            Check(r.Pose.LoadedWalk,"leftward carry uses the native weighted gait");
            Check(samePractice(),"weighted walk keeps the same cargo size and layer");
            float high=r.Pose.PackRise,low=high;
            for(int i=0;i<14;i++)
            {
                yield return Steps(r,1,new PlayerInput{X=-1});
                high=Mathf.Max(high,r.Pose.PackRise); low=Mathf.Min(low,r.Pose.PackRise);
            }
            Check(high-low>.5f&&low>.8f&&high<1.9f,"pack settles with each footfall");
            yield return Steps(r,8,default);
            Check(!r.Pose.Visible&&r.Pose.PackRise==0&&OnBack(r),"stopping releases the lean");
            yield return Steps(r,8,new PlayerInput{X=1});
            Check(r.Hero.cState.facingRight&&OnBack(r),"parcel follows right turn");
            Check(r.Pose.LoadedWalk,"rightward carry mirrors the weighted gait");
            yield return Steps(r,4,new PlayerInput{JumpPressed=true,JumpHeld=true});
            Check(!r.Motor.Grounded&&OnBack(r),"jump keeps parcel on the back");
            Check(!r.Pose.Visible&&r.Pose.PackRise==0,"jump keeps the native airborne animation");
            yield return Steps(r,60,default);
            yield return Steps(r,1,new PlayerInput{GrabHeld=true});
            yield return Steps(r,2,new PlayerInput{X=1});
            Check(!t.Held&&t.SpeedX>0,"practice parcel can be thrown");
            Check(Loose(r)&&!r.Pose.Visible,"throw uses the physical parcel position and native sprite");
            Check(samePractice(),"practice throw keeps the same cargo size and layer");
            r.Delivery.TogglePractice(r);
            yield return Steps(r,2,default);
            Check(!t.Active&&!r.Delivery.Visible&&meat.CollectedAmount==0,"practice dismisses loose cargo");
            r.Delivery.TogglePractice(r);
            yield return Steps(r,2,default);
            r.Stop(MotionRoute.Reset);
            yield return Place(r,start);
            Check(!t.Active&&!r.Delivery.Visible,"room reset clears practice");
            r.Delivery.TogglePractice(r);
            yield return Steps(r,2,default);
            meat.Collect(count,false);
            yield return Steps(r,4,default);
            float initialTime=Remaining();
            r.Delivery.TogglePractice(r);
            yield return Steps(r,2,default);
            Check(t.Held&&meat.CollectedAmount==count&&Remaining()>0&&Remaining()<=initialTime,
                "real rasher takes priority and ignores practice toggle");
            p.Report($"THEO amount={meat.CollectedAmount}/{count} held={t.Held} visible={r.Delivery.Visible} u={r.Motor.BodyUnit}");
            Check(t.Held&&r.Delivery.Visible&&r.Delivery.ShownSprite==meat.GetIcon(CollectableItem.ReadSource.Inventory),
                "collection shows the native rasher sprite");
            Check(OnBack(r),"rasher rests on the back");
            var sameRasher=TrackCargo(r);
            Check(sameRasher(),"rasher sits between the cloak and the hero glow");
            yield return Steps(r,10,default);
            yield return Steps(r,2,new PlayerInput{GrabHeld=true});
            yield return Steps(r,1,new PlayerInput{X=1});
            Check(!t.Held&&t.SpeedX==200&&t.SpeedY==80,"release throws the cargo");
            if(r.Delivery.HasSounds) Check(r.Delivery.LastSound=="throw","release plays the Theo throw");
            yield return Steps(r,4,default);
            Check(Loose(r),"thrown rasher follows its physical arc");
            Check(sameRasher(),"airborne rasher retains sprite, size and layer");
            yield return Steps(r,101,default);
            Check(!t.Held&&t.SpeedY==0&&t.X>r.Motor.X,"thrown cargo settles ahead");
            Check(Loose(r)&&sameRasher(),"grounded rasher retains sprite, size and layer");
            var recipient=new PM.Fsm();
            var receive=new PM.FsmState(recipient);
            var itemRef=new PM.FsmObject { Value=meat };
            var take=new PM.Actions.CollectableItemTake { Item=itemRef,Amount=new PM.FsmInt { Value=count },
                ShowCounter=new PM.FsmBool() };
            var read=new PM.Actions.CollectableItemGetDataV2 { Item=itemRef,ItemName=new PM.FsmString(),
                Sprite=new PM.FsmObject(),CollectedAmount=new PM.FsmInt(),IsHoldingAny=new PM.FsmBool(),
                NeededAmount=new PM.FsmInt { Value=1 } };
            receive.Actions=new PM.FsmStateAction[]{read,take};
            recipient.States=new[]{receive};
            read.Init(receive);
            take.Init(receive);
            read.OnEnter();
            take.OnEnter();
            Check(!read.IsHoldingAny.Value&&read.CollectedAmount.Value==0&&meat.CollectedAmount==count,
                "recipient cannot see or take a loose rasher");
            for(int i=0;i<100&&!t.Held;i++)
                yield return Steps(r,1,new PlayerInput{GrabHeld=true,X=1});
            Check(t.Held&&!r.Motor.Gliding,"running grab recovers cargo without glide");
            Check(OnBack(r),"catch returns rasher to the back");
            Check(sameRasher(),"caught rasher retains sprite, size and layer");
            if(r.Delivery.HasSounds) Check(r.Delivery.LastSound=="lift","catch plays the Theo pickup");
            yield return Steps(r,5,new PlayerInput{GrabHeld=true});
            yield return Steps(r,18,new PlayerInput{GrabHeld=true});
            yield return Steps(r,1,new PlayerInput{Y=-1});
            Check(!t.Held&&r.LastAction=="theo-drop"&&t.SpeedX==0&&meat.CollectedAmount==count,"gentle drop preserves durability");
            Check(Remaining()>0&&Remaining()<initialTime,"native timer runs while throwing and catching");
            yield return Steps(r,7,new PlayerInput{Y=-1});
            Check(Loose(r),"gentle drop detaches the rasher");
            yield return Steps(r,20,default);
            if(r.Delivery.HasSoftLanding) Check(r.Delivery.LastSound=="hit_soft","gentle drop uses the soft Theo landing");
            Check(Loose(r)&&sameRasher(),"gentle drop keeps the rasher behind the hero");
            float looseX=t.X;
            r.Stop(MotionRoute.NativeAction);
            yield return Steps(r,4,default);
            Check(!t.Held&&t.X==looseX,"brief native handoff leaves loose cargo in place");
            p.TheoEnabled.Value=false;
            yield return Steps(r,3,default);
            Check(!t.Active&&!r.Delivery.Visible&&meat.CollectedAmount==count,"toggle returns rasher to vanilla");
            p.TheoEnabled.Value=true;
            yield return Steps(r,3,default);
            Check(!t.Held&&t.Active&&t.X==looseX&&r.Delivery.Visible,"toggle preserves the detached rasher");
            yield return Steps(r,3,new PlayerInput{GrabHeld=true});
            Check(t.Held,"pick the rasher back up before delivery");
            read.OnEnter();
            Check(read.IsHoldingAny.Value&&read.CollectedAmount.Value==count,"recipient sees recovered rasher");
            take.OnEnter();
            yield return Steps(r,4,default);
            Check(!t.Active&&!r.Delivery.Visible,"ordinary hand-in removes cargo immediately");
            meat.Collect(count,false);
            yield return Steps(r,4,default);
            foreach(var a in DeliveryQuestItem.GetActiveItems())
                if(a.Item==meat) { DeliveryQuestItem.TakeHitForItem(a,false,1); break; }
            yield return Steps(r,4,default);
            Check(t.Held&&r.Delivery.Visible&&meat.CollectedAmount==count-1,"one point of damage preserves the cargo");
            Object.Destroy(floor);
            var gm=GameManager.instance;
            gm.ChangeToScene(SummitHeart.Room,"left1",0);
            while(gm.sceneName!=SummitHeart.Room||!Ready()||Runtime.Current?.Owned!=true) yield return null;
            r=Runtime.Current!;
            t=r.Motor.Theo;
            yield return Steps(r,5,default);
            Check(t.Held&&r.Delivery.Visible&&meat.CollectedAmount==count-1,"room change restores carry with remaining durability");
            foreach(var a in DeliveryQuestItem.GetActiveItems())
                if(a.Item==meat) { DeliveryQuestItem.TakeHitForItem(a,false,count); break; }
            yield return Steps(r,4,default);
            Check(!t.Active&&!r.Delivery.Visible,"native break removes the carried item");
            yield return new WaitForSeconds(1.5f);
            Check(!r.Delivery.Visible&&meat.CollectedAmount==0,"destroyed delivery stays cleared");
            p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);
        }
        static IEnumerator HeartRoom(Plugin p,GameManager gm)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSecondsRealtime(1);
            gm.ChangeToScene(SummitHeart.Room,"left1",0);
            while(gm.sceneName!=SummitHeart.Room||!Ready()) yield return null;
            var pd=PlayerData.instance;
            var hero=HeroController.instance;
            var pos=SummitHeart.Anchor;
            var start=pos+new Vector2(-2.6f,.25f);
            hero.transform.position=start;
            hero.GetComponent<Rigidbody2D>().position=start;
            Physics2D.SyncTransforms();
            p.RequireAbilities.Value=false;
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            yield return new WaitForSecondsRealtime(.65f);
            p.Report($"HEART room={gm.sceneName} ready={Ready()} pos={hero.transform.position} slot={pd.profileID} bench={pd.atBench}");
            var r=Runtime.Current!;
            bool Exists()=>GameObject.Find("Summit Blue Heart")!=null;
            pd.atBench=true; yield return null; pd.atBench=false;
            yield return Place(r,start);
            Check(Exists(),"summit heart spawned");
            Check(Mathf.Abs(r.Motor.SpeedX)<1,"no bump just outside the heart");
            var ground=Physics2D.Raycast(pos,Vector2.down,12,1<<8);
            Check(ground.collider!=null,"solid platform below heart");
            Vector2 centred=pos-r.FeetOffset-Vector2.up*(r.Motor.Height*.5f*r.Scale);
            // Between the original hero-sized box and the new 1.6x contact box.
            float reach=8*SummitHeart.HeartPixel+r.Motor.HalfWidth*r.Scale;
            yield return Place(r,centred-Vector2.right*(reach+.16f));
            Check(Mathf.Abs(r.Motor.SpeedX)<1&&Exists(),"no early bump beyond the reduced heart");
            float edge=8*SummitHeart.HeartPixel+r.Motor.Height*.5f*r.Scale-.18f;
            yield return Place(r,centred+Vector2.up*edge);
            yield return Steps(r,3,default);
            p.Report($"HEART upper contact {r.LastAction} vx={r.Motor.SpeedX} vy={r.Motor.SpeedY}");
            Check(r.Motor.SpeedY>0&&Exists(),"upper touch bumps without collecting");
            yield return Place(r,start);
            yield return Place(r,centred-Vector2.up*edge);
            yield return Steps(r,3,default);
            p.Report($"HEART lower contact {r.LastAction} vx={r.Motor.SpeedX} vy={r.Motor.SpeedY}");
            Check(r.Motor.SpeedY< -150&&Exists(),"underside touch points down");
            yield return Place(r,start);
            yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
            yield return Steps(r,7,new PlayerInput{X=1});
            p.Report($"HEART dash={r.Motor.Dashes} x={r.Body.position} scale={Time.timeScale} last={r.LastAction}");
            Check(r.Motor.Dashes==r.Motor.MaxDashes-1,"collection preserves dash cost");
            yield return new WaitForSecondsRealtime(3.6f);
            Check(p.Heart.Waiting&&Time.timeScale<.01f,"collection pauses for confirmation");
            var confirm=Bridge.Input(r.Hero).inputActions.Jump;
            var now=HarmonyLib.AccessTools.Field(typeof(InControl.OneAxisInputControl),"thisState");
            var old=HarmonyLib.AccessTools.Field(typeof(InControl.OneAxisInputControl),"lastState");
            var savedNow=now.GetValue(confirm);
            var savedOld=old.GetValue(confirm);
            try
            {
                old.SetValue(confirm,default(InControl.InputControlState));
                now.SetValue(confirm,new InControl.InputControlState{State=true,Value=1});
                p.Heart.Update(r);
                Check(!p.Heart.Waiting,"jump confirms the heart screen while frozen");
            }
            finally { now.SetValue(confirm,savedNow); old.SetValue(confirm,savedOld); }
            if(p.Heart.Waiting) p.Heart.Continue();
            yield return new WaitForSecondsRealtime(.8f);
            Check(!Exists()&&Time.timeScale>.99f,"burst clears and time resumes");
            r.Stop(); yield return null; yield return null;
            Check(!Exists(),"reacquiring movement keeps spent state");
            pd.atBench=true; yield return null; pd.atBench=false;
            yield return null; yield return null;
            Check(Exists(),"resting restores the heart");
            yield return Place(r,ground.point+Vector2.up*1.2f);
            yield return Steps(r,24,default);
            Check(r.Motor.Grounded,"grounded at summit");
            yield return Steps(r,1,new PlayerInput{JumpHeld=true,JumpPressed=true});
            yield return Steps(r,8,new PlayerInput{JumpHeld=true});
            yield return Steps(r,1,new PlayerInput{Y=1,DashPressed=true});
            yield return Steps(r,11,new PlayerInput{Y=1});
            yield return new WaitForSecondsRealtime(3.6f);
            Check(p.Heart.Waiting,"jump and up dash reach the heart from the platform");
            p.Heart.Continue();
            yield return new WaitForSecondsRealtime(.8f);
            Check(!Exists()&&Time.timeScale>.99f,"second confirmation releases time");
            pd.atBench=true; yield return null; pd.atBench=false;
            p.Report("HEART COMPLETE passed="+passed+" failed="+failed);
        }
        static bool smokeHeld;
        static int smokeDirection;
        static bool SmokePressed(InControl.OneAxisInputControl __instance, ref bool __result)
        {
            if(__instance == smokeNeedolin) __result = smokeHeld;
            else if(__instance == smokeUp) __result = smokeDirection > 0;
            else if(__instance == smokeDown) __result = smokeDirection < 0;
            else return true;
            return false;
        }
        static IEnumerator NeedolinSmoke(Plugin p)
        {
            while(!Ready()) yield return null;
            yield return new WaitForSecondsRealtime(.6f);
            passed=failed=0;
            plugin=p;
            var hero=HeroController.instance;
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            var pd=hero.playerData;
            pd.hasNeedolin=true;
            pd.UnlockedFastTravelTeleport=true;
            pd.hasNeedolinMemoryPowerup=true;
            pd.silk=pd.silkMax;
            bool originalVoice=p.VoiceEnabled.Value; p.VoiceEnabled.Value=true;
            TestVoice(p,hero);
            var parent=PlayMakerFSM.FindFsmOnGameObject(hero.gameObject,"Silk Specials");
            var handler=Bridge.Input(hero);
            smokeNeedolin=handler.inputActions.DreamNail;
            smokeUp=handler.inputActions.Up;
            smokeDown=handler.inputActions.Down;
            var patch=new HarmonyLib.Harmony("test.needolin.input");
            var pressed=HarmonyLib.AccessTools.PropertyGetter(typeof(InControl.OneAxisInputControl),"IsPressed");
            patch.Patch(pressed,prefix:new HarmonyLib.HarmonyMethod(typeof(IntegrationHarness),nameof(SmokePressed)));
            var expected=new[]{"Madeline Needolin","Madeline Needolin-BeastlingCall","Madeline Needolin-ElegyOfTheDeep"};
            string temp=Path.Combine(Path.GetTempPath(),"Madeline-"+System.Guid.NewGuid().ToString("N"));
            var directions=new[]{0,1,-1};
            try
            {
                Directory.CreateDirectory(temp);
                NeedolinVoice.TestDirectory=temp;
                // Use silence at different sample rates. Both directional files
                // wrap before the first switch, which happens at 650 ms.
                int[] rates={22050,32000,48000};
                for(int i=0;i<expected.Length;i++)
                {
                    int bytes=2*rates[i]/(i==0?1:4);
                    using var output=new BinaryWriter(File.Create(Path.Combine(temp,expected[i].Substring("Madeline ".Length)+".wav")));
                    output.Write(0x46464952); output.Write(36+bytes); output.Write(0x45564157);
                    output.Write(0x20746d66); output.Write(16); output.Write((short)1); output.Write((short)1);
                    output.Write(rates[i]); output.Write(rates[i]*2); output.Write((short)2); output.Write((short)16);
                    output.Write(0x61746164); output.Write(bytes); output.Write(new byte[bytes]);
                }
                for(int i=0;i<directions.Length;i++)
                {
                    float timeout=Time.realtimeSinceStartup+12; while((!hero.cState.onGround||!Ready())&&Time.realtimeSinceStartup<timeout) yield return null;
                    pd.silk=pd.silkMax;
                    smokeDirection=0;
                    smokeHeld=true;
                    handler.ForceDreamNailRePress=false;
                    parent.SendEvent("BUTTON DOWN");
                    yield return new WaitForSecondsRealtime(.65f);
                    smokeDirection=directions[i];
                    var goal=expected[i];
                    AudioSource? song=null;
                    float deadline=Time.realtimeSinceStartup+.9f;
                    do
                    {
                        foreach(var source in hero.GetComponentsInChildren<AudioSource>(true))
                            if(source.clip!=null&&source.clip.name==goal&&source.isPlaying)
                            {
                                song=source;
                                break;
                            }
                        if(song==null) yield return null;
                    }
                    while(song==null&&Time.realtimeSinceStartup<deadline);
                    Check(song!=null&&song.clip.frequency==rates[i]&&song.timeSamples<song.clip.samples,"through native Needolin controls "+goal+
                        (song==null?" parent="+parent.ActiveStateName:" rate="+song.clip.frequency+" time="+song.time));
                    smokeHeld=false;
                    smokeDirection=0;
                    yield return new WaitForSecondsRealtime(.65f);
                    Check(song!=null&&(!song.isPlaying||song.volume<=.01f),"release stops "+goal);
                }
            }
            finally
            {
                patch.UnpatchSelf();
                NeedolinVoice.TestDirectory=null;
                p.VoiceEnabled.Value=originalVoice;
                foreach(var key in expected) File.Delete(Path.Combine(temp,key.Substring("Madeline ".Length)+".wav"));
                if(Directory.Exists(temp)) Directory.Delete(temp);
                smokeHeld=false;
                smokeDirection=0;
            }
            p.Report("NEEDOLIN SMOKE COMPLETE passed="+passed+" failed="+failed);
        }
        static IEnumerator BossProbe(Plugin p,GameManager gm)
        {
            plugin=p;passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSeconds(1);
            var pd=PlayerData.instance;
            pd.defeatedCogworkDancers=false;
            pd.encounteredCogworkDancers=true;
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            gm.ChangeToScene("Cog_Dancers","left1",0);
            while(gm.sceneName!="Cog_Dancers"||!Ready()||Runtime.Current?.Owned!=true)yield return null;
            var r=Runtime.Current!;var m=r.Motor;
            r.TestNoFreeze=true;
            yield return new WaitForSecondsRealtime(1);
            if(!UnityEngine.SceneManagement.SceneManager.GetSceneByName("Cog_Dancers_boss").isLoaded)
                yield return UnityEngine.AddressableAssets.Addressables.LoadSceneAsync("Scenes/Cog_Dancers_boss",UnityEngine.SceneManagement.LoadSceneMode.Additive);
            yield return new WaitForSecondsRealtime(.4f);
            var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByName("Cog_Dancers_boss");
            var dancers=System.Array.FindAll(Resources.FindObjectsOfTypeAll<HealthManager>(),e=>e.gameObject.scene==scene&&e.name.StartsWith("Dancer "));
            Check(!CheatManager.AllowSaving&&dancers.Length==2,"boss scene loaded in isolated fixture count="+dancers.Length);
            if(dancers.Length!=2||CheatManager.AllowSaving) yield break;
                System.Array.Sort(dancers,(a,b)=>string.CompareOrdinal(a.name,b.name));
            try
            {
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-dance")>=0)
                {
                    var state=PlayMakerFSM.FindFsmOnGameObject(GameObject.Find("Dancer Control"),"Control");
                    yield return Place(r,new Vector2(39,9));
                    state.SendEvent("ENTER");
                    var e=System.Array.Find(dancers,d=>d.name=="Dancer A")!;
                    var c=e.GetComponent<BoxCollider2D>();
                    var f=PlayMakerFSM.FindFsmOnGameObject(e.gameObject,"Control");
                    float limit=Time.realtimeSinceStartup+28;
                    while((f.ActiveStateName!="Aiming"||!c.isActiveAndEnabled||!r.Owned||!r.Eligible)&&Time.realtimeSinceStartup<limit)
                        yield return null;
                    Check(f.ActiveStateName=="Aiming"&&c.isActiveAndEnabled&&!e.IsInvincible,"dancer active first sequence "+state.ActiveStateName+" "+f.ActiveStateName);
                    if(f.ActiveStateName!="Aiming") yield break;
                    int side=c.bounds.center.x>40?1:-1;
                    var pos=(Vector2)c.bounds.center-r.FeetOffset-new Vector2(side*(c.bounds.extents.x+8*r.BodyUnit),5.5f*r.BodyUnit);
                    yield return Place(r,pos);
                    pd.silk=0;int hp=e.hp;
                    m.UseNativeAirDash();m.UseNativeAirDash();m.SetVelocity(side*420,0);
                    yield return Steps(r,1,new PlayerInput{X=side});
                    Check(e.hp<hp&&m.Action=="rebound"&&m.SpeedX*side<0&&m.Dashes==1&&pd.silk>0,
                        "dancer live strike "+e.name+" hp="+hp+" to="+e.hp+" state="+f.ActiveStateName+" action="+m.Action+" dash="+m.Dashes);
                    yield break;
                }
                // Exercise the original weapon trigger separately from the
                // dancer's hurtbox, including its ability to clash while guarded.
                var attacker=System.Array.Find(dancers,d=>d.name=="Dancer A")!;
                var attack=System.Array.Find(attacker.GetComponentsInChildren<DamageHero>(true),d=>d.name=="Slash Hit")!;
                var slash=attack.GetComponent<Collider2D>();
                attack.gameObject.SetActive(true);
                slash.enabled=true;
                attacker.IsInvincible=true;attacker.InvincibleFromDirection=0;
                Physics2D.SyncTransforms();
                var contact=slash.ClosestPoint((Vector2)slash.bounds.center-Vector2.right*10);
                yield return Place(r,contact-r.FeetOffset-new Vector2(7*r.BodyUnit,5.5f*r.BodyUnit));
                int life=attacker.hp;
                m.UseNativeAirDash();m.UseNativeAirDash();m.SetVelocity(420,0);
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(m.Action=="parry"&&attacker.hp==life&&m.Dashes==1&&m.SpeedX<0,
                    "boss slash clash action="+m.Action+" hp="+attacker.hp+" dash="+m.Dashes+" active="+slash.isActiveAndEnabled);
                attacker.IsInvincible=false;
                attack.gameObject.SetActive(false);
                // A clash may slow game time. Use the same clock as the
                // defensive cooldown and contact protection before re-engaging.
                yield return new WaitForSeconds(.25f);
                Check(!r.Deflected(attacker.gameObject),"boss clash protection expired before body strike");
                foreach(var e in dancers)
                {
                    // Hold each actor at rest so both sides can be approached at
                    // the same speed. Leave its own damage and ZERO HP FSM intact.
                    var c=e.GetComponent<BoxCollider2D>();
                    var f=PlayMakerFSM.FindFsmOnGameObject(e.gameObject,"Control");
                    int side=e.name=="Dancer A"?1:-1;
                    c.enabled=true;
                    Physics2D.SyncTransforms();
                    var pos=(Vector2)c.bounds.center-r.FeetOffset-new Vector2(side*(c.bounds.extents.x+8*r.BodyUnit),5.5f*r.BodyUnit);
                    yield return Place(r,pos);
                    pd.silk=0;
                    if(side<0)e.hp=1;
                    int hp=e.hp;
                    var other=dancers[0]==e?dancers[1]:dancers[0];
                    int otherHP=other.hp;
                    m.UseNativeAirDash();m.UseNativeAirDash();m.SetVelocity(side*420,0);
                    yield return Steps(r,1,new PlayerInput{X=side});
                    Check(m.Action=="rebound"&&m.Dashes==1&&m.SpeedX*side<0&&!e.GetIsDead()&&pd.silk>0,
                        "dancer "+e.name+" hp="+hp+" to="+e.hp+" state="+f.ActiveStateName+" action="+m.Action+" dash="+m.Dashes+" vx="+m.SpeedX+" silk="+pd.silk);
                    Check((other.hp==otherHP||side<0&&other.hp>otherHP)&&r.Deflected(e.gameObject)&&!r.Deflected(other.gameObject),
                        "boss counterpart "+e.name+" other="+otherHP+" to="+other.hp+" state="+
                        PlayMakerFSM.FindFsmOnGameObject(other.gameObject,"Control").ActiveStateName+
                        " ownProtection="+r.Deflected(e.gameObject)+" otherProtection="+r.Deflected(other.gameObject));
                    if(side<0)
                        Check(f.ActiveStateName=="Stun Stagger"&&e.hp>hp,"phase reset counts as one hit without piercing");
                    else Check(e.hp<hp&&e.hp>0,"boss ordinary nonlethal hit");
                    c.enabled=false;
                }
            }
            finally
            {
                r.Stop();r.TestInput=null;r.TestNoFreeze=false;
                p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);
            }
        }
        static IEnumerator GuardRoom(Plugin p,GameManager gm)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSeconds(1);
            gm.ChangeToScene("Cog_08","bot1",0);
            while(gm.sceneName!="Cog_08"||!Ready()) yield return null;
            // Both exits in this vertical room can immediately load the
            // adjacent scene when the harness isn't holding a movement key.
            var entering=HeroController.instance;
            var landing=new Vector2(31.5f,77);
            entering.transform.position=landing;
            entering.GetComponent<Rigidbody2D>().position=landing;
            entering.GetComponent<Rigidbody2D>().linearVelocity=Vector2.zero;
            Physics2D.SyncTransforms();
            var pd=PlayerData.instance;
            string original=pd.CurrentCrestID;
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            while(Runtime.Current==null||!Runtime.Current.Owned) yield return null;
            var r=Runtime.Current!;
            r.TestNoFreeze=true;
            // Finish the entrance warp before positioning the test approach.
            yield return null; yield return null; yield return null;
            yield return Place(r,landing);
            var origin=r.Body.position;
            try
            {
                bool found=false;
                p.Report("SELFTEST scene="+gm.sceneName+" actual="+UnityEngine.SceneManagement.SceneManager.GetActiveScene().name+" hero="+origin);
                foreach(var t in Resources.FindObjectsOfTypeAll<TinkEffect>())
                {
                    if(!t.name.Contains("Shield")) continue;
                    p.Report("SELFTEST shield "+t.name+" scene="+t.gameObject.scene.name+" active="+t.isActiveAndEnabled);
                    if(!t.gameObject.scene.isLoaded||t.name!="Shield Collider") continue;
                    var enemy=t.GetComponentInParent<HealthManager>();
                    var c=t.GetComponent<Collider2D>();
                    float until=Time.time+5;
                    while(t!=null&&(!c.enabled||!t.IsActive||!t.isActiveAndEnabled)&&Time.time<until) yield return null;
                    if(t==null) continue;
                    p.Report("SELFTEST scene=Cog_08 active="+t.isActiveAndEnabled+" enabled="+c.enabled+
                        " center="+c.bounds.center+" body="+enemy?.transform.position+" tink="+t.IsActive);
                    if(!enemy||!t.isActiveAndEnabled||!t.IsActive||!c.enabled) continue;
                    found=true;
                    int sign=c.bounds.center.x<enemy!.transform.position.x?1:-1;
                    var feet=(Vector2)c.bounds.center-new Vector2(sign*(c.bounds.extents.x+10*r.BodyUnit),2*r.BodyUnit);
                    int hp=enemy.hp,life=pd.health;
                    yield return Place(r,feet-r.FeetOffset);
                    r.Motor.UseNativeAirDash();r.Motor.UseNativeAirDash();
                    r.Motor.SetVelocity(sign*400,0);
                    for(int i=0;i<6&&!r.Motor.HitStop;i++) yield return Steps(r,1,new PlayerInput{X=sign});
                    Check(r.Motor.Action=="guard"&&r.Motor.SpeedX*sign<0&&r.Motor.Dashes==1,
                        "native shield stops piercing speed action="+r.Motor.Action+" vx="+r.Motor.SpeedX+" dash="+r.Motor.Dashes);
                    Check(enemy.hp==hp&&life==pd.health,"shield protects both sides hp="+enemy.hp+" hero="+pd.health);
                    break;
                }
                Check(found,"native Cogwork Defender available");
            }
            finally
            {
                r.Stop(); r.TestInput=null; r.TestNoFreeze=false;
                r.Body.position=origin; r.Body.linearVelocity=Vector2.zero;
                ToolItemManager.SetEquippedCrest(original);
                ToolItemManager.SendEquippedChangedEvent(true);
                p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);
            }
        }
        static IEnumerator SpikeRoom(Plugin p,GameManager gm)
        {
            plugin=p; passed=failed=0;
            while(!Ready()) yield return null;
            yield return new WaitForSeconds(1);
            gm.ChangeToScene("Bone_01","left2",0);
            while(gm.sceneName!="Bone_01"||!Ready()) yield return null;
            yield return new WaitForSeconds(1);
            var pd=PlayerData.instance;
            var original=pd.CurrentCrestID;
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            while(Runtime.Current==null||!Runtime.Current.Owned) yield return null;
            var r=Runtime.Current!;
            r.TestNoFreeze=true;
            var origin=r.Body.position;
            try
            {
                int hp=pd.health;
                var mask=1<<(int)GlobalEnums.PhysLayers.HERO_ATTACK;
                bool found=false;
                var result=new RaycastHit2D[16];
                var filter=new ContactFilter2D{useTriggers=true};
                filter.SetLayerMask(mask);
                p.Report("SELFTEST loaded "+gm.sceneName+" hero="+origin+" scene="+UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                foreach(var obj in Resources.FindObjectsOfTypeAll<TinkEffect>())
                {
                    var d=obj.GetComponent<DamageHero>();
                    if(d==null||d.hazardType!=GlobalEnums.HazardType.SPIKES) continue;
                    p.Report("SELFTEST candidate "+obj.name+" scene="+obj.gameObject.scene.name+" layer="+obj.gameObject.layer+" active="+obj.isActiveAndEnabled+" tink="+obj.IsActive);
                    if(!obj.isActiveAndEnabled||obj.gameObject.scene.name!="Bone_01") continue;
                    var c=obj.GetComponent<Collider2D>();
                    if(!c||!c.enabled) continue;
                    var bounds=c.bounds;
                    p.Report("SELFTEST scene=Bone_01 surface="+obj.name+" layer="+obj.gameObject.layer+" bounds="+bounds);
                    for(float x=bounds.center.x;x<bounds.max.x-1;x+=.5f)
                    {
                        if(Physics2D.Raycast(new Vector2(x,bounds.max.y+1),Vector2.down,filter,result,bounds.size.y+2)==0) continue;
                        var hit=result[0];
                        if(hit.collider!=c||hit.normal.y<.55f) continue;
                        var feet=hit.point+Vector2.up*2.2f;
                        if(r.World.Solid((x-.9f)/r.Scale,(feet.y-1.95f)/r.Scale,1.8f/r.Scale,6/r.Scale)) continue;
                        found=true;
                        yield return Place(r,feet-r.FeetOffset);
                        for(int round=0;round<3;round++)
                        {
                            if(round!=0) yield return Steps(r,5,default);
                            yield return Steps(r,1,new PlayerInput{Y=-1,DashPressed=true});
                            for(int k=0;k<16&&r.Motor.Dashing;k++) yield return Steps(r,1,new PlayerInput{Y=-1});
                            Check(r.Motor.Action=="pogo"&&r.Motor.SpeedY==225&&r.Motor.Dashes==r.Motor.MaxDashes&&pd.health==hp,
                                "native spike chain "+round+" action="+r.Motor.Action+" dash="+r.Motor.Dashes+" hp="+pd.health);
                            if(r.Motor.Action!="pogo") break;
                        }
                        yield return Steps(r,4,default);
                        Check(pd.health==hp&&!r.Hero.cState.hazardDeath,"native spike separation prevents delayed damage");
                        foreach(int sign in new[]{-1,1})
                        {
                            yield return Place(r,feet-r.FeetOffset-Vector2.right*(sign*1.2f));
                            r.Motor.UseNativeAirDash();
                            int available=r.Motor.Dashes;
                            var aim=new PlayerInput{X=sign,Y=-1,DashPressed=true};
                            yield return Steps(r,1,aim);
                            aim.DashPressed=false;
                            for(int k=0;k<16&&r.Motor.Dashing;k++) yield return Steps(r,1,aim);
                            Check(r.Motor.Action=="pogo"&&r.Motor.SpeedY==225&&Mathf.Abs(r.Motor.SpeedX-sign*84.85281f)<.01f&&
                                available==1&&r.Motor.Dashes==2&&pd.health==hp,"native diagonal sign="+sign+" vx="+r.Motor.SpeedX+
                                " vy="+r.Motor.SpeedY+" remaining="+r.Motor.Dashes+" hp="+pd.health);
                        }
                        break;
                    }
                    if(found) break;
                }
                Check(found,"found an exposed native spike collider");
                var mobs=Resources.FindObjectsOfTypeAll<HealthManager>();
                var flyer=System.Array.Find(mobs,e=>e.gameObject.scene.name=="Bone_01"&&e.isActiveAndEnabled&&
                    e.name.StartsWith("Bone Flyer")&&e.GetComponent<Collider2D>()?.enabled==true&&!e.GetIsDead());
                var walker=System.Array.Find(mobs,e=>e.gameObject.scene.name=="Bone_01"&&e.name.StartsWith("Bone Goomba"));
                var classifier=new DashStrike();
                Check(flyer!=null&&classifier.IsFlyer(flyer)&&walker!=null&&!classifier.IsFlyer(walker),
                    "native Bone Flyer classified separately from Bone Goomba");
                classifier.Dispose();
                if(flyer!=null)
                {
                    var rb=flyer.GetComponent<Rigidbody2D>();
                    rb.constraints=RigidbodyConstraints2D.FreezeAll;
                    foreach(var brain in flyer.GetComponents<PlayMakerFSM>()) brain.enabled=false;
                    yield return Place(r,new Vector2(-40,-32));
                    var center=r.Body.position+r.FeetOffset+Vector2.up*(5.5f*r.BodyUnit);
                    var bounds=flyer.GetComponent<Collider2D>().bounds;
                    rb.position+=center+Vector2.right*(bounds.extents.x+10*r.BodyUnit)-(Vector2)bounds.center;
                    Physics2D.SyncTransforms();
                    int oldHp=flyer.hp;
                    r.Motor.UseNativeAirDash();
                    yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                    for(int k=0;k<16&&r.Motor.Dashing;k++) yield return Steps(r,1,new PlayerInput{X=1});
                    Check((flyer==null||flyer.hp<oldHp)&&r.Motor.SpeedX==225&&r.Motor.SpeedY==225&&r.Motor.Dashes==2,
                        "native Bone Flyer takes damage and launches right with full charges "+r.Motor.Action);
                }
            }
            finally
            {
                r.Stop(); r.TestInput=null; r.TestNoFreeze=false;
                r.Body.position=origin; r.Body.linearVelocity=Vector2.zero;
                ToolItemManager.SetEquippedCrest(original);
                ToolItemManager.SendEquippedChangedEvent(true);
                p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);
            }
        }
        // Compare two camera frames with the motor held fixed. The scene's
        // lighting pipeline reuses the first render within a single frame.
        static IEnumerator CheckCloakFrame(Runtime r,string name)
        {
            var view=System.Array.Find(Camera.allCameras,c=>c.name=="tk2dCamera");
            var cloth=r.Hero.transform.Find("Summit travelling mantle")?.GetComponent<SpriteRenderer>();
            if(view==null||cloth==null) { Check(false,"scene camera and cloak renderer "+name); yield break; }
            var old=view.targetTexture;
            var darkness=System.Array.Find(Camera.allCameras,c=>c.name=="Darkness Camera");
            int limit=r.TestLimit;
            r.TestLimit=r.TestTicks;
            var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1640,820,24);
            var pixels=new Texture2D(540,340,TextureFormat.RGB24,false);
            try
            {
                var v=view.WorldToViewportPoint(r.Hero.transform.position);
                var rect=new Rect(Mathf.Clamp((int)(v.x*rt.width)-270,0,1100),Mathf.Clamp((int)(v.y*rt.height)-140,0,480),540,340);
                Color32[] Read()
                {
                    RenderTexture.active=active;
                    if(darkness!=null) darkness.Render();
                    view.targetTexture=rt;
                    view.Render(); RenderTexture.active=rt;
                    pixels.ReadPixels(rect,0,0); pixels.Apply();
                    view.targetTexture=old;
                    RenderTexture.active=active;
                    return pixels.GetPixels32();
                }
                var center=view.WorldToViewportPoint(cloth.bounds.center);
                int cx=(int)(center.x*rt.width-rect.x),cy=(int)(center.y*rt.height-rect.y);
                var after=Read();
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-preview")>=0)
                    File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"..","view-"+name+".png"),pixels.EncodeToPNG());
                cloth.forceRenderingOff=true;
                yield return null;
                var before=Read();
                int changed=0;
                for(int i=0;i<before.Length;i++)
                    if(Mathf.Abs(i%540-cx)<70&&Mathf.Abs(i/540-cy)<50&&
                        Mathf.Abs(before[i].r-after[i].r)+Mathf.Abs(before[i].g-after[i].g)+Mathf.Abs(before[i].b-after[i].b)>42) changed++;
                Check(changed>350&&r.JellyArt.InFront(r.Pose.CurrentRenderer),
                    "scene camera "+name+" sprite="+r.JellyArt.SpriteName+" changed pixels="+changed);
            }
            finally
            {
                cloth.forceRenderingOff=false;
                r.TestLimit=limit;
                view.targetTexture=old; RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(rt); Object.Destroy(pixels);
            }
        }
        static HealthManager CombatTarget(Vector2 point,int hp,float b)
        {
            var obj=Box("combat target",point,new Vector2(4*b,10*b));
            obj.layer=(int)GlobalEnums.PhysLayers.ENEMIES;
            obj.SetActive(false);
            var health=obj.AddComponent<HealthManager>();
            foreach(string field in new[]{"damageScaling","itemDropGroups"})
            {
                var info=HarmonyLib.AccessTools.Field(typeof(HealthManager),field);
                info.SetValue(health,System.Activator.CreateInstance(info.FieldType,true));
            }
            health.hp=hp; health.SetPreventInvincibleEffect(true);
            obj.SetActive(true); Physics2D.SyncTransforms();
            return health;
        }
        static IEnumerator Combat(Runtime r)
        {
            var start=new Vector2(-40,-32);
            float b=r.BodyUnit;
            var m=r.Motor;
            var pd=r.Hero.playerData;
            Vector2 Target(float distance)=>r.Body.position+r.FeetOffset+new Vector2(distance*b,5*b);
            var objects=new System.Collections.Generic.List<GameObject>();
            HealthManager Spawn(float distance,int hp=100)
            {
                var target=CombatTarget(Target(distance),hp,b);
                objects.Add(target.gameObject); return target;
            }
            void Clear()
            {
                foreach(var obj in objects) if(obj!=null) { obj.SetActive(false); Object.Destroy(obj); }
                objects.Clear();
            }
            bool two=pd.hasDoubleJump; pd.hasDoubleJump=true;
            int oldSilk=pd.silk;
            try
            {
                foreach(string mode in new[]{"normal","fast","kill","guard","invulnerable","phase","chain","slow","down"})
                {
                    yield return Place(r,start);
                    pd.silk=0;
                    int baseDamage=pd.nailDamage;
                    var foe=Spawn(10,mode=="kill"||mode=="phase"||mode=="chain"?1:100);
                    var extra=foe.gameObject.AddComponent<BoxCollider2D>();
                    extra.size=foe.GetComponent<BoxCollider2D>().size;
                    if(mode=="phase") foe.hasSpecialDeath=true;
                    if(mode=="guard"||mode=="invulnerable")
                    { foe.IsInvincible=true; foe.InvincibleFromDirection=mode=="guard"?1:0; }
                    HealthManager? second=null,third=null;
                    if(mode=="chain") { second=Spawn(15,1); third=Spawn(20); }
                    if(mode=="down") foe.transform.position=Target(0)-Vector2.up*12*b;
                    Physics2D.SyncTransforms();
                    m.UseNativeAirDash();
                    int silk=pd.silk;
                    if(mode=="normal"||mode=="down")
                    {
                        var aim=new PlayerInput{X=mode=="normal"?1:0,Y=mode=="down"?-1:0,DashPressed=true};
                        yield return Steps(r,1,aim); aim.DashPressed=false;
                        for(int i=0;i<10&&m.Dashing;i++) yield return Steps(r,1,aim);
                    }
                    else
                    {
                        m.UseNativeAirDash();
                        m.SetVelocity(mode=="slow"?239:mode=="chain"||mode=="phase"?500:325,0);
                        for(int i=0;i<8;i++)
                        {
                            yield return Steps(r,1,new PlayerInput{X=1});
                            if(m.HitStop) break;
                        }
                    }
                    bool ok=mode switch
                    {
                        "normal"=>foe.hp==100-baseDamage&&m.Dashes==1&&m.SpeedX==-135&&m.SpeedY==80,
                        "fast"=>foe.hp==100-Mathf.RoundToInt(baseDamage*(1+(325-260*PixelPlayer.Frame-240)/160))&&m.Dashes==1&&m.SpeedX< -135,
                        "kill"=>foe.GetIsDead()&&m.Dashes==2&&m.SpeedX<0,
                        "guard"=>foe.hp==100&&m.Dashes==1&&m.Action=="guard"&&pd.silk==silk,
                        "invulnerable" or "slow"=>foe.hp==100&&m.Dashes==0&&m.SpeedX>0,
                        "phase"=>!foe.GetIsDead()&&m.Dashes==1&&m.SpeedX<0,
                        "chain"=>foe.GetIsDead()&&second!.GetIsDead()&&third!.hp<100&&m.Dashes==2&&m.SpeedX<0,
                        "down"=>foe.hp==100-baseDamage&&m.SpeedY==m.PogoSpeed&&m.Dashes==2,
                        _=>false
                    };
                    Check(ok,"combat "+mode+" hp="+foe.hp+" base="+baseDamage+" action="+m.Action+" dash="+m.Dashes+" v="+m.SpeedX+","+m.SpeedY);
                    if(mode=="normal") Check(pd.silk>silk,"native hit generates silk "+silk+" -> "+pd.silk);
                    Clear();
                }
                yield return Place(r,start);
                pd.silk=0;
                var repeat=Spawn(10);
                var right=new PlayerInput{X=1,DashPressed=true};
                m.UseNativeAirDash();
                yield return Steps(r,1,right);
                for(int i=0;i<10&&m.Dashing;i++) yield return Steps(r,1,new PlayerInput{X=1});
                double firstHit=Time.timeAsDouble;
                int afterHit=repeat.hp,afterSilk=pd.silk;
                Check(afterHit==100-pd.nailDamage&&m.Dashes==1,"first hit deals damage and restores a charge");
                yield return Steps(r,3,right);
                Check(m.DashStarted&&m.Dashes==0,"same-direction redash still launches on third tick");
                for(int i=0;i<14&&m.Dashing;i++) yield return Steps(r,1,new PlayerInput{X=1});
                double elapsed=Time.timeAsDouble-firstHit;
                Check(m.Action=="too-early"&&m.SpeedX<0&&!m.HitStop&&m.Dashes==0&&
                      repeat.hp==afterHit&&pd.silk==afterSilk&&elapsed<plugin.SameTargetInterval.Value,
                      "early redash bounces without damage, silk or refund dt="+elapsed+" action="+m.Action+
                      " hp="+repeat.hp+" silk="+pd.silk+" dash="+m.Dashes);
                yield return Place(r,start);
                m.SetVelocity(400,0);
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(m.Action=="too-early"&&repeat.hp==afterHit&&m.SpeedX<0&&!r.Deflected(repeat.gameObject),
                      "switching to speed damage cannot bypass cooldown or refresh protection dt="+(Time.timeAsDouble-firstHit));
                yield return Place(r,start);
                var other=Spawn(-10);
                m.SetVelocity(-325,0);
                yield return Steps(r,1,new PlayerInput{X=-1});
                Check(other.hp<100&&m.HitStop&&Time.timeAsDouble-firstHit<plugin.SameTargetInterval.Value,
                      "different target takes damage during first target cooldown dt="+(Time.timeAsDouble-firstHit));
                r.TestLimit=r.TestTicks;
                while(Time.timeAsDouble-firstHit<plugin.SameTargetInterval.Value) yield return null;
                yield return Place(r,start);
                m.SetVelocity(325,0);
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(repeat.hp<afterHit&&m.HitStop,"retry damages after original deadline dt="+(Time.timeAsDouble-firstHit));
                Clear();
                yield return Place(r,start);
                r.TestNoFreeze=false;
                var weak=Spawn(10,1);
                m.SetVelocity(400,0);
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(weak.GetIsDead()&&m.Action=="pierce"&&Time.timeScale>0&&m.SpeedX>390,
                    "pierce preserves motion and time scale vx="+m.SpeedX+" scale="+Time.timeScale);
                Clear();
                yield return Place(r,start);
                var strong=Spawn(10);
                m.SetVelocity(325,0);
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(strong.hp<100&&m.HitStop&&Time.timeScale==0,"rebound starts hit stop scale="+Time.timeScale);
                yield return Steps(r,1,new PlayerInput{X=-1,DashPressed=true});
                yield return Steps(r,2,new PlayerInput{X=-1});
                Check(m.DashStarted&&m.Dashing,"buffered redash on third movement tick");
                yield return new WaitForSecondsRealtime(.12f);
                Check(Time.timeScale>0,"combat freeze releases time control");
                r.TestNoFreeze=true;
                Clear();
                // A forwarding weak point checks its own guard. A part marked
                // as part of the parent redirects the complete hit instead.
                foreach(string mode in new[]{"overlap","redirect","guard","immune","exposed","nail immune","dead","phase","lethal"})
                {
                    yield return Place(r,start);
                    pd.silk=0;
                    var pool=Spawn(60,mode=="phase"||mode=="lethal"?1:200);
                    var part=Spawn(10);
                    var sibling=Spawn(mode=="overlap"?10.5f:-10);
                    var unrelated=Spawn(80);
                    bool linked=mode!="overlap"&&mode!="exposed";
                    foreach(var item in new[]{part,sibling})
                    {
                        HarmonyLib.AccessTools.Field(typeof(HealthManager),"sendDamageTo").SetValue(item,pool);
                        HarmonyLib.AccessTools.Field(typeof(HealthManager),"isPartOfSendToTarget").SetValue(item,linked);
                    }
                    if(mode=="redirect") {part.IsInvincible=true;part.InvincibleFromDirection=0;}
                    if(mode=="exposed"||mode=="immune"||mode=="guard"||mode=="nail immune")
                    {
                        pool.IsInvincible=true;
                        pool.InvincibleFromDirection=mode=="guard"?1:mode=="nail immune"?3:0;
                    }
                    if(mode=="nail immune")pool.SetImmuneToNailAttacks(true);
                    if(mode=="dead")pool.SetIsDead(true);
                    if(mode=="phase") pool.hasSpecialDeath=true;
                    int hp=pool.hp;
                    m.UseNativeAirDash();m.UseNativeAirDash();
                    m.SetVelocity(420,0);
                    yield return Steps(r,1,new PlayerInput{X=1});
                    int loss=hp-pool.hp, gained=pd.silk;
                    int expected=Mathf.RoundToInt(pd.nailDamage*(1+(420-260*PixelPlayer.Frame-240)/160));
                    bool success=mode switch
                    {
                        "guard"=>loss==0&&m.Action=="guard"&&m.Dashes==1&&gained==0,
                        "immune" or "dead" or "nail immune"=>loss==0&&m.Dashes==0&&gained==0&&m.SpeedX>0&&!m.HitStop,
                        "phase"=>!pool.GetIsDead()&&loss>0&&m.Action=="rebound"&&m.Dashes==1&&m.SpeedX<0,
                        "lethal"=>pool.GetIsDead()&&m.Action=="pierce"&&m.Dashes==2&&m.SpeedX>0,
                        _=>loss==expected&&m.Action=="rebound"&&m.Dashes==1&&m.SpeedX<0&&gained>0
                    };
                    Check(success&&part.hp==100&&sibling.hp==100,"shared "+mode+" loss="+loss+
                        " expectedBaseHit="+expected+" action="+m.Action+" dash="+m.Dashes+" silk="+gained);
                    if(mode=="overlap")
                    {
                        Check(r.Deflected(part.gameObject)&&r.Deflected(sibling.gameObject)&&r.Deflected(pool.gameObject)&&
                            !r.Deflected(unrelated.gameObject),"shared contact protection excludes separate health");
                        var weapon=new GameObject("separate weapon");
                        weapon.transform.SetParent(sibling.transform,false);
                        weapon.layer=(int)GlobalEnums.PhysLayers.ENEMY_ATTACK;
                        Check(!r.Deflected(weapon),"shared contact protection excludes weapon");
                        part.gameObject.SetActive(false);
                        int after=pool.hp;
                        yield return Place(r,start);
                        m.UseNativeAirDash();m.UseNativeAirDash();m.SetVelocity(420,0);
                        yield return Steps(r,1,new PlayerInput{X=1});
                        Check(m.Action=="too-early"&&pool.hp==after&&pd.silk==gained&&m.Dashes==0,
                            "shared cooldown survives switching colliders");
                    }
                    Clear();
                }
                foreach(string mode in new[]{"return","locked","unreactive","clash","compound","owner"})
                {
                    yield return Place(r,start);
                    var shot=Box("incoming "+mode,Target(9),Vector2.one*2*b);
                    objects.Add(shot);shot.SetActive(false);
                    shot.layer=(int)GlobalEnums.PhysLayers.PROJECTILES;
                    shot.GetComponent<BoxCollider2D>().isTrigger=true;
                    var body=shot.AddComponent<Rigidbody2D>();body.gravityScale=0;
                    int reactions=0;
                    if(mode=="compound"||mode=="owner")
                    {
                        shot.GetComponent<BoxCollider2D>().enabled=false;
                        foreach(int layer in new[]{(int)GlobalEnums.PhysLayers.INTERACTIVE_OBJECT,(int)GlobalEnums.PhysLayers.ENEMY_ATTACK})
                        {
                            var child=Box("projectile child",Target(9),Vector2.one*2*b);
                            child.transform.SetParent(shot.transform,true);child.layer=layer;
                            child.GetComponent<BoxCollider2D>().isTrigger=true;
                        }
                        var responder=shot;
                        if(mode=="owner")
                        {
                            responder=new GameObject("shooter");
                            responder.SetActive(false);objects.Add(responder);
                            shot.transform.SetParent(responder.transform,true);
                        }
                        var response=responder.AddComponent<HitResponse>();
                        foreach(string name in new[]{"spawnFling","hitShake","OnCombo","OnHit"})
                        {
                            var field=HarmonyLib.AccessTools.Field(typeof(HitResponse),name);
                            var type=field.FieldType;
                            field.SetValue(response,type.IsArray?System.Array.CreateInstance(type.GetElementType(),0):
                                System.Activator.CreateInstance(type,true));
                        }
                        var evt=new UnityEngine.Events.UnityEvent();
                        evt.AddListener(()=>reactions++);
                        HarmonyLib.AccessTools.Field(typeof(HitResponse),"OnHit").SetValue(response,evt);
                        if(mode=="owner")responder.SetActive(true);
                    }
                    if(mode=="return"||mode=="locked")
                    {
                        var damager=shot.AddComponent<DamageEnemies>();
                        damager.enabled=false;damager.damageDealt=1;
                        var projectile=shot.AddComponent<FireballProjectile>();
                        projectile.ExplosionChild=new GameObject("fixture impact");
                        projectile.ExplosionChild.transform.SetParent(shot.transform,false);
                        projectile.TrailParticles=projectile.AnticParticles=System.Array.Empty<ParticleSystem>();
                        projectile.IdleLifeTime=20; projectile.CanHitBackPause=mode=="return"?0:20;
                        projectile.HitBackSpeed=12; projectile.HitBackAngle=0;
                    }
                    if(mode=="clash")
                    {
                        shot.layer=(int)GlobalEnums.PhysLayers.ENEMY_ATTACK;
                        var incoming=shot.AddComponent<DamageHero>();
                        incoming.hazardType=GlobalEnums.HazardType.ENEMY;
                        incoming.canClashTink=true; incoming.noClashFreeze=true;
                        incoming.ClashEvents=new DamageHero.ClashEventsWrapper{
                            OnClashUp=new UnityEngine.Events.UnityEvent(),OnClashDown=new UnityEngine.Events.UnityEvent(),
                            OnClashLeft=new UnityEngine.Events.UnityEvent(),OnClashRight=new UnityEngine.Events.UnityEvent()};
                    }
                    shot.SetActive(true); Physics2D.SyncTransforms();
                    m.UseNativeAirDash();m.UseNativeAirDash();
                    m.SetVelocity(325,0);
                    yield return Steps(r,1,new PlayerInput{X=1});
                    bool parry=mode=="return"||mode=="clash"||mode=="compound";
                    Check((m.Action=="parry")==parry&&m.Dashes==(parry?1:0)&&
                        (mode!="return"||body.linearVelocity.x>0)&&shot.activeSelf&&reactions==(mode=="compound"?1:0),
                        "projectile "+mode+" action="+m.Action+" dash="+m.Dashes+" projectile vx="+body.linearVelocity.x+" reactions="+reactions);
                    Clear();
                }
            }
            finally { Clear(); pd.hasDoubleJump=two; pd.silk=oldSilk; r.TestNoFreeze=true; }
        }
        static IEnumerator DirectionalPogo(Runtime r)
        {
            var pd=r.Hero.playerData;
            bool two=pd.hasDoubleJump;
            pd.hasDoubleJump=true;
            var m=r.Motor;
            float u=r.BodyUnit;
            var start=new Vector2(-40,-32);
            GameObject? obj=null,wall=null;
            try
            {
                foreach(string mode in new[]{"spikes","blade","low ceiling","second hazard","moving target","flyer","flyer kill","locked","disabled","behind","reject down","not bounceable","normal prop","phase","stationary"})
                foreach(int y in new[]{-1,0,1})
                foreach(int x in new[]{-1,0,1})
                {
                    if(x==0&&y==0) continue;
                    bool enemy=mode=="flyer"||mode=="flyer kill"||mode=="phase"||mode=="stationary";
                    bool prop=mode=="moving target"||mode=="normal prop"||mode=="reject down";
                    bool launch=mode=="spikes"||mode=="blade"||mode=="moving target"||mode=="flyer"||mode=="flyer kill";
                    if(!launch&&(x!=1||y!=0)) continue;
                    bool constrained=mode=="low ceiling"||mode=="second hazard";
                    launch|=constrained;
                    yield return Place(r,start);
                    var center=r.Body.position+r.FeetOffset+Vector2.up*5.5f*u;
                    var aim=new Vector2(x,y).normalized;
                    var point=center+aim*13*u;
                    int hits=0;
                    HealthManager? hp=null;
                    int initial=mode=="flyer kill"?1:100;
                    if(enemy)
                    {
                        hp=CombatTarget(point,initial,u);
                        obj=hp.gameObject;
                        obj.GetComponent<BoxCollider2D>().size=Vector2.one*4*u;
                        var body=obj.AddComponent<Rigidbody2D>();
                        body.gravityScale=0;body.constraints=RigidbodyConstraints2D.FreezeAll;
                        if(mode!="stationary")obj.AddComponent<IdleBuzzing>().enabled=false;
                        hp.hasSpecialDeath=mode=="phase";
                    }
                    else
                    {
                        obj=Box(mode,point,Vector2.one*(4*u));
                        obj.SetActive(false);
                        obj.layer=prop?19:17;
                        var col=obj.GetComponent<BoxCollider2D>();
                        col.isTrigger=true;
                        if(prop)
                        {
                            col.enabled=false;
                            var leaf=Box("moving target child",point,Vector2.one*4*u);
                            leaf.transform.SetParent(obj.transform,true); leaf.layer=19;
                            leaf.GetComponent<BoxCollider2D>().isTrigger=true;
                            var response=obj.AddComponent<HitResponse>();
                            foreach(string name in new[]{"spawnFling","hitShake","OnCombo"})
                            {
                                var f=HarmonyLib.AccessTools.Field(typeof(HitResponse),name);
                                f.SetValue(response,f.FieldType.IsArray?System.Array.CreateInstance(f.FieldType.GetElementType(),0):System.Activator.CreateInstance(f.FieldType,true));
                            }
                            var evt=new UnityEngine.Events.UnityEvent();
                            evt.AddListener(()=>hits++);
                            HarmonyLib.AccessTools.Field(typeof(HitResponse),"OnHit").SetValue(response,evt);
                            HarmonyLib.AccessTools.Field(typeof(HitResponse),"sendHitLandedEvent").SetValue(response,mode!="normal prop");
                            HarmonyLib.AccessTools.Field(typeof(HitResponse),"ignoreDown").SetValue(response,mode=="reject down");
                            HarmonyLib.AccessTools.Field(typeof(HitResponse),"ignoreRight").SetValue(response,mode=="moving target");
                        }
                        else
                        {
                            if(mode=="blade")
                            {
                                col.enabled=false;
                                var blade=obj.AddComponent<CircleCollider2D>();
                                blade.isTrigger=true;blade.radius=2*u;
                            }
                            var hazard=obj.AddComponent<DamageHero>();
                            hazard.hazardType=mode=="blade"?GlobalEnums.HazardType.ENEMY:GlobalEnums.HazardType.SPIKES;
                            hazard.enabled=false;
                            var t=obj.AddComponent<TinkEffect>();
                            t.OnTinked=new UnityEngine.Events.UnityEvent();
                            t.OnTinkedDown=new UnityEngine.Events.UnityEvent();
                            t.OnTinkedHeavy=new UnityEngine.Events.UnityEvent();
                            t.IsActive=mode!="disabled";
                            if(mode=="not bounceable") obj.AddComponent<NonBouncer>();
                            if(mode=="locked") HarmonyLib.AccessTools.Field(typeof(TinkEffect),"directionMask").SetValue(t,3);
                            if(mode=="behind") wall=Box("solid",center+aim*8*u,new Vector2(u,20*u));
                            if(constrained)
                            {
                                wall=Box("overhead",center+Vector2.up*7*u,new Vector2(30*u,u));
                                if(mode=="second hazard")
                                {
                                    wall.layer=17;
                                    wall.GetComponent<BoxCollider2D>().isTrigger=true;
                                    wall.AddComponent<DamageHero>().hazardType=GlobalEnums.HazardType.SPIKES;
                                }
                            }
                        }
                        obj.SetActive(true);
                    }
                    Physics2D.SyncTransforms();
                    m.UseNativeAirDash();
                    yield return Steps(r,1,new PlayerInput{X=x,Y=y,DashPressed=true});
                    for(int tick=0;tick<15&&m.Dashing;tick++)yield return Steps(r,1,new PlayerInput{X=x,Y=y});
                    string label=mode+" "+x+","+y+" action="+m.Action+" v="+m.SpeedX+","+m.SpeedY+" charges="+m.Dashes;
                    bool safe=enemy||prop?m.SpeedX==x*225&&m.SpeedY==225:
                        Vector2.Dot(aim,new Vector2(m.SpeedX,m.SpeedY))<0;
                    Check(launch?m.Action=="pogo"&&safe&&m.Dashes==2:
                        (enemy?m.Action=="rebound"&&m.Dashes==1:m.Action!="pogo"&&m.Dashes==0),label);
                    if(enemy)Check(hp==null||hp.hp<initial,"native damage "+label);
                    if(constrained)Check(m.SpeedX<0&&Mathf.Abs(m.SpeedY)<.01f&&Hooks.Contact(r.Hero,wall!,GlobalEnums.HazardType.SPIKES),
                        "exit avoids overhead obstacle without granting immunity "+label);
                    if(prop)Check(hits==1,"single callback "+label+" hits="+hits);
                    if(!prop&&!enemy)
                    {
                        var type=mode=="blade"?GlobalEnums.HazardType.ENEMY:GlobalEnums.HazardType.SPIKES;
                        Check(Hooks.Contact(r.Hero,obj!,type)!=launch&&Hooks.Contact(r.Hero,r.Hero.gameObject,type)&&
                            Hooks.Contact(r.Hero,obj!,GlobalEnums.HazardType.ACID),"contact limited to accepted hazard "+label);
                    }
                    if(obj!=null){obj.SetActive(false); Object.Destroy(obj);}
                    if(wall!=null){wall.SetActive(false); Object.Destroy(wall);}
                }
            }
            finally
            {
                if(obj!=null) Object.Destroy(obj);
                if(wall!=null) Object.Destroy(wall);
                pd.hasDoubleJump=two;
            }
        }
        static IEnumerator Interactions(Runtime r)
        {
            var m=r.Motor;
            var start=new Vector2(-40,-32);
            float b=r.BodyUnit;
            var pd=r.Hero.playerData;
            bool two=pd.hasDoubleJump;
            pd.hasDoubleJump=false;
            var objects=new System.Collections.Generic.List<GameObject>();
            void Clear()
            {
                foreach(var item in objects) if(item!=null) { item.SetActive(false);Object.Destroy(item); }
                objects.Clear();
            }
            void Init(Component component,string field)
            {
                var info=HarmonyLib.AccessTools.Field(component.GetType(),field);
                var type=info.FieldType;
                info.SetValue(component,type.IsArray?System.Array.CreateInstance(type.GetElementType(),0):
                    System.Activator.CreateInstance(type,true));
            }
            try
            {
                foreach(string mode in new[]{"plain","solid","behind","disabled","wrong direction","parent","detector","fast","mixed","grass"})
                {
                    yield return Place(r,start);
                    Vector2 feet=r.Body.position+r.FeetOffset;
                    var box=Box("switch",feet+new Vector2((mode=="solid"?6:10)*b,5*b),new Vector2(2*b,14*b));
                    objects.Add(box); box.SetActive(false);
                    box.layer=mode=="solid"?8:mode=="detector"?31:19;
                    var collider=box.GetComponent<BoxCollider2D>();
                    collider.isTrigger=mode!="solid";
                    if(mode=="behind") objects.Add(Box("occluder",feet+new Vector2(6*b,5*b),new Vector2(b,30*b)));
                    if(mode=="parent")
                    {
                        var child=Box("child",box.transform.position,collider.size);
                        child.layer=19; child.transform.SetParent(box.transform,true);
                        child.GetComponent<BoxCollider2D>().isTrigger=true;
                        collider.enabled=false;
                    }
                    else if(mode!="solid")
                    {
                        var extra=box.AddComponent<BoxCollider2D>();
                        extra.size=collider.size; extra.isTrigger=true;
                    }
                    var response=box.AddComponent<HitResponse>();
                    foreach(string field in new[]{"spawnFling","hitShake","OnCombo","OnHit"}) Init(response,field);
                    var type=typeof(HitResponse);
                    HarmonyLib.AccessTools.Field(type,"allowedAttackTypes").SetValue(response,-1);
                    if(mode=="wrong direction")
                        HarmonyLib.AccessTools.Field(type,"ignoreRight").SetValue(response,true);
                    int calls=0;
                    var evt=new UnityEngine.Events.UnityEvent();
                    evt.AddListener(()=>calls++);
                    HarmonyLib.AccessTools.Field(type,"OnHit").SetValue(response,evt);
                    var tag=box.AddComponent<NeedleDetector>();
                    var grass=mode=="grass"?box.AddComponent<GrassWind>():null;
                    box.SetActive(true);
                    if(grass!=null)
                    {
                        // Its native tagged entry refreshes this deliberately stale cache.
                        HarmonyLib.AccessTools.Field(typeof(GrassWind),"dirty").SetValue(grass,true);
                        HarmonyLib.AccessTools.Field(typeof(GrassWind),"hasGrassBehaviour").SetValue(grass,true);
                    }
                    if(mode=="disabled") response.enabled=false;
                    HealthManager? foe=null;
                    if(mode=="mixed")
                    {
                        foe=CombatTarget(feet+new Vector2(16*b,5*b),100,b);
                        objects.Add(foe.gameObject);
                    }
                    Physics2D.SyncTransforms();
                    if(mode=="fast") m.SetVelocity(410,0);
                    yield return Steps(r,16,new PlayerInput{X=1,DashPressed=mode!="fast"});
                    bool rejected=mode=="behind"||mode=="disabled"||mode=="wrong direction"||mode=="detector";
                    Check(calls==(rejected?0:1)&&tag.enters==(mode=="detector"?1:0)&&tag.exits==tag.enters,
                        "environment "+mode+" hits="+calls+" enter="+tag.enters+" exit="+tag.exits);
                    if(grass!=null) Check(!(bool)HarmonyLib.AccessTools.Field(typeof(GrassWind),"hasGrassBehaviour").GetValue(grass),
                        "tagged needle reaches native GrassWind only");
                    if(foe!=null) Check(foe.hp==100-pd.nailDamage&&m.Dashes==1,"prop plus enemy deals one needle hit and refunds once hp="+foe.hp);
                    else Check(m.Dashes==(mode=="fast"?1:0),"no extra charge from "+mode+" dash="+m.Dashes);
                    Clear();
                }
                pd.hasDoubleJump=true;
                yield return Place(r,start);
                m.UseNativeAirDash();
                var plant=Box("bounce pod",r.Body.position+r.FeetOffset+Vector2.down*8*b,new Vector2(12*b,4*b));
                objects.Add(plant);
                plant.SetActive(false);plant.layer=19;
                plant.GetComponent<BoxCollider2D>().isTrigger=true;
                var pod=plant.AddComponent<BouncePod>();
                foreach(string name in new[]{"onInertHit","onBounceHit","onRecover","onBreak","onAppear","onEndWarning","onEnd","impactShake"}) Init(pod,name);
                HarmonyLib.AccessTools.Field(typeof(BouncePod),"startActive").SetValue(pod,true);
                HarmonyLib.AccessTools.Field(typeof(BouncePod),"disableReposition").SetValue(pod,true);
                int bounced=0;
                var bounce=new UnityEngine.Events.UnityEvent();
                bounce.AddListener(()=>bounced++);
                HarmonyLib.AccessTools.Field(typeof(BouncePod),"onBounceHit").SetValue(pod,bounce);
                plant.SetActive(true);Physics2D.SyncTransforms();
                yield return Steps(r,1,new PlayerInput{Y=-1,DashPressed=true});
                r.TestInput=new PlayerInput{Y=-1};
                float until=Time.realtimeSinceStartup+1;
                while(bounced==0&&Time.realtimeSinceStartup<until) yield return null;
                yield return new WaitForSeconds(.06f);
                Check(bounced==1&&r.LastAction!="pogo"&&m.Dashes==2,
                    "native pod bounce events="+bounced+" action="+r.LastAction+" dash="+m.Dashes+" vy="+r.Body.linearVelocity.y);
                Clear();
                yield return Place(r,start);
                m.UseNativeAirDash();m.UseNativeAirDash();
                r.Hero.ShroomBounce(); r.Update();
                Check(m.Dashes==2&&r.Hero.cState.shroomBouncing,"shroom launch restores both charges");
                yield return Place(r,start);
                m.UseNativeAirDash();m.UseNativeAirDash();
                r.Hero.RelinquishControl();
                Check(!r.Hero.Bounce(true)&&m.Dashes==0,"rejected bounce grants no charges");
                r.Hero.RegainControl();
                Check(r.Hero.Bounce(false)&&m.Dashes==0,"bounce without air reset preserves spent charges");
                r.Hero.cState.bouncing=false;
                Check(r.Hero.Bounce(true)&&m.Dashes==2,"bounce with air reset restores both charges");
                r.Hero.cState.bouncing=false;
                m.UseNativeAirDash();m.UseNativeAirDash();
                yield return Steps(r,1,default);
                r.Hero.ResetAirMoves();
                Check(m.Dashes==1,"plain reset still guarantees only one charge");
                r.Hero.BounceHigh();r.Update();
                Check(m.Dashes==2&&r.Hero.cState.bouncing,"high bounce tops up second charge");
                yield return Place(r,start);
                var balloonObj=Box("balloon",r.Body.position+r.FeetOffset+Vector2.down*8*b,new Vector2(12*b,4*b));
                objects.Add(balloonObj);
                balloonObj.SetActive(false);balloonObj.layer=19;
                balloonObj.GetComponent<BoxCollider2D>().isTrigger=true;
                var balloon=balloonObj.AddComponent<BounceBalloon>();
                foreach(string name in new[]{"sideHitShake","impactShake","bounceShake"}) Init(balloon,name);
                void Set(string key,object value)=>HarmonyLib.AccessTools.Field(typeof(BounceBalloon),key).SetValue(balloon,value);
                Set("isInflated",true);Set("heroBouncePos",Vector2.up*1.4f);
                Set("raiseVelocity",17f);Set("raiseDuration",.13f);
                var effects=new GameObject("test balloon effects");
                effects.transform.SetParent(balloonObj.transform,false);
                Set("bounceEffects",effects);
                int launches=0;
                balloon.OnBounce=new UnityEngine.Events.UnityEvent();
                balloon.OnBounce.AddListener(()=>launches++);
                balloonObj.SetActive(true);Physics2D.SyncTransforms();
                m.UseNativeAirDash();
                yield return Steps(r,1,new PlayerInput{Y=-1,DashPressed=true});
                r.TestInput=new PlayerInput{Y=-1};
                until=Time.realtimeSinceStartup+2;
                while(launches==0&&Time.realtimeSinceStartup<until) yield return null;
                Check(launches==1&&m.Dashes==2,"balloon launch count="+launches+" dash="+m.Dashes);
                yield return new WaitForSecondsRealtime(.45f);
                Check(m.Dashes==2&&r.Owned,"balloon returns control with two charges");
            }
            finally { Clear();pd.hasDoubleJump=two; }
        }
        static IEnumerator WallNeedles(Runtime r)
        {
            var h=r.Hero;var m=r.Motor;var pd=h.playerData;
            var input=Bridge.Input(h).inputActions;
            var start=new Vector2(-40,-32);
            float s=r.Scale;
            int silk=pd.silk;
            plugin.RequireAbilities.Value=true;
            var floor=Box("needle floor",start+r.FeetOffset+Vector2.down*12*s,new Vector2(800*s,4*s));
            try
            {
                foreach(int side in new[]{1,-1})
                foreach(string mode in new[]{"grip","climb","toward","short","air","silk","impact"})
                {
                    bool skill=mode=="silk",impact=mode=="impact",close=mode=="short";
                    bool air=mode=="air"||impact;
                    string label=mode+" side="+side;
                    var machine=skill?h.silkSpecialFSM:h.harpoonDashFSM;
                    var wall=Box("needle wall",start+r.FeetOffset+new Vector2(side*(4*r.BodyUnit+2.65f*s),0),new Vector2(4*s,300*s));
                    var other=Box("needle target",start+r.FeetOffset-Vector2.right*side*5,new Vector2(4*s,300*s));
                    try
                    {
                        other.SetActive(close);wall.SetActive(!air||impact);
                        yield return Place(r,start);
                        var grip=new PlayerInput{X=side,Y=mode=="grip"?0:1,GrabHeld=true};
                        if(air)
                        {
                            if(side>0) h.FaceRight(); else h.FaceLeft();
                            m.Reset(m.X,m.Y,0,0,side);
                        }
                        else yield return Steps(r,20,grip);
                        m.UseNativeAirDash();
                        h.AddSilk(pd.CurrentSilkMax,false);
                        int before=pd.silk,releases=r.TestReleases;
                        Check((air?m.State==PlayerMotion.Normal:m.State==PlayerMotion.Climb)&&
                            (mode!="climb"||m.SpeedY>0)&&m.Dashes==1&&h.cState.facingRight==(side>0),"needle setup "+label);
                        if(skill) h.silkSpecialFSM.SendEvent("NEEDLE THROW");
                        else if(mode=="toward") ActionSample(r,input.SuperDash,true,false,input.Attack,side>0?input.Right:input.Left);
                        else if(air) ActionSample(r,input.SuperDash,true,false);
                        else ActionSample(r,input.SuperDash,true,false,input.Attack);
                        // No horizontal input before landing, even at point-blank range.
                        r.TestInput=new PlayerInput{GrabHeld=mode=="grip"||mode=="climb"};
                        bool shot=false,thunk=false,visible=false,safe=true;
                        float vx=0;
                        float until=Time.realtimeSinceStartup+2.5f;
                        while(Time.realtimeSinceStartup<until)
                        {
                            var phase=machine.ActiveStateName;
                            if(phase=="Throw"||phase=="Needle Return")
                            {
                                shot=true;
                                safe&=h.cState.facingRight==(air?side>0:side<0);
                                if(!visible) visible=r.ShowResources&&GameObject.Find("Summit orb trim")!=null;
                            }
                            if(phase=="Dash"&&vx==0)vx=r.Body.linearVelocity.x;
                            if(phase=="Needle Thunk Return")thunk=true;
                            if(r.Owned&&m.Grounded&&phase=="Idle") break;
                            yield return null;
                        }
                        Check(shot&&safe&&!thunk&&(skill||vx*side*(air?1:-1)>0),
                            "needle launch "+label+" vx="+vx+" thunk="+thunk);
                        Check(air||visible,"needle HUD during wall throw "+label+" visible="+visible);
                        Check(before-pd.silk==(skill?pd.SilkSkillCost:1)&&r.TestReleases==releases+1,
                            "single native cast "+label+" silk="+(before-pd.silk)+" releases="+(r.TestReleases-releases));
                        float dx=r.Body.position.x-start.x;
                        Check(Runtime.Enabled&&r.Owned&&r.Eligible&&m.Grounded&&!m.Overlapping(r.World)&&
                              m.Dashes==2&&!h.cState.wallSliding&&!r.Flight.WallNeedle&&(!close||dx*side<-2&&dx*side>-5)&&
                              (!impact||Mathf.Abs(dx)<.25f),
                            "needle return "+label+" own="+r.Owned+" route="+r.Route+" dx="+dx+" grounded="+h.cState.onGround+" dash="+m.Dashes);
                        if(!r.Owned)yield break;
                        yield return Steps(r,1,new PlayerInput{DashPressed=true,Y=1});
                        Check(m.DashStarted&&m.Dashes==1,"needle restart without horizontal input "+label);
                        yield return new WaitForSecondsRealtime(.45f);
                    }
                    finally
                    {
                        wall.SetActive(false);other.SetActive(false);
                        Object.Destroy(wall);Object.Destroy(other);
                    }
                }
            }
            finally {floor.SetActive(false);Object.Destroy(floor);pd.silk=silk;}
        }
        static IEnumerator ToolChecks(Runtime r)
        {
            var h=r.Hero;var m=r.Motor;var pd=h.playerData;
            var crest=ToolItemManager.GetCrestByName(SummitCrest.Id);
            var original=crest.SaveData;
            var savedSlots=new System.Collections.Generic.List<ToolCrestsData.SlotData>(original.Slots);
            int silk=pd.silk,hp=pd.health;
            var pin=ToolItemManager.GetToolByName("Straight Pin");
            var tri=ToolItemManager.GetToolByName("Tri Pin");
            var spear=ToolItemManager.GetToolByName("Silk Spear");
            var pinData=pin.SavedData;var triData=tri.SavedData;
            var input=Bridge.Input(h).inputActions;
            var bind=PlayMakerFSM.FindFsmOnGameObject(h.gameObject,"Bind");
            var start=new Vector2(-40,-32);
            var s=r.Scale;
            void Equip(ToolItem red)
            {
                var equipment=new System.Collections.Generic.List<string>();
                foreach(var slot in crest.Slots)
                    equipment.Add(slot.Type==ToolItemType.Skill?spear.name:slot.Type==ToolItemType.Red?red.name:"");
                ToolItemManager.SetEquippedTools(SummitCrest.Id,equipment);
                ToolItemManager.SendEquippedChangedEvent(true);
            }
            try
            {
                plugin.RequireAbilities.Value=true;
                foreach(int side in new[]{1,-1})
                {
                    var wall=Box("tool wall",start+r.FeetOffset+new Vector2(side*(4*r.BodyUnit+2.65f*s),0),new Vector2(4*s,280*s));
                    try
                    {
                        var grip=new PlayerInput{GrabHeld=true,X=side};
                        foreach(string mode in new[]{"throw","tri","silk","down","bind","empty","dry","air","cancel bind","cancel silk","blue bind","pink silk"})
                        {
                            bool cancel=mode.StartsWith("cancel ");
                            bool air=mode=="air",heal=mode.EndsWith("bind"),reject=mode=="dry"||mode=="empty";
                            bool projectile=mode=="throw"||mode=="tri"||air;
                            string label=mode+" side="+side;
                            var red=mode=="tri"?tri:pin;
                            var data=red.SavedData;
                            data.AmountLeft=mode=="empty"?0:4;
                            red.SavedData=data;
                            Equip(red);
                            wall.SetActive(!air);
                            yield return Place(r,start);
                            yield return Steps(r,10,air?new PlayerInput{X=side}:grip);
                            int charges=mode=="blue bind"?0:mode=="pink silk"?2:1;
                            for(int i=charges;i<2;i++) m.UseNativeAirDash();
                            pd.health=pd.maxHealth-3;
                            if(mode=="dry") pd.silk=0;
                            else h.AddSilk(pd.CurrentSilkMax,false);
                            int before=pd.silk,ammo=red.SavedData.AmountLeft,releases=r.TestReleases;
                            float stamina=m.Stamina;
                            Check(m.State==(air?PlayerMotion.Normal:PlayerMotion.Climb)&&h.cState.facingRight==(side>0)&&
                                h.CanThrowTool(false)&&m.Dashes==charges&&!h.cState.wallSliding,"tool setup "+label);
                            if(heal)
                            {
                                // Kinematic contact can precede Unity's wall collision callback.
                                h.cState.touchingWall=false;
                                bind.SendEvent("BUTTON DOWN");
                            }
                            else if(projectile||mode=="empty") ActionSample(r,input.QuickCast,true,false,input.Up);
                            else if(mode=="down") ActionSample(r,input.QuickCast,true,false,input.Down);
                            else ActionSample(r,input.QuickCast,true,false);
                            Check(!h.cState.wallSliding,"no leaked native slide "+label);
                            if(projectile)
                            {
                                int count=0;bool outward=true;
                                float dx=0,vx=0;
                                foreach(var tool in Resources.FindObjectsOfTypeAll<ToolPin>())
                                {
                                    if(!tool.isActiveAndEnabled||Vector2.Distance(tool.transform.position,r.Body.position)>=5)continue;
                                    count++;
                                    dx=tool.transform.position.x-r.Body.position.x;
                                    vx=tool.rigidBody.linearVelocity.x;
                                    outward&=(air?side:-side)*vx>0;
                                }
                                Check(count==(mode=="tri"?3:1)&&outward&&(mode!="throw"||dx*side<0)&&
                                      h.cState.isToolThrowing&&m.Dashes==1&&h.cState.facingRight==(side>0),
                                    "tool shot "+label+" count="+count+" dx="+dx+" vx="+vx);
                                r.TestInput=air?default:grip;
                            }
                            else if(!reject)
                            {
                                Check(!r.Eligible&&h.cState.facingRight==(side<0)&&r.Body.linearVelocity.x*side<0,
                                    "native exit "+label+" v="+r.Body.linearVelocity);
                                r.TestInput=default;
                            }
                            float until=Time.realtimeSinceStartup+3;
                            yield return new WaitForSecondsRealtime(.08f);
                            if(charges!=1)
                            {
                                var material=r.Pose.CurrentRenderer.sharedMaterial;
                                Check(!r.Owned&&m.Dashes==charges&&r.ShowResources&&material.IsKeywordEnabled("CAN_HUESHIFT")&&
                                    (charges==0?material.GetFloat("_HueShift")>0:material.GetFloat("_HueShift")<0),
                                    "active native animation retains cloak color "+label+" clip="+h.AnimCtrl.animator.CurrentClip?.name);
                            }
                            if(cancel)
                            {
                                var fsm=heal?bind:h.silkSpecialFSM;
                                Check(!r.Owned&&fsm.ActiveStateName!="Idle","interrupt during active move "+label);
                                // A bare FSM CANCEL only hands off to another move. Exercise
                                // the complete damage, recoil and recovery sequence instead.
                                h.TakeDamage(wall,side>0?GlobalEnums.CollisionSide.right:GlobalEnums.CollisionSide.left,
                                    1,GlobalEnums.HazardType.ENEMY);
                            }
                            if(projectile)
                            {
                                var clip=h.AnimCtrl.animator.CurrentClip?.name;
                                Check((clip=="ToolThrow Wall")==!air&&!h.cState.wallSliding,"throw pose "+label+" "+clip);
                            }
                            while((!r.Owned||!r.Eligible||h.cState.isToolThrowing||bind.ActiveStateName!="Idle"||
                                h.silkSpecialFSM.ActiveStateName!="Idle")&&Time.realtimeSinceStartup<until)yield return null;
                            int used=ammo-red.SavedData.AmountLeft;
                            int cost=before-pd.silk;
                            bool native=!projectile&&!reject;
                            int expected=heal?9:native?pd.SilkSkillCost:0;
                            Check(r.Owned&&r.Eligible&&r.TestReleases-releases==(native?1:0)&&
                                m.Dashes==charges&&!h.cState.wallSliding&&!h.cState.isToolThrowing&&!h.cState.isBinding&&!h.cState.casting&&
                                bind.ActiveStateName=="Idle"&&h.silkSpecialFSM.ActiveStateName=="Idle"&&
                                (native?Mathf.Abs(m.Stamina-stamina)<.01f:air||m.State==PlayerMotion.Climb),
                                "control restored "+label+" route="+r.Route+" move="+h.silkSpecialFSM.ActiveStateName+
                                " bind="+bind.ActiveStateName+" releases="+(r.TestReleases-releases)+" dash="+m.Dashes+" state="+m.State);
                            Check(used==(projectile?1:0)&&(cost==expected||cancel&&cost==0)&&
                                pd.health==pd.maxHealth-(cancel?4:heal?0:3),
                                (heal?"bind result ":native?"skill cast ":"tool cost ")+label+" silk="+cost+" ammo="+used+" hp="+pd.health);
                            if(!r.Eligible)yield break;
                            yield return Steps(r,1,new PlayerInput{X=-side,DashPressed=true});
                            Check(m.DashStarted==(charges>0)&&m.Dashes==System.Math.Max(0,charges-1),"dash after "+label);
                            yield return new WaitForSecondsRealtime(cancel?1.8f:.6f);
                        }
                    }
                    finally {wall.SetActive(false);Object.Destroy(wall);}
                }
            }
            finally
            {
                original.Slots=savedSlots;crest.SaveData=original;
                pin.SavedData=pinData;tri.SavedData=triData;pd.silk=silk;pd.health=hp;
                ToolItemManager.SendEquippedChangedEvent(true);
            }
        }
        static IEnumerator WallGates(Runtime r)
        {
            var m=r.Motor;
            var start=new Vector2(-40,-32);
            float s=r.Scale;
            foreach(int side in new[]{1,-1})
            {
                var objects=new System.Collections.Generic.List<GameObject>();
                var grip=new PlayerInput{X=side,Y=1,GrabHeld=true};
                var jump=new PlayerInput{JumpPressed=true,JumpHeld=true,GrabHeld=true};
                float face=start.x+r.FeetOffset.x+side*(4*r.BodyUnit+.65f*s);
                float bottom=start.y+r.FeetOffset.y;
                GameObject Edge(float low,float high,float offset=0)
                {
                    var obj=new GameObject("Summit wall boundary");
                    objects.Add(obj);obj.layer=8;
                    obj.transform.position=new Vector2(face+side*offset*s,bottom);
                    obj.AddComponent<EdgeCollider2D>().points=new[]{Vector2.up*low*s,Vector2.up*high*s};
                    Physics2D.SyncTransforms();
                    return obj;
                }
                try
                {
                    var edge=Edge(-130,140);
                    var marker=edge.AddComponent<NonSlider>();
                    marker.IsActive=false;
                    yield return Place(r,start);
                    yield return Steps(r,16,grip);
                    Check(m.State==PlayerMotion.Climb&&m.SpeedY>0,"wall gate inactive permits climbing "+side);
                    float y=m.Y,stamina=m.Stamina;
                    marker.IsActive=true;
                    yield return Steps(r,1,grip);
                    Check(m.State==PlayerMotion.Normal&&m.Y<=y&&m.SpeedY<=0&&m.Stamina==stamina,
                        "wall release stops ascent immediately "+side+" rise="+(m.Y-y));
                    yield return Steps(r,7,grip);
                    Check(m.State==PlayerMotion.Normal&&m.Y<y&&m.SpeedY<-60&&m.Stamina==stamina,
                        "wall release no regrab or slide after eight ticks "+side+" rise="+(m.Y-y));
                    marker.IsActive=false;
                    yield return Steps(r,1,grip);
                    Check(m.State==PlayerMotion.Climb,"wall gate reopens under held input "+side);
                    marker.IsActive=true;
                    yield return Steps(r,1,jump);
                    Check(!m.Jumped&&m.State==PlayerMotion.Normal&&m.SpeedY<=0,"wall gate denies buffered climb jump "+side);
                    yield return Place(r,start);
                    yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
                    Check(!m.Jumped&&m.SpeedY<=0,"wall gate denies fresh kick "+side);
                    yield return Place(r,start);
                    yield return Steps(r,5,new PlayerInput{Y=1,DashPressed=true});
                    yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
                    Check(!m.Jumped&&m.Dashing&&m.SpeedX==0,"wall gate denies upward dash wallbounce "+side);
                    marker.IsActive=false;
                    yield return Place(r,start);
                    yield return Steps(r,12,grip);
                    marker.IsActive=true;
                    yield return Steps(r,5,new PlayerInput{DashPressed=true});
                    Check(m.Dashing&&m.SpeedX==-240*side,"wall gate preserves outward neutral dash "+side);
                    marker.IsActive=false;
                    var back=Edge(-130,140,1);
                    back.AddComponent<NonSlider>();
                    yield return Place(r,start);
                    yield return Steps(r,12,grip);
                    Check(m.State==PlayerMotion.Climb&&m.SpeedY>0,"wall gate ignores blocked surface behind ordinary wall "+side);
                    back.SetActive(false);
                    edge.SetActive(false);
                    float seam=m.Height+14;
                    Edge(-130,seam);
                    Edge(seam,140).AddComponent<NonSlider>();
                    yield return Place(r,start);
                    float top=(bottom/s)+seam;
                    int grabs=0;bool hop=false;
                    for(int i=0;i<42;i++)
                    {
                        yield return Steps(r,1,grip);
                        if(m.Action=="grab") grabs++;
                        hop|=m.Action=="climb-hop";
                    }
                    float overlap=m.Y+m.Height-top;
                    Check(grabs==1&&m.State==PlayerMotion.Climb&&!hop&&overlap>=-1&&overlap<.5f&&m.SpeedY==0,
                        "wall seam stable below boundary "+side+" overlap="+overlap+" grabs="+grabs);
                    yield return Steps(r,1,jump);
                    Check(m.Jumped&&m.Action=="climb-jump","wall seam ordinary grip can jump away "+side);
                    yield return Place(r,start+Vector2.up*(seam+4)*s);
                    bool free=true;
                    for(int i=0;i<32;i++)
                    {
                        yield return Steps(r,1,grip);
                        if(m.State==PlayerMotion.Climb) break;
                        free&=m.SpeedY<0;
                    }
                    Check(free&&m.State==PlayerMotion.Climb&&m.Y+m.Height<=top+.5f,
                        "wall seam falling back to ordinary grip "+side+" overlap="+(m.Y+m.Height-top));
                }
                finally { foreach(var obj in objects) { obj.SetActive(false);Object.Destroy(obj); } }
            }
        }
        static IEnumerator Cocoons(Runtime r)
        {
            var m=r.Motor;var pd=r.Hero.playerData;
            var prefab=GameManager.instance.sm.heroCorpsePrefab;
            var start=new Vector2(-40,-32);
            var scene=pd.HeroCorpseScene;var guid=pd.HeroCorpseMarkerGuid;var type=pd.HeroCorpseType;
            int pool=pd.HeroCorpseMoneyPool,geo=pd.geo,silk=pd.silk;
            bool broken=pd.IsSilkSpoolBroken;
            pd.hasDoubleJump=true;
            try
            {
                int index=0;
                foreach(var aim in new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down,
                    new Vector2(1,1),new Vector2(-1,1),new Vector2(1,-1),new Vector2(-1,-1),Vector2.zero})
                {
                    yield return Place(r,start);
                    bool reject=aim==Vector2.zero;
                    var dir=reject?Vector2.right:aim.normalized;
                    pd.HeroCorpseType=(GlobalEnums.HeroDeathCocoonTypes)(index++%4);
                    int lost=aim==new Vector2(1,1)?0:17;
                    pd.HeroCorpseMoneyPool=lost;pd.HeroCorpseScene=GameManager.instance.GetSceneNameString();
                    // CocoonBroken repairs only upgraded spools (capacity > 9).
                    // A starting save cannot break the base nine silk slots.
                    bool damagedSpool=pd.silkMax>9;
                    pd.IsSilkSpoolBroken=damagedSpool;pd.silk=0;
                    int money=pd.geo;
                    var obj=Object.Instantiate(prefab,start,Quaternion.identity);
                    try
                    {
                        obj.GetComponent<RepositionFromWalls>().enabled=false;
                        var fsm=obj.GetComponent<PlayMakerFSM>();
                        float until=Time.realtimeSinceStartup+2;
                        while(fsm.ActiveStateName!="Init"&&Time.realtimeSinceStartup<until)yield return null;
                        var col=obj.GetComponent<BoxCollider2D>();
                        Check(fsm.ActiveStateName=="Init"&&col.isActiveAndEnabled,"cocoon ready "+pd.HeroCorpseType+" "+fsm.ActiveStateName);
                        if(reject) HarmonyLib.AccessTools.Field(typeof(HitResponse),"ignoreRight").SetValue(obj.GetComponent<HitResponse>(),true);
                        var center=r.Body.position+r.FeetOffset+Vector2.up*m.Height*.5f*r.Scale;
                        obj.transform.position+=(Vector3)(center+dir*(8*r.BodyUnit)-(Vector2)col.bounds.center);
                        Physics2D.SyncTransforms();
                        m.UseNativeAirDash();
                        var input=new PlayerInput{X=System.Math.Sign(dir.x),Y=System.Math.Sign(dir.y),DashPressed=true};
                        yield return Steps(r,1,input);
                        input.DashPressed=false;
                        for(int i=0;i<16&&m.Dashing;i++) yield return Steps(r,1,input);
                        var v=new Vector2(m.SpeedX,m.SpeedY);
                        string detail="cocoon aim="+aim+" v="+v+" dash="+m.Dashes+" action="+m.Action+
                            " active="+obj.activeSelf+" silk="+pd.silk+" capacity="+pd.silkMax+" broken="+pd.IsSilkSpoolBroken;
                        if(reject)
                        {
                            Check(m.Dashes==0&&pd.HeroCorpseMoneyPool==lost&&pd.geo==money&&obj.activeSelf&&
                                  pd.IsSilkSpoolBroken==damagedSpool&&pd.silk==0,"rejected "+detail);
                            continue;
                        }
                        Check(r.Owned&&m.Action=="spring"&&m.Dashes==2&&(v+dir*m.PogoSpeed).magnitude<.01f,detail);
                        Check(string.IsNullOrEmpty(pd.HeroCorpseScene)&&pd.HeroCorpseMoneyPool==0&&
                              pd.silk==9&&!pd.IsSilkSpoolBroken,"native recovery "+aim);
                        // CurrencyManager queues the return for its next update.
                        yield return Steps(r,3,default);
                        Check(r.Owned&&!m.Dashing&&m.Dashes==2&&pd.geo==money+lost&&pd.silk==9,
                            "single payout "+aim+" geo="+(pd.geo-money));
                        yield return Steps(r,1,new PlayerInput{DashPressed=true,X=1});
                        Check(m.DashStarted&&m.Dashes==1,"redash after cocoon "+aim);
                    }
                    finally { if(obj!=null){obj.SetActive(false);Object.Destroy(obj);} }
                }
            }
            finally
            {
                pd.HeroCorpseScene=scene;pd.HeroCorpseMarkerGuid=guid;pd.HeroCorpseType=type;
                pd.HeroCorpseMoneyPool=pool;pd.geo=geo;pd.silk=silk;pd.IsSilkSpoolBroken=broken;
            }
        }
        static IEnumerator DirectionalSprings(Runtime r)
        {
            var m=r.Motor;
            var start=new Vector2(-40,-32);
            float b=r.BodyUnit;
            var pd=r.Hero.playerData;
            pd.hasDoubleJump=true;
            void Set(Component component,string field,object value) =>
                HarmonyLib.AccessTools.Field(component.GetType(),field).SetValue(component,value);
            void Init(Component component,string field)
            {
                var info=HarmonyLib.AccessTools.Field(component.GetType(),field);
                info.SetValue(component,System.Activator.CreateInstance(info.FieldType,true));
            }
            float nativeRise=0;
            foreach(string kind in new[]{"pod","balloon","shroom"})
            foreach(string mode in new[]{"bounce","buffer","late","reverse","miss","close","wallbounce",
                "wallMiss","farWave","farWall","farMiss","farWallMiss","redash"})
            foreach(var aim in new[]{Vector2.down,Vector2.right,Vector2.left,Vector2.up,new Vector2(1,1),new Vector2(-1,1),
                new Vector2(1,-1),new Vector2(-1,-1),Vector2.zero})
            {
                bool wall=mode is "wallbounce" or "wallMiss" or "farWall" or "farWallMiss";
                bool far=mode.StartsWith("far");
                bool miss=mode is "miss" or "wallMiss" or "farMiss" or "farWallMiss";
                if(wall&&aim!=Vector2.up) continue;
                if(mode!="bounce"&&!wall&&aim.x==0) continue;
                r.TestNoFreeze=mode!="close"&&mode!="late"&&!wall;
                yield return Place(r,start);
                bool off=aim==Vector2.zero;
                var dir=off?Vector2.right:aim.normalized;
                // Aim the dash front at the near edge, two body units
                // below the centre on a straight upward approach.
                float distance=far&&wall?10*b+34*r.Scale:(mode=="close"?2:8)*b+(far?25*r.Scale:0);
                var obj=Box("spring "+kind,r.Body.position+r.FeetOffset+Vector2.up*5.5f*b+dir*distance,Vector2.one*4*b);
                try
                {
                    obj.SetActive(false);obj.layer=19;
                    obj.GetComponent<BoxCollider2D>().isTrigger=true;
                    int launches=0;
                    var evt=new UnityEngine.Events.UnityEvent();
                    evt.AddListener(()=>launches++);
                    if(kind=="pod")
                    {
                        var pod=obj.AddComponent<BouncePod>();
                        foreach(string field in new[]{"onInertHit","onRecover","onBreak","onAppear","onEndWarning","onEnd","impactShake"})Init(pod,field);
                        Set(pod,"startActive",!off); Set(pod,"disableReposition",true); Set(pod,"onBounceHit",evt);
                    }
                    else if(kind=="balloon")
                    {
                        var balloon=obj.AddComponent<BounceBalloon>();
                        foreach(string field in new[]{"sideHitShake","impactShake","bounceShake"}) Init(balloon,field);
                        Set(balloon,"isInflated",!off);Set(balloon,"heroBouncePos",Vector2.up*1.4f);
                        Set(balloon,"raiseVelocity",17f);Set(balloon,"raiseDuration",.13f);
                        var effects=new GameObject("test effects");
                        effects.transform.SetParent(obj.transform,false);
                        Set(balloon,"bounceEffects",effects);
                        balloon.OnBounce=evt;
                    }
                    else obj.AddComponent<BounceShroom>().active=false;
                    obj.SetActive(true);Physics2D.SyncTransforms();
                    yield return null; // Start without a mushroom renderer or particle prefab.
                    if(kind=="shroom")obj.GetComponent<BounceShroom>().active=!off;
                    m.UseNativeAirDash();
                    var input=new PlayerInput{X=System.Math.Sign(dir.x),Y=System.Math.Sign(dir.y),DashPressed=true};
                    yield return Steps(r,1,input);
                    if(mode!="bounce")
                    {
                        input.DashPressed=false;
                        input.JumpHeld=true;
                        input.JumpPressed=mode=="buffer"||mode=="close";
                        yield return Steps(r,1,input);
                        input.JumpPressed=false;
                        int travel=0;
                        for(int i=0;i<14&&m.Dashing;i++)
                        {
                            if(!m.WaitingForAim) travel++;
                            yield return Steps(r,1,input);
                        }
                        int delay=wall?(far?8:16):(far?6:10);
                        if(miss) delay++;
                        if(mode=="reverse"||mode=="redash") delay=3;
                        string label="fruit "+kind+" "+aim+" "+mode+" travel="+travel;
                        Check(far?travel>=(wall?8:4)&&travel<=9:travel==0,label+" contact timing");
                        int exit=(int)aim.x;
                        if(mode!="buffer"&&mode!="close")
                        {
                            label+=" tick="+delay;
                            Check(m.Action=="spring"&&m.Dashes==2&&m.SpringJumpPending,label+" held jump keeps high bounce");
                            yield return Steps(r,delay-1,input);
                            if(mode=="redash")
                            {
                                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                                Check(m.DashStarted&&!m.SpringJumpPending&&m.Dashes==1,label+" cancels jump window");
                                continue;
                            }
                            if(mode=="reverse") {input.X=-input.X;exit=-exit;}
                            if(wall) input.X=-1;
                            input.JumpPressed=true;
                            yield return Steps(r,1,input);
                        }
                        if(miss)
                        {
                            Check(!m.Jumped&&!m.SpringJumpPending&&m.SpeedY>0&&m.Dashes==2,label+" late press keeps rise");
                            continue;
                        }
                        if(wall)
                        {
                            Check(r.Owned&&m.Jumped&&m.Action=="wallbounce"&&m.SpeedX==-170&&m.SpeedY==160&&m.Dashes==2,
                                  label+" kicks left with full charges");
                            yield return Steps(r,1,new PlayerInput{X=-1,JumpHeld=true});
                            Check(!m.Jumped&&Mathf.Abs(m.SpeedY-160*m.HeldJumpScale)<.01f,label+" sustained rise");
                            continue;
                        }
                        bool horizontal=aim.y==0;
                        float launchY=horizontal?105:52.5f;
                        Check(r.Owned&&m.Jumped&&m.Action==(horizontal?"super":"hyper")&&
                              m.SpeedX==(horizontal?260:325)*exit&&m.SpeedY==launchY&&
                              m.Dashes==2&&m.CanStrike&&!m.Dashing&&launches==0,
                              label+" launch vx="+m.SpeedX+" vy="+m.SpeedY+" dash="+m.Dashes+" action="+m.Action);
                        float at=m.X;
                        yield return Steps(r,4,new PlayerInput{X=exit,JumpHeld=true});
                        Check(r.Owned&&m.CanStrike&&exit*(m.X-at)>(horizontal?15:18)&&m.SpeedY==launchY&&m.Dashes==2&&
                              !m.Jumped&&launches==0,label+" no second hit");
                        yield return Steps(r,1,new PlayerInput{Y=1,DashPressed=true});
                        Check(m.DashStarted&&m.Dashes==1,label+" next dash spends one");
                        continue;
                    }
                    input.DashPressed=false;r.TestInput=input;
                    float until=Time.realtimeSinceStartup+1;
                    while(r.Owned&&m.Dashing&&Time.realtimeSinceStartup<until)yield return null;
                    bool down=aim==Vector2.down;
                    var contact=r.Body.position;
                    if(down)
                    {
                        until=Time.realtimeSinceStartup+.6f;
                        while(r.Body.linearVelocity.y<=0&&Time.realtimeSinceStartup<until)yield return null;
                    }
                    var velocity=down?r.Body.linearVelocity/r.Scale:new Vector2(m.SpeedX,m.SpeedY);
                    string details="spring "+kind+" aim="+aim+" v="+velocity+" dash="+m.Dashes+" events="+launches;
                    float side=aim.x;
                    bool ok=off?m.Dashes==0&&launches==0:
                        down?m.Dashes==2&&velocity.y>0&&(kind=="shroom"?r.Hero.cState.shroomBouncing:launches==1):
                        r.Owned&&m.Action=="spring"&&m.Dashes==2&&launches==0&&velocity.y>0&&
                        Mathf.Abs(velocity.x-side*m.PogoSpeed)<.01f;
                    Check(ok,details);
                    if(!off)
                    {
                        r.TestInput=default(PlayerInput);
                        var high=contact;
                        float limit=Time.time+.85f;
                        while(Time.time<limit)
                        {
                            var pos=r.Body.position;
                            if(pos.y>high.y) high=pos;
                            if(r.Owned&&m.SpeedY<0&&pos.y<high.y-r.Scale*2) break;
                            yield return null;
                        }
                        float rise=(high.y-contact.y)/r.Scale,travel=(high.x-contact.x)/r.Scale;
                        if(down) nativeRise=rise;
                        Check(nativeRise>30&&rise>=nativeRise-1&&rise<=nativeRise+5&&
                            (side==0?Mathf.Abs(travel)<1:side*travel>=40),
                            "apex "+kind+" aim="+aim+" rise="+rise+" travel="+travel+" native="+nativeRise);
                    }
                    if(down)
                    {
                        yield return new WaitForSecondsRealtime(.55f);
                        Check(m.Dashes==2&&r.Owned&&launches==(kind=="shroom"?0:1),"native bounce released once "+kind);
                    }
                    else if(!off)
                    {
                        yield return Steps(r,2,default);
                        Check(r.Owned&&launches==0&&m.Dashes==2&&!m.Dashing,"no delayed second launch "+kind+" "+aim);
                    }
                }
                finally { if(obj!=null){obj.SetActive(false);Object.Destroy(obj);} }
            }
        }
        static IEnumerator RingDashes(Runtime r)
        {
            var h=r.Hero;var m=r.Motor;var pd=h.playerData;
            plugin.RequireAbilities.Value=true;
            Check(pd.hasDash,"ring dash fixture has unlocked dash");
            if(!pd.hasDash)yield break;
            var f=h.harpoonDashFSM;
            var actions=Bridge.Input(h).inputActions;
            var start=new Vector2(-40,-32);
            int silk=pd.silk;
            var hook=Box("dash ring",start+Vector2.right*6,new Vector2(1.5f,1.8f));
            hook.tag="Harpoon Ring";hook.layer=19;hook.GetComponent<BoxCollider2D>().isTrigger=true;
            try
            {
                foreach(var mode in new[]{"right","left","up","down","up right","up left","down right","down left",
                    "neutral","redirect","catch","window","turn","look up","look down","single","blocked","empty"})
                {
                    pd.hasDoubleJump=mode!="single";
                    yield return Place(r,start);
                    h.AddSilk(pd.CurrentSilkMax,false);h.FaceRight();
                    m.UseNativeAirDash();m.UseNativeAirDash();
                    f.SendEvent("DO MOVE");
                    float deadline=Time.realtimeSinceStartup+3;
                    string grip=mode=="catch"?"Ring Grab":mode=="window"?"Jump Cancel Window":"Ring Grabbing";
                    while(f.ActiveStateName!=grip&&Time.realtimeSinceStartup<deadline) yield return null;
                    if(mode=="turn"||mode.StartsWith("look "))
                    {
                        grip=mode=="turn"?"Ring Turn":mode=="look up"?"Look Up":"Look Down";
                        f.SendEvent(mode.ToUpperInvariant());
                    }
                    int capacity=pd.hasDoubleJump?2:1;
                    Check(f.ActiveStateName==grip&&m.Dashes==capacity,"dash grip "+mode+" phase="+f.ActiveStateName+" charges="+m.Dashes);
                    if(f.ActiveStateName!=grip)yield break;
                    float y=r.Body.position.y;
                    int cost=pd.silk;
                    int x=mode.Contains("left")?-1:mode.Contains("right")?1:0;
                    int vertical=mode.Contains("up")?1:mode.Contains("down")?-1:0;
                    if(x==0&&vertical==0&&mode!="neutral") x=1;
                    var aim=new System.Collections.Generic.List<InControl.PlayerAction>();
                    if(x!=0)aim.Add(x<0?actions.Left:actions.Right);
                    if(vertical!=0)aim.Add(vertical<0?actions.Down:actions.Up);
                    bool blocked=h.cState.preventDash;
                    if(mode=="blocked") h.cState.preventDash=true;
                    if(mode=="empty") {m.UseNativeAirDash();m.UseNativeAirDash();}
                    int before=m.Dashes;
                    int facing=h.cState.facingRight?1:-1;
                    if(mode=="right")
                    {
                        ActionSample(r,actions.Dash,true,true,actions.Right);
                        Check(f.ActiveStateName==grip&&!r.Flight.Exiting&&m.Dashes==before,"held dash stays attached");
                    }
                    r.TestNoFreeze=mode!="redirect";
                    ActionSample(r,actions.Dash,true,false,aim.ToArray());
                    h.cState.preventDash=blocked;
                    plugin.Report("SELFTEST ring input "+mode+" phase="+f.ActiveStateName+" pending="+r.Flight.RingDashPending+
                        " blocked="+blocked+" inputBlocked="+h.IsInputBlocked()+" route="+r.Route+" dash="+m.Dashes);
                    if(mode=="blocked"||mode=="empty")
                    {
                        Check(f.ActiveStateName==grip&&!r.Flight.Exiting&&m.Dashes==before,"refused dash stays attached "+mode);
                        f.SendEvent("FORCE DISCONNECT");
                        yield return Steps(r,2,default);
                        continue;
                    }
                    if(!r.Flight.RingDashPending)
                    {
                        Check(false,"missing ring dash "+mode);
                        f.SendEvent("FORCE DISCONNECT");
                        yield break;
                    }
                    yield return Steps(r,1,default);
                    Check(m.DashStarted&&m.Dashes==capacity-1&&!r.Flight.Exiting&&Mathf.Abs(r.Body.position.y-y)<.2f,
                        "ring dash launches once without jump "+mode+" dy="+(r.Body.position.y-y)+" dash="+m.Dashes);
                    if(mode=="neutral") x=facing;
                    if(mode=="redirect"){x=-1;vertical=1;}
                    yield return Steps(r,4,mode=="redirect"?new PlayerInput{X=x,Y=vertical}:default);
                    var expected=new Vector2(x,vertical).normalized*240;
                    Check(m.Dashing&&m.Dashes==capacity-1&&pd.silk==cost&&
                        (new Vector2(m.SpeedX,m.SpeedY)-expected).magnitude<.02f,
                        "ring aim "+mode+" v="+m.SpeedX+","+m.SpeedY+" dash="+m.Dashes+" extraSilk="+(cost-pd.silk));
                    yield return Steps(r,16,default);
                    Check(!m.Dashing&&m.Dashes==capacity-1&&!r.Flight.Exiting,"no repeat after ring dash "+mode);
                    if(mode=="right"||mode=="single")
                    {
                        yield return Steps(r,5,new PlayerInput{Y=1,DashPressed=true});
                        Check(m.Dashes==0&&m.Dashing==(capacity==2)&&(capacity==1||m.SpeedY==240),
                            "follow-up air dash respects capacity "+capacity);
                    }
                }
            }
            finally { Object.Destroy(hook);pd.silk=silk;r.TestNoFreeze=true; }
        }
        static IEnumerator Rings(Runtime r)
        {
            var h=r.Hero;var m=r.Motor;var pd=h.playerData;
            var f=h.harpoonDashFSM;
            var start=new Vector2(-40,-32);
            int silk=pd.silk;
            float tap=0;
            var hook=Box("ring",start+Vector2.right*6,new Vector2(1.5f,1.8f));
            hook.tag="Harpoon Ring";hook.layer=19;hook.GetComponent<BoxCollider2D>().isTrigger=true;
            try
            {
                pd.hasDoubleJump=true;
                foreach(string mode in new[]{"tap","hold","drop","disconnect"})
                {
                    yield return Place(r,start);
                    h.AddSilk(pd.CurrentSilkMax,false);h.FaceRight();
                    m.UseNativeAirDash();m.UseNativeAirDash();
                    f.SendEvent("DO MOVE");
                    float deadline=Time.realtimeSinceStartup+3;
                    while(f.ActiveStateName!="Ring Grabbing"&&Time.realtimeSinceStartup<deadline) yield return null;
                    Check(f.ActiveStateName=="Ring Grabbing"&&m.Dashes==2,"ring grip restores both charges "+mode);
                    float y=r.Body.position.y,peak=0;
                    r.TestInput=new PlayerInput{JumpHeld=mode=="hold"};
                    f.SendEvent(mode=="disconnect"?"FORCE DISCONNECT":"JUMP");
                    if(mode=="drop"&&f.ActiveStateName=="Ring Jump Antic") f.SendEvent("DROP");
                    float end=Time.time+.8f;
                    while(Time.time<end)
                    {
                        peak=Mathf.Max(peak,r.Body.position.y-y);
                        yield return null;
                    }
                    if(mode=="tap")tap=peak;
                    bool expected=mode=="tap"?peak>2.5f:mode=="hold"?peak>tap+.8f:peak<.1f;
                    Check(expected&&r.Owned&&m.Dashes==2,"ring exit "+mode+" rise="+peak+" dash="+m.Dashes);
                }
            }
            finally { Object.Destroy(hook);pd.silk=silk; }
        }
        static bool Ready()
        {
            var hero=HeroController.instance;
            return hero!=null&&hero.isActiveAndEnabled&&hero.acceptingInput&&!hero.IsPaused()&&!hero.IsInputBlocked();
        }
        internal static IEnumerator Run(Plugin p)
        {
            passed=failed=0;
            plugin=p; p.Report("SELFTEST waiting for controllable hero.");
            while(!Ready()) yield return new WaitForSeconds(.5f);
            var pd=PlayerData.instance;
            string original=pd.CurrentCrestID;
            InventoryToolCrestList? pane=null;
            float deadline=Time.realtimeSinceStartup+10;
            while(pane==null && Time.realtimeSinceStartup<deadline)
            {
                yield return new WaitForSecondsRealtime(.25f);
                foreach(var candidate in Resources.FindObjectsOfTypeAll<InventoryToolCrestList>())
                    if(candidate.gameObject.scene.IsValid()&&candidate.IsSetupComplete) { pane=candidate; break; }
            }
            bool found=false;
            if(pane!=null)
                foreach(var entry in pane.GetComponentsInChildren<InventoryToolCrest>(true))
                    if(entry.CrestData!=null&&entry.CrestData.name==SummitCrest.Id&&entry.IsUnlocked&&entry.HasAnySlots()) found=true;
            Check(found&&pane!=null&&pane.CanChangeCrests(),"native tools pane creates selectable summit entry");
            SummitCrest.Prepare();
            var crest=ToolItemManager.GetCrestByName(SummitCrest.Id);
            Check(crest!=null&&crest.IsVisible&&ToolItemManager.GetAllCrests().Contains(crest),"crest appears in native selection");
            if(crest==null) yield break;
            Check(crest.CrestSprite!=null&&crest.CrestSprite.texture.width>512&&
                crest.CrestSilhouette.texture!=crest.CrestSprite.texture&&crest.CrestGlow.texture!=crest.CrestSprite.texture,
                "embedded crest, selection silhouette and glow use independent textures");
            CheckMadeline(crest,pane!);
            var originalIcon=ToolItemManager.GetCrestByName("Wanderer").CrestSprite;
            Check(crest.CrestSprite!=originalIcon&&Mathf.Abs(crest.CrestSprite!.bounds.size.y-originalIcon.bounds.size.y)<.01f,
                "custom crest fits the native inventory height without replacing Wanderer");
            var crestName=crest.DisplayName.ToString();
            Check(crestName=="蔚蓝"||crestName=="蔚藍"||crestName=="Madeline","crest localized name: "+crestName);
            Check(!Runtime.Enabled||original==SummitCrest.Id,"other crests retain native movement");
            int unlocked=ToolItemManager.GetUnlockedCrestsCount();
            Check(!crest.IsBaseVersion&&unlocked>=1,"bonus crest excluded from base crest progress");
            Check(crest.Slots!=ToolItemManager.GetCrestByName("Wanderer").Slots&&crest.SaveData.Slots.Count==crest.Slots.Length,"independent slot layout and save data");
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            var snapshot=new SaveGameData(pd,SceneData.instance);
            Check(snapshot.playerData.CurrentCrestID!=SummitCrest.Id&&pd.CurrentCrestID==SummitCrest.Id,"save fallback leaves live crest untouched");
            snapshot=SaveDataUtility.DeserializeSaveData<SaveGameData>(SaveDataUtility.SerializeSaveData(snapshot));
            SummitCrest.Load(snapshot);
            Check(snapshot.playerData.CurrentCrestID==SummitCrest.Id&&snapshot.playerData.ToolEquips.GetData(SummitCrest.Id).IsUnlocked&&
                snapshot.playerData.ToolEquips.GetData(SummitCrest.Id).Slots.TrueForAll(s=>s.IsUnlocked),"save round trip restores all unlocked summit slots");
            yield return new WaitForSeconds(5);
            while(Runtime.Current==null||!Runtime.Current.Eligible||!Runtime.Current.Owned) yield return null;
            var r=Runtime.Current!; var h=r.Hero; Vector2 origin=r.Body.position;
            bool doubleJump=pd.hasDoubleJump;
            bool require=p.RequireAbilities.Value,enabled=p.Enabled.Value,dashOnly=p.DashOnly.Value;
            GameObject? floor=null,wall=null,ceiling=null,slope=null,enemy=null,prop=null;
            p.RequireAbilities.Value=false; r.TestNoFreeze=true; p.DashOnly.Value=true;
            try
            {
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-cog")>=0)
                {
                    var load=UnityEngine.AddressableAssets.Addressables.LoadSceneAsync("Scenes/Cog_04",UnityEngine.SceneManagement.LoadSceneMode.Additive);
                    yield return load;
                    var source=System.Array.Find(Resources.FindObjectsOfTypeAll<TinkEffect>(),t=>
                        t.gameObject.scene.name=="Cog_04"&&t.name.StartsWith("Broken Cog Spike Collider")&&
                        t.IsActive&&t.GetComponent<CircleCollider2D>()!=null&&t.GetComponent<DamageHero>()!=null);
                    Check(source!=null,"located native Cog_04 saw collider");
                    if(source==null)yield break;
                    var saw=Object.Instantiate(source.gameObject);
                    saw.SetActive(false);
                    saw.transform.localScale=source.transform.lossyScale;
                    var circle=saw.GetComponent<CircleCollider2D>();
                    var point=new Vector2(-40,-32);
                    pd.hasDoubleJump=true;
                    try
                    {
                        foreach(int offset in new[]{0,-1,1})
                        foreach(int y in new[]{-1,0,1})
                        foreach(int x in new[]{-1,0,1})
                        {
                            if((x==0&&y==0)||(offset!=0&&y!=0))continue;
                            yield return Place(r,point);
                            int life=pd.health;
                            r.Motor.UseNativeAirDash();
                            var aim=new Vector2(x,y).normalized;
                            var center=r.Body.position+r.FeetOffset+Vector2.up*5.5f*r.BodyUnit;
                            float radius=circle.radius*Mathf.Abs(saw.transform.lossyScale.x);
                            saw.transform.position=center+aim*(13*r.BodyUnit+radius)+Vector2.up*(offset*.85f*radius)-
                                (Vector2)saw.transform.TransformVector(circle.offset);
                            saw.SetActive(true);Physics2D.SyncTransforms();
                            yield return Steps(r,1,new PlayerInput{X=x,Y=y,DashPressed=true});
                            for(int k=0;k<16&&r.Motor.Dashing;k++) yield return Steps(r,1,new PlayerInput{X=x,Y=y});
                            float Gap()
                            {
                                var m=r.Motor;
                                Vector2 delta=(Vector2)circle.bounds.center-new Vector2(m.X,m.Y+m.Height*.5f)*r.Scale;
                                return new Vector2(Mathf.Max(0,Mathf.Abs(delta.x)-m.HalfWidth*r.Scale),
                                    Mathf.Max(0,Mathf.Abs(delta.y)-m.Height*.5f*r.Scale)).magnitude-circle.bounds.extents.x;
                            }
                            float atImpact=Gap(),minimum=atImpact;
                            var launch=new Vector2(r.Motor.SpeedX,r.Motor.SpeedY);
                            Check(circle.enabled&&saw.GetComponent<DamageHero>().isActiveAndEnabled&&r.Motor.Action=="pogo"&&
                                r.Motor.Dashes==2&&Vector2.Dot(launch,aim)<0,
                                "Cog_04 saw "+x+","+y+" offset="+offset+" action="+r.Motor.Action+" launch="+launch);
                            for(int k=0;k<22;k++)
                            {
                                yield return Steps(r,1,offset==0?default:new PlayerInput{X=x});
                                minimum=Mathf.Min(minimum,Gap());
                            }
                            Check(minimum>0&&Gap()>atImpact&&pd.health==life&&!h.cState.hazardDeath,
                                "saw separation "+x+","+y+" offset="+offset+" start="+atImpact+" min="+minimum+" end="+Gap());
                            saw.SetActive(false);
                        }
                    }
                    finally {Object.Destroy(saw);}
                    yield return UnityEngine.AddressableAssets.Addressables.UnloadSceneAsync(load);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-pogo")>=0)
                {
                    yield return DirectionalPogo(r);
                    yield return Interactions(r);
                    yield return Combat(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-refill")>=0)
                {
                    yield return SilkRefills(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-spear")>=0)
                {
                    yield return WallNeedles(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-toolcheck")>=0)
                {
                    yield return ToolChecks(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-walls")>=0)
                {
                    yield return WallGates(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-cocoon")>=0)
                {
                    yield return Cocoons(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-springs")>=0)
                {
                    yield return DirectionalSprings(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-ringdash")>=0)
                {
                    yield return RingDashes(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-rings")>=0)
                {
                    yield return Rings(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-interaction")>=0)
                {
                    yield return Interactions(r);
                    yield break;
                }
                if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-celestesilk-combat")>=0)
                {
                    yield return Combat(r);
                    yield break;
                }
                if(pd.hasBrolly)
                {
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    yield return CheckCloakFrame(r,"loose");
                    yield return Steps(r,14,new PlayerInput{GrabHeld=true});
                    yield return CheckCloakFrame(r,"carry");
                    yield return Steps(r,6,new PlayerInput{GrabHeld=true,JumpPressed=true,JumpHeld=true});
                    yield return Steps(r,16,new PlayerInput{GrabHeld=true});
                    yield return CheckCloakFrame(r,"glide");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    Check(!r.JellyArt.Visible&&!r.Pose.CloakOff,"wearing restores scene outfit");
                    yield return Place(r,origin);
                }
                pd.hasDoubleJump=false; // single-charge baseline in the in-memory fixture
                p.Report("SELFTEST scene="+GameManager.instance.sceneName+" origin="+origin+" scale="+r.Scale+" collider="+h.GetComponent<Collider2D>().GetType().Name);
                var handler=Bridge.Input(h);
                foreach(var camera in Camera.allCameras)
                {
                    var pos=h.transform.position;
                    var unit=camera.WorldToViewportPoint(pos+Vector3.up)-camera.WorldToViewportPoint(pos);
                    p.Report("SELFTEST CALIB "+camera.name+" unitY="+unit.y+" aspect="+camera.aspect+" viewportHeight="+1/unit.y+
                        " nativeRun="+h.RUN_SPEED+" nativeDash="+h.DASH_SPEED+" nativeJump="+h.JUMP_SPEED+
                        " fixedStep="+Time.fixedDeltaTime+" hero="+h.GetComponent<Collider2D>().bounds.size+" scale="+r.Scale);
                }
                float b=r.BodyUnit;
                var a=handler.inputActions;
                p.Report("SELFTEST Needolin key="+handler.GetKeyBindingForAction(a.DreamNail)+" down="+handler.GetKeyBindingForAction(a.Down));
                TestBindings(p);
                TestVoice(p,h);
                p.Report("SELFTEST units="+r.Scale+" grab="+p.Bindings[MoveKey.Grab].Value+" attack="+handler.GetKeyBindingForAction(a.Attack)+
                    " jump="+handler.GetKeyBindingForAction(a.Jump)+" dash="+handler.GetKeyBindingForAction(a.Dash));
                p.Report("SELFTEST progress slot="+h.playerData.profileID+" crest="+h.playerData.CurrentCrestID+" dash="+h.playerData.hasDash+" wall="+h.playerData.hasWalljump);
                float s=r.Scale; Vector2 start=new Vector2(-40,-40);
                Check(Mathf.Abs(s-.09f*p.DistanceScale.Value)<.0001f,"distance calibration independent of body size");
                float feetOffset=r.FeetOffset.y;
                float feetXOffset=r.FeetOffset.x;
                CheckSceneWalls(r);
                p.Report("SELFTEST feet offset="+feetXOffset+","+feetOffset);
                floor=Box("floor",new Vector2(start.x,start.y+feetOffset-s),new Vector2(160*s,2*s));
                yield return Place(r,start+Vector2.up*(80*s));
                r.Motor.UseNativeAirDash();
                yield return Steps(r,1,new PlayerInput{Y=-1,DashPressed=true,LinkedDash=true});
                Check(r.Motor.BufferedDash,"shared down-dash tap waits for an available charge");
                r.Motor.RestoreAirDash();
                yield return Steps(r,6,default);
                Check(r.Motor.Dashing&&r.Motor.SpeedY<0&&r.Motor.SpeedX==0,"released shared key aims down through dash buffer and freeze");
                // Native ability exercises run last, after baseline movement tests.
                foreach(int side in new[]{1,-1})
                {
                    yield return Place(r,start);
                    float baseY=r.Motor.Y;
                    float face=start.x+feetXOffset+side*(4*b+.65f*s);
                    wall=new GameObject("Summit edge wall"); wall.layer=8;
                    wall.transform.position=new Vector2(face,start.y+feetOffset);
                    wall.AddComponent<EdgeCollider2D>().points=new[]{Vector2.zero,new Vector2(0,180*s)};
                    Physics2D.SyncTransforms();
                    var reach=new PlayerInput{X=side,Y=1,GrabHeld=true};
                    int grabs=0,hops=0;
                    for(int i=0;i<64;i++)
                    {
                        yield return Steps(r,1,reach);
                        if(r.Motor.Action=="grab") grabs++;
                        if(r.Motor.Action=="climb-hop") hops++;
                    }
                    Check(r.Pose.Current==CrouchVisual.Phase.Ascend&&r.Pose.Visible,"dedicated wall climb pose "+side);
                    Check(Mathf.Abs(r.Motor.SpeedY-45*p.ClimbScale.Value)<.01f,"calibrated upward climb "+side);
                    float gap=(face-r.Motor.X*s)*side-4*b;
                    p.Report("SELFTEST edge wall side="+side+" gap="+gap+" rise="+(r.Motor.Y-baseY)+" grabs="+grabs+" hops="+hops);
                    Check(grabs==1&&hops==0&&r.Motor.State==PlayerMotion.Climb,"edge wall stays attached without phantom hops "+side);
                    Check(Mathf.Abs(gap)<.015f,"edge wall aligned to subpixel contact "+side);
                    yield return Steps(r,5,new PlayerInput{GrabHeld=true});
                    float hang=r.Motor.Y;
                    yield return Steps(r,20,new PlayerInput{GrabHeld=true});
                    Check(r.Motor.Y==hang&&r.Pose.Current==CrouchVisual.Phase.Grip&&r.Pose.Visible,"idle grip holds still "+side);
                    yield return Steps(r,9,new PlayerInput{GrabHeld=true,Y=-1});
                    Check(r.Motor.Y<hang&&r.Pose.Current==CrouchVisual.Phase.Descend,"controlled descent "+side);
                    yield return Steps(r,1,default);
                    Check(r.Motor.State!=PlayerMotion.Climb&&!r.Pose.Visible,"release reverts to native renderer "+side);
                    yield return Place(r,start);
                    wall.GetComponent<EdgeCollider2D>().points=new[]{
                        Vector2.zero,new Vector2(0,38*s),new Vector2(-side*.6f*s,38*s),
                        new Vector2(-side*.6f*s,56*s),new Vector2(0,56*s),new Vector2(0,180*s)
                    };
                    Physics2D.SyncTransforms();
                    yield return Steps(r,64,reach);
                    Check(r.Motor.State==PlayerMotion.Climb&&r.Motor.Y-baseY>65&&
                          !r.Motor.Overlapping(r.World),"cross an uneven edge seam without losing grip "+side);
                    ceiling=Box("climbing ceiling",new Vector2(start.x,start.y+feetOffset+111*s),new Vector2(60*s,2*s));
                    Physics2D.SyncTransforms();
                    yield return Steps(r,30,reach);
                    float limit=r.Motor.Y;
                    yield return Steps(r,12,reach);
                    Check(r.Motor.State==PlayerMotion.Climb&&r.Motor.Y==limit&&r.Motor.SpeedY==0&&
                          !r.Motor.Overlapping(r.World)&&limit-baseY+r.Motor.Height<=110.2f,
                          "ceiling blocks climbing without repeated hop "+side);
                    Object.Destroy(ceiling); ceiling=null;
                    Object.Destroy(wall); wall=null; yield return null;
                }
                yield return Place(r,start);
                yield return TestCrestVisuals(p,r);
                yield return Place(r,start);
                Check(r.Owned&&r.Motor.Grounded,"full movement owns native rigidbody and detects floor");
                Check(r.Body.bodyType==RigidbodyType2D.Kinematic&&r.Body.gravityScale==0,"native physics cannot double-integrate movement");
                var jump=ActionSample(r,a.Jump,true,false);
                var dash=ActionSample(r,a.Dash,true,false);
                Check(jump.JumpPressed&&!jump.DashPressed&&dash.DashPressed&&!dash.JumpPressed&&
                    !h.cState.dashing&&!h.cState.jumping,"motion edges belong to motor once per input frame");
                var nativeQueue=HarmonyLib.AccessTools.FieldRefAccess<HeroController,bool>("dashQueuing");
                Check(!nativeQueue(h),"motor poll clears its native dash queue");
                bool prevent=h.cState.preventDash;
                h.cState.isBinding=true; h.cState.preventDash=true;
                try
                {
                    var native=ActionSample(r,a.Dash,true,false);
                    Check(!native.DashPressed&&!r.Owned&&nativeQueue(h)&&r.LastRelease==MotionRoute.NativeAction,
                        "native action takes input before the next motor sample");
                    r.BeforePhysics();
                    Check(!r.Owned,"fixed step cannot reclaim an active native action");
                }
                finally { h.cState.isBinding=false; h.cState.preventDash=prevent; nativeQueue(h)=false; }
                yield return Place(r,start);
                int count=h.cState.attackCount;
                var press=AttackSample(r,true,false);
                Check(press.GrabHeld&&!press.DashPressed&&!press.CrouchDashPressed&&!h.cState.attacking&&
                    h.cState.attackCount==count&&!Bridge.AttackQueue(h),"attack press becomes grab only, no slash or dash");
                Bridge.AttackQueue(h)=true;
                var held=AttackSample(r,true,true);
                Check(held.GrabHeld&&!Bridge.AttackQueue(h)&&!h.cState.attacking,"held grab clears queued slashes");
                Check(!AttackSample(r,false,true).GrabHeld,"releasing attack releases grip");
                bool charge=pd.hasChargeSlash;
                try
                {
                    pd.hasChargeSlash=true;
                    Check(!(bool)HarmonyLib.AccessTools.Method(typeof(HeroController),"CanNailCharge").Invoke(h,null)&&
                        !h.CanNailArt(),"dash-only blocks charge and nail art");
                    var canCharge=HarmonyLib.AccessTools.Method(typeof(HeroController),"CanNailCharge");
                    h.RelinquishControl();
                    try
                    {
                        Check(!(bool)canCharge.Invoke(h,null),"ordinary cutscene cannot start a charge");
                        h.SetAllowNailChargingWhileRelinquished(true);
                        Check((bool)canCharge.Invoke(h,null),"scripted charge follows explicit native permission");
                    }
                    finally {h.SetAllowNailChargingWhileRelinquished(false);h.RegainControl();}
                    yield return Place(r,start);
                    Check(!(bool)canCharge.Invoke(h,null),"charge disabled after control returns");
                }
                finally { pd.hasChargeSlash=charge; }
                // A moving support must not survive teleport / native handoff.
                r.World.Transport(r.Motor,Time.fixedDeltaTime);
                r.Stop();
                floor.transform.position+=Vector3.right*(10*s);
                Physics2D.SyncTransforms();
                yield return Steps(r,3,default);
                Check(Mathf.Abs(r.Body.position.x-start.x)<s,"handoff clears stale moving-platform displacement");
                floor.transform.position-=Vector3.right*(10*s);
                Physics2D.SyncTransforms();
                yield return Place(r,start);
                yield return Steps(r,2,default);
                float platformX=r.Motor.X;
                floor.transform.position+=Vector3.right*(2*s);
                Physics2D.SyncTransforms();
                // Transport runs at 50 Hz. A 60 Hz motor step can end before
                // the next physics step has sampled the platform displacement.
                yield return new WaitForFixedUpdate();
                yield return Steps(r,1,default);
                Check(Mathf.Abs(r.Motor.X-platformX-2)<.05f,"moving platform carries grounded player once dx="+(r.Motor.X-platformX));
                yield return PlatformChecks(r,floor,start);
                floor.transform.position-=Vector3.right*(2*s);
                Physics2D.SyncTransforms();
                yield return Place(r,start);
                yield return Steps(r,8,new PlayerInput{X=1});
                Check(Mathf.Abs(r.Motor.SpeedX-90)<.01f,"configured run speed "+r.Motor.SpeedX+" px/s");
                Check(Mathf.Abs(r.Motor.SpeedX*s-8.1f*p.DistanceScale.Value)<.001f,"calibrated world run speed "+r.Motor.SpeedX*s);
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
                float apex=r.Body.position.y;
                for(int i=0;i<25;i++)
                {
                    yield return Steps(r,1,new PlayerInput{JumpHeld=true});
                    apex=Mathf.Max(apex,r.Body.position.y);
                }
                Check(Mathf.Abs(apex-start.y-35*s)<.001f,"held jump reaches tuned height, world rise="+(apex-start.y));
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                yield return Steps(r,3,new PlayerInput{X=1});
                Check(Mathf.Abs(r.Body.position.x-start.x)<.001f,"three aim ticks with no displacement");
                yield return Steps(r,10,new PlayerInput{X=1});
                Check(Mathf.Abs(r.Body.position.x-start.x-40*s)<.001f&&r.Motor.Dashing,"ten dash ticks travel 40 pixels");
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(!r.Motor.Dashing&&r.Motor.SpeedX==160,"dash exits on reference tick");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,Y=1,DashPressed=true});
                yield return Steps(r,4,default);
                Check(r.Motor.SpeedX==240&&r.Motor.SpeedY==0,"released diagonal launches horizontally");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                yield return Steps(r,4,new PlayerInput{Y=1});
                CheckUpDash(h.dashBurstPrefab);
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true,JumpPressed=true,JumpHeld=true});
                yield return Steps(r,4,new PlayerInput{X=1,JumpHeld=true});
                Check(r.LastAction=="super"&&r.Motor.SpeedX==260&&r.Motor.SpeedY==105,"same-tick dash jump cancels at launch");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
                Check(r.Motor.SpeedY>100&&!r.Motor.Grounded,"jump survives native FixedUpdate");
                for(int dx=-1;dx<=1;dx++) for(int dy=-1;dy<=1;dy++)
                {
                    if(dx==0&&dy==0) continue;
                    yield return Place(r,start+Vector2.up*(35*s));
                    yield return Steps(r,1,new PlayerInput{X=dx,Y=dy,DashPressed=true});
                    yield return Steps(r,4,new PlayerInput{X=dx,Y=dy});
                    if(dx==0&&dy==1) CheckUpDash(h.airDashEffect);
                    Check(r.Motor.Dashing&&Mathf.Abs(new Vector2(r.Motor.SpeedX,r.Motor.SpeedY).magnitude-240)<.1f&&
                        Mathf.Sign(r.Motor.SpeedX)==(dx==0?1:dx)&&Mathf.Sign(r.Motor.SpeedY)==(dy==0?1:dy),
                        "eight-way dash direction "+dx+","+dy+" has normalized speed "+(240));
                }
                yield return Place(r,start+Vector2.up*(150*s));
                yield return Steps(r,35,new PlayerInput{Y=-1});
                Check(Mathf.Abs(r.Motor.SpeedY+240)<.1f,"fast fall reaches 240 through Unity runtime");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{Y=-1,JumpPressed=true,JumpHeld=true});
                Check(r.Motor.Ducking&&r.Motor.SpeedY>100,"crouch jump keeps short collider and full jump speed");
                r.Pose.Draw(r,false);
                Check(r.Pose.Current==CrouchVisual.Phase.Tucked&&r.Pose.Visible,"jump uses a tucked pose");
                yield return Place(r,start);
                yield return Steps(r,2,new PlayerInput{Y=-1});
                var sprite=h.AnimCtrl.animator.Sprite;
                var nativeRenderer=sprite.GetComponent<MeshRenderer>();
                var originalScale=h.transform.localScale;
                r.Pose.Reset();
                r.Pose.Draw(r,false);
                Check(r.Pose.Current==CrouchVisual.Phase.Lowering&&r.Pose.Visible&&nativeRenderer.forceRenderingOff,"enter crouch with a private pose");
                yield return Steps(r,12,new PlayerInput{Y=-1});
                r.Pose.Draw(r,false);
                Check(r.Pose.Current==CrouchVisual.Phase.Holding&&r.Pose.Visible&&h.transform.localScale==originalScale,
                    "idle crouch settles without scaling the hero");
                yield return Steps(r,1,default);
                r.Pose.Draw(r,false);
                Check(!r.Motor.Ducking&&r.Pose.Current==CrouchVisual.Phase.Rising&&r.Pose.Visible,"release collider immediately while rising");
                yield return Steps(r,1,new PlayerInput{Y=-1});
                r.Pose.Draw(r,false);
                Check(r.Motor.Ducking&&r.Pose.Visible&&
                    (r.Pose.Current==CrouchVisual.Phase.Lowering||r.Pose.Current==CrouchVisual.Phase.Holding),
                    "pressing down mid-rise returns to crouch immediately");
                yield return Steps(r,12,default);
                r.Pose.Draw(r,false);
                Check(!r.Pose.Visible&&!nativeRenderer.forceRenderingOff,"standing restores the native renderer");
                yield return Steps(r,2,new PlayerInput{Y=-1});
                Check(r.Motor.Ducking&&Mathf.Abs(h.Bounds.size.y/b-6)<.02f,"crouch physical height is six pixels");
                var hurt=h.GetComponentInChildren<HeroBox>().GetComponent<BoxCollider2D>();
                Check(Mathf.Abs(hurt.bounds.size.y/b-4)<.02f,"crouch damage height is four pixels");
                ceiling=Box("ceiling",new Vector2(start.x,start.y+feetOffset+10*b),new Vector2(20*b,6*b));
                Physics2D.SyncTransforms();
                yield return Steps(r,3,default);
                Check(r.Motor.Ducking,"low ceiling prevents standing");
                p.Enabled.Value=false;
                Check(!nativeRenderer.forceRenderingOff,"disable releases crouch renderer");
                Check(!r.Owned&&r.Body.bodyType==RigidbodyType2D.Dynamic,"disable restores native body type");
                Check(h.Bounds.size.y<7*b,"disable under ceiling defers unsafe expansion");
                Object.Destroy(ceiling); ceiling=null; yield return null;
                p.Enabled.Value=true; yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,CrouchDashPressed=true});
                Check(r.Motor.Ducking&&r.Motor.Dashing,"dedicated demo enters crouched dash");
                r.Pose.Draw(r,false);
                Check(r.Pose.Current==CrouchVisual.Phase.Sliding&&r.Pose.Visible,"crouch dash uses low sliding frames");
                yield return Steps(r,4,new PlayerInput{X=1});
                yield return Steps(r,1,new PlayerInput{X=1,JumpPressed=true,JumpHeld=true});
                Check(r.LastAction=="hyper"&&Mathf.Abs(r.Motor.SpeedX-325)<.1f&&r.Motor.SpeedY>40,"demohyper dispatches through native jump FX");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                yield return Steps(r,9,new PlayerInput{X=1});
                yield return Steps(r,1,new PlayerInput{X=1,JumpPressed=true,JumpHeld=true});
                Check(r.LastAction=="super"&&Mathf.Abs(r.Motor.SpeedX-260)<.1f,"extended super retains momentum");
                Check(r.Motor.HasDash&&!Bridge.AirDashed(h),"extended dash charge survives native state synchronization");
                foreach(bool demo in new[]{false,true}) foreach(bool reverse in new[]{false,true}) foreach(bool extended in new[]{false,true})
                {
                    yield return Place(r,start);
                    yield return Steps(r,1,new PlayerInput{X=1,Y=demo?0:-1,DashPressed=!demo,CrouchDashPressed=demo});
                    yield return Steps(r,extended?9:4,new PlayerInput{X=1,Y=demo?0:-1});
                    yield return Steps(r,1,new PlayerInput{X=reverse?-1:1,JumpPressed=true,JumpHeld=true});
                    Check(r.LastAction=="hyper"&&Mathf.Abs(r.Motor.SpeedX*(reverse?-1:1)-325)<.1f&&r.Motor.SpeedY>40&&r.Motor.SpeedY<60,
                        "hyper chain demo="+demo+" reverse="+reverse+" extended="+extended);
                    Check(r.Motor.HasDash==extended,"hyper refill window demo="+demo+" reverse="+reverse+" extended="+extended);
                }
                yield return Place(r,start+Vector2.up*(12*s));
                yield return Steps(r,1,new PlayerInput{X=1,Y=-1,DashPressed=true});
                yield return Steps(r,9,new PlayerInput{X=1,Y=-1});
                yield return Steps(r,1,new PlayerInput{X=1,JumpPressed=true,JumpHeld=true});
                Check(r.LastAction=="hyper"&&r.Motor.HasDash,"wavedash lands and jumps with refilled dash");
                yield return Place(r,start+Vector2.up*(12*s));
                r.Motor.SetVelocity(325,0);
                yield return Steps(r,1,new PlayerInput{X=1,Y=-1,DashPressed=true});
                // The slower diagonal reaches the same floor later. Check
                // the first grounded tick, before post-dash deceleration.
                for(int wait=0;wait<9&&!r.Motor.Grounded;wait++)
                    yield return Steps(r,1,new PlayerInput{X=1,Y=-1});
                Check(r.Motor.Grounded&&Mathf.Abs(r.Motor.SpeedX-390)<.1f,"ultra carries speed and multiplies on landing");
                yield return Place(r,start+Vector2.up*(20*s));
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                yield return Steps(r,4,new PlayerInput{X=1});
                // Exercise the same Hero.IsPaused gate through inventory state,
                // without opening a real menu or changing a save.
                bool inventory=h.playerData.isInventoryOpen;
                float pausedX=r.Motor.X, pausedY=r.Motor.Y;
                try
                {
                    h.playerData.isInventoryOpen=true;
                    r.SampleInput(); r.Update(); r.BeforePhysics(); r.AfterPhysics();
                    Check(r.Owned&&r.Motor.Dashing&&r.Motor.X==pausedX&&r.Motor.Y==pausedY,
                        "pause preserves dash state and position");
                }
                finally { h.playerData.isInventoryOpen=inventory; }
                yield return Steps(r,1,new PlayerInput{X=1});
                Check(r.Motor.Dashing&&r.Motor.X>pausedX,"resume continues airborne dash");
                yield return Place(r,start);
                float floorY=r.Motor.Y;
                Vector3 beforeShove=h.transform.position;
                HarmonyLib.AccessTools.Method(typeof(HeroController),"ShoveOff").Invoke(h,null);
                Check(h.transform.position==beforeShove,"native edge shove cannot move an owned body");
                slope=new GameObject("CelesteSilk test slope"); slope.layer=8;
                slope.transform.position=new Vector2(start.x+feetXOffset,start.y+feetOffset);
                slope.AddComponent<PolygonCollider2D>().points=new[]{new Vector2(10*s,0),new Vector2(30*s,10*s),new Vector2(30*s,0)};
                Physics2D.SyncTransforms();
                int releases=r.TestReleases;
                yield return Steps(r,15,new PlayerInput{X=1});
                Check(r.Motor.Y>floorY+3&&r.Motor.X>start.x/s+12,"continuous slope climbs without blocking ordinary run");
                Check(r.TestReleases==releases,"walkable slope does not interrupt motor ownership");
                Object.Destroy(slope); slope=null; yield return null;
                yield return Place(r,start);
                wall=Box("wall",new Vector2(start.x+feetXOffset+4*b+10*s,start.y+feetOffset+30*s),new Vector2(20*s,60*s));
                Physics2D.SyncTransforms();
                var grip=AttackSample(r,true,false);
                grip.X=1; grip.Y=1;
                yield return Steps(r,20,grip);
                Check(r.Motor.State==PlayerMotion.Climb&&r.Motor.Stamina<110,"grab and climb consume stamina");
                Check(r.Motor.Y>floorY+5,"climbing physically rises along Unity wall");
                p.Report("SELFTEST climb y="+r.Motor.Y+" floor="+floorY+" speed="+r.Motor.SpeedY+" grounded="+r.Motor.Grounded);
                p.Report("SELFTEST climb input="+r.TestInput?.Y+" "+r.World.Explain(r.Motor.X-r.Motor.HalfWidth,r.Motor.Y+1,2*r.Motor.HalfWidth,r.Motor.Height));
                var hold=new PlayerInput{X=1,GrabHeld=true};
                yield return Steps(r,4,hold);
                Check(!h.cState.attacking&&r.Motor.State==PlayerMotion.Climb,"attack binding climbs without a wall slash");
                var neutral=AttackSample(r,true,true);
                neutral.DashPressed=true;
                yield return Steps(r,5,neutral);
                Check(r.Motor.Dashing&&r.Motor.SpeedX<0&&!h.cState.attacking,"neutral dash from right wall launches outwards");
                var spent=AttackSample(r,true,false);
                Check(spent.GrabHeld&&!spent.DashPressed&&!h.cState.attacking&&!Bridge.AttackQueue(h),"spent dash never turns grab back into a slash");
                p.DashOnly.Value=false;
                yield return Place(r,start);
                yield return Steps(r,20,grip);
                yield return Steps(r,4,hold);
                float hangY=r.Motor.Y;
                Check(h.CanAttack(),"grabbing permits a native attack");
                float savedMove=h.move_input;
                h.move_input=1;
                HarmonyLib.AccessTools.Method(typeof(HeroController),"DoAttack").Invoke(h,null);
                Check(h.cState.attacking&&!h.cState.facingRight&&h.move_input==1,"right-wall slash faces left and restores the held direction");
                h.move_input=savedMove;
                yield return Steps(r,3,hold);
                Check(r.Owned&&h.cState.attacking&&!h.cState.facingRight&&r.Motor.State==PlayerMotion.Climb&&
                    r.Motor.Facing==1&&Mathf.Abs(r.Motor.Y-hangY)<.1f,"slash and grip coexist without sliding or losing the wall");
                yield return Steps(r,30,hold);
                Check(!h.cState.attacking&&h.cState.facingRight&&r.Motor.State==PlayerMotion.Climb,"face wall again after recovery");
                yield return Steps(r,1,default);
                yield return Steps(r,2,new PlayerInput{JumpPressed=true,JumpHeld=true});
                Check(r.Motor.SpeedX<0&&r.Motor.SpeedY>0,"neutral wall jump needs no directional input");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{Y=1,DashPressed=true});
                yield return Steps(r,4,new PlayerInput{Y=1});
                yield return Steps(r,1,new PlayerInput{JumpPressed=true,JumpHeld=true});
                Check(r.LastAction=="wallbounce"&&r.Motor.SpeedX< -150&&r.Motor.SpeedY>140,"wallbounce uses original launch speeds");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=1,Y=1,GrabHeld=true});
                yield return Steps(r,99,new PlayerInput{Y=1,GrabHeld=true});
                Check(r.Motor.Grounded&&Mathf.Abs(r.Motor.Y-floorY-60)<.01f&&r.Motor.X>start.x/s+4,
                    "climb hop clears Unity ledge with native body height");
                r.Stop(); Check(!r.Owned&&r.Body.gravityScale>0,"native handoff restores gravity");
                Check(!h.cState.dashing,"native dash state cleared on handoff");
                wall.transform.position+=Vector3.left*(8*b+20*s); Physics2D.SyncTransforms();
                yield return Place(r,start+Vector2.up*20*s);
                yield return Steps(r,9,new PlayerInput{X=-1,GrabHeld=true});
                HarmonyLib.AccessTools.Method(typeof(HeroController),"DoAttack").Invoke(h,null);
                Check(h.cState.attacking&&h.cState.facingRight&&r.Motor.State==PlayerMotion.Climb&&r.Motor.Facing==-1,
                    "left-wall slash faces right");
                yield return Steps(r,32,new PlayerInput{GrabHeld=true});
                yield return Steps(r,1,new PlayerInput{GrabHeld=true,JumpPressed=true,JumpHeld=true});
                Check(r.Motor.Jumped&&r.Motor.SpeedY>100&&r.LastAction=="climb-jump","grab jump available after attacking");
                Object.Destroy(wall); wall=null; yield return null;
                yield return Place(r,start);
                Check(h.CanAttack(),"native attack eligibility remains available");
                HarmonyLib.AccessTools.Method(typeof(HeroController),"DoAttack").Invoke(h,null);
                Check(h.cState.attacking,"disabling dash-only restores ordinary attacks");
                p.DashOnly.Value=true;
                yield return Steps(r,30,default);
                yield return Place(r,start+Vector2.up*20*s);
                enemy=Box("target",r.Body.position+new Vector2(feetXOffset+14*b,feetOffset+5*b),new Vector2(5*b,11*b));
                enemy.layer=(int)GlobalEnums.PhysLayers.ENEMIES;
                enemy.SetActive(false);
                var health=enemy.AddComponent<HealthManager>(); health.hp=100;
                // These serialized fields normally come from the enemy prefab.
                foreach(string field in new[]{"damageScaling","itemDropGroups"})
                {
                    var info=HarmonyLib.AccessTools.Field(typeof(HealthManager),field);
                    info.SetValue(health,System.Activator.CreateInstance(info.FieldType,true));
                }
                enemy.SetActive(true); Physics2D.SyncTransforms();
                yield return Steps(r,1,new PlayerInput{X=1,DashPressed=true});
                for(int wait=0;wait<10&&r.Motor.Dashing;wait++)
                    yield return Steps(r,1,new PlayerInput{X=1});
                Check(health.hp==100-pd.nailDamage,"dash damages native target hp="+health.hp);
                Check(!r.Motor.Dashing&&r.Motor.HasDash&&r.Motor.SpeedX<0&&r.Motor.SpeedY>0,"hit rebounds and refunds dash");
                Check(r.Deflected(enemy)&&!r.Deflected(floor),"contact protection limited to the struck target");
                // Buffer immediately after impact. Three cooldown ticks
                // plus the simulated three-frame freeze, then launch.
                yield return Steps(r,3,new PlayerInput{Y=1,DashPressed=true});
                Check(r.TestImpactTick>0&&r.TestDashTick-r.TestImpactTick==3&&r.Motor.Dashing,
                    "buffered pursuit starts on third motor tick after impact, impact="+r.TestImpactTick+" start="+r.TestDashTick+
                    " observed="+r.TestTicks+" fixedDeltaTime="+Time.fixedDeltaTime);
                yield return Steps(r,4,new PlayerInput{Y=1});
                Check(r.Motor.Dashing&&Mathf.Abs(r.Motor.SpeedY-240)<.1f,"successful hit chains into redirected dash");
                yield return Place(r,start+Vector2.up*20*s);
                int remaining=health.hp;
                wall=Box("strike wall",r.Body.position+new Vector2(feetXOffset+10*b,feetOffset+5*b),new Vector2(2*b,30*b));
                Physics2D.SyncTransforms();
                yield return Steps(r,9,new PlayerInput{X=1,DashPressed=true});
                Check(health.hp==remaining&&r.Motor.Dashes==p.DashCount.Value-1,"wall blocks damage and refund");
                health.IsInvincible=true;
                r.Stop();
                Object.Destroy(wall); wall=null; yield return null;
                yield return Place(r,start+Vector2.up*20*s);
                health.SetPreventInvincibleEffect(true);
                yield return Steps(r,9,new PlayerInput{X=1,DashPressed=true});
                Check(health.hp==remaining&&r.Motor.Dashes==p.DashCount.Value-1,"invincible target does not refund dash");
                Object.Destroy(enemy); enemy=null;
                foreach(string mode in new[]{"active","side","behind floor","disabled","no receiver","cannot bounce","wrong direction"})
                {
                    yield return Place(r,start+Vector2.up*8);
                    Vector2 feet=r.Body.position+r.FeetOffset;
                    bool side=mode=="side";
                    prop=Box("pogo "+mode,feet+(side?new Vector2(4*b,0):new Vector2(0,-8*b)),
                        side?new Vector2(2*b,30*b):new Vector2(14*b,2*b));
                    prop.SetActive(false);
                    prop.layer=(int)GlobalEnums.PhysLayers.HERO_ATTACK;
                    prop.GetComponent<BoxCollider2D>().isTrigger=true;
                    if(mode!="no receiver")
                    {
                        var response=prop.AddComponent<TinkEffect>();
                        // Unity normally fills these callbacks when loading a scene prefab.
                        response.OnTinked=new UnityEngine.Events.UnityEvent();
                        response.OnTinkedDown=new UnityEngine.Events.UnityEvent();
                        response.OnTinkedHeavy=new UnityEngine.Events.UnityEvent();
                        response.IsActive=mode!="disabled";
                        if(mode=="wrong direction") HarmonyLib.AccessTools.Field(typeof(TinkEffect),"directionMask").SetValue(response,3);
                        if(mode=="cannot bounce") prop.AddComponent<NonBouncer>();
                    }
                    if(mode=="behind floor") wall=Box("pogo blocker",feet+Vector2.down*6*b,new Vector2(32*b,b));
                    prop.SetActive(true); Physics2D.SyncTransforms();
                    yield return Steps(r,1,new PlayerInput{Y=-1,DashPressed=true});
                    for(int k=0;k<9&&r.Motor.Dashing;k++) yield return Steps(r,1,new PlayerInput{Y=-1});
                    bool accepted=mode=="active";
                    Check((r.Motor.Action=="pogo")==accepted&&r.Motor.HasDash==accepted&&
                        (!accepted||r.Motor.SpeedY==225)&&!r.Deflected(prop)&&
                        Hooks.Contact(h,prop,GlobalEnums.HazardType.SPIKES),"downward contact "+mode+" action="+r.Motor.Action);
                    Object.Destroy(prop); prop=null;
                    if(wall!=null) { Object.Destroy(wall); wall=null; }
                }
                yield return Place(r,start+Vector2.up*20*s);
                prop=Box("breakable",r.Body.position+new Vector2(feetXOffset+14*b,feetOffset+5*b),new Vector2(5*b,11*b));
                prop.SetActive(false);
                prop.layer=(int)GlobalEnums.PhysLayers.INTERACTIVE_OBJECT;
                prop.GetComponent<BoxCollider2D>().isTrigger=true;
                var breakable=prop.AddComponent<Breakable>();
                foreach(string field in new[]{"flingDrops","remnantParts","debrisParts","debrisPartsAlt","requireBroken","hitShake"})
                {
                    var info=HarmonyLib.AccessTools.Field(typeof(Breakable),field);
                    info.SetValue(breakable,info.FieldType.IsArray?System.Array.CreateInstance(info.FieldType.GetElementType(),0):
                        System.Activator.CreateInstance(info.FieldType,true));
                }
                HarmonyLib.AccessTools.Field(typeof(Breakable),"hitsToBreak").SetValue(breakable,3);
                HarmonyLib.AccessTools.Field(typeof(Breakable),"hitCoolDown").SetValue(breakable,0f);
                prop.SetActive(true); Physics2D.SyncTransforms();
                yield return new WaitForFixedUpdate();
                yield return Place(r,start+Vector2.up*20*s);
                yield return Steps(r,12,new PlayerInput{X=1,DashPressed=true});
                int left=(int)HarmonyLib.AccessTools.Field(typeof(Breakable),"hitsLeft").GetValue(breakable);
                Check(left==2&&r.Motor.Dashes==p.DashCount.Value-1,"breakable hit once without dash refund, hits left="+left);
                Object.Destroy(prop); prop=null;
                yield return Place(r,start);
                h.RelinquishControl();
                Check(!r.Owned&&r.Body.bodyType==RigidbodyType2D.Dynamic,"native control loss releases the movement body");
                h.RegainControl();
                yield return Steps(r,3,default);
                Check(r.Owned,"native regain control reacquires movement");
                yield return Steps(r,6,new PlayerInput{X=1});
                float outgoing=r.Motor.SpeedX*s;
                h.RelinquishControlNotVelocity();
                Check(!r.Owned&&outgoing>0&&Mathf.Abs(r.Body.linearVelocity.x-outgoing)<.01f,
                    "velocity-preserving native request receives motor momentum");
                h.RegainControl();
                yield return Place(r,start);
                var moved=r.Body.position+Vector2.right*(4*s);
                r.Body.position=moved;
                r.AfterPhysics();
                Check(!r.Owned&&r.LastRelease==MotionRoute.Displacement&&r.Body.position==moved,
                    "native displacement within physics is not overwritten");
                yield return Place(r,start);
                h.Recoil(true,5,7f); r.Update();
                Check(!r.Owned&&Mathf.Abs(r.Body.linearVelocity.x-7f)<.01f,"native recoil velocity survives handoff");
                yield return Steps(r,20,default);
                yield return Place(r,start+Vector2.up*60*s);
                yield return Steps(r,14,new PlayerInput{X=1,DashPressed=true});
                Check(!r.Motor.HasDash&&!r.Motor.Grounded,"air dash spent before temporary handoff");
                h.cState.isBinding=true;
                r.Body.linearVelocity=Vector2.zero;
                r.Update();
                Check(!r.Owned&&r.Body.linearVelocity==Vector2.zero,"native action can request a full stop");
                h.cState.isBinding=false;
                yield return Steps(r,1,default);
                Check(!r.Motor.HasDash&&Bridge.AirDashed(h),"temporary action grants no extra air dash");
                h.RelinquishControl();
                h.BounceHigh();
                Check(!r.Motor.HasDash&&!h.cState.bouncing,"rejected native bounce cannot grant a dash");
                h.RegainControl();
                yield return Steps(r,1,default);
                h.BounceHigh(); float bounceSpeed=r.Body.linearVelocity.y; r.Update();
                Check(!r.Owned&&bounceSpeed>0&&Mathf.Abs(r.Body.linearVelocity.y-bounceSpeed)<.01f,"native high bounce velocity survives handoff");
                Check(r.Motor.HasDash&&r.LastRelease==MotionRoute.Impact,"high bounce restores spent air dash");
                yield return Steps(r,1,default);
                Check(!r.Motor.Grounded&&r.Motor.HasDash&&!Bridge.AirDashed(h),"native refill survives airborne reacquisition");
                yield return Place(r,start+Vector2.up*60*s);
                yield return Steps(r,14,new PlayerInput{X=1,DashPressed=true});
                h.ResetAirMoves();
                Check(r.Motor.HasDash&&!Bridge.AirDashed(h),"native air reset reaches motor even while owned");
                r.Stop();
                Bridge.StartDash(h);
                r.BeforePhysics();
                Check(h.cState.airDashing&&!r.Owned&&!r.Motor.HasDash,"native air dash owns its duration and spends one charge");
                Bridge.CancelDash(h);
                yield return Steps(r,1,default);
                Check(!r.Motor.HasDash&&Bridge.AirDashed(h),"native dash cost survives return to motor");
                yield return Place(r,start);
                yield return Steps(r,40,default);
                p.RequireAbilities.Value=true;
                yield return Steps(r,2,default);
                Check(r.Motor.MaxDashes==(h.playerData.hasDash?p.DashCount.Value:0),"ability gate uses native progress without writing unlocks");
                Check(Runtime.ReplacesAttack(h)==pd.hasDash,"locked dash preserves attack when progression is required");
                p.RequireAbilities.Value=false;
                r.TestNoFreeze=false;
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=-1,DashPressed=true});
                p.Report("SELFTEST freeze timeScale="+Time.timeScale+" state="+r.Motor.State+" owned="+r.Owned+" charges="+r.Motor.Dashes);
                Check(Time.timeScale==0,"dash freeze owns a TimeManager time control");
                yield return new WaitForSecondsRealtime(.12f);
                Check(Time.timeScale>0&&!r.Motor.Frozen,"dash freeze releases automatically");
                yield return Place(r,start);
                yield return Steps(r,1,new PlayerInput{X=-1,CrouchDashPressed=true});
                p.Enabled.Value=false;
                Check(Time.timeScale>0&&!r.Owned,"disable during dash freeze releases time control");
                p.Enabled.Value=true;
                pd.hasDoubleJump=doubleJump;
                p.RequireAbilities.Value=true;
                r.TestNoFreeze=true;
                yield return Place(r,start);
                Check(r.Motor.MaxDashes==(!pd.hasDash?0:doubleJump?2:1)&&r.Motor.EnableGlide==pd.hasBrolly,
                    "native unlocks select glide and dash capacity "+r.Motor.MaxDashes);
                bool walk=h.cState.inWalkZone,zone=h.cState.inConveyorZone;
                float belt=h.conveyorSpeed;
                try
                {
                    h.SetWalkZone(true);
                    yield return Steps(r,4,new PlayerInput{X=1});
                    Check(Mathf.Abs(r.Motor.SpeedX*s-h.GetWalkSpeed())<.01f,"walk zone respects native ground speed");
                    h.SetWalkZone(false);
                    yield return Place(r,start);
                    float initial=r.Motor.X;
                    h.SetConveyorSpeed(60*s); h.cState.inConveyorZone=true;
                    yield return Steps(r,18,default);
                    Check(r.Owned&&Mathf.Abs(r.Motor.X-initial-18)<.01f,"native conveyor zone carries exactly once");
                }
                finally { h.SetWalkZone(walk); h.SetConveyorSpeed(belt); h.cState.inConveyorZone=zone; }
                if(pd.hasBrolly)
                {
                    yield return Place(r,start);
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    Check(r.Pose.CloakOff&&r.JellyArt.Visible&&!r.JellyArt.Spread&&pd.CurrentCrestID==SummitCrest.Id,
                        "loose mantle shows cloakless pose without changing crest");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    Check(!r.Pose.CloakOff&&!r.JellyArt.Visible&&!r.Motor.Jelly.Active,"second toggle wears cloak");
                    yield return Steps(r,6,new PlayerInput{X=1});
                    float spawnX=r.Motor.X;
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    Check(r.Motor.Jelly.Active&&r.Motor.Jelly.X==spawnX&&r.Pose.CloakOff,"third toggle spawns at current location");
                    yield return Steps(r,1,AttackSample(r,true,false));
                    Check(r.Motor.Grounded&&r.Motor.PickingUp&&r.Motor.Jelly.Held&&!r.Motor.Gliding,
                        "ground attack grip picks up without opening glide");
                    yield return Steps(r,12,new PlayerInput{GrabHeld=true});
                    yield return Steps(r,8,new PlayerInput{GrabHeld=true,X=1});
                    Check(r.Pose.CloakOff&&r.JellyArt.Spread,"carried mantle unfolds over running pose");
                    Check(r.Motor.Grounded&&r.Motor.SpeedX==90&&r.Motor.Jelly.Held,"ground carry reaches running speed");
                    yield return Steps(r,1,new PlayerInput{GrabHeld=true,X=1,JumpPressed=true,JumpHeld=true});
                    Check(r.Motor.Jumped&&r.Motor.SpeedX==130&&r.Motor.SpeedY==105,"jump with jelly carries running momentum");
                    yield return Steps(r,1,new PlayerInput{GrabHeld=true,JumpHeld=true,DashPressed=true});
                    Check(!r.Motor.Dashing&&r.Motor.Jelly.Held&&r.Motor.Gliding&&r.Motor.SpeedY==105&&r.Motor.Dashes==r.Motor.MaxDashes,
                        "full hands keep jelly and preserve dash charges");
                    yield return Steps(r,1,new PlayerInput{GrabHeld=true,SummonPressed=true});
                    Check(!r.Motor.Jelly.Active&&!r.Motor.Gliding&&!r.Pose.CloakOff&&!r.JellyArt.Visible,
                        "wearing during glide works with grip held");
                    yield return Place(r,start+Vector2.up*9);
                    var gripKey=AttackSample(r,true,false);
                    yield return Steps(r,6,gripKey);
                    Check(!r.Motor.Gliding&&!r.Motor.Jelly.Active&&r.Motor.SpeedY< -100,"empty-handed attack grip preserves free fall");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    Check(r.Motor.Jelly.Active&&!r.Motor.Jelly.Held&&!r.Motor.Gliding&&r.JellyArt.Visible,
                        "summon creates a visible loose jelly without slowing descent");
                    yield return Steps(r,12,new PlayerInput{GrabHeld=true,GrabPressed=true,Y=1});
                    Check(r.Motor.PickingUp&&r.Motor.SpeedY==0&&!r.Motor.Gliding,"air pickup pauses descent for twelve ticks");
                    yield return Steps(r,1,new PlayerInput{GrabHeld=true,Y=1});
                    Check(!r.Motor.PickingUp&&r.Motor.Gliding&&r.Motor.SpeedY==0,"glide starts at rest after falling catch");
                    yield return Steps(r,32,new PlayerInput{GrabHeld=true,Y=1});
                    Check(r.Pose.CloakOff&&r.JellyArt.Spread,"airborne mantle replaces worn cloak and jelly");
                    Check(r.Motor.Jelly.Held&&r.Motor.Gliding&&r.Motor.SpeedY==-24&&r.Pose.Current==CrouchVisual.Phase.Glide&&r.Pose.Visible,
                        "catching jelly opens glide and enables slow descent");
                    h.EnterUpdraft(8);
                    yield return Steps(r,24,new PlayerInput{GrabHeld=true});
                    Check(r.Motor.SpeedY>0&&Mathf.Abs(r.Motor.SpeedY*s-8)<.01f,"glide uses native updraft speed");
                    yield return Steps(r,40,new PlayerInput{GrabHeld=true,Y=-1});
                    Check(r.Motor.SpeedY==-120,"down dives against the updraft");
                    h.ExitUpdraft();
                    yield return Steps(r,1,new PlayerInput{Y=-1});
                    Check(!r.Motor.Gliding&&!r.Motor.Jelly.Held&&r.Motor.Jelly.Active&&r.Motor.Jelly.SpeedX==0,
                        "down release drops the jelly and restores gravity");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true,GrabHeld=true});
                    Check(!r.Motor.Jelly.Active&&!r.JellyArt.Visible,"wear after drop does not immediately catch again");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true,GrabHeld=true});
                    Check(r.Motor.PickingUp&&r.Motor.Jelly.Held,"summon with grip held starts pickup in the same tick");
                    yield return Steps(r,20,new PlayerInput{GrabHeld=true});
                    yield return Steps(r,1,new PlayerInput{X=1});
                    Check(!r.Motor.Jelly.Held&&!r.Motor.Gliding&&r.Motor.Jelly.SpeedX==100&&r.Motor.SpeedX<0,"forward throw gives backward recoil");
                    r.Stop();
                    Check(!r.Pose.CloakOff&&!r.Pose.Visible,"leaving motor restores the original outfit");
                    Check(!r.JellyArt.Visible&&!r.Motor.Jelly.Active,"handoff clears jelly and renderer");
                }
                else
                {
                    yield return Place(r,start+Vector2.up*5);
                    yield return Steps(r,4,new PlayerInput{GrabHeld=true,GrabPressed=true,SummonPressed=true});
                    Check(!r.Motor.Gliding&&!r.Motor.Jelly.Active&&!r.JellyArt.Visible,"early save cannot summon locked jelly");
                }
                if(pd.hasDash&&pd.hasBrolly)
                {
                    yield return Place(r,start+Vector2.up*5);
                    yield return Steps(r,16,new PlayerInput{Y=1,DashPressed=true});
                    var open=AttackSample(r,true,false);
                    yield return Steps(r,1,open);
                    Check(open.GrabPressed&&!r.Motor.Gliding&&r.Motor.Action!="jelly-bump","empty grip after upward dash cannot bump");
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    yield return Steps(r,1,AttackSample(r,true,false));
                    yield return Steps(r,12,new PlayerInput{GrabHeld=true});
                    Check(r.Motor.Jelly.Held&&r.Motor.Gliding&&r.Motor.Action=="jelly-bump"&&r.Motor.SpeedY==240,
                        "actual grab catches summoned jelly and bumps after upward dash");
                    yield return Steps(r,8,new PlayerInput{GrabHeld=true});
                    yield return Steps(r,1,default);
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true});
                    yield return Steps(r,1,new PlayerInput{SummonPressed=true,GrabHeld=true});
                    yield return Steps(r,12,new PlayerInput{GrabHeld=true});
                    Check(r.Motor.SpeedY<240&&r.Motor.Action!="jelly-bump","same launch cannot bump twice");
                }
                if(doubleJump&&pd.hasDash)
                {
                    yield return Place(r,start+Vector2.up*10);
                    yield return Steps(r,18,new PlayerInput{X=1,DashPressed=true});
                    Check(r.Motor.Dashes==1&&!h.CanDoubleJump(),"first air dash leaves one charge and no native double jump");
                    yield return Steps(r,14,new PlayerInput{X=-1,DashPressed=true});
                    Check(!r.Motor.HasDash&&Bridge.AirDashed(h),"second air dash spends final charge");
                    yield return Steps(r,60,default);
                    Check(r.Motor.Grounded&&r.Motor.Dashes==2,"landing restores double capacity");
                }
                if(pd.hasHarpoonDash)
                {
                    yield return Place(r,start+Vector2.up*6);
                    h.AddSilk(pd.CurrentSilkMax,false);
                    h.FaceRight(); r.Motor.SetVelocity(325,0);
                    int silk=pd.silk,charges=r.Motor.Dashes;
                    h.harpoonDashFSM.SendEvent("DO MOVE");
                    yield return Steps(r,1,default);
                    Check(pd.silk<silk&&r.Motor.Dashes==charges&&r.Motor.SpeedX>300,
                        "native harpoon preserves same-direction momentum and consumes silk only vx="+r.Motor.SpeedX);
                    yield return new WaitForSeconds(.3f);
                }
                if(pd.hasSuperJump)
                {
                    ceiling=Box("roof",start+Vector2.up*21,new Vector2(14,1));
                    foreach(string mode in new[]{"jump","summon","dash","wall"})
                    {
                        yield return Place(r,start);
                        h.AddSilk(pd.CurrentSilkMax,false);
                        int silk=pd.silk;
                        var f=h.superJumpFSM;
                        f.SendEvent("DO MOVE");
                        float until=Time.time+4;
                        while(f.ActiveStateName!="Ground Charged"&&Time.time<until) yield return null;
                        f.SendEvent("BUTTON UP");
                        r.Motor.UseNativeAirDash();
                        while(f.ActiveStateName!="Dashing"&&Time.time<until) yield return null;
                        yield return null;
                        Check(!r.Owned&&r.Motor.Dashes==r.Motor.MaxDashes&&pd.silk<silk&&r.Body.linearVelocity.y>0&&
                            Mathf.Abs(r.Body.linearVelocity.x)<.01f,"native vertical launch refills only on takeoff");
                        if(mode=="wall")
                        {
                            wall=Box("launch wall",start+new Vector2(feetXOffset+4*b+2*s+.5f,12),new Vector2(1,14));
                            Physics2D.SyncTransforms();
                        }
                        if(mode=="dash") ActionSample(r,a.Dash,true,false,a.Left,a.Down);
                        else if(mode=="summon")
                        {
                            AttackSample(r,true,false);
                            Check(!r.Flight.Exiting,"empty grip cannot queue glide during vertical launch");
                            r.TestSummon=true;
                        }
                        else ActionSample(r,a.Jump,true,false,a.Right);
                        yield return Steps(r,1,default);
                        Check(mode=="jump"?r.Motor.Action=="soar-jump"&&r.Motor.SpeedX==170&&r.Motor.SpeedY==160:
                            mode=="wall"?r.Motor.Action=="wallbounce"&&r.Motor.SpeedX==-170:
                            mode=="summon"?r.Motor.Jelly.Active&&!r.Motor.Gliding:r.Motor.Dashing&&r.Motor.Dashes==r.Motor.MaxDashes-1,
                            "native launch exit "+mode+" actual="+r.Motor.Action);
                        if(mode=="dash")
                        {
                            yield return Steps(r,5,default);
                            Check(r.Motor.SpeedX< -160&&r.Motor.SpeedY< -160,"diagonal exit survives needle return and aim freeze");
                        }
                        if(wall!=null) { Object.Destroy(wall); wall=null; }
                        yield return Steps(r,18,default);
                    }
                    Object.Destroy(ceiling); ceiling=null;
                }
            }
            finally
            {
                pd.hasDoubleJump=doubleJump;
                r.TestLimit=int.MaxValue; r.Stop(); r.TestInput=null; r.TestNoFreeze=false;
                if(floor!=null) Object.Destroy(floor); if(wall!=null) Object.Destroy(wall); if(ceiling!=null) Object.Destroy(ceiling);
                if(slope!=null) Object.Destroy(slope);
                if(enemy!=null) Object.Destroy(enemy);
                if(prop!=null) Object.Destroy(prop);
                r.Body.position=origin; r.Body.linearVelocity=Vector2.zero;
                p.RequireAbilities.Value=require; p.Enabled.Value=enabled; p.DashOnly.Value=dashOnly; r.RefillOnAcquire=true;
                Physics2D.SyncTransforms();
                ToolItemManager.SetEquippedCrest(original);
                var afterSwitch=new SaveGameData(pd,SceneData.instance);
                SummitCrest.Load(afterSwitch);
                Check(afterSwitch.playerData.CurrentCrestID==original&&
                    (original==SummitCrest.Id||afterSwitch.playerData.PreviousCrestID==SummitCrest.Id),"switch-back survives save snapshot");
                ToolItemManager.SendEquippedChangedEvent(true);
                r.Update();
                Check(original==SummitCrest.Id||(!r.Eligible&&!r.Owned&&!Runtime.ReplacesAttack(h)),"unequip restores native motion and attack");
                var inactive=p.Bindings.Sample(_=>true,_=>true);
                Check(original==SummitCrest.Id||(inactive.Held==0&&inactive.Pressed==0),"unequip disables all custom bindings");
                var empty=AudioClip.Create("hornet_needolin_general_02",2205,1,22050,false);
                var originalClip=empty;
                NeedolinVoice.SelectClip(ref originalClip);
                Check(original==SummitCrest.Id||originalClip==empty,"other crests retain their own audio");
                Object.Destroy(empty);
                p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed+"; restored original position and settings.");
            }
        }
        internal static IEnumerator RunSaves(Plugin p)
        {
            yield return new WaitForSecondsRealtime(15);
            for(int slot=1;slot<=3;slot++)
            {
                float deadline=Time.realtimeSinceStartup+120;
                while(GameManager.UnsafeInstance==null||GameManager.UnsafeInstance.GameState!=GlobalEnums.GameState.MAIN_MENU)
                { if(Time.realtimeSinceStartup>deadline) { p.Report("SAVEAUDIT FAIL menu timeout"); yield break; } yield return null; }
                yield return new WaitForSecondsRealtime(3);
                p.Report("SAVEAUDIT loading copy slot="+slot);
                var gm=GameManager.instance;
                gm.ui.ContinueGame();
                bool? loaded=null;
                gm.LoadGame(slot,ok=>loaded=ok);
                while(!loaded.HasValue) { if(Time.realtimeSinceStartup>deadline) yield break; yield return null; }
                if(loaded!=true) { p.Report("SAVEAUDIT FAIL read slot="+slot); yield break; }
                // Test preparation only: use native ground wake-up instead of
                // waiting for a physical bench-exit button. Never save this change.
                int respawnType=gm.playerData.respawnType;
                gm.playerData.respawnType=0;
                gm.ContinueGame();
                deadline=Time.realtimeSinceStartup+120;
                while(!Ready()||PlayerData.instance.profileID!=slot)
                { if(Time.realtimeSinceStartup>deadline) { p.Report("SAVEAUDIT FAIL load timeout slot="+slot); yield break; } yield return null; }
                try { yield return Run(p); }
                finally { gm.playerData.respawnType=respawnType; }
                p.Report("SAVEAUDIT RESULT slot="+slot+" passed="+passed+" failed="+failed);
                yield return GameManager.instance.ReturnToMainMenu(false);
            }
            p.Report("SAVEAUDIT COMPLETE all three copied saves; returned without saving.");
        }
    }
    public class NeedleDetector : MonoBehaviour
    {
        internal int enters,exits;
        void OnTriggerEnter2D(Collider2D col) { if(col.CompareTag("Nail Attack")) enters++; }
        void OnTriggerExit2D(Collider2D col) { if(col.CompareTag("Nail Attack")) exits++; }
    }
}
