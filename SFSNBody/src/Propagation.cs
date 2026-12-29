using System;
using System.Collections.Generic;
using SFS.WorldBase;

namespace SFSNBody
{
    // Copy the game ephemerides on the main thread. Future positions never
    // touch Orbit.GetLocation: SFS stores its last evaluation inside the orbit.
    internal sealed class Ephemeris
    {
        internal struct Body
        {
            internal int Parent;
            internal string Name,Display;
            internal double Mu, Radius, Axis, Ecc, Rate, PhaseTime, Cos, Sin, Minor;
        }
        internal readonly Body[] Bodies;
        internal readonly int Home,LoadedCount;
        internal int Parent => Bodies[Home].Parent;
        internal Ephemeris(Dictionary<string,Planet> system, Planet origin)
        {
            LoadedCount=system.Count;
            if (!PhysicalBodies.Includes(origin))
                throw new InvalidOperationException("Invalid gravitational reference body");
            var ordered = new List<Body>(system.Count);
            var indices = new Dictionary<Planet,int>(new Identity());
            int Visit(Planet p)
            {
                if (indices.TryGetValue(p,out int found))
                {
                    if (found < 0) throw new InvalidOperationException("Ciclo orbital");
                    return found;
                }
                indices.Add(p,-1);
                Body b = new Body { Name=p.codeName, Display=Words.Name(p), Mu=p.mass, Radius=p.Radius, Parent=-1 };
                if (b.Mu < 0 || b.Radius < 0 || !GravityField.Finite(b.Mu+b.Radius))
                    throw new InvalidOperationException("Parâmetros inválidos: " + b.Name);
                if (!ReferenceEquals(p.parentBody,null))
                {
                    b.Parent = Visit(p.parentBody);
                    var o = p.orbit;
                    b.Axis = o.sma;
                    b.Ecc = o.ecc;
                    b.Rate = o.meanMotion*o.direction;
                    b.PhaseTime = o.periapsisPassageTime;
                    b.Cos = Math.Cos(o.arg);
                    b.Sin = Math.Sin(o.arg);
                    b.Minor = b.Axis*Math.Sqrt(1-b.Ecc*b.Ecc);
                    if (!(b.Axis>0 && b.Ecc>=0 && b.Ecc<1) ||
                        !GravityField.Finite(b.Axis+b.Rate+b.PhaseTime+b.Cos))
                        throw new InvalidOperationException("Órbita não elíptica: " + b.Name);
                }
                else if (ordered.Count != 0) throw new InvalidOperationException("Múltiplas raízes");
                indices[p] = ordered.Count;
                ordered.Add(b);
                return ordered.Count-1;
            }
            Home = Visit(origin);
            foreach (var p in system.Values)
                if (PhysicalBodies.Includes(p)) Visit(p);
            Bodies = ordered.ToArray();
        }
        private sealed class Identity : IEqualityComparer<Planet>
        {
            public bool Equals(Planet a, Planet b) => ReferenceEquals(a,b);
            public int GetHashCode(Planet p) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p);
        }
    }

    internal struct State
    {
        internal double Time;
        internal Double2 R,V;
        internal State(double t, Double2 r, Double2 v) { Time=t; R=r; V=v; }
    }

    internal sealed partial class Propagator
    {
        private const double Tau = Math.PI*2;
        internal readonly Ephemeris Model;
        internal readonly MutualSystem Moving;
        internal readonly WarpTrack Track;
        private readonly Double2[] pos, vel, acceleration;
        private double cached = double.NaN;
        private bool hasVelocities;
        private bool[] required;
        internal int Hit = -1;
        internal double Limit;
        internal double Closest = double.PositiveInfinity;
        internal int Near = -1;
        internal int Focus = -1;
        internal int Local;
        internal double ApproachTime;
        internal Double2 Approach;
        internal Propagator(Ephemeris model,MutualSystem moving=null,WarpTrack track=null)
        {
            Model = model;
            Local = model.Home;
            Moving=moving;
            Track=track;
            pos = moving?.R ?? new Double2[model.Bodies.Length];
            vel = moving?.V ?? new Double2[pos.Length];
            acceleration = moving?.A ?? new Double2[pos.Length];
        }

        // Used only by the prescribed-orbit sampler. A held satellite needs
        // its family, the coordinate origin and both chains of parents.
        internal void IncludeFamily(int[] members)
        {
            if (required==null)
            {
                required=new bool[pos.Length];
                IncludeChain(Model.Home);
            }
            foreach(int member in members) IncludeChain(member);
            cached=double.NaN;
        }

        private void IncludeChain(int i)
        {
            while (i>=0 && !required[i])
            {
                required[i]=true;
                i=Model.Bodies[i].Parent;
            }
        }

        internal void At(double time,bool positionsOnly=false)
        {
            if (time==cached && (hasVelocities || positionsOnly)) return;
            if (Track!=null)
            {
                Track.Read(Model,time,pos,positionsOnly ? null : vel,acceleration);
                hasVelocities=!positionsOnly;
                cached=time;
                return;
            }
            if (Moving!=null)
            {
                Moving.Advance(time);
                hasVelocities=true;
                cached=time;
                return;
            }
            var bodies = Model.Bodies;
            for (int i=1;i<pos.Length;i++)
            {
                if (required!=null && !required[i]) continue;
                ref readonly var b = ref bodies[i];
                int parent = b.Parent;
                double m = Math.IEEERemainder((time-b.PhaseTime)*b.Rate,Tau);
                double e = b.Ecc;
                double u = e<0.8 ? m : Math.Sign(m)*Math.PI;
                double s=Math.Sin(u),c=Math.Cos(u);
                if (e!=0)
                {
                    for (int j=0; j<18; ++j)
                    {
                        double change=(u-e*s-m)/(1-e*c);
                        double next=u-change;
                        // Keep the original tolerance and final iterate. Once
                        // identical in double precision, trig is already exact
                        // for this iterate and further steps cannot change it.
                        if (next==u) break;
                        u=next;
                        s=Math.Sin(u);
                        c=Math.Cos(u);
                        if (Math.Abs(change)<1e-13) break;
                    }
                }
                double x = b.Axis*(c-e), y = b.Minor*s;
                var rel = new Double2(b.Cos*x-b.Sin*y,b.Sin*x+b.Cos*y);
                pos[i] = pos[parent]+rel;
                if (!positionsOnly)
                {
                    double rate = b.Rate/(1-e*c);
                    vel[i] = vel[parent]+new Double2((-b.Cos*b.Axis*s-b.Sin*b.Minor*c)*rate,
                                                    (-b.Sin*b.Axis*s+b.Cos*b.Minor*c)*rate);
                }
                // Visit(origin) builds the reference chain first. Interior
                // force evaluations only use acceleration at this origin.
                else if (i>Model.Home) continue;
                double d2 = rel.sqrMagnitude;
                acceleration[i] = acceleration[parent]-rel*(bodies[parent].Mu/(d2*Math.Sqrt(d2)));
            }
            hasVelocities=!positionsOnly;
            cached = time;
        }

        internal Double2 Offset(int index) => pos[index]-pos[Model.Home];
        internal Double2 RelativeVelocity(int index) => vel[index]-vel[Model.Home];
        internal Double2 RelativeAcceleration(int index)=>acceleration[index]-acceleration[Model.Home];

        // Translate both components into the *chosen* non-rotating plotting
        // frame. SFS may change the local origin in the middle of a flyby.
        internal State InPlotFrame(State local, int localIndex)
        {
            if (localIndex<0 || localIndex>=pos.Length)
                throw new ArgumentOutOfRangeException(nameof(localIndex));
            if (localIndex==Model.Home) return local;
            At(local.Time);
            return new State(local.Time,local.R+Offset(localIndex),local.V+RelativeVelocity(localIndex));
        }

        internal Double2 Force(Double2 r, Double2 v, bool assess,bool needLimit=true)
        {
            int home=Model.Home;
            var bodies=Model.Bodies;
            var origin=pos[home];
            var speed=vel[home];
            Double2 a = -acceleration[home];
            double min2 = double.PositiveInfinity;
            if (assess) Hit = -1;
            for (int i=0;i<pos.Length;i++)
            {
                ref readonly var body = ref bodies[i];
                double x=pos[i].x-origin.x-r.x,y=pos[i].y-origin.y-r.y;
                double d2=x*x+y*y, d = Math.Sqrt(d2);
                if (assess && d <= body.Radius) Hit = i;
                if (d2<=0) continue;
                double w = body.Mu/(d2*d);
                a.x+=x*w; a.y+=y*w;
                if (!assess) continue;
                // Both free-fall and crossing time matter on a rapid flyby.
                if (needLimit)
                {
                    double vx=vel[i].x-speed.x-v.x,vy=vel[i].y-speed.y-v.y;
                    double speed2=vx*vx+vy*vy;
                    min2 = Math.Min(min2, d2/Math.Max(1e-30,Math.Max(w*d2,speed2)));
                }
                if (i != Local && (Focus<0 || i==Focus) && d-body.Radius < Closest)
                {
                    Closest = d-body.Radius;
                    Near = i;
                    ApproachTime = cached;
                    Approach = r;
                }
            }
            if (assess && needLimit) Limit = Math.Sqrt(min2);
            return a;
        }

        // Fourth-order integration in a translating, non-rotating frame.
        // The parent remains the same for the whole prediction, even on flybys.
        internal bool Step(ref State state, double end, double fraction)
        {
            At(state.Time);
            return StepWithForce(ref state,end,fraction,Force(state.R,state.V,true));
        }

        internal bool Backstep(ref State state,double end,double fraction)
        {
            if(Moving!=null || end>=state.Time) return false;
            At(state.Time);
            return StepWithForce(ref state,end,fraction,Force(state.R,state.V,true),true);
        }

        private bool StepWithForce(ref State state,double end,double fraction,Double2 a1,bool backwards=false)
        {
            var r = state.R;
            var v = state.V;
            double h = backwards ? -Math.Min(state.Time-end,Limit*fraction) : Math.Min(end-state.Time,Limit*fraction);
            if (Hit>=0 || !(backwards ? h<0 : h>0) || state.Time+h==state.Time) return false;
            At(state.Time+h*0.5,true);
            var v2 = v+a1*(h*0.5);
            var a2 = Force(r+v*(h*0.5),v2,false);
            var v3 = v+a2*(h*0.5);
            var a3 = Force(r+v2*(h*0.5),v3,false);
            At(state.Time+h);
            var v4 = v+a3*h;
            var a4 = Force(r+v3*h,v4,false);
            r += (v+(v2+v3)*2.0+v4)*(h/6);
            v += (a1+(a2+a3)*2.0+a4)*(h/6);
            if (!GravityField.Valid(r) || !GravityField.Valid(v)) return false;
            state = new State(state.Time+h,r,v);
            return true;
        }

        internal bool Advance(ref State state, double end, int budget)
        {
            State trial = state;
            while (trial.Time < end)
                if (--budget < 0 || !Step(ref trial,end,0.016)) return false;
            At(trial.Time);
            Force(trial.R,trial.V,true);
            if (Hit >= 0) return false;
            state = trial;
            return true;
        }

        internal double Horizon(State start, int periods)
        {
            double mu = Model.Bodies[Local].Mu;
            double distance = start.R.magnitude;
            double inverse = 2/distance-start.V.sqrMagnitude/mu;
            double scale = Math.Sqrt(distance*distance*distance/mu);
            double timespan = inverse>0 ? Tau/Math.Sqrt(mu*inverse*inverse*inverse) : 1e100;
            // For departures, cover at least a local transfer and look well past escape.
            double escape = Math.Max(86400,scale*80);
            return Math.Min(3155760000,Math.Max(60,Math.Min(timespan,escape)*periods));
        }
    }
}
