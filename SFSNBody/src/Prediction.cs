using System;
using System.Collections.Generic;

namespace SFSNBody
{
    internal sealed partial class Prediction
    {
        internal struct Mark
        {
            internal readonly Double2 Point;
            internal readonly string Label;
            internal readonly double Time;
            internal readonly bool Countdown;
            internal Mark(Double2 p,string label,double time,bool countdown=true)
            { Point=p; Label=label; Time=time; Countdown=countdown; }
        }
        // Fixed-size pages avoid reallocating and copying all three arrays
        // whenever the orbit grows. Reuse the same pages after decimation.
        internal sealed class Samples<T> where T:struct
        {
            private const int Shift=8, Size=1<<Shift;
            private readonly T[][] pages=new T[(PointLimit+Size-1)/Size][];
            internal int Count { get; private set; }
            internal T this[int i]
            {
                get => pages[i>>Shift][i&(Size-1)];
                set => pages[i>>Shift][i&(Size-1)]=value;
            }
            internal void Add(T value)
            {
                int i=Count, page=i>>Shift;
                var data=pages[page] ?? (pages[page]=new T[Size]);
                data[i&(Size-1)]=value;
                Count=i+1;
            }
            internal void Truncate(int keep)=>Count=keep;
        }
        internal readonly Samples<Double2> Points = new Samples<Double2>();
        internal readonly Samples<Double2> Tangents = new Samples<Double2>();
        internal readonly Samples<double> Times = new Samples<double>();
        internal readonly List<Mark> Marks = new List<Mark>(4);
        internal readonly State Start;
        internal readonly int Frame;
        internal double Duration;
        internal string End;
        internal readonly Double2 Axis;
        internal readonly int Reference;
        internal readonly int Center;
        private readonly int anchor;
        private readonly int primary;
        private readonly CoastSeed seed;
        // Raw states are needed for coast validation only when the plot
        // coordinates differ from the spacecraft's integration frame.
        private readonly Samples<State> raw;
        private Propagator solver;
        // A worker owns its buffers for the duration of Calculate. After
        // rendering, no part of PlotPath needs the sampled ephemeris.
        // A single idle tape across thread-pool workers. Exchange transfers
        // exclusive ownership even when a cancelled calculation is unwinding.
        private static WarpTrack spareTrack;

        internal Prediction(Ephemeris model, State state, int frame, int focus=-1,MutualSystem moving=null,
            int center=-1,CoastSeed? coast=null,int local=-1)
        {
            solver = new Propagator(model,moving);
            Start = state;
            seed=coast ?? new CoastSeed(state,0);
            primary=local<0 ? model.Home : local;
            solver.Local=primary;
            Center=center<0 ? model.Home : center;
            Reference = focus>=0 && focus!=Center ? focus : model.Bodies[Center].Parent;
            Frame = Reference<0 ? 0 : frame;
            anchor=Frame==1 ? Reference : Center;
            if (anchor!=model.Home || Frame==2) raw=new Samples<State>();
            solver.Focus = focus;
            solver.At(state.Time);
            if (Frame==2) Axis=PairAxis().normalized;
        }

        private Double2 PairAxis()=>solver.Offset(Reference)-solver.Offset(Center);

        // The ship can now be in a different SOI from the integration
        // origin. Keep automatic duration and Ap/Pe local to the ship.
        private State Relative(State s)
        {
            if (primary==solver.Model.Home) return s;
            return new State(s.Time,s.R-solver.Offset(primary),s.V-solver.RelativeVelocity(primary));
        }

        private double Radial(State s)
        {
            var local=Relative(s);
            return local.R.x*local.V.x+local.R.y*local.V.y;
        }

        private Double2 Rotate(Double2 r)
        {
            var n=PairAxis().normalized;
            double c = Axis.x*n.x+Axis.y*n.y, s = Axis.y*n.x-Axis.x*n.y;
            return new Double2(c*r.x-s*r.y,s*r.x+c*r.y);
        }

        // A different map origin never changes the forces or step sizes.
        // Translate using the bodies at each sample's own simulation time.
        private Double2 Project(Double2 r)
        {
            if (anchor!=solver.Model.Home) r-=solver.Offset(anchor);
            return Frame==2 ? Rotate(r) : r;
        }

