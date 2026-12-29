using System;
using System.Threading;
using System.Threading.Tasks;
using SFS.World;
using SFS.World.Maps;
using static SFSNBody.Words;

namespace SFSNBody
{
    internal sealed class WindowWarp : TimewarpTo.Warp_Point
    {
        internal static bool Destination(double now,double open,int minutes,out double finish)
        {
            finish=open-60.0*minutes;
            return (minutes==1 || minutes==5) && GravityField.Finite(finish-now) && finish>now;
        }

        internal static bool Running=>Map.manager!=null && Map.manager.timewarpTo!=null &&
            Map.manager.timewarpTo.warp is WindowWarp;

        internal static void Cancel()
        {
            if(Running && WorldTime.main!=null) WorldTime.main.StopTimewarp(false);
        }

        internal static void Start(double open,int minutes)
        {
            if(Running) { Cancel();return; }
            if(WorldTime.main!=null && Destination(WorldTime.main.worldTime,open,minutes,out var finish))
                StartAt(finish);
        }

        internal static void StartAt(double finish)
        {
            var clock=WorldTime.main;
            var rocket=MapFrame.Ship;
            if(clock==null || rocket==null || rocket.location==null || Map.manager==null ||
                Map.manager.timewarpTo==null || !GravityField.Finite(finish) || finish<=clock.worldTime) return;
            var control=Map.manager.timewarpTo;
            if(control.warp!=null || !WorldTime.CanTimewarp(true,false,out _)) return;
            var point=new WindowWarp { startTime=clock.worldTime,endTime=finish,
                planet=rocket.location.planet.Value,target=rocket.mapPlayer };
            double duration=finish-clock.worldTime;
            double speed=Math.Min(WorldTime.MaxTimewarpSpeed,Math.Max(2,duration/(2+Math.Log(1+duration)/Math.Log(10))));
            // SFS checks terrain, ship changes and user cancellation, then
            // clamps the clock to Warp_Point.endTime before the mod integrates.
            clock.SetState(speed,false,false);
            control.warp=point;
            control.Unselect();
        }
    }

    public sealed partial class FlightPanel
    {
        private void WarpToWindow(int minutes)
        {
            if(plan==null) return;
            try { WindowWarp.Start(plan.Open,minutes); }
            catch(Exception ex) { Flight.Report(ex); }
            syncAt=0;
        }

        private sealed class CourseJob
        {
            internal MissionPlan Source;
            internal Rocket Ship;
            internal double Spent,Date;
            internal readonly CancellationTokenSource Stop=new CancellationTokenSource();
            internal Task<MissionPlanner.Course> Search;
        }
        private CourseJob tuning;
        private double limitMiss=double.NaN;
        private double CruiseLimit=>customLimit<0 ? optimizer.Budget : Math.Min(optimizer.Budget,customLimit);
        private string TuneCaption()=>tuning!=null ? T("Cancelar")+"  •  Δv" :
            GravityField.Finite(limitMiss) ? T("Limite")+"  "+LimitText(CruiseLimit) :
            T(tuneFailed ? "Sem rota viável" : "Corrigir curso");

        private void CancelTune()
        {
            var job=tuning;
            tuning=null;
            if(job!=null)
            {
                job.Stop.Cancel();
                job.Stop.Dispose();
            }
            limitMiss=double.NaN;
            tuneFailed=false;
            syncAt=0;
        }

        // SFS changes the ship's local origin during an encounter. The
        // correction vector is inertial, and the target is star-relative.
        private static bool InStarFrame(ref State state,SFS.WorldBase.Planet local,SFS.WorldBase.Planet star)
        {
            for(int i=0;i<128 && local!=null;i++)
            {
                if(ReferenceEquals(local,star)) return true;
                if(local.parentBody==null) return false;
                var origin=local.orbit.GetLocation(state.Time);
                state.R+=origin.position;
                state.V+=origin.velocity;
                local=local.parentBody;
            }
            return false;
        }

        private void RefineFlight()
        {
            if(tuning!=null) { CancelTune(); return; }
            if(WorldTime.main==null || pending!=null) return;
            double now=WorldTime.main.worldTime;
            if(!CanRefine(now)) return;
            CancelTune();
            try
            {
                var ship=MapFrame.Ship;
                var current=new State(now,ship.location.position.Value,ship.location.velocity.Value);
                var star=route.Origin.parentBody;
                if(!InStarFrame(ref current,ship.location.planet.Value,star)) return;
                var model=new Ephemeris(SFS.Base.planetLoader.planets,star);
                var system=Celestial.Current()?.Fork(model);
                var solver=optimizer;
                double limit=CruiseLimit;
                var job=tuning=new CourseJob{Ship=ship,Source=selectedPlan,Spent=selectedPlan.Spent,Date=now};
                var copy=selectedPlan.Snapshot();
                var token=job.Stop.Token;
                job.Search=Task.Run(()=>solver.Correct(copy,current,model,system,limit,token),token);
            }
            catch(Exception ex) { CancelTune(); tuneFailed=true; Flight.Report(ex); }
        }

        private void PollTune(double now)
        {
            var job=tuning;
            if(job==null) return;
            if(job.Source!=selectedPlan || job.Ship==null || !ReferenceEquals(job.Ship,MapFrame.Ship) ||
                job.Spent!=selectedPlan.Spent || now>=job.Date+59 || pending!=null || !showPlan)
            { CancelTune(); tuneFailed=true; return; }
            if(!job.Search.IsCompleted) return;
            tuning=null;
            job.Stop.Dispose();
            syncAt=0;
            try
            {
                var candidate=job.Search.GetAwaiter().GetResult();
                if(candidate.Plan==null || candidate.Plan.Committed()>CruiseLimit+1e-9)
                {
                    tuneFailed=true;
                    if(candidate.Cost>CruiseLimit) limitMiss=candidate.Cost;
                    return;
                }
                selectedPlan=candidate.Plan;
                eventIndex=candidate.First;
                viewPage=0;
                guide=true;
                SyncGuide();
            }
            catch(OperationCanceledException) { }
            catch(Exception ex) { tuneFailed=true; Flight.Report(ex); }
        }

        private bool CanRefine(double now)
        {
            if(tuning!=null) return true;
            if(!fineTune || MissionPlanner.NextStop(selectedPlan,now)<0) return false;
            var r=MapFrame.Ship;
            if(r==null || r.location==null) return false;
            var home=r.location.planet.Value;
            // Don't replace the departure button while still in parking orbit.
            return home!=null && (home!=route.Origin || now>selectedPlan.Departure+180 &&
                r.location.velocity.Value.sqrMagnitude>2*home.mass/r.location.position.Value.magnitude);
        }

        private void ToggleTuning()
        {
            if(computation!=null) return;
            fineTune=!fineTune;
            DiscardResult();
        }

        internal static string WindowSpan(double seconds)=>
            seconds<10 ? seconds.ToString("0.000")+" s" : Prediction.Span(seconds);

        private string ClosingText(double now)
        {
            if(now>plan.Close) return T("Janela encerrada");
            if(now<plan.Open) return T("Duração")+"   "+WindowSpan(plan.Close-plan.Open);
            return T("Fecha em")+"   "+WindowSpan(plan.Close-now);
        }
    }
}
