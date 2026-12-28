using System;
using System.Threading;
using System.Threading.Tasks;
using SFS.World;
using UnityEngine;
using static SFSNBody.Words;

namespace SFSNBody
{
    internal sealed class ScheduledImpulse
    {
        internal MissionPlan Plan;
        internal int Slot;
        internal Rocket Ship;
        internal SFS.Parts.Part[] Parts;
        internal BurnProgress Meter;
        internal Task<DepartureAim> Solution;
        internal DepartureAim Aim;
        internal State Parking;
        internal CancellationTokenSource Stop;
        internal bool Warp;
        internal bool Partial;
        internal double Date=>Partial ? Parking.Time : Plan.Events[Slot].Time;

        internal bool SameShip()
        {
            if(Ship==null || !ReferenceEquals(Ship,MapFrame.Ship)) return false;
            var current=Ship.partHolder.GetArray();
            if(ReferenceEquals(Parts,current)) return true;
            if(current.Length!=Parts.Length) return false;
            for(int i=0;i<current.Length;i++)
                if(!ReferenceEquals(Parts[i],current[i])) return false;
            Parts=current;
            return true;
        }

        internal static bool Supported(Encounter e)=>!e.Coasting && Math.Abs(e.Burn)>0 &&
            e.Kind!=Maneuver.Touchdown && e.Kind!=Maneuver.Liftoff;

        // No catch-up burns after a warp/rewind. Require the expected incoming
        // state as well as the right clock reading and reference body.
        internal static bool Validate(Encounter e,State ship,double mu,double radius)
        {
            double dt=ship.Time-e.Time;
            if(!(dt>=0 && dt<=0.4) || !Supported(e) || !GravityField.Valid(ship.R) ||
                !GravityField.Valid(ship.V) || ship.R.magnitude<=radius) return false;
            var r=e.Position(radius);
            Double2 before;
            if(e.Kind==Maneuver.Correction) before=e.Cruise.Start.V-e.Correction;
            else
            {
                double speed=e.Kind==Maneuver.Departure ? Math.Sqrt(mu/r.magnitude) :
                    e.Kind==Maneuver.Circularize ? Math.Sqrt(mu/r.magnitude)-e.Burn :
                    Math.Sqrt(e.Incoming*e.Incoming+2*mu/r.magnitude);
                before=new Double2(-e.Radial.y,e.Radial.x)*(e.Sense*speed);
            }
            double dr=(ship.R-r-before*dt).magnitude;
            double dv=(ship.V-before+r*(mu*dt/Math.Pow(r.magnitude,3))).magnitude;
            if(e.Kind==Maneuver.Correction) return dr<2000 && dv<Math.Min(0.1,Math.Max(0.005,e.Burn*0.02));
            return dr<Math.Min(100000,Math.Max(10,0.0025*r.magnitude)) &&
                dv<Math.Max(0.5,0.01*before.magnitude);
        }
    }

    public sealed partial class FlightPanel
    {
        private ScheduledImpulse pending;
        private MissionPlan estimatedOnly;
        private string impulseNote;

        private void Disarm(string note=null)
        {
            var old=pending;
            pending=null;
            estimatedOnly=null;
            ManeuverGuide.ClearAim();
            impulseNote=note;
            syncAt=0;
            if(old==null) return;
            old.Stop?.Cancel();
            old.Stop?.Dispose();
            if(old.Warp) WindowWarp.Cancel();
        }

        private bool CanFinish(BurnProgress meter,double now)=>eventIndex==0 && meter!=null &&
            meter.Started && !meter.Executed && meter.Guided && meter.Remaining>=0.005 &&
            meter.Remaining<=meter.Goal && Math.Abs(now-meter.Date)<=BurnProgress.AutoSeconds &&
            BurnMeter.ActiveLocal && meter==guidanceMeter && shot!=null && Math.Abs(now-shot.Date)<4;

        private string ImpulseCaption()=>pending==null && BurnMeter.Current?.Started==true ?
            T("Completar queima") : pending==null ? T("Armar impulso")+
            (estimatedOnly!=null ? "   •   "+T("Estimativa") : "") :
            T("Cancelar")+"   •   "+T(pending.Solution!=null ? "Calculando…" : "Impulso armado");