        // The derivative must be expressed in the same frame as the plotted
        // position. In a rotating view subtract the angular velocity term.
        private void Record(State state)
        {
            raw?.Add(state);
            Double2 tangent=state.V;
            if (anchor!=solver.Model.Home) tangent-=solver.RelativeVelocity(anchor);
            if (Frame==2)
            {
                var r=PairAxis();
                var v=solver.RelativeVelocity(Reference)-solver.RelativeVelocity(Center);
                var relative=state.R-solver.Offset(Center);
                double omega=(r.x*v.y-r.y*v.x)/Math.Max(1e-20,r.sqrMagnitude);
                tangent=Rotate(tangent-new Double2(-relative.y,relative.x)*omega);
            }
            Points.Add(Project(state.R));
            Times.Add(state.Time);
            Tangents.Add(tangent);
        }

        internal Double2 Between(int i,double u)
        {
            double dt=Times[i+1]-Times[i];
            double v=1-u;
            return Points[i]+(Points[i+1]-Points[i])*(u*u*(3-2*u))+
                (Tangents[i]*v-Tangents[i+1]*u)*(dt*u*v);
        }

        internal static string Span(double seconds)
        {
            if (seconds>=86400) return $"{seconds/86400:0.##} d";
            if (seconds>=3600) return $"{seconds/3600:0.##} h";
            if (seconds>=60) return $"{seconds/60:0.#} min";
            return $"{seconds:0} s";
        }

        internal static string Distance(double meters) => meters>=1e6 ? $"{meters/1e6:0.###} Mm" :
            meters>=1000 ? $"{meters/1000:0.##} km" : $"{meters:0} m";

        internal const int PointLimit=12600;
        internal const int StepLimit=48000;
        private int stride=1;

        // Preserve the integration step, collision tests and event detection.
        // Decimate only the drawing samples, including their Hermite tangents.
        private void Append(State state)
        {
            if (Points.Count==PointLimit)
            {
                int keep=HeadSamples+(PointLimit-HeadSamples)/2;
                for (int i=HeadSamples;i<keep;i++)
                {
                    int source=HeadSamples+2*(i-HeadSamples);
                    Points[i]=Points[source];
                    Tangents[i]=Tangents[source];
                    Times[i]=Times[source];
                    if (raw!=null) raw[i]=raw[source];
                }
                Points.Truncate(keep);
                Tangents.Truncate(keep);
                Times.Truncate(keep);
                raw?.Truncate(keep);
                stride*=2;
            }
            Record(state);
        }
        internal bool Impact {get;private set;}
        internal static double Opacity(double time,double start,double end,bool impact=false)
        {
            if (end<=start) return 1;
            double age=Math.Max(0,Math.Min(1,(time-start)/(end-start)));
            double normal=Math.Pow(1-age,1.35);
            if(!impact) return normal;
            // Preserve contrast through the final approach. Even a
            // multi-year flight fades to zero only at the actual surface.
            double tail=Math.Min(600,(end-start)*0.02);
            return (0.48+0.52*normal)*Math.Min(1,Math.Max(0,(end-time)/tail));
        }

        internal Prediction Calculate(int periods, double seconds=0,
            System.Threading.CancellationToken cancel=default,bool preview=false)
        {
            try { return Integrate(periods,seconds,cancel,preview); }
            finally
            {
                // A superseded job can stop halfway through an ephemeris
                // window. Its worker may safely reuse that storage too.
                if (solver?.Track!=null)
                {
                    solver.Track.Release();
                    System.Threading.Interlocked.CompareExchange(ref spareTrack,solver.Track,null);
                }
                solver=null;
            }
        }

