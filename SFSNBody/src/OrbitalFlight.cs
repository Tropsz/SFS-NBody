using System;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;
using Sim = SFS.World.Physics;

namespace SFSNBody
{
    internal static class OrbitalFlight
    {
        private static Sim subject;
        private static Planet origin;
        private static Trajectory last;
        private static Propagator solver;
        private static CoastTimeline coast;
        private static Planet coastOrigin;
        private static State delivered;
        private static double epoch;
        private static Trajectory tickPath;
        private static double tickStart;
        private static int waiting, lastFrame;
        internal static string Mode = "SFS";

        internal static void Reset()
        {
            subject=null;
            origin=null;
            last=null;
            tickPath=null;
            solver=null;
            coast=null;
            coastOrigin=null;
            delivered=default;
            waiting=0;
            lastFrame=-1;
            Mode="SFS";
        }

        private static bool Controlled(Sim physics)
        {
            return Flight.Active && WorldTime.main!=null && PlayerController.main!=null &&
                PlayerController.main.player.Value is Rocket r && ReferenceEquals(r.physics,physics);
        }

        // Never continue through a burn, stock takeover, change of ship,
        // rewind or trajectory edit. Compare with the SFS round-trip state,
        // not the unrounded numerical solution from which it was made.
        internal static CoastTimeline ReadCoast(Sim sim,Planet body,State observed,out Planet frame)
        {
            frame=body;
            if (coast==null || !ReferenceEquals(sim,subject) || sim.PhysicsMode || !ReferenceEquals(body,origin) ||
                !ReferenceEquals(sim.trajectory,last) || !CoastTimeline.SameState(delivered,observed))
                return null;
            frame=coastOrigin;
            return coast;
        }

        // The very first rails frame already advances world time. Keep the
        // path from the start of that tick so we never guess across a burn,
        // a save load or a stock path transition.
        internal static void BeginTick()
        {
            tickPath=null;
            if (!Flight.Active || WorldTime.main==null || WorldTime.main.realtimePhysics.Value ||
                PlayerController.main==null || !(PlayerController.main.player.Value is Rocket rocket)) return;
            var sim=rocket.physics;
            if (sim==null || sim.PhysicsMode) return;
            tickStart=WorldTime.main.worldTime;
            tickPath=sim.trajectory;
        }

        private static bool Inside(Planet body, Double2 point)
        {
            if (body.IsOutsideSOI(point)) return false;
            if (body.satellites!=null)
                foreach (Planet child in body.satellites)
                    if (PhysicalBodies.Includes(child) && child.IsInsideSOI(point)) return false;
            return true;
        }

        // Cross a stock boundary only as a change of coordinates. Using
        // the conic for an entire warp tick can miss hours of lunar gravity.
        internal static bool Recenter(ref Planet home,ref State state)
        {
            for (int depth=0;depth<32;depth++)
            {
                if (!ReferenceEquals(home.parentBody,null) && home.IsOutsideSOI(state.R))
                {
                    var parent=home.orbit.GetLocation(state.Time);
                    state.R+=parent.position;
                    state.V+=parent.velocity;
                    home=home.parentBody;
                    continue;
                }
                Planet next=null;
                if (home.satellites!=null)
                    foreach(var child in home.satellites)
                    {
                        if (!(child.SOI>0) || !PhysicalBodies.Includes(child)) continue;
                        var offset=child.orbit.GetLocation(state.Time);
                        var relative=state.R-offset.position;
                        if (relative.sqrMagnitude>=child.SOI*child.SOI) continue;
                        state.R=relative;
                        state.V-=offset.velocity;
                        next=child;
                        break;
                    }
                if (ReferenceEquals(next,null)) return GravityField.Valid(state.R) && GravityField.Valid(state.V);
                home=next;
            }
            return false;
        }

        // SFS disables the rigidbody for a change of reference. When the loader
        // remains loaded it need not emit another change event. Wait for the new
        // view and trajectory to agree before returning control to the rigidbody.
        internal static bool Ready(bool realtime,bool loaded,bool sameFrame,bool inside,int frames)
            => realtime && loaded && sameFrame && inside && frames>=2;

