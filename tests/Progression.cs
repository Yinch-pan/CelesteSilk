#if DEVELOPER_TESTS
using System.Collections;
using CelesteSilk.Movement;
using UnityEngine;

namespace CelesteSilk
{
    internal static partial class IntegrationHarness
    {
        static void CheckMadeline(ToolCrest crest,InventoryToolCrestList pane)
        {
            var slots=crest.Slots;
            Check(slots.Length==6&&slots[0].Type==ToolItemType.Skill&&slots[0].AttackBinding==AttackToolBinding.Neutral&&
                slots[1].Type==ToolItemType.Red&&slots[1].AttackBinding==AttackToolBinding.Up&&
                slots[2].Type==ToolItemType.Blue&&slots[3].Type==ToolItemType.Blue&&
                slots[4].Type==ToolItemType.Yellow&&slots[5].Type==ToolItemType.Yellow,
                "six slots with neutral skill, up tool, paired blue and yellow sockets");
            // The skill belongs in the hollow at (50%, 36%) in the sprite,
            // above both yellow slots. The tool must clear the summit star.
            var peak=crest.CrestSprite;
            var hollow=(new Vector2(peak.rect.width*.5f,peak.rect.height*.36f)-peak.pivot)/peak.pixelsPerUnit;
            float starTop=(peak.rect.height*.825f-peak.pivot.y)/peak.pixelsPerUnit;
            Check(Vector2.Distance(slots[0].Position,hollow)<.05f&&
                slots[0].Position.y>Mathf.Max(slots[4].Position.y,slots[5].Position.y)&&
                slots[1].Position.y>starTop+.8f,"silk skill inside the mountain and red tool above the star");
            var active=new InventoryToolCrestSlot[6];
            foreach(var slot in pane.GetComponentsInChildren<InventoryToolCrestSlot>(true))
                if(slot.Crest!=null&&slot.Crest.CrestData==crest&&slot.gameObject.activeSelf)
                    active[slot.SlotIndex]=slot;
            bool linked=true;
            int links=0;
            for(int i=0;i<slots.Length;i++)
            {
                var s=slots[i];
                int d=0;
                foreach(int j in new[]{s.NavUpIndex,s.NavDownIndex,s.NavLeftIndex,s.NavRightIndex})
                {
                    if(j>=0)
                    {
                        links++;
                        linked&=active[i]!=null&&active[j]!=null&&active[i].Selectables[d]==active[j]&&
                            active[j].Selectables[d^1]==active[i];
                    }
                    d++;
                }
            }
            Check(linked&&links==14,"all seven menu connections are bidirectional in the native pane");
            Check(System.Array.TrueForAll(slots,s=>!s.IsLocked)&&crest.SaveData.Slots.TrueForAll(s=>s.IsUnlocked)&&
                  System.Array.TrueForAll(active,s=>s!=null&&!s.IsLocked),"all six slots open in template, save and tools pane");
            var architect=ToolItemManager.GetCrestByName("Toolmaster");
            var hint=crest.CustomButtonCombo;
            string label=hint.PromptText.ToString();
            Check(crest.HasCustomAction&&hint.DirectionModifier==AttackToolBinding.Up&&
                hint.ActionButton==architect.CustomButtonCombo.ActionButton&&!hint.ShowHold&&
                (label=="恢复冲刺"||label=="恢復衝刺"||label=="Restore Dash"),"native Up + Bind prompt "+label);
            var description=active[0].Crest.Description;
            var field=(TMProOld.TextMeshPro)HarmonyLib.AccessTools.Field(typeof(InventoryToolCrestList),"crestDescriptionDisplay").GetValue(pane);
            var rect=field.rectTransform.rect;
            var dims=field.GetPreferredValues(description,rect.width,rect.height);
            Check(dims.x>0&&dims.y>0&&dims.x<=rect.width+.01f&&dims.y<=rect.height+.01f,
                "crest description fits native text box "+dims+" within "+rect.size);
            var combo=(InventoryItemComboButtonPromptDisplay)HarmonyLib.AccessTools.Field(typeof(InventoryToolCrestList),"comboButtonPromptDisplay").GetValue(pane);
            var prompt=(TMProOld.TMP_Text)HarmonyLib.AccessTools.Field(typeof(InventoryItemComboButtonPromptDisplay),"promptText").GetValue(combo);
            var up=(GameObject)HarmonyLib.AccessTools.Field(typeof(InventoryItemComboButtonPromptDisplay),"modifierUp").GetValue(combo);
            combo.Show(hint);
            Check(up.activeSelf&&prompt.text==label,"native combo row displays Up and localized action");
            combo.Hide();
            Check(description.Contains(plugin.DashRefillCost.Value.ToString())&&
                (description.Contains("治疗键")||description.Contains("治療鍵")||description.Contains("tap Bind")),
                "native crest entry shows Bind and current cost");
            var equip=crest.EquipText.ToString();
            Check(equip=="装备蔚蓝"||equip=="裝備蔚藍"||equip=="Equip Madeline","localized equip action "+equip);
            var titles=(TMProOld.TextMeshPro[])HarmonyLib.AccessTools.Field(typeof(InventoryToolCrestList),"crestNameDisplays").GetValue(pane);
            bool covered=titles.Length>0;
            foreach(var title in titles)
                foreach(char ch in crest.DisplayName.ToString()+equip)
                    if(ch!=' ') covered&=title.font.HasCharacter(ch,true);
            foreach(char ch in description)
                if(!char.IsWhiteSpace(ch)) covered&=field.font.HasCharacter(ch,true);
            foreach(char ch in label)
                if(!char.IsWhiteSpace(ch)) covered&=prompt.font.HasCharacter(ch,true);
            Check(covered,"crest name, description, hint and equip glyphs exist in the menu font or its fallbacks");
            var test=new ToolCrestsData();
            foreach(int vacant in new[]{-1,5,6})
            {
                var old=new System.Collections.Generic.List<ToolCrestsData.SlotData>();
                for(int i=0;i<7;i++) old.Add(new ToolCrestsData.SlotData{IsUnlocked=i!=2,EquippedTool=i==vacant||i==2?"":i.ToString()});
                test.SetData(SummitCrest.Id,new ToolCrestsData.Data{IsUnlocked=true,Slots=old});
                SummitCrest.MigrateSlots(test);
                var data=test.GetData(SummitCrest.Id);
                SummitCrest.MigrateSlots(test);
                Check(data.IsUnlocked&&data.Slots.Count==6&&data.Slots.TrueForAll(s=>s.IsUnlocked)&&
                    data.Slots[0].EquippedTool=="0"&&data.Slots[1].EquippedTool=="1"&&data.Slots[3].EquippedTool=="3"&&
                    data.Slots[4].EquippedTool==(vacant==5?"4":"5")&&data.Slots[5].EquippedTool==(vacant==6?"4":"6")&&
                    old.Count==7&&test.GetData(SummitCrest.Id).Slots==data.Slots,
                    "seven-slot migration opens all slots and preserves yellow priority, vacant="+vacant);
            }
            var six=new System.Collections.Generic.List<ToolCrestsData.SlotData>();
            for(int i=0;i<6;i++) six.Add(new ToolCrestsData.SlotData{IsUnlocked=i!=2&&i!=3,EquippedTool=i.ToString()});
            var legacy=new ToolCrestsData.Data{IsUnlocked=true,Slots=six};
            test.SetData(SummitCrest.Id,legacy);
            test.SetData("Wanderer",legacy);
            SummitCrest.MigrateSlots(test);
            var migrated=test.GetData(SummitCrest.Id).Slots;
            SummitCrest.MigrateSlots(test);
            Check(migrated.Count==6&&migrated.TrueForAll(s=>s.IsUnlocked)&&
                  migrated==test.GetData(SummitCrest.Id).Slots&&migrated[2].EquippedTool=="2"&&migrated[3].EquippedTool=="3"&&
                  !test.GetData("Wanderer").Slots[2].IsUnlocked&&!six[3].IsUnlocked,
                  "six-slot migration is idempotent and leaves native crests unchanged");
        }
        static bool HasGreenFacet(Sprite? sprite)
        {
            if(sprite==null) return false;
            var previous=RenderTexture.active;
            var source=sprite.texture;
            var rt=RenderTexture.GetTemporary(source.width,source.height);
            var pixel=new Texture2D(1,1,TextureFormat.RGBA32,false);
            try
            {
                Graphics.Blit(source,rt);
                RenderTexture.active=rt;
                int offset=source.width==128?9:10;
                pixel.ReadPixels(new Rect(source.width/2+offset,source.height/2+offset,1,1),0,0);
                var c=pixel.GetPixel(0,0);
                return c.g>c.r+.15f&&c.g>c.b+.15f&&c.a>.9f;
            }
            finally { RenderTexture.active=previous; RenderTexture.ReleaseTemporary(rt); Object.Destroy(pixel); }
        }
        static void CheckRefillClip()
        {
            var sound=new RefillSound();
            var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"Refill-"+System.Guid.NewGuid().ToString("N")+".wav");
            try
            {
                sound.Load(path);
                var clip=sound.Clip;
                var pcm=clip==null?System.Array.Empty<float>():new float[clip.samples*clip.channels];
                Check(clip!=null&&clip.GetData(pcm,0)&&System.Array.Exists(pcm,v=>Mathf.Abs(v)>.1f)&&
                    System.Array.TrueForAll(pcm,v=>Mathf.Abs(v)<1),"embedded crystal has signal and no clipping, frames="+clip?.samples+" rate="+clip?.frequency+" channels="+clip?.channels);
                System.IO.File.WriteAllBytes(path,new byte[12]);
                sound.Load(path);
                Check(sound.Clip?.name=="Madeline CrystalPulse","invalid WAV falls back to crystal");
                using(var sample=typeof(IntegrationHarness).Assembly.GetManifestResourceStream("CelesteSilk.CrystalPulse.wav"))
                using(var output=System.IO.File.Create(path)) sample!.CopyTo(output);
                sound.Load(path);
                Check(sound.Clip?.name=="Madeline DashRefill","optional local refill sample loaded");
            }
            finally {sound.Dispose();System.IO.File.Delete(path);}
        }
        static IEnumerator SilkRefills(Runtime r)
        {
            var h=r.Hero;var pd=h.playerData;var m=r.Motor;
            int silk=pd.silk,cost=plugin.DashRefillCost.Value,hp=pd.health;
            var input=Bridge.Input(h).inputActions;
            var bind=PlayMakerFSM.FindFsmOnGameObject(h.gameObject,"Bind");
            bool locked=pd.disableSilkAbilities,prevent=h.cState.preventDash,hasDash=pd.hasDash;
            var start=new Vector2(-40,-32);
            var refill=new PlayerInput{RefillPressed=true};
            bool hud=plugin.Hud.Value;
            var sound=plugin.RefillSound;
            float volume=plugin.RefillVolume.Value;
            SpriteRenderer? Flash() => h.transform.Find("Summit silk refill")?.GetComponent<SpriteRenderer>();
            GameObject? floor=null,wall=null;
            try
            {
                plugin.Hud.Value=true;
                CheckRefillClip();
                TestVoice(plugin,h);
                Check(sound.Clip!=null&&volume>0&&h.GetComponent<AudioSource>().isActiveAndEnabled,"hero audio source ready for crystal");
                Check(cost==3,"default Up + Bind costs three silk");
                plugin.RequireAbilities.Value=true;
                pd.hasDash=false;
                yield return Place(r,start);
                pd.silk=9;
                yield return Steps(r,1,refill);
                Check(m.MaxDashes==0&&pd.silk==9,"no purchase before dash unlock");
                pd.hasDash=true;
                foreach(int capacity in new[]{1,2})
                {
                    int plays=sound.Plays;
                    pd.hasDoubleJump=capacity==2;
                    yield return Place(r,start);
                    pd.silk=9;
                    var pressed=ActionSample(r,input.Cast,true,false,input.Up);
                    Check(pressed.RefillPressed&&bind.ActiveStateName=="Idle","Up + Bind intercepted at capacity "+capacity);
                    yield return Steps(r,1,pressed);
                    Check(m.Dashes==capacity&&pd.silk==9,"no charge at full capacity "+capacity);
                    m.UseNativeAirDash();m.UseNativeAirDash();
                    pd.silk=2;
                    yield return Steps(r,1,ActionSample(r,input.Cast,true,false,input.Up));
                    Check(m.Dashes==0&&pd.silk==2,"insufficient silk leaves both resources intact "+capacity);
                    Check(Flash()?.enabled!=true,"full and insufficient attempts show no flash "+capacity);
                    Check(sound.Plays==plays,"failed purchases are silent "+capacity);
                    pd.silk=9;
                    yield return Steps(r,1,ActionSample(r,input.Cast,true,false,input.Up));
                    Check(m.Dashes==1&&pd.silk==6&&!h.GetAirdashed()&&!m.Dashing&&r.Owned,
                        "first purchase capacity="+capacity+" dash="+m.Dashes+" silk="+pd.silk+" tools="+ToolItemManager.ActiveState+" locked="+pd.disableSilkAbilities);
                    var flash=Flash();
                    var trim=GameObject.Find("Summit orb trim");
                    var first=trim?.transform.Find("Dash");
                    var second=trim?.transform.Find("Second dash");
                    Check(flash!=null&&flash.enabled&&flash.sprite!=null&&flash.color.a>.9f&&
                        flash.sortingLayerID==r.Pose.CurrentRenderer.sortingLayerID&&flash.sortingOrder>r.Pose.CurrentRenderer.sortingOrder&&
                        flash.bounds.center.y>(m.Y+m.Height)*r.Scale,"one visible crystal above hero "+capacity);
                    Check(first!=null&&second!=null&&first.localScale.x>1&&second.localScale.x==1,"first HUD gem pulses alone "+capacity);
                    Check(flash!=null&&HasGreenFacet(flash.sprite)&&first!=null&&HasGreenFacet(first.GetComponent<SpriteRenderer>().sprite),
                        "green facets on head flash and HUD crystal "+capacity);
                    Check(sound.Plays==plays+1,"one sound on first flash "+capacity);
                    yield return Steps(r,5,ActionSample(r,input.Cast,true,true,input.Up));
                    Check(m.Dashes==1&&pd.silk==6&&bind.ActiveStateName=="Idle"&&!h.cState.isBinding,"held combo does not repeat or heal "+capacity);
                    Check(sound.Plays==plays+1,"held input does not replay sound "+capacity);
                    yield return Steps(r,1,ActionSample(r,input.Cast,true,false,input.Up));
                    Check(m.Dashes==capacity&&pd.silk==9-3*capacity,"second press respects cap "+capacity);
                    Check(sound.Plays==plays+capacity,"one sound per purchased charge "+capacity);
                    if(capacity==2)
                    {
                        Check(second!=null&&HasGreenFacet(second.GetComponent<SpriteRenderer>().sprite),"second HUD crystal lights green");
                        Check(flash==Flash()&&flash!.enabled&&first!=null&&second!=null&&first.localScale.x==1&&second.localScale.x>1,
                            "second refill reuses crystal and pulses only second gem");
                    }
                    yield return Steps(r,1,new PlayerInput{DashPressed=true,Y=1});
                    Check(m.DashStarted&&m.Dashes==capacity-1&&pd.silk==9-3*capacity,"purchased dash launches "+capacity);
                    Check(flash!=null&&flash.enabled,"immediate dash keeps feedback visible "+capacity);
                    yield return Steps(r,19,default);
                    Check(flash!=null&&!flash.enabled&&first!=null&&second!=null&&first.localScale.x==1&&second.localScale.x==1,
                        "flash expires and HUD returns to normal "+capacity);
                }
                yield return Place(r,start);
                m.UseNativeAirDash();m.UseNativeAirDash();pd.silk=6;
                pd.disableSilkAbilities=true;
                yield return Steps(r,1,refill);
                Check(pd.silk==6&&m.Dashes==0,"silk lock prevents purchase");
                pd.disableSilkAbilities=false;
                h.cState.preventDash=true;
                r.TrySilkRefill();
                Check(pd.silk==6&&m.Dashes==0,"dash lock prevents purchase");
                h.cState.preventDash=false;
                plugin.DashRefillCost.Value=6;
                Check(ToolItemManager.GetCrestByName(SummitCrest.Id).Description.ToString().Contains("6"),
                    "equipped description reflects adjusted cost");
                int beforeMute=sound.Plays;
                plugin.RefillVolume.Value=0;
                pd.silk=6;
                yield return Steps(r,1,refill);
                Check(sound.Plays==beforeMute&&Flash()?.enabled==true,"zero volume keeps flash and silences refill");
                plugin.RefillVolume.Value=volume;
                Check(pd.silk==0&&m.Dashes==1,"configured cost and exact balance");
                plugin.DashRefillCost.Value=3;
                yield return Place(r,start);
                m.UseNativeAirDash();m.UseNativeAirDash();pd.silk=3;
                yield return Steps(r,2,new PlayerInput{RefillPressed=true,DashPressed=true,X=1});
                Check(m.Dashing&&m.Dashes==0&&pd.silk==0,"simultaneous refill and buffered dash spend once");
                yield return Place(r,start);
                wall=Box("refill wall",start+r.FeetOffset+new Vector2(4*r.BodyUnit+2.65f*r.Scale,0),new Vector2(4*r.Scale,200*r.Scale));
                Physics2D.SyncTransforms();
                plugin.RequireAbilities.Value=false;
                yield return Steps(r,8,new PlayerInput{X=1,GrabHeld=true});
                plugin.Hud.Value=false;
                m.UseNativeAirDash();m.UseNativeAirDash();pd.silk=6;
                yield return Steps(r,1,ActionSample(r,input.Cast,true,false,input.Up,input.Right,input.Attack));
                Check(m.State==PlayerMotion.Climb&&m.Dashes==1&&pd.silk==3,"silk purchase keeps wall grip");
                Check(Flash()?.enabled==true&&GameObject.Find("Summit orb trim")==null,"wall flash with HUD off");
                Check(sound.Plays==beforeMute+2,"buffered dash and HUD-off wall refill both play");
                plugin.Hud.Value=true;
                wall.SetActive(false);
                floor=Box("refill floor",start+r.FeetOffset-Vector2.up*r.Scale,new Vector2(20,2*r.Scale));
                yield return Place(r,start);
                pd.silk=6;m.UseNativeAirDash();
                yield return Steps(r,1,ActionSample(r,input.Cast,true,false,input.Up));
                Check(m.Grounded&&m.Dashes==2&&pd.silk==6&&bind.ActiveStateName=="Idle","natural ground refill takes priority");
                Check(Flash()?.enabled!=true,"control reset clears flash and free landing refill stays quiet");
                Check(sound.Plays==beforeMute+2,"free landing refill does not play crystal");
                pd.health=pd.maxHealth-3; pd.silk=9;
                var heal=ActionSample(r,input.Cast,true,false);
                Check(!heal.RefillPressed&&bind.ActiveStateName!="Idle","Bind alone enters native heal flow "+bind.ActiveStateName);
                yield return WaitForFlow(()=>bind.ActiveStateName=="Idle","native heal");
                Check(pd.health==pd.maxHealth&&pd.silk==0,"ordinary Bind heals at native cost hp="+pd.health+" silk="+pd.silk);
                var architect=ToolItemManager.GetCrestByName("Toolmaster");
                var pin=ToolItemManager.GetToolByName("Straight Pin");
                var oldCrest=architect.SaveData; var oldPin=pin.SavedData; int shards=pd.ShellShards;
                try
                {
                    var slots=new System.Collections.Generic.List<ToolCrestsData.SlotData>();
                    bool assigned=false;
                    foreach(var slot in architect.Slots)
                    {
                        bool use=!assigned&&slot.Type==ToolItemType.Red;
                        slots.Add(new ToolCrestsData.SlotData{IsUnlocked=true,EquippedTool=use?pin.name:""});
                        assigned|=use;
                    }
                    architect.SaveData=new ToolCrestsData.Data{IsUnlocked=true,Slots=slots};
                    var empty=oldPin;empty.AmountLeft=0;pin.SavedData=empty;
                    pd.ShellShards=100;pd.silk=9;
                    ToolItemManager.SetEquippedCrest(architect.name);
                    ToolItemManager.SendEquippedChangedEvent(true);
                    r.Update();
                    var craft=ActionSample(r,input.Cast,true,false,input.Up);
                    Check(!craft.RefillPressed&&!Runtime.Enabled&&bind.ActiveStateName!="Idle","Architect keeps Up + Bind "+bind.ActiveStateName);
                    yield return WaitForFlow(()=>bind.ActiveStateName=="Idle","native quick craft");
                    Check(pin.SavedData.AmountLeft>0&&pd.silk<9,"Architect replenishes pins="+pin.SavedData.AmountLeft+" silk="+pd.silk);
                }
                finally
                {
                    ToolItemManager.SetEquippedCrest(SummitCrest.Id);
                    architect.SaveData=oldCrest;pin.SavedData=oldPin;pd.ShellShards=shards;
                    ToolItemManager.SendEquippedChangedEvent(true);
                }
            }
            finally
            {
                if(wall!=null)Object.Destroy(wall);
                if(floor!=null)Object.Destroy(floor);
                plugin.Hud.Value=hud;
                plugin.RefillVolume.Value=volume;
                plugin.DashRefillCost.Value=cost;
                pd.health=hp;pd.silk=silk; pd.hasDash=hasDash;pd.disableSilkAbilities=locked;h.cState.preventDash=prevent;
            }
        }
        static IEnumerator WaitForFlow(System.Func<bool> ready,string label,float seconds=18)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!ready()&&Time.realtimeSinceStartup<deadline) yield return null;
            var h=HeroController.instance;
            Check(ready(),"flow "+label+" scene="+GameManager.instance.sceneName+" route="+Runtime.Current?.Route+
                " owned="+Runtime.Current?.Owned+" state="+h?.hero_state);
        }
        static bool Playing() => Ready()&&Runtime.Current?.Owned==true&&Runtime.Current.Eligible;
        static IEnumerator PlatformChecks(Runtime r,GameObject floor,Vector2 spawn)
        {
            var m=r.Motor;
            float s=r.Scale;
            var saved=floor.transform.position;
            var obstacle=Box("moving support obstacle",Vector2.zero,Vector2.one);
            var box=obstacle.GetComponent<BoxCollider2D>();
            try
            {
                foreach(int side in new[]{-1,1})
                {
                    floor.transform.position=saved;
                    obstacle.transform.position=spawn+r.FeetOffset+new Vector2(side*(4*r.BodyUnit+4*s),10*s);
                    box.size=new Vector2(2*s,20*s);
                    yield return Place(r,spawn);
                    r.World.Transport(m,Time.fixedDeltaTime);
                    float x=m.X;
                    floor.transform.position+=Vector3.right*(side*32*s);
                    Physics2D.SyncTransforms();
                    bool fit=r.World.Transport(m,Time.fixedDeltaTime);
                    float carried=(m.X-x)*side;
                    Check(fit&&carried>2.9f&&carried<3.5f&&!m.Overlapping(r.World)&&m.LiftX==0,
                        "moving support stops at thin wall side="+side+" dx="+carried);
                }
                floor.transform.position=saved;
                obstacle.transform.position=spawn+r.FeetOffset+Vector2.up*(11*r.BodyUnit+3*s);
                box.size=new Vector2(30*s,2*s);
                yield return Place(r,spawn);
                r.World.Transport(m,Time.fixedDeltaTime);
                float y=m.Y;
                floor.transform.position+=Vector3.up*(4*s);
                Physics2D.SyncTransforms();
                Check(r.World.Transport(m,Time.fixedDeltaTime)&&m.Ducking&&!m.Overlapping(r.World)&&Mathf.Abs(m.Y-y-4)<.01f,
                    "moving support crouches under ceiling");
                floor.transform.position=saved;
                Physics2D.SyncTransforms();
                Check(r.World.Transport(m,Time.fixedDeltaTime)&&Mathf.Abs(m.Y-y)<.01f,"moving support descends once");
                yield return Place(r,spawn);
                Check(!m.Ducking,"moving support headroom allows standing");
                r.World.Transport(m,Time.fixedDeltaTime);
                floor.transform.position+=Vector3.up*(11*r.BodyUnit);
                Physics2D.SyncTransforms();
                r.BeforePhysics();
                Check(!r.Owned&&r.Body.bodyType==RigidbodyType2D.Dynamic&&Mathf.Abs(r.Body.position.y-spawn.y)<s,
                    "moving support impossible squeeze hands off without teleport");
            }
            finally
            {
                obstacle.SetActive(false); Object.Destroy(obstacle);
                floor.transform.position=saved;
                Physics2D.SyncTransforms();
            }
        }
        static IEnumerator Early(Plugin p,GameManager gm,string original)
        {
            plugin=p;passed=failed=0;
            yield return WaitForFlow(()=>gm.GameState==GlobalEnums.GameState.PLAYING&&Ready(),"opening",40);
            if(!Ready()||CheatManager.AllowSaving) yield break;
            yield return new WaitForSeconds(1);
            var pd=PlayerData.instance;
            Check(original!=SummitCrest.Id&&ToolItemManager.GetCrestByName(original)!=null,"flow original crest readable without mod");
            Check(!pd.hasDash&&!pd.hasDoubleJump&&!pd.hasBrolly&&!pd.hasWalljump&&p.RequireAbilities.Value,
                "flow opening abilities locked");
            SummitCrest.Prepare();
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            yield return WaitForFlow(Playing,"opening equip");
            if(!Playing()) yield break;
            var r=Runtime.Current!;var h=r.Hero;var m=r.Motor;
            var spawn=r.Body.position;
            r.TestNoFreeze=true;
            try
            {
                yield return Steps(r,6,new PlayerInput{DashPressed=true,SummonPressed=true,GrabHeld=true});
                Check(m.MaxDashes==0&&!m.Dashing&&!m.Jelly.Active&&!m.EnableWallJump&&!Runtime.ReplacesAttack(h),"flow locked inputs do not bypass progression");
                var slash=HarmonyLib.AccessTools.Method(typeof(HeroController),"DoAttack");
                slash.Invoke(h,null);
                Check(h.cState.attacking,"flow native slash before dash");
                yield return Steps(r,50,default);
                var data=RoundTrip(gm);
                Check(data.playerData.CurrentCrestID==original&&!data.playerData.hasDash,"save early native fallback="+data.playerData.CurrentCrestID);
                SummitCrest.Load(data);
                Check(data.playerData.CurrentCrestID==SummitCrest.Id&&!data.playerData.hasDash,"save early restore without granting abilities");
                pd.hasDash=true;
                yield return Steps(r,1,default);
                slash.Invoke(h,null);
                Check(!h.cState.attacking&&Runtime.ReplacesAttack(h)&&m.MaxDashes==1&&m.Dashes==1,"flow dash unlock replaces slash immediately");
                yield return Steps(r,5,new PlayerInput{Y=1,DashPressed=true});
                Check(m.Dashing&&m.SpeedY>0&&m.Dashes==0,"flow single charge spent");
                yield return Steps(r,14,default);
                pd.hasDoubleJump=true;
                yield return Steps(r,1,default);
                Check(!m.Grounded&&m.MaxDashes==2&&m.Dashes==1,"flow second unlock adds only one charge in air");
                yield return Steps(r,5,new PlayerInput{Y=1,DashPressed=true});
                Check(m.Dashing&&m.Dashes==0,"flow second charge usable");
                yield return Place(r,spawn);
                pd.hasWalljump=pd.hasBrolly=true;
                yield return Steps(r,2,new PlayerInput{SummonPressed=true});
                Check(m.EnableWallJump&&m.Jelly.Active&&m.Dashes==2,"flow cloak and wall unlock without re-equip");
                ToolItemManager.SetEquippedCrest(original);
                ToolItemManager.SendEquippedChangedEvent(true);
                yield return new WaitForSeconds(.2f);
                Check(!Runtime.Enabled&&!r.Owned&&!m.Jelly.Active&&!Runtime.ReplacesAttack(h),"flow switching back clears cloak and restores native control");
                slash.Invoke(h,null);
                Check(h.cState.attacking,"flow native slash on original crest");
            }
            finally {p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);}
        }
        static SaveGameData RoundTrip(GameManager gm)
        {
            var bytes=gm.GetBytesForSaveData(new SaveGameData(PlayerData.instance,SceneData.instance));
            return SaveDataUtility.DeserializeSaveData<SaveGameData>(gm.GetJsonForSaveBytes(bytes));
        }
        static IEnumerator Flow(Plugin p,GameManager gm)
        {
            plugin=p;passed=failed=0;
            yield return WaitForFlow(()=>gm.GameState==GlobalEnums.GameState.PLAYING&&Ready(),"fixture",40);
            if(!Ready()) yield break;
            yield return new WaitForSeconds(1);
            var pd=PlayerData.instance;
            Check(!CheatManager.AllowSaving&&p.RequireAbilities.Value&&p.DashOnly.Value,"flow save writes disabled and progression enabled");
            if(CheatManager.AllowSaving||pd.permadeathMode!=0) yield break;
            string original=pd.CurrentCrestID;
            SummitCrest.Prepare();
            ToolItemManager.SetEquippedCrest(SummitCrest.Id);
            ToolItemManager.SendEquippedChangedEvent(true);
            yield return WaitForFlow(Playing,"equipped");
            if(!Playing()) yield break;
            var r=Runtime.Current!;var h=r.Hero;
            var spawn=r.Body.position;
            try
            {
                var tools=new System.Collections.Generic.List<string>();
                foreach(var slot in ToolItemManager.GetCrestByName(SummitCrest.Id).Slots)
                    tools.Add(slot.Type==ToolItemType.Skill?"Silk Spear":"");
                ToolItemManager.SetEquippedTools(SummitCrest.Id,tools);
                ToolItemManager.SendEquippedChangedEvent(true);
                var saved=RoundTrip(gm);
                Check(saved.playerData.CurrentCrestID==original&&pd.CurrentCrestID==SummitCrest.Id,"save native fallback="+saved.playerData.CurrentCrestID);
                ToolItemManager.AutoEquip(ToolItemManager.GetCrestByName(original),true,false);
                yield return new WaitForSeconds(.2f);
                Check(!r.Owned&&pd.IsCurrentCrestTemp&&!Runtime.ReplacesAttack(h),"native temporary crest controls movement and attack");
                pd.OnBeforeSave();
                Check(pd.CurrentCrestID==SummitCrest.Id&&!pd.IsCurrentCrestTemp,"save native temporary override ends before snapshot");
                // Reproduce the completed OnBeforeSave swap for the Slab fight.
                pd.CurrentCrestID="Cloakless";
                pd.PreviousCrestID=SummitCrest.Id;
                var temp=RoundTrip(gm);
                string back=temp.playerData.PreviousCrestID;
                Check(back!=temp.playerData.CurrentCrestID&&back!=SummitCrest.Id&&temp.playerData.ToolEquips.GetData(back).IsUnlocked,
                    "save temporary crest fallback="+back+" active="+temp.playerData.CurrentCrestID);
                SummitCrest.Load(temp);
                Check(temp.playerData.CurrentCrestID=="Cloakless"&&temp.playerData.PreviousCrestID==SummitCrest.Id,"save mod restores previous through Cloakless");
                ToolItemManager.AutoEquip((ToolCrest)null!,false,false);
                yield return WaitForFlow(Playing,"story returns to Madeline");
                if(!Playing()) yield break;
                r.TestNoFreeze=true;
                yield return Place(r,spawn+Vector2.up*2);
                yield return Steps(r,2,new PlayerInput{SummonPressed=true,GrabHeld=true});
                Check(r.Motor.Jelly.Active,"flow cloak active before cutscene");
                h.RelinquishControl();
                yield return new WaitForSeconds(.2f);
                Check(!r.Owned&&!r.Motor.Jelly.Active&&!r.JellyArt.Visible&&r.Body.bodyType==RigidbodyType2D.Dynamic,
                    "flow cutscene releases detached cloak and physics");
                Check(r.ShowResources,"native handoff preserves the dash count for the worn cloak");
                h.RegainControl();
                yield return WaitForFlow(Playing,"cutscene exit");
                if(!Playing()) yield break;
                h.IsSwimming();
                r.Update();
                Check(!r.Owned&&r.Route==MotionRoute.NativeAction,"flow swimming releases motor");
                h.NotSwimming();
                yield return WaitForFlow(Playing,"swimming exit");
                yield return Place(r,spawn);
                h.SetHazardRespawn(spawn,true);
                yield return Steps(r,5,new PlayerInput{Y=1,DashPressed=true});
                Check(r.Motor.Dashing,"flow entered dash before hazard");
                h.StartCoroutine((IEnumerator)HarmonyLib.AccessTools.Method(typeof(HeroController),"DieFromHazard")
                    .Invoke(h,new object[]{GlobalEnums.HazardType.SPIKES,0f}));
                yield return null;yield return null;
                Check(!r.Owned&&h.cState.hazardDeath&&r.Body.gravityScale==0,"recovery hazard gravity="+r.Body.gravityScale+" owned="+r.Owned);
                yield return WaitForFlow(Playing,"hazard recovery");
                if(!Playing()) yield break;
                Check(!r.Motor.Dashing&&r.Motor.Dashes==r.Motor.MaxDashes,"recovery no stale dash after spikes");
                yield return Place(r,spawn+Vector2.up*2);
                yield return Steps(r,2,new PlayerInput{SummonPressed=true,GrabHeld=true});
                pd.health=0;
                h.StartCoroutine((IEnumerator)HarmonyLib.AccessTools.Method(typeof(HeroController),"Die")
                    .Invoke(h,new object[]{false,false}));
                yield return null;yield return null;
                Check(h.cState.dead&&!r.Owned&&!r.Motor.Jelly.Active&&r.Body.bodyType==RigidbodyType2D.Kinematic,
                    "recovery death body="+r.Body.bodyType+" gravity="+r.Body.gravityScale+" owned="+r.Owned);
                yield return WaitForFlow(Playing,"death respawn",35);
                if(!Playing()) yield break;
                var restored=Runtime.Current!;
                Check(pd.health>0&&pd.CurrentCrestID==SummitCrest.Id&&restored.Motor.Dashes==restored.Motor.MaxDashes,"recovery respawn life and charges");
                yield return Steps(restored,5,new PlayerInput{Y=1,DashPressed=true});
                Check(restored.Motor.Dashing&&restored.Motor.SpeedY>0,"recovery upward dash after respawn");
                gm.ChangeToScene("Cog_Dancers","left1",0);
                yield return WaitForFlow(()=>gm.sceneName=="Cog_Dancers"&&Playing(),"door transition",30);
                if(!Playing()) yield break;
                var next=Runtime.Current!;
                Check(next.Motor.Dashes==next.Motor.MaxDashes&&!next.Motor.Dashing&&!next.Motor.Jelly.Active,"recovery room entry resets transient state");
                yield return gm.ReturnToMainMenu(false);
                while(GameManager.UnsafeInstance==null||GameManager.UnsafeInstance.GameState!=GlobalEnums.GameState.MAIN_MENU)yield return null;
                yield return new WaitForSecondsRealtime(3);
                gm=GameManager.instance;
                saved.playerData.respawnType=1;
                gm.LoadGameFromUI(4,saved);
                yield return WaitForFlow(()=>gm.sceneName==saved.playerData.respawnScene&&HeroController.instance!=null,"bench load",35);
                yield return new WaitForSecondsRealtime(1);
                var bench=PlayMakerFSM.FindFsmOnGameObject(GameObject.Find(saved.playerData.respawnMarkerName),"Bench Control");
                if(bench==null) {Check(false,"flow bench not found");yield break;}
                yield return WaitForFlow(()=>bench.ActiveStateName=="Resting"&&Runtime.Current?.Owned==false,"bench holds control");
                // Simulate the bench's right input, preserving its get-up animation.
                bench.SendEvent("GET RIGHT");
                yield return WaitForFlow(()=>gm.GameState==GlobalEnums.GameState.PLAYING&&Playing(),"reload with Madeline",35);
                if(!Playing()) yield break;
                var fresh=Runtime.Current!;
                Check(PlayerData.instance==saved.playerData&&Runtime.Enabled&&fresh.Hero==HeroController.instance&&
                    saved.playerData.ToolEquips.GetData(SummitCrest.Id).Slots.Count==6,"save restored selected crest with six slots");
                Check(ToolItemManager.GetEquippedToolsForCrest(SummitCrest.Id).Exists(t=>t!=null&&t.name=="Silk Spear"),
                    "save equipped silk skill survives menu and bench");
                yield return Steps(fresh,6,new PlayerInput{Y=1,DashPressed=true});
                Check(fresh.Motor.Dashing&&fresh.Motor.SpeedY>0,"save immediate upward dash after reload");
            }
            finally {p.Report("SELFTEST COMPLETE passed="+passed+" failed="+failed);}
        }
    }
}
#endif
