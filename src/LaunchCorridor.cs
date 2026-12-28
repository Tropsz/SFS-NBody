using System;
using System.Collections.Generic;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    // Union of the parking-orbit positions for feasible burns still in the
    // launch window. The moving tick is the solution for this instant.
    internal sealed class LaunchCorridor : IDisposable
    {
        internal readonly struct Arc
        {
            internal readonly double Start,End;
            internal Arc(double start,double end) { Start=start; End=end; }
        }

        private readonly struct Sample
        {
            internal readonly double Time,Angle;
            internal Sample(double time,double angle) { Time=time; Angle=angle; }
        }

        private readonly MissionPlanner planner;
        private readonly double open,close,reference,altitude;
        private readonly List<Sample> samples=new List<Sample>(128);
        internal readonly List<Arc> Arcs=new List<Arc>(8);
        private const double Tol=MissionPlanner.PositionTolerance;
        private readonly List<Vector3> vertices=new List<Vector3>(512);
        private readonly List<Color> colors=new List<Color>(512);
        private readonly List<int> triangles=new List<int>(2048);
        private readonly Vector3[] tick=new Vector3[2];
        private Mesh mesh;
        private Material paint;
        private GameObject holder;
        private double previous=double.NaN;
        private float lastWidth;
        private bool geometryDirty=true;
        private Encounter? current;
        private double lastProbe=double.NegativeInfinity;
        private const double Rad=Math.PI/180;

        internal static double Offset(double angle,double center)=>
            Math.Atan2(Math.Sin(angle-center),Math.Cos(angle-center));

        internal LaunchCorridor(MissionPlanner solver,MissionPlan window,Encounter burn)
        {
            planner=solver;
            open=window.Open;
            close=window.Close;
            reference=burn.Angle*Rad;
            altitude=burn.Altitude;
            if(!(close>open)) return;
            // Include the selected time even for a very narrow launch window.
            Sample a=Probe(open);
            Add(a);
            for(int i=1;i<=64;i++)
            {
                Sample b=Probe(i==64 ? close : open+(close-open)*i/64);
                if(a.Time<burn.Time && burn.Time<b.Time)
                {
                    var picked=Probe(burn.Time);
                    Subdivide(a,picked,0);
                    a=picked;
                }
                Subdivide(a,b,0);
                a=b;
            }
            samples.Sort((x,y)=>x.Angle.CompareTo(y.Angle));
        }

        private Encounter? At(double time)
        {
            if(!(time>=open && time<=close)) return null;
            var flight=planner.AtLaunch(time);
            if(flight==null || !(flight.Committed()<=planner.Budget+1e-9)) return null;
            var burn=flight.Events[0];
            return burn.Kind==Maneuver.Departure && GravityField.Finite(burn.Angle) ? burn : (Encounter?)null;
        }

        private Sample Probe(double time)
        {
            var burn=At(time);
            return new Sample(time,burn.HasValue ? Offset(burn.Value.Angle*Rad,reference) : double.NaN);
        }

        private void Add(Sample point)
        {
            if(GravityField.Finite(point.Angle)) samples.Add(point);
        }

        // Never draw a chord across a gap between two unrelated solutions.
        // Subdivide coarse steps and merge only overlapping tolerance bands.
        private void Subdivide(Sample a,Sample b,int depth)
        {
            if(depth<6 && samples.Count<512 && b.Time-a.Time>0.01 &&
                (Math.Abs(b.Angle-a.Angle)>Tol || double.IsNaN(a.Angle)!=double.IsNaN(b.Angle)))
            {
                var mid=Probe((a.Time+b.Time)*0.5);
                Subdivide(a,mid,depth+1);
                Subdivide(mid,b,depth+1);
            }
            else Add(b);
        }

        internal bool Update(double now)
        {
            if(now>close || samples.Count==0) { Arcs.Clear(); current=null; return false; }
            if(now<open) current=null;
            // No repeated planner evaluations while previewing a future window.
            bool probe=now>=open && (now<lastProbe || now-lastProbe>=0.2 || previous<open ||
                now==close && lastProbe!=close);
            if(probe) { current=At(now); lastProbe=now; }
            double first=Math.Max(open,now);
            if(previous==first && !probe) return Arcs.Count>0;
            if(!probe && previous>=open && now>=previous && now-previous<0.2) return Arcs.Count>0;
            previous=first;
            Arcs.Clear();
            double moving=current.HasValue ? Offset(current.Value.Angle*Rad,reference) : double.PositiveInfinity;
            bool inserted=false;
            foreach(var s in samples)
            {
                if(s.Time<first) continue;
                if(!inserted && moving<=s.Angle) { Include(moving); inserted=true; }
                Include(s.Angle);
            }
            if(!inserted && GravityField.Finite(moving)) Include(moving);
            geometryDirty=true;
            return Arcs.Count>0;
        }

        private void Include(double angle)
        {
            double lo=reference+angle-Tol,hi=reference+angle+Tol;
            int i=Arcs.Count-1;
            if(i>=0 && lo<=Arcs[i].End) Arcs[i]=new Arc(Arcs[i].Start,hi);
            else Arcs.Add(new Arc(lo,hi));
        }

        internal static Color Shade(float edge)
        {
            float t=edge*edge;
            return new Color(0.08f+0.87f*t,0.12f+0.86f*t,0.18f+0.82f*t,0.23f+0.52f*t);
        }

        // Each strip is dark in the middle and feathers to a fine bright rim.
        // A screen-space minimum only improves readability, never targeting.
        private void Rebuild(float radius,float width)
        {
            vertices.Clear(); colors.Clear(); triangles.Clear();
            foreach(var arc in Arcs)
            {
                int steps=Math.Max(8,(int)Math.Ceiling((arc.End-arc.Start)/0.012));
                for(int j=0;j<=steps;j++)
                {
                    double angle=arc.Start+(arc.End-arc.Start)*j/steps;
                    var unit=new Vector3((float)Math.Cos(angle),(float)Math.Sin(angle),0);
                    float cap=Math.Max(0,1-Math.Min(j,steps-j)*0.5f);
                    for(int row=0;row<=8;row++)
                    {
                        float offset=(row-4)/4f;
                        int p=vertices.Count;
                        vertices.Add(unit*(radius+offset*width));
                        colors.Add(Shade(Math.Max(cap,Math.Abs(offset))));
                        if(j==0 || row==0) continue;
                        triangles.Add(p-10); triangles.Add(p-9); triangles.Add(p);
                        triangles.Add(p-10); triangles.Add(p); triangles.Add(p-1);
                    }
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles,0);
            geometryDirty=false;
            lastWidth=width;
        }

        internal void Draw(Planet body,double now,bool visible)
        {
            float radius=(float)((body.Radius+altitude)/1000);
            float scale=Map.view.ToConstantSize(1);
            if(!visible || !(scale>0 && radius>scale*0.024f) || !Update(now))
            {
                if(holder!=null && holder.activeSelf) holder.SetActive(false);
                return;
            }
            float width=Math.Min(radius*0.04f,Math.Max(radius*(float)Tol,scale*0.011f));
            if(holder==null)
            {
                var shader=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if(shader==null) return;
                paint=new Material(shader);
                mesh=new Mesh { name="N-Body launch corridor" };
                mesh.MarkDynamic();
                holder=new GameObject("N-Body launch corridor",typeof(MeshFilter),typeof(MeshRenderer));
                holder.transform.SetParent(body.mapHolder,false);
                holder.layer=Map.solidLine.linePrefab.gameObject.layer;
                holder.GetComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=holder.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=paint;
                renderer.sortingLayerName="Map";
                renderer.sortingOrder=-1;
                geometryDirty=true;
            }
            if(!holder.activeSelf) holder.SetActive(true);
            if(geometryDirty || Math.Abs(width-lastWidth)>width*0.015f) Rebuild(radius,width);
            if(!current.HasValue) return;
            var ship=MapFrame.Ship;
            bool aligned=ship!=null && ship.location!=null && ReferenceEquals(ship.location.planet.Value,body)
                && planner.Aligned(current.Value,ship.location.position.Value,ship.location.velocity.Value,out _);
            var radial=(Vector3)current.Value.Radial;
            tick[0]=radial*(radius-width*1.35f);
            tick[1]=radial*(radius+width*1.35f);
            Color cue=aligned ? new Color(0.27f,1f,0.5f,1) : new Color(0.56f,0.9f,1f,1);
            Map.solidLine.DrawLine(tick,body,cue,cue);
        }

        public void Dispose()
        {
            if(holder!=null) { holder.SetActive(false); UnityEngine.Object.Destroy(holder); }
            if(mesh!=null) UnityEngine.Object.Destroy(mesh);
            if(paint!=null) UnityEngine.Object.Destroy(paint);
        }
    }
}
