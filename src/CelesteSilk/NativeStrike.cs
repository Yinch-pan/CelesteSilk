using System;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using CelesteSilk.Movement;

namespace CelesteSilk
{
    // A manual contact source. The game computes damage, equipment modifiers,
    // imbuements, silk and hit effects. No autonomous physics hitbox is enabled.
    internal sealed class NativeStrike
    {
        static readonly Action<DamageHero,Collider2D> Clash=AccessTools.MethodDelegate<Action<DamageHero,Collider2D>>(
            AccessTools.Method(typeof(DamageHero),"TryClashTinkCollider"));
        GameObject? source;
        readonly bool environment;
        internal NativeStrike(bool environment=false) { this.environment=environment; }
        DamageEnemies damage=null!;
        BoxCollider2D clash=null!;
        internal BoxCollider2D Needle { get; private set; }=null!;
        bool parried;
        HealthManager? damaged;
        [ThreadStatic] static NativeStrike? processing;
        HealthManager? zeroTarget;
        bool reachedZero;

        // ZERO HP can refill the pool synchronously, even to the same value.
        // Only observe this manual source during its own ForceUpdate.
        internal static void ObserveZero(HealthManager __instance,GameObject __3)
        {
            var current=processing;
            if(current!=null&&__3==current.source&&__instance==current.zeroTarget&&__instance.hp<=0)
                current.reachedZero=true;
        }

        void Create()
        {
            source=new GameObject("Summit contact"){tag="Nail Attack",layer=(int)PhysLayers.HERO_ATTACK};
            source.SetActive(false);
            damage=source.AddComponent<DamageEnemies>();
            damage.enabled=false;
            damage.manualTrigger=!environment;
            damage.useNailDamage=true;
            damage.attackType=AttackTypes.Nail;
            damage.magnitudeMult=1;
            damage.corpseDirection=new TeamCherry.SharedUtils.OverrideFloat();
            damage.corpseMagnitudeMult=new TeamCherry.SharedUtils.OverrideFloat();
            damage.currencyMagnitudeMult=new TeamCherry.SharedUtils.OverrideFloat();
            damage.AwardJournalKill=true;
            damage.slashEffectOverrides=Array.Empty<GameObject>();
            damage.damageFSMEvent="";
            damage.Tinked=new UnityEvent();
            damage.DealtDamage=new UnityEvent();
            damage.ParriedEnemy+=()=>parried=true;
            if(!environment) damage.DamagedEnemyHealthManager+=target=>damaged=target;
            damage.SetSilkGenerationFull();
            // Disabled manual sources never run Start or prefab deserialization.
            AccessTools.Field(typeof(DamageEnemies),"isNailAttack").SetValue(damage,true);
            AccessTools.Field(typeof(DamageEnemies),"sourceIsHero").SetValue(damage,true);
            AccessTools.Field(typeof(DamageEnemies),"lagHitOptions").SetValue(damage,new LagHitOptions());
            if(environment)
            {
                // A tagged contact for native trigger callbacks. Physics must
                // never deliver a second attack to an enemy or a hidden switch.
                Needle=source.AddComponent<BoxCollider2D>();
                Needle.enabled=false;
                Needle.isTrigger=true;
                source.SetActive(true);
                return;
            }
            var tip=new GameObject("Summit clash"){tag="Nail Attack",layer=(int)PhysLayers.TINKER};
            tip.transform.SetParent(source.transform,false);
            clash=tip.AddComponent<BoxCollider2D>();
            clash.enabled=false;
            clash.isTrigger=true;
            source.SetActive(true);
        }

        internal HitInstance Prepare(Runtime r,Vector2 point,float angle)
        {
            if(source==null) Create();
            source!.transform.position=point;
            damage.direction=angle;
            damage.DamageMultiplier=environment?1:r.Motor.StrikeMultiplier;
            var buff=r.Hero.NailImbuement;
            damage.NailElement=buff!=null?buff.GetCurrentElement(includeNailArt:false):NailElements.None;
            damage.NailImbuement=buff!=null?buff.GetConfig(damage.NailElement):null;
            damage.StartDamage();
            damage.TryClearRespondedList();
            return new HitInstance {Source=source,Direction=angle,IsFirstHit=true,AttackType=AttackTypes.Nail,
                IsHeroDamage=true,IsNailTag=true,IsUsingNeedleDamageMult=true,DamageDealt=r.Hero.playerData.nailDamage,
                Multiplier=damage.DamageMultiplier,MagnitudeMultiplier=1,SilkGeneration=HitSilkGeneration.Full,
                NailElement=damage.NailElement,NailImbuement=damage.NailImbuement};
        }

        internal bool TryClash(DamageHero incoming)
        {
            parried=false;
            Clash(incoming,clash);
            return parried;
        }

        internal StrikeResult? HitEnemy(HealthManager enemy,HealthManager receiver,HealthManager pool,bool pierce)
        {
            int previous=pool.hp;
            bool directional=receiver.IsInvincible&&receiver.InvincibleFromDirection!=0;
            bool special=pool.hasSpecialDeath||receiver.hasSpecialDeath;
            var effects=pierce&&!special?pool.GetComponent<EnemyDeathEffects>():null;
            bool wasSkipped=effects!=null&&effects.SkipKillFreeze;
            var outer=processing;
            damaged=null;
            reachedZero=false;
            zeroTarget=receiver;
            try
            {
                if(effects!=null) effects.SkipKillFreeze=true;
                if(!damage.DoDamage(enemy.gameObject)) return null;
                processing=this;
                damage.ForceUpdate();
            }
            finally
            {
                processing=outer;
                zeroTarget=null;
                if(effects!=null) effects.SkipKillFreeze=wasSkipped;
            }
            // The native zero-HP event can start a phase change instead of
            // killing the target. Only a confirmed death permits penetration.
            if(special&&reachedZero) return StrikeResult.Hit;
            if(!special&&pool!=null&&pool.GetIsDead()&&!pool.hasSpecialDeath) return StrikeResult.Kill;
            if(pool!=null&&pool.hp<previous) return StrikeResult.Hit;
            if(directional&&damaged!=receiver&&damage.HasResponded(receiver)) return StrikeResult.Guard;
            return null;
        }

        internal void Dispose() { if(source!=null) UnityEngine.Object.Destroy(source); }
    }
}
