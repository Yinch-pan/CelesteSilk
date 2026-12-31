using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace CelesteSilk
{
    internal sealed partial class TheoDelivery
    {
        FullQuestBase? selectedQuest;
        readonly Collider2D[] contacts=new Collider2D[32];
        int immunity;
        bool touchingHazard;

        static void InstallInteractions(Harmony harmony)
        {
            HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(TheoDelivery),name);
            // Only the general hit path represents damage to the carrier. Timer ticks
            // use TakeHitForItem directly and must still run while the meat is loose.
            harmony.Patch(AccessTools.Method(typeof(DeliveryQuestItem),"TakeHit",new[]{typeof(int)}),
                prefix:Hook(nameof(BeforeHit)),postfix:Hook(nameof(AfterHit)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(FullQuestBase),"CanComplete"),
                postfix:Hook(nameof(CheckCargo)));
            harmony.Patch(AccessTools.Method(typeof(FullQuestBase),"TryEndQuest"),
                prefix:Hook(nameof(RequireCargo)));
            foreach(var type in new[]{typeof(CollectableItemGetData),typeof(CollectableItemGetDataV2),typeof(CollectableItemGetDataV3)})
                harmony.Patch(AccessTools.Method(type,"DoAction"),transpiler:Hook(nameof(CheckRecipient)));
            foreach(var type in new[]{typeof(CollectableItemTake),typeof(CollectableItemTakeV2)})
                harmony.Patch(AccessTools.Method(type,"DoAction"),prefix:Hook(nameof(AllowTake)));
        }

        static Runtime? Carrier()
        {
            var r=Runtime.Current;
            return r!=null&&r.Delivery.cargo!=null&&(r.Motor.Theo.Active||r.Delivery.LeftBehind)&&Enabled?r:null;
        }

        static bool BeforeHit(int __0,out int __state)
        {
            __state=0;
            var r=Carrier();
            if(r==null||__0<=0) return true;
            var item=r.Delivery.cargo!;
            if(r.Motor.Theo.Held)
            {
                __state=item.CollectedAmount;
                return true;
            }
            // Other simultaneous orders still take their normal hit.
            foreach(var entry in DeliveryQuestItem.GetActiveItems())
                if(entry.Item!=item) DeliveryQuestItem.TakeHitForItem(entry,true,__0);
            return false;
        }

        static void AfterHit(int __state)
        {
            if(__state<=0) return;
            var r=Carrier();
            if(r==null) return;
            int left=r.Delivery.cargo!.CollectedAmount;
            if(left<=0||left>=__state) return;
            r.Motor.DropOnDamage(r.World);
            r.Delivery.Track(r);
            r.Delivery.immunity=36;
        }

        void ClearImpact() { immunity=0; touchingHazard=false; }
        internal void CheckImpact(Runtime r)
        {
            if(cargo==null) return;
            if(immunity>0) immunity--;
            var t=r.Motor.Theo;
            if(!t.Active||t.Held) { touchingHazard=false; return; }
            var center=new Vector2(t.X,t.Y)*r.Scale+Vector2.up*(4*r.BodyUnit);
            var filter=new ContactFilter2D { useTriggers=true };
            int count=Physics2D.OverlapBox(center,Vector2.one*(8*r.BodyUnit),0,filter,contacts);
            bool danger=false;
            for(int i=0;i<count;i++)
            {
                var col=contacts[i];
                if(col.attachedRigidbody==r.Body) continue;
                var hit=col.GetComponentInParent<DamageHero>();
                if(hit!=null&&hit.isActiveAndEnabled&&hit.damageDealt>0&&hit.CanCauseDamage)
                { danger=true; break; }
            }
            bool hurt=t.HardFall||danger&&!touchingHazard;
            touchingHazard=danger;
            if(!hurt||immunity>0) return;
            foreach(var entry in DeliveryQuestItem.GetActiveItems())
            {
                if(entry.Item!=cargo) continue;
                immunity=36;
                DeliveryQuestItem.TakeHitForItem(entry,true,1);
                Sync(r);
                break;
            }
        }

        static void CheckCargo(FullQuestBase __instance,ref bool __result)
        {
            var r=Carrier();
            if(r==null||r.Delivery.selectedQuest!=__instance) return;
            // A delivery's single counter represents durability. Leave unrelated
            // requirements and quests with multiple objectives to the original game.
            var item=r.Delivery.cargo!;
            if(!r.Motor.Theo.Held||item.CollectedAmount<=0) __result=false;
            else if(!__result&&__instance.IsAccepted&&!__instance.IsCompleted&&
                __instance.Targets.Count==1&&__instance.Targets[0].Counter==item)
                __result=true;
        }

        static void RequireCargo(FullQuestBase __instance,ref bool __2)
        {
            var r=Carrier();
            // Use vanilla's failure branch so the caller's finish callback still runs.
            if(r!=null&&r.Delivery.selectedQuest==__instance&&!r.Motor.Theo.Held) __2=false;
        }

        static bool AllowTake(CollectableItem __0)
        {
            var r=Carrier();
            return r==null||r.Motor.Theo.Held||r.Delivery.cargo!=__0;
        }

        // Standalone receivers use PlayMaker item checks instead of a quest.
        // Scope the count to the receiver, never the inventory, vendor or timer.
        static int RecipientCount(CollectableItem item,CollectableItemAction action)
        {
            if(!AllowTake(item)&&action.Fsm!=null)
                foreach(var state in action.Fsm.States)
                    foreach(var other in state.Actions)
                        if((other is CollectableItemTake||other is CollectableItemTakeV2)&&
                           ((CollectableItemAction)other).Item?.Value==item) return 0;
            return item.CollectedAmount;
        }

        static IEnumerable<CodeInstruction> CheckRecipient(IEnumerable<CodeInstruction> instructions)
        {
            var read=AccessTools.PropertyGetter(typeof(CollectableItem),"CollectedAmount");
            var check=AccessTools.Method(typeof(TheoDelivery),nameof(RecipientCount));
            foreach(var code in instructions)
            {
                if(code.Calls(read))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                    yield return new CodeInstruction(OpCodes.Call,check);
                }
                else yield return code;
            }
        }
    }
}
