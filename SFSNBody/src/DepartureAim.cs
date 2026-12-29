using System;
using System.Threading;

namespace SFSNBody
{
    // Shoot from the predicted parking pass to the first encounter in the
    // rocket's numerical force model. All inputs are private worker copies.
    internal sealed partial class DepartureAim
    {
        private State start;
        private Double2 acceleration,dx,dy;
        internal Double2 Velocity=>start.V;
        internal double Date=>start.Time;
        internal double Error {get;private set;}

        // Linearize over the tiny delay between the event and the next
        // physics frame. Account for position error, not just speed error.
        internal Double2 Required(State actual)
        {
            double dt=actual.Time-start.Time;
            var dr=actual.R-start.R-start.V*dt-acceleration*(0.5*dt*dt);
            return start.V+acceleration*dt+dx*dr.x+dy*dr.y-actual.V;
        }

        internal static DepartureAim Solve(Ephemeris model,MutualSystem system,State parking,
            Encounter launch,Encounter next,string destination,CancellationToken token=default,
            DepartureAim seed=null,Encounter? following=null,string finalBody=null)
        {
            int target=Array.FindIndex(model.Bodies,b=>b.Name==destination);
            bool waypoint=next.Kind==Maneuver.Correction;
            if(target<0 || next.Time<=launch.Time || parking.Time>=next.Time) return null;
            var body=model.Bodies[target];
            double rp=body.Radius+next.Altitude;
            double speed=Math.Sqrt(next.Incoming*next.Incoming+2*body.Mu/rp);
            var u=next.Radial;
            var reverse=new State(0,u*rp,new Double2(u.y,-u.x)*(speed*next.Sense));
            double lead=waypoint ? 0 : Math.Min((next.Time-launch.Time)*0.03,12*rp/Math.Max(1,next.Incoming));
            State inbound=default;
            if(!waypoint && !new CruiseArc(reverse,lead,body.Mu).At(lead,out inbound)) return null;
            int last=following.HasValue && next.Coasting && next.Kind==Maneuver.Flyby &&
                following.Value.Kind==Maneuver.Flyby && following.Value.Coasting ?
                Array.FindIndex(model.Bodies,b=>b.Name==finalBody) : -1;
            WarpTrack track=null;
            if(system!=null)
            {
                system.Cancellation=token;
                track=new WarpTrack();
                if(last>=0)
                {
                    var copy=system.Fork(model);
                    copy.Cancellation=token;
                    try
                    {
                        if(!copy.TryAdvance(following.Value.Time,track,false) ||
                            !track.Covers(parking.Time,following.Value.Time)) last=-1;
                    }
                    catch(ArithmeticException) { last=-1; }
                }
                if(last<0 && (!system.TryAdvance(next.Time,track,false) || !track.Covers(parking.Time,next.Time))) return null;
            }
            var sim=new Propagator(model,null,track);
            double end=next.Time-lead;
            sim.At(end);
            Double2 aim=sim.Offset(target)+inbound.R;
            var home=model.Bodies[model.Home];
            double exit=Math.Sqrt(launch.Outgoing*launch.Outgoing+2*home.Mu/(home.Radius+launch.Altitude));
            if(!EscapeField.Build(new State(launch.Time,launch.Position(home.Radius),launch.Thrust*exit),
                home.Mu,out var ideal) || !ideal.At(parking.R,out var nominal)) return null;
            var initial=new State(parking.Time,parking.R,nominal);
            if(seed!=null && seed.Track(parking,out var remaining)) initial.V=remaining+parking.V;
            bool Miss(State s,out Double2 difference)
            {
                difference=default;
                int count=0;
                while(s.Time<end)
                {
                    if((count&127)==0) token.ThrowIfCancellationRequested();
                    if(++count>24000 || !sim.Step(ref s,end,0.016)) return false;
                }
                difference=s.R-aim;
                return GravityField.Valid(difference);
            }
            // First match the inbound branch, away from the strong bend.
            // Then target the actual periapsis at the specified instant.
            for(int pass=waypoint ? 1 : 0;pass<2;pass++)
            {
                if(pass==1)
                {
                    end=next.Time;
                    sim.At(end);
                    aim=sim.Offset(target)+(waypoint ? next.Position(0) : reverse.R);
                }
                for(int k=0;k<8;k++)
                {
                    if(!Miss(initial,out var f)) return null;
                    double h=Math.Min(0.001,Math.Max(0.000002,1000/(end-launch.Time)));
                    var a=initial; a.V.x+=h;
                    var b=initial; b.V.y+=h;
                    if(!Miss(a,out var ax) || !Miss(b,out var ay)) return null;
                    ax=(ax-f)/h; ay=(ay-f)/h;
                    double det=Transfer.Cross(ax,ay);
                    if(!(Math.Abs(det)>1e-10)) return null;
                    Double2 Change(Double2 miss)=>new Double2(Transfer.Cross(ay,miss),Transfer.Cross(miss,ax))/det;
                    if(f.magnitude<=(waypoint ? 5 : Math.Max(0.25,rp*1e-5)))
                    {
                        if(pass==0) break;
                        sim.At(initial.Time);
                        var result=new DepartureAim {start=initial,Error=f.magnitude,
                            acceleration=sim.Force(initial.R,initial.V,true)};
                        if(last>=0) result.RefineAssist(sim,target,next,last,following.Value,Change(-u),token);
                        // Center derivatives around the final solution on
                        // the inbound leg. Near periapsis even metre-scale
                        // perturbations bend the finite differences.
                        end=next.Time-lead;
                        double ds=Math.Min(3,Math.Max(0.03,rp*1e-6));
                        double dv=Math.Max(1e-4,ds*exit/initial.R.magnitude);
                        bool Derivative(Double2 dr,Double2 dV,double step,out Double2 derivative)
                        {
                            derivative=default;
                            var l=result.start; var r=l;
                            l.R-=dr; r.R+=dr; l.V-=dV; r.V+=dV;
                            if(!Miss(l,out var low) || !Miss(r,out var high)) return false;
                            derivative=(high-low)/(2*step);
                            return true;
                        }
                        if(!Derivative(default,new Double2(dv,0),dv,out ax) ||
                            !Derivative(default,new Double2(0,dv),dv,out ay) ||
                            !Derivative(new Double2(ds,0),default,ds,out var x) ||
                            !Derivative(new Double2(0,ds),default,ds,out var y)) return null;
                        det=Transfer.Cross(ax,ay);
                        if(!(Math.Abs(det)>1e-10)) return null;
                        result.dx=Change(x);
                        result.dy=Change(y);
                        result.SetField(home.Mu);
                        return result;
                    }
                    var correction=Change(f);
                    initial.V+=correction;
                    if(!GravityField.Valid(initial.V) || (initial.V-nominal).magnitude>launch.Burn*0.05) return null;
                    if(k==7) return null;
                }
            }
            return null;
        }
    }
}
