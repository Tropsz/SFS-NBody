using System;
using System.Collections.Generic;

namespace SFSNBody
{
    internal sealed partial class MutualSystem
    {
        // Split the pair potential into disjoint sets. Every pair, including
        // moon-to-moon pairs across different planets, belongs to exactly one.
        private sealed class Family
        {
            internal int[] Members;
            internal double Step;
            internal bool Rails;
        }
        private struct LocalBody
        {
            internal double X,Y,Vx,Vy,Mu,Radius;
            internal int Index;
        }
        private Family[] groups;
        private int[] groupOf;
        private double[] masses,radii;
        private Double2[] shifted;
        private LocalBody[] local;
        private double outerStep,largestMu;

        private void BuildGroups()
        {
            var bodies=Model.Bodies;
            int n=bodies.Length;
            groupOf=new int[n];
            masses=new double[n];
            radii=new double[n];
            shifted=new Double2[n];
            local=new LocalBody[n];
            var sets=new List<List<int>> {new List<int>{0}};
            outerStep=1200;
            for(int i=0;i<n;i++)
            {
                var b=bodies[i];
                masses[i]=b.Mu;
                largestMu=Math.Max(largestMu,b.Mu);
                radii[i]=b.Radius;
                if (i==0) continue;
                if (b.Parent==0)
                {
                    groupOf[i]=sets.Count;
                    sets.Add(new List<int>());
                    outerStep=Math.Min(outerStep,0.008*InitialScale(i));
                }
                else groupOf[i]=groupOf[b.Parent];
                sets[groupOf[i]].Add(i);
            }
            groups=new Family[sets.Count];
            for(int j=0;j<groups.Length;j++)
            {
                var members=sets[j].ToArray();
                double step=3600;
                for(int k=1;k<members.Length;k++)
                    step=Math.Min(step,0.055*InitialScale(members[k]));
                groups[j]=new Family{Members=members,Step=step};
            }
        }

        private double InitialScale(int i)
        {
            var b=Model.Bodies[i];
            double q=b.Axis*(1-b.Ecc);
            return Math.Sqrt(q*q*q/((Model.Bodies[b.Parent].Mu+b.Mu)*(1+b.Ecc)));
        }

        // SFS seeds every child around a fixed primary. For a massive binary
        // this gives outer moons the wrong velocity relative to the pair.
        // Construct Jacobi velocities from the inside out at unchanged positions.
        private void SeedBinaries()
        {
            foreach(var family in groups)
            {
                if (family.Members.Length<3) continue;
                var ids=(int[])family.Members.Clone();
                int parent=ids[0];
                bool binary=false,flat=true;
                for(int i=1;i<ids.Length;i++)
                {
                    if (Model.Bodies[ids[i]].Parent!=parent) flat=false;
                    if (masses[ids[i]]>=0.05*masses[parent]) binary=true;
                }
                if (!flat || !binary || !(masses[parent]>0)) continue;
                Array.Sort(ids,1,ids.Length-1,Comparer<int>.Create((i,j)=>
                    Model.Bodies[i].Axis.CompareTo(Model.Bodies[j].Axis)));
                var initial=V[parent];
                var center=R[parent];
                var speed=initial;
                double mass=masses[parent];
                for(int k=1;k<ids.Length;k++)
                {
                    int i=ids[k];
                    var r0=R[i]-R[parent];
                    var r=R[i]-center;
                    var v=V[i]-initial;
                    double combined=mass+masses[i],d0=r0.magnitude,d=r.magnitude;
                    double scale=Math.Sqrt(combined*d0/(masses[parent]*d))/(d0*d);
                    double c=(r0.x*r.x+r0.y*r.y)*scale;
                    double s=(r0.x*r.y-r0.y*r.x)*scale;
                    V[i]=speed+new Double2(c*v.x-s*v.y,s*v.x+c*v.y);
                    double fraction=masses[i]/combined;
                    center+=r*fraction;
                    speed+=(V[i]-speed)*fraction;
                    mass=combined;
                }
                for(int k=0;k<ids.Length;k++) V[ids[k]]+=initial-speed;
            }
        }

