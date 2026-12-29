using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;
using static SFSNBody.Words;

namespace SFSNBody
{
    internal sealed class Visit
    {
        internal Planet Body {get; private set;}
        internal Arrival Mode {get; private set;}
        internal Visit(Planet p)=>Replace(p);
        internal Visit(Planet p,Arrival mode) { Mode=mode; Replace(p); }
        internal void Replace(Planet p)
        {
            Body=p;
            if(Mode==Arrival.Land && !p.data.hasTerrain) Mode=Arrival.Orbit;
        }
        internal void Cycle()
        {
            Mode=Mode==Arrival.Flyby ? Arrival.Orbit :
                 Mode==Arrival.Orbit && Body.data.hasTerrain ? Arrival.Land : Arrival.Flyby;
        }
    }

    // A route is independent of map selection and the SFS navigation target.
    internal sealed class VisitOrder
    {
        internal const int Limit=12;
        internal Planet Origin;
        internal readonly List<Visit> Stops=new List<Visit>();
        internal static Planet Primary(Planet p)
        {
            if(ReferenceEquals(p?.parentBody,null)) return null;
            for(int i=0;i<128;i++)
            {
                if(ReferenceEquals(p.parentBody.parentBody,null)) return p;
                p=p.parentBody;
            }
            return null;
        }

        internal bool Valid()
        {
            if(ReferenceEquals(Origin,null) || ReferenceEquals(Origin.parentBody,null) ||
                Stops.Count==0 || Stops.Count>Limit) return false;
            foreach(var visit in Stops)
            {
                var p=visit.Body;
                if(ReferenceEquals(p,null) || !ReferenceEquals(p.parentBody,Origin.parentBody)) return false;
            }
            return true;
        }

        internal bool Move(int index,int delta)
        {
            int next=index+delta;
            if(index<0 || next<0 || index>=Stops.Count || next>=Stops.Count) return false;
            var old=Stops[index];
            Stops[index]=Stops[next];
            Stops[next]=old;
            return true;
        }
    }

    public sealed partial class FlightPanel
    {
        private const int VisitRows=4;
        private const int VisitTop=488,VisitPitch=66;
        internal const double SearchDuration=1000.0*ForecastTime.Year;
        private double customLimit=-1;
        private bool fineTune=true,tuneFailed,autoAssist=true;
        private static int missionVersion;
        private int generation,selectVisit,firstVisit,eventIndex;
        private readonly VisitOrder route=new VisitOrder();
        private bool planning,showPlan,dynamicPlan,lastPlanning,lastShowPlan;
        private double previousClock=double.NaN,parkingKm;
        private string plannerNote,alignmentNote;
        private MissionPlanner optimizer;
        private MissionPlan plan,selectedPlan;
        private MissionOptions options;
        private Task<MissionOptions> computation;
        private int option;
        private bool guide=true;
        private CancellationTokenSource request;
        private MissionPlanner.Progress progressCount;

        internal static void ForgetMission()
        {
            missionVersion++;
            ManeuverGuide.Clear();
            BurnMeter.Clear();
        }

        private void DiscardResult()
        {
            SaveConsumption(true);
            BurnMeter.Clear();
            StopGuidance();
            CancelTune();
            Disarm();
            if(plan!=null && generation==missionVersion) WindowWarp.Cancel();
            tuneFailed=false;
            request?.Cancel();
            request?.Dispose();
            request=null;
            progressCount=null;
            computation=null;
            optimizer=null;
            options=null;
            ManeuverGuide.Clear();
            plan=selectedPlan=null;
            plannerNote=alignmentNote=null;
            showPlan=false;
            syncAt=0;
        }

        private void ResetPlanner()
        {
            SaveConsumption(true);
            nextSave=0;
            if(planning) choosing=false;
            planning=false;
            route.Origin=null;
            missionKey=null;
            savedMission=null;
            customLimit=-1;
            budgetEditing=false;
            route.Stops.Clear();
            firstVisit=0;
            previousClock=double.NaN;
            DiscardResult();
            generation=missionVersion;
        }

