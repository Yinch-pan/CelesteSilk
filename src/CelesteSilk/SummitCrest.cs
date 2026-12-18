using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TeamCherry.Localization;
using UnityEngine;

namespace CelesteSilk
{
    internal static class SummitCrest
    {
        // Serialized by the game. Display names must not change this key.
        internal const string Id="yinch.celestesilk.Summit";
        static readonly MethodInfo Copy=AccessTools.Method(typeof(object),"MemberwiseClone");
        static CrestArt? art;
        internal static Sprite? Orb => art?.Orb;
        static ToolCrest? crest;
        static ToolCrestList? list;

        internal static void Install(Harmony harmony)
        {
            void Hook(MethodBase method,string handler,bool before=false)
            {
                var patch=new HarmonyMethod(typeof(SummitCrest),handler);
                harmony.Patch(method,before?patch:null,before?null:patch);
            }
            Hook(AccessTools.Method(typeof(ToolItemManager),"Awake"),nameof(Register));
            Hook(AccessTools.Method(typeof(InventoryToolCrestList),"SetupCrests"),nameof(Prepare),true);
            Hook(AccessTools.Method(typeof(LocalisedString),"ToString",new[]{typeof(bool)}),nameof(Translate),true);
            Hook(AccessTools.Constructor(typeof(SaveGameData),new[]{typeof(PlayerData),typeof(SceneData)}),nameof(Snapshot));
            Hook(AccessTools.Method(typeof(GameManager),"SetLoadedGameData",new[]{typeof(SaveGameData),typeof(int)}),nameof(Load),true);
        }
        static void Register(ToolCrestList ___crestList)
        {
            if(___crestList==null||___crestList.GetByName(Id)!=null) return;
            var template=___crestList.GetByName("Wanderer");
            if(template==null||!template.IsBaseVersion) { Plugin.Instance!.Report("Missing Wanderer crest template"); return; }
            var item=UnityEngine.Object.Instantiate(template);
            item.name=Id;
            void Set(string field,object value) => AccessTools.Field(typeof(ToolCrest),field).SetValue(item,value);
            // Mark as a variant for native achievement counts, without calling
            // OnValidate or linking it as Wanderer's upgrade.
            Set("previousVersion",template);
            Set("slots",CreateSlots());
            Set("hasCustomAction",false);
            Set("displayName",new LocalisedString(Id,"name"));
            Set("description",new LocalisedString(Id,"description"));
            Set("equipText",new LocalisedString(Id,"equip"));
            Set("itemNamePrefix",new LocalisedString(Id,"name"));
            art??=new CrestArt(template);
            Set("crestSprite",art.Icon);
            Set("crestSilhouette",art.Silhouette);
            Set("crestGlow",art.Glow);
            ___crestList.Add(item);
            list=___crestList; crest=item;
            Plugin.Instance!.Report("Madeline crest registered, slots="+item.Slots.Length);
        }
        static ToolCrest.SlotInfo[] CreateSlots()
        {
            // Logical column order in the tools pane:
            //    2 blue     1 red      3 blue
            //    4 yellow   0 skill    5 yellow
            // Keep save indices and navigation stable. The skill sits inside
            // the mountain, the tool above the star and charms to either side.
            ToolCrest.SlotInfo Slot(ToolItemType type,float x,float y,int up,int down,int left,int right)
                => new ToolCrest.SlotInfo {
                    Type=type, Position=new Vector2(x,y),
                    AttackBinding=type==ToolItemType.Red?AttackToolBinding.Up:AttackToolBinding.Neutral,
                    IsLocked=type==ToolItemType.Blue,
                    NavUpIndex=up, NavDownIndex=down, NavLeftIndex=left, NavRightIndex=right,
                    NavUpFallbackIndex=up==2||up==3?1:-1, NavDownFallbackIndex=-1,
                    NavLeftFallbackIndex=left==2?4:-1, NavRightFallbackIndex=right==3?5:-1
                };
            return new[] {
                Slot(ToolItemType.Skill,   0,   -1.28f,  1,-1, 4, 5),
                Slot(ToolItemType.Red,     0,    2.67f, -1, 0, 2, 3),
                Slot(ToolItemType.Blue,  -2.22f, 1.20f, -1, 4,-1, 1),
                Slot(ToolItemType.Blue,   2.22f, 1.20f, -1, 5, 1,-1),
                Slot(ToolItemType.Yellow,-2.22f,-2.70f,  2,-1,-1, 0),
                Slot(ToolItemType.Yellow, 2.22f,-2.70f,  3,-1, 0,-1)
            };
        }
        static bool Translate(LocalisedString __instance,ref string __result)
        {
            if(__instance.Sheet!=Id) return true;
            var language=Language.CurrentLanguage();
            bool zh=language.ToString().StartsWith("ZH",StringComparison.Ordinal);
            bool traditional=language==LanguageCode.ZH_TW||language==LanguageCode.ZH_HK;
            string name=traditional?"蔚藍":zh?"蔚蓝":"Madeline";
            __result=__instance.Key switch {
                "description" when Runtime.ReplacesAttack(HeroController.instance)=>zh?
                    "按住攻击键攀墙或抓住披风滑翔。冲刺和高速移动均可攻击。命中恢复一格，击杀或下冲弹起补满。":
                    "Hold Attack to climb or catch the cloak. Dash or move at speed to strike. Hits restore one dash. Kills and downward bounces refill all.",
                "description"=>zh?"八向冲刺，攀墙越岭。冲撞敌人后弹开，恢复一次冲刺，可立即改向追击。":
                    "Climb walls and dash in eight directions. Strike a foe mid-dash to rebound and regain a dash.",
                "equip"=>(traditional?"裝備":zh?"装备":"Equip ")+name,
                _=>name
            };
            return false;
        }
        internal static void Prepare()
        {
            if(crest==null||!PlayerData.HasInstance) return;
            if(crest.IsUnlocked) { MigrateSlots(PlayerData.instance.ToolEquips); return; }
            var slots=new List<ToolCrestsData.SlotData>();
            foreach(var slot in crest.Slots) slots.Add(new ToolCrestsData.SlotData{IsUnlocked=!slot.IsLocked});
            crest.SaveData=new ToolCrestsData.Data{IsUnlocked=true,Slots=slots};
        }

