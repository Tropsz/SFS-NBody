using System;
using System.Threading;
using System.Threading.Tasks;
using SFS.World;
using UnityEngine;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        private BurnProgress guidanceMeter;
        private DepartureAim shot;
        private Task<DepartureAim> aiming;
        private CancellationTokenSource aimStop;
        private EscapeField nominalExit;
        private float nextAim;
        private bool attempted;
        private double lastSolved;
        private void StopGuidance()
        {
            aimStop?.Cancel();
            aimStop?.Dispose();
            aimStop=null;
            aiming=null;
            shot=null;
            guidanceMeter=null;
            attempted=false;
            lastSolved=double.NegativeInfinity;
            nextAim=0;
        }

        // Independent of the panel, selected tab, map camera and map visibility.
        // All Unity objects are read here. Only immutable snapshots and the
        // worker's own copy of planetary motion cross the thread boundary.
        private void PollGuidance(double now)
        {
            var meter=BurnMeter.Active;
            var tracked=BurnMeter.Tracked;
            if(meter==null || !BurnMeter.ActiveLocal || tracked==null || BurnMeter.ActiveSlot!=0 ||
                pending!=null || !Flight.Active || !WorldTime.main.realtimePhysics.Value || meter.WindowBurn ||
                (!meter.Started && Math.Abs(now-meter.Date)>BurnProgress.AutoSeconds))
            {
                if(guidanceMeter!=null) StopGuidance();
                return;
            }
            try
            {
                var e=tracked.Events[0];
                var body=BurnMeter.Origin;
                var ship=MapFrame.Ship;
                if(ship==null || ship.rb2d==null || !ship.rb2d.simulated) return;
                if(guidanceMeter!=meter)
                {
                    StopGuidance();
                    double exit=Math.Sqrt(e.Outgoing*e.Outgoing+2*body.mass/(body.Radius+e.Altitude));
                    if(!EscapeField.Build(new State(e.Time,e.Position(body.Radius),e.Thrust*exit),body.mass,
                        out nominalExit)) return;
                    guidanceMeter=meter;
                }
                I_Physics physics=ship;
                var actual=new State(now,WorldView.ToGlobalPosition(physics.LocalPosition),
                    WorldView.ToGlobalVelocity(physics.LocalVelocity));
                if(!GravityField.Valid(actual.R) || !GravityField.Valid(actual.V)) return;
                if(!meter.Started && now>=e.Time && actual.R.magnitude<3*(body.Radius+e.Altitude))
                    meter.ObserveDeparture(now,actual.V.magnitude,Math.Sqrt(body.mass/actual.R.magnitude));
                if(aiming!=null && aiming.IsCompleted)
                {
                    var done=aiming;
                    aiming=null;
                    var solution=done.GetAwaiter().GetResult();
                    if(solution!=null) shot=solution;
                    attempted=true;
                    nextAim=Time.unscaledTime+0.35f;
                }
                // Until thrust begins, show the target for the scheduled
                // pass. Once firing, continually solve from the real vehicle.
                bool live=meter.Started || Math.Abs(now-e.Time)<0.5;
                if(live)
                {
                    if(shot!=null && shot.Track(actual,out var correction)) meter.Target(correction);
                    else if(nominalExit.At(actual.R,out var v)) meter.Target(v-actual.V);
                }
                if(!meter.Started && !live && shot!=null && !meter.Guided && now<e.Time)
                {
                    double circular=Math.Sqrt(body.mass/(body.Radius+e.Altitude));
                    meter.Target(shot.Velocity-e.Thrust*circular);
                }
                if(aiming!=null || Time.unscaledTime<nextAim ||
                    (attempted && (!meter.Started || now-lastSolved<0.45))) return;
                if(now>e.Time+600 || actual.R.magnitude>3*(body.Radius+e.Altitude)) return;
                var model=new Ephemeris(SFS.Base.planetLoader.planets,body);
                var system=Celestial.Current()?.Fork(model);
                var next=tracked.Events[1];
                string name=BurnMeter.NameAt(1);
                Encounter? last=tracked.Events.Length==3 && tracked.Events[2].Body>0 ?
                    tracked.Events[2] : (Encounter?)null;
                string final=last.HasValue ? BurnMeter.NameAt(2) : null;
                var initial=live || now>=e.Time ? actual :
                    new State(e.Time,e.Position(body.Radius),e.Thrust*Math.Sqrt(body.mass/(body.Radius+e.Altitude)));
                var seed=shot;
                if(aimStop==null) aimStop=new CancellationTokenSource();
                var token=aimStop.Token;
                lastSolved=now;
                aiming=Task.Run(()=>
                {
                    try { return DepartureAim.Solve(model,system,initial,e,next,name,token,seed,last,final); }
                    catch(ArithmeticException) { return null; }
                    catch(OperationCanceledException) { return null; }
                },token);
            }
            catch(Exception error)
            {
                attempted=true;
                nextAim=Time.unscaledTime+2;
                Flight.Report(error);
            }
        }

        internal static Color BurnColor(double fraction)
        {
            float t=(float)Math.Max(0,Math.Min(1,fraction));
            var red=new Color(1f,0.27f,0.24f);
            var gold=new Color(1f,0.81f,0.23f);
            var green=new Color(0.25f,0.95f,0.44f);
            return t<0.5f ? Color.Lerp(red,gold,t*2) : Color.Lerp(gold,green,2*t-1);
        }

        private static string Bearing(Double2 v)=>((Math.Atan2(v.y,v.x)*180/Math.PI+360)%360).ToString("0.0")+"° (+X)";
        private static string GuidanceText(BurnProgress meter)=>meter.WindowBurn ?
            "Δv +"+SpeedText(meter.Applied)+"   •   ~"+SpeedText(meter.Remaining) : "Δv  "+SpeedText(meter.Remaining)+
            (meter.Guided && meter.Remaining>=0.005 ? "   •   "+Bearing(meter.Correction) : "");
    }
}