        private void PollPlanner(double time)
        {
            if(generation!=missionVersion || time<previousClock) ResetPlanner();
            previousClock=time;
            if((plan!=null || computation!=null || BurnMeter.Tracked!=null) && dynamicPlan!=Celestial.Enabled)
            {
                DiscardResult();
            }
            BurnMeter.FollowPlayer();
            CheckIgnition();
            PollTune(time);
            PollImpulse(time);
            SaveConsumption();
            PollGuidance(time);
            if(computation==null || !computation.IsCompleted) return;
            var task=computation;
            computation=null;
            request.Dispose();
            request=null;
            try
            {
                options=task.GetAwaiter().GetResult();
                if(options==null) plannerNote="Sem rota viável";
                else { showPlan=true; eventIndex=0; viewPage=0; SelectOption(customLimit>=0 ? 3 : options.First); }
            }
            catch(OperationCanceledException) { DiscardResult(); }
            catch(Exception ex) { DiscardResult(); plannerNote="Sem rota viável"; Flight.Report(ex); }
            syncAt=0;
        }

        private static double MinimumKm(Planet p)=>
            FlybyBody.ParkingKm(p.AtmosphereHeightPhysics,p.maxTerrainHeight);

        private void SetDeparture(Planet p)
        {
            route.Origin=p;
            parkingKm=MinimumKm(p);
        }

        private void OpenPlanner()
        {
            ReadMission();
            planning=true;
            editing=choosing=false;
            if(route.Origin==null)
            {
                var ship=MapFrame.Ship;
                var p=ship!=null && ship.location!=null ? VisitOrder.Primary(ship.location.planet.Value) : null;
                if(p!=null) SetDeparture(p);
            }
            showPlan=plan!=null;
            viewPage=0;
            SyncGuide();
            syncAt=0;
        }

        private void ExitPlanner()
        {
            if(showPlan) { showPlan=false; SyncGuide(); }
            else
            {
                if(computation!=null) DiscardResult();
                planning=choosing=false;
            }
            syncAt=0;
        }

        private void ToggleAssist()
        {
            if(computation!=null) return;
            autoAssist=!autoAssist;
            DiscardResult();
        }

        private int VisitMax=>Math.Max(0,route.Stops.Count-VisitRows);
        private void ScrollVisits(int by)
        {
            firstVisit=Math.Max(0,Math.Min(VisitMax,firstVisit+by));
            syncAt=0;
        }

        // A negative slot edits the departure. One beyond the last stop
        // appends a flyby. Consecutive visits use a resonant transfer.
        private void PickPlanet(int slot)
        {
            if(slot>=VisitOrder.Limit || computation!=null) return;
            var loader=SFS.Base.planetLoader;
            if(loader==null || loader.planets==null) return;
            selectVisit=slot;
            systems.Open(loader.planets.Values,null);
            if(bodies.Count>0) bodies.RemoveAt(0); // don't offer the star
            choosing=bodies.Count>0;
            if(!choosing) { plannerNote="Sem rota viável";return; }
            var current=PickedPlanet();
            firstBody=ClampFirst(bodies.IndexOf(current)-VisibleRows/2,bodies.Count);
            syncAt=0;
        }

        private Planet PickedPlanet()=>!planning ? MapFrame.Anchor :
            selectVisit<0 ? route.Origin : selectVisit<route.Stops.Count ? route.Stops[selectVisit].Body : null;

        private void SelectBody(Planet p)
        {
            choosing=false;
            if(!planning) { MapFrame.Select(p);return; }
            DiscardResult();
            if(selectVisit<0) SetDeparture(p);
            else if(selectVisit==route.Stops.Count)
            {
                route.Stops.Add(new Visit(p));
                firstVisit=VisitMax;
            }
            else if(selectVisit<route.Stops.Count) route.Stops[selectVisit].Replace(p);
        }

