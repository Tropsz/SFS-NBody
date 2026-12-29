using System;
using System.Threading;

namespace SFSNBody
{
    internal enum Priority { Economy, Balanced, Fastest, Custom }

    internal sealed partial class MissionPlan
    {
        internal readonly Encounter[] Events;
        internal double Cost,Open,Close;
        internal int Evaluations;
        internal double CruiseCost=>Math.Max(0,Cost-Math.Abs(Events[0].Burn));
        internal double Departure=>Events[0].Time;
        internal double Duration=>Events[Events.Length-1].Time-Departure;
        internal MissionPlan(int count) { Events=new Encounter[count]; Used=new double[count]; }
        // Keep manual thrust (including reversals) separate from nominal
        // costs. Replacing future impulses must never refund spent fuel.
        internal readonly double[] Used;
        internal double Extra;
        internal bool SpendingChanged;
        internal void Charge(int slot,double amount)
        {
            if(slot==0 || slot>=Used.Length || !(amount>0) || !GravityField.Finite(amount)) return;
            if(slot<0) Extra+=amount;
            else Used[slot]+=amount;
            SpendingChanged=true;
        }
        internal MissionPlan Snapshot()
        {
            var copy=new MissionPlan(Events.Length){Cost=Cost,Open=Open,Close=Close,Evaluations=Evaluations,Extra=Extra};
            Array.Copy(Events,copy.Events,Events.Length);
            Array.Copy(Used,copy.Used,Used.Length);
            return copy;
        }
        internal double Committed(int replace=-1,double impulse=0)
        {
            double sum=Extra;
            for(int i=1;i<Events.Length;i++)
                sum+=i==replace ? Used[i]+impulse : Math.Max(Used[i],Math.Abs(Events[i].Burn));
            return sum;
        }
        internal double Spent
        {
            get
            {
                double sum=Extra;
                for(int i=1;i<Used.Length;i++) sum+=Used[i];
                return sum;
            }
        }
        internal bool CanSpend(int slot,double amount,double limit)=>
            slot==0 ? Committed()<=limit+1e-9 : Committed(slot,amount)<=limit+1e-9;
    }

    // Run the optimizations on the same frozen snapshot. Each keeps
    // its own launch window, leg times and state for changing departure.
    internal sealed partial class MissionOptions
    {
        internal const int Count=4;
        internal readonly MissionPlanner[] Solvers=new MissionPlanner[Count];
        internal readonly MissionPlan[] Plans=new MissionPlan[Count];
        internal int First=>Array.FindIndex(Plans,p=>p!=null);
        internal static double Limit(int index)=>index==0 ? 100 : index==1 ? 500 : double.PositiveInfinity;

        // A failed population is not a proof of infeasibility. Keep sampling
        // distinct dates and leg times until a plan exists or the user stops.
        internal static MissionOptions UntilFound(MissionPlanner primary,CancellationToken token,
            MissionPlanner assist=null,double custom=-1)
        {
            token.ThrowIfCancellationRequested();
            if(custom>=0 && !primary.Affordable(custom) && (assist==null || !assist.Affordable(custom))) return null;
            for(;;)
            {
                var result=Compare(primary,token,assist,custom);
                if(result!=null) return result;
                token.ThrowIfCancellationRequested();
                primary=primary.Retry();
                assist=assist?.Retry(false);
            }
        }

        internal static MissionOptions Compare(MissionPlanner primary,CancellationToken token=default,
            MissionPlanner assist=null,double custom=-1)
        {
            if(!GravityField.Finite(custom) || (custom<0 && custom!=-1)) throw new ArgumentOutOfRangeException(nameof(custom));
            var options=new MissionOptions();
            void Explore(MissionPlanner solver)
            {
                MissionPlanner previous=null;
                for(int i=0;i<(custom<0 ? 3 : Count);i++)
                {
                    token.ThrowIfCancellationRequested();
                    if(i>0) solver=new MissionPlanner(solver,(Priority)i,previous,custom);
                    var candidate=solver.Search(token);
                    if(candidate==null) continue;
                    previous=solver;
                    var existing=options.Solvers[i];
                    if(existing!=null && (solver.Score>=existing.Score || candidate.Cost>=options.Plans[i].Cost)) continue;
                    options.Solvers[i]=solver;
                    options.Plans[i]=candidate;
                }
            }
            Explore(primary);
            if(assist!=null) Explore(assist);
            return options.First<0 || (custom>=0 && options.Plans[3]==null) ? null : options;
        }
    }

