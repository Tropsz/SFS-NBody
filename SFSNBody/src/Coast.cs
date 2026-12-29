using System;

namespace SFSNBody
{
    internal sealed partial class Propagator
    {
        // Exact elliptic two-body drift in f,g form. The perturbations from
        // the moving bodies are evaluated separately at two Gauss nodes.
        private static bool DriftEllipse(ref State s,double target,double mu)
        {
            double dt=target-s.Time;
            var r=s.R;
            var v=s.V;
            double radius=r.magnitude;
            double inverse=2/radius-v.sqrMagnitude/mu;
            if (!(inverse>0)) return false;
            double a=1/inverse;
            double n=Math.Sqrt(mu*inverse)*inverse;
            double c=1-radius*inverse;
            double b=(r.x*v.x+r.y*v.y)/Math.Sqrt(mu*a);
            if (c*c+b*b>0.81) return false;
            double mean=n*dt;
            double u=mean/(1-c);
            bool ok=false;
            for(int j=0;j<10;j++)
            {
                double sin=Math.Sin(u),cos=Math.Cos(u);
                double correction=(u-c*sin+b*(1-cos)-mean)/(1-c*cos+b*sin);
                u-=correction;
                if (Math.Abs(correction)<2e-14) { ok=true; break; }
            }
            if (!ok) return false;
            double sine=Math.Sin(u),q=1-Math.Cos(u);
            var nextR=r*(1-a*q/radius)+v*(dt+(sine-u)/n);
            double endR=nextR.magnitude;
            var nextV=v*(1-a*q/endR)-r*(Math.Sqrt(mu*a)*sine/(endR*radius));
            if (!GravityField.Valid(nextR) || !GravityField.Valid(nextV)) return false;
            s=new State(target,nextR,nextV);
            return true;
        }

        private bool WeakPerturbation(State s,double mu,out Double2 extra,out Double2 force,bool needLimit=true)
        {
            // Only the start of a step chooses its duration. Interior Gauss
            // nodes still test for hits and update the closest approach.
            At(s.Time,!needLimit);
            double r2=s.R.sqrMagnitude;
            force=Force(s.R,s.V,true,needLimit);
            extra=force+s.R*(mu/(r2*Math.Sqrt(r2)));
            double tolerance=0.0005*mu/r2;
            return Hit<0 && extra.sqrMagnitude<tolerance*tolerance;
        }

        private bool CoastStep(ref State state,double finish,double mu)
        {
            const double node=0.21132486540518712;
            var trial=state;
            double h=finish-state.Time;
            if (!DriftEllipse(ref trial,state.Time+node*h,mu) ||
                !WeakPerturbation(trial,mu,out var first,out _,false)) return false;
            trial.V+=first*(0.5*h);
            if (!DriftEllipse(ref trial,finish-node*h,mu) ||
                !WeakPerturbation(trial,mu,out var second,out _,false)) return false;
            trial.V+=second*(0.5*h);
            if (!DriftEllipse(ref trial,finish,mu)) return false;
            state=trial;
            return true;
        }

        internal bool AdvanceWarp(ref State state,double end)
        {
            if (!(end>state.Time) || !GravityField.Finite(end-state.Time)) return false;
            if (Track!=null && !Track.Covers(state.Time,end)) return false;
            if (Moving!=null) return Advance(ref state,end,8192);
            double mu=Model.Bodies[Model.Home].Mu;
            var trial=state;
            int budget=8192;
            // Use the same orbital step as the purple line at ordinary warp
            // speeds, including 50,000x at 10 fps. A 128-step RK4 cap used
            // to silently hand low orbits back to stock between frames.
            if (end-state.Time<=5000)
            {
                while (trial.Time<end)
                {
                    if (--budget<0 || !ForecastStep(ref trial,end,0.032)) return false;
                }
                Force(trial.R,trial.V,true);
                if (Hit>=0) return false;
                state=trial;
                return true;
            }
            bool weak=WeakPerturbation(trial,mu,out _,out var initial);
            if (Hit>=0) return false;
            while (trial.Time<end)
            {
                if (--budget<0) return false;
                double finish=Math.Min(end,trial.Time+Limit*0.42);
                if (finish<=trial.Time) return false;
                if (!weak || !CoastStep(ref trial,finish,mu))
                {
                    if (weak)
                    {
                        At(trial.Time);
                        initial=Force(trial.R,trial.V,true);
                    }
                    if (!EncounterStep(ref trial,end,initial)) return false;
                }
                weak=WeakPerturbation(trial,mu,out _,out initial);
                if (Hit>=0) return false;
            }
            state=trial;
            return true;
        }
    }
}