        private void CycleVisit(int row)
        {
            int i=firstVisit+row;
            if(i<0 || i>=route.Stops.Count || computation!=null) return;
            route.Stops[i].Cycle();
            DiscardResult();
        }

        private void ChangeVisit(int row,int by)
        {
            int i=firstVisit+row;
            if(i<0 || i>=route.Stops.Count || computation!=null) return;
            if(by==0) route.Stops.RemoveAt(i);
            else if(!route.Move(i,by)) return;
            ScrollVisits(by!=0 && (row+by<0 || row+by>=VisitRows) ? by : 0);
            DiscardResult();
        }

        private void Parking(int step)
        {
            var p=route.Origin;
            if(p==null || computation!=null) return;
            double max=p.SOI>p.Radius ? Math.Floor((0.85*p.SOI-p.Radius)/1000) : double.MaxValue;
            parkingKm=Math.Max(MinimumKm(p),Math.Min(max,parkingKm+step));
            DiscardResult();
        }

        private void ClearStops()
        {
            DiscardResult();
            route.Stops.Clear();
            firstVisit=0;
        }

        private void CalculateRoute()
        {
            if(computation!=null) { DiscardResult();return; }
            DiscardResult();
            if(route.Origin==null) { PickPlanet(-1);return; }
            if(route.Stops.Count==0) { PickPlanet(0);return; }
            if(!route.Valid()) { plannerNote="Escolha outro planeta";return; }
            try
            {
                var star=route.Origin.parentBody;
                var snapshot=new FlybyBody[route.Stops.Count+1];
                dynamicPlan=Celestial.Current()!=null;
                for(int i=0;i<snapshot.Length;i++)
                {
                    var p=i==0 ? route.Origin : route.Stops[i-1].Body;
                    var orbit=Celestial.Guide(p.orbit);
                    snapshot[i]=new FlybyBody(p,orbit,p.AtmosphereHeightPhysics);
                }
                var modes=route.Stops.ConvertAll(stop=>stop.Mode).ToArray();
                double now=WorldTime.main.worldTime;
                double range=SearchDuration;
                double avoid=star.Radius+Math.Max(0,star.AtmosphereHeightPhysics);
                var job=new MissionPlanner(snapshot,star.mass,avoid,now,range,parkingKm*1000,modes,fineTune);
                MissionPlanner alternative=null;
                if(autoAssist && modes.Length==1 && modes[0]==Arrival.Flyby)
                {
                    var via=AssistBody(star,snapshot[0],snapshot[1]);
                    if(via.Valid) alternative=new MissionPlanner(new[]{snapshot[0],via,snapshot[1]},
                        star.mass,avoid,now,range,parkingKm*1000,null,fineTune);
                }
                request=new CancellationTokenSource();
                progressCount=job.Counter=new MissionPlanner.Progress();
                if(alternative!=null) alternative.Counter=progressCount;
                var token=request.Token;
                double limit=customLimit;
                computation=Task.Run(()=>MissionOptions.UntilFound(job,token,alternative,limit),token);
            }
            catch(Exception ex) { DiscardResult();plannerNote="Sem rota viável";Flight.Report(ex); }
        }

        private FlybyBody AssistBody(Planet star,FlybyBody from,FlybyBody to)
        {
            FlybyBody best=default;
            double score=0;
            foreach(var p in SFS.Base.planetLoader.planets.Values)
            {
                if(!ReferenceEquals(p.parentBody,star) || !PhysicalBodies.Includes(p) ||
                    p.codeName==from.Name || p.codeName==to.Name) continue;
                var other=new FlybyBody(p,Celestial.Guide(p.orbit),p.AtmosphereHeightPhysics);
                if(!other.Valid || !Between(from,other,to) || other.Mu/other.Minimum<=score) continue;
                best=other; score=other.Mu/other.Minimum;
            }
            return best;
        }

