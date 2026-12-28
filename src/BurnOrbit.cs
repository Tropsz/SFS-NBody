using System;
using UnityEngine;

namespace SFSNBody
{
    // The local curve is the conic tangent to the planned burn. The
    // planet-centred and star-centred curves are separate map guides.
    internal static class BurnOrbit
    {
        internal static Vector3[] Approach(Encounter e,double mu,double radius,double soi)
        {
            if(!(e.Incoming>0) || (e.Kind!=Maneuver.Flyby && e.Kind!=Maneuver.Capture)) return null;
            e.Kind=Maneuver.Flyby;
            e.Sense=-e.Sense;
            e.Outgoing=e.Incoming;
            return Local(e,mu,radius,soi);
        }

        internal static Vector3[] Local(Encounter e,double mu,double radius,double soi)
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
            const int count=256;
            var points=new Vector3[count+1];
            var n=e.Radial;
            for(int i=0;i<=count;i++)
            {
                double u=i/(double)count;
                if(eccentricity>=1) u=1-(1-u)*(1-u);
                double theta=e.Sense*angle*u,c=Math.Cos(theta),s=Math.Sin(theta);
                double rho=r*(1+eccentricity)/(1+eccentricity*c)/1000;
                if(!(rho>0 && rho<1e30)) return null;
                points[i]=new Vector3((float)(rho*(n.x*c-n.y*s)),(float)(rho*(n.x*s+n.y*c)),0);
            }
            return points;
        }

        internal static Vector3[] TransferPath(CruiseArc arc)
        {
            if(!arc.Valid) return null;
            const int count=256;
            var points=new Vector3[count+1];
            for(int i=0;i<=count;i++)
            {
                double u=(1-Math.Cos(Math.PI*i/count))*0.5;
                double t=i==count ? arc.End : arc.Start.Time+u*(arc.End-arc.Start.Time);
                if(!arc.At(t,out var sample)) return null;
                points[i]=sample.R/1000;
            }
            return points;
        }

        internal static bool ShowCommand(double now,double eventTime,bool measuring,bool executed)=>
            !executed && (now<=eventTime+120 || measuring);
    }
}
