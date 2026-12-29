using System;
using UnityEngine;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        private enum Gesture { None, Drag, Scroll, Rail, Duration }
        private Gesture gesture;
        private Vector2 press, initialOffset, normalized;
        private bool placed,moved;
        private int dragEnded=-10, startFirst;
        private int MaxFirst=>Math.Max(0,bodies.Count-VisibleRows);
        private float ThumbSize=>Mathf.Clamp(ScrollHeight*VisibleRows/(float)Math.Max(1,bodies.Count),45,ScrollHeight);
        private float thumbGrab;

        internal static int ScrollIndex(double fraction,int last) =>
            (int)Math.Floor(Math.Max(0,Math.Min(1,fraction))*last+0.5);
        internal static int ClampFirst(int index,int total) =>
            Math.Max(0,Math.Min(index,Math.Max(0,total-VisibleRows)));
        internal static float ClampInset(float delta,float screen,float size) =>
            Math.Max(0,Math.Min(delta,Math.Max(0,screen-size)));

        // Clamp the expanded menu independently of the tab's stored position.
        internal static float ExpandedInset(float right,float screen,float tab,float panel) =>
            ClampInset(right+tab-panel,screen,panel);

        // Unity anchors the handle in its parent's local space. The prefab's
        // pivot/offset need not coincide with the visible centre of the oval.
        internal static float CenteredFraction(float mouse,float center,float current,float travel) =>
            Math.Max(0f,Math.Min(1f,current+(mouse-center)/travel));

        internal static float PanelScale(float width,float height)=>
            Math.Min(0.455f,Math.Min(height*0.84f/Height,width*0.9f/Width));

        internal static bool InDuration(float x,float y)=>
            y>=DurationY && y<DurationY+DurationH && x>=SliderX-3 && x<SliderX+SliderWidth+3;

        internal static bool InList(float y)=>y>=BodyTop && y<BodyTop+ScrollHeight;

        private Vector2 PanelOffset(float scale,float w,float h)
        {
            // Leave room for a full rightward expansion on first launch.
            float tabWidth=TabWidth*scale;
            float right=placed ? normalized.x*Screen.width : (Width+24)*scale-tabWidth;
            float top=placed ? normalized.y*Screen.height : Math.Max(48,112*scale);
            if (visible) right=ExpandedInset(right,Screen.width,tabWidth,w);
            return new Vector2(ClampInset(right,Screen.width,w),ClampInset(top,Screen.height,h));
        }

        private static string FrameTitle()
        {
            if (MapFrame.Mode==0)
                return Words.T(MapFrame.AvailablePair()==null ? "Sem par disponível" : "Inercial");
            return Words.T(MapFrame.Mode==1 ? "Par" : "Girante")+" · "+Words.Name(MapFrame.Pair);
        }

        private void Adjust(int seconds)
        {
            OrbitalMap.SetLength(seconds);
            syncAt=0;
        }

        private void ReadPointer(Camera cam)
        {
            Vector2 mouse=Input.mousePosition;
            var at=new Vector2(mouse.x,Screen.height-mouse.y);
            if (hit.height<=0 || hit.width<=0) return;
            float scale=hit.height/(visible ? Height : TabHeight);
            bool pressed=Input.GetMouseButtonDown(0);
            float tabWidth=TabWidth*scale;
            float x=(at.x-hit.x)/scale, y=(at.y-hit.y)/scale;
            bool inside=hit.Contains(at);
            if (inside && (pressed || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)))
                cameraCapture=true;
            if (cameraCapture && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
            {
                cameraCapture=false;
                clicked=Time.frameCount;
            }
            if (inside && visible && gesture==Gesture.None)
            {
                float wheel=Input.mouseScrollDelta.y;
                if (wheel!=0)
                {
                    int steps=Math.Sign(wheel)*Math.Max(1,Mathf.RoundToInt(Math.Abs(wheel)));
                    if (choosing) firstBody=ClampFirst(firstBody-steps,bodies.Count);
                    else if (planning) { if(!showPlan) ScrollVisits(-steps); }
                    else if (!editing && y>=DurationY && y<DurationY+DurationH) Adjust(OrbitalMap.Length+steps);
                }
            }
            if (pressed)
            {
                moved=false;
                gesture=Gesture.None;
                capture=inside;
                if (!inside) return;
                press=at;
                if (!visible || y<TitleHeight)
                {
                    gesture=Gesture.Drag;
                    initialOffset=new Vector2(Screen.width-hit.x-tabWidth,hit.y);
                }
                else if (choosing && InList(y))
                {
                    startFirst=firstBody;
                    gesture=MaxFirst>0 && x>=RailStart ? Gesture.Rail : Gesture.Scroll;
                    float edge=BodyTop+(ScrollHeight-ThumbSize)*firstBody/Math.Max(1,MaxFirst);
                    thumbGrab=y>=edge && y<=edge+ThumbSize ? y-edge : ThumbSize*0.5f;
                }
                else if (!planning && !choosing && !editing && InDuration(x,y))
                    gesture=Gesture.Duration;
            }
            if (gesture!=Gesture.None)
            {
                var delta=at-press;
                if (delta.sqrMagnitude>16) moved=true;
                if (gesture==Gesture.Drag && moved)
                {
                    normalized=new Vector2(ClampInset(initialOffset.x-delta.x,Screen.width,tabWidth)/Screen.width,
                        ClampInset(initialOffset.y+delta.y,Screen.height,hit.height)/Screen.height);
                    placed=true;
                }
                if (gesture==Gesture.Scroll && moved)
                    firstBody=ClampFirst(startFirst-Mathf.RoundToInt(delta.y/(scale*BodyPitch)),bodies.Count);
                if (gesture==Gesture.Rail && MaxFirst>0)
                    firstBody=ScrollIndex((y-BodyTop-thumbGrab)/(ScrollHeight-ThumbSize),MaxFirst);
                if (gesture==Gesture.Duration && planning) gesture=Gesture.None;
                if (gesture==Gesture.Duration)
                {
                    float value=(x-SliderX)/SliderWidth;
                    if (sliderTrack!=null && slider.handleRect!=null && sliderTrack.rect.width>0 &&
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(sliderTrack,mouse,cam,out var p))
                    {
                        var handle=slider.handleRect;
                        var center=sliderTrack.InverseTransformPoint(handle.TransformPoint(handle.rect.center));
                        float travel=sliderTrack.rect.width;
                        if (slider.direction==UnityEngine.UI.Slider.Direction.RightToLeft) travel=-travel;
                        value=CenteredFraction(p.x,center.x,slider.normalizedValue,travel);
                    }
                    int step=ForecastTime.FromFraction(value);
                    if (step!=OrbitalMap.Length) Adjust(step);
                    slider.normalizedValue=Mathf.Clamp01(value);
                    durationLabel.Text=OrbitalMap.Horizon;
                }
            }
            if (!Input.GetMouseButton(0))
            {
                if (gesture==Gesture.Duration) slider.normalizedValue=(float)ForecastTime.Fraction(OrbitalMap.Length);
                if (capture) clicked=Time.frameCount;
                if (moved) dragEnded=Time.frameCount;
                capture=moved=false;
                gesture=Gesture.None;
            }
        }
    }
}