        internal static bool Between(FlybyBody from,FlybyBody via,FlybyBody to)=>
            (via.Axis-from.Axis)*(via.Axis-to.Axis)<0 && Math.Sign(from.Rate)==Math.Sign(via.Rate);

        private bool FitsOption(int i)=>options?.Plans[i]!=null && (customLimit<0 ||
            options.Plans[i].Committed()<=customLimit+1e-9);

        private void SelectOption(int index)
        {
            if(!FitsOption(index) || selectedPlan?.Spent>0) return;
            if(plan!=null) WindowWarp.Cancel();
            if(option!=index || selectedPlan!=plan) eventIndex=0;
            option=index;
            tuneFailed=false;
            alignmentNote=null;
            plan=selectedPlan=options.Plans[index];
            optimizer=options.Solvers[index];
            optimizer.Restrict(customLimit);
            SyncGuide();
        }

        private void ToggleGuide()
        {
            guide=!guide;
            SyncGuide();
        }

        private Planet EventBody()=>BodyOf(selectedPlan.Events[eventIndex].Body);

        private Planet BodyOf(int i)
        {
            return i<0 ? route.Origin.parentBody : i==0 ? route.Origin :
                optimizer.StopCount==route.Stops.Count ? route.Stops[i-1].Body :
                i==1 ? ExtraBody() : route.Stops[0].Body;
        }

        private Planet ExtraBody()
        {
            foreach(var p in SFS.Base.planetLoader.planets.Values)
                if(p.codeName==optimizer.Via) return p;
            return null;
        }

        private void SyncGuide()
        {
            CancelTune();
            if(!showPlan || pending?.Plan!=selectedPlan || pending?.Slot!=eventIndex) Disarm();
            syncAt=0;
            Remember();
            // Back, F8 and the other pages only change what is displayed.
            if(selectedPlan!=null)
                BurnMeter.Select(selectedPlan,eventIndex,Array.ConvertAll(selectedPlan.Events,e=>BodyOf(e.Body)));
            if(guide && showPlan && selectedPlan!=null)
            {
                ManeuverGuide.Select(EventBody(),selectedPlan.Events[eventIndex],plan.Open,
                    eventIndex>0 ? selectedPlan.Events[eventIndex-1].Cruise : default,selectedPlan,CruiseLimit);
                for(int i=eventIndex+1;i<selectedPlan.Events.Length;i++)
                {
                    var next=selectedPlan.Events[i];
                    if(next.Kind==Maneuver.Correction) continue;
                    if(next.Incoming>0) ManeuverGuide.PreviewEncounter(BodyOf(next.Body),next);
                    break;
                }
                if(pending?.Aim!=null) ManeuverGuide.ShowAim(pending.Aim.Required(pending.Parking));
            }
            else ManeuverGuide.Clear();
        }

        private void EventBy(int offset)
        {
            if(plan==null) return;
            eventIndex=(eventIndex+offset+selectedPlan.Events.Length)%selectedPlan.Events.Length;
            SyncGuide();
        }

        private void ShiftLaunch(int direction)
        {
            if(plan==null || selectedPlan.Spent>0) return;
            alignmentNote=null;
            double t=selectedPlan.Departure+direction*(plan.Close-plan.Open)/10;
            t=Math.Max(plan.Open,Math.Min(plan.Close,t));
            var candidate=optimizer.AtLaunch(t);
            if(candidate!=null) { selectedPlan=candidate;eventIndex=0; SyncGuide(); }
        }

        // Re-evaluate for the player's actual launch instant. Pin that instant
        // so the remaining encounter dates do not slide forwards each frame.
        private void LaunchNow()
        {
            if(plan==null || selectedPlan.Spent>0) return;
            alignmentNote=null;
            if(!ReferenceEquals(plan,selectedPlan)) { selectedPlan=plan;eventIndex=0; SyncGuide();return; }
            double now=WorldTime.main.worldTime;
            if(now<plan.Open || now>plan.Close) return;
            var candidate=optimizer.AtLaunch(now);
            if(candidate!=null) { selectedPlan=candidate;eventIndex=0; SyncGuide(); }
        }

