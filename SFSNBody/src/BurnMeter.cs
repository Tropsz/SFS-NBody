using System;
using System.Runtime.CompilerServices;
using SFS.Parts.Modules;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    // Integrate the signed impulse along the planned, inertial thrust axis.
    // Keep the unclipped result so simultaneous engines can cancel and so
    // overshooting the target can be corrected with a reverse impulse.
    internal sealed class BurnProgress
    {
        internal const double AutoSeconds=120;
        internal readonly double Date;
        private readonly double open,close;
        internal bool InWindow(double time)=>close>open && time>=open && time<=close;
        internal bool WindowBurn {get;private set;}
        internal State? Ignition;
        private Double2 impulseSum;
        private Double2 measuredAxis;
        private readonly int turn;
        internal double Goal {get;private set;}
        internal bool Executed {get;private set;}
        internal readonly Double2 Axis;
        private readonly bool vectorBurn;
        private Double2 residual;
        internal double Delivered {get; private set;}
        internal double Applied {get;private set;}
        internal bool Guided {get;private set;}
        internal Double2 Correction {get;private set;}
        private bool reset;
        internal double Remaining=>Guided ? Correction.magnitude : Math.Max(0,Goal-Delivered);
        internal double Excess=>Guided ? 0 : Math.Max(0,Delivered-Goal);
        internal double Fraction=>Goal>0 ? Math.Max(0,Math.Min(1,1-Remaining/Goal)) : 0;
        internal void ObserveDeparture(double now,double speed,double circular)
        {
            if(!reset && !Started && !Executed && Ready(now) && now>=Date && now-Date<=AutoSeconds && speed>circular+Goal*0.1 &&
                speed<circular+Goal*1.25) Started=true;
        }
        internal void Target(Double2 vector)
        {
            if(Executed || !(Goal>0) || !GravityField.Valid(vector)) return;
            Guided=true;
            Correction=vector;
        }
        internal bool Started {get; private set;}
        internal bool Manual {get; private set;}
        private double last=double.NegativeInfinity;

        internal BurnProgress(Encounter e,MissionPlan launch=null)
        {
            Date=e.Time;
            if(launch!=null && e.Kind==Maneuver.Departure && launch.Open<=Date && Date<=launch.Close)
            {
                open=launch.Open;
                close=launch.Close;
            }
            Goal=e.Coasting ? 0 : Math.Abs(e.Burn);
            measuredAxis=Axis=e.Thrust;
            turn=e.Sense*Math.Sign(e.Burn);
            vectorBurn=e.Kind==Maneuver.Correction;
            residual=e.Correction;
        }

        internal bool Recent(double time)=>time>=last && time-last<=AutoSeconds;
        internal bool Ready(double time)=>!Executed && Goal>0 && (Manual ||
            (close>open ? InWindow(time) && (!Started || Remaining>0.000001) : Math.Abs(time-Date)<=AutoSeconds) ||
            Recent(time));

        internal bool Visible(double time)=>Started || Manual || Math.Abs(time-Date)<=AutoSeconds;

        internal void Toggle(double time)
        {
            if(Executed || Goal<=0) return;
            reset=true;
            if(Started && !Ready(time)) { Manual=true; return; }
            Manual=!Started && !Manual;
            Delivered=Applied=0;
            residual=Axis*Goal;
            Guided=false;
            WindowBurn=false;
            Ignition=null;
            impulseSum=default;
            measuredAxis=Axis;
            last=double.NegativeInfinity;
            Started=false;
        }

        internal void Finish(double actual)
        {
            if(Executed || !(actual>0 && GravityField.Finite(actual))) return;
            Started=Executed=true;
            Guided=false;
            Manual=false;
            Goal=Delivered=Applied=actual;
        }

        // Transfer the first physics ticks when the launch instant changes
        // the direction and cost of a feasible departure.
        internal void ContinueFrom(BurnProgress source)
        {
            impulseSum=source.impulseSum;
            Applied=source.Applied;
            Delivered=impulseSum.x*Axis.x+impulseSum.y*Axis.y;
            last=source.last;
            Started=true;
        }

        internal void Record(double time,double fx,double fy,double mass,double dt,State? state=null)
        {
            if(!(mass>0 && dt>0) || !Ready(time)) return;
            var delta=new Double2(fx,fy)*(dt/mass);
            if(!GravityField.Valid(delta)) return;
            bool shifted=!Started && InWindow(time) && Math.Abs(time-Date)>AutoSeconds;
            // For an early/late prograde burn the local tangent can be very
            // different from the direction at the nominal launch instant.
            if(shifted && state.HasValue && state.Value.R.sqrMagnitude>0)
            {
                var r=state.Value.R.normalized;
                measuredAxis=new Double2(-r.y,r.x)*turn;
            }
            double impulse=delta.x*measuredAxis.x+delta.y*measuredAxis.y;
            if(delta.sqrMagnitude<1e-20 || (Math.Abs(impulse)<1e-10 && !Guided && !vectorBurn && !InWindow(time)) ||
                !GravityField.Finite(Delivered+impulse)) return;
            if(vectorBurn)
            {
                residual-=new Double2(fx,fy)*(dt/mass);
                Target(residual);
            }
            if(shifted) { WindowBurn=true; Ignition=state; Guided=false; }
            Applied+=delta.magnitude;
            impulseSum+=delta;
            Delivered+=impulse;
            Started=true;
            last=time;
            Manual=false;
        }
    }

    internal static class BurnMeter
    {
        // The ship and plan are independent keys. Browsing another stage
        // keeps the accumulated impulse for each of the other stages.
        internal sealed class Log
        {
            private sealed class Meters
            {
                internal readonly BurnProgress[] Slots;
                internal int Last=-1;
                internal Meters(int count)=>Slots=new BurnProgress[count];
            }
            private readonly ConditionalWeakTable<Rocket,Meters> entries=new ConditionalWeakTable<Rocket,Meters>();
            private readonly Encounter[] events;
            private readonly MissionPlan mission;
            internal Log(MissionPlan plan) { mission=plan; events=plan.Events; }
            private Meters Get(Rocket rocket)
            {
                if(!entries.TryGetValue(rocket,out var values)) entries.Add(rocket,values=new Meters(events.Length));
                return values;
            }
            private BurnProgress For(Meters data,int slot)=>
                data.Slots[slot]??(data.Slots[slot]=new BurnProgress(events[slot],slot==0 ? mission : null));
            internal BurnProgress For(Rocket rocket,int slot)=>For(Get(rocket),slot);

            internal int Active(Rocket rocket,int selected,double time,Planet[] hosts=null,Planet local=null)
            {
                var data=Get(rocket);
                int best=-1,rank=-1;
                double distance=double.PositiveInfinity;
                void Consider(int slot)
                {
                    if(slot<0 || slot==best || (hosts!=null && events[slot].Kind!=Maneuver.Correction &&
                        !ReferenceEquals(hosts[slot],local))) return;
                    var meter=For(data,slot);
                    if(!meter.Ready(time)) return;
                    bool distant=slot==0 && Math.Abs(meter.Date-time)>BurnProgress.AutoSeconds;
                    int score=meter.Manual ? 4 : distant && !meter.Recent(time) ? 1 :
                        meter.Started && meter.Remaining>0.000001 ? 3 : meter.Started ? 0 : 2;
                    double dt=Math.Abs(meter.Date-time);
                    if(score<rank || score==rank && dt>=distance) return;
                    best=slot;
                    rank=score;
                    distance=dt;
                }
                // Events are chronological. A manual or still-burning stage
                // can extend beyond the normal two-minute search interval.
                Consider(selected);
                Consider(data.Last);
                // The launch window can start days before the nominal burn.
                // Check stage zero even when the player is inspecting a flyby.
                if(selected!=0 && data.Last!=0 && time>=mission.Open && time<=mission.Close)
                    Consider(0);
                int lo=0,hi=events.Length;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(events[mid].Time<time-BurnProgress.AutoSeconds) lo=mid+1;
                    else hi=mid;
                }
                for(int i=lo;i<events.Length && events[i].Time<=time+BurnProgress.AutoSeconds;i++)
                    if(i!=selected && i!=data.Last) Consider(i);
                data.Last=best;
                return best;
            }
        }

        private static ConditionalWeakTable<MissionPlan,Log> history=new ConditionalWeakTable<MissionPlan,Log>();
        internal static void ForgetDates()
        {
            Clear();
            history=new ConditionalWeakTable<MissionPlan,Log>();
        }
        private static Rocket ship;
        private static Planet body;
        private static Planet[] bodies;
        internal static MissionPlan Tracked {get;private set;}
        internal static Planet Origin=>bodies?[0];
        internal static string NameAt(int slot)=>bodies[slot].codeName;
        private static Log log;
        private static int index;
        internal static int ActiveSlot {get;private set;}=-1;
        internal static BurnProgress Active {get;private set;}
        internal static BurnProgress Current {get; private set;}
        private static Rigidbody2D firing;
        private static float firingUntil;
        internal static bool Powered(Rocket rocket,float clock)=>
            clock<firingUntil && !ReferenceEquals(firing,null) && ReferenceEquals(rocket.rb2d,firing);

        internal static void Select(MissionPlan plan,int slot,Planet[] planets)
        {
            if(plan==null) { Clear(); return; }
            log=history.GetValue(plan,p=>new Log(p));
            Tracked=plan;
            bodies=planets;
            body=planets[slot];
            index=slot;
            ship=null;
            Current=null;
            FollowPlayer();
        }

        internal static void FollowPlayer()
        {
            if(log==null) return;
            var player=MapFrame.Ship;
            if(!ReferenceEquals(ship,player))
            {
                ship=player;
                Current=ship==null ? null : log.For(ship,index);
            }
            ActiveSlot=ship==null || ship.location==null || WorldTime.main==null ? -1 :
                log.Active(ship,index,WorldTime.main.worldTime,bodies,ship.location.planet.Value);
            Active=ActiveSlot<0 ? null : log.For(ship,ActiveSlot);
        }

        internal static void Clear()
        {
            log=null;
            Tracked=null;
            ship=null;
            body=null;
            bodies=null;
            Active=null;
            ActiveSlot=-1;
            Current=null;
        }

        internal static bool Local=>Current!=null && ship!=null && ship.location!=null &&
            (Tracked.Events[index].Kind==Maneuver.Correction || ReferenceEquals(body,ship.location.planet.Value));
        internal static bool ActiveLocal=>Active!=null && ship!=null && ship.location!=null &&
            (Tracked.Events[ActiveSlot].Kind==Maneuver.Correction || ReferenceEquals(bodies[ActiveSlot],ship.location.planet.Value));

        // These patches only read the change in accumulated force across
        // one propulsion module. Gravity kicks, drag, and changes of SOI
        // never enter the sum. The original FixedUpdate is unmodified.
        public struct Sample
        {
            internal BurnProgress Meter;
            internal Rigidbody2D Rigid;
            internal Vector2 Before;
            internal double Time;
            internal MissionPlan Account;
            internal int Slot;
        }

        private static Sample Before(Rocket rocket,Rigidbody2D rb)
        {
            if(ReferenceEquals(rocket,null) || !ReferenceEquals(MapFrame.Ship,rocket)) return default;
            var world=WorldTime.main;
            if(world==null || !world.realtimePhysics.Value || rb==null || !ReferenceEquals(rocket.rb2d,rb) ||
                !rb.simulated) return default;
            double now=world.worldTime;
            // FixedUpdate can cross the opening before the panel's next Update.
            if(Tracked!=null && now>=Tracked.Open && now<=Tracked.Close &&
                (!ReferenceEquals(ship,rocket) || !ActiveLocal || !Active.Ready(now)))
                FollowPlayer();
            var meter=ReferenceEquals(ship,rocket) && ActiveLocal && Active.Ready(now) ? Active : null;
            var account=ReferenceEquals(ship,rocket) && Tracked!=null && now>=Tracked.Departure &&
                now<=Tracked.Events[Tracked.Events.Length-1].Time+BurnProgress.AutoSeconds ? Tracked : null;
            if(meter==null && account==null && !MapFrame.Open) return default;
            return new Sample { Meter=meter,Rigid=rb,Before=rb.totalForce,Time=now,
                Account=account,Slot=meter==null ? -1 : ActiveSlot };
        }

        public static void Engine(EngineModule __instance,out Sample __state)
        {
            __state=default;
            if(Current==null && !MapFrame.Open) return;
            try { __state=Before(__instance.Rocket,__instance.Rb2d); }
            catch(Exception ex) { Flight.Report(ex); }
        }

        public static void Rcs(RcsModule __instance,out Sample __state)
        {
            __state=default;
            if(Current==null && !MapFrame.Open) return;
            try
            {
                var rocket=__instance.Rocket;
                if(rocket!=null) __state=Before(rocket,rocket.rb2d);
            }
            catch(Exception ex) { Flight.Report(ex); }
        }

        public static void After(Sample __state)
        {
            if(ReferenceEquals(__state.Rigid,null)) return;
            try
            {
                var rb=__state.Rigid;
                if(rb==null) return;
                Vector2 f=rb.totalForce-__state.Before;
                if(f.x==0 && f.y==0) return;
                firing=rb;
                firingUntil=Time.unscaledTime+0.12f;
                if(__state.Meter!=null && ReferenceEquals(Active,__state.Meter))
                {
                    State? shipState=null;
                    if(ActiveSlot==0 && !Active.Started && Active.InWindow(__state.Time) &&
                        Math.Abs(__state.Time-Active.Date)>BurnProgress.AutoSeconds && ship!=null && ship.location!=null)
                        shipState=new State(__state.Time,ship.location.position.Value,ship.location.velocity.Value);
                    __state.Meter.Record(__state.Time,f.x,f.y,rb.mass,Time.fixedDeltaTime,shipState);
                }
                if(__state.Account!=null && __state.Account==Tracked && __state.Slot!=0 && rb.mass>0)
                {
                    double paid=(double)f.magnitude*Time.fixedDeltaTime/rb.mass;
                    if(!GravityField.Finite(paid)) return;
                    Tracked.Charge(__state.Slot,paid);
                }
            }
            catch(Exception ex) { Flight.Report(ex); }
        }
    }
}