        // A forward fourth-order force-gradient split. The middle force is
        // evaluated at displaced coordinates to include its gradient term.
        // The fast part propagates each planet and its satellites separately.
        private void AdvanceGroups(double delta,double time,WarpTrack track)
        {
            double limit=track==null ? outerStep : Math.Min(outerStep,MaxStep*16);
            int count=(int)Math.Ceiling(Math.Abs(delta)/limit);
            track?.Begin(this,time,count);
            if (track!=null && !track.Covers(Time,time))
                count=(int)Math.Ceiling(Math.Abs(delta)/outerStep);
            double h=delta/count;
            bool reuseForce=false;
            for(int k=0;k<count;k++)
            {
                Cancellation.ThrowIfCancellationRequested();
                double safe=reuseForce ? double.PositiveInfinity : External(R,true);
                reuseForce=false;
                if (Math.Abs(h)>safe)
                {
                    // A close encounter between separate systems invalidates
                    // the slow-force assumption. Resolve the full interaction.
                    Direct(h,Math.Min(MaxStep,safe));
                    if (RailsCount>0) ProjectFamilies(Time+(k+1)*h);
                    track?.Record(k+1);
                    continue;
                }
                ApplyExternal(h/6);
                Internal(h*0.5,Time+(k+0.5)*h);
                External(R,false);
                for(int i=0;i<R.Length;i++) shifted[i]=R[i]+A[i]*(h*h/24);
                External(shifted,false);
                ApplyExternal(h*(2.0/3));
                Internal(h*0.5,Time+(k+1)*h);
                double minD2=External(R,false,k+1<count);
                ApplyExternal(h/6);
                if (k+1<count) reuseForce=SafeToReuse(h,minD2);
                track?.Record(k+1,true);
            }
        }

        // The last kick changes velocities, never positions. The next
        // external force is identical. Bound its guard using the closest
        // pair, twice the largest mass and twice the fastest post-kick
        // speed. If inconclusive, do the full per-pair check as before.
        private bool SafeToReuse(double h,double minD2)
        {
            double speed2=0;
            for(int i=0;i<V.Length;i++)
                speed2=Math.Max(speed2,V[i].x*V[i].x+V[i].y*V[i].y);
            double rate2=Math.Max(4*speed2,2*largestMu/Math.Sqrt(minD2));
            return Math.Abs(h)*1.000001<0.035*Math.Sqrt(minD2/rate2);
        }

        private double External(Double2[] p,bool guard,bool bound=false)
        {
            Array.Clear(A,0,A.Length);
            double min2=double.PositiveInfinity;
            for(int i=0;i<p.Length;i++)
            {
                double x=p[i].x,y=p[i].y,mu=masses[i],ax=A[i].x,ay=A[i].y;
                int group=groupOf[i];
                for(int j=i+1;j<p.Length;j++)
                {
                    if (group==groupOf[j]) continue;
                    double dx=p[j].x-x,dy=p[j].y-y,d2=dx*dx+dy*dy;
                    double r=radii[i]+radii[j];
                    if (!(d2>r*r)) throw new ArithmeticException("Celestial contact");
                    double d=Math.Sqrt(d2),inv=1/(d2*d),a=inv*masses[j],b=inv*mu;
                    ax+=dx*a; ay+=dy*a;
                    A[j].x-=dx*b; A[j].y-=dy*b;
                    if (guard)
                    {
                        double vx=V[j].x-V[i].x,vy=V[j].y-V[i].y;
                        min2=Math.Min(min2,d2/Math.Max(vx*vx+vy*vy,(mu+masses[j])/d));
                    }
                    else if (bound && d2<min2) min2=d2;
                }
                A[i].x=ax; A[i].y=ay;
            }
            if (RailsCount>0) ShareExternalForce(false);
            return guard ? 0.035*Math.Sqrt(min2) : min2;
        }

        private void ApplyExternal(double h)
        {
            for(int i=0;i<V.Length;i++) V[i]+=A[i]*h;
        }

