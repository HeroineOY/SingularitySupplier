using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace SingularitySupplier {
    public sealed partial class SupplyDock : IMultiSliderControl {
        ISliderControl[] sliders;
        public string SidescreenTitleKey {get{return Texts.Prefix+"SETTINGS";}}
        public bool SidescreenEnabled(){return true;}
        public ISliderControl[] sliderControls {
            get {
                if(sliders==null)sliders=new ISliderControl[]{
                    new Setting(this,SettingKind.Load),
                    new Setting(this,SettingKind.Power),
                    new Setting(this,SettingKind.Neutrons)
                };
                return sliders;
            }
        }
        internal string Readout {
            get {
                int busyNs=ActiveSatelliteCount();
                string starStr=neutrons>0
                    ? string.Format(" · 1+{0}{1}",neutrons,Texts.Get("STARS_UNIT"))
                    : "";
                float stored=HoldMass;
                string holdStr=stored>0.0005f
                    ? string.Format(" · {0} {1}",Texts.Get("HOLD_MASS"),Feedback.FormatMass(stored))
                    : "";
                string nsNote=(neutrons>0 && busyNs>0)?string.Format(" ({0}/{1})",busyNs,neutrons):"";
                return string.Format("{0} {1:0.0}/3000 kJ · {2:0} W · {3:0.#} t{4}{5}\n{6}：{7}{8}\n{9}：{10}",
                    Texts.Get("BATTERY"),joules/1000.0,watts,tonnes,starStr,holdStr,
                    Texts.Get("CUR_TASK"),ActiveTaskSummary,nsNote,
                    Texts.Get("LAST_DONE"),LastDoneSummary);
            }
        }
        enum SettingKind { Load, Power, Neutrons }
        sealed class Setting : ISliderControl {
            readonly SupplyDock dock;
            readonly SettingKind kind;
            internal Setting(SupplyDock dock,SettingKind kind){this.dock=dock;this.kind=kind;}
            public string SliderTitleKey {
                get {
                    return Texts.Prefix+(kind==SettingKind.Power?"POWER":kind==SettingKind.Neutrons?"NEUTRONS":"LOAD");
                }
            }
            public string SliderUnits {
                get { return kind==SettingKind.Power?" W":kind==SettingKind.Neutrons?"":" t"; }
            }
            public int SliderDecimalPlaces(int index){return kind==SettingKind.Load?1:0;}
            public float GetSliderMin(int index){return 0;}
            public float GetSliderMax(int index){
                return kind==SettingKind.Power?Balance.MaxPower:
                       kind==SettingKind.Neutrons?Balance.MaxNeutrons:Balance.MaxTonnes;
            }
            public float GetSliderValue(int index){
                return kind==SettingKind.Power?dock.watts:
                       kind==SettingKind.Neutrons?dock.neutrons:dock.tonnes;
            }
            public void SetSliderValue(float value,int index){
                if(dock==null || dock.closing || float.IsNaN(value)||float.IsInfinity(value))return;
                value=Mathf.Clamp(value,0,GetSliderMax(index));
                if(kind==SettingKind.Power){
                    dock.watts=Mathf.Round(value);
                    if(dock.consumer!=null)dock.consumer.BaseWattageRating=dock.watts;
                } else if(kind==SettingKind.Neutrons) {
                    int next=Mathf.Clamp(Mathf.RoundToInt(value),0,Balance.MaxNeutrons);
                    if(dock.neutrons!=next) {
                        dock.neutrons=next;
                        dock.syncPending=true;
                    }
                } else {
                    dock.tonnes=Mathf.Round(value*10)/10;
                }
                dock.delay=0;
                SupplyScreen.RefreshCopy(dock);
            }
            public string GetSliderTooltipKey(int i){return SliderTitleKey+"HELP";}
            public string GetSliderTooltip(int i){
                return Texts.Get(kind==SettingKind.Power?"POWERHELP":kind==SettingKind.Neutrons?"NEUTRONSHELP":"LOADHELP");
            }
        }
    }
    [HarmonyPatch(typeof(DetailsScreen),"OnPrefabInit")]
    static class RegisterScreen {
        static void Postfix(DetailsScreen __instance,List<DetailsScreen.SideScreenRef> ___sideScreens){
            foreach(var entry in ___sideScreens)if(entry.screenPrefab is SupplyScreen)return;
            var go=new GameObject("SingularitySupplyScreen",typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(__instance.transform,false);
            go.layer=__instance.gameObject.layer;
            var panel=go.AddComponent<SupplyScreen>();
            panel.ContentContainer=go;
            ___sideScreens.Add(new DetailsScreen.SideScreenRef {
                name=go.name,screenPrefab=panel,tab=DetailsScreen.SidescreenTabTypes.Config
            });
        }
    }
    public sealed class SupplyScreen : SideScreenContent,IRender200ms {
        static SupplyScreen visible;
        SupplyDock dock;
        TextMeshProUGUI readout,countLabel,followLabel,mainSupplyLabel,flushLabel,jumpLabel;
        Image followBg,mainSupplyBg,flushBg,jumpBg;
        TMP_FontAsset uiFont;
        string lastReadout;
        bool lastFollowing,lastMainDeliver,lastFlushPending,lastHasHold;
        readonly Dictionary<string,GameObject> checks=new Dictionary<string,GameObject>();
        readonly Dictionary<string,Image> rows=new Dictionary<string,Image>();
        static readonly Color Active=new Color32(73,100,124,255),Off=new Color32(47,48,62,255);
        static readonly Color FollowIdle=new Color32(58,92,130,255),FollowOn=new Color32(198,132,42,255);
        static readonly Color FlushReady=new Color32(138,82,66,255),FlushBusy=new Color32(176,120,46,255);
        public override bool IsValidForTarget(GameObject go){return go!=null && go.GetComponent<SupplyDock>()!=null;}
        public override string GetTitle(){return Texts.Get("TASKS");}
        public override int GetSideScreenSortOrder(){return 10;}
        public override void ClearTarget(){dock=null;lastReadout=null;}
        public override void SetTarget(GameObject go) {
            dock=go!=null?go.GetComponent<SupplyDock>():null;
            visible=this;
            lastReadout=null;
            if(readout==null)BuildPanel();
            RefreshRows();
        }
        internal static void RefreshCopy(SupplyDock d){
            if(visible!=null && visible.dock==d)visible.RefreshRows();
        }
        public void Render200ms(float dt){
            if(dock==null || readout==null || !gameObject.activeInHierarchy)return;
            string text=dock.Readout;
            if(text!=lastReadout){lastReadout=text;readout.text=text;}
            bool following=dock.IsFollowing;
            if(following!=lastFollowing)UpdateFollowVisual(following);
            bool md=dock.MainDeliverEnabled,fp=dock.FlushPending,hh=dock.HoldMass>0.0005f;
            if(md!=lastMainDeliver || fp!=lastFlushPending || hh!=lastHasHold)UpdateModeVisual(md,fp,hh);
        }
        void UpdateFollowVisual(bool following) {
            lastFollowing=following;
            if(followLabel!=null)followLabel.text=Texts.Get(following?"FOLLOW_ON":"FOLLOW");
            if(followBg!=null)followBg.color=following?FollowOn:FollowIdle;
        }
        void UpdateModeVisual(bool mainOn,bool flushPending,bool hasHold) {
            if(jumpLabel!=null)jumpLabel.text=Texts.Get(dock.TeleportEnabled?"JUMP_ON":"JUMP_OFF");
            if(jumpBg!=null)jumpBg.color=dock.TeleportEnabled?FollowIdle:Off;
            lastMainDeliver=mainOn;lastFlushPending=flushPending;lastHasHold=hasHold;
            if(mainSupplyLabel!=null)mainSupplyLabel.text=Texts.Get(mainOn?"MAIN_SUPPLY_ON":"MAIN_SUPPLY_OFF");
            if(mainSupplyBg!=null)mainSupplyBg.color=mainOn?Active:Off;
            if(flushLabel!=null)flushLabel.text=Texts.Get(flushPending?"FLUSH_WAIT":"FLUSH_BTN");
            if(flushBg!=null)flushBg.color=flushPending?FlushBusy:(hasHold?FlushReady:Off);
        }
        GameObject MakeObj(Transform parent,string name) {
            var go=new GameObject(name,typeof(RectTransform));
            go.layer=gameObject.layer;
            go.transform.SetParent(parent,false);
            return go;
        }
        TextMeshProUGUI AddLabel(Transform parent,string text,float leftPad,float rightPad,float maxSize,TextAlignmentOptions align) {
            var go=MakeObj(parent,"Label");
            var rt=(RectTransform)go.transform;
            rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;
            rt.offsetMin=new Vector2(leftPad,1);rt.offsetMax=new Vector2(-rightPad,-1);
            var label=go.AddComponent<TextMeshProUGUI>();
            if(uiFont!=null)label.font=uiFont;
            label.color=Color.white;label.raycastTarget=false;
            label.enableAutoSizing=true;label.fontSizeMin=8.2f;label.fontSizeMax=maxSize;
            label.overflowMode=TextOverflowModes.Ellipsis;
            label.alignment=align;
            label.text=text;
            return label;
        }
        void AddChoice(Transform rowParent,string id,string text,bool bulk) {
            var item=MakeObj(rowParent,id);
            var le=item.AddComponent<LayoutElement>();
            le.minWidth=0;le.flexibleWidth=1;le.preferredHeight=20;
            var image=item.AddComponent<Image>();
            image.color=bulk?(Color)new Color32(126,68,106,255):Active;
            var button=item.AddComponent<Button>();button.targetGraphic=image;
            var colors=button.colors;
            colors.highlightedColor=new Color(1.12f,1.12f,1.16f,1f);
            colors.pressedColor=new Color(0.84f,0.84f,0.9f,1f);
            button.colors=colors;
            if(!bulk){
                var box=MakeObj(item.transform,"Box");
                var bt=(RectTransform)box.transform;
                bt.anchorMin=new Vector2(0,0.5f);bt.anchorMax=new Vector2(0,0.5f);
                bt.pivot=new Vector2(0,0.5f);
                bt.anchoredPosition=new Vector2(5,0);bt.sizeDelta=new Vector2(11,11);
                box.AddComponent<Image>().color=new Color32(24,26,36,255);
                var dot=MakeObj(box.transform,"Check");
                var dt=(RectTransform)dot.transform;
                dt.anchorMin=Vector2.zero;dt.anchorMax=Vector2.one;
                dt.offsetMin=new Vector2(2,2);dt.offsetMax=new Vector2(-2,-2);
                dot.AddComponent<Image>().color=new Color32(255,200,82,255);
                checks[id]=dot;rows[id]=image;
            }
            AddLabel(item.transform,text,bulk?3:20,3,11f,bulk?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft);
            button.onClick.AddListener(delegate{
                if(dock==null)return;
                if(bulk)foreach(string key in checks.Keys)dock.Enable(key,id=="ALL");
                else dock.Enable(id,!dock.Enabled(id));
                RefreshRows();
            });
        }
        void BuildPanel() {
            var sample=DetailsScreen.Instance!=null?DetailsScreen.Instance.GetComponentInChildren<LocText>(true):null;
            if(sample!=null)uiFont=sample.font;
            var types=Db.Get().ChoreGroups.Hauling.choreTypes;

            // Compact, strictly clipped vertical layout sized to sit cleanly inside ONI's SideScreen frame.
            gameObject.AddOrGet<RectMask2D>();
            var rootLayout=gameObject.AddOrGet<VerticalLayoutGroup>();
            rootLayout.padding=new RectOffset(4,4,3,4);
            rootLayout.spacing=3;
            rootLayout.childAlignment=TextAnchor.UpperCenter;
            rootLayout.childControlWidth=true;
            rootLayout.childControlHeight=true;
            rootLayout.childForceExpandWidth=true;
            rootLayout.childForceExpandHeight=false;

            var le=gameObject.AddOrGet<LayoutElement>();
            le.minWidth=0;le.preferredWidth=248;le.flexibleWidth=1;
            le.minHeight=240;le.preferredHeight=240;le.flexibleHeight=0;

            // 1. Live telemetry card: charge + active task + last completed supply (52 px)
            var card=MakeObj(transform,"PowerCard");
            var cardLe=card.AddComponent<LayoutElement>();
            cardLe.minHeight=52;cardLe.preferredHeight=52;cardLe.flexibleWidth=1;
            card.AddComponent<Image>().color=new Color32(28,30,42,255);
            readout=AddLabel(card.transform,"",5,5,10.5f,TextAlignmentOptions.MidlineLeft);

            // 2. Action bar: Select All / Clear All / Follow Camera / Count badge (20 px)
            var bulkRow=MakeObj(transform,"BulkRow");
            var bulkLe=bulkRow.AddComponent<LayoutElement>();
            bulkLe.minHeight=20;bulkLe.preferredHeight=20;bulkLe.flexibleWidth=1;
            var bulkHl=bulkRow.AddComponent<HorizontalLayoutGroup>();
            bulkHl.spacing=3;bulkHl.childControlWidth=true;bulkHl.childControlHeight=true;
            bulkHl.childForceExpandWidth=true;bulkHl.childForceExpandHeight=true;
            AddChoice(bulkRow.transform,"ALL",Texts.Get("ALL"),true);
            AddChoice(bulkRow.transform,"NONE",Texts.Get("NONE"),true);

            var followBtnGo=MakeObj(bulkRow.transform,"FollowCam");
            var fLe=followBtnGo.AddComponent<LayoutElement>();
            fLe.minWidth=0;fLe.flexibleWidth=1.25f;fLe.preferredHeight=20;
            followBg=followBtnGo.AddComponent<Image>();
            followBg.color=FollowIdle;
            var fBtn=followBtnGo.AddComponent<Button>();fBtn.targetGraphic=followBg;
            var fCols=fBtn.colors;
            fCols.highlightedColor=new Color(1.14f,1.14f,1.18f,1f);
            fCols.pressedColor=new Color(0.84f,0.84f,0.9f,1f);
            fBtn.colors=fCols;
            followLabel=AddLabel(followBtnGo.transform,Texts.Get("FOLLOW"),2,2,10.5f,TextAlignmentOptions.Center);
            fBtn.onClick.AddListener(delegate{
                if(dock!=null)dock.ToggleFollowCamera();
            });

            var badge=MakeObj(bulkRow.transform,"Count");
            var bLe=badge.AddComponent<LayoutElement>();
            bLe.minWidth=36;bLe.preferredWidth=38;bLe.flexibleWidth=0;
            badge.AddComponent<Image>().color=Off;
            countLabel=AddLabel(badge.transform,"",2,2,10f,TextAlignmentOptions.Center);

            // 2b. Carrier control strip: Main direct-deliver toggle + Flush void hold (20 px)
            var modeRow=MakeObj(transform,"ModeRow");
            var modeLe=modeRow.AddComponent<LayoutElement>();
            modeLe.minHeight=20;modeLe.preferredHeight=20;modeLe.flexibleWidth=1;
            var modeHl=modeRow.AddComponent<HorizontalLayoutGroup>();
            modeHl.spacing=3;modeHl.childControlWidth=true;modeHl.childControlHeight=true;
            modeHl.childForceExpandWidth=true;modeHl.childForceExpandHeight=true;

            var mainBtnGo=MakeObj(modeRow.transform,"MainDeliver");
            var mLe=mainBtnGo.AddComponent<LayoutElement>();
            mLe.minWidth=0;mLe.flexibleWidth=1.45f;mLe.preferredHeight=20;
            mainSupplyBg=mainBtnGo.AddComponent<Image>();
            mainSupplyBg.color=Off;
            var mBtn=mainBtnGo.AddComponent<Button>();mBtn.targetGraphic=mainSupplyBg;
            var mCols=mBtn.colors;
            mCols.highlightedColor=new Color(1.14f,1.14f,1.18f,1f);
            mCols.pressedColor=new Color(0.84f,0.84f,0.9f,1f);
            mBtn.colors=mCols;
            mainSupplyLabel=AddLabel(mainBtnGo.transform,Texts.Get("MAIN_SUPPLY_OFF"),3,3,10.2f,TextAlignmentOptions.Center);
            mBtn.onClick.AddListener(delegate{
                if(dock!=null)dock.ToggleMainDeliver();
            });

            var flushBtnGo=MakeObj(modeRow.transform,"FlushHold");
            var flLe=flushBtnGo.AddComponent<LayoutElement>();
            flLe.minWidth=0;flLe.flexibleWidth=1f;flLe.preferredHeight=20;
            flushBg=flushBtnGo.AddComponent<Image>();
            flushBg.color=Off;
            var flBtn=flushBtnGo.AddComponent<Button>();flBtn.targetGraphic=flushBg;
            flBtn.colors=mCols;
            flushLabel=AddLabel(flushBtnGo.transform,Texts.Get("FLUSH_BTN"),3,3,10.2f,TextAlignmentOptions.Center);
            flBtn.onClick.AddListener(delegate{
                if(dock!=null)dock.RequestFlushHold();
            });

            var jumpGo=MakeObj(transform,"TaskTeleport");
            var jumpLe=jumpGo.AddComponent<LayoutElement>();
            jumpLe.minHeight=20;jumpLe.preferredHeight=20;jumpLe.flexibleWidth=1;
            jumpBg=jumpGo.AddComponent<Image>();
            var jumpBtn=jumpGo.AddComponent<Button>();jumpBtn.targetGraphic=jumpBg;
            jumpBtn.colors=mCols;
            jumpLabel=AddLabel(jumpGo.transform,"",3,3,10.5f,TextAlignmentOptions.Center);
            jumpBtn.onClick.AddListener(delegate{
                if(dock!=null)dock.SetTeleport(!dock.TeleportEnabled);
            });

            // Keep the same total side screen height and scroll all task filters.
            var viewport=MakeObj(transform,"ListViewport");
            var vpLe=viewport.AddComponent<LayoutElement>();
            vpLe.minHeight=109;vpLe.preferredHeight=109;vpLe.flexibleWidth=1;vpLe.flexibleHeight=0;
            viewport.AddComponent<Image>().color=new Color32(24,26,36,180);
            viewport.AddComponent<RectMask2D>();
            var scroll=viewport.AddComponent<ScrollRect>();
            scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity=24f;
            scroll.viewport=(RectTransform)viewport.transform;

            var content=MakeObj(viewport.transform,"Content");
            var crt=(RectTransform)content.transform;
            crt.anchorMin=new Vector2(0,1);crt.anchorMax=new Vector2(1,1);
            crt.pivot=new Vector2(0.5f,1);crt.anchoredPosition=Vector2.zero;crt.sizeDelta=Vector2.zero;
            var cvl=content.AddComponent<VerticalLayoutGroup>();
            cvl.padding=new RectOffset(2,2,2,2);cvl.spacing=2;
            cvl.childControlWidth=true;cvl.childControlHeight=true;
            cvl.childForceExpandWidth=true;cvl.childForceExpandHeight=false;
            var csf=content.AddComponent<ContentSizeFitter>();
            csf.horizontalFit=ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            scroll.content=crt;

            var list=new List<KeyValuePair<string,string>>();
            var seen=new HashSet<string>();
            foreach(var type in types)
                if(type!=null && (OrderLease.SupportedFetch(type) || type==Db.Get().ChoreTypes.EmptyStorage) &&
                    seen.Add(type.Id))list.Add(new KeyValuePair<string,string>(type.Id,type.Name));
            var storeType=Db.Get().ChoreTypes.StorageFetch;
            if(storeType!=null && seen.Add(storeType.Id))
                list.Add(new KeyValuePair<string,string>(storeType.Id,Texts.Get("STORE_MAT")));
            for(int i=0;i<list.Count;i+=2) {
                var rowGo=MakeObj(content.transform,"Row"+(i/2));
                var rLe=rowGo.AddComponent<LayoutElement>();
                rLe.minHeight=20;rLe.preferredHeight=20;rLe.flexibleWidth=1;
                var rHl=rowGo.AddComponent<HorizontalLayoutGroup>();
                rHl.spacing=3;rHl.childControlWidth=true;rHl.childControlHeight=true;
                rHl.childForceExpandWidth=true;rHl.childForceExpandHeight=true;
                AddChoice(rowGo.transform,list[i].Key,list[i].Value,false);
                if(i+1<list.Count) AddChoice(rowGo.transform,list[i+1].Key,list[i+1].Value,false);
                else {
                    var spacer=MakeObj(rowGo.transform,"Spacer");
                    var sLe=spacer.AddComponent<LayoutElement>();
                    sLe.minWidth=0;sLe.flexibleWidth=1;
                }
            }
        }
        void RefreshRows(){
            if(dock==null)return;
            int on=0,total=checks.Count;
            foreach(var entry in checks){
                bool enabled=dock.Enabled(entry.Key);entry.Value.SetActive(enabled);
                rows[entry.Key].color=enabled?Active:Off;
                if(enabled)on++;
            }
            if(countLabel!=null)countLabel.text=on+"/"+total;
            if(readout!=null){lastReadout=dock.Readout;readout.text=lastReadout;}
            UpdateFollowVisual(dock.IsFollowing);
            UpdateModeVisual(dock.MainDeliverEnabled,dock.FlushPending,dock.HoldMass>0.0005f);
        }
    }
}
