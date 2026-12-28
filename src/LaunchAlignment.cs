using System;
using SFS.World;
using SFS.WorldBase;
using static SFSNBody.Words;

namespace SFSNBody
{
    internal sealed partial class MissionPlanner
    {
        internal const double PositionTolerance=0.0025,VelocityTolerance=0.01;

        internal bool Aligned(Encounter burn,Double2 position,Double2 velocity,out double miss)
        {
            var parking=stops[0];
            miss=(position-burn.Position(route[0].Radius)).magnitude;
            return miss<PositionTolerance*parking.Radius &&
                (velocity-burn.Thrust*parking.Circular).magnitude<VelocityTolerance*parking.Circular;
        }

        internal MissionPlan LaunchAtState(MissionPlan window,State ship)
        {
            if(!(ship.Time>=window.Open && ship.Time<=window.Close)) return null;
            var flight=AtLaunch(ship.Time);
            return flight!=null && flight.Committed()<=Budget+1e-9 &&
                Aligned(flight.Events[0],ship.R,ship.V,out _) ? flight : null;
        }

        // Expected() always returns raw states in the integration frame,
        // including while the user is viewing the plot in a rotating frame.
        private double Phase(Prediction path,double time)
        {
            if(!path.Expected(time,out var r,out _)) return double.NaN;
            var result=AtLaunch(time);
            if(result==null) return double.NaN;
            double angle=result.Events[0].Angle*Math.PI/180;
            return sense*(Math.Cos(angle)*r.y-Math.Sin(angle)*r.x);
        }

        // Check the departure geometry for each candidate, including the
        // optional course correction, then validate altitude and heading.
        internal MissionPlan Align(Prediction path,double now,MissionPlan window,double preferred,out double miss,
            bool preferDirect=false)
        {
            miss=double.PositiveInfinity;
            if(path==null || path.Times.Count<2) return null;
            var parking=stops[0];
            double period=2*Math.PI/parking.Omega;
            double left=Math.Max(Math.Max(now,window.Open),path.Times[0]);
            double right=Math.Min(window.Close,path.Times[path.Times.Count-1]);
            if(!(right>left)) return null;
            double target=Math.Max(left,Math.Min(preferred,right));
            left=Math.Max(left,target-1.25*period);
            right=Math.Min(right,target+1.25*period);
            double start=left,phase=Phase(path,start);
            MissionPlan nearest=null;
            for(int i=1;i<=48;i++)
            {
                double end=i==48 ? right : left+(right-left)*i/48;
                double next=Phase(path,end);
                if(phase<=0 && next>=0)
                {
                    double a=start,b=end;
                    for(int j=0;j<32 && b-a>0.00001;j++)
                    {
                        double t=(a+b)*0.5;
                        if(Phase(path,t)<0) a=t; else b=t;
                    }
                    double at=(a+b)*0.5;
                    if(path.Expected(at,out var r,out var v))
                    {
                        var candidate=AtLaunch(at);
                        if(candidate!=null)
                        {
                            var burn=candidate.Events[0];
                            bool direct=candidate.Events[1].Kind!=Maneuver.Correction;
                            bool oldDirect=nearest!=null && nearest.Events[1].Kind!=Maneuver.Correction;
                            bool better=nearest==null || (preferDirect && direct!=oldDirect ? direct :
                                Math.Abs(at-target)<Math.Abs(nearest.Departure-target));
                            if(better && Aligned(burn,r,v,out double distance))
                            {
                                nearest=candidate;
                                miss=distance;
                            }
                        }
                    }
                }
                start=end;
                phase=next;
            }
            return nearest;
        }
    }

    internal static partial class OrbitalMap
    {
        internal static Prediction LaunchForecast(Planet planet,double now)
        {
            if(!HasPath() || wasPowered || !ReferenceEquals(planet,numericalOrigin) ||
                !ReferenceEquals(planet,pilot.location.planet.Value)) return null;
            var ship=new State(now,pilot.location.position.Value,pilot.location.velocity.Value);
            return prediction.Matches(ship,0.05) ? prediction : null;
        }
    }

    public sealed partial class FlightPanel
    {
        // Only re-time a manual departure when the ship actually meets the
        // parking constraints. Never substitute a route on an unrelated burn.
        private void CheckIgnition()
        {
            var m=BurnMeter.Active;
            if(m==null || BurnMeter.ActiveSlot!=0 || !m.Ignition.HasValue) return;
            var state=m.Ignition.Value;
            m.Ignition=null;
            if(selectedPlan==null || selectedPlan!=BurnMeter.Tracked || selectedPlan.Spent>0 ||
                pending!=null || tuning!=null || optimizer==null || !showPlan || !Flight.Active) return;
            var aligned=optimizer.LaunchAtState(plan,state);
            if(aligned==null) { alignmentNote="Sem alinhamento"; return; }
            selectedPlan=aligned;
            eventIndex=0;
            alignmentNote=null;
            SyncGuide();
            BurnMeter.Current?.ContinueFrom(m);
        }

        private void AlignDeparture()
        {
            if(plan==null || WorldTime.main==null) return;
            double now=WorldTime.main.worldTime;
            alignmentNote="Sem alinhamento";
            if(!MapFrame.Open) { alignmentNote="Abra o mapa para prever"; return; }
            if(now>plan.Close) { alignmentNote="Janela encerrada"; return; }
            var path=OrbitalMap.LaunchForecast(route.Origin,now);
            if(path==null || path.Times.Count<2) return;
            if(path.Times[path.Times.Count-1]<plan.Open) { alignmentNote="Previsão curta"; return; }
            var aligned=optimizer.Align(path,now,plan,selectedPlan.Departure,out double distance);
            if(aligned==null) return;
            selectedPlan=aligned;
            eventIndex=0;
            guide=true;
            alignmentNote="Δr  ~ "+Prediction.Distance(distance);
            SyncGuide();
        }
    }
}
