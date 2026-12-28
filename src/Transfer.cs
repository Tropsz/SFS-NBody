using System;
using SFS.World;
using SFS.WorldBase;

namespace SFSNBody
{
    // This snapshot is made on the Unity thread. Neither the solver nor its
    // background search ever queries a live Orbit or advances the world.
    internal readonly partial struct FlybyBody
    {
        internal readonly string Name;
        internal readonly double Mu,Radius,Minimum,Maximum,Axis,Rate,ParkingFloor;
        internal readonly bool Surface;
        private readonly double ecc,phase,c,s,minor;

        internal FlybyBody(Planet p,Orbit orbit,double atmosphere)
        {
            Name=p.codeName;
            Mu=p.mass;
            Radius=p.Radius;
            Axis=orbit.sma;
            ecc=orbit.ecc;
            phase=orbit.periapsisPassageTime;
            Rate=orbit.meanMotion*orbit.direction;
            c=Math.Cos(orbit.arg);
            s=Math.Sin(orbit.arg);
            minor=Axis*Math.Sqrt(1-ecc*ecc);
            Surface=p.data.hasTerrain;
            Minimum=Radius*1.02+Math.Max(0,Math.Max(atmosphere,p.maxTerrainHeight));
            ParkingFloor=Radius+1000*ParkingKm(atmosphere,p.maxTerrainHeight);
            double soi=p.SOI>0 && GravityField.Finite(p.SOI) ? p.SOI :
                Axis*Math.Pow(Mu/p.parentBody.mass,0.4);
            Maximum=0.85*soi;
        }

        internal static double ParkingKm(double atmosphere,double terrain)=>
            1+Math.Ceiling(Math.Max(0,Math.Max(atmosphere,terrain))/1000);

        internal bool Valid=>Mu>0 && Radius>0 && Axis>0 && ecc>=0 && ecc<1 && Rate!=0 &&
            Minimum<Maximum && GravityField.Finite(Axis+Rate+Mu+Maximum+phase+minor+c+s);

        internal State At(double time)
        {
            double m=Math.IEEERemainder((time-phase)*Rate,2*Math.PI);
            double u=ecc<0.8 ? m : Math.Sign(m)*Math.PI;
            for(int i=0;ecc>0 && i<20;i++)
            {
                double du=(u-ecc*Math.Sin(u)-m)/(1-ecc*Math.Cos(u));
                u-=du;
                if(Math.Abs(du)<1e-13) break;
            }
            double sn=Math.Sin(u),cs=Math.Cos(u);
            double x=Axis*(cs-ecc),y=minor*sn,d=Rate/(1-ecc*cs);
            return new State(time,new Double2(c*x-s*y,s*x+c*y),
                new Double2((-c*Axis*sn-s*minor*cs)*d,(-s*Axis*sn+c*minor*cs)*d));
        }
    }

    internal static class Transfer
    {
        internal static double Cross(Double2 a,Double2 b)=>a.x*b.y-a.y*b.x;
        private static double Dot(Double2 a,Double2 b)=>a.x*b.x+a.y*b.y;
        private static Double2 Normal(Double2 r)=>new Double2(-r.y,r.x);

        // At a resonant return both endpoints coincide, so the usual Lambert
        // plane is singular. Choose integer planet/ship turns and vary the
        // flight path angle continuously at the corresponding orbital energy.
        private static readonly int[] PlanetTurns={1,2,1,3,2,4,3};
        private static readonly int[] ShipTurns  ={1,1,2,2,3,3,4};
        internal static bool Return(double mu,double avoid,FlybyBody planet,State at,
            double choice,out double duration,out Double2 velocity)
        {
            double x=choice*PlanetTurns.Length;
            int i=Math.Min(PlanetTurns.Length-1,(int)x);
            duration=PlanetTurns[i]*2*Math.PI/Math.Abs(planet.Rate);
            double period=duration/(2*Math.PI*ShipTurns[i]);
            double axis=Math.Pow(mu*period*period,1.0/3);
            double speed2=mu*(2/at.R.magnitude-1/axis);
            velocity=default;
            if(!(speed2>0)) return false;
            double u=2*(x-i)-1,angle=u*Math.Abs(u)*1.45;
            velocity=(at.V*Math.Cos(angle)+Normal(at.V)*Math.Sin(angle))*Math.Sqrt(speed2/at.V.sqrMagnitude);
            double h=Cross(at.R,velocity),p=h*h/mu;
            double peri=p/(1+Math.Sqrt(Math.Max(0,1-p/axis)));
            return peri>avoid && h*planet.Rate>0 && (velocity-at.V).sqrMagnitude>1;
        }