    // Patched conics with fixed visit order. The optimizer varies departure
    // and flight times. Orbital waits follow from the local burn geometry.
    internal sealed partial class MissionPlanner
    {
        private readonly FlybyBody[] route;
        private readonly StopProfile[] stops;
        private readonly double mu,centralRadius,span,fastPeriod;
        private readonly int sequence;
        private double epoch;
        private readonly int sense,n,eventCount;
        private readonly double[] scale,best,seed;
        private readonly Priority priority;
        internal double Budget {get;private set;}
        internal void Restrict(double custom)
        {
            if(custom>=0) Budget=Math.Min(Budget,custom);
        }
        internal double Score=>bestScore;
        internal string BodyName(int i)=>route[i].Name;
        internal int StopCount=>n-1;
        internal string Via=>n==3 ? route[1].Name : null;
        private double departureCost;
        internal sealed class Progress
        {
            internal long Trials;
            internal volatile int Rounds=1;
        }
        internal Progress Counter;
        private double originPeriod=>2*Math.PI/Math.Abs(route[0].Rate);
        private double bestScore=double.PositiveInfinity,bestCost;
        private int evaluations;
        private CancellationToken token;
        internal const double Allowance=1.05;

        internal MissionPlanner(FlybyBody[] path,double centralMu,double avoid,double now,
            double search,double altitude,Arrival[] modes=null,bool fineTune=false,Priority objective=Priority.Economy,double custom=-1)
        {
            priority=objective;
            Budget=objective==Priority.Custom ? custom : MissionOptions.Limit((int)objective);
            if(!(Budget>=0)) throw new ArgumentOutOfRangeException(nameof(custom));
            n=path.Length;
            if(n<2 || !(centralMu>0 && search>0 && avoid>0) ||
                (modes!=null && modes.Length!=n-1) ||
                !GravityField.Finite(centralMu+search+now+altitude+avoid))
                throw new ArgumentException("Invalid search");
            route=(FlybyBody[])path.Clone();
            mu=centralMu;
            centralRadius=avoid;
            epoch=now;
            span=search;
            Flexible=fineTune;
            double parking=route[0].Radius+altitude;
            if(parking<route[0].ParkingFloor-1e-5 || parking>route[0].Maximum)
                throw new ArgumentException("Invalid parking orbit");
            sense=Math.Sign(route[0].Rate);
            fastPeriod=double.PositiveInfinity;
            scale=new double[n];
            best=new double[n];
            stops=new StopProfile[n];
            eventCount=1;
            for(int i=0;i<n;i++)
            {
                if(!route[i].Valid) throw new ArgumentException("Invalid planet orbit");
                fastPeriod=Math.Min(fastPeriod,2*Math.PI/Math.Abs(route[i].Rate));
                var mode=i==0 ? Arrival.Orbit : modes==null ? Arrival.Flyby : modes[i-1];
                stops[i]=new StopProfile(route[i],mode,i==0 ? parking : route[i].Minimum);
                if(i==0) continue;
                eventCount+=stops[i].Count(i==n-1);
                double a=(route[i].Axis+route[i-1].Axis)/2;
                scale[i]=Math.PI*a*Math.Sqrt(a/mu);
            }
        }

        internal MissionPlanner Retry(bool count=true)
        {
            if(count && Counter!=null && Counter.Rounds<int.MaxValue) Counter.Rounds++;
            return new MissionPlanner(this,Priority.Economy,null,-1,true);
        }