        // The Wanderer template used by older versions had a third yellow
        // socket at index 4. Keep both side assignments whenever possible.
        internal static void MigrateSlots(ToolCrestsData equips)
        {
            var data=equips.GetData(Id);
            var old=data.Slots;
            if(old==null||old.Count!=7) return;
            var slots=new List<ToolCrestsData.SlotData>{old[0],old[1],old[2],old[3],old[5],old[6]};
            for(int i=4;i<6;i++)
            {
                if(!string.IsNullOrEmpty(slots[i].EquippedTool)) continue;
                var slot=slots[i];
                slot.EquippedTool=old[4].EquippedTool;
                slots[i]=slot;
                break;
            }
            data.Slots=slots;
            equips.SetData(Id,data);
        }

        // Save on a separate instance. The game serializes asynchronously.
        // Keep vanilla IDs readable even if the player removes the DLL.
        static void Snapshot(SaveGameData __instance)
        {
            var live=__instance.playerData;
            if(live==null||live.ToolEquips==null) return;
            bool active=live.CurrentCrestID==Id, previous=live.PreviousCrestID==Id;
            if(!active&&!previous) return;
            var save=(PlayerData)Copy.Invoke(live,null);
            if(active) save.CurrentCrestID=Fallback(live,live.PreviousCrestID);
            // In Slab_16 the game can save Cloakless as current and later
            // AutoEquip the previous crest. Keep this exit usable without us.
            if(previous) save.PreviousCrestID=Fallback(live,save.CurrentCrestID);
            save.ToolEquips=Remap(live.ToolEquips,Id,Id+(active?"@":"~")+save.CurrentCrestID);
            __instance.playerData=save;
        }
        static string Fallback(PlayerData live,string preferred)
        {
            if(!string.IsNullOrEmpty(preferred)&&preferred!=Id&&preferred!="Cloakless"&&
               live.ToolEquips.GetData(preferred).IsUnlocked)
            {
                var item=ToolItemManager.GetCrestByName(preferred);
                if(item!=null&&!item.IsHidden&&!item.IsUpgradedVersionUnlocked) return preferred;
            }
            return live.ToolEquips.GetData("Hunter_v3").IsUnlocked?"Hunter_v3":
                live.ToolEquips.GetData("Hunter_v2").IsUnlocked?"Hunter_v2":"Hunter";
        }
        static ToolCrestsData Remap(ToolCrestsData source,string from,string to)
        {
            var result=new ToolCrestsData();
            foreach(var entry in source.Enumerate())
            {
                var data=entry.Value;
                if(data.Slots!=null) data.Slots=new List<ToolCrestsData.SlotData>(data.Slots);
                result.SetData(entry.Key==from?to:entry.Key,data);
            }
            return result;
        }
        internal static void Load(SaveGameData __0)
        {
            var pd=__0.playerData;
            if(crest==null||pd?.ToolEquips==null) return;
            foreach(string name in pd.ToolEquips.GetValidNames())
            {
                if(!name.StartsWith(Id+"@",StringComparison.Ordinal)&&!name.StartsWith(Id+"~",StringComparison.Ordinal)) continue;
                pd.ToolEquips=Remap(pd.ToolEquips,name,Id);
                if(name==Id+"@"+pd.CurrentCrestID) pd.CurrentCrestID=Id;
                if(name==Id+"~"+pd.CurrentCrestID) pd.PreviousCrestID=Id;
                break;
            }
            // Also migrate unequipped crests saved under the unmarked ID.
            MigrateSlots(pd.ToolEquips);
        }
        internal static void Remove()
        {
            if(crest!=null)
            {
                if(list!=null) list.Remove(crest);
                UnityEngine.Object.Destroy(crest);
            }
            art?.Dispose(); art=null; crest=null; list=null;
        }
    }
}
