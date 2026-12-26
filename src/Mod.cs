using System;
using System.IO;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using TUNING;

namespace SingularitySupplier {
    public sealed class Mod : KMod.UserMod2 {
        public static string Root;
        public override void OnLoad(Harmony harmony) {
            Root=path;
            base.OnLoad(harmony);
        }
    }

    internal static class Texts {
        const string Building="STRINGS.BUILDINGS.PREFABS.SINGULARITYSUPPLYDOCK.";
        internal const string Prefix="STRINGS.UI.SINGULARITYSUPPLIER.";
        static readonly Dictionary<string,string> entries=new Dictionary<string,string>();
        public static string Get(string id) { string v; return entries.TryGetValue(id,out v)?v:id; }
        static void Load(string locale) {
            string file=Path.Combine(Mod.Root,"translations",locale+".txt");
            if(!File.Exists(file))return;
            foreach(var line in File.ReadAllLines(file,System.Text.Encoding.UTF8)) {
                int i=line.IndexOf('=');
                if(i>0) entries[line.Substring(0,i).Trim()]=line.Substring(i+1);
            }
        }
        public static void Register() {
            Load("en");
            var loc=Localization.GetLocale();
            if(loc!=null && (loc.Lang==Localization.Language.Chinese ||
                    (loc.Code!=null && loc.Code.StartsWith("zh",StringComparison.OrdinalIgnoreCase)))) Load("zh");
            foreach(var kv in entries) Strings.Add(Prefix+kv.Key,kv.Value);
            Strings.Add(Building+"NAME",STRINGS.UI.FormatAsLink(Get("NAME"),DockConfig.ID.ToUpperInvariant()));
            Strings.Add(Building+"DESC",Get("DESC"));
            Strings.Add(Building+"EFFECT",Get("EFFECT"));
            Feedback.RegisterStrings();
        }
    }
    [HarmonyPatch(typeof(Localization),"Initialize")]
    static class Language {
        static void Postfix(){ Texts.Register(); }
    }
    [HarmonyPatch(typeof(GeneratedBuildings),"LoadGeneratedBuildings")]
    static class Plan {
        static void Prefix() {
            Texts.Register();
            BUILDINGS.PLANSUBCATEGORYSORTING[DockConfig.ID]="automated";
            ModUtil.AddBuildingToPlanScreen("Conveyance",DockConfig.ID,"automated","SolidTransferArm",ModUtil.BuildingOrdering.After);
        }
    }
    [HarmonyPatch(typeof(Database.Techs),"Init")]
    static class Research {
        static void Postfix(Database.Techs __instance) {
            var tech=__instance.TryGet("RoboticTools")??__instance.TryGet("ArtificialFriends")??__instance.TryGet("SolidManagement");
            if(tech!=null && !tech.unlockedItemIDs.Contains(DockConfig.ID)) tech.unlockedItemIDs.Add(DockConfig.ID);
        }
    }
    [HarmonyPatch(typeof(EnergyConsumer),"get_WattsNeededWhenActive")]
    static class PotentialLoadPatch {
        static void Postfix(EnergyConsumer __instance,ref float __result) {
            // Vanilla already returns a positive override. Only the 0 W setting
            // falls back to the building's nominal power.
            if(__result!=Balance.DefaultPower || __instance==null || __instance.BaseWattageRating>0f)return;
            var dock=__instance.GetComponent<SupplyDock>();
            if(dock!=null) __result=dock.ConfiguredWatts;
        }
    }
    [HarmonyPatch(typeof(Clearable),"MarkForClear")]
    static class SweepMarkPatch {
        static void Postfix(Clearable __instance){ WorldIndex.MarkSweepDirty(__instance); }
    }
    [HarmonyPatch(typeof(Clearable),"CancelClearing")]
    static class SweepCancelPatch {
        static void Postfix(Clearable __instance){ WorldIndex.MarkSweepDirty(__instance); }
    }
    public sealed class DockConfig : IBuildingConfig {
        public const string ID="SingularitySupplyDock";
        public override BuildingDef CreateBuildingDef() {
            var def=BuildingTemplates.CreateBuildingDef(ID,3,3,"singularity_dock_kanim",100,120f,
                new float[]{1000,1000,1000},new string[]{"Steel&Niobium&TempConductorSolid&Tungsten&Iridium",
                MATERIALS.PLASTIC,SimHashes.Katairite.ToString()},1600f,BuildLocationRule.OnFloor,
                BUILDINGS.DECOR.BONUS.TIER2,NOISE_POLLUTION.NONE);
            def.RequiresPowerInput=true;
            def.EnergyConsumptionWhenActive=Balance.DefaultPower;
            def.PowerInputOffset=new CellOffset(0,0);
            def.LogicInputPorts=LogicOperationalController.CreateSingleInputPortList(new CellOffset(0,0));
            def.AudioCategory="Metal";
            def.Overheatable=false;
            def.SelfHeatKilowattsWhenActive=0;
            def.ExhaustKilowattsWhenActive=0;
            def.Floodable=false;
            def.DefaultAnimState="idle";
            def.ViewMode=OverlayModes.Power.ID;
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.SolidConveyorIDs,ID);
            return def;
        }
        public override void DoPostConfigureComplete(GameObject go) {
            BuildingTemplates.DoPostConfigure(go);
            go.AddOrGet<BuildingEnabledButton>();
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGet<CopyBuildingSettings>();
            var cargo=go.AddOrGet<Storage>();
            cargo.capacityKg=Balance.MaxTonnes*1000f*(1+Balance.MaxNeutrons);
            cargo.showInUI=false;cargo.allowItemRemoval=false;
            cargo.showDescriptor=false;cargo.allowClearable=false;
            cargo.SetDefaultStoredItemModifiers(new List<Storage.StoredItemModifier>{
                Storage.StoredItemModifier.Hide,Storage.StoredItemModifier.Seal,Storage.StoredItemModifier.Insulate});
            go.AddOrGet<SupplyDock>();
        }
    }
}