        internal MissionPlanner(MissionPlanner previous,Priority goal,MissionPlanner feasible,double custom,bool retry=false)
        {
            n=previous.n;
            route=(FlybyBody[])previous.route.Clone();
            stops=previous.stops;
            mu=previous.mu;
            centralRadius=previous.centralRadius;
            epoch=previous.epoch;
            // Retain the locally sampled windows too. Once adjacent double
            // dates are milliseconds apart widen no further, but keep searching.
            span=retry ? Math.Max(previous.span,Math.Min(1e13,previous.span*2)) : previous.span;
            sequence=retry ? unchecked(previous.sequence+104729) : previous.sequence;
            Flexible=previous.Flexible;
            sense=previous.sense;
            fastPeriod=previous.fastPeriod;
            scale=previous.scale;
            eventCount=previous.eventCount;
            priority=goal;
            Budget=goal==Priority.Custom ? custom : MissionOptions.Limit((int)goal);
            Counter=previous.Counter;
            if(feasible!=null) seed=(double[])feasible.best.Clone();
            best=new double[n];
        }

        private static double Factor(double v)=>0.12+1.78*v;

        private double Evaluate(double[] x,double launch,Encounter[] events,out bool feasible,out double duration,
            double[] kicks=null)
        {
            duration=0;
            feasible=false;
            double t=launch,penalty=0,total=0,entryAngle=0;
            int slot=0;
            Double2 incoming=default;
            for(int i=1;i<n;i++)
            {
                double dt=scale[i]*Factor(x[i]);
                var planet=route[i-1];
                var stop=stops[i-1];
                bool needsPhase=i>1 && stop.Mode!=Arrival.Flyby;
                double ready=needsPhase ? stop.Ready(t) : t;
                t=ready;
                Double2 outgoing,arrival;
                double angle=0;
                // A circular stop changes the departure date. Re-solve the
                // transfer at that date until both position and time agree.
                for(int k=0;;k++)
                {
                    var a=planet.At(t);
                    if(planet.Name==route[i].Name)
                    {
                        if(!Transfer.Return(mu,centralRadius,planet,a,x[i],out dt,out var v))
                            return double.PositiveInfinity;
                        arrival=outgoing=v-a.V;
                    }
                    else
                    {
                        var b=route[i].At(t+dt);
                        if(!Transfer.Lambert(mu,centralRadius,a.R,b.R,dt,sense,out var v1,out var v2))
                            return double.PositiveInfinity;
                        outgoing=v1-a.V;
                        arrival=v2-b.V;
                    }
                    if(!needsPhase) break;
                    angle=StopProfile.Periapsis(planet.Mu,stop.Radius,stop.Sense,outgoing,true);
                    double when=ready+stop.Wait(entryAngle,angle);
                    if(Math.Abs(when-t)<0.0001) break;
                    if(k>=10) return double.PositiveInfinity;
                    t=when;
                }

                if(i==1 || needsPhase)
                {
                    double burn=stop.Exit(outgoing.sqrMagnitude);
                    if(i==1) departureCost=burn;
                    total+=burn;
                    if(events!=null)
                    {
                        if(i==1) angle=StopProfile.Periapsis(planet.Mu,stop.Radius,stop.Sense,outgoing,true);
                        events[slot++]=new Encounter(i-1,Maneuver.Departure,t,stop.Altitude,stop.Sense,
                            angle,burn,0,outgoing.magnitude);
                    }
                }
                else
                {
                    penalty+=Transfer.Assist(planet,incoming,outgoing,out var rp,out var burn,out int turn);
                    if(kicks!=null) kicks[i-2]=burn;
                    total+=Math.Abs(burn);
                    if(events!=null)
                    {
                        angle=StopProfile.Periapsis(planet.Mu,rp,turn,outgoing,true);
                        events[slot++]=new Encounter(i-1,Maneuver.Flyby,t,rp-planet.Radius,turn,
                            angle,burn,incoming.magnitude,outgoing.magnitude);
                    }
                }
                if(events!=null)
                {
                    var start=planet.At(t);
                    events[slot-1].Cruise=new CruiseArc(new State(t,start.R,start.V+outgoing),t+dt,mu);
                }
                incoming=arrival;
                t+=dt;
                bool last=i==n-1;
                var next=stops[i];
                if(last || next.Mode!=Arrival.Flyby)
                {
                    entryAngle=StopProfile.Periapsis(route[i].Mu,next.Radius,next.Sense,incoming,false);
                    total+=next.Arrive(i,t,incoming,entryAngle,last,events,ref slot);
                    if(last && next.Mode==Arrival.Land) t+=next.HalfTrip;
                }
            }
            duration=t-launch;
            feasible=penalty==0 && GravityField.Finite(total+duration) && duration>0;
            // A miss provides a gradient in the optimizer but is never shown.
            return total+penalty*200000;
        }