        private void ToggleImpulse()
        {
            if(pending!=null) { Disarm();return; }
            try { ArmImpulse(); }
            catch(Exception ex) { Disarm("Sem alinhamento"); Flight.Report(ex); }
        }

        private void ArmImpulse()
        {
            if(tuning!=null) return;
            var ship=MapFrame.Ship;
            var world=WorldTime.main;
            var m=BurnMeter.Current;
            syncAt=0;
            impulseNote="Sem alinhamento";
            if(selectedPlan==null || !BurnMeter.Local || !Flight.Active || m==null ||
                m.Executed || ship==null || world==null) return;
            double now=world.worldTime;
            bool partial=CanFinish(m,now);
            if(m.Started && !partial) return;
            if(!world.realtimePhysics.Value || ship.rb2d==null || !ship.rb2d.simulated)
            { impulseNote="1×"; return; }
            if(BurnMeter.Powered(ship,Time.unscaledTime)) { impulseNote="Zere a potência";return; }
            var active=selectedPlan;
            bool estimate=estimatedOnly==active;
            State parking=default;
            if(partial)
            {
                if(!m.Guided || m.Remaining<0.005) return;
                // Predict just the five-second coast to the new burn. Never
                // re-apply the original departure to a partly accelerated ship.
                I_Physics physics=ship;
                parking=new State(now,WorldView.ToGlobalPosition(physics.LocalPosition),
                    WorldView.ToGlobalVelocity(physics.LocalVelocity));
                var copy=new Ephemeris(SFS.Base.planetLoader.planets,route.Origin);
                var sim=new Propagator(copy,Celestial.Current()?.Fork(copy));
                if(!sim.Advance(ref parking,now+5,128)) return;
            }
            else if(eventIndex==0)
            {
                if(!MapFrame.Open) { impulseNote="Abra o mapa para prever";return; }
                if(now>=plan.Close) { impulseNote="Janela encerrada";return; }
                var path=OrbitalMap.LaunchForecast(route.Origin,now);
                if(path==null || path.Times.Count<2) return;
                if(path.Times[path.Times.Count-1]<plan.Open) { impulseNote="Previsão curta";return; }
                // Prefer the selected date if the player aligned explicitly.
                double target=alignmentNote!=null && alignmentNote.StartsWith("Δr") ?
                    active.Departure : Math.Max(now+8,plan.Open);
                active=optimizer.Align(path,now+3,plan,target,out _,true);
                if(active==null || !path.Expected(active.Departure,out var r,out var v)) return;
                parking=new State(active.Departure,r,v);
            }
            var ev=active.Events[eventIndex];
            if(!ScheduledImpulse.Supported(ev) || (!partial && ev.Time<=now)) return;
            if(!active.CanSpend(eventIndex,Math.Abs(ev.Burn),CruiseLimit))
            { impulseNote="Limite"; return; }
            string error=ImpulseFuel.Prepare(ship,partial ? m.Remaining : Math.Abs(ev.Burn),out _);
            if(error!=null) { impulseNote=error;return; }
            var action=new ScheduledImpulse {Ship=ship,Plan=active,Slot=eventIndex,Parking=parking,Partial=partial,
                Parts=ship.partHolder.GetArray()};
            if(eventIndex==0)
            {
                selectedPlan=active;
                alignmentNote=null;
                guide=true;
                SyncGuide();
                if(!estimate || partial)
                {
                    var model=new Ephemeris(SFS.Base.planetLoader.planets,route.Origin);
                    var system=Celestial.Current()?.Fork(model);
                    var next=active.Events[1];
                    string name=next.Body<0 ? route.Origin.parentBody.codeName : optimizer.BodyName(next.Body);
                    Encounter? last=active.Events.Length==3 && active.Events[2].Body>0 ? active.Events[2] : (Encounter?)null;
                    string final=last.HasValue ? optimizer.BodyName(last.Value.Body) : null;
                    action.Stop=new CancellationTokenSource();
                    var token=action.Stop.Token;
                    var seed=partial ? shot : null;
                    action.Solution=Task.Run(()=>DepartureAim.Solve(model,system,parking,ev,next,name,token,seed,last,final),token);
                }
            }
            action.Meter=BurnMeter.Current;
            impulseNote=null;
            pending=action;
        }

