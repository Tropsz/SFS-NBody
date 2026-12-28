using System;

namespace SFSNBody
{
    // Frozen star-relative segment shared by the route, the aiming guide
    // and the correction solver. Universal variables cover open transfers.
    internal readonly struct CruiseArc
    {
        internal readonly State Start;
        internal readonly double End,Mu;
        internal bool Valid=>Mu>0 && End>Start.Time;
        internal CruiseArc(State start,double end,double mu) { Start=start; End=end; Mu=mu; }

        private static void Functions(double a,double u,out double c,out double s)
        {
            double z=a*u*u;
            if(Math.Abs(z)<0.0001)
            {
                c=u*u*(0.5-z*(1.0/24-z*(1.0/720-z/40320)));
                s=u*u*u*(1.0/6-z*(1.0/120-z*(1.0/5040-z/362880)));
                return;
            }
            double k=Math.Sqrt(Math.Abs(a)),x=k*u;
            c=(1-(a>0 ? Math.Cos(x) : Math.Cosh(x)))/a;
            s=(u-(a>0 ? Math.Sin(x) : Math.Sinh(x))/k)/a;
        }

        internal bool At(double time,out State point)
        {
            point=Start;
            if(!Valid || !(time>=Start.Time && time<=End)) return false;
            if(time==Start.Time) return true;
            double r=Start.R.magnitude,scale=r*Math.Sqrt(r/Mu);
            double a=2-r*Start.V.sqrMagnitude/Mu,tau=(time-Start.Time)/scale;
            double b=(Start.R.x*Start.V.x+Start.R.y*Start.V.y)/Math.Sqrt(Mu*r);
            double lo=0,hi=1;
            for(int i=0;;i++)
            {
                Functions(a,hi,out double p,out double q);
                if(hi+b*p+(1-a)*q>=tau) break;
                if(i>=32) return false;
                hi*=2;
            }
            double c=0,s=0,u=0;
            for(int i=0;i<52;i++)
            {
                u=0.5*(lo+hi);
                Functions(a,u,out c,out s);
                if(u+b*c+(1-a)*s<tau) lo=u; else hi=u;
            }
            var pos=Start.R*(1-c)+Start.V*((tau-s)*scale);
            double ratio=r/pos.magnitude;
            var vel=Start.R*((a*s-u)*ratio/scale)+Start.V*(1-c*ratio);
            point=new State(time,pos,vel);
            return GravityField.Valid(pos) && GravityField.Valid(vel);
        }
    }
}