        public static void AfterUpdate(Sim __instance)
        {
            try
            {
                if (!Controlled(__instance)) return;
                var sim=__instance;
                if (sim.PhysicsMode || !WorldTime.main.realtimePhysics.Value)
                {
                    waiting=0;
                    if (sim.PhysicsMode) { last=null; coast=null; }
                    return;
                }
                if (lastFrame==Time.frameCount) return;
                lastFrame=Time.frameCount;
                Planet home=sim.location.planet.Value;
                var view=WorldView.main==null ? null : WorldView.main.ViewLocation;
                if (sim.trajectory==null || sim.loader==null || !sim.loader.Loaded || home==null ||
                    view==null || !ReferenceEquals(view.planet,home) || !Inside(home,sim.location.position.Value))
                { waiting=0; return; }
                if (!ReferenceEquals(subject,sim) || !ReferenceEquals(origin,home))
                { subject=sim; origin=home; waiting=0; solver=null; last=null; }
                if (!Ready(WorldTime.main.realtimePhysics.Value,sim.loader.Loaded,
                    ReferenceEquals(home,view.planet),true,++waiting)) return;
                var candidate=sim.trajectory.GetLocation(WorldTime.main.worldTime);
                if (candidate==null || !ReferenceEquals(candidate.planet,home) ||
                    !GravityField.Valid(candidate.position) || !GravityField.Valid(candidate.velocity)) return;
                sim.PhysicsMode=true;
                waiting=0;
                last=null;
                Debug.Log("[SFSNBody] Física retomada em "+home.codeName);
            }
            catch (Exception error) { Flight.Report(error); }
        }

        // Update the osculating trajectory before SFS reads it. Leave the original
        // update in charge of terrain, encounters, loading and timewarp events.
        public static void BeforeUpdate(Sim __instance)
        {
            try
            {
                if (!Controlled(__instance)) return;
                Sim sim=__instance;
                if (sim.PhysicsMode || WorldTime.main.realtimePhysics.Value)
                { last=null; coast=null; return; }
                Mode="SFS";
                var path=sim.trajectory;
                if (path==null || path.paths.Count==0 || !(path.paths[0] is Orbit))
                { last=null; coast=null; return; }
                double now=WorldTime.main.worldTime;
                Planet home=sim.location.planet.Value;
                if (!ReferenceEquals(subject,sim) || !ReferenceEquals(origin,home) ||
                    !ReferenceEquals(last,path) || now<epoch)
                {
                    subject=sim; origin=home; last=path; epoch=now; solver=null; coast=null;
                    if (!ReferenceEquals(path,tickPath) || !(tickStart<now)) return;
                    epoch=tickStart;
                }
                double from=epoch;
                epoch=now;
                if (now<=from || !PhysicalBodies.Includes(home) || SFS.Base.planetLoader==null) return;
                // Publish the new node only after the replacement trajectory
                // has passed the original SFS validity and atmosphere checks.
                var current=coast;
                coast=null;
                if (now>=path.GetPathEndTime() && ReferenceEquals(path.paths[0].NextPlanet,null)) return;
                var start=path.GetLocation(from);
                if (start==null || !ReferenceEquals(home,start.planet)) return;
                var state=new State(from,start.position,start.velocity);
                var track=Celestial.History(from,now);
                if (Celestial.Enabled && track==null) return;
                if (track!=null || !CoastTimeline.SameState(state,delivered)) current=null;
                if (current==null && (solver==null || !ReferenceEquals(solver.Track,track)))
                {
                    var model=solver?.Model ?? new Ephemeris(SFS.Base.planetLoader.planets,home);
                    solver=new Propagator(model,null,track);
                }
                if (current==null && track==null)
                {
                    current=new CoastTimeline(solver,state);
                    coastOrigin=home;
                }
                if (current!=null)
                {
                    if (current.Advance(now,out bool exhausted))
                    {
                        state=current.Current;
                        home=coastOrigin;
                    }
                    else
                    {
                        if (!exhausted) return;
                        current=null;
                        if (solver==null) solver=new Propagator(new Ephemeris(SFS.Base.planetLoader.planets,home));
                    }
                }
                if (current==null && !solver.AdvanceWarp(ref state,now)) return;
                if (!Recenter(ref home,ref state)
                    || state.R.magnitude<=home.Radius+home.AtmosphereHeightPhysics) return;
                var replacement=Trajectory.CreateTrajectory(new Location(now,home,state.R,state.V));
                if (replacement.paths.Count==0 || !(replacement.paths[0] is Orbit)) return;
                var check=replacement.GetLocation(now);
                if (!ReferenceEquals(check.planet,home) || !GravityField.Valid(check.position) ||
                    !GravityField.Valid(check.velocity) || (check.position-state.R).magnitude>Math.Max(0.25,state.R.magnitude*1e-8)
                    || (check.velocity-state.V).magnitude>0.05) return;
                sim.trajectory=last=replacement;
                delivered=new State(now,check.position,check.velocity);
                coast=current;
                if (!ReferenceEquals(origin,home)) { origin=home; solver=null; }
                Mode="N-Body";
            }
            catch (Exception error) { last=null; coast=null; Flight.Report(error); }
        }
    }
}
