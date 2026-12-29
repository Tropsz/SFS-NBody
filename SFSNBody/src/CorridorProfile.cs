using System;
using System.Threading;

namespace SFSNBody
{
    // A transverse section of the planned conic, in metres. Both a correction
    // now and the velocity match at the rendezvous must fit the spare budget.
    internal readonly struct CorridorSection
    {
        internal readonly State Center,Join;
        internal readonly Double2 Normal;
        internal readonly double Left,Right;
        private readonly double mu,floor;
        private readonly int sense;

        internal CorridorSection(State center,double end,double gm,double clearance,double reserve)
        {
            this=default;
            Center=center;
            mu=gm;
            floor=clearance;
            double radius=center.R.magnitude,speed=center.V.magnitude;
            if(!(end>center.Time && radius>floor && speed>0 && mu>0 && reserve>0)) return;
            sense=Math.Sign(Transfer.Cross(center.R,center.V));
            if(sense==0) return;
            Normal=new Double2(-center.V.y,center.V.x)/speed;
            // Keep the rejoin on the current arm, before the next encounter.
            // Short arcs also avoid a second revolution in a resonant return.
            double dt=Math.Min((end-center.Time)*0.8,2*radius/speed);
            double date=center.Time+dt;
            if(!(dt>0.01 && date>center.Time) ||
                !new CruiseArc(center,end,gm).At(date,out var target)) return;
            Join=target;
            double nominal=Cost(center);
            if(!GravityField.Finite(nominal) || nominal>reserve) return;
            // Limit the estimate to a local neighbourhood even on unlimited
            // plans. No screen-space minimum can increase this distance.
            double cap=0.06*Math.Min(radius,dt*speed);
            Left=Reach(-1,cap,reserve);
            Right=Reach(1,cap,reserve);
        }

        internal double Cost(State ship)
        {
            if(sense==0 || !(Join.Time>ship.Time) ||
                !Transfer.Lambert(mu,floor,ship.R,Join.R,Join.Time-ship.Time,sense,out var launch,out var arrival))
                return double.PositiveInfinity;
            double total=(launch-ship.V).magnitude+(arrival-Join.V).magnitude;
            return GravityField.Finite(total) ? total : double.PositiveInfinity;
        }

        private double Reach(int side,double cap,double reserve)
        {
            // Search the two sides separately. The inward edge can encounter
            // the atmosphere or terrain well before the outward edge.
            double lo=0,hi=cap;
            for(int i=0;i<20;i++)
            {
                double offset=i==0 ? cap : (lo+hi)*0.5;
                var probe=Center;
                probe.R+=Normal*(side*offset);
                double cost=Cost(probe);
                if(GravityField.Finite(cost) && cost<=reserve)
                {
                    lo=offset;
                    if(i==0) break;
                }
                else hi=offset;
                if(hi-lo<Math.Max(0.005,lo*0.002)) break;
            }
            return lo;
        }
    }

    internal sealed class CorridorProfile
    {
        internal readonly CorridorSection[] Sections;
        internal readonly double Budget;
        internal readonly double Start,End;
        internal readonly double Widest;

        internal static double Spare(MissionPlan mission,double limit)
        {
            if(mission==null || !(limit>0)) return 0;
            double reserved=mission.Committed();
            return GravityField.Finite(reserved) ? Math.Max(0,limit-reserved) : 0;
        }

        // No Unity scene access. The frozen arrays are shared with the
        // dashed line, including incoming guides drawn in reverse order.
        internal CorridorProfile(State[] path,double mu,double floor,double budget,CancellationToken stop=default)
        {
            Budget=budget;
            Sections=new CorridorSection[path.Length];
            Start=Math.Min(path[0].Time,path[path.Length-1].Time);
            End=Math.Max(path[0].Time,path[path.Length-1].Time);
            for(int i=0;i<path.Length;i++)
            {
                if((i&7)==0) stop.ThrowIfCancellationRequested();
                var slice=new CorridorSection(path[i],End,mu,floor,budget);
                Sections[i]=slice;
                Widest=Math.Max(Widest,Math.Max(slice.Left,slice.Right));
            }
        }

        // Nearest segment, not nearest vertex. Check the ship's real velocity
        // and clock before signalling that a correction is affordable.
        internal bool AtShip(State ship,double available,out Double2 a,out Double2 b,out bool affordable)
        {
            a=b=default;
            affordable=false;
            if(!(ship.Time>=Start && ship.Time<End && available>0 && Widest>0)) return false;
            double best=double.PositiveInfinity,weight=0;
            int index=-1;
            for(int i=1;i<Sections.Length;i++)
            {
                var p=Sections[i-1].Center.R;
                var segment=Sections[i].Center.R-p;
                double length2=segment.sqrMagnitude;
                if(!(length2>0)) continue;
                var d=ship.R-p;
                double t=Math.Max(0,Math.Min(1,(d.x*segment.x+d.y*segment.y)/length2));
                double distance=(d-segment*t).sqrMagnitude;
                if(distance>=best) continue;
                index=i;
                best=distance;
                weight=t;
            }
            if(index<1 || best>Widest*Widest) return false;
            var l=Sections[index-1]; var r=Sections[index];
            var center=l.Center.R*(1-weight)+r.Center.R*weight;
            a=center-l.Normal*(l.Left*(1-weight))-r.Normal*(r.Left*weight);
            b=center+l.Normal*(l.Right*(1-weight))+r.Normal*(r.Right*weight);
            var side=b-a;
            if(!(side.sqrMagnitude>0)) return false;
            var error=ship.R-center;
            if(best>((error.x*side.x+error.y*side.y)<0 ? (a-center).sqrMagnitude : (b-center).sqrMagnitude))
                return false;
            double cost=Math.Min(l.Cost(ship),r.Cost(ship));
            affordable=GravityField.Finite(cost) && cost<=available;
            return true;
        }
    }
}
