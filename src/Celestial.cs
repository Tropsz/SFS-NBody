using System;
using System.Collections.Generic;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    // Only the main thread owns the live system. The original planet orbits,
    // planet data files and SFS save format stay intact.
    internal static class Celestial
    {
        private static MutualSystem live;
        private static WorldTime clock;
        private static Dictionary<string,Planet> planets;
        private static readonly Dictionary<Orbit,int> slots=new Dictionary<Orbit,int>();
        private static Planet[] objects;
        private static Orbit[] elements;
        private static bool advancing;
        private static WarpTrack track;
        internal static bool Enabled=>live!=null;
        internal static string RailsNames=>live?.RailsNames;
        internal static bool Faulted;

        internal static void Reset()
        {
            live=null;
            planets=null;
            clock=null;
            advancing=false;
            track=null;
            objects=null;
            elements=null;
            slots.Clear();
            Faulted=false;
        }

        private static void Fail(Exception error)
        {
            Reset();
            Faulted=true;
            OrbitalFlight.Reset();
            OrbitalMap.ClearForecast();
            Flight.Report(error);
        }

        internal static void Toggle()
        {
            Toggle(null);
        }

        internal static void Toggle(MissionPlanner seed)
        {
            if (!Flight.Active || WorldTime.main==null || SFS.Base.planetLoader==null) return;
            if (!WorldTime.main.realtimePhysics.Value) WorldTime.main.StopTimewarp(false);
            bool enable=!Enabled;
            Reset();
            OrbitalMap.ClearForecast();
            OrbitalFlight.Reset();
            if (!enable) return;
            try
            {
                clock=WorldTime.main;
                planets=SFS.Base.planetLoader.planets;
                Planet root=null;
                var byName=new Dictionary<string,Planet>();
                foreach(var p in planets.Values)
                {
                    if (!PhysicalBodies.Includes(p)) continue;
                    byName.Add(p.codeName,p);
                    if (p.parentBody==null) root=p;
                }
                if (root==null) throw new InvalidOperationException("Missing star");
                var model=new Ephemeris(planets,root);
                seed?.AlignPlanets(model);
                objects=new Planet[model.Bodies.Length];
                elements=new Orbit[objects.Length];
                for(int i=0;i<objects.Length;i++)
                {
                    var p=objects[i]=byName[model.Bodies[i].Name];
                    if (i!=0) slots.Add(p.orbit,i);
                }
                live=new MutualSystem(model,clock.worldTime);
                Debug.Log("[SFSNBody] Dynamic bodies: "+objects.Length+" / "+model.LoadedCount+
                    " (SFS-managed objects: "+(model.LoadedCount-objects.Length)+")");
            }
            catch(Exception e) { Fail(e); }
        }

        private static bool Sync()
        {
            if (!Enabled) return false;
            try
            {
                if (!Flight.Active || clock==null || clock!=WorldTime.main || SFS.Base.planetLoader==null ||
                    !ReferenceEquals(planets,SFS.Base.planetLoader.planets) || clock.worldTime<live.Time)
                {
                    Reset();
                    OrbitalFlight.Reset();
                    OrbitalMap.ClearForecast();
                    return false;
                }
                if (advancing || live.Time==clock.worldTime) return true;
                bool record=!clock.realtimePhysics.Value && MapFrame.Ship!=null;
                if (record && track==null) track=new WarpTrack();
                track?.Clear();
                int held=live.RailsCount;
                live.Advance(clock.worldTime,record ? track : null);
                if (held!=live.RailsCount)
                {
                    Debug.LogWarning("[SFSNBody] Local contact. SFS satellite paths restored for "+live.RailsNames);
                    OrbitalMap.ClearForecast();
                }
                Array.Clear(elements,0,elements.Length);
                return true;
            }
            catch(Exception e) { Fail(e); return false; }
        }

        // WorldTime briefly assigns a provisional time before clamping to a
        // warp target. Integrate only after SFS has chosen the final time.
        public static void BeginTick()
        {
            advancing=Enabled;
            try { OrbitalFlight.BeginTick(); }
            catch (Exception error) { Flight.Report(error); }
        }
        public static void Tick() { advancing=false; if (Enabled) Sync(); }
        internal static MutualSystem Current()=>Sync() ? live : null;
        internal static WarpTrack History(double from,double to)=>
            Sync() && track!=null && track.Covers(from,to) ? track : null;

        private static Location Local(int i)
        {
            int parent=live.Model.Bodies[i].Parent;
            return new Location(live.Time,objects[parent],live.R[i]-live.R[parent],live.V[i]-live.V[parent]);
        }

        // Flight, SOI crossings and position-dependent rendering read the
        // current integrated state. Stock queries at arbitrary other times
        // use a local osculating ellipse, never advance the actual clock.
        public static bool LocationAt(Orbit __instance,double __0,ref Location __result)
        {
            if (!Enabled || !slots.TryGetValue(__instance,out int i) || !Sync() || StockSatellite(i)) return true;
            try
            {
                if (__0==live.Time) __result=Local(i);
                else
                {
                    var orbit=Osculating(i);
                    if (orbit==null) return true;
                    __result=orbit.GetLocation(__0);
                }
                return false;
            }
            catch(Exception e) { Flight.Report(e); return true; }
        }

        public static bool SolarPosition(Planet __instance,double __0,ref Double2 __result)
        {
            if (!Enabled || !Sync() || __0!=live.Time || __instance.orbit==null ||
                !slots.TryGetValue(__instance.orbit,out int i)) return true;
            __result=live.R[i]-live.R[0];
            return false;
        }

        private static Orbit Osculating(int i)
        {
            if (elements[i]!=null) return elements[i];
            var o=new Orbit(Local(i),true,false);
            if (!(o.ecc<1 && o.sma>0 && o.meanMotion>0 && GravityField.Finite(o.meanMotion))) return null;
            return elements[i]=o;
        }

        private static bool StockSatellite(int i)=>live.OnRails(i) && live.Model.Bodies[i].Parent>0;

        internal static Orbit Guide(Orbit original)
        {
            if (!Enabled || original==null || !slots.TryGetValue(original,out int i) || !Sync() ||
                StockSatellite(i)) return original;
            return Osculating(i) ?? original;
        }
    }
}