        // Zero-revolution Lambert time, in units of sqrt(s^3/(2 mu)).
        // Around a parabola the two terms in the general expression cancel.
        private static double FlightTime(double x,double lambda)
        {
            double q=1-x*x,y=Math.Sqrt(Math.Max(0,1-lambda*lambda*q));
            if (Math.Abs(x-1)<0.025)
            {
                double eta=y-lambda*x,w=(1-lambda-x*eta)*0.5;
                double sum=1,term=1;
                for(int k=0;k<18;k++)
                {
                    term*=w*(k+3)/(k+2.5);
                    sum+=term;
                    if(Math.Abs(term)<1e-15) break;
                }
                return (2.0/3)*eta*eta*eta*sum+2*lambda*eta;
            }
            double f=Math.Sqrt(Math.Abs(q));
            double z=(y-lambda*x)*f;
            double psi=q>0 ? Math.Atan2(z,x*y+lambda*q) : Math.Log(z+Math.Sqrt(1+z*z));
            return (psi/f-x+lambda*y)/q;
        }

        // Both short and long arcs, using the sign of the departure orbit.
        internal static bool Lambert(double mu,double limit,Double2 a,Double2 b,double dt,int sign,
            out Double2 v1,out Double2 v2)
        {
            v1=v2=default;
            double ra=a.magnitude,rb=b.magnitude,chord=(b-a).magnitude;
            if(!(dt>0 && mu>0 && ra>limit && rb>limit && chord>1e-10*(ra+rb))) return false;
            double semi=(ra+rb+chord)*0.5;
            bool longer=Cross(a,b)*sign<0;
            double lambda=Math.Sqrt(Math.Max(0,1-chord/semi))*(longer ? -1 : 1);
            double target=dt*Math.Sqrt(2*mu/semi)/semi;
            double lo=-1,hi=1;
            while(FlightTime(hi,lambda)>target)
            {
                hi*=2;
                if(hi>4096) return false;
            }
            for(int i=0;i<38;i++)
            {
                double mid=(lo+hi)*0.5;
                if(FlightTime(mid,lambda)>target) lo=mid; else hi=mid;
            }
            double x=(lo+hi)*0.5;
            double y=Math.Sqrt(Math.Max(0,1-lambda*lambda*(1-x*x)));
            double rho=(ra-rb)/chord,gamma=Math.Sqrt(mu*semi*0.5);
            double radial1=gamma*((lambda*y-x)-rho*(lambda*y+x))/ra;
            double radial2=-gamma*((lambda*y-x)+rho*(lambda*y+x))/rb;
            double h=sign*gamma*Math.Sqrt(Math.Max(0,1-rho*rho))*(y+lambda*x);
            if(Math.Abs(h)<1e-10*gamma) return false;
            // Reject an arc which actually goes through the central body.
            if ((radial1<0 && radial2>0) || (longer && (radial1<0 || radial2>0)))
            {
                double p=h*h/mu;
                double e=Math.Sqrt(Math.Pow(p/ra-1,2)+Math.Pow(radial1*h/mu,2));
                if (p/(1+e)<=limit) return false;
            }
            v1=(a*radial1+Normal(a)*(h/ra))*(1/ra);
            v2=(b*radial2+Normal(b)*(h/rb))*(1/rb);
            return GravityField.Valid(v1) && GravityField.Valid(v2);
        }

        internal static double HalfTurn(double mu,double r,double speed2)=>
            Math.Asin(1/(1+r*speed2/mu));

        // Join the two planet-relative hyperbolas at a common periapsis.
        // A speed difference requires an impulse there. A turn that requires
        // going below the atmosphere or outside the SOI is never advertised.
        internal static double Assist(FlybyBody body,Double2 incoming,Double2 outgoing,
            out double rp,out double burn,out int sense)
        {
            double cross=Cross(incoming,outgoing);
            sense=cross>=0 ? 1 : -1;
            double bend=Math.Atan2(Math.Abs(cross),Dot(incoming,outgoing));
            double i2=incoming.sqrMagnitude,o2=outgoing.sqrMagnitude,mu=body.Mu;
            double lo=body.Minimum,hi=body.Maximum;
            double min=HalfTurn(mu,hi,i2)+HalfTurn(mu,hi,o2);
            double max=HalfTurn(mu,lo,i2)+HalfTurn(mu,lo,o2);
            double miss=Math.Max(0,Math.Max(min-bend,bend-max));
            if(bend>=max) rp=lo;
            else if(bend<=min) rp=hi;
            else
            {
                for(int j=0;j<31;j++)
                {
                    double r=(lo+hi)*0.5;
                    if(HalfTurn(mu,r,i2)+HalfTurn(mu,r,o2)>bend) lo=r; else hi=r;
                }
                rp=(lo+hi)*0.5;
            }
            burn=Math.Sqrt(o2+2*mu/rp)-Math.Sqrt(i2+2*mu/rp);
            if(Math.Abs(burn)<1e-7) burn=0; // Numerical noise at an unpowered flyby.
            return miss;
        }
    }
}
