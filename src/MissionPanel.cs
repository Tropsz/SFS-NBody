using System;
using UnityEngine;
using SFS.UI.ModGUI;
using SFS.World;
using TMPro;
using static SFSNBody.Words;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        private RectTransform routePage,solutionPage;
        private readonly Button[] destinations=new Button[VisitRows],arrivals=new Button[VisitRows];
        private readonly Button[] choices=new Button[MissionOptions.Count];
        private readonly Label[] prices=new Label[MissionOptions.Count],durations=new Label[MissionOptions.Count];
        private readonly Button[] earlier=new Button[VisitRows],later=new Button[VisitRows],erase=new Button[VisitRows];
        private readonly Label[] eventLines=new Label[3];
        private Button fromKey,addKey,computeKey,launchKey,previousStops,nextStops;
        private Label parkingText,visitCount,routeNote,totalText,windowText,launchText,selectedTitle,windowStatus;
        private Button alignKey,measureKey,warpOne,warpFive,tuneKey,resumeKey,instantOne,instantFive,undoEpoch;
        private Button impulseKey,skipKey;
        private Label warpTitle,positionTitle;
        private SFS.UI.ToggleButton assistToggle,courseToggle,mapToggle;
        private RectTransform extraSwitch;
        private readonly SFS.UI.ButtonPC[] strategies=new SFS.UI.ButtonPC[MissionOptions.Count];
        private readonly bool?[] enabledStrategies=new bool?[MissionOptions.Count];
        private Label windowHeading;
        private Label stageName,stageTime,burnTitle,burnValue,burnTarget,heading,detailsTotal;
        private RectTransform stages,burnPage,comparison,technical,progress,bar,tabLine;
        private UnityEngine.UI.Image progressInk;
        private int viewPage;
        private float updateMeter;
        private double lastImpulse=double.NaN;
        private static readonly Color Aqua=new Color(0.44f,0.89f,0.84f);
        private static readonly Color Amber=new Color(1f,0.75f,0.32f);
        private static readonly string[] sections={"Manobra","Rota","Detalhes"};

        private static Label Middle(Transform p,int y,int h,string value,int size,bool bright=false)=>
            Caption(p,28,y,744,h,value,size,bright,TextAlignmentOptions.Midline);

        private void CreatePlanner(RectTransform root)
        {
            var p=routePage=Group("Orbit Maneuver",root,Width,Height);
            Caption(p,26,85,374,56,"Orbit Maneuver",36,true);
            resumeKey=Key(p,414,85,366,54,"Retomar missão",ResumeMission,30,Symbol.Open);
            Rule(p,150);
            Row(p,162,Symbol.Local,"Partida");
            fromKey=Key(p,344,162,436,54,"Escolher astro",()=>PickPlanet(-1),32,Symbol.Next,true);
            Row(p,226,Symbol.Orbit,"Órbita circular");
            Key(p,344,226,70,54,"−",()=>Parking(-1));
            parkingText=Caption(p,424,226,276,54,"",31,true,TextAlignmentOptions.Midline);
            Key(p,710,226,70,54,"+",()=>Parking(1));
            Row(p,290,Symbol.Marker,"Após a partida");
            budgetButton=Key(p,344,290,436,54,"Personalizado",EditBudget,31,Symbol.Next,true);
            Caption(p,24,354,262,52,"Ajustes de curso",28,true);
            courseToggle=Switch(p,294,354,()=>fineTune,ToggleTuning);
            extraSwitch=Group("Optional flyby",p,Width,Height);
            Caption(extraSwitch,414,354,256,52,"Sobrevoo extra",28,true);
            assistToggle=Switch(extraSwitch,684,354,()=>autoAssist,ToggleAssist);
            Rule(p,418);
            visitCount=Caption(p,22,426,500,46,"Destinos",33,true);
            previousStops=Key(p,608,425,80,48,"",()=>ScrollVisits(-VisitRows),30,Symbol.Back);
            nextStops=Key(p,700,425,80,48,"",()=>ScrollVisits(VisitRows),30,Symbol.Next);
            Inset(p,480,275);
            for(int j=0;j<VisitRows;j++)
            {
                int slot=j,y=VisitTop+VisitPitch*j;
                destinations[j]=Key(p,30,y,270,58,"",()=>PickPlanet(firstVisit+slot),31);
                arrivals[j]=Key(p,308,y,208,58,"",()=>CycleVisit(slot),30);
                earlier[j]=Key(p,526,y,74,58,"",()=>ChangeVisit(slot,-1),30,Symbol.Hide);
                later[j]=Key(p,610,y,74,58,"",()=>ChangeVisit(slot,1),30,Symbol.Hide);
                var arrow=later[j].rectTransform.Find("Hide");
                if(arrow!=null) arrow.localRotation=Quaternion.Euler(0,0,180);
                erase[j]=Key(p,694,y,76,58,"",()=>ChangeVisit(slot,0),30,Symbol.Erase);
            }
            addKey=Key(p,20,766,484,60,"Adicionar planeta",()=>PickPlanet(route.Stops.Count),31,Symbol.Bodies);
            Key(p,516,766,264,60,"Limpar",ClearStops);
            routeNote=Middle(p,834,46,"",27);
            Rule(p,888);
            Key(p,20,909,260,64,"Voltar",ExitPlanner);
            computeKey=Key(p,292,909,488,64,"Calcular",CalculateRoute,34,Symbol.Orbit);

            p=solutionPage=Group("Mission results",root,Width,Height);
            for(int j=0;j<3;j++)
            {
                int page=j;
                Key(p,20+256*j,96,248,60,sections[j],()=>viewPage=page,32);
            }
            tabLine=Stripe(p,44,166,200,4,Aqua);
            stages=Group("Stage",p,Width,Height);
            Key(stages,28,209,86,60,"",()=>EventBy(-1),32,Symbol.Back);
            stageName=Caption(stages,126,200,548,76,"",40,true,TextAlignmentOptions.Midline);
            Key(stages,686,209,86,60,"",()=>EventBy(1),32,Symbol.Next);
            stageTime=Middle(stages,278,48,"",33);

            var flight=burnPage=Group("Burn",p,Width,Height);
            Inset(flight,355,290);
            burnTitle=Middle(flight,372,51,"Δv restante",34);
            burnValue=Middle(flight,424,91,"",70,true);
            bar=Stripe(flight,78,535,644,10,new Color(0.65f,0.74f,0.85f,0.22f));
            progress=Stripe(bar,0,0,644,10,Aqua);
            progressInk=progress.GetComponent<UnityEngine.UI.Image>();
            progress.pivot=new Vector2(0,0.5f);
            progress.anchoredPosition=new Vector2(0,-5);
            burnTarget=Middle(flight,565,52,"",31);
            heading=Middle(flight,645,52,"",32,true);
            alignKey=Key(flight,20,703,374,61,"Alinhar saída",AlignDeparture,30,Symbol.Target);
            tuneKey=Key(flight,20,703,374,61,"Corrigir curso",RefineFlight,30,Symbol.Target);
            measureKey=Key(flight,406,703,374,61,"Medir agora",Measure,30,Symbol.Clock);
            impulseKey=Key(flight,20,782,760,64,"Armar impulso",ToggleImpulse,32,Symbol.Orbit);
            skipKey=Key(flight,550,782,230,64,"T−5 s",WarpImpulse,30,Symbol.Clock);

            var more=technical=Group("Stage details",p,Width,Height);
            Inset(more,362,286);
            for(int j=0;j<3;j++) eventLines[j]=Middle(more,387+82*j,68,"",32,j==0);
            detailsTotal=Middle(more,721,69,"",32);

            Rule(p,877);
            Key(p,20,907,248,66,"Voltar",ExitPlanner);
            Caption(stages,318,907,328,66,"Guia no mapa",31,true);
            mapToggle=Switch(stages,672,915,()=>guide,ToggleGuide);
            var c=comparison=Group("Route comparison",p,Width,Height);
            Caption(c,22,185,264,46,"Após a partida",28,false,TextAlignmentOptions.Midline);
            Caption(c,294,185,240,46,"Δv total",28,false,TextAlignmentOptions.Midline);
            Caption(c,540,185,236,46,"Voo",28,false,TextAlignmentOptions.Midline);
            for(int j=0;j<MissionOptions.Count;j++)
            {
                int id=j,y=225+51*j;
                choices[j]=Key(c,22,y,264,46,"",()=>ClickOption(id),29);
                strategies[j]=choices[j].gameObject.GetComponent<SFS.UI.ButtonPC>();
                enabledStrategies[j]=null;
                prices[j]=Caption(c,294,y,240,46,"",31,true,TextAlignmentOptions.Midline);
                durations[j]=Caption(c,540,y,236,46,"",30,false,TextAlignmentOptions.Midline);
            }
            totalText=Middle(c,430,40,"",28);
            Rule(c,473);
            windowHeading=Caption(c,28,480,430,45,"Janela de lançamento",32,true);
            windowStatus=Caption(c,456,480,316,45,"",26,false,TextAlignmentOptions.MidlineRight);
            windowText=Middle(c,525,46,"",30,true);
            launchText=Middle(c,571,41,"",27);
            warpTitle=Caption(c,28,623,352,54,"Avanço orbital",30);
            warpFive=Key(c,392,623,188,54,"−5 min",()=>WarpToWindow(5),28,Symbol.Clock);
            warpOne=Key(c,592,623,188,54,"−1 min",()=>WarpToWindow(1),28,Symbol.Clock);
            positionTitle=Caption(c,28,687,352,54,"Mover planetas",30,true);
            instantFive=Key(c,392,687,188,54,"−5 min",()=>PlacePlanets(5),28,Symbol.Orbit);
            instantOne=Key(c,592,687,188,54,"−1 min",()=>PlacePlanets(1),28,Symbol.Orbit);
            undoEpoch=Key(c,20,687,352,54,"Restaurar planetas",()=>PlacePlanets(0),27,Symbol.Back);
            Rule(c,758);
            Key(c,20,784,80,58,"−",()=>ShiftLaunch(-1));
            selectedTitle=Caption(c,106,784,588,58,"",30,true,TextAlignmentOptions.Midline);
            Key(c,700,784,80,58,"+",()=>ShiftLaunch(1));
            launchKey=Key(c,280,907,236,66,"Agora",LaunchNow,30);
            Key(c,528,907,252,66,"Recalcular",CalculateRoute,30);
        }

        private static RectTransform Stripe(Transform parent,int x,int y,int w,int h,Color tint)
        {
            var rect=Group("Indicator",parent,w,h);
            Place(rect,x,y,w,h);
            var image=rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color=tint;
            image.raycastTarget=false;
            return rect;
        }

        private void Measure()
        {
            Disarm();
            if(BurnMeter.Local) BurnMeter.Current.Toggle(WorldTime.main.worldTime);
            BurnMeter.FollowPlayer();
            syncAt=updateMeter=0;
        }

        private static string SpeedText(double v)=>v.ToString(v>0 && v<1 ? "0.00####" : v<10 ? "0.00" : "0.0")+" m/s";

        private static string MeasureName(BurnProgress m)=>T(m==null || !m.Ready(WorldTime.main.worldTime) ?
            "Medir agora" : m.Started ? "Reiniciar" : m.Manual ? "Cancelar" : "Auto");

        private static string MeterTitle(BurnProgress m)=>T(m?.Executed==true ? "Impulso aplicado" :
            m!=null && m.Started ? "Δv restante" : "Δv necessário");

        private static string BurnTime(double date,double now)
        {
            var value=Countdown(date,now);
            return Math.Abs(date-now)<0.5 ? value : (date<now ? "T+" : "T−")+value.Substring(1);
        }

        private bool OfferImpulse(Encounter e,BurnProgress m,double now)=>pending!=null || tuning==null && (
            CanFinish(m,now) ||
            (Flight.Active && BurnMeter.Local && m!=null && !m.Started && ScheduledImpulse.Supported(e) &&
             (eventIndex==0 ? now<plan.Close : now<e.Time)));

        private bool OfferSkip(double now)=>pending!=null && pending.Solution==null && pending.Date>now+6;

        private bool Expired(Encounter e,BurnProgress m,double now)=>now>e.Time+BurnProgress.AutoSeconds &&
            !e.Coasting && (m==null || (!m.Ready(now) && m.Remaining>=0.005));

        private string MeterNote(BurnProgress m,double goal)
        {
            if(selectedPlan.Spent>CruiseLimit+1e-9) return T("Excesso")+"  "+SpeedText(selectedPlan.Spent-CruiseLimit);
            if(tuning!=null) return T("Calculando…");
            if(m?.Executed==true) return "Δv   "+SpeedText(goal);
            if(impulseNote!=null && (m?.Started!=true || impulseNote=="Combustível insuficiente" ||
                impulseNote=="Zere a potência" || impulseNote=="Ative um motor")) return T(impulseNote);
            if(pending!=null) return T(pending.Solution==null ? "Impulso armado" : "Calculando…");
            if(Expired(selectedPlan.Events[eventIndex],m,WorldTime.main.worldTime)) return T("Δv necessário")+"   "+SpeedText(goal);
            if(m?.WindowBurn==true) return T("Sem alinhamento")+"   •   Δv +"+SpeedText(m.Applied);
            if(m?.Guided==true && m.Remaining>=0.000001)
                return (shot==null && selectedPlan.Events[eventIndex].Kind!=Maneuver.Correction ?
                    T("Estimativa") : T("Ajuste de curso"))+"   •   "+Bearing(m.Correction);
            if(m!=null && m.Started)
                return T("Δv necessário")+"   "+SpeedText(goal)+(m.Excess>=0.005 ? "    •    "+T("Excesso")+"  "+SpeedText(m.Excess) : "");
            return m!=null && m.Manual ? T("Medir agora") :
                m!=null && m.InWindow(WorldTime.main.worldTime) ? T("Auto")+"   •   "+T("Janela de lançamento") :
                m!=null && m.Date-WorldTime.main.worldTime>BurnProgress.AutoSeconds ? T("Aguarde o horário") : T("Auto")+"    ±2 min";
        }

        internal static string FlightSpan(double seconds)=>seconds<ForecastTime.Year ?
            Prediction.Span(seconds) : (seconds/ForecastTime.Year).ToString("0.##")+" "+T("Anos");

        private string CostLine()
        {
            string via=optimizer.StopCount>route.Stops.Count ? T("Sobrevoo")+" "+Words.Name(ExtraBody())+"    •    " : "";
            string total=LimitText(selectedPlan.Committed());
            if(GravityField.Finite(CruiseLimit)) total+="  /  "+LimitText(CruiseLimit);
            return via+T("Após a partida")+"   "+total;
        }

        private string Summary()=> $"Δv ~ {SpeedText(selectedPlan.Cost)}    •    "+T("Voo")+" "+FlightSpan(selectedPlan.Duration);
        private string StageTitle()=>(eventIndex+1)+" / "+selectedPlan.Events.Length+"    "+EventTitle();
        private string FlightHeading(Encounter e)=>ManeuverGuide.Direction(e)+(e.Kind==Maneuver.Correction ?
            "    •    r "+Prediction.Distance(e.Altitude) : $"    •    h {e.Altitude/1000:0.##} km");

        private string SmallTitle()
        {
            if(pending!=null) return "N-Body  •  "+BurnTime(pending.Date,WorldTime.main.worldTime);
            return "N-Body";
        }

        private void RefreshBurn()
        {
            var e=selectedPlan.Events[eventIndex];
            var m=BurnMeter.Current;
            double goal=m?.Goal??Math.Abs(e.Burn);
            double left=m?.Remaining??goal;
            bool expired=Expired(e,m,WorldTime.main.worldTime);
            if(pending?.Aim!=null) left=pending.Aim.Required(pending.Parking).magnitude;
            var tint=BurnColor(m?.Fraction??0);
            burnValue.Color=expired ? Amber : e.Coasting ? Aqua : tint;
            progressInk.color=tint;
            burnValue.Text=e.Coasting ? T("Sem queima") : expired ? "—" : SpeedText(left);
            burnTitle.Text=e.Coasting ? T("Sobrevoo") : expired ? T("Fora do horário") : MeterTitle(m);
            burnTarget.Color=impulseNote!=null || selectedPlan.Spent>CruiseLimit ? Amber : Muted;
            burnTarget.Text=e.Coasting && tuning==null && selectedPlan.Spent<=CruiseLimit ? $"h   {e.Altitude/1000:0.###} km" :
                MeterNote(m,goal);
            bar.gameObject.SetActive(!e.Coasting);
            progress.sizeDelta=new Vector2(expired ? 0 : (float)(644*(m?.Fraction??0)),10);
            measureKey.Text=MeasureName(m);
        }

        private bool RouteBurn=>BurnMeter.ActiveLocal && BurnMeter.Active.Started && pending==null;
        private void RouteReadout(double now)
        {
            var meter=BurnMeter.Active;
            selectedTitle.Text=RouteBurn ? meter.WindowBurn ? "Δv +"+SpeedText(meter.Applied)+"   •   ~"+SpeedText(meter.Remaining) :
                T("Δv restante")+"   "+SpeedText(meter.Remaining) :
                T("Partida")+"   "+Countdown(selectedPlan.Departure,now);
            selectedTitle.Color=RouteBurn ? BurnColor(meter.Fraction) : Color.white;
        }

        // Only the counter needs a faster refresh during a burn.
        private void RefreshMeterIfNeeded()
        {
            var meter=viewPage==1 ? BurnMeter.Active : BurnMeter.Current;
            if(Time.unscaledTime<updateMeter || meter==null || !meter.Started) return;
            double value=meter.WindowBurn ? meter.Applied : meter.Remaining;
            if(value==lastImpulse) return;
            lastImpulse=value;
            updateMeter=Time.unscaledTime+0.033f;
            if(visible && planning && showPlan && viewPage==0 && !choosing && !budgetEditing) RefreshBurn();
            if(visible && planning && showPlan && viewPage==1 && !choosing && !budgetEditing)
                RouteReadout(WorldTime.main.worldTime);
        }

        private void SyncResult()
        {
            var now=WorldTime.main.worldTime;
            tabLine.anchoredPosition=new Vector2(144+256*viewPage,-168);
            stages.gameObject.SetActive(viewPage!=1);
            comparison.gameObject.SetActive(viewPage==1);
            technical.gameObject.SetActive(viewPage==2);
            burnPage.gameObject.SetActive(viewPage==0);
            if(viewPage==1)
            {
                for(int i=0;i<MissionOptions.Count;i++)
                {
                    var result=i==option ? selectedPlan : FitsOption(i) ? options.Plans[i] : null;
                    choices[i].Text=(option==i ? "•  " : "")+OptionName(i);
                    if(strategies[i]!=null) Available(strategies[i],i==3 || result!=null && selectedPlan.Spent==0,ref enabledStrategies[i]);
                    prices[i].Text=result==null ? "—" : SpeedText(result.Cost);
                    prices[i].Color=option==i ? Aqua : Color.white;
                    durations[i].Text=result==null ? "—" : FlightSpan(result.Duration);
                }
                totalText.Text=CostLine();
                windowText.Text=WindowText(now);
                launchText.Text=T("Melhor saída")+"   "+Countdown(plan.Departure,now);
                windowStatus.Text=ClosingText(now);
                windowHeading.Color=now>=plan.Open && now<=plan.Close ? Aqua : Color.white;
                bool running=WindowWarp.Running;
                bool five=WindowWarp.Destination(now,plan.Open,5,out _);
                bool one=WindowWarp.Destination(now,plan.Open,1,out _);
                warpFive.Active=instantFive.Active=!running && five;
                warpOne.Active=warpTitle.Active=running || one;
                warpOne.Text=running ? T("Cancelar") : "−1 min";
                instantOne.Active=!running && one;
                undoEpoch.Active=!running && PlanetEpoch.Offset!=0;
                positionTitle.Active=!running && one && PlanetEpoch.Offset==0;
                RouteReadout(now);
                bool optimum=ReferenceEquals(plan,selectedPlan);
                launchKey.Active=selectedPlan.Spent==0 && (!optimum || (now>=plan.Open && now<=plan.Close));
                launchKey.Text=T(optimum ? "Agora" : "Melhor saída");
                return;
            }
            mapToggle?.UpdateUI(false);
            var e=selectedPlan.Events[eventIndex];
            stageName.Text=StageTitle();
            stageTime.Text=BurnTime(pending?.Date??e.Time,now);
            stageTime.Color=pending!=null ? Aqua : Expired(e,BurnMeter.Current,now) ? Amber : Muted;
            if(viewPage==2)
            {
                for(int i=0;i<3;i++) eventLines[i].Text=EventDetails(i+1,now);
                detailsTotal.Text=Summary();
                return;
            }
            bool tune=pending==null && CanRefine(now);
            tuneKey.Active=tune;
            tuneKey.Text=TuneCaption();
            bool align=eventIndex==0 && !tune && pending==null && BurnMeter.Current?.Executed!=true;
            alignKey.Active=align;
            alignKey.Text=T(alignmentNote??"Alinhar saída");
            measureKey.Active=!e.Coasting && BurnMeter.Local && pending==null && !BurnMeter.Current.Executed;
            Place(measureKey,align || tune ? 406 : 194,703,align || tune ? 374 : 412,61);
            impulseKey.Active=OfferImpulse(e,BurnMeter.Current,now);
            impulseKey.Text=ImpulseCaption();
            bool skip=OfferSkip(now);
            skipKey.Active=skip;
            skipKey.Text=WindowWarp.Running ? T("Cancelar") : "T−5 s";
            Place(impulseKey,20,782,skip ? 518 : 760,64);
            heading.Text=GravityField.Finite(limitMiss) ? T("Após a partida")+"   "+LimitText(limitMiss) :
                e.Coasting ? EventDetails(3,now) : FlightHeading(e);
            RefreshBurn();
        }

        private void SyncPlanner()
        {
            if(showPlan) { SyncResult(); return; }
            int count=route.Stops.Count;
            fromKey.Text=route.Origin==null ? T("Escolher astro") : Words.Name(route.Origin);
            parkingText.Text=route.Origin==null ? "−" : parkingKm.ToString("0")+" km";
            resumeKey.Active=savedMission!=null && computation==null;
            resumeKey.Text=ResumeText();
            courseToggle?.UpdateUI(false);
            bool canAssist=count==1 && route.Stops[0].Mode==Arrival.Flyby;
            extraSwitch.gameObject.SetActive(canAssist);
            if(canAssist) assistToggle?.UpdateUI(false);
            budgetButton.Text=LimitCaption();
            visitCount.Text=T("Destinos")+"    "+count+" / "+VisitOrder.Limit;
            previousStops.Active=firstVisit>0;
            nextStops.Active=firstVisit<VisitMax;
            for(int j=0;j<VisitRows;j++)
            {
                int i=j+firstVisit;
                bool active=i<count;
                destinations[j].Active=arrivals[j].Active=erase[j].Active=active;
                earlier[j].Active=active && i>0;
                later[j].Active=active && i+1<count;
                if(active)
                {
                    int y=VisitTop+VisitPitch*j;
                    Place(destinations[j],30,y,count==1 ? 364 : 270,58);
                    Place(arrivals[j],count==1 ? 404 : 308,y,count==1 ? 280 : 208,58);
                    destinations[j].Text=(i+1)+"    "+Words.Name(route.Stops[i].Body);
                    arrivals[j].Text=ModeName(route.Stops[i].Mode);
                }
            }
            addKey.Active=count<VisitOrder.Limit;
            routeNote.Text=RouteStatus();
            computeKey.Text=T(computation==null ? "Calcular" : "Cancelar");
        }

        private void FallbackResult()
        {
            double now=WorldTime.main.worldTime;
            for(int i=0;i<3;i++)
                if(Button(10+101*i,45,98,27,sections[i],viewPage==i)) viewPage=i;
            if(viewPage==1)
            {
                for(int i=0;i<MissionOptions.Count;i++)
                {
                    var pick=i==option ? selectedPlan : FitsOption(i) ? options.Plans[i] : null;
                    if(Button(14,76+28*i,106,25,OptionName(i),i==option)) ClickOption(i);
                    Text(new Rect(123,76+28*i,182,25),pick==null ? "—" : SpeedText(pick.Cost)+"   "+FlightSpan(pick.Duration),Accent,12,false,true);
                }
                Text(new Rect(10,192,300,24),CostLine(),Accent,13,true,true);
                Text(new Rect(10,221,300,22),T("Janela de lançamento")+"   "+ClosingText(now),Quiet,12,false,true);
                Text(new Rect(10,244,300,24),WindowText(now),Accent,12,false,true);
                if(Button(14,272,36,28,"−")) ShiftLaunch(-1);
                Text(new Rect(51,272,218,28),RouteBurn ? "Δv   "+SpeedText(BurnMeter.Active.Remaining) :
                    Countdown(selectedPlan.Departure,now),RouteBurn ? BurnColor(BurnMeter.Active.Fraction) : Accent,12,false,true);
                if(Button(270,272,36,28,"+")) ShiftLaunch(1);
                if(WindowWarp.Running)
                {
                    if(Button(14,312,292,30,"Cancelar")) WindowWarp.Cancel();
                }
                else
                {
                    if(WindowWarp.Destination(now,plan.Open,5,out _) && Button(14,312,80,30,"−5 min")) WarpToWindow(5);
                    if(WindowWarp.Destination(now,plan.Open,1,out _) && Button(99,312,80,30,"−1 min")) WarpToWindow(1);
                    if((selectedPlan!=plan || (now>=plan.Open && now<=plan.Close)) &&
                        Button(184,312,122,30,selectedPlan==plan ? "Agora" : "Melhor saída")) LaunchNow();
                    if(PlanetEpoch.Offset!=0) { if(Button(14,348,144,30,"Restaurar planetas")) PlacePlanets(0); }
                    else Text(new Rect(14,348,144,30),"Mover planetas",Quiet,12,false,true);
                    if(WindowWarp.Destination(now,plan.Open,5,out _) && Button(164,348,68,30,"−5 min")) PlacePlanets(5);
                    if(WindowWarp.Destination(now,plan.Open,1,out _) && Button(238,348,68,30,"−1 min")) PlacePlanets(1);
                }
                return;
            }
            if(Button(14,96,36,30,"<")) EventBy(-1);
            if(Button(270,96,36,30,">")) EventBy(1);
            var e=selectedPlan.Events[eventIndex];
            Text(new Rect(51,96,218,30),StageTitle(),Accent,13,true,true);
            Text(new Rect(10,134,300,24),BurnTime(pending?.Date??e.Time,now),Quiet,14,false,true);
            if(viewPage==2)
            {
                for(int i=1;i<4;i++) Text(new Rect(10,143+40*i,300,26),EventDetails(i,now),Accent,13,false,true);
                Text(new Rect(10,323,300,30),Summary(),Quiet,13,false,true);
                return;
            }
            var m=BurnMeter.Current;
            double required=m?.Goal??Math.Abs(e.Burn);
            bool expired=Expired(e,m,now);
            double left=pending?.Aim!=null ? pending.Aim.Required(pending.Parking).magnitude : m?.Remaining??required;
            Text(new Rect(10,177,300,26),e.Coasting ? "Sobrevoo" : expired ? T("Fora do horário") : MeterTitle(m),Quiet,14,false,true);
            var tint=BurnColor(m?.Fraction??0);
            Text(new Rect(10,204,300,42),e.Coasting ? T("Sem queima") : expired ? "—" : SpeedText(left),e.Coasting ? Aqua : tint,26,true,true);
            if(!e.Coasting)
            {
                Box(new Rect(34,256,252,4),Selected);
                Box(new Rect(34,256,(float)(252*(m?.Fraction??0)),4),tint);
            }
            if(!e.Coasting) Text(new Rect(10,269,300,25),MeterNote(m,required),Quiet,12,false,true);
            Text(new Rect(10,298,300,24),GravityField.Finite(limitMiss) ?
                T("Após a partida")+"   "+LimitText(limitMiss) : FlightHeading(e),Accent,14,false,true);
            bool tune=pending==null && CanRefine(now);
            if(tune && Button(14,323,140,28,TuneCaption())) RefineFlight();
            if(pending==null && !tune && eventIndex==0 && m?.Executed!=true &&
                Button(14,323,140,28,alignmentNote??"Alinhar saída")) AlignDeparture();
            if(pending==null && !e.Coasting && BurnMeter.Local && !m.Executed &&
                Button(eventIndex==0 || tune ? 162 : 90,323,144,28,MeasureName(m))) Measure();
            bool skip=OfferSkip(now);
            if(OfferImpulse(e,m,now) && Button(14,355,skip ? 208 : 292,28,ImpulseCaption())) ToggleImpulse();
            if(skip && Button(226,355,80,28,WindowWarp.Running ? "Cancelar" : "T−5 s")) WarpImpulse();
        }

        private void FallbackPlanner()
        {
            if(!showPlan)
            {
                Text(new Rect(14,42,144,24),"Orbit Maneuver",Accent,14,true,true);
                if(savedMission!=null && computation==null && Button(164,42,142,26,ResumeText()))
                { ResumeMission(); return; }
            }
            if(showPlan) FallbackResult();
            else
            {
                if(Event.current.type==EventType.ScrollWheel)
                {
                    ScrollVisits(Math.Sign(Event.current.delta.y));
                    Event.current.Use();
                }
                if(Button(14,74,140,28,route.Origin==null ? T("Partida") : Words.Name(route.Origin))) PickPlanet(-1);
                if(Button(162,74,144,28,LimitCaption())) EditBudget();
                if(Button(14,109,32,25,"−")) Parking(-1);
                Text(new Rect(48,109,224,25),T("Órbita circular")+"  "+parkingKm+" km",Accent,12,false,true);
                if(Button(274,109,32,25,"+")) Parking(1);
                for(int j=0;j<VisitRows && j+firstVisit<route.Stops.Count;j++)
                {
                    int i=j+firstVisit,y=144+32*j;
                    if(Button(14,y,94,28,(i+1)+"  "+Words.Name(route.Stops[i].Body))) PickPlanet(i);
                    if(Button(111,y,81,28,ModeName(route.Stops[i].Mode))) CycleVisit(j);
                    if(Button(196,y,34,28,"^")) ChangeVisit(j,-1);
                    if(Button(234,y,34,28,"v")) ChangeVisit(j,1);
                    if(Button(272,y,34,28,"x")) ChangeVisit(j,0);
                }
                if(Button(14,276,144,28,"Ajustes de curso",fineTune)) ToggleTuning();
                if(route.Stops.Count==1 && route.Stops[0].Mode==Arrival.Flyby &&
                    Button(162,276,144,28,"Sobrevoo extra",autoAssist)) ToggleAssist();
                if(Button(14,312,188,28,"Adicionar planeta")) PickPlanet(route.Stops.Count);
                if(Button(207,312,99,28,"Limpar")) ClearStops();
                Text(new Rect(14,349,292,25),RouteStatus(),Quiet,12,false,true);
            }
            if(Button(14,391,130,32,"Voltar")) ExitPlanner();
            if(!showPlan || viewPage==1)
            {
                if(Button(154,391,152,32,showPlan ? "Recalcular" : computation!=null ? "Cancelar" : "Calcular")) CalculateRoute();
            }
            else if(Button(154,391,152,32,"Guia no mapa",guide)) ToggleGuide();
        }
    }
}
