using System;

namespace SFSNBody
{
    // Main-thread history of one world update. Positions and velocities are
    // sampled from the live integration, never reconstructed by rewinding it.
    internal sealed class WarpTrack
    {
        private struct Sample { internal Double2 R,V,A,J; }
        private Sample[] data=Array.Empty<Sample>();
        private int stride,intervals;
        private double start,end,h;
        private MutualSystem source;
        private Ephemeris target;
        private int[] indices;

        internal bool Covers(double from,double to)=>intervals>0 && from>=start && to<=end && to>from;
        internal void Clear()=>intervals=0;
        internal void Release()
        {
            Clear();
            source=null;
            target=null;
        }

        internal void Begin(MutualSystem system,double until,int count)
        {
            Clear();
            if (count<1 || count>8192 || until<=system.Time || (long)(count+1)*system.R.Length>500000) return;
            if (!ReferenceEquals(system,source)) { source=system; target=null; }
            stride=system.R.Length;
            intervals=count;
            start=system.Time;
            end=until;
            h=(end-start)/intervals;
            int needed=(count+1)*stride;
            if (data.Length<needed) data=new Sample[Math.Min(500000,Math.Max(needed+needed/4,256))];
            Record(0);
        }

        internal void Record(int slot,bool externalReady=false)
        {
            if (intervals==0) return;
            int offset=slot*stride;
            var bodies=source.Model.Bodies;
            for(int i=0;i<stride;i++)
                data[offset+i]=new Sample{R=source.R[i],V=source.V[i]};
            // Acceleration and its first derivative at each knot give a
            // seventh-degree Hermite interpolant even for the fast moons.
            for(int i=0;i<stride;i++)
            {
                ref var a=ref data[offset+i];
                double ax=a.A.x,ay=a.A.y,sx=a.J.x,sy=a.J.y,mu=bodies[i].Mu;
                for(int j=i+1;j<stride;j++)
                {
                    ref var b=ref data[offset+j];
                    double x=b.R.x-a.R.x,y=b.R.y-a.R.y,vx=b.V.x-a.V.x,vy=b.V.y-a.V.y;
                    double d2=x*x+y*y,w=1/(d2*Math.Sqrt(d2)),dot=3*(x*vx+y*vy)/d2;
                    double jx=vx-dot*x,jy=vy-dot*y,alpha=w*bodies[j].Mu,beta=w*mu;
                    ax+=alpha*x; ay+=alpha*y;
                    b.A.x-=beta*x; b.A.y-=beta*y;
                    sx+=alpha*jx; sy+=alpha*jy;
                    b.J.x-=beta*jx; b.J.y-=beta*jy;
                }
                a.A.x=ax; a.A.y=ay; a.J.x=sx; a.J.y=sy;
            }
            if (source.RailsCount>0)
            {
                var held=source.SampleRails(start+slot*h,externalReady);
                for(int i=0;i<stride;i++)
                    if (source.OnRails(i)) data[offset+i].A=held[i];
            }
        }

        private void Bind(Ephemeris model)
        {
            if (ReferenceEquals(model,target)) return;
            if (stride!=model.Bodies.Length) throw new InvalidOperationException("System changed");
            if (indices==null || indices.Length<stride) indices=new int[stride];
            if (ReferenceEquals(model,source.Model))
                for(int i=0;i<stride;i++) indices[i]=i;
            else
                for(int i=0;i<stride;i++) indices[i]=source.Index(model.Bodies[i].Name);
            target=model;
        }

        // Hermite basis for the derivatives (velocity, acceleration, jerk)
        // supplied at one end of the interval. Mirror at the other end.
        private static void Weights(double u,double h,out double v,out double a,out double j,
            out double dv,out double da,out double dj)
        {
            double z=1-u,k=z*z*z,f=k*z;
            v=h*f*u*(1+u*(4+10*u));
            a=h*h*f*u*u*(0.5+2*u);
            j=h*h*h*f*u*u*u/6;
            dv=k*(1+u*(3+u*(6-70*u)));
            da=h*k*u*(1+u*(3-14*u));
            dj=h*h*k*u*u*(3-7*u)/6;
        }

        internal void Read(Ephemeris model,double time,Double2[] r,Double2[] v,Double2[] acc)
        {
            if (intervals==0 || time<start-1e-6 || time>end+1e-6)
                throw new ArgumentOutOfRangeException(nameof(time));
            Bind(model);
            double t=Math.Max(0,Math.Min(intervals,(time-start)/h));
            int segment=Math.Min(intervals-1,(int)t);
            int offset=segment*stride;
            double u=t-segment,z=1-u;
            double b=u*u*u*u*(35-u*(84-u*(70-20*u)));
            double db=140*u*u*u*z*z*z/h;
            Weights(u,h,out double v0,out double a0,out double j0,out double dv0,out double da0,out double dj0);
            Weights(z,h,out double v1,out double a1,out double j1,out double dv1,out double da1,out double dj1);
            for(int i=0;i<stride;i++)
            {
                int k=offset+indices[i];
                ref var left=ref data[k];
                ref var right=ref data[k+stride];
                double x=right.R.x-left.R.x,y=right.R.y-left.R.y;
                r[i].x=left.R.x+(b*x+v0*left.V.x-v1*right.V.x+a0*left.A.x+a1*right.A.x+j0*left.J.x-j1*right.J.x);
                r[i].y=left.R.y+(b*y+v0*left.V.y-v1*right.V.y+a0*left.A.y+a1*right.A.y+j0*left.J.y-j1*right.J.y);
                if (v==null) continue;
                v[i].x=db*x+dv0*left.V.x+dv1*right.V.x+da0*left.A.x-da1*right.A.x+dj0*left.J.x+dj1*right.J.x;
                v[i].y=db*y+dv0*left.V.y+dv1*right.V.y+da0*left.A.y-da1*right.A.y+dj0*left.J.y+dj1*right.J.y;
            }
            int home=model.Home;
            if (source.RailsCount>0 && source.OnRails(indices[home]))
            {
                int k=offset+indices[home];
                acc[home]=data[k].A*(z*z*(1+2*u))+data[k+stride].A*(u*u*(1+2*z))
                    +(data[k].J*z-data[k+stride].J*u)*(h*u*z);
                return;
            }
            var sum=default(Double2);
            var origin=r[home];
            var bodies=model.Bodies;
            for(int i=0;i<stride;i++)
            {
                if (i==home) continue;
                double x=r[i].x-origin.x,y=r[i].y-origin.y;
                double d2=x*x+y*y,w=bodies[i].Mu/(d2*Math.Sqrt(d2));
                sum.x+=x*w; sum.y+=y*w;
            }
            acc[home]=sum;
        }
    }
}
