using System;
using SFS.World;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    internal static partial class OrbitalMap
    {
        private static Planet renderedAnchor;
        private static int renderedFirst;
        private static double renderedTime;
        // SFS's own automatic warp reads Warp_Point.endTime. The additional
        // fields identify our selection even after the plot has been refreshed.
        private sealed class ForecastPoint : TimewarpTo.Warp_Point
        {
            internal Rocket Ship;
            internal double SelectedAt;
        }

        // Test the same segments that were sent to the line renderer. A point
        // can occur on multiple revolutions. Prefer the earliest near-tie.
        internal static double PickTime(Vector3[] path,double[] times,int first,double headTime,
            double now,double x,double y,double radius,bool fade=false,bool impact=false)
        {
            double best=double.PositiveInfinity,chosen=double.NaN;
            double tie=radius*0.055;
            for(int i=first;i+1<path.Length;i++)
            {
                double end=times[i+1], start=i==first ? headTime : times[i];
                if (end<now+1 || end<=start) continue;
                double ax=path[i].x,ay=path[i].y;
                double dx=path[i+1].x-ax,dy=path[i+1].y-ay;
                double size=dx*dx+dy*dy;
                if (!(size>0)) continue;
                double u=Math.Max(0,Math.Min(1,((x-ax)*dx+(y-ay)*dy)/size));
                u=Math.Max(u,(now+1-start)/(end-start));
                double rx=x-ax-u*dx,ry=y-ay-u*dy;
                double d2=rx*rx+ry*ry;
                if (d2>radius*radius || d2>=best*best) continue;
                double time=start+(end-start)*u;
                // A nearly transparent later revolution must not capture
                // a click meant for a visible arc crossing the same pixel.
                if (fade && Prediction.Opacity(time,headTime,times[times.Length-1],impact)<1.0/255) continue;
                double d=Math.Sqrt(d2);
                if (d+tie>=best) continue;
                best=d;
                chosen=time;
            }
            return chosen;
        }

        internal static bool LocateTime(Vector3[] path,double[] times,int first,double headTime,
            double time,out Vector3 point)
        {
            point=default;
            if (time<headTime || time>times[times.Length-1] || first>=times.Length-1) return false;
            int end=Array.BinarySearch(times,time);
            if (end<0) end=~end;
            end=Math.Max(first+1,end);
            double start=end==first+1 ? headTime : times[end-1];
            if (times[end]<=start) return false;
            float u=(float)((time-start)/(times[end]-start));
            point=path[end-1]+(path[end]-path[end-1])*u;
            return true;
        }

        private static bool HasPath()=>Flight.Active && MapFrame.Open && line!=null && plot!=null &&
            renderedAnchor!=null && renderedAnchor.mapHolder!=null && pilot!=null && pilot==MapFrame.Ship &&
            ReferenceEquals(origin,MapFrame.Center) && prediction.Frame==MapFrame.Mode &&
            renderedFirst+1<line.Length && WorldTime.main!=null && WorldTime.main.worldTime>=renderedTime &&
            WorldTime.main.worldTime<plot.Times[line.Length-1];

        internal static double PickWorld(Vector3[] path,double[] times,int first,double headTime,
            double now,Vector3 anchor,Vector2 click,double radius,bool fade,bool impact=false)
            => PickTime(path,times,first,headTime,now,(double)click.x-anchor.x,
                (double)click.y-anchor.y,radius,fade,impact);

        internal static bool LocateWorld(Vector3[] path,double[] times,int first,double headTime,
            double now,Vector3 anchor,double time,out Vector3 point)
        {
            point=default;
            if (!(time>now) || !LocateTime(path,times,first,headTime,time,out var relative)) return false;
            point=anchor+relative;
            return true;
        }

        public static bool SelectForecast(Vector2 __0,ref TimewarpTo.Select_Point __result)
        {
            if (!HasPath())
            {
                // A view change can leave a frame with no finished line.
                // Don't latch onto a hidden conic while it is being replaced.
                if (!Flight.Active || Native || !MapFrame.Open || job==null) return true;
                __result=null;
                return false;
            }
            __result=null;
            double now=WorldTime.main.worldTime;
            double time=PickWorld(line,plot.Times,renderedFirst,renderedTime,now,
                renderedAnchor.mapHolder.position,__0,Map.view.ToConstantSize(0.03f),Fade,prediction.Impact);
            if (!GravityField.Finite(time)) return Native;
            __result=new ForecastPoint {target=pilot.mapPlayer,planet=renderedAnchor,Ship=pilot,
                SelectedAt=now,endTime=time};
            return false;
        }

        // The selection is an absolute simulation time on one ship. Draw it
        // on the line currently displayed, including its blend and rotation.
        private static bool PositionOf(ForecastPoint p,out Vector3 position)
        {
            position=default;
            if (!HasPath() || pilot!=p.Ship || WorldTime.main.worldTime<p.SelectedAt) return false;
            p.planet=renderedAnchor;
            return LocateWorld(line,plot.Times,renderedFirst,renderedTime,WorldTime.main.worldTime,
                renderedAnchor.mapHolder.position,p.endTime,out position);
        }

        public static bool ShowForecastPoint(TimewarpTo.Select_Point __0,ref Vector3 __1,ref bool __result)
        {
            if(__0 is WindowWarp) { __1=default; __result=false;return false; }
            if (__0 is ForecastPoint point) __result=PositionOf(point,out __1);
            else
            {
                if (__0==null || Native || !HasPath() || __0.target!=pilot.mapPlayer) return true;
                __1=default;
                __result=__0 is TimewarpTo.Warp_Point active &&
                    LocateWorld(line,plot.Times,renderedFirst,renderedTime,WorldTime.main.worldTime,
                        renderedAnchor.mapHolder.position,active.endTime,out __1);
            }
            return false;
        }

        public static bool StartForecastWarp(TimewarpTo __instance,TimewarpTo.Select ___selected)
        {
            if (!(___selected is ForecastPoint p))
            {
                if (!Native && ___selected is TimewarpTo.Select_Point old && HasPath() && old.target==pilot.mapPlayer)
                { __instance.Unselect(); return false; }
                return true;
            }
            if (!PositionOf(p,out _) || p.endTime-WorldTime.main.worldTime<1)
            { __instance.Unselect(); return false; }
            if (!WorldTime.CanTimewarp(true,false,out _)) return false;
            var clock=WorldTime.main;
            p.startTime=clock.worldTime;
            double dt=p.endTime-p.startTime;
            double speed=Math.Min(WorldTime.MaxTimewarpSpeed,Math.Max(2,dt/(2+Math.Log10(dt))));
            clock.SetState(speed,false,false);
            __instance.warp=p;
            __instance.Unselect();
            return false;
        }
    }
}
