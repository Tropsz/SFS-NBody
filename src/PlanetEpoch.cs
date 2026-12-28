using System;
using System.Collections.Generic;
using SFS.World;
using SFS.WorldBase;

namespace SFSNBody
{
    internal readonly partial struct FlybyBody
    {
        internal FlybyBody(FlybyBody other,double elapsed)
        {
            this=other;
            phase-=elapsed;
        }

        // Dynamic systems are seeded from the same frozen osculating
        // elements that the planner used, at the newly selected phase.
        internal void Apply(ref Ephemeris.Body b)
        {
            b.Axis=Axis; b.Ecc=ecc; b.Rate=Rate; b.PhaseTime=phase;
            b.Cos=c; b.Sin=s; b.Minor=minor;
        }
    }

    internal sealed partial class MissionPlan
    {
        internal void Shift(double elapsed)
        {
            Open-=elapsed;
            Close-=elapsed;
            for(int i=0;i<Events.Length;i++)
            {
                Events[i].Time-=elapsed;
                var arc=Events[i].Cruise;
                if(!arc.Valid) continue;
                var state=arc.Start;
                state.Time-=elapsed;
                Events[i].Cruise=new CruiseArc(state,arc.End-elapsed,arc.Mu);
            }
        }
    }

    internal sealed partial class MissionPlanner
    {
        internal void AlignPlanets(Ephemeris model)
        {
            for(int i=1;i<model.Bodies.Length;i++)
            {
                if(model.Bodies[i].Parent!=0) continue;
                foreach(var p in route)
                    if(p.Name==model.Bodies[i].Name) { p.Apply(ref model.Bodies[i]);break; }
            }
        }

        internal void Shift(double elapsed)
        {
            epoch-=elapsed;
            for(int i=0;i<n;i++) route[i]=new FlybyBody(route[i],elapsed);
            nominal.Shift(elapsed);
            if(Flexible) PrepareCorrections(nominal);
        }
    }

    internal sealed partial class MissionOptions
    {
        internal void Shift(double elapsed,MissionPlan selected)
        {
            if(elapsed==0) return;
            foreach(var solver in Solvers) solver?.Shift(elapsed);
            if(selected!=null && Array.IndexOf(Plans,selected)<0) selected.Shift(elapsed);
        }
    }

    // Session-only phase change. Keep each planet's original epoch so
    // repeated jumps and undo never accumulate error in the stock orbits.
    // Planet-relative rocket states, satellites, saves and clock stay intact.
    internal static class PlanetEpoch
    {
        private static readonly Dictionary<Orbit,double> original=new Dictionary<Orbit,double>();
        internal static double Offset {get;private set;}
        internal static double AppliedAt {get;private set;}

        internal static void Set(IEnumerable<Planet> planets,Planet star,double offset,double now,double? appliedAt=null)
        {
            if(!GravityField.Finite(offset+now)) throw new ArgumentException("Invalid date");
            if(offset==0) { Clear();return; }
            foreach(var p in planets)
            {
                if(!ReferenceEquals(p.parentBody,star) || p.orbit==null || !PhysicalBodies.Includes(p)) continue;
                var o=p.orbit;
                if(!original.ContainsKey(o)) original.Add(o,o.periapsisPassageTime);
            }
            if(original.Count==0) throw new InvalidOperationException("No planets to position");
            foreach(var entry in original)
            {
                entry.Key.periapsisPassageTime=entry.Value-offset;
                // Orbit caches the last query by time alone. Evict the
                // previous position even when jumping while paused.
                entry.Key.GetLocation(now+1);
                entry.Key.GetLocation(now);
            }
            Offset=offset;
            AppliedAt=appliedAt??now;
        }

        internal static void Clear()
        {
            foreach(var entry in original)
            {
                entry.Key.periapsisPassageTime=entry.Value;
                entry.Key.GetLocation(entry.Value);
                entry.Key.GetLocation(entry.Value+1);
            }
            original.Clear();
            Offset=0;
            AppliedAt=0;
        }
    }

    public sealed partial class FlightPanel
    {
        private void PlacePlanets(int minutes)
        {
            if(options==null || WorldTime.main==null || SFS.Base.planetLoader==null) return;
            double now=WorldTime.main.worldTime;
            double elapsed=-PlanetEpoch.Offset;
            if(minutes!=0)
            {
                if(!WindowWarp.Destination(now,plan.Open,minutes,out double target)) return;
                elapsed=target-now;
            }
            if(elapsed!=0) SetPlanetOffset(PlanetEpoch.Offset+elapsed,null);
        }

        private void SetPlanetOffset(double offset,double? resumeAt)
        {
            Disarm();
            double now=WorldTime.main.worldTime;
            bool moving=Celestial.Enabled;
            double before=PlanetEpoch.Offset,oldDate=PlanetEpoch.AppliedAt,elapsed=offset-before;
            var planets=SFS.Base.planetLoader.planets;
            var star=route.Origin.parentBody;
            bool changed=false;
            try
            {
                if(!WorldTime.main.realtimePhysics.Value) WorldTime.main.StopTimewarp(false);
                Celestial.Reset();
                PlanetEpoch.Set(planets.Values,star,offset,now,resumeAt);
                options.Shift(elapsed,selectedPlan);
                changed=true;
                if(moving) Celestial.Toggle(offset==0 ? null : optimizer);
                if(moving && !Celestial.Enabled) throw new InvalidOperationException("Dynamic reset");
                alignmentNote=null;
                if(!resumeAt.HasValue) eventIndex=0;
            }
            catch(Exception e)
            {
                Celestial.Reset();
                PlanetEpoch.Set(planets.Values,star,before,now,oldDate);
                if(changed) options.Shift(-elapsed,selectedPlan);
                if(moving) Celestial.Toggle();
                Flight.Report(e);
            }
            OrbitalMap.ClearForecast();
            OrbitalFlight.Reset();
            BurnMeter.ForgetDates();
            SyncGuide();
        }
    }
}
