using System;
using System.Collections.Generic;
using SFS.WorldBase;
using UnityEngine;
using Tracking = SFSNBody.MapFrame.Tracking;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        private static readonly Color BaseColor=new Color(0.075f,0.095f,0.125f,0.83f);
        private static readonly Color Accent=Color.white;
        private static readonly Color Quiet=new Color(0.67f,0.72f,0.82f);
        private static readonly Color Card=new Color(0.105f,0.13f,0.19f);
        private static readonly Color Selected=new Color(0.18f,0.24f,0.31f);
        private static Rect hit;
        private static bool capture;
        private static bool cameraCapture;
        private static int clicked=-10;
        private readonly BodyBrowser systems=new BodyBrowser();
        private List<Planet> bodies=>systems.Rows;
        private bool choosing;
        private int firstBody;
        private GUIStyle text;
        private const int VisibleRows=9;

        // SFS dispatches its own input even when IMGUI consumes a click.
        public static bool AllowMapInput()
        {
            var p=Input.mousePosition;
            bool inside=hit.Contains(new Vector2(p.x,Screen.height-p.y));
            if (inside && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)))
                cameraCapture=true;
            return CanPass(inside,capture || cameraCapture,clicked==Time.frameCount);
        }

        internal static bool CanPass(bool inside,bool held,bool released)=>!(inside || held || released);

        private void ForgetMenu()
        {
            ResetPlanner();
            RemoveNative();
            nativeRetry=0;
            systems.Clear();
            editing=choosing=false;
            hit=default;
            capture=cameraCapture=false;
        }

        private void ToggleFlight()
        {
            Flight.Active=!Flight.Active;
            Flight.Reset();
            editing=choosing=false;
            nextRefresh=0;
        }

        private static void Box(Rect rect,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        private void Text(Rect r,string value,Color color,int size=13,bool bold=false,bool center=false)
        {
            text.fontSize=size;
            text.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            text.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            text.normal.textColor=color;
            GUI.Label(r,Words.T(value)??"",text);
        }

        private bool Button(float x,float y,float width,float height,string label,bool selected=false)
        {
            var r=new Rect(x,y,width,height);
            Color bg=selected ? Selected : Card;
            if (!visible) bg.a=0.36f;
            if (r.Contains(Event.current.mousePosition) && GUI.enabled)
                bg=Color.Lerp(bg,Accent,0.24f);
            Box(r,bg);
            Text(r,label,GUI.enabled ? Color.white : Quiet,13,selected,true);
            bool press=GUI.Button(r,GUIContent.none,GUIStyle.none);
            if (press) clicked=Time.frameCount;
            return press;
        }

        private void Choose()
        {
            var loader=SFS.Base.planetLoader;
            if (loader==null || loader.planets==null) return;
            var ship=MapFrame.Ship;
            var local=ship!=null && ship.location!=null ? ship.location.planet.Value : MapFrame.Anchor;
            systems.Open(loader.planets.Values,local);
            firstBody=0;
            editing=false;
            choosing=bodies.Count>0;
        }

        private bool CanExpand(int index)=>!planning && index>0 && index<bodies.Count && systems.HasChildren(bodies[index]);

        private void Browse(Planet body)
        {
            if (body==null) return;
            var old=systems.Center;
            systems.Visit(body);
            int index=bodies.IndexOf(old);
            firstBody=index<VisibleRows ? 0 : ClampFirst(index-VisibleRows/2,bodies.Count);
            syncAt=0;
        }

        private void BodyList()
        {
            Text(new Rect(14,45,290,20),Words.Name(systems.Center),Accent,11,true);
            if (Event.current.type==EventType.ScrollWheel)
            {
                firstBody=ClampFirst(firstBody+Math.Sign(Event.current.delta.y),bodies.Count);
                Event.current.Use();
            }
            for (int row=0;row<VisibleRows;row++)
            {
                int i=firstBody+row;
                if (i>=bodies.Count) break;
                Planet p=bodies[i];
                bool expand=CanExpand(i);
                if (expand && Button(266,72+row*35,40,31,">")) { Browse(p); return; }
                if (p!=null && Button(14,72+row*35,expand ? 246 : 292,31,Words.Name(p),p==PickedPlanet()))
                {
                    SelectBody(p);
                    return;
                }
            }
            if (systems.Parent!=null && Button(14,396,156,28,"< "+Words.Name(systems.Parent))) Browse(systems.Parent);
            if (Button(systems.Parent==null ? 14 : 176,396,systems.Parent==null ? 292 : 130,28,"Voltar")) choosing=false;
        }

        private void Settings()
        {
            var center=MapFrame.Anchor;
            Text(new Rect(14,42,292,20),"Astro de referência",Accent,11,true);
            string name=center==null ? Words.T("Escolher astro") : Words.Name(center);
            if (Button(14,66,188,31,name+"   ▾",true)) Choose();
            var ship=MapFrame.Ship;
            if (Button(208,66,98,31,"Usar astro local") && ship!=null && ship.location!=null)
                MapFrame.Select(ship.location.planet.Value);
            if (Button(14,103,144,27,"Orbit Maneuver")) OpenPlanner();
            string mode=FrameTitle();
            if (Button(163,103,143,27,mode+"  ·  F6")) MapFrame.Cycle();
            Text(new Rect(14,140,292,20),"Câmera",Accent,11,true);
            if (Button(14,164,142,29,"Seguir nave",MapFrame.Camera==Tracking.Ship)) MapFrame.Camera=Tracking.Ship;
            if (Button(164,164,142,29,"Livre",MapFrame.Camera==Tracking.Free)) MapFrame.Camera=Tracking.Free;
            Text(new Rect(14,205,292,20),"Duração",Accent,11,true);
            if (Button(14,229,38,28,"−")) OrbitalMap.SetLength(OrbitalMap.Length-1);
            if (Button(55,229,210,28,OrbitalMap.Horizon)) EditTime();
            if (Button(268,229,38,28,"+")) OrbitalMap.SetLength(OrbitalMap.Length+1);
            float current=(float)ForecastTime.Fraction(OrbitalMap.Length);
            float desired=GUI.HorizontalSlider(new Rect(16,265,288,18),current,0,1);
            if (desired!=current) Adjust(ForecastTime.FromFraction(desired));
            Text(new Rect(14,280,292,21),OrbitalMap.Details,Quiet,12);
            if (Button(14,310,82,28,"Fade gradual",OrbitalMap.Fade)) OrbitalMap.Fade=!OrbitalMap.Fade;
            if (Button(101,310,100,28,"Marcadores",OrbitalMap.Labels)) OrbitalMap.Labels=!OrbitalMap.Labels;
            if (Button(206,310,100,28,"Curva original",OrbitalMap.Native)) OrbitalMap.Native=!OrbitalMap.Native;
            Box(new Rect(14,352,292,1),Card);
            if (Button(14,356,292,28,Words.T("Astros dinâmicos")+"   •   "+Yes(Celestial.Enabled),Celestial.Enabled))
                Celestial.Toggle();
        }

        private void OnGUI()
        {
            if (!inWorld || WorldNotReady()) return;
            bool overlay=Event.current.type==EventType.Repaint && BurnMeter.ActiveLocal && pending==null &&
                SFS.World.WorldTime.main!=null && BurnMeter.Active.Visible(SFS.World.WorldTime.main.worldTime) &&
                !(visible && planning && showPlan && !budgetEditing && !choosing &&
                  (viewPage==0 && BurnMeter.Current==BurnMeter.Active || viewPage==1 && RouteBurn));
            bool fallback=nativeRoot==null && nativeRetry>Time.unscaledTime;
            if(!overlay && !fallback) return;
            if (text==null) text=new GUIStyle(GUI.skin.label){ clipping=TextClipping.Clip, wordWrap=false,
                padding=new RectOffset(0,0,0,0),richText=false };
            var oldColor=GUI.color;
            if(overlay)
            {
                var meter=BurnMeter.Active;
                var tint=BurnColor(meter.Fraction);
                float width=Math.Min(Screen.width-8,meter.Guided || meter.WindowBurn ? 335 : 210);
                var rect=new Rect((Screen.width-width)/2,50,width,34);
                if(rect.Overlaps(hit)) rect.y=Math.Max(52,Screen.height-167);
                Box(rect,BaseColor);
                Text(rect,GuidanceText(meter),tint,16,true,true);
                Box(new Rect(rect.x,rect.yMax-2,(float)(width*meter.Fraction),2),tint);
                GUI.color=oldColor;
            }
            if(!fallback) return;
            var oldMatrix=GUI.matrix;
            int oldDepth=GUI.depth;
            bool oldEnabled=GUI.enabled;
            float scale=Mathf.Clamp(Mathf.Min((Screen.height-96)/438f,Screen.width/350f),0.48f,1.12f);
            float w=visible ? 320 : 244, h=visible ? 438 : 31;
            hit=new Rect(Screen.width-(w+12)*scale,Mathf.Min(76,Screen.height-h*scale-6),w*scale,h*scale);
            var evt=Event.current;
            if (evt.type==EventType.MouseDown && hit.Contains(evt.mousePosition)) capture=true;
            if (evt.rawType==EventType.MouseUp || !Input.GetMouseButton(0)) capture=false;
            GUI.depth=-200;
            GUI.matrix=Matrix4x4.TRS(new Vector3(hit.x,hit.y,0),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
                GUI.color=Color.white;
                if (!visible)
                {
                    if (Button(0,0,w,h,SmallTitle(),false)) OpenPanel();
                    Text(new Rect(6,0,22,h),">",Readout,16,true,true);
                    return;
                }
                Box(new Rect(0,0,w,h),BaseColor);
                Text(new Rect(0,5,320,30),"N-Body",Color.white,18,true,true);
                Text(new Rect(14,7,96,28),NBodyMod.Version+"   /   F8",Quiet,11);
                if (Button(268,7,38,26,"^")) { visible=editing=choosing=planning=budgetEditing=false; return; }
                Box(new Rect(14,38,292,1),new Color(0.85f,0.91f,1f,0.14f));
                if (choosing) BodyList();
                else if (editing) FallbackEditor();
                else if (planning && budgetEditing) FallbackBudget();
                else if (planning) FallbackPlanner();
                else
                {
                    GUI.enabled=Flight.Active;
                    Settings();
                    GUI.enabled=oldEnabled;
                    if (Button(14,391,292,32,Flight.Active ? "Desligar física" : "Ligar física",Flight.Active))
                        ToggleFlight();
                }
            }
            finally
            {
                GUI.matrix=oldMatrix;
                GUI.color=oldColor;
                GUI.enabled=oldEnabled;
                GUI.depth=oldDepth;
            }
        }

        private static bool WorldNotReady()=>SFS.World.WorldTime.main==null;
    }
}
