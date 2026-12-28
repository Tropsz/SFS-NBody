using System;

namespace SFSNBody
{
    // A worker receives only a value copy of the last complete step.
    // Its first visible sample is the current ship, not this older node.
    internal readonly struct CoastSeed
    {
        internal readonly State Node;
        internal readonly long Steps;
        internal CoastSeed(State node,long steps) { Node=node; Steps=steps; }
        internal static double Fraction(long step)=>step<640 ? 0.032 : 0.068;
    }

    // For prescribed body orbits there is no need to cut numerical steps
    // at frame boundaries. Sample the remainder for SFS, but never feed it
    // (or the rounded osculating ellipse) into the next full step.
    internal sealed class CoastTimeline
    {
        private readonly Propagator solver;
        private State next;
        internal CoastSeed Seed { get; private set; }
        internal State Current { get; private set; }
        private const int StepBudget=8192;

        internal CoastTimeline(Propagator solver,State start)
        {
            if (solver.Track!=null || solver.Moving!=null) throw new ArgumentException(nameof(solver));
            this.solver=solver;
            Seed=new CoastSeed(start,0);
            Current=next=start;
        }

        internal static bool SameState(State a,State b) =>
            a.Time==b.Time && (a.R-b.R).sqrMagnitude<=1e-6 && (a.V-b.V).sqrMagnitude<=1e-12;

        internal bool Advance(double end,out bool budgetExceeded)
        {
            budgetExceeded=false;
            if (!(end>Current.Time) || !GravityField.Finite(end-Current.Time)) return false;
            var node=Seed.Node;
            long steps=Seed.Steps;
            var candidate=next;
            int budget=StepBudget;
            while (node.Time<end)
            {
                if (candidate.Time<=node.Time)
                {
                    if (--budget<0) { budgetExceeded=true; return false; }
                    candidate=node;
                    if (!solver.ForecastStep(ref candidate,double.MaxValue,CoastSeed.Fraction(steps)) ||
                        !(candidate.Time>node.Time)) return false;
                    // Keep the fast elliptic fallback for extreme low-orbit
                    // warp, without first spending thousands of steps on it.
                    if (budget==StepBudget-1 && end-Current.Time>5000 &&
                        end-node.Time>2048*(candidate.Time-node.Time) && solver.WeakOrbit(node))
                    { budgetExceeded=true; return false; }
                }
                if (candidate.Time>end) break;
                node=candidate;
                steps++;
            }

            var sample=node;
            while (sample.Time<end)
            {
                if (--budget<0) { budgetExceeded=true; return false; }
                double before=sample.Time;
                if (!solver.ForecastStep(ref sample,end,CoastSeed.Fraction(steps)) ||
                    !(sample.Time>before)) return false;
            }
            solver.At(end);
            solver.Force(sample.R,sample.V,true);
            if (solver.Hit>=0) return false;
            Seed=new CoastSeed(node,steps);
            Current=sample;
            next=candidate;
            return true;
        }
    }

    internal sealed partial class Propagator
    {
        internal bool WeakOrbit(State s)=>WeakPerturbation(s,Model.Bodies[Model.Home].Mu,out _,out _);
    }
}
