using System;
using System.Threading;

namespace SFSNBody
{
    internal sealed partial class MissionPlanner
    {
        internal sealed class Course
        {
            internal MissionPlan Plan;
            internal int First;
            internal double Cost=double.PositiveInfinity;
            internal double Error;
        }

        internal static int NextStop(MissionPlan source,double now)
        {
            if(source==null || now<source.Departure) return -1;
            for(int i=1;i<source.Events.Length;i++)
            {
                var e=source.Events[i];
                if(e.Time<=now || e.Kind==Maneuver.Correction) continue;
                if(e.Time-now<180 || !(e.Incoming>0) || !source.Events[i-1].Cruise.Valid ||
                    (e.Kind!=Maneuver.Flyby && e.Kind!=Maneuver.Capture && e.Kind!=Maneuver.Descent)) return -1;
                return i;
            }
            return -1;
        }

        // Work in the star frame, using a private copy of the same force
        // model as the live forecast. Match an inbound state integrated
        // backward from the requested periapsis, not a solar conic ending
        // at the planet's centre. Re-fly each solution forward before use.
        internal Course Correct(MissionPlan source,State ship,Ephemeris model,MutualSystem system,
            double cap,CancellationToken cancel=default)
        {
            var answer=new Course();
            int stop=NextStop(source,ship.Time);
            if(stop<0 || !GravityField.Valid(ship.R) || !GravityField.Valid(ship.V)) return answer;
            int first=stop;
            // A pilot can start a correction early. Replace every remaining
            // command in this leg, including a partly flown one. Keep the
            // actual thrust, not the cost of the superseded command.
            double retired=0;
            while(first>1 && source.Events[first-1].Kind==Maneuver.Correction &&
                source.Events[first-1].Time>ship.Time) retired+=source.Used[--first];
            double carried=source.Extra+retired;
            double held=carried;
            for(int i=1;i<source.Events.Length;i++)
                if(i<first || i>=stop) held+=Math.Max(Math.Abs(source.Events[i].Burn),source.Used[i]);
            double limit=Math.Min(Budget,cap);
            if(held>limit+1e-9) { answer.Cost=held; return answer; }
            var next=source.Events[stop];
            var name=BodyName(next.Body);
            int target=Array.FindIndex(model.Bodies,b=>b.Name==name);
            if(target<0 || model.Bodies[target].Parent!=model.Home) return answer;
            var planet=model.Bodies[target];
            double radius=planet.Radius+next.Altitude;
            double speed=Math.Sqrt(next.Incoming*next.Incoming+2*planet.Mu/radius);
            var radial=next.Radial;
            WarpTrack tape=null;
            cancel.ThrowIfCancellationRequested();
            if(system!=null)
            {
                tape=new WarpTrack();
                system.Cancellation=cancel;
                if(!system.TryAdvance(next.Time,tape,false) || !tape.Covers(ship.Time,next.Time)) return answer;
            }
            var sim=new Propagator(model,null,tape);
            sim.At(next.Time);
            var peri=new State(next.Time,sim.Offset(target)+radial*radius,
                sim.RelativeVelocity(target)+new Double2(-radial.y,radial.x)*(next.Sense*speed));
            int steps=0;
            bool Propagate(ref State s,double end)
            {
                bool back=s.Time>end;
                while(back ? s.Time>end : s.Time<end)
                {
                    if((steps++&63)==0) cancel.ThrowIfCancellationRequested();
                    if(steps>480000 || !(back ? sim.Backstep(ref s,end,0.016) : sim.Step(ref s,end,0.016))) return false;
                }
                sim.At(end);
                sim.Force(s.R,s.V,true,false);
                return sim.Hit<0;
            }

            var start=ship;
            if(!Propagate(ref start,ship.Time+60)) return answer;
            double span=next.Time-start.Time;
            // Numerical shooting in both velocity components. Perturbations
            // are scaled by flight time to stay small at distant encounters.
            bool Shoot(State join,ref Double2 guess,out State finish)
            {
                finish=default;
                double dv=Math.Max(0.000001,Math.Min(0.01,100/(join.Time-start.Time)));
                for(int k=0;k<9;k++)
                {
                    var probe=new State(start.Time,start.R,guess);
                    finish=probe;
                    if(!Propagate(ref finish,join.Time)) return false;
                    var miss=finish.R-join.R;
                    if(miss.magnitude<=Math.Max(2,0.0000002*radius)) return true;
                    var a=probe; a.V.x+=dv;
                    var b=probe; b.V.y+=dv;
                    if(!Propagate(ref a,join.Time) || !Propagate(ref b,join.Time)) return false;
                    var x=(a.R-finish.R)/dv;
                    var y=(b.R-finish.R)/dv;
                    double det=Transfer.Cross(x,y);
                    if(!(Math.Abs(det)>1e-8)) return false;
                    guess+=new Double2(Transfer.Cross(y,miss),Transfer.Cross(miss,x))/det;
                    if(!GravityField.Valid(guess) || (guess-start.V).magnitude>Math.Max(5000,start.V.magnitude)) return false;
                }
                return false;
            }

            void Consider(Double2 departure,State reached,Double2 trim,bool improved=false)
            {
                var delta=departure-start.V;
                // Tiny trims still matter over long transfers. Do not
                // advertise an impulse as a free coast and then rely on it.
                bool second=trim.magnitude>=0.000001;
                double cost=held+delta.magnitude+(second ? trim.magnitude : 0);
                if(!(cost<answer.Cost || improved && cost<=limit && cost<=answer.Cost+0.02)) return;
                var check=reached;
                if(second) check.V+=trim;
                if(!Propagate(ref check,next.Time)) return;
                double error=(check.R-peri.R).magnitude;
                var mismatch=check.V-peri.V;
                if(error>(improved ? 0.005*radius : Math.Max(50,0.0001*radius)) ||
                    mismatch.magnitude>Math.Max(0.25,(next.Coasting ? 0.005 : 0.001)*speed)) return;
                var rel=check.R-sim.Offset(target);
                var v=check.V-sim.RelativeVelocity(target);
                double h=Transfer.Cross(rel,v);
                double pe=h*h/(planet.Mu+Math.Sqrt(Math.Max(0,planet.Mu*planet.Mu+
                    (v.sqrMagnitude-2*planet.Mu/rel.magnitude)*h*h)));
                double tolerance=improved ? Math.Min(next.Altitude*0.03,0.004*radius) : Math.Max(50,radius*0.0001);
                if(!(h*next.Sense>0 && Math.Abs(pe-radius)<=tolerance && pe>planet.Radius &&
                    (!improved || pe>=route[next.Body].ParkingFloor))) return;
                answer.Cost=cost;
                answer.Error=Math.Abs(pe-radius);
                if(cost>limit+1e-9) return;
                int add=second ? 2 : 1;
                var p=new MissionPlan(first+add+source.Events.Length-stop)
                    { Open=source.Open,Close=source.Close,Evaluations=source.Evaluations,Extra=carried };
                Array.Copy(source.Events,p.Events,first);
                Array.Copy(source.Used,p.Used,first);
                var prior=p.Events[first-1].Cruise;
                p.Events[first-1].Cruise=new CruiseArc(prior.Start,start.Time,mu);
                p.Events[first]=CorrectionAt(new State(start.Time,start.R,departure),delta,second ? reached.Time : next.Time);
                if(second) p.Events[first+1]=CorrectionAt(new State(reached.Time,reached.R,reached.V+trim),trim,next.Time);
                Array.Copy(source.Events,stop,p.Events,first+add,source.Events.Length-stop);
                Array.Copy(source.Used,stop,p.Used,first+add,source.Events.Length-stop);
                if(improved) p.Events[first+add].Altitude=pe-planet.Radius;
                foreach(var e in p.Events) p.Cost+=Math.Abs(e.Burn);
                if(p.Committed()>limit+1e-9) return;
                answer.First=first;
                answer.Plan=p;
            }

            var inbound=peri;
            double lead=Math.Min(span*0.04,12*radius/Math.Max(1,next.Incoming));
            if(!Propagate(ref inbound,next.Time-lead)) return answer;
            // A single correction may suffice. Start outside the strong bend
            // so a bad initial estimate does not require crossing the surface.
            var guess=start.V;
            if(Transfer.Lambert(mu,centralRadius,start.R,inbound.R,inbound.Time-start.Time,sense,out var initial,out _)
                && (initial-start.V).magnitude<200) guess=initial;
            State direct=default;
            bool single=Shoot(inbound,ref guess,out _) && Shoot(peri,ref guess,out direct);
            var one=guess;
            if(single) Consider(guess,direct,default);
            // Two impulses can also recover the planned outgoing asymptote.
            for(int j=11;j>=1;j--)
            {
                double join=start.Time+span*j/12;
                if(!Propagate(ref inbound,join)) break;
                guess=start.V;
                if(Transfer.Lambert(mu,centralRadius,start.R,inbound.R,join-start.Time,sense,out initial,out _) &&
                    (initial-start.V).magnitude<200) guess=initial;
                if(Shoot(inbound,ref guess,out var arrived)) Consider(guess,arrived,inbound.V-arrived.V);
            }
            // If there is another unpowered encounter, turn the first aim
            // slightly in radius. This changes the exit direction, so the
            // guide must also report the adjusted altitude. Reject solutions
            // which merely pass the right distance on the wrong side.
            if(single && next.Coasting && stop+1<source.Events.Length && answer.Plan!=null)
            {
                var follow=source.Events[stop+1];
                if(follow.Kind!=Maneuver.Flyby || !follow.Coasting || !(follow.Incoming>0) ||
                    tape!=null && !tape.Covers(start.Time,follow.Time)) return answer;
                int last=Array.FindIndex(model.Bodies,b=>b.Name==BodyName(follow.Body));
                if(last<0) return answer;
                var other=model.Bodies[last];
                double rp=other.Radius+follow.Altitude;
                double date=follow.Time-Math.Min((follow.Time-next.Time)*0.08,32*rp/follow.Incoming);
                bool Test(double shift,ref Double2 velocity,out State flyby,out double error)
                {
                    error=double.NaN;
                    var aim=peri;
                    aim.R+=radial*shift;
                    if(!Shoot(aim,ref velocity,out flyby)) return false;
                    var s=flyby;
                    if(!Propagate(ref s,date)) return false;
                    var r=s.R-sim.Offset(last);
                    var v=s.V-sim.RelativeVelocity(last);
                    double v2=v.sqrMagnitude-2*other.Mu/r.magnitude;
                    if(!(v2>0) || r.magnitude>Math.Max(other.Axis*0.1,100*rp)) return false;
                    error=(Transfer.Cross(r,v)-follow.Sense*Math.Sqrt(rp*rp*v2+2*other.Mu*rp))/Math.Sqrt(v2);
                    return GravityField.Finite(error);
                }
                double x=0;
                if(!Test(0,ref one,out _,out var miss)) return answer;
                for(int k=0;k<6 && Math.Abs(miss)>500;k++)
                {
                    double h=Math.Max(20,Math.Min(200,radius*0.0001));
                    var trial=one;
                    if(!Test(x+h,ref trial,out _,out var offset) || miss==offset) break;
                    double step=-miss*h/(offset-miss);
                    if(!(Math.Abs(x+step)<radius*0.0049)) break;
                    trial=one+(trial-one)*(step/h);
                    if(!Test(x+step,ref trial,out var flyby,out var better) || Math.Abs(better)>=Math.Abs(miss)) break;
                    x+=step;
                    one=trial;
                    miss=better;
                    Consider(one,flyby,default,true);
                }
            }
            return answer;
        }
    }
}
