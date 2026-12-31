using System.Collections.Generic;
using CelesteSilk.Movement;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CelesteSilk
{
    // The native item remains the only source of durability, timers and rewards.
    internal sealed partial class TheoDelivery
    {
        const string Parcel="Courier Supplies";
        // The native HeroLight sits about .031 behind the hero. Keep all
        // cargo in front of that glow, immediately behind the cloak.
        const float CargoDepth=.01f;
        const float CargoSize=8f;
        static bool Enabled => Runtime.Enabled&&Plugin.Instance!.TheoEnabled.Value;
        readonly AudioClip[] sounds=new AudioClip[6];
        SpriteRenderer? parcel;
        AudioSource? fx;
        DeliveryQuestItem? cargo,practiceItem,selected;
        // A scene transition can recreate the hero. Tie loose items to the
        // loaded game, never to a hero instance or a different save slot.
        sealed class LooseCargo
        {
            internal DeliveryQuestItem? Item;
            internal string Room="";
            internal Vector2 Position,Origin;
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerData,LooseCargo> dropped=new();
        readonly LooseCargo loose=dropped.GetOrCreateValue(PlayerData.instance);
        bool LeftBehind=>cargo!=null&&loose.Item==cargo;
        MotionClock looseClock;
        internal void NativeSwim(Runtime r)
        {
            // Sloped and hazardous currents keep vanilla control. Never freeze
            // a projectile that was in flight when the swimmer entered them.
            var t=r.Motor.Theo;
            if(!Enabled||!r.ShowResources||!r.Hero.cState.swimming||r.Hero.IsPaused()||
                !t.Active||t.Held||LeftBehind&&loose.Room!=GameManager.instance.sceneName)
            { looseClock=default; return; }
            looseClock.Advance(Mathf.Min(.1f,Time.deltaTime));
            while(looseClock.Take()&&t.Active&&!t.Held)
            {
                t.Sound=SummitTheo.Cue.None;
                t.Tick(r.Motor,r.World);
                Track(r);
                Play(t.Sound);
                CheckImpact(r);
            }
        }
        internal void Track(Runtime r)
        {
            var t=r.Motor.Theo;
            if(cargo==null||!t.Active) return;
            if(t.Held) { loose.Item=null; return; }
            var pos=new Vector2(t.X,t.Y)*r.Scale;
            if(!LeftBehind)
            {
                loose.Item=cargo;
                loose.Room=GameManager.instance.sceneName;
                loose.Origin=pos;
            }
            loose.Position=pos;
        }
        IEnumerable<DeliveryQuestItem.ActiveItem>? lastItems;
        internal bool Visible=>parcel!=null&&parcel.enabled&&parcel.sprite!=null;
#if DEVELOPER_TESTS
        internal Sprite? ShownSprite=>Visible?parcel!.sprite:null;
        internal SpriteRenderer? ShownRenderer=>Visible?parcel:null;
        internal Bounds ShownBounds=>parcel!.bounds;
        internal string? LastSound {get;private set;}
        internal bool HasSounds=>sounds[1]!=null;
        internal bool HasSoftLanding=>sounds[(int)SummitTheo.Cue.SoftFloor]!=null;
#endif
        internal static void Install(Harmony harmony)
        {
            InstallInteractions(harmony);
            InstallDialogue(harmony);
            foreach(string method in new[]{"HitEffect","BreakEffect"})
                harmony.Patch(AccessTools.Method(typeof(DeliveryQuestItem),method),
                    prefix:new HarmonyMethod(typeof(TheoDelivery),nameof(PositionEffect)));
            harmony.Patch(AccessTools.Method(typeof(HeroController),"SetupDeliveryItems"),
                postfix:new HarmonyMethod(typeof(TheoDelivery),nameof(Refresh)));
        }
        // A timed delivery can recreate its hero effect when durability changes.
        static void Refresh(HeroController __instance)
        {
            var r=Runtime.Current;
            if(r!=null&&r.Hero==__instance&&Enabled&&r.Delivery.cargo!=null)
                __instance.RemoveDeliveryItemEffect(r.Delivery.cargo);
        }
        static void PositionEffect(DeliveryQuestItem __instance,ref Vector2 __0)
        {
            var r=Runtime.Current;
            if(r!=null&&Enabled&&r.Delivery.cargo==__instance&&r.Delivery.Visible)
                __0=r.Delivery.parcel!.bounds.center;
        }
        void Create(Runtime r)
        {
            var go=new GameObject("Summit Courier Parcel"){layer=r.Hero.gameObject.layer};
            go.transform.SetParent(r.Hero.transform,false);
            parcel=go.AddComponent<SpriteRenderer>();
            parcel.enabled=false;
            int index=0;
            foreach(var cue in new[]{"lift","throw","hit_side","hit_ground","hit_soft"})
            {
                index++;
                using var stream=typeof(TheoDelivery).Assembly.GetManifestResourceStream("CelesteSilk.Theo."+cue+".wav");
                if(stream!=null) sounds[index]=PcmWave.Read(stream,cue);
            }
            fx=go.AddComponent<AudioSource>();
            fx.playOnAwake=false;
            var mixer=r.Hero.GetComponent<AudioSource>();
            if(mixer!=null) fx.outputAudioMixerGroup=mixer.outputAudioMixerGroup;
        }
        internal void Play(SummitTheo.Cue cue)
        {
            if(cue==SummitTheo.Cue.None||fx==null) return;
            var clip=sounds[(int)cue];
            if(clip==null&&cue==SummitTheo.Cue.SoftFloor) clip=sounds[(int)SummitTheo.Cue.Floor];
            if(clip==null) return;
            // The local FMOD pickup is quieter than the throw.
            float gain=cue==SummitTheo.Cue.Lift?1.8f:cue==SummitTheo.Cue.Wall?1.25f:1;
            fx.PlayOneShot(clip,Plugin.Instance!.TheoVolume.Value*gain);
#if DEVELOPER_TESTS
            LastSound=clip.name;
#endif
        }
        DeliveryQuestItem? Current()
        {
            // The HUD uses both quest targets and standalone cargo. The hero's
            // timer list excludes ordinary deliveries such as Songclave supplies.
            var items=DeliveryQuestItem.GetActiveItems();
            if(ReferenceEquals(items,lastItems)) return selected;
            lastItems=items;
            selected=null;
            selectedQuest=null;
            foreach(var entry in items)
            {
                if(entry.Item==null||entry.CurrentCount<=0) continue;
                selected=entry.Item;
                selectedQuest=entry.Quest;
                break;
            }
            return selected;
        }
        internal void TogglePractice(Runtime r)
        {
            if(!Enabled||!r.Owned||!r.Eligible||cargo!=null||Current()!=null) return;
            if(practiceItem!=null) { EndPractice(r); return; }
            if(r.Motor.Dashing||r.Motor.State==PlayerMotion.Climb||r.Motor.Jelly.Held) return;
            practiceItem=CollectableItemManager.GetItemByName(Parcel) as DeliveryQuestItem;
            if(practiceItem==null) return;
            Sync(r);
        }
        internal void EndPractice(Runtime r)
        {
            if(practiceItem==null) return;
            practiceItem=null;
            r.Motor.SetDelivery(false);
            if(parcel!=null) parcel.enabled=false;
        }
        internal void Sync(Runtime r)
        {
            bool enabled=Enabled;
            var next=enabled?Current():null;
            if(enabled&&next!=loose.Item) loose.Item=null;
            var m=r.Motor;
            if(!enabled||next!=null) EndPractice(r);
            bool changed=next!=cargo;
            if(changed)
            {
                if(Plugin.Instance!.Trace.Value)
                    Plugin.Instance.Report("Courier delivery "+(next==null?"ended":next.name+" x"+next.CollectedAmount));
                if(cargo!=null)
                {
                    m.SetDelivery(false);
                    if(!enabled&&cargo.HeroLoopEffect!=null&&Current()==cargo)
                        r.Hero.SpawnDeliveryItemEffect(cargo);
                }
                cargo=next;
                ClearImpact();
            }
            var item=cargo!=null?cargo:practiceItem;
            if(item==null) { m.SetDelivery(false); return; }
            if(LeftBehind&&loose.Room!=GameManager.instance.sceneName)
            {
                m.SetDelivery(false);
                return;
            }
            var t=m.Theo;
            if(!t.Active||parcel==null||parcel.sprite==null)
            {
                var sprite=item.GetIcon(CollectableItem.ReadSource.Inventory);
                if(sprite==null) sprite=item.GetIcon(CollectableItem.ReadSource.Tiny);
                if(sprite==null) { m.SetDelivery(false); return; }
                if(parcel==null) Create(r);
                parcel!.sprite=sprite;
                if(cargo!=null) r.Hero.RemoveDeliveryItemEffect(cargo);
                if(LeftBehind) t.RestoreLoose(loose.Position.x/r.Scale,loose.Position.y/r.Scale);
                else
                {
                    m.SetDelivery(true);
                    if(changed||practiceItem!=null) Play(SummitTheo.Cue.Lift);
                }
            }
            if(!t.Held&&!m.Jelly.Held&&!m.Dashing&&m.State==PlayerMotion.Normal&&
                (cargo==null&&(Mathf.Abs(t.X-m.X)>300||Mathf.Abs(t.Y-m.Y)>220)||
                 LeftBehind&&t.Y*r.Scale<Mathf.Min(-5,loose.Origin.y-25)||
                 r.World.Solid(t.X-3*m.BodyUnit,t.Y+m.BodyUnit,6*m.BodyUnit,8*m.BodyUnit)))
            {
                if(LeftBehind)
                {
                    // A pit or moving solid must not deliver the parcel to a distant player.
                    t.RestoreLoose(loose.Origin.x/r.Scale,loose.Origin.y/r.Scale);
                    loose.Position=loose.Origin;
                    return;
                }
                m.ClearJelly();
                t.Start(m);
                Play(SummitTheo.Cue.Lift);
            }
        }
        internal void Draw(Runtime r)
        {
            if(!Enabled&&(practiceItem!=null||cargo!=null)) Sync(r);
            if(parcel==null) return;
            var t=r.Motor.Theo;
            var scale=r.Hero.transform.lossyScale;
            // Recoil and dialogue briefly give control back to the game. Keep
            // detached cargo in view until it expires, breaks or changes rooms.
            bool show=r.Owned||(!t.Held&&cargo!=null&&r.ShowResources&&cargo.CollectedAmount>0);
            if(!show||!t.Active||parcel.sprite==null||Mathf.Abs(scale.x)<.001f||Mathf.Abs(scale.y)<.001f)
            {
                parcel.enabled=false;
                return;
            }
            var hero=r.Pose.CurrentRenderer;
            parcel.sortingLayerID=hero.sortingLayerID;
            parcel.sortingOrder=hero.sortingOrder;
            // Use the visible facing, which can differ from input during attacks.
            float back=r.Hero.cState.facingRight?-1:1;
            float rise=t.Held?r.Pose.PackRise:0;
            Vector2 pos=t.Held
                ?new Vector2(r.Motor.X,r.Motor.Y)*r.Scale+new Vector2(back*(3.4f-.38f*rise),7.3f+rise)*r.BodyUnit
                :new Vector2(t.X,t.Y)*r.Scale;
            var bounds=parcel.sprite.bounds;
            float size=CargoSize*r.BodyUnit/Mathf.Max(.001f,Mathf.Max(bounds.size.x,bounds.size.y));
            var tr=parcel.transform;
            tr.localScale=new Vector3(size/scale.x,size/scale.y,1);
            tr.rotation=Quaternion.Euler(0,0,back*rise*6);
            // Center the pack at shoulder height. Loose cargo uses the ground anchor.
            tr.position=new Vector3(pos.x,pos.y,hero.transform.position.z+CargoDepth)
                -tr.TransformVector(new Vector3(bounds.center.x,t.Held?bounds.center.y:bounds.min.y,0));
            parcel.enabled=true;
        }
        internal void Dispose(Runtime r)
        {
            if(cargo!=null&&cargo.HeroLoopEffect!=null&&r.Hero!=null&&r.Hero==HeroController.instance&&Current()==cargo)
                r.Hero.SpawnDeliveryItemEffect(cargo);
            if(parcel!=null) Object.Destroy(parcel.gameObject);
            foreach(var clip in sounds) if(clip!=null) Object.Destroy(clip);
        }
    }
}
