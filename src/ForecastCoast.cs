using System;

namespace SFSNBody
{
    internal sealed partial class MutualSystem
    {
        // Match the sampling cadence of the existing live integrator. Never
        // make a planet take a larger step to extend a spacecraft forecast.
        internal double ForecastInterval=>Math.Min(outerStep,MaxStep*16);
    }

    internal sealed partial class Propagator
    {
        // For a close encounter use the same sixth-order integrator on
        // the map and in warp. Gravity depends on position and time only.
        // Extrapolate symmetric velocity-Verlet increments for 1, 2 and 3
        // subdivisions, cancelling the h² and h⁴ error terms. Working on
        // increments avoids subtracting large solar coordinates.
        private bool EncounterStep(ref State s,double end,Double2 first)
        {
            if (Hit>=0) return false;
            double finish=Math.Min(end,s.Time+Limit*0.024);
            double h=finish-s.Time;
            if (!(h>0)) return false;
            var r=s.R;
            var v=s.V;
            var d1=(v+first*(h/2))*h;
            double half=h/2,third=h/3;
            var d2=(v+first*(half/2))*half;
            var d3=(v+first*(third/2))*third;
            At(s.Time+third,true);
            var a31=Force(r+d3,default,false);
            d3+=(v+(first*0.5+a31)*third)*third;
            At(s.Time+half,true);
            var a21=Force(r+d2,default,false);
            d2+=(v+(first*0.5+a21)*half)*half;
            At(s.Time+2*third,true);
            var a32=Force(r+d3,default,false);
            d3+=(v+(first*0.5+a31+a32)*third)*third;
            At(finish);
            var dv1=(first+Force(r+d1,default,false))*half;
            var dv2=((first+Force(r+d2,default,false))*0.5+a21)*half;
            var dv3=((first+Force(r+d3,default,false))*0.5+a31+a32)*third;
            r+=d3+(d3-d2)*(16.0/15)+(d1-d3)*(1.0/24);
            v+=dv3+(dv3-dv2)*(16.0/15)+(dv1-dv3)*(1.0/24);
            if (!GravityField.Valid(r) || !GravityField.Valid(v)) return false;
            s=new State(finish,r,v);
            return true;
        }

        // Resolve weakly perturbed ellipses with the existing Kepler split.
        // Retain small full-force steps for close passes, grazing or unbound arcs.
        internal bool ForecastStep(ref State s,double end,double fraction)
        {
            var home=Model.Bodies[Model.Home];
            if (WeakPerturbation(s,home.Mu,out _,out var initial))
            {
                double dt=Math.Min(end-s.Time,Limit*fraction);
                double finish=Math.Min(end,s.Time+dt);
                // A conservative altitude guard keeps all possible surface
                // intersections in the full-force event/refinement path.
                double distance=s.R.magnitude;
                double inward=Math.Max(0,-(s.R.x*s.V.x+s.R.y*s.V.y)/distance);
                if (finish>s.Time && distance-home.Radius>dt*inward+dt*dt*home.Mu/(distance*distance))
                {
                    if (!CoastStep(ref s,finish,home.Mu))
                    {
                        At(s.Time);
                        return EncounterStep(ref s,end,Force(s.R,s.V,true));
                    }
                    At(s.Time);
                    return true;
                }
            }
            return EncounterStep(ref s,end,initial);
        }
    }

    internal sealed partial class Prediction
    {
        internal bool Partial {get;private set;}
        private const int HeadSamples=384;
        private State RawSample(int i)=>raw==null ? new State(Times[i],Points[i],Tangents[i]) : raw[i];

        // The display can keep only one in four samples on a long arc.
        // Cubic position is then adequate on screen but its derivative
        // can look like a thrust impulse. Fit a correction to both adjacent
        // states. The factor [u(1-u)]² leaves both endpoints and speeds
        // unchanged. All polynomial arithmetic uses time relative to a.
        private static void Residual(State a,State b,State side,double dt,double x,
            out Double2 value,out Double2 slope)
        {
            double z=1-x,g=x*z;
            var delta=b.R-a.R;
            var offset=delta*(x*x*(3-2*x))+(a.V*z-b.V*x)*(dt*g);
            var derivative=delta*(6*g)+(a.V*(z*(1-3*x))+b.V*(x*(3*x-2)))*dt;
            value=((side.R-a.R)-offset)/(g*g);
            slope=(side.V*dt-derivative-value*(2*g*(1-2*x)))/(g*g);
        }

