using System;
using System.Threading;

namespace SFSNBody
{
    internal sealed partial class DepartureAim
    {
        internal double? FlybyResidual {get;private set;}

        // A small radial change at the first flyby strongly steers the second.
        // Shoot through the assist and compare signed angular momentum on
        // approach, where the osculating periapsis is well-conditioned.
        private void RefineAssist(Propagator sim,int target,Encounter assist,int last,Encounter dest,
            Double2 perMetre,CancellationToken token)
        {
            var first=sim.Model.Bodies[target];
            var final=sim.Model.Bodies[last];
            double span=dest.Time-assist.Time;
            if(!(span>0 && dest.Incoming>0 && perMetre.sqrMagnitude>0)) return;
            // Keep clearance on the final free flyby. Float velocity and
            // warp integration errors are magnified at the previous turn.
            double clearance=Math.Min(5*final.Radius,800000);
            if(final.Parent>=0 && sim.Model.Bodies[final.Parent].Mu>0)
                clearance=Math.Min(clearance,0.25*final.Axis*Math.Pow(final.Mu/sim.Model.Bodies[final.Parent].Mu,0.4));
            double rp=final.Radius+Math.Max(dest.Altitude,clearance);
            double end=dest.Time-Math.Min(span*0.03,18*rp/dest.Incoming);
            double limit=Math.Min(assist.Altitude*0.35,(first.Radius+assist.Altitude)*0.08);
            if(!(limit>1)) return;
            bool Residual(double shift,out double miss)
            {
                miss=double.NaN;
                var s=start;
                s.V+=perMetre*shift;
                int count=0;
                while(s.Time<end)
                {
                    if((count&127)==0) token.ThrowIfCancellationRequested();
                    if(++count>60000 || !sim.Step(ref s,end,0.016)) return false;
                    if((s.R-sim.Offset(target)).magnitude<first.Radius+0.6*assist.Altitude) return false;
                }
                sim.At(end);
                var r=s.R-sim.Offset(last);
                var v=s.V-sim.RelativeVelocity(last);
                double vinf2=v.sqrMagnitude-2*final.Mu/r.magnitude;
                if(!(vinf2>0)) return false;
                double required=dest.Sense*Math.Sqrt(rp*rp*vinf2+2*final.Mu*rp);
                miss=(Transfer.Cross(r,v)-required)/Math.Sqrt(vinf2);
                return GravityField.Finite(miss);
            }
            if(!Residual(0,out double f)) return;
            FlybyResidual=Math.Abs(f);
            double pos=0;
            for(int k=0;k<6 && Math.Abs(f)>100;k++)
            {
                double h=Math.Min(limit*0.1,Math.Max(2,Math.Min(100,Math.Abs(f)*0.00001)));
                if(!Residual(pos+h,out double plus) || plus==f) break;
                double step=Math.Max(-limit,Math.Min(limit,-f*h/(plus-f)));
                bool changed=false;
                for(int i=0;i<7;i++,step*=0.5)
                {
                    double next=pos+step;
                    if(!(Math.Abs(next)<=limit) || !Residual(next,out double value) || Math.Abs(value)>=Math.Abs(f)) continue;
                    pos=next;
                    f=value;
                    changed=true;
                    break;
                }
                if(!changed) break;
            }
            if(Math.Abs(f)<Math.Max(200,rp*0.005) && pos!=0)
            {
                start.V+=perMetre*pos;
                FlybyResidual=Math.Abs(f);
            }
        }
    }
}