        private double Trial(double[] x)
        {
            if((evaluations++&31)==0)
            {
                token.ThrowIfCancellationRequested();
                if(Counter!=null && (evaluations&255)==1) Interlocked.Add(ref Counter.Trials,256);
            }
            double value=Evaluate(x,epoch+span*x[0],null,out bool ok,out double duration);
            if(!GravityField.Finite(value)) return double.PositiveInfinity;
            // The user budgets only impulses after departure. Price ejection
            // in every objective to avoid "free" hyperbolic departures.
            double over=Math.Max(0,value-departureCost-Budget);
            double fuel=stops[0].Circular;
            double waiting=Math.Log(1+span*x[0]/originPeriod);
            double flying=Math.Log(1+duration/originPeriod);
            // If neither cap can pay for arrival, the only available
            // solution should still optimize fuel rather than chase speed.
            bool economical=priority==Priority.Economy || priority==Priority.Custom || seed==null;
            double waitWeight=economical ? 0.022 : priority==Priority.Balanced ? 0.056 : 0.12;
            double flightWeight=economical ? 0.034 : priority==Priority.Balanced ? 0.24 : 0.98;
            double score=value+fuel*(waiting*waitWeight+flying*flightWeight);
            if(!ok || over>0) score+=fuel*100+over*8;
            if(ok && over<=0 && score<bestScore)
            {
                bestCost=value;
                bestScore=score;
                Array.Copy(x,best,n);
            }
            return score;
        }

        // Multiple independently seeded populations, followed by a local
        // coordinate search. The solution is the best feasible one sampled.
        private void Evolve(int pass,double fraction)
        {
            var random=new Random(unchecked(9061+pass*101+sequence));
            int count=58+8*n;
            var pool=new double[count][];
            var cost=new double[count];
            var probe=new double[n];
            int leader=0;
            for(int i=0;i<count;i++)
            {
                var p=pool[i]=new double[n];
                p[0]=fraction*(i+random.NextDouble())/count;
                for(int j=1;j<n;j++)
                    p[j]=i%4==0 ? (1-0.12)/1.78 : random.NextDouble()*(pass==1 ? 0.56 : 1);
                if(priority==Priority.Fastest && i%5==1)
                    for(int j=1;j<n;j++) p[j]=0;
                if(i==0 && GravityField.Finite(bestScore) && best[0]<=fraction) Array.Copy(best,p,n);
                cost[i]=Trial(p);
                if(cost[i]<cost[leader]) leader=i;
            }
            for(int g=0;g<60+4*n;g++)
            for(int i=0;i<count;i++)
            {
                int a,b,c;
                do a=random.Next(count);while(a==i);
                do b=random.Next(count);while(b==i || b==a);
                do c=random.Next(count);while(c==i || c==a || c==b);
                double factor=0.35+random.NextDouble()*0.5;
                int force=random.Next(n);
                int parent=random.NextDouble()<0.28 ? leader : a;
                for(int j=0;j<n;j++)
                {
                    double value=j==force || random.NextDouble()<0.67 ?
                        pool[parent][j]+factor*(pool[b][j]-pool[c][j]) : pool[i][j];
                    double top=j==0 ? fraction : 1;
                    probe[j]=value<0 ? -value : value>top ? 2*top-value : value;
                }
                double score=Trial(probe);
                if(score>=cost[i]) continue;
                cost[i]=score;
                var old=pool[i];pool[i]=probe;probe=old;
                if(score<cost[leader]) leader=i;
            }
            if(n>=3 && Budget<=100)
            {
                for(int j=1;j<n;j++) if(stops[j].Mode!=Arrival.Flyby) return;
                Array.Sort(cost,pool);
                for(int j=0;j<Math.Min(count,16);j++) BalanceFlybys(pool[j]);
            }
        }

        private void Refine()
        {
            var point=new double[n];
            for(double h=0.015;h>=2e-10;h*=0.5)
            for(int iteration=0;iteration<6;iteration++)
            {
                double previous=bestScore;
                for(int j=0;j<n;j++)
                for(int direction=-1;direction<=1;direction+=2)
                {
                    Array.Copy(best,point,n);
                    point[j]+=direction*h*(j==0 ? Math.Min(1,originPeriod/span) : 1);
                    if(point[j]>=0 && point[j]<=1) Trial(point);
                }
                if(previous==bestScore) break;
            }
        }

