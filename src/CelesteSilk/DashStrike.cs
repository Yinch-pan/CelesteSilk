using System.Collections.Generic;
using CelesteSilk.Movement;
using GlobalEnums;
using UnityEngine;

namespace CelesteSilk
{
    internal sealed class DashStrike
    {
        readonly Collider2D[] targets=new Collider2D[48];
        readonly RaycastHit2D[] blockers=new RaycastHit2D[16];
        readonly EnvironmentStrike environment=new EnvironmentStrike();

        readonly RaycastHit2D[] surfaces=new RaycastHit2D[32];
        GameObject? downContact;
        HealthManager? struck;
        GameObject? surfaceHit;
        double protectionUntil;


        public void Clear() { struck=null; surfaceHit=null; active=false; environment.End(); }
        public void Dispose() { native.Dispose(); environment.Dispose(); if(downContact!=null) Object.Destroy(downContact); }
        public bool Deflected(GameObject source) => Time.timeAsDouble<protectionUntil&&source!=null&&
            (source==surfaceHit||(struck!=null&&source.layer==(int)PhysLayers.ENEMIES&&
            source.GetComponentInParent<HealthManager>() is HealthManager part&&Pool(part)==struck));

        static HealthManager Pool(HealthManager target) => target.SendDamageTo!=null?target.SendDamageTo:target;
        // DamageEnemies redirects a linked body part to its owner. A weak
        // point that only forwards HP still checks its own directional guard.
        static HealthManager DamageReceiver(HealthManager part) => part.IsPartOfSendToTarget?Pool(part):part;

        // TinkEffect reads the direction from DamageEnemies on the source.
        // This inactive, unparented source has no collider and cannot deliver
        // a second hit or send bounce events to the hero's attack FSM.
        HitInstance DownContact(Vector2 point)
        {
            if(downContact==null)
            {
                downContact=new GameObject("Summit down contact");
                downContact.SetActive(false);
                downContact.layer=(int)PhysLayers.HERO_ATTACK;
                downContact.tag="Nail Attack";
                var direction=downContact.AddComponent<DamageEnemies>();
                direction.attackType=AttackTypes.Nail;
                direction.direction=270;
                direction.Tinked=new UnityEngine.Events.UnityEvent();
            }
            downContact.transform.position=point;
            return new HitInstance { Source=downContact,Direction=270,AttackType=AttackTypes.Nail,
                IsHeroDamage=true,IsNailTag=true,IsFirstHit=true,CanTriggerBouncePod=true };
        }

        internal bool TryPogo(Runtime r)
        {

            var m=r.Motor;
            float u=r.BodyUnit;
            var feet=new Vector2(m.X,m.Y)*r.Scale;
            // Include the next pixel step, even when it rounds up. Probe below
            // the swept feet, never out along a diagonal into a vertical wall.
            float dx=m.SpeedX*Movement.PixelPlayer.Frame*r.Scale;
            float reach=2.5f*u+Mathf.Ceil(-m.SpeedY*Movement.PixelPlayer.Frame)*r.Scale;
            var start=feet+new Vector2(dx*.5f,u*.6f);
            var filter=new ContactFilter2D{useTriggers=true};
            filter.SetLayerMask((1<<(int)PhysLayers.HERO_ATTACK)|(1<<(int)PhysLayers.INTERACTIVE_OBJECT)|
                (1<<(int)PhysLayers.ENEMIES));
            int count=Physics2D.BoxCast(start,new Vector2(7.9f*u+Mathf.Abs(dx),.2f*u),0,
                Vector2.down,filter,surfaces,reach+.5f*u);
            var terrain=new ContactFilter2D{useTriggers=false};
            terrain.SetLayerMask(8448);
            for(int i=0;i<count;i++)
            {
                var surface=surfaces[i];
                var col=surface.collider;
                if(col==null||surface.distance<=0||surface.normal.y<.35f||surface.point.y>feet.y+.1f*u) continue;
                var t=col.GetComponent<TinkEffect>();
                if(t==null||!t.isActiveAndEnabled||!t.IsActive||col.GetComponent<NonBouncer>()!=null) continue;
                var hazard=col.GetComponent<DamageHero>();
                if(hazard!=null&&hazard.hazardType!=HazardType.SPIKES&&hazard.hazardType!=HazardType.ENEMY) continue;
                if(col.GetComponentInParent<HealthManager>()!=null) continue;
                if(EnvironmentStrike.IsBounceTarget(col)&&Runtime.ReplacesAttack(r.Hero)) continue;
                if(Physics2D.Linecast(feet+Vector2.up*u,surface.point,terrain,blockers)>0) continue;
                if((IHitResponder.Response)t.Hit(DownContact(surface.point))==IHitResponder.Response.None) continue;
                if(!r.Owned||!r.Eligible) return false;

                r.Edge.Impact(surface.point,Vector2.down);
                r.Hero.IncrementAttackCounter();
                return true;
            }
            return false;
        }
        // Attacks last for a continuous interval at speed, including the
        // transition from a dash into a Super, Hyper or Ultra.
        struct Contact
        {
            public Collider2D Collider;
            public HealthManager? Enemy;
            public Vector2 Point;
            public float Distance;
            public int Key;
        }
        readonly Contact[] contacts=new Contact[48];
        readonly HashSet<int> seen=new HashSet<int>();
        readonly HashSet<int> probed=new HashSet<int>();
        // A clash must neither clear nor extend the damage timer on a shared health pool.
        struct Cooldown { public double DamageUntil, DefenseUntil; }
        readonly Dictionary<int,Cooldown> recent=new Dictionary<int,Cooldown>();
        readonly List<int> expired=new List<int>();
        readonly NativeStrike native=new NativeStrike();
        bool active,springExit;
        int direction;