        private Prediction Integrate(int periods,double seconds,
            System.Threading.CancellationToken cancel,bool preview)
        {
            cancel.ThrowIfCancellationRequested();
            var model = solver.Model;
            var home = model.Bodies[primary];
            State s = Start;
            double end = s.Time+Math.Min(ForecastTime.Maximum,seconds>0 ? seconds : solver.Horizon(Relative(s),periods));
            double requested=end;
            var future=solver.Moving;
            WarpTrack history=null;
            double window=end;
            if (future!=null)
            {
                // One private simulation for the entire job. Window retries
                // roll back to its numerical snapshot, never to the live game.
                future=future.Fork(future.Model);
                future.Cancellation=cancel;
                double knot=future.ForecastInterval;
                int maxKnots=Math.Max(1024,Math.Min(20000,1200000/model.Bodies.Length));
                end=Math.Min(end,s.Time+Math.Min(future.MaxStep*192000,knot*(preview ? 96 : maxKnots)));
                history=System.Threading.Interlocked.Exchange(ref spareTrack,null) ?? new WarpTrack();
                solver=new Propagator(model,null,history){Focus=solver.Focus,Local=primary};
                window=FillWindow(future,history,end);
                solver.At(s.Time);
            }
            double radial = Radial(s);
            bool apo=false, peri=false;
            Record(s);
            int steps=0;
            int budget=preview ? 1200 : StepLimit;
            double savedApproach=double.NaN;
            Double2 approachPoint=default;
            while (s.Time < end && steps<budget)
            {
                if ((steps&63)==0) cancel.ThrowIfCancellationRequested();
                if (s.Time>=window)
                {
                    if (solver.Near>=0 && savedApproach!=solver.ApproachTime)
                    {
                        savedApproach=solver.ApproachTime;
                        solver.At(savedApproach);
                        approachPoint=Project(solver.Approach);
                    }
                    window=FillWindow(future,history,end);
                    solver.At(s.Time);
                }
                State previous = s;
                // Resume the same physical step as the warp integrator.
                // Keep the visible start, duration and markers at 'now'.
                if (steps==0) s=seed.Node;
                double fraction=CoastSeed.Fraction(seed.Steps+steps);
                if (!solver.ForecastStep(ref s,window,fraction)) { s=previous; break; }
                if (!(s.Time>previous.Time)) { s=previous; break; }
                steps++;
                int hit = -1;
                for (int i=0;i<model.Bodies.Length;i++)
                    if ((s.R-solver.Offset(i)).sqrMagnitude<=model.Bodies[i].Radius*model.Bodies[i].Radius)
                    { hit=i; break; }
                if (hit>=0)
                {
                    // Refine the first intersection with the spherical surface.
                    double lo=previous.Time, hi=s.Time;
                    for (int j=0;j<16;j++)
                    {
                        double mid=(lo+hi)*0.5;
                        State trial=previous;
                        if (!solver.ForecastStep(ref trial,mid,fraction)) break;
                        if ((trial.R-solver.Offset(hit)).magnitude>model.Bodies[hit].Radius) lo=mid;
                        else { hi=mid; s=trial; }
                    }
                    solver.At(s.Time);
                    Append(s);
                    Impact=true;
                    End = Words.T("Impacto")+" • "+model.Bodies[hit].Display;
                    Marks.Add(new Mark(Points[Points.Count-1],End,s.Time));
                    break;
                }
                if (steps%stride==0 || s.Time>=end) Append(s);
                double next=Radial(s);
                bool ap=radial>0 && next<=0, pe=radial<0 && next>=0;
                if ((ap && !apo) || (pe && !peri))
                {
                    State turning=previous;
                    double t=previous.Time+(s.Time-previous.Time)*radial/(radial-next);
                    if (solver.ForecastStep(ref turning,t,fraction))
                    {
                        string label=(ap ? "Ap " : "Pe ")+Distance(Relative(turning).R.magnitude-home.Radius);
                        if (Frame==1 || Center!=primary) label+=" • "+home.Display;
                        Marks.Add(new Mark(Project(turning.R),label,turning.Time,false));
                        apo |= ap;
                        peri |= pe;
                    }
                    solver.At(s.Time);
                }
                radial=next;
            }
            if (s.Time>Times[Times.Count-1])
            {
                solver.At(s.Time);
                Append(s);
            }
            Duration=s.Time-Start.Time;
            if (End==null && solver.Near>=0 && solver.ApproachTime>Start.Time &&
                solver.ApproachTime<s.Time-Duration*0.001)
            {
                var near=model.Bodies[solver.Near];
                if (solver.Focus>=0 || solver.Closest<30*near.Radius)
                {
                    if (savedApproach!=solver.ApproachTime)
                    {
                        solver.At(solver.ApproachTime);
                        approachPoint=Project(solver.Approach);
                    }
                    Marks.Add(new Mark(approachPoint,near.Display+" • "+Distance(solver.Closest),solver.ApproachTime));
                }
            }
            Partial=preview && End==null && s.Time<requested && (steps>=budget || s.Time>=end);
            if (End==null) End=Words.T(s.Time<requested && !Partial ? "Limite" : "Previsão");
            return this;
        }
    }
}
