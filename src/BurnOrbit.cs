using System;
using UnityEngine;

namespace SFSNBody
{
    // The local curve is the conic tangent to the planned burn. The
    // planet-centred and star-centred curves are separate map guides.
    internal static class BurnOrbit
    {
        internal const int Segments=256;

        internal static Vector3[] Approach(Encounter e,double mu,double radius,double soi,State[] samples=null)
        {
            if(!(e.Incoming>0) || (e.Kind!=Maneuver.Flyby && e.Kind!=Maneuver.Capture)) return null;
            e.Kind=Maneuver.Flyby;
            e.Sense=-e.Sense;
            e.Outgoing=e.Incoming;
            var curve=Local(e,mu,radius,soi,samples);
            if(samples!=null && curve!=null)
            {
                // Geometry is drawn from periapsis outwards, but the
                // incoming ship travels along it in the other direction.
                for(int i=0;i<=Segments;i++)
                {
                    samples[i].V=-samples[i].V;
                    samples[i].Time=e.Time-(samples[i].Time-e.Time);
                }
            }
            return curve;
        }

        internal static Vector3[] Local(Encounter e,double mu,double radius,double soi,State[] samples=null)
        {
            if(e.Kind==Maneuver.Touchdown || e.Kind==Maneuver.Correction || e.Sense==0 ||
                !(mu>0 && radius>0)) return null;
            double r=radius+e.Altitude;
            double eccentricity=0,angle=2*Math.PI;
            switch(e.Kind)
            {
                case Maneuver.Departure:
                case Maneuver.Flyby:
                    double v=e.Outgoing>0 ? e.Outgoing : e.Incoming;
                    eccentricity=1+r*v*v/mu;
                    double limit=soi>r && GravityField.Finite(soi) ? soi : 50*r;
                    angle=Math.Acos(Math.Max(-1,Math.Min(1,(r*(1+eccentricity)/limit-1)/eccentricity)));
                    break;
                case Maneuver.Descent:
                    eccentricity=(radius-r)/(radius+r);
                    angle=Math.PI;
                    break;
                case Maneuver.Liftoff:
                    double a=1/(2/r-e.Burn*e.Burn/mu);
                    if(!(a>=r)) return null;
                    eccentricity=1-r/a;
                    angle=Math.PI;
                    break;
            }
            const int count=Segments;
            var points=new Vector3[count+1];
            var n=e.Radial;
            double p=r*(1+eccentricity);
            double seconds=0,previousAngle=0,previousRadius=r;
            double momentum=Math.Sqrt(mu*p);
            for(int i=0;i<=count;i++)
            {
                double u=i/(double)count;
                if(eccentricity>=1) u=1-(1-u)*(1-u);
                double theta=e.Sense*angle*u,c=Math.Cos(theta),s=Math.Sin(theta);
                double rho=r*(1+eccentricity)/(1+eccentricity*c)/1000;
                if(!(rho>0 && rho<1e30)) return null;
                points[i]=new Vector3((float)(rho*(n.x*c-n.y*s)),(float)(rho*(n.x*s+n.y*c)),0);
                if(samples!=null)
                {
                    // Integrate dt/dθ = r²/|h| along the very same points as
                    // the dashed guide, including the parabolic limit.
                    double meters=rho*1000;
                    double mid=p/(1+eccentricity*Math.Cos((previousAngle+theta)*0.5));
                    seconds+=Math.Abs(theta-previousAngle)*(previousRadius*previousRadius+4*mid*mid+meters*meters)/(6*momentum);
                    var tangent=new Double2(-n.y,n.x);
                    samples[i]=new State(e.Time+seconds,(n*c+tangent*s)*meters,
                        (tangent*(eccentricity+c)-n*s)*(e.Sense*mu/momentum));
                    previousRadius=meters;
                    previousAngle=theta;
                }
            }
            return points;
        }

        internal static Vector3[] TransferPath(CruiseArc arc,State[] samples=null)
        {
            if(!arc.Valid) return null;
            const int count=Segments;
            var points=new Vector3[count+1];
            for(int i=0;i<=count;i++)
            {
                double u=(1-Math.Cos(Math.PI*i/count))*0.5;
                double t=i==count ? arc.End : arc.Start.Time+u*(arc.End-arc.Start.Time);
                if(!arc.At(t,out var sample)) return null;
                points[i]=sample.R/1000;
                if(samples!=null) samples[i]=sample;
            }
            return points;
        }

        internal static bool ShowCommand(double now,double eventTime,bool measuring,bool executed)=>
            !executed && (now<=eventTime+120 || measuring);
    }
}