        void Begin(int sign)
        {
            active=true;
            direction=sign;
            seen.Clear(); environment.Begin();
            expired.Clear();
            double now=Time.timeAsDouble;
            foreach(var pair in recent)
                if(now>=pair.Value.DamageUntil&&now>=pair.Value.DefenseUntil) expired.Add(pair.Key);
            foreach(int key in expired) recent.Remove(key);
        }

        static bool Incoming(Collider2D col)
        {
            var d=col.GetComponent<DamageHero>();
            return d!=null&&d.isActiveAndEnabled&&d.hazardType==HazardType.ENEMY&&d.canClashTink;
        }

        static bool ProjectileObject(GameObject obj) =>
            obj.layer==(int)PhysLayers.PROJECTILES||obj.CompareTag("Enemy Projectile");

        internal static bool Projectile(Collider2D col) =>
            ProjectileObject(col.gameObject)||
            (col.attachedRigidbody!=null&&ProjectileObject(col.attachedRigidbody.gameObject))||
            col.GetComponentInParent<FireballProjectile>()!=null;

        static bool Shield(Collider2D col,HealthManager? hp) =>
            hp!=null&&col.TryGetComponent<TinkEffect>(out var t)&&t.isActiveAndEnabled&&t.IsActive;

        int Find(Vector2 center,Vector2 tip,Vector2 dir,float radius,ContactFilter2D filter)
        {
            int count=Physics2D.OverlapCircle(tip,radius,filter,targets);
            var walls=new ContactFilter2D{useTriggers=false};
            walls.SetLayerMask(8448);
            int found=0;
            for(int i=0;i<count;i++)
            {
                var col=targets[i];
                if(col==null||!col.isActiveAndEnabled||col.GetComponentInParent<HeroController>()!=null) continue;
                Vector2 point=col.ClosestPoint(center);
                if(Vector2.Dot(point-center,dir)<0||Physics2D.Linecast(center,point,walls,blockers)>0) continue;
                bool projectile=Projectile(col);
                var hp=projectile?null:col.GetComponentInParent<HealthManager>();
                bool defensive=Incoming(col)||Shield(col,hp);
                if(hp!=null&&(!hp.isActiveAndEnabled||hp.GetIsDead()||Pool(hp).GetIsDead()||Pool(hp).hp<=0)) continue;
                if(!defensive&&!projectile&&(hp==null||col.gameObject.layer!=(int)PhysLayers.ENEMIES)) continue;
                int key=hp!=null?Pool(hp).GetInstanceID():col.gameObject.GetInstanceID();
                if(seen.Contains(key)||(recent.TryGetValue(key,out var timer)&&Time.timeAsDouble<timer.DefenseUntil)) continue;
                float distance=(point-center).sqrMagnitude;
                // A guard collider and the hurtbox can be coincident.
                if(defensive) distance-=.00001f;
                int index=found++;
                while(index>0&&contacts[index-1].Distance>distance)
                { contacts[index]=contacts[index-1]; index--; }
                contacts[index]=new Contact{Collider=col,Enemy=hp,Point=point,Distance=distance,Key=key};
            }
            return found;
        }

        StrikeResult? Resolve(Runtime r,Contact target,float angle)
        {
            var col=target.Collider;
            var enemy=target.Enemy;
            var hit=native.Prepare(r,target.Point,angle);
            r.ResolvingContact=true;
            try
            {
                if(Shield(col,enemy))
                {
                    var t=col.GetComponent<TinkEffect>();
                    if((IHitResponder.Response)t.Hit(hit)!=IHitResponder.Response.None) return StrikeResult.Guard;
                    if(col.gameObject!=enemy!.gameObject) return null;
                }
                if(Incoming(col)&&native.TryClash(col.GetComponent<DamageHero>())) return StrikeResult.Parry;
                if(enemy==null)
                {
                    // Only a native responder accepting a needle contact may
                    // break or return a projectile. Never delete it ourselves.
                    if(!Projectile(col)) return null;
                    IHitResponder? receiver=col.GetComponentInParent<FireballProjectile>();
                    // A compound projectile may have several child colliders.
                    // Do not bubble a rejected shot into the firing boss's FSM.
                    for(var node=col.transform;receiver==null&&node!=null;node=node.parent)
                    {
                        if(node.TryGetComponent<HealthManager>(out _)) break;
                        receiver=node.GetComponent<HitResponse>();
                        receiver??=node.GetComponent<TinkEffect>();
                        if(col.attachedRigidbody!=null&&node==col.attachedRigidbody.transform) break;
                    }
                    if(receiver is Behaviour component&&component.isActiveAndEnabled&&
                        (IHitResponder.Response)receiver.Hit(hit)==IHitResponder.Response.GenericHit)
                        return StrikeResult.Parry;
                    return null;
                }
                if(col.gameObject.layer!=(int)PhysLayers.ENEMIES) return null;
                var body=DamageReceiver(enemy);
                if(body.IsInvincible&&body.InvincibleFromDirection==0) return null;
                if(recent.TryGetValue(target.Key,out var timer)&&Time.timeAsDouble<timer.DamageUntil)
                    return StrikeResult.TooEarly;
                return native.HitEnemy(enemy,body,Pool(enemy),r.Motor.CanPierce);
            }
            finally { r.ResolvingContact=false; }
        }

