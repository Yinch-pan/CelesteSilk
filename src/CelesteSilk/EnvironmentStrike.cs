using System;
using System.Collections.Generic;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace CelesteSilk
{
    // Use the game's responder hierarchy, including its parent traversal
    // rules. Combat, projectile clashes and spike pogo have separate owners.
    internal sealed class EnvironmentStrike
    {
        const int Terrain=8448;
        const int Layers=Terrain|(1<<(int)PhysLayers.DEFAULT)|(1<<(int)PhysLayers.ENEMIES)|
            (1<<(int)PhysLayers.INTERACTIVE_OBJECT)|(1<<(int)PhysLayers.ATTACK_DETECTOR)|
            (1<<(int)PhysLayers.GRASS)|(1<<(int)PhysLayers.BOUNCER)|(1<<(int)PhysLayers.HERO_ATTACK)|
            (1<<(int)PhysLayers.SOFT_TERRAIN)|(1<<(int)PhysLayers.PHYSICAL_PUSH_REACT);
        readonly NativeStrike nail=new NativeStrike(environment:true);
        readonly List<GameObject> detectors=new List<GameObject>();
        readonly HashSet<int> overlapping=new HashSet<int>();
        readonly HashSet<int> touched=new HashSet<int>();
        readonly HashSet<int> checkedColliders=new HashSet<int>();
        readonly List<Collider2D> contacts=new List<Collider2D>(32);
        readonly List<IHitResponder> receivers=new List<IHitResponder>(8);
        readonly List<MonoBehaviour> scripts=new List<MonoBehaviour>(8);
        readonly RaycastHit2D[] blockers=new RaycastHit2D[16];
        internal bool Counted { get; private set; }
        internal bool SpringHit { get; private set; }

        internal void End(bool onlyDeparted=false)
        {
            for(int i=detectors.Count-1;i>=0;i--)
            {
                var obj=detectors[i];
                if(onlyDeparted&&obj!=null&&overlapping.Contains(obj.GetInstanceID())) continue;
                detectors.RemoveAt(i);
                if(obj!=null&&obj.activeInHierarchy&&nail.Needle!=null)
                    obj.SendMessage("OnTriggerExit2D",nail.Needle,SendMessageOptions.DontRequireReceiver);
                if(detectors.Count==0) break; // An exit script may relinquish control.
            }
        }
        internal void Begin() { End(); touched.Clear(); Counted=false; }
        internal void StartTick() { checkedColliders.Clear(); overlapping.Clear(); SpringHit=false; }
        internal void Dispose() { End(); nail.Dispose(); }
        internal static bool IsBounceTarget(Collider2D col) =>
            col.GetComponentInParent<BouncePod>()!=null||col.GetComponentInParent<BounceBalloon>()!=null||
            col.GetComponentInParent<BounceShroom>()!=null;

        static readonly AccessTools.FieldRef<HitResponse,bool> SignalsLanding=
            AccessTools.FieldRefAccess<HitResponse,bool>("sendHitLandedEvent");
        static readonly AccessTools.FieldRef<HitResponse,bool> IgnoresDown=
            AccessTools.FieldRefAccess<HitResponse,bool>("ignoreDown");
        // Only receivers that acknowledge a down slash should become launch
        // points. Ordinary switches and breakables also accept generic hits.
        static bool AcceptsPogo(MonoBehaviour obj,Collider2D col) =>
            (obj is HealthFlyer||obj is CatchingGameFish||
                (obj is HitResponse response&&SignalsLanding(response)&&!IgnoresDown(response)))&&
            col.GetComponentInParent<NonBouncer>()?.active!=true;

        // Native down strikes hold the launch over several physics steps.
        // Match their measured rise in world units, not their initial speed.
        const float PodRise=3.78f,BalloonRise=6.21f,ShroomRise=5.04f;
        void Reflect(Runtime r,Vector2 point,Vector2 dir,float rise=0)
        {
            if(!r.Owned||!r.Eligible||!r.Motor.ReboundFromObject(rise/r.Scale)) return;
            SpringHit=true;
            r.Edge.Impact(point,dir);
        }

        void HitSpring(Runtime r,IHitResponder target,Vector2 point,Vector2 center,Vector2 dir,float angle)
        {
            // A diagonal down hit would also queue a native vertical launch.
            // Send the side reaction instead so the motor launches just once.
            bool down=dir.x==0&&dir.y<0;
            float reaction=dir.y<0&&!down?(dir.x<0?180:0):angle;
            var hit=Prepare(r,center,reaction);
            hit.CanTriggerBouncePod=down;
            if(down)
            {
                if(target is BounceBalloon balloon&&balloon.OnBounce!=null)
                {
                    balloon.OnBounce.RemoveListener(Hooks.BalloonBounce);
                    balloon.OnBounce.AddListener(Hooks.BalloonBounce);
                }
                // A pod can defer its bounce to LateUpdate. Do not also hit
                // enemies or another spring while this launch is pending.
                SpringHit=(IHitResponder.Response)target.Hit(hit)!=IHitResponder.Response.None;
                return;
            }
            bool previous=r.ResolvingContact;
            r.ResolvingContact=true;
            try
            {
                if((IHitResponder.Response)target.Hit(hit)!=IHitResponder.Response.None)
                    Reflect(r,point,dir,target is BounceBalloon?BalloonRise:PodRise);
            }
            finally { r.ResolvingContact=previous; }
        }

        bool Visible(Vector2 center,Vector2 point,Collider2D col)
        {
            var terrain=new ContactFilter2D{useTriggers=false};
            terrain.SetLayerMask(Terrain);
            int count=Physics2D.Linecast(center,point,terrain,blockers);
            for(int i=0;i<count;i++) if(blockers[i].collider!=col) return false;
            return true;
        }

        internal void Touch(Runtime r,Vector2 center,Vector2 dir)
        {
            float radius=4*r.BodyUnit;
            var filter=new ContactFilter2D{useTriggers=true};
            filter.SetLayerMask(Layers);
            Physics2D.OverlapCircle(center+dir*radius,radius,filter,contacts);
            float angle=Mathf.Repeat(Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg,360);
            foreach(var col in contacts)
            {
                if(col==null||!col.isActiveAndEnabled||checkedColliders.Contains(col.GetInstanceID())) continue;
                Vector2 point=col.ClosestPoint(center);
                if(Vector2.Dot(point-center,dir)<0||!Visible(center,point,col)) continue;
                checkedColliders.Add(col.GetInstanceID());
                if(col.GetComponentInParent<HeroController>()!=null||col.GetComponentInParent<HealthManager>()!=null||
                   DashStrike.Projectile(col)) continue;
                // Shrooms use collision events rather than IHitResponder.
                var shroom=col.GetComponentInParent<BounceShroom>();
                if(shroom!=null&&shroom.isActiveAndEnabled&&shroom.active&&touched.Add(shroom.GetInstanceID()))
                {
                    Prepare(r,center,angle);
                    if(shroom.GetComponentInChildren<tk2dSpriteAnimator>()!=null) shroom.BounceLarge(false);
                    if(dir.x==0&&dir.y<0)
                    {
                        r.Hero.ShroomBounce();
                        SpringHit=true;
                    }
                    else Reflect(r,point,dir,ShroomRise);
                    return;
                }
                if(col.gameObject.layer==(int)PhysLayers.ATTACK_DETECTOR)
                {
                    // DamageEnemies skips this dedicated layer. Only the attack
                    // detector observes entry and exit of the tagged collider.
                    overlapping.Add(col.gameObject.GetInstanceID());
                    if(touched.Add(col.gameObject.GetInstanceID()))
                    {
                        Prepare(r,center,angle);
                        detectors.Add(col.gameObject);
                        col.gameObject.SendMessage("OnTriggerEnter2D",nail.Needle,SendMessageOptions.DontRequireReceiver);
                        if(!r.Owned||!r.Eligible) return;
                    }
                    continue;
                }
                receivers.Clear();
                if(col.gameObject.layer!=(int)PhysLayers.HERO_ATTACK||col.CompareTag("Hero Damage Target")||
                   col.GetComponent<TinkEffect>()!=null||col.GetComponent<SpikeSlashReaction>()!=null||IsBounceTarget(col))
                    HitTaker.GetHitResponders(receivers,col.gameObject,null);
                foreach(var target in receivers)
                {
                    if(!(target is MonoBehaviour obj)||obj==null||!obj.isActiveAndEnabled||
                       target is HealthManager||target is TinkEffect||target is FireballProjectile||
                       target is ToolBoomerang||!touched.Add(obj.GetInstanceID())) continue;
                    if(target is BouncePod||target is BounceBalloon)
                    {
                        HitSpring(r,target,point,center,dir,angle);
                        if(SpringHit||!r.Owned||!r.Eligible) return;
                        continue;
                    }
                    bool cocoon=target is HitResponse&&obj.CompareTag("Hornet Cocoon");
                    bool pogo=r.Motor.Dashing&&!cocoon&&AcceptsPogo(obj,col);
                    var hit=Prepare(r,center,pogo?270:angle);
                    hit.CanTriggerBouncePod=dir.y<0&&point.y<=center.y;
                    if(pogo)
                    {
                        bool previous=r.ResolvingContact;
                        r.ResolvingContact=true;
                        IHitResponder.Response result;
                        try { result=target.Hit(hit); }
                        finally { r.ResolvingContact=previous; }
                        if(!r.Owned||!r.Eligible) return;
                        if(result==IHitResponder.Response.None) continue;
                        r.Motor.BounceSurface(dir.x);
                        SpringHit=true;
                        r.Edge.Impact(point,dir);
                        return;
                    }
                    if(cocoon)
                    {
                        // Let the Break FSM own currency, spool repair and silk.
                        // A rejected or queued hit must not grant a free launch.
                        bool previous=r.ResolvingContact;
                        r.ResolvingContact=true;
                        try
                        {
                            if((IHitResponder.Response)target.Hit(hit)!=IHitResponder.Response.None&&
                               (obj==null||!obj.gameObject.activeSelf))
                            {
                                Reflect(r,point,dir);
                                return;
                            }
                        }
                        finally { r.ResolvingContact=previous; }
                        continue;
                    }
                    target.Hit(hit);
                    if(!r.Owned||!r.Eligible) return;
                    if(col==null||!col.isActiveAndEnabled) break;
                }
                if(col==null||!col.isActiveAndEnabled) continue;
                Trigger(r,col.gameObject,center,angle);
                if(!r.Owned||!r.Eligible) return;
                if(col!=null&&col.attachedRigidbody!=null&&col.attachedRigidbody.gameObject!=col.gameObject)
                {
                    Trigger(r,col.attachedRigidbody.gameObject,center,angle);
                    if(!r.Owned||!r.Eligible) return;
                }
            }
        }

        HitInstance Prepare(Runtime r,Vector2 center,float angle)
        {
            // BouncePod checks the hero's attack counter before accepting a hit.
            if(!Counted) { r.Hero.IncrementAttackCounter(); Counted=true; }
            return nail.Prepare(r,center,angle);
        }

        // Only contact scripts verified to accept a Nail Attack collider.
        // Do not broadcast OnTriggerEnter2D to dialogue, exits or quest zones.
        static readonly Dictionary<Type,Action<MonoBehaviour,Collider2D>> callbacks=BuildCallbacks();
        static Dictionary<Type,Action<MonoBehaviour,Collider2D>> BuildCallbacks()
        {
            var map=new Dictionary<Type,Action<MonoBehaviour,Collider2D>>();
            void Register<T>() where T:MonoBehaviour
            {
                var method=AccessTools.Method(typeof(T),"OnTriggerEnter2D",new[]{typeof(Collider2D)});
                if(method==null) return;
                var call=AccessTools.MethodDelegate<Action<T,Collider2D>>(method);
                map[typeof(T)]=(script,col)=>call((T)script,col);
            }
            Register<BridgeLever>(); Register<BossStatueLever>();
            Register<BreakableObject>(); Register<BreakableInfectedVine>();
            Register<StalactiteControl>(); Register<JellyEgg>();
            Register<InfectedBurstLarge>(); Register<InfectedBurstSmall>();
            Register<LifebloodGlob>(); Register<GlobControl>();
            Register<GrassWind>(); Register<WaterfallParticles>(); Register<ToolPin>();
            return map;
        }
        void Trigger(Runtime r,GameObject owner,Vector2 center,float angle)
        {
            owner.GetComponents(scripts);
            foreach(var script in scripts)
            {
                if(script==null||!script.isActiveAndEnabled||!callbacks.TryGetValue(script.GetType(),out var call)||
                   !touched.Add(script.GetInstanceID())) continue;
                Prepare(r,center,angle);
                call(script,nail.Needle);
                if(!r.Owned||!r.Eligible) return;
            }
        }
    }
}