        private bool Direct(double t)
        {
            if(t<epoch || t>epoch+span || !GravityField.Finite(bestScore)) return false;
            double cost=Evaluate(best,t,null,out bool ok,out _);
            return ok && cost-departureCost<=Budget && cost<=bestCost*Allowance;
        }

        private double Edge(double start,int direction)
        {
            // Walk from the selected optimum to the first infeasible date.
            double step=Math.Min(fastPeriod/4096,span/4096);
            double inside=start;
            double limit=direction>0 ? epoch+span : epoch;
            for(int i=0;i<8192 && inside!=limit;i++)
            {
                if((i&31)==0) token.ThrowIfCancellationRequested();
                double trial=direction>0 ? Math.Min(limit,inside+step) : Math.Max(limit,inside-step);
                if(Within(trial)) { inside=trial;continue; }
                for(int j=0;j<32 && Math.Abs(trial-inside)>0.01;j++)
                {
                    double mid=(inside+trial)*0.5;
                    if(Within(mid)) inside=mid; else trial=mid;
                }
                break;
            }
            return inside;
        }

        internal MissionPlan AtLaunch(double t)
        {
            if(!Direct(t)) return CorrectLaunch(t,true,out var shifted) ? shifted : null;
            var plan=new MissionPlan(eventCount);
            plan.Cost=Evaluate(best,t,plan.Events,out bool valid,out _);
            plan.Evaluations=evaluations;
            if(nominal!=null) { plan.Open=nominal.Open; plan.Close=nominal.Close; }
            return valid ? plan : null;
        }

        internal bool Affordable(double budget)
        {
            // Even a parabolic arrival has to brake to enter orbit. This
            // physical lower bound avoids searching impossible budgets.
            double floor=0;
            for(int i=1;i<n;i++)
            {
                var s=stops[i];
                if(s.Mode==Arrival.Orbit) floor+=s.Exit(0);
                if(s.Mode==Arrival.Land) floor+=Math.Sqrt(2)*s.Circular-s.AtTop+s.AtSurface;
                if(i<n-1 && s.Mode!=Arrival.Flyby) floor+=s.Exit(0);
            }
            return floor<=budget;
        }

        internal MissionPlan Search(CancellationToken cancellation=default)
        {
            token=cancellation;
            token.ThrowIfCancellationRequested();
            if(!Affordable(Budget)) return null;
            bestScore=bestCost=double.PositiveInfinity;
            nominal=null;
            evaluations=0;
            if(seed!=null) Trial(seed);
            // A 1,000-year horizon must still resolve the first synodic
            // opportunities. Keep early results while expanding the domain.
            int pass=0;
            double window=Math.Min(span,2*originPeriod);
            for(;;)
            {
                int rounds=n==2 ? 2 : n==3 ? 3 : 5;
                for(int k=0;k<rounds;k++) Evolve(pass++,window/span);
                if(GravityField.Finite(bestScore)) Refine();
                if(window>=span) break;
                window=Math.Min(span,Math.Max(window*12,10.0*ForecastTime.Year));
            }
            // Retry a hard tour with independent populations. An impossible
            // budget (e.g. a landing) must not prevent the unrestricted search.
            if(!GravityField.Finite(bestScore) && n>2)
                for(int k=0;k<(priority==Priority.Fastest ? 72 : 12) && !GravityField.Finite(bestScore);k++)
                {
                    double width=k%3==0 ? Math.Min(1,2*originPeriod/span) :
                        k%3==1 ? Math.Min(1,10.0*ForecastTime.Year/span) : 1;
                    Evolve(pass++,width);
                }
            if(!GravityField.Finite(bestScore)) return null;
            Refine();
            double launch=epoch+best[0]*span;
            var plan=AtLaunch(launch);
            if(plan==null) return null;
            nominal=plan;
            if(Flexible) PrepareCorrections(plan);
            plan.Open=Edge(launch,-1);
            plan.Close=Edge(launch,1);
            return plan;
        }
    }
}
