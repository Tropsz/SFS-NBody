using System;
using System.Threading;
using System.Threading.Tasks;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    // One open ribbon per displayed guide. Never connect different reference
    // bodies, the last sample to the first, or the inbound and outbound arms.
    internal sealed class LaunchCorridor : IDisposable
    {
        private readonly State[] path;
        private readonly double mu,clearance;
        private readonly Vector3[] tick=new Vector3[2];
        private CancellationTokenSource pending;
        private Task<CorridorProfile> job;
        private CorridorProfile shape;
        private double requested=double.NaN;
        private Mesh mesh;
        private Material paint;
        private GameObject holder;
        private Vector3[] inner,outer;
        private Color fallbackColor;
        private bool fallback;
        private bool failed;

        internal LaunchCorridor(State[] samples,double gm,double floor)
        {
            path=samples;
            mu=gm;
            clearance=floor;
        }

        // On a black map the reference stays black through 60% of each
        // half-width, then ramps to RGB(20,20,20). Blend white at low
        // opacity so terrain and labels remain visible under the gradient.
        internal static Color Shade(float edge,bool linear=false)
        {
            float intensity=Math.Max(0f,Math.Min(1f,Math.Abs(edge))-0.6f)*(50f/255f);
            if(linear)
                intensity=intensity<=0.04045f ? intensity/12.92f :
                    (float)Math.Pow((intensity+0.055)/1.055,2.4);
            return new Color(1f,1f,1f,intensity);
        }

        internal static Vector3 Vertex(CorridorSection slice,float offset)
        {
            double distance=offset*(offset<0 ? slice.Left : slice.Right);
            return (slice.Center.R+slice.Normal*distance)/1000;
        }

        // Place vertices at the start of each fade so interpolation cannot
        // brighten the middle. Keep the original nine rows per section.
        private static readonly float[] offsets={-1f,-0.875f,-0.75f,-0.6f,0f,0.6f,0.75f,0.875f,1f};
        private static int Rows=>offsets.Length;
        private static readonly int[] indices=Triangles();
        private static int[] Triangles()
        {
            var result=new int[BurnOrbit.Segments*(Rows-1)*6];
            int k=0;
            for(int i=1;i<=BurnOrbit.Segments;i++)
            for(int j=1;j<Rows;j++)
            {
                int p=i*Rows+j;
                result[k++]=p-Rows-1; result[k++]=p-Rows; result[k++]=p;
                result[k++]=p-Rows-1; result[k++]=p; result[k++]=p-1;
            }
            return result;
        }

        private void Rebuild(Planet body)
        {
            if(holder==null && !fallback)
            {
                var shader=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if(shader==null) fallback=true;
                else
                {
                    paint=new Material(shader);
                    mesh=new Mesh { name="N-Body transfer corridor" };
                    holder=new GameObject("N-Body transfer corridor",typeof(MeshFilter),typeof(MeshRenderer));
                    holder.transform.SetParent(body.mapHolder,false);
                    holder.layer=Map.solidLine.linePrefab.gameObject.layer;
                    holder.GetComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=holder.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial=paint;
                    renderer.sortingLayerName="Map";
                    renderer.sortingOrder=-1;
                }
            }
            bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
            if(fallback)
            {
                fallbackColor=Shade(1f,linear);
                if(inner==null)
                {
                    inner=new Vector3[path.Length];
                    outer=new Vector3[path.Length];
                }
                for(int i=0;i<path.Length;i++)
                {
                    inner[i]=Vertex(shape.Sections[i],-1);
                    outer[i]=Vertex(shape.Sections[i],1);
                }
                return;
            }
            var points=new Vector3[path.Length*Rows];
            var colors=new Color[points.Length];
            for(int j=0;j<Rows;j++)
            {
                float s=offsets[j];
                var color=Shade(s,linear);
                for(int i=0;i<path.Length;i++)
                {
                    points[Rows*i+j]=Vertex(shape.Sections[i],s);
                    colors[Rows*i+j]=color;
                }
            }
            mesh.Clear();
            mesh.vertices=points;
            mesh.colors=colors;
            mesh.triangles=indices;
            mesh.RecalculateBounds();
        }

        private void Request(double budget)
        {
            requested=budget;
            pending=new CancellationTokenSource();
            var token=pending.Token;
            var samples=path;
            double gm=mu,floor=clearance;
            job=Task.Run(()=>new CorridorProfile(samples,gm,floor,budget,token),token);
        }

        internal void Hide()
        {
            if(holder!=null && holder.activeSelf) holder.SetActive(false);
        }

        internal void Draw(Planet body,double now,double reserve)
        {
            if(failed || !(reserve>0) || body==null || body.mapHolder==null || Map.solidLine==null)
            { Hide(); return; }
            try { Render(body,now,reserve); }
            catch(Exception e)
            {
                // The existing arrow and dashed route remain usable if this
                // optional overlay encounters an unsupported map renderer.
                failed=true;
                Hide();
                Flight.Report(e);
            }
        }

        private void Render(Planet body,double now,double reserve)
        {
            if(job!=null && job.IsCompleted)
            {
                var done=job;
                job=null;
                pending.Dispose(); pending=null;
                shape=done.GetAwaiter().GetResult();
                if(shape.Widest>0) Rebuild(body);
            }
            // The budget only changes when actual spending exceeds reserved
            // costs. Round down during a burn to avoid a solve every frame.
            if(job==null && (double.IsNaN(requested) || reserve<requested || reserve>requested*1.025))
            {
                double budget=double.IsNaN(requested) || !GravityField.Finite(reserve) ? reserve : reserve*0.98;
                Request(budget);
            }
            if(shape==null || shape.Budget>reserve || !(shape.Widest>0)) { Hide(); return; }
            // Avoid a second layer of brightness along the mesh edges.
            if(fallback)
            {
                Map.solidLine.DrawLine(inner,body,fallbackColor,fallbackColor);
                Map.solidLine.DrawLine(outer,body,fallbackColor,fallbackColor);
            }
            if(holder!=null)
            {
                if(holder.transform.parent!=body.mapHolder) holder.transform.SetParent(body.mapHolder,false);
                if(!holder.activeSelf) holder.SetActive(true);
            }
            var ship=MapFrame.Ship;
            if(ship==null || ship.location==null || !ReferenceEquals(body,ship.location.planet.Value)) return;
            var state=new State(now,ship.location.position.Value,ship.location.velocity.Value);
            if(!shape.AtShip(state,reserve,out var a,out var b,out bool affordable)) return;
            // Extend the status tick past the ship icon, not the ribbon.
            var pad=(b-a).normalized*Map.view.ToConstantSize(0.015f);
            tick[0]=a/1000-pad;
            tick[1]=b/1000+pad;
            var cue=affordable ? new Color(0.27f,1f,0.5f,1) : new Color(1f,0.71f,0.2f,1);
            Map.solidLine.DrawLine(tick,body,cue,cue);
        }

        public void Dispose()
        {
            pending?.Cancel();
            pending?.Dispose();
            pending=null;
            job=null;
            if(holder!=null) { holder.SetActive(false); UnityEngine.Object.Destroy(holder); }
            if(mesh!=null) UnityEngine.Object.Destroy(mesh);
            if(paint!=null) UnityEngine.Object.Destroy(paint);
        }
    }
}