        public void Sweep(Runtime r,float x,float y)
        {
            var m=r.Motor;
            bool combat=m.CanStrike;
            bool interact=Runtime.ReplacesAttack(r.Hero)&&(m.ContactX!=0||m.ContactY!=0);
            if(!combat&&!interact)
            {
                // Keep the struck fruit in the same sweep while the player
                // can still convert its bounce into a horizontal speed attack.
                if(!m.SpringJumpPending) active=false;
                environment.End();
                return;
            }
            int sign=System.Math.Sign(interact?m.ContactX:m.StrikeX);
            // A reverse wavedash can still be inside the same fruit. Turn
            // the existing sweep with it, retaining contacts until separation.
            if(active&&springExit&&!m.Dashing) direction=sign;
            springExit=false;
            if(!active||sign!=direction) Begin(sign);
            if(!r.Owned||!r.Eligible) return;
            probed.Clear();
            Vector2 dir=new Vector2(m.StrikeX,m.StrikeY);
            float angle=Mathf.Repeat(Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg,360);
            Vector2 incoming=new Vector2(m.ContactX,m.ContactY);
            environment.StartTick();
            Vector2 from=new Vector2(x,y+m.Height*.5f)*r.Scale;
            Vector2 to=new Vector2(m.X,m.Y+m.Height*.5f)*r.Scale;
            var filter=new ContactFilter2D{useTriggers=true};
            filter.SetLayerMask((1<<(int)PhysLayers.ENEMIES)|(1<<(int)PhysLayers.PROJECTILES)|
                (1<<(int)PhysLayers.ENEMY_ATTACK)|(1<<(int)PhysLayers.HERO_ATTACK)|
                (1<<(int)PhysLayers.INTERACTIVE_OBJECT)|(1<<(int)PhysLayers.TINKER));
            int steps=Mathf.Max(1,Mathf.CeilToInt((to-from).magnitude/(2*r.Scale)));
            for(int i=0;i<=steps;i++)
            {
                var center=Vector2.Lerp(from,to,(float)i/steps);
                var tip=center+dir*(4*r.BodyUnit);
                if(interact)
                {
                    environment.Touch(r,center,incoming);
                    if(environment.SpringHit)
                    {
                        springExit=m.SpringJumpPending||m.Jumped;
                        return;
                    }
                    if(!r.Owned||!r.Eligible) return;
                }
                if(!combat) continue;
                int count=Find(center,tip,dir,4*r.BodyUnit,filter);
                for(int j=0;j<count;j++)
                {
                    var target=contacts[j];
                    if(!target.Collider||!target.Collider.isActiveAndEnabled||seen.Contains(target.Key)) continue;
                    // Adjacent sweep samples can overlap the same rejected collider.
                    if(!probed.Add(target.Collider.GetInstanceID())) continue;
                    var result=Resolve(r,target,angle);
                    if(!r.Owned||!r.Eligible) return;
                    if(!result.HasValue) continue;
                    seen.Add(target.Key);
                    bool pierce=result.Value==StrikeResult.Kill&&m.CanPierce;
                    if(!m.ResolveStrike(result.Value)) return;
                    // Separate without a second hit, contact immunity, or a sliding deadline.
                    if(result.Value==StrikeResult.TooEarly) return;
                    recent.TryGetValue(target.Key,out var timer);
                    if(result.Value==StrikeResult.Hit||result.Value==StrikeResult.Kill)
                        timer.DamageUntil=Time.timeAsDouble+Plugin.Instance!.SameTargetInterval.Value;
                    else timer.DefenseUntil=Time.timeAsDouble+.1;
                    recent[target.Key]=timer;
                    r.Edge.Impact(target.Point,dir);
                    if(!environment.Counted) r.Hero.IncrementAttackCounter();
                    if(pierce) continue;
                    struck=target.Enemy!=null?Pool(target.Enemy):null;
                    surfaceHit=target.Collider!=null?target.Collider.gameObject:null;
                    protectionUntil=Time.timeAsDouble+.12;
                    return;
                }
            }
            environment.End(onlyDeparted:true);
        }
    }
}