        private void Move(int i,Double2 displacement)
        {
            var change=displacement-error[i];
            var next=R[i]+change;
            error[i]=(next-R[i])-change;
            R[i]=next;
        }

        private void Internal(double duration,double end)
        {
            foreach(var family in groups)
            {
                var members=family.Members;
                int first=members[0],n=members.Length;
                if (n==1) { Move(first,V[first]*duration); continue; }
                if (family.Rails) { ProjectFamily(family,end,duration); continue; }
                // Translate into a freely drifting local frame. Keeping the
                // small lunar displacements local avoids solar-scale roundoff.
                var baseR=R[first];
                var baseV=V[first];
                for(int k=0;k<n;k++)
                {
                    int i=members[k];
                    var r=R[i]-baseR;
                    var v=V[i]-baseV;
                    local[k]=new LocalBody{X=r.x,Y=r.y,Vx=v.x,Vy=v.y,Mu=masses[i],Radius=radii[i],Index=i};
                }
                double step=family.Step;
                for(int i=0;i<n;i++)
                for(int j=i+1;j<n;j++)
                {
                    double x=local[j].X-local[i].X,y=local[j].Y-local[i].Y;
                    double vx=local[j].Vx-local[i].Vx,vy=local[j].Vy-local[i].Vy;
                    double d2=x*x+y*y;
                    double rate2=Math.Max(vx*vx+vy*vy,(local[i].Mu+local[j].Mu)/Math.Sqrt(d2));
                    step=Math.Min(step,0.075*Math.Sqrt(d2/rate2));
                }
                if (!(step>0) || Math.Abs(duration)>step*65536) throw new ArithmeticException("Unresolved close pass");
                int count=Math.Max(1,(int)Math.Ceiling(Math.Abs(duration)/step));
                double h=duration/count;
                for(int j=0;j<count;j++)
                {
                    LocalDrift(n,h*W3/2);
                    LocalKick(n,h*W3);
                    LocalDrift(n,h*(W3+W2)/2);
                    LocalKick(n,h*W2);
                    LocalDrift(n,h*(W2+W1)/2);
                    LocalKick(n,h*W1);
                    LocalDrift(n,h*(W1+W0)/2);
                    LocalKick(n,h*W0);
                    LocalDrift(n,h*(W0+W1)/2);
                    LocalKick(n,h*W1);
                    LocalDrift(n,h*(W1+W2)/2);
                    LocalKick(n,h*W2);
                    LocalDrift(n,h*(W2+W3)/2);
                    LocalKick(n,h*W3);
                    LocalDrift(n,h*W3/2);
                }
                for(int k=0;k<n;k++)
                {
                    int i=members[k];
                    var moved=new Double2(local[k].X,local[k].Y)-(R[i]-baseR);
                    Move(i,baseV*duration+moved);
                    V[i]=baseV+new Double2(local[k].Vx,local[k].Vy);
                }
            }
        }

        private void LocalDrift(int n,double h)
        {
            for(int i=0;i<n;i++)
            {
                local[i].X+=h*local[i].Vx;
                local[i].Y+=h*local[i].Vy;
            }
        }

        private void LocalKick(int n,double h)
        {
            for(int i=0;i<n;i++)
            {
                ref var a=ref local[i];
                double vx=a.Vx,vy=a.Vy;
                for(int j=i+1;j<n;j++)
                {
                    ref var b=ref local[j];
                    double dx=b.X-a.X,dy=b.Y-a.Y,d2=dx*dx+dy*dy;
                    double radius=a.Radius+b.Radius;
                    if (d2<=radius*radius) throw new FamilyContact(a.Index,b.Index);
                    if (!GravityField.Finite(d2)) throw new ArithmeticException("Invalid local orbit");
                    double impulse=h/(d2*Math.Sqrt(d2));
                    double x=dx*impulse,y=dy*impulse;
                    vx+=x*b.Mu; vy+=y*b.Mu;
                    b.Vx-=x*a.Mu; b.Vy-=y*a.Mu;
                }
                a.Vx=vx; a.Vy=vy;
            }
        }
    }
}
