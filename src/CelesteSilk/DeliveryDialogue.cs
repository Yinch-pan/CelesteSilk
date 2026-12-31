using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using TeamCherry.Localization;
using Q=QuestPlaymakerActions;

namespace CelesteSilk
{
    internal sealed partial class TheoDelivery
    {
        static void InstallDialogue(Harmony harmony)
        {
            HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(TheoDelivery),name);
            harmony.Patch(AccessTools.Method(typeof(RunDialogueBase),"StartDialogue"),
                prefix:Hook(nameof(OfferRecovery)));
            harmony.Patch(AccessTools.Method(typeof(RunDialogueBase),"OnExit"),
                prefix:Hook(nameof(CloseRecovery)));
            foreach(var type in new[]{typeof(Q.CheckQuestState),typeof(Q.CheckQuestStateV2)})
                harmony.Patch(AccessTools.Method(type,"DoQuestAction"),prefix:Hook(nameof(CheckReceiver)));
            foreach(var type in new[]{typeof(Q.EndQuest),typeof(Q.EndQuestV2),typeof(Q.TryEndQuest),typeof(Q.TryEndQuestV2)})
                harmony.Patch(AccessTools.Method(type,"DoQuestAction"),prefix:Hook(nameof(StartTurnIn)));
            foreach(var type in new[]{typeof(Q.GetQuestReward),typeof(Q.GetQuestRewardV2)})
                harmony.Patch(AccessTools.Method(type,"DoQuestAction"),prefix:Hook(nameof(CheckReward)));
        }

        static RunDialogueBase? offer;
        static bool OfferRecovery(RunDialogueBase __instance)
        {
            if(__instance.State?.Name!="In Progress"||__instance.Owner==null||
               __instance.Owner.name!="Couriers Quest Giver"||__instance.Fsm.Name!="Dialogue") return true;
            var r=Carrier();
            if(r==null||!r.Delivery.LeftBehind||r.Motor.Theo.Held) return true;
            var delivery=r.Delivery;
            var item=delivery.cargo!;
            if(item.CollectedAmount<=0||delivery.Current()!=item) return true;
            var language=Language.CurrentLanguage();
            string prompt=language==LanguageCode.ZH_TW||language==LanguageCode.ZH_HK?
                "重新領取遺失的貨物？剩餘耐久與時間不會重置。":
                language.ToString().StartsWith("ZH",StringComparison.Ordinal)?
                "重新领取遗失的货物？剩余耐久和时间不会重置。":
                "Recover the lost delivery? Remaining durability and time will stay the same.";
            offer=__instance;
            void Answer(bool yes)
            {
                if(offer!=__instance) return;
                offer=null;
                if(__instance.Owner==null||__instance.Fsm.ActiveState!=__instance.State) return;
                if(yes&&Carrier()==r&&delivery.LeftBehind&&delivery.cargo==item&&
                   item.CollectedAmount>0&&delivery.Current()==item)
                {
                    // Move the only live parcel. Never collect again or reset its timer.
                    delivery.loose.Item=null;
                    r.Motor.SetDelivery(false);
                    delivery.Sync(r);
                    delivery.Play(Movement.SummitTheo.Cue.Lift);
                }
                __instance.Fsm.Event("CONVO_END");
            }
            DialogueYesNoBox.Open(()=>Answer(true),()=>Answer(false),false,prompt,null);
            return false;
        }
        static void CloseRecovery(RunDialogueBase __instance)
        {
            if(offer!=__instance) return;
            offer=null;
            DialogueYesNoBox.ForceClose();
        }

        // Restrict these checks to the delivery receiver. The sender and
        // quest log must still see the order as active while it is missing.
        static bool Receiver(Fsm fsm,FullQuestBase quest)
        {
            if(!Enabled||quest.Targets.Count!=1||quest.Targets[0].Counter is not DeliveryQuestItem) return false;
            foreach(var state in fsm.States)
                foreach(var action in state.Actions)
                    if(action is Q.EndQuest or Q.EndQuestV2 or Q.TryEndQuest or Q.TryEndQuestV2)
                        if(((Q.QuestFsmAction)action).Quest?.Value==quest) return true;
            return false;
        }
        static bool HasParcel(FullQuestBase quest)
        {
            var r=Carrier();
            return r!=null&&r.Delivery.selectedQuest==quest&&r.Motor.Theo.Held&&
                r.Delivery.cargo!.CollectedAmount>0;
        }
        static bool CheckReceiver(Q.QuestFsmAction __instance,FullQuestBase __0)
        {
            if(!__0.IsAccepted||__0.IsCompleted||!Receiver(__instance.Fsm,__0)||HasParcel(__0)) return true;
            var missing=__instance is Q.CheckQuestStateV2 v2?v2.NotTrackedEvent:
                ((Q.CheckQuestState)__instance).NotTrackedEvent;
            if(missing!=null) __instance.Fsm.Event(missing);
            return false;
        }

        // EndQuest's native finish callback also runs on failure. Associate
        // each reward with a single successful hand-in in this same dialogue.
        sealed class TurnIn { internal FullQuestBase? Quest; }
        static readonly ConditionalWeakTable<Fsm,TurnIn> pending=new();
        static bool StartTurnIn(Q.QuestFsmAction __instance,FullQuestBase __0)
        {
            if(!Receiver(__instance.Fsm,__0)) return true;
            var turn=pending.GetOrCreateValue(__instance.Fsm);
            turn.Quest=null;
            if(__0.IsAccepted&&!__0.IsCompleted&&HasParcel(__0))
            {
                turn.Quest=__0;
                return true;
            }
            if(__instance is Q.TryEndQuestV2 v2) __instance.Fsm.Event(v2.FailEvent);
            else if(__instance is Q.TryEndQuest v1) __instance.Fsm.Event(v1.FailEvent);
            __instance.Finish();
            return false;
        }
        static bool CheckReward(Q.QuestFsmAction __instance,FullQuestBase __0)
        {
            if(!Receiver(__instance.Fsm,__0)) return true;
            if(pending.TryGetValue(__instance.Fsm,out var turn)&&turn.Quest==__0)
            {
                turn.Quest=null;
                if(__0.IsCompleted) return true;
            }
            // SavedItemGet skips a null item. Clear stale outputs on a retry.
            if(__instance is Q.GetQuestRewardV2 v2)
            {
                v2.StoreReward.Value=null;
                v2.StoreAmount.Value=0;
            }
            else ((Q.GetQuestReward)__instance).StoreReward.Value=null;
            return false;
        }
    }
}