        private void WarpImpulse()
        {
            if(pending==null || pending.Solution!=null) return;
            try
            {
                if(pending.Warp && WindowWarp.Running) WindowWarp.Cancel();
                else if(!WindowWarp.Running) WindowWarp.StartAt(pending.Date-5);
                pending.Warp=WindowWarp.Running;
            }
            catch(Exception ex) { Disarm("Sem alinhamento");Flight.Report(ex); }
            syncAt=0;
        }

        private void PollImpulse(double now)
        {
            var p=pending;
            if(p==null) return;
            try
            {
                if(p.Plan!=selectedPlan || p.Slot!=eventIndex || !Flight.Active || !BurnMeter.Local ||
                    !p.SameShip() || p.Meter!=BurnMeter.Current || p.Meter.Executed || (p.Meter.Started && !p.Partial) ||
                    BurnMeter.Powered(p.Ship,Time.unscaledTime)) { Disarm("Cancelado");return; }
                if(p.Solution!=null)
                {
                    if(!p.Solution.IsCompleted)
                    {
                        if(now>=p.Date) Disarm("Fora do horário");
                        return;
                    }
                    try { p.Aim=p.Solution.GetAwaiter().GetResult(); }
                    catch(ArithmeticException) { p.Aim=null; }
                    p.Solution=null;
                    if(p.Aim==null)
                    {
                        // Never downgrade an armed numerical burn silently.
                        Disarm("Sem alinhamento");
                        if(!p.Partial) estimatedOnly=p.Plan;
                        return;
                    }
                    ManeuverGuide.ShowAim(p.Aim.Required(p.Parking));
                    syncAt=0;
                }
                if(now<p.Date) return;
                var ship=p.Ship;
                if(!WorldTime.main.realtimePhysics.Value || now-p.Date>0.4 || ship.rb2d==null ||
                    !ship.rb2d.simulated) { Disarm("Fora do horário");return; }
                I_Physics physics=ship;
                var state=new State(now,WorldView.ToGlobalPosition(physics.LocalPosition),
                    WorldView.ToGlobalVelocity(physics.LocalVelocity));
                var body=EventBody();
                var ev=p.Plan.Events[p.Slot];
                var local=ship.location.planet.Value;
                var original=state;
                if(local==null || state.R.magnitude<=local.Radius+local.AtmosphereHeightPhysics ||
                    (ev.Kind==Maneuver.Correction && !InStarFrame(ref state,local,body)))
                { Disarm("Sem alinhamento");return; }
                bool valid=p.Partial ? p.Aim!=null && (state.R-p.Parking.R-p.Parking.V*(now-p.Date)).magnitude<100 &&
                    (state.V-p.Parking.V).magnitude<8 : ScheduledImpulse.Validate(ev,state,body.mass,body.Radius);
                if(!valid ||
                    state.R.magnitude<=body.Radius+body.AtmosphereHeightPhysics)
                { Disarm("Sem alinhamento");return; }
                Double2 impulse=p.Aim!=null ? p.Aim.Required(state) : ev.Thrust*Math.Abs(ev.Burn);
                if(p.Partial && !p.Aim.Track(state,out impulse)) { Disarm("Sem alinhamento");return; }
                if(!GravityField.Valid(impulse) || !(impulse.magnitude>0) ||
                    (p.Partial ? impulse.magnitude>Math.Min(p.Meter.Goal,p.Meter.Remaining*1.10+0.05) :
                    (impulse-ev.Thrust*Math.Abs(ev.Burn)).magnitude>Math.Abs(ev.Burn)*0.05))
                { Disarm("Sem alinhamento");return; }
                if(!p.Plan.CanSpend(p.Slot,impulse.magnitude,CruiseLimit))
                { Disarm("Limite"); return; }
                string error=ImpulseFuel.Prepare(ship,impulse.magnitude,out var fuel);
                if(error!=null) { Disarm(error);return; }
                Disarm();
                fuel.Apply(ship,original.V+impulse);
                p.Plan.Charge(p.Slot,impulse.magnitude);
                p.Meter.Finish(impulse.magnitude);
                OrbitalMap.ClearForecast();
                OrbitalFlight.Reset();
            }
            catch(Exception ex) { Disarm("Cancelado");Flight.Report(ex); }
        }
    }
}
