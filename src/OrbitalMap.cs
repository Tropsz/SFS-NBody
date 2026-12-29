using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SFS.World;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    internal static partial class OrbitalMap
    {
        private static readonly Color Purple = new Color(0.78f,0.38f,1f,1f);
        private static readonly Color Lilac = new Color(0.91f,0.77f,1f,1f);
        internal static int Length { get; private set; }
        private static string horizon;
        internal static string Horizon => Length==0 ? Words.T("Auto") : horizon;
        internal static bool Fade=true, Native, Labels=true;
        private const int Bands=16;
        // DrawLine copies into the native renderer immediately. Keep exact
        // sizes in a bounded cache instead of allocating new arrays every
        // time a point crosses a fade boundary during time warp.
        internal sealed class Piece
        {
            internal readonly Vector3[] Buffer;
            private long revision=-1;
            private int offset=-1;
            internal Piece(int count) { Buffer=new Vector3[count]; }
            internal void Sync(Vector3[] source,int begin,int first,long shape)
            {
                if (shape!=revision || begin!=offset)
                {
                    Array.Copy(source,begin,Buffer,0,Buffer.Length);
                    offset=begin;
                    revision=shape;
                }
                else if (begin==first) Buffer[0]=source[begin];
            }
        }
        private static readonly Dictionary<int,Piece> pieces=new Dictionary<int,Piece>();
        private static long shape;
        private static readonly Queue<int> sizes=new Queue<int>();
        private static int vertices;
        private static readonly List<GameObject> hidden = new List<GameObject>();
        private static Rocket pilot;
        private static Planet origin, reference;
        private static int focus=-1;
        private static Transform lastHolder;
        private static Ephemeris model;
        private static Planet local, numericalOrigin;
        private static CoastTimeline coast;
        private static int centerIndex,localIndex;
        private static Task<PlotPath> job;
        private static CancellationTokenSource pending;
        private static PlotPath plot;
        private static PlotPath.Storage sparePlot;
        private static float acceptedAt,blendSeconds;
        private static bool finalShape;
        private static int requestedLength, shownLength=-1;
        private static Prediction prediction;
        private static Vector3[] line;
        private static float nextJob, nextError;
        private static bool wasPowered,wasWarp,backfill;
        private static double lastSeen;
        private static float retryLong;
        private static Countdown countdown;

        // Match the display precision of Prediction.Span. Reformat at unit
        // changes and around rounding boundaries, including during warp.
        internal struct Countdown
        {
            private string label,text;
            private double lower,upper;
            internal string Caption(string name,double seconds,string separator=" +")
            {
                if (ReferenceEquals(label,name) && seconds>lower && seconds<upper) return text;
                double unit,min,max;
                if (seconds>=86400) { unit=864; min=86400; max=double.PositiveInfinity; }
                else if (seconds>=3600) { unit=36; min=3600; max=86400; }
                else if (seconds>=60) { unit=6; min=60; max=3600; }
                else { unit=1; min=0; max=60; }
                double center=Math.Floor(seconds/unit+0.5)*unit;
                lower=Math.Max(center-unit/2,min)+0.00001;
                upper=Math.Min(center+unit/2,max)-0.00001;
                if (seconds<=lower || seconds>=upper) upper=lower;
                label=name;
                return text=name+separator+Prediction.Span(seconds);
            }
        }
        internal static string Details = Words.T("Abra o mapa para prever");
        internal static void SetLength(int seconds)
        {
            seconds=ForecastTime.Clamp(seconds);
            if (seconds==Length) return;
            Length=seconds;
            horizon=ForecastTime.Format(seconds);
            // Leave the last accepted curve up while replacing a long job.
            CancelJob();
            nextJob=0;
        }

        private static void CancelJob()
        {
            if (pending!=null)
            {
                pending.Cancel();
                pending.Dispose();
                pending=null;
            }
            job=null;
        }

        internal static void ClearForecast()
        {
            CancelJob();
            renderedAnchor=null;
            shownLength=-1;
            prediction=null;
            plot=null;
            sparePlot=default;
            countdown=default;
            acceptedAt=0;
            line=null;
            pilot=null;
            origin=null;
            reference=null;
            focus=-1;
            model=null;
            local=null;
            numericalOrigin=null;
            coast=null;
            lastSeen=0;
            wasPowered=wasWarp=backfill=false;
            retryLong=0;
            nextJob=0;
            Details=Words.T("Abra o mapa para prever");
        }

        internal static void Reset()
        {
            ClearForecast();
            pieces.Clear();
            sizes.Clear();
            vertices=0;
            MapFrame.Reset();
            foreach (GameObject obj in hidden) if (obj!=null) obj.SetActive(true);
            hidden.Clear();
            lastHolder=null;
        }

        internal static void Controls()
        {
            MapFrame.Initialize();
            if (Input.GetKeyDown(KeyCode.F6)) MapFrame.Cycle();
            if (Input.GetKeyDown(KeyCode.F7) &&
                (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) Native=!Native;
        }

        private static void HideCircles(Dictionary<string,Planet> bodies)
        {
            // The atmosphere and the terrain are separate siblings of the SOI sprite.
            Transform key=null;
            foreach (var p in bodies.Values) { key=p.mapHolder; break; }
            if (key==null || ReferenceEquals(key,lastHolder)) return;
            bool complete=true;
            foreach (var p in bodies.Values)
            {
                if (p.mapHolder==null) { complete=false; continue; }
                Transform ring=p.mapHolder.Find("SOI");
                if (ring==null || !ring.gameObject.activeSelf) continue;
                hidden.Add(ring.gameObject);
                ring.gameObject.SetActive(false);
            }
            if (complete) lastHolder=key;
        }

        // Only suppress the pilot's conic once there is a numerical replacement.
        public static bool DrawStock(Trajectory __0)
        {
            if (!Flight.Active || Native || line==null || pilot==null) return true;
            try
            {
                if (PlayerController.main==null || !ReferenceEquals(PlayerController.main.player.Value,pilot)
                    || !ReferenceEquals(origin,MapFrame.Center)) return true;
                if (WorldTime.main.worldTime>=prediction.Start.Time+prediction.Duration) return true;
                return !ReferenceEquals(__0,pilot.physics.GetTrajectory());
            }
            catch { return true; }
        }

        private static void Accept(PlotPath path)
        {
            var result=path.Forecast;
            sparePlot=new PlotPath.Storage(plot);
            prediction=result;
            plot=path;
            if (result.Points.Count<2) { line=null; Details=Words.T("Sem arco acima da superfície"); return; }
            if (line==null || line.Length!=path.Positions.Length) line=new Vector3[path.Positions.Length];
            float clock=Time.unscaledTime;
            blendSeconds=Mathf.Clamp((clock-acceptedAt)*0.9f,0.035f,0.22f);
            acceptedAt=clock;
            finalShape=false;
            string view=result.Frame==1 ? Words.Name(reference) :
                result.Frame==2 ? Words.Name(origin)+" / "+Words.Name(reference)+" "+Words.T("Girante") : Words.Name(origin);
            Details=view+" • "+result.End+" +"+Prediction.Span(result.Duration);
            if (requestedLength>0 && result.Duration+0.5<requestedLength)
                Details+=" / "+Prediction.Span(requestedLength);
            if (result.Partial) Details+=" …";
        }

        // Quick first paint and short updates during burns. A single
        // background worker extends the last visible path during coasting.
        private static void UpdateForecast(State now,MutualSystem live,bool powered,bool warp,float clock)
        {
            double tick=warp ? 0 : Math.Min(0.25,Time.fixedDeltaTime*1.5);
            if (powered!=wasPowered)
            {
                CancelJob();
                nextJob=retryLong=0;
                backfill=true;
                wasPowered=powered;
            }
            // A change of clock speed alone is not a maneuver.
            if (warp!=wasWarp) { wasWarp=warp; nextJob=0; }
            if (job!=null && job.IsCompleted)
            {
                var done=job;
                job=null;
                pending.Dispose();
                pending=null;
                try
                {
                    var result=done.GetAwaiter().GetResult();
                    var p=result.Forecast;
                    if (requestedLength==Length && p.CanDisplay(now,warp))
                    {
                        bool keep=KeepLongPath(prediction,p,now,tick,warp,powered,shownLength==Length);
                        if(keep) sparePlot=new PlotPath.Storage(result);
                        else Accept(result);
                        shownLength=requestedLength;
                        backfill=keep && p.Partial;
                        if (p.Partial && !powered) { nextJob=0;retryLong=0; }
                    }
                    else
                    {
                        backfill=true;
                        nextJob=0;
                        if (warp && !p.Partial) retryLong=clock+0.15f;
                    }
                }
                catch (OperationCanceledException) { nextJob=0; }
                catch (Exception ex)
                {
                    // A distant encounter must not erase a usable near arc.
                    if (clock>=nextError)
                    {
                        Debug.LogWarning("[SFSNBody] Previsão parcial. "+ex);
                        nextError=clock+10;
                    }
                    retryLong=clock+2;
                    nextJob=clock+0.15f;
                }
            }
            if (job!=null || clock<nextJob) return;
            bool fresh=prediction==null || shownLength!=Length;
            if (!fresh && !backfill && !prediction.Refresh(now,powered,warp,tick)) return;
            bool quick=powered || (!warp && fresh) || clock<retryLong;
            if (!quick && !warp && !backfill && !fresh && !prediction.Partial &&
                prediction.Expected(now.Time,out var r,out var v) &&
                ((now.V-v).sqrMagnitude>1 || (now.R-r).sqrMagnitude>1e6)) quick=true;
            QueueForecast(now,live,quick);
            nextJob=clock+(powered || warp ? 0.04f : 0.14f);
        }

        internal static bool KeepLongPath(Prediction current,Prediction incoming,State now,double tick,
            bool warp,bool powered,bool sameRequest)
        {
            if(!sameRequest || current==null || current.Partial || powered ||
                current.Frame!=incoming.Frame || current.Reference!=incoming.Reference ||
                current.Center!=incoming.Center || now.Time>=current.Start.Time+current.Duration)
                return false;
            // A job may finish a few physics ticks late. Keep a better,
            // still valid solution, but never starve a new or changed orbit.
            double lag=warp ? 0 : tick;
            bool shorter=incoming.Partial && current.Start.Time+current.Duration>incoming.Start.Time+incoming.Duration;
            return (shorter || !incoming.Matches(now,lag)) && current.Matches(now,lag);
        }

        // Keep the task closure outside the per-frame refresh check.
        private static void QueueForecast(State now,MutualSystem live,bool quick)
        {
            var copy=model;
            int mode=MapFrame.Mode, targetIndex=focus, viewIndex=centerIndex;
            requestedLength=Length;
            double duration=requestedLength;
            var previous=shownLength==Length ? prediction : null;
            var snapshot=live?.Fork(copy);
            // Value copy only. The worker never reads the live integrator.
            var seed=coast?.Seed;
            int primary=localIndex;
            var storage=sparePlot;
            sparePlot=default;
            pending=new CancellationTokenSource();
            var token=pending.Token;
            job=Task.Run(()=>new PlotPath(new Prediction(copy,now,mode,targetIndex,snapshot,viewIndex,seed,primary)
                .Calculate(6,duration,token,quick),previous,storage),token);
        }

        private static int IndexOf(Planet body)
        {
            for (int i=0;i<model.Bodies.Length;i++)
                if (model.Bodies[i].Name==body.codeName) return i;
            return -1;
        }

        public static void Draw()
        {
            if (!Flight.Active) return;
            try
            {
                if (Map.manager==null || !Map.manager.mapMode.Value || Map.solidLine==null ||
                    WorldTime.main==null || SFS.Base.planetLoader==null) return;
                var planets=SFS.Base.planetLoader.planets;
                if (planets==null || planets.Count==0) return;
                HideCircles(planets);
                var rocket=PlayerController.main==null ? null : PlayerController.main.player.Value as Rocket;
                if (rocket==null || rocket.location==null) { ManeuverGuide.HideBands(); ClearForecast(); return; }
                var home=rocket.location.planet.Value;
                if (!PhysicalBodies.Includes(home) || home.mapHolder==null) { ManeuverGuide.HideBands(); return; }
                MapFrame.Initialize();
                var center=MapFrame.Center;
                if (center==null) { ManeuverGuide.HideBands(); return; }
                double time=WorldTime.main.worldTime;
                ManeuverGuide.Draw(time);
                if (!ReferenceEquals(pilot,rocket) || !ReferenceEquals(origin,center) ||
                    time<lastSeen)
                {
                    ClearForecast();
                    pilot=rocket;
                    origin=center;
                }
                lastSeen=time;
                var observed=new State(time,rocket.location.position.Value,rocket.location.velocity.Value);
                var live=Celestial.Current();
                bool warp=!WorldTime.main.realtimePhysics.Value;
                Planet frame=home;
                var current=warp && live==null ? OrbitalFlight.ReadCoast(rocket.physics,home,observed,out frame) : null;
                var now=current?.Current ?? observed;
                var target=MapFrame.Mode==0 ? MapFrame.Target : MapFrame.Pair;
                if (target==center) target=null;
                if (!ReferenceEquals(local,home) || !ReferenceEquals(reference,target) ||
                    !ReferenceEquals(numericalOrigin,frame) || !ReferenceEquals(coast,current))
                {
                    CancelJob();
                    backfill=true;
                    if (!ReferenceEquals(numericalOrigin,frame))
                    {
                        model=new Ephemeris(planets,frame);
                        centerIndex=IndexOf(center);
                        if (centerIndex<0) { ClearForecast(); return; }
                        numericalOrigin=frame;
                    }
                    coast=current;
                    local=home;
                    localIndex=IndexOf(home);
                    if (localIndex<0) { ClearForecast(); return; }
                    reference=target;
                    focus=target==null ? -1 : IndexOf(target);
                    nextJob=0;
                }
                if (model==null) return;
                bool powered=!warp && BurnMeter.Powered(rocket,Time.unscaledTime);
                float clock=Time.unscaledTime;
                UpdateForecast(now,live,powered,warp,clock);
                if (line==null) return;
                Planet anchor=prediction.Frame==1 ? reference : origin;
                if (anchor==null || anchor.mapHolder==null) return;
                // Keep the head on the rocket between completed forecasts.
                Double2 head=observed.R;
                if (home!=anchor)
                    head+=home.GetSolarSystemPosition(now.Time)-anchor.GetSolarSystemPosition(now.Time);
                int first=Array.BinarySearch(plot.Times,now.Time);
                first=first<0 ? ~first : first+1;
                if (first>=line.Length) { line=null; nextJob=0; return; }
                double c=1,s=0;
                if (prediction.Frame==2)
                {
                    var n=(reference.GetSolarSystemPosition(now.Time)-origin.GetSolarSystemPosition(now.Time)).normalized;
                    var axis=prediction.Axis;
                    c=axis.x*n.x+axis.y*n.y;
                    s=axis.x*n.y-axis.y*n.x;
                }
                if (!finalShape || prediction.Frame==2)
                {
                    shape++;
                    double amount=plot.Differences==null ? 0 : PlotPath.OldWeight(clock-acceptedAt,blendSeconds);
                    for (int i=first;i<line.Length;i++)
                    {
                        var p=plot.Positions[i];
                        if (amount>0 && i<plot.Differences.Length) p+=plot.Differences[i]*amount;
                        line[i]=new Vector3((float)((c*p.x-s*p.y)/1000),(float)((s*p.x+c*p.y)/1000),0);
                    }
                    finalShape=amount==0;
                }
                if (Labels) foreach (var m in prediction.Marks)
                {
                    if (m.Time<=now.Time) continue;
                    var caption=m.Countdown ? countdown.Caption(m.Label,m.Time-now.Time) : m.Label;
                    Label(anchor,new Double2(c*m.Point.x-s*m.Point.y,s*m.Point.x+c*m.Point.y),caption);
                }
                var start=new Vector3((float)(head.x/1000),(float)(head.y/1000),0);
                if (Fade) line[Math.Max(0,first-1)]=start;
                else for(int i=0;i<Math.Max(1,first);i++) line[i]=start;
                RenderLine(anchor,Math.Max(0,first-1),now.Time);
            }
            catch (Exception ex)
            {
                ClearForecast();
                if (Time.unscaledTime>=nextError)
                {
                    Debug.LogWarning("[SFSNBody] Previsão indisponível. "+ex);
                    nextError=Time.unscaledTime+10;
                }
            }
        }

        // A single Unity gradient would fade by arc length. Partition using
        // timestamps instead, so minutes spent near apoapsis count equally.
        private static void RenderLine(Planet anchor,int first,double now)
        {
            renderedAnchor=anchor;
            renderedFirst=first;
            renderedTime=now;
            if (!Fade) { Map.solidLine.DrawLine(line,anchor,Purple,Purple); return; }
            var times=plot.Times;
            int last=line.Length-1;
            double end=times[last];
            Color from=Purple;
            int begin=first;
            for (int b=0;b<Bands && begin<last;b++)
            {
                double until=now+(end-now)*(b+1)/Bands;
                if(prediction.Impact && b>=Bands-4)
                    until=end-Math.Min(600,(end-now)*0.02)*(Bands-1-b)/3;
                int finish=b==Bands-1 ? last : Array.BinarySearch(times,until);
                if (finish<0) finish=~finish-1;
                if (finish==begin) continue;
                int count=finish-begin+1;
                if (!pieces.TryGetValue(count,out var piece))
                {
                    while (vertices+count>65536 && sizes.Count>0)
                    {
                        int old=sizes.Dequeue();
                        pieces.Remove(old);
                        vertices-=old;
                    }
                    pieces[count]=piece=new Piece(count);
                    sizes.Enqueue(count);
                    vertices+=count;
                }
                // The pool still receives every band on every frame. Only
                // recopy changed offsets, blends, rotations or a new curve.
                piece.Sync(line,begin,first,shape);
                float alpha=(float)Prediction.Opacity(times[finish],now,end,prediction.Impact);
                Color to=new Color(0.45f+0.33f*alpha,0.12f+0.26f*alpha,0.90f+0.10f*alpha,alpha);
                Map.solidLine.DrawLine(piece.Buffer,anchor,from,to);
                from=to;
                begin=finish;
            }
        }

        private static void Label(Planet anchor,Double2 p,string label)
        {
            if (!Labels) return;
            var point=MapDrawer.GetPosition(anchor,p);
            MapDrawer.DrawPointWithText(13,Purple,label,34,Lilac,point,p.normalized,3,3);
        }
    }
}
