using System;
using UnityEngine;

namespace SingularitySupplier {
    // Native ONI visual feedback: item-icon PopFX on collect/deliver/empty + live building StatusItem.
    internal static class Feedback {
        static StatusItem activeStatus;
        internal static StatusItem TaskStatusItem {
            get {
                if(activeStatus==null) {
                    // Use the 11-arg literal constructor so StatusItem never throws on missing STRINGS keys.
                    activeStatus=new StatusItem(
                        "SingularitySupplyTask",
                        "{TASK}",
                        "{DETAIL}",
                        "",
                        StatusItem.IconType.Info,
                        NotificationType.Neutral,
                        false,
                        OverlayModes.None.ID,
                        129022,
                        false,
                        ResolveText);
                    activeStatus.resolveTooltipCallback=ResolveText;
                }
                return activeStatus;
            }
        }
        static string ResolveText(string str,object data) {
            var dock=data as SupplyDock;
            if(dock==null || string.IsNullOrEmpty(str))return str;
            if(str.IndexOf("{DETAIL}",StringComparison.Ordinal)>=0)
                return str.Replace("{DETAIL}",dock.StatusTooltip);
            if(str.IndexOf("{TASK}",StringComparison.Ordinal)>=0)
                return str.Replace("{TASK}",dock.StatusLine);
            return str;
        }
        internal static void RegisterStrings() {
            Strings.Add("STRINGS.BUILDINGS.STATUSITEMS.SINGULARITYSUPPLYTASK.NAME","{TASK}");
            Strings.Add("STRINGS.BUILDINGS.STATUSITEMS.SINGULARITYSUPPLYTASK.TOOLTIP","{DETAIL}");
        }
        internal static string FormatMass(float kg) {
            return GameUtil.GetFormattedMass(kg,GameUtil.TimeSlice.None,GameUtil.MetricMassFormat.UseThreshold,true,"0.#");
        }
        static bool CanPop(int worldId) {
            return PopFXManager.Instance!=null && ClusterManager.Instance!=null &&
                   ClusterManager.Instance.activeWorldId==worldId;
        }
        internal static Tuple<Sprite,Color> SafeItemSprite(GameObject itemGo,Tag itemTag) {
            try {
                if(itemGo!=null) {
                    var ui=Def.GetUISprite((object)itemGo,"ui",false);
                    if(ui!=null && ui.first!=null)return ui;
                }
                if(itemTag.IsValid) {
                    var prefab=Assets.GetPrefab(itemTag);
                    if(prefab!=null) {
                        var ui=Def.GetUISprite((object)prefab,"ui",false);
                        if(ui!=null && ui.first!=null)return ui;
                    }
                    var uiTag=Def.GetUISprite((object)itemTag,"ui",false);
                    if(uiTag!=null && uiTag.first!=null)return uiTag;
                }
            } catch { }
            return null;
        }
        internal static void PopDeliver(int worldId,Transform target,GameObject itemGo,Tag itemTag,string itemName,float kg,string destName) {
            if(!CanPop(worldId) || target==null)return;
            try {
                var ui=SafeItemSprite(itemGo,itemTag);
                Sprite itemSprite=ui!=null?ui.first:PopFXManager.Instance.sprite_Resource;
                string text=string.Format("+{0} {1}",FormatMass(kg),itemName);
                // Match Storage.SpawnStorePopFX arg order: mainIcon = item sprite (tinted), secondaryIcon = plus badge.
                var fx=PopFXManager.Instance.SpawnFX(
                    itemSprite,
                    PopFXManager.Instance.sprite_Plus,
                    text,
                    target,
                    new Vector3(0f,0.45f,0f),
                    1.8f,
                    true,
                    false,
                    false);
                if(fx!=null && ui!=null && fx.MainIconDisplay!=null)fx.SetIconTint(ui.second);
            } catch { }
        }
        internal static void PopCollect(int worldId,Transform anchor,Vector3 worldPos,GameObject itemGo,Tag itemTag,string itemName,float kg) {
            if(!CanPop(worldId) || anchor==null)return;
            try {
                var ui=SafeItemSprite(itemGo,itemTag);
                Sprite itemSprite=ui!=null?ui.first:PopFXManager.Instance.sprite_Resource;
                string text=string.Format("{0} {1} {2}",Texts.Get("POP_PICK"),FormatMass(kg),itemName);
                Vector3 offset=worldPos-anchor.position+new Vector3(0f,0.35f,0f);
                var fx=PopFXManager.Instance.SpawnFX(
                    itemSprite,
                    PopFXManager.Instance.sprite_Resource,
                    text,
                    anchor,
                    offset,
                    1.25f,
                    true,
                    false,
                    false);
                if(fx!=null && ui!=null && fx.MainIconDisplay!=null)fx.SetIconTint(ui.second);
            } catch { }
        }
        internal static void PopEmpty(int worldId,Transform target,string buildingName) {
            if(!CanPop(worldId) || target==null)return;
            try {
                string text=string.Format("{0} {1}",Texts.Get("POP_EMPTY"),buildingName);
                PopFXManager.Instance.SpawnFX(
                    PopFXManager.Instance.sprite_Resource,
                    text,
                    target,
                    new Vector3(0f,0.45f,0f),
                    1.6f,
                    false,
                    false);
            } catch { }
        }
    }
}