        private void RefineCoast(int lo,State a,State b,double dt,double u,ref Double2 r,ref Double2 v)
        {
            var left=RawSample(lo-1);
            var right=RawSample(lo+2);
            double x=(left.Time-a.Time)/dt,y=(right.Time-a.Time)/dt;
            // Avoid ill-conditioned extrapolation next to a clipped step.
            if (x> -0.125 || x< -4 || y<1.125 || y>5) return;
            Residual(a,b,left,dt,x,out var l,out var dl);
            Residual(a,b,right,dt,y,out var h,out var dh);
            double width=y-x,p=(u-x)/width,q=1-p;
            var correction=l+(h-l)*(p*p*(3-2*p))+(dl*q-dh*p)*(width*p*q);
            var slope=(h-l)*(6*p*q/width)+dl*(q*(1-3*p))+dh*(p*(3*p-2));
            double g=u*(1-u);
            r+=correction*(g*g);
            v+=(slope*(g*g)+correction*(2*g*(1-2*u)))/dt;
        }

        // Keep one bounded window of the dynamic system. Positions already
        // projected into the plot, including markers, do not need the tape.
        private static double FillWindow(MutualSystem future,WarpTrack tape,double end)
        {
            double from=future.Time;
            int count=Math.Max(1,Math.Min(512,60000/future.R.Length-2));
            double to=Math.Min(end,from+count*future.ForecastInterval);
            if (!(to>from)) throw new ArithmeticException("Empty ephemeris window");
            // A local fallback in 0.7.2 replays the whole advance using
            // stock satellite paths. Isolate that transition to one knot,
            // so a distant event cannot change days of earlier prediction.
            while (true)
            {
                future.Cancellation.ThrowIfCancellationRequested();
                if (!future.TryAdvance(to,tape,to-from<=future.ForecastInterval*1.001))
                {
                    to=from+(to-from)*0.5;
                    continue;
                }
                if (!tape.Covers(from,to)) throw new ArithmeticException("Ephemeris window overflow");
                return to;
            }
        }

        // Always compare like with like: raw spacecraft state against the
        // unprojected numerical solution at the same epoch. Drift along the
        // path in a different render tick is not an engine burn.
        internal bool Expected(double t,out Double2 r,out Double2 v)
        {
            r=v=default;
            if (Times.Count<2 || t<Times[0] || t>Times[Times.Count-1]) return false;
            int lo=0,hi=Times.Count-1;
            while(hi-lo>1)
            {
                int mid=(lo+hi)/2;
                if(Times[mid]<=t) lo=mid; else hi=mid;
            }
            var a=RawSample(lo);
            var b=RawSample(hi);
            double dt=b.Time-a.Time;
            if (!(dt>0)) return false;
            double u=(t-a.Time)/dt,z=1-u;
            var d=b.R-a.R;
            r=a.R+d*(u*u*(3-2*u))+(a.V*z-b.V*u)*(dt*u*z);
            v=d*(6*u*z/dt)+a.V*(z*(1-3*u))+b.V*(u*(3*u-2));
            if (stride>1 && lo>=HeadSamples && hi+1<Times.Count && u>0 && u<1)
                RefineCoast(lo,a,b,dt,u,ref r,ref v);
            return true;
        }

        internal bool Matches(State now,double tick)
        {
            if (!Expected(now.Time,out var r,out var v)) return false;
            var delta=now.R-r;
            if (tick>0 && v.sqrMagnitude>1)
            {
                double lag=(delta.x*v.x+delta.y*v.y)/v.sqrMagnitude;
                if (Math.Abs(lag)<=tick && Expected(Math.Max(Start.Time,now.Time+lag),out var corrected,out var speed))
                { r=corrected; v=speed; }
            }
            double posTolerance=0.5+Math.Min(8,r.magnitude*2e-7);
            double velTolerance=0.003+Math.Min(0.012,v.magnitude*2e-6);
            return (now.R-r).sqrMagnitude<=posTolerance*posTolerance &&
                (now.V-v).sqrMagnitude<=velTolerance*velTolerance;
        }

        // A background job may span several accelerated frames. Reject a
        // result from a different course, but allow normal interpolation
        // error. Refresh still uses the tighter flight tolerances below.
        internal bool CanDisplay(State now,bool warp)
        {
            if (now.Time<Start.Time || (Duration>0 && now.Time>=Start.Time+Duration)) return false;
            if (!warp || now.Time==Start.Time || Duration<=0) return true;
            if (!Expected(now.Time,out var r,out var v)) return false;
            double tolerance=Math.Max(25,Math.Min(1000,r.magnitude*0.00005));
            return (now.R-r).sqrMagnitude<=tolerance*tolerance && (now.V-v).sqrMagnitude<=1;
        }

        internal bool Refresh(State now,bool powered,bool warp,double tick)
        {
            double elapsed=now.Time-Start.Time;
            if (elapsed<0) return true;
            if (elapsed==0 && (now.V-Start.V).sqrMagnitude<1e-8 && (now.R-Start.R).sqrMagnitude<0.01)
                return Partial && !powered;
            if (powered || Partial) return true;
            if (elapsed>=Duration) return true;
            // A terminal path does not need extending. Its end date stays
            // fixed as long as the observed coast agrees with this solution.
            if (!Impact && elapsed>=Math.Max(0.05,Duration*(warp ? 0.08 : 0.02))) return true;
            return !Matches(now,warp ? 0 : tick);
        }
    }
}