        private static string Countdown(double date,double time)
        {
            double delta=date-time;
            if(Math.Abs(delta)<0.5) return T("Agora");
            if(Math.Abs(delta)>9e11) return (delta<0 ? "−" : "+")+FlightSpan(Math.Abs(delta));
            var d=TimeSpan.FromSeconds(Math.Round(Math.Abs(delta)));
            int days=d.Days<730 ? d.Days : d.Days%365;
            return (delta<0 ? "−" : "+")+(d.Days<730 ? "" : (d.Days/365)+" "+T("Anos")+" ")+
                (days==0 ? "" : days+"d ")+
                $"{d.Hours:00}:{d.Minutes:00}:{d.Seconds:00}";
        }

        private string RouteStatus()
        {
            if(computation!=null) return T("Calculando…")+"   "+(progressCount==null ? 0 : Interlocked.Read(ref progressCount.Trials)).ToString("N0")+
                (progressCount?.Rounds>1 ? "   ·   #"+progressCount.Rounds : "");
            if(plannerNote!=null) return T(plannerNote);
            if(route.Origin==null) return T("Escolher astro");
            if(route.Stops.Count==0) return T("Adicionar planeta");
            if(!route.Valid()) return T("Escolha outro planeta");
            return T("Após a partida")+"    •    "+(customLimit>=0 ? LimitCaption() : "100   /   500 m/s   /   "+T("Sem limite"));
        }

        private string WindowText(double now)=>Countdown(plan.Open,now)+"   /   "+Countdown(plan.Close,now);
        private static string ModeName(Arrival mode)=>
            T(mode==Arrival.Land ? "Pouso" : mode==Arrival.Orbit ? "Órbita" : "Sobrevoo");

        private string OptionName(int i)=>i==3 ? (customLimit<0 ? T("Personalizado") : "≤ "+LimitText(customLimit)) :
            i==2 ? T("Sem limite") : "≤ "+MissionOptions.Limit(i)+" m/s";

        private string EventTitle()
        {
            var e=selectedPlan.Events[eventIndex];
            return ManeuverGuide.ActionName(e.Kind)+"   •   "+Words.Name(EventBody());
        }

        private string EventDetails(int line,double now)
        {
            var e=selectedPlan.Events[eventIndex];
            if(line==0) return Countdown(e.Time,now)+"   •   "+ManeuverGuide.Direction(e);
            if(e.Kind==Maneuver.Correction)
                return line==1 ? $"Δv   {e.Burn:0.00####} m/s" :
                    line==2 ? $"X   {e.Correction.x:+0.00####;-0.00####;0}     Y   {e.Correction.y:+0.00####;-0.00####;0} m/s" : ManeuverGuide.Direction(e);
            if(line==1) return $"Δv   {e.Burn:+0.00;-0.00;0.00} m/s     •     h   {e.Altitude/1000:0.##} km";
            if(line==2)
            {
                if(e.Kind==Maneuver.Touchdown || e.Kind==Maneuver.Liftoff || e.Kind==Maneuver.Descent ||
                    e.Kind==Maneuver.Circularize) return T("Estimativa")+"   •   "+T("Vácuo");
                string a=e.Incoming>0 ? $"V in   {e.Incoming:0.0} m/s" : "";
                return a+(a!="" && e.Outgoing>0 ? "   /   " : "")+(e.Outgoing>0 ? $"V out   {e.Outgoing:0.0} m/s" : "");
            }
            return T(e.Sense>0 ? "Anti-horário" : "Sentido horário")+$"   •   {e.Angle:0.0}°  (+X)";
        }
    }
}
