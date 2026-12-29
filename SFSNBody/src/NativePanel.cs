using System;
using SFS.UI.ModGUI;
using TMPro;
using UnityEngine;
using Tracking = SFSNBody.MapFrame.Tracking;
using Ui = SFS.UI.ModGUI.Builder;
using static SFSNBody.Words;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        // Coordinates are in ModGUI units, measured from the upper left.
        // The pointer dispatcher uses these same bounds for every page.
        internal const int Width=800, Height=1000, TabWidth=600, TabHeight=76, TitleHeight=80;
        internal const int BodyTop=172, BodyPitch=78, BodyHeight=66, RailX=754, RailStart=720;
        internal const int DurationY=568, DurationH=54, SliderX=252, SliderWidth=254;
        internal const int ScrollHeight=BodyPitch*(VisibleRows-1)+BodyHeight;
        private static readonly Color Muted=new Color(0.73f,0.78f,0.84f);
        private static readonly Color Readout=new Color(0.88f,0.91f,0.96f);
        private RectTransform nativeRoot, settingsPage, listPage;
        private Canvas canvas;
        private Window background;
        private Button tab, bodyName, frameName, cameraName, power;
        private readonly Button[] rows=new Button[VisibleRows];
        private readonly Button[] branches=new Button[VisibleRows];
        private readonly UnityEngine.UI.Image[] selectedMarks=new UnityEngine.UI.Image[VisibleRows];
        private Button up, back, durationLabel;
        private Label dynamics;
        private SFS.UI.ToggleButton stockToggle,dynamicToggle;
        private SFS.UI.ButtonPC localKey;
        private bool? canUseLocal;
        private Label forecastLabel, statusLabel, systemTitle;
        private RectTransform scrollRail,scrollThumb,sliderTrack;
        private UnityEngine.UI.Slider slider;
        private float nativeRetry, syncAt;
        private bool lastVisible, lastChoosing, lastEditing;
        private int lastFirst;
        private readonly Vector3[] corners=new Vector3[4];

        private static RectTransform Group(string name,Transform parent,float w,float h)
        {
            var node=new GameObject(name,typeof(RectTransform));
            var rect=(RectTransform)node.transform;
            rect.SetParent(parent,false);
            rect.sizeDelta=new Vector2(w,h);
            rect.anchoredPosition=Vector2.zero;
            return rect;
        }

        private static void Place(SFS.UI.ModGUI.GUIElement element,int x,int y,int w,int h)=>
            Place(element.rectTransform,x,y,w,h);

        private static void Place(RectTransform rect,int x,int y,int w,int h)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);
            rect.pivot=new Vector2(0.5f,0.5f);
            rect.sizeDelta=new Vector2(w,h);
            rect.anchoredPosition=new Vector2(x+w*0.5f,-y-h*0.5f);
        }

        private static void TextStyle(TextMeshProUGUI tmp,int size,int min,TextAlignmentOptions align)
        {
            if (tmp==null) return;
            tmp.richText=false;
            tmp.fontStyle=FontStyles.Normal;
            tmp.textWrappingMode=TextWrappingModes.NoWrap;
            tmp.alignment=align;
            tmp.fontSizeMin=min;
            tmp.fontSizeMax=size;
            tmp.fontSize=size;
            tmp.enableAutoSizing=true;
            tmp.raycastTarget=false;
            tmp.overflowMode=TextOverflowModes.Ellipsis;
        }

        private Button Key(Transform parent,int x,int y,int width,int height,string label,Action action,
            int size=32,Symbol icon=Symbol.None,bool trailing=false)
        {
            var b=Ui.CreateButton(parent,width,height,0,0,()=>{
                clicked=Time.frameCount;
                action();
                syncAt=nextRefresh=0;
            },T(label));
            Place(b,x,y,width,height);
            var pc=b.gameObject.GetComponent<SFS.UI.ButtonPC>();
            var tmp=b.gameObject.GetComponentInChildren<TextMeshProUGUI>(true);
            int pad=icon==Symbol.Open ? 64 : width<90 ? 3 : 12;
            int glyphSize=icon==Symbol.Open ? 42 : icon==Symbol.Next || icon==Symbol.Back ? 24 : 30;
            bool centered=label.Length==0 && icon!=Symbol.None && !trailing;
            if (tmp!=null)
            {
                var rect=tmp.rectTransform;
                rect.anchorMin=Vector2.zero;
                rect.anchorMax=Vector2.one;
                int reserve=icon==Symbol.None || centered || icon==Symbol.Open ? pad : glyphSize+22;
                rect.offsetMin=new Vector2(trailing ? pad : reserve,0);
                rect.offsetMax=new Vector2(-(trailing ? reserve : pad),0);
                tmp.margin=Vector4.zero;
                TextStyle(tmp,size,Math.Min(19,size),TextAlignmentOptions.Midline);
            }
            if (icon!=Symbol.None)
            {
                int left=centered ? (width-glyphSize)/2 : trailing ? width-14-glyphSize : 14;
                var glyph=Glyph(b.rectTransform,icon,left,(height-glyphSize)/2,glyphSize,Color.white);
                if (pc!=null && pc.ButtonOverIcon==null) pc.ButtonIcon=glyph;
            }
            return b;
        }

        private static Label Caption(Transform parent,int x,int y,int width,int height,string value,
            int size=30,bool bright=false,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            var label=Ui.CreateLabel(parent,width,height,0,0,T(value));
            Place(label,x,y,width,height);
            label.Color=bright ? Color.white : Muted;
            TextStyle(label.gameObject.GetComponent<TextMeshProUGUI>(),size,17,align);
            return label;
        }

        private static void Rule(Transform parent,int y)
        {
            var line=Group("Rule",parent,Width-40,2);
            Place(line,20,y,Width-40,2);
            var image=line.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color=new Color(0.85f,0.91f,1f,0.14f);
            image.raycastTarget=false;
        }

        private static void Inset(Transform parent,int y,int height)
        {
            Place(Ui.CreateBox(parent,Width-36,height,0,0,0.22f),18,y,Width-36,height);
        }

        private void Row(Transform page,int top,Symbol symbol,string name)
        {
            Glyph(page,symbol,22,top+10,32,Muted);
            Caption(page,66,top,268,52,name,30);
        }

        private void CreateTab()
        {
            tab=Key(nativeRoot,Width-TabWidth,0,TabWidth,TabHeight,"N-Body",()=>{
                if (!moved && Time.frameCount>dragEnded+1) OpenPanel();
            },42,Symbol.Open);
            var pc=tab.gameObject.GetComponent<SFS.UI.ButtonPC>();
            if (pc==null) return;
            // Tint the resting surface only. SFS still controls hover/press.
            pc.Color=new Color(0.88f,0.91f,0.97f,0.84f);
            foreach(var image in pc.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            {
                if (image==pc.ButtonBackOver || image==pc.ButtonIcon || image==pc.ButtonOverIcon ||
                    image.sprite==null) continue;
                var tint=image.color;
                tint.a=Math.Min(0.46f,tint.a);
                image.color=tint;
            }
            pc.SetSelected(false);
        }

        private void CreateNative()
        {
            nativeRoot=Group("SFSNBody.UI",null,Width,Height);
            Ui.AttachToCanvas(nativeRoot.gameObject,Ui.SceneToAttach.CurrentScene);
            canvas=nativeRoot.GetComponentInParent<Canvas>();
            if (canvas==null)
            {
                Ui.AttachToCanvas(nativeRoot.gameObject,Ui.SceneToAttach.BaseScene);
                canvas=nativeRoot.GetComponentInParent<Canvas>();
            }
            if (canvas==null) throw new InvalidOperationException("Canvas do SFS indisponível");
            if (!(nativeRoot.parent is RectTransform)) nativeRoot.SetParent(canvas.transform,false);
            nativeRoot.anchorMin=nativeRoot.anchorMax=nativeRoot.pivot=Vector2.one;
            CreateTab();
            // Use the game's window surface, blur, title strip and rounded
            // corners. One drag handler owns the open and collapsed positions.
            background=Ui.CreateWindow(nativeRoot,GetInstanceID(),Width,Height,0,0,false,false,1f,"N-Body");
            Place(background,0,0,Width,Height);
            var root=background.rectTransform;
            var title=root.Find("Title") as RectTransform;
            if (title!=null)
            {
                Place(title,20,0,Width-40,TitleHeight);
                TextStyle(title.GetComponent<TextMeshProUGUI>(),50,36,TextAlignmentOptions.Midline);
            }
            settingsPage=Group("Settings",root,Width,Height);
            listPage=Group("Bodies",root,Width,Height);
            CreateSettings(settingsPage);
            CreateBodyList(listPage);
            CreateTimeEditor(root);
            CreatePlanner(root);
            CreateBudgetEditor(root);
            lastFirst=-1;
            syncAt=0;
            Debug.Log("[SFSNBody] Interface nativa do SFS pronta.");
        }

        private SFS.UI.ToggleButton Switch(Transform parent,int x,int y,Func<bool> value,Action action)
        {
            var key=Ui.CreateToggle(parent,value,0,0,()=>{
                clicked=Time.frameCount;
                action();
                syncAt=nextRefresh=0;
            });
            Place(key.rectTransform,x,y,88,50);
            return key.gameObject.GetComponentInChildren<SFS.UI.ToggleButton>(true);
        }

        private void CreateSettings(RectTransform p)
        {
            localKey=Key(p,20,94,372,58,"Usar astro local",()=>{
                var ship=MapFrame.Ship;
                if (Flight.Active && ship!=null && ship.location!=null) MapFrame.Select(ship.location.planet.Value);
            },30,Symbol.Local).gameObject.GetComponent<SFS.UI.ButtonPC>();
            Key(p,404,94,376,58,"Orbit Maneuver",OpenPlanner,30,Symbol.Orbit);

            Rule(p,165);
            forecastLabel=Caption(p,22,173,756,34,"",28,true,TextAlignmentOptions.Midline);
            statusLabel=Caption(p,22,209,756,32,"",26,false,TextAlignmentOptions.Midline);
            statusLabel.Color=Readout;
            Rule(p,250);

            Caption(p,22,258,600,44,"Visão do mapa",34,true);
            Caption(p,640,258,134,44,"F6",24,false,TextAlignmentOptions.MidlineRight);
            Row(p,310,Symbol.Orbit,"Astro de referência");
            bodyName=Key(p,344,310,436,54,"Escolher astro",Choose,32,Symbol.Next,true);
            Row(p,374,Symbol.Frame,"Referencial");
            frameName=Key(p,344,374,436,54,"Inercial",()=>{ if (Flight.Active) MapFrame.Cycle(); });
            Row(p,438,Symbol.Camera,"Câmera");
            cameraName=Key(p,344,438,436,54,"Livre",()=>{
                if (Flight.Active) MapFrame.SwitchCamera();
            });

            Rule(p,506);
            Caption(p,22,514,756,44,"Previsão orbital",34,true);
            Glyph(p,Symbol.Clock,22,DurationY+11,32,Muted);
            Caption(p,66,DurationY,114,DurationH,"Duração",30);
            Key(p,188,DurationY,54,DurationH,"−",()=>Adjust(OrbitalMap.Length-1));
            var duration=Ui.CreateSlider(p,SliderWidth,(float)ForecastTime.Fraction(OrbitalMap.Length),
                (0f,1f),false,null,value=>"");
            Place(duration,SliderX,DurationY+2,SliderWidth,50);
            slider=duration.gameObject.GetComponent<UnityEngine.UI.Slider>();
            sliderTrack=slider.handleRect!=null ? slider.handleRect.parent as RectTransform : duration.rectTransform;
            // The empty unit label in the SFS prefab can reserve space to the
            // right of the actual track. Centre the visible track in its slot.
            if (sliderTrack!=null && sliderTrack!=duration.rectTransform && sliderTrack.rect.width>0)
            {
                var rect=duration.rectTransform;
                var middle=rect.InverseTransformPoint(sliderTrack.TransformPoint(sliderTrack.rect.center));
                float dx=Mathf.Clamp(rect.rect.center.x-middle.x,-SliderWidth/4f,SliderWidth/4f);
                rect.anchoredPosition+=new Vector2(dx,0);
            }
            foreach(var graphic in duration.gameObject.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                graphic.raycastTarget=false;
            Key(p,516,DurationY,54,DurationH,"+",()=>Adjust(OrbitalMap.Length+1));
            durationLabel=Key(p,580,DurationY,200,DurationH,"Auto",EditTime,28);
            Caption(p,32,636,540,52,"Fade gradual",30,true);
            Switch(p,672,636,()=>OrbitalMap.Fade,()=>OrbitalMap.Fade=!OrbitalMap.Fade);
            Caption(p,32,696,540,52,"Marcadores",30,true);
            Switch(p,672,696,()=>OrbitalMap.Labels,()=>OrbitalMap.Labels=!OrbitalMap.Labels);
            Caption(p,32,756,540,52,"Curva original",30,true);
            stockToggle=Switch(p,672,756,()=>OrbitalMap.Native,()=>OrbitalMap.Native=!OrbitalMap.Native);
            Caption(p,32,816,345,52,"Astros dinâmicos",30,true);
            dynamics=Caption(p,385,816,252,52,"",26,false,TextAlignmentOptions.MidlineRight);
            dynamicToggle=Switch(p,672,816,()=>Celestial.Enabled,Celestial.Toggle);
            Rule(p,888);
            Caption(p,22,909,186,64,NBodyMod.Version+"   /   F8",25);
            power=Key(p,218,909,338,64,"Desligar física",ToggleFlight,32,Symbol.Power);
            Key(p,568,909,212,64,"Fechar",()=>visible=false,34);
        }

        private void CreateBodyList(RectTransform p)
        {
            systemTitle=Caption(p,20,92,760,54,"Astro de referência",36,true,TextAlignmentOptions.Midline);
            Inset(p,154,726);
            for (int i=0;i<VisibleRows;i++)
            {
                int slot=i,y=BodyTop+i*BodyPitch;
                rows[i]=Key(p,34,y,682,BodyHeight,"",()=>{
                    if (moved || Time.frameCount<=dragEnded+1) return;
                    int index=firstBody+slot;
                    if (index<bodies.Count && bodies[index]!=null)
                    {
                        SelectBody(bodies[index]);
                    }
                },36);
                selectedMarks[i]=Glyph(rows[i].rectTransform,Symbol.Local,14,16,34,Readout);
                var tmp=rows[i].gameObject.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp!=null) tmp.margin=new Vector4(40,0,40,0);
                branches[i]=Key(p,634,y,82,BodyHeight,"",()=>{
                    int index=firstBody+slot;
                    if (!moved && Time.frameCount>dragEnded+1 && CanExpand(index)) Browse(bodies[index]);
                },32,Symbol.Next);
            }
            scrollRail=ScrollPart("Rail",6,new Color(0.58f,0.66f,0.76f,0.25f));
            scrollThumb=ScrollPart("Handle",14,new Color(0.75f,0.82f,0.90f,0.86f));
            up=Key(p,20,909,440,64,"Voltar",()=>Browse(systems.Parent),32,Symbol.Back);
            back=Key(p,472,909,308,64,"Voltar",()=>choosing=false,34);
        }

        private RectTransform ScrollPart(string name,int width,Color color)
        {
            var rect=Group(name,listPage,width,ScrollHeight);
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);
            rect.pivot=new Vector2(0.5f,1);
            rect.anchoredPosition=new Vector2(RailX,-BodyTop);
            var image=rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color=color;
            image.raycastTarget=false;
            return rect;
        }

        private static void Available(SFS.UI.ButtonPC button,bool active,ref bool? previous)
        {
            if (button==null || previous==active) return;
            button.SetEnabled(active);
            previous=active;
        }

        private static string Yes(bool value)=>T(value ? "Ligado" : "Desligado");

        private void SyncMenu()
        {
            tab.Active=!visible;
            background.Active=visible;
            settingsPage.gameObject.SetActive(!choosing && !editing && !planning);
            listPage.gameObject.SetActive(choosing);
            timePage.gameObject.SetActive(editing);
            budgetPage.gameObject.SetActive(planning && budgetEditing);
            routePage.gameObject.SetActive(planning && !budgetEditing && !choosing && !showPlan);
            solutionPage.gameObject.SetActive(planning && !budgetEditing && !choosing && showPlan);
            lastPlanning=planning;
            lastShowPlan=showPlan;
            lastVisible=visible;
            lastChoosing=choosing;
            lastEditing=editing;
            lastFirst=firstBody;
            if (!visible) { tab.Text=SmallTitle();return; }
            if (editing) { SyncTimeEditor(); return; }
            if (choosing)
            {
                systemTitle.Text=planning ? T(selectVisit<0 ? "Partida" : "Destinos")+"   /   "+Words.Name(systems.Center)
                    : T("Astro de referência")+"   /   "+Words.Name(systems.Center);
                up.Active=systems.Parent!=null;
                if (systems.Parent!=null) up.Text=Words.Name(systems.Parent);
                Place(back,up.Active ? 472 : 20,909,up.Active ? 308 : 760,64);
                scrollRail.gameObject.SetActive(MaxFirst>0);
                scrollThumb.gameObject.SetActive(MaxFirst>0);
                scrollThumb.sizeDelta=new Vector2(14,ThumbSize);
                scrollThumb.anchoredPosition=new Vector2(RailX,-BodyTop-(ScrollHeight-ThumbSize)*firstBody/Math.Max(1,MaxFirst));
                for(int i=0;i<VisibleRows;i++)
                {
                    int index=firstBody+i;
                    bool valid=index<bodies.Count && bodies[index]!=null;
                    rows[i].Active=valid;
                    bool expand=valid && CanExpand(index);
                    branches[i].Active=expand;
                    if (valid)
                    {
                        int edge=MaxFirst>0 ? 716 : 766;
                        int width=edge-34-(expand ? 94 : 0);
                        Place(rows[i],34,BodyTop+BodyPitch*i,width,BodyHeight);
                        Place(branches[i],edge-82,BodyTop+BodyPitch*i,82,BodyHeight);
                        selectedMarks[i].enabled=ReferenceEquals(bodies[index],PickedPlanet());
                        rows[i].Text=Words.Name(bodies[index]);
                    }
                }
                return;
            }
            if(planning && budgetEditing) { budgetValue.Text=InputCaption();return; }
            if(planning) { SyncPlanner();return; }
            Available(localKey,Flight.Active && MapFrame.Ship!=null,ref canUseLocal);
            var center=MapFrame.Anchor;
            bodyName.Text=center!=null ? Words.Name(center) : T("Escolher astro");
            frameName.Text=FrameTitle();
            cameraName.Text=T(MapFrame.Camera==Tracking.Ship ? "Seguir nave" : "Livre");
            if (gesture!=Gesture.Duration) slider.normalizedValue=(float)ForecastTime.Fraction(OrbitalMap.Length);
            durationLabel.Text=OrbitalMap.Horizon;
            stockToggle?.UpdateUI(false);
            dynamicToggle?.UpdateUI(false);
            dynamics.Text=Celestial.Faulted ? T("Desligado")+"  !" : !Celestial.Enabled ? "" :
                Celestial.RailsNames==null ? "Beta" : "SFS   "+Celestial.RailsNames;
            power.Text=T(Flight.Active ? "Desligar física" : "Ligar física");
            forecastLabel.Text=Flight.Active ? OrbitalMap.Details : T("Previsão desligada");
            statusLabel.Text=status??"";
        }

        private void PositionMenu()
        {
            var parent=(RectTransform)nativeRoot.parent;
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,Vector2.zero,camera,out var min)
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,
                    new Vector2(Screen.width,Screen.height),camera,out var max))
            {
                float units=(max.y-min.y)/Screen.height;
                float size=PanelScale(Screen.width,Screen.height)*units;
                if (size>0)
                {
                    float scale=size/units;
                    var targetScale=Vector3.one*size;
                    if (!nativeRoot.localScale.Equals(targetScale)) nativeRoot.localScale=targetScale;
                    float w=scale*(visible ? Width : TabWidth);
                    float h=scale*(visible ? Height : TabHeight);
                    var offset=PanelOffset(scale,w,h);
                    var targetPosition=max-parent.rect.max+new Vector2(-offset.x*units,-offset.y*units);
                    if (!nativeRoot.anchoredPosition.Equals(targetPosition)) nativeRoot.anchoredPosition=targetPosition;
                }
            }
            (visible?background.rectTransform:tab.rectTransform).GetWorldCorners(corners);
            Vector2 lo=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
            Vector2 hi=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
            hit=Rect.MinMaxRect(lo.x,Screen.height-hi.y,hi.x,Screen.height-lo.y);
            ReadPointer(camera);
        }

        private void LateUpdate()
        {
            if (!inWorld || WorldNotReady() || Time.unscaledTime<nativeRetry) return;
            try
            {
                if (nativeRoot==null) CreateNative();
                if (Time.unscaledTime>=syncAt || visible!=lastVisible || choosing!=lastChoosing || editing!=lastEditing ||
                    planning!=lastPlanning || showPlan!=lastShowPlan || firstBody!=lastFirst)
                {
                    SyncMenu();
                    syncAt=Time.unscaledTime+0.2f;
                }
                else RefreshMeterIfNeeded();
                PositionMenu();
            }
            catch(Exception error)
            {
                RemoveNative();
                nativeRetry=Time.unscaledTime+15;
                Flight.Report(error);
            }
        }

        private void RemoveNative()
        {
            if (nativeRoot!=null) Destroy(nativeRoot.gameObject);
            nativeRoot=null;
            ReleaseArt();
            localKey=null;
            canUseLocal=null;
            gesture=Gesture.None;
            moved=false;
            hit=default;
            capture=cameraCapture=false;
        }

        private void OnDestroy() { ResetPlanner(); RemoveNative(); }
    }
}
