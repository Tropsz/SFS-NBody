using System;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;
using static SFSNBody.Words;

namespace SFSNBody
{
    // This is a target in the local sky of a particular body. It does
    // not replace or participate in hit-testing the live purple forecast.
    internal static class ManeuverGuide
    {
        private static readonly Color White=new Color(0.94f,0.96f,1f,1f);
        private static readonly Vector3[] shaft=new Vector3[2], chevron=new Vector3[3];
        private static LaunchCorridor corridor;
        private static Planet body;
        private static Encounter active;
        private static Double2 position,normal,thrust;
        private static double aimedSpeed;
        internal static void ClearAim() { aimedSpeed=0;thrust=active.Thrust; }
        internal static void ShowAim(Double2 impulse)
        {
            aimedSpeed=impulse.magnitude;
            if(aimedSpeed>0) thrust=impulse/aimedSpeed;
        }
        private static double opens;
        private static Vector3[] localGuide,approachGuide,cruiseGuide,inboundGuide;
        private static Planet destination;
        private static Vector3[] nextApproach,nextExit;
        private static readonly Color Dashed=new Color(0.43f,0.88f,1f,0.85f);
        private static readonly Color Preview=new Color(0.43f,0.88f,1f,0.32f);
        private static string caption,locale;
        private static double displayed;


        internal static string ActionName(Maneuver kind)
        {
            switch(kind)
            {
                case Maneuver.Flyby: return T("Sobrevoo");
                case Maneuver.Capture: return T("Captura");
                case Maneuver.Descent: return T("Descida");
                case Maneuver.Touchdown: return T("Pouso");
                case Maneuver.Liftoff: return T("Decolagem");
                case Maneuver.Circularize: return T("Circularização");
                case Maneuver.Correction: return T("Ajuste de curso");
                default: return T("Partida");
            }
        }

        internal static string Direction(Encounter e)=>
            e.Kind==Maneuver.Correction && !e.Coasting ?
            $"{(Math.Atan2(e.Thrust.y,e.Thrust.x)*180/Math.PI+360)%360:0.0}° (+X)" :
            T(e.Coasting ? "Sem queima" : e.Burn<0 ? "Retrógrado" : "Prógrado");

        internal static void Clear()
        {
            corridor?.Dispose();
            corridor=null;
            body=null;
            aimedSpeed=0;
            localGuide=approachGuide=cruiseGuide=inboundGuide=null;
            destination=null;
            nextApproach=nextExit=null;
            caption=locale=null;
            displayed=double.NaN;
        }

        internal static void Select(Planet p,Encounter e,double open,CruiseArc prior=default,
            MissionPlanner solver=null,MissionPlan window=null)
        {
            Clear();
            body=p;
            active=e;
            opens=open;
            localGuide=BurnOrbit.Local(e,p.mass,p.Radius,p.SOI);
            approachGuide=BurnOrbit.Approach(e,p.mass,p.Radius,p.SOI);
            inboundGuide=BurnOrbit.TransferPath(prior);
            cruiseGuide=BurnOrbit.TransferPath(e.Cruise);
            normal=e.Radial;
            position=e.Position(p.Radius);
            thrust=e.Thrust;
            if(e.Kind==Maneuver.Departure && solver!=null && window!=null && window.Close>window.Open)
                corridor=new LaunchCorridor(solver,window,e);
        }

        internal static void PreviewEncounter(Planet planet,Encounter encounter)
        {
            if(planet==null || planet==body) return;
            destination=planet;
            nextApproach=BurnOrbit.Approach(encounter,planet.mass,planet.Radius,planet.SOI);
            nextExit=BurnOrbit.Local(encounter,planet.mass,planet.Radius,planet.SOI);
        }

        // Use a single short label in the map's point layer. The full
        // precision, stage number and clock stay in the maneuver panel.
        internal static double DisplaySpeed(double speed)=>Math.Round(speed,
            speed>=100 ? 0 : speed>=10 ? 1 : speed>=1 ? 2 : 3);

        internal static string Label(Maneuver kind,bool coasting,double speed)
        {
            if(coasting) return T(kind==Maneuver.Flyby ? "Sobrevoo" : "Sem queima");
            return speed>0 && DisplaySpeed(speed)==0 ? $"Δv <{0.001:0.000} m/s" :
                $"Δv {DisplaySpeed(speed):0.###} m/s";
        }

        internal static bool Cue(bool coasting,double remaining)=>!coasting && remaining>=0.000001;

        internal static void Draw(double now)
        {
            if(body==null || body.mapHolder==null || Map.view==null) return;
            try
            {
                var meter=BurnMeter.Current;
                bool measuring=meter!=null && BurnMeter.Local && meter.Ready(now);
                bool command=BurnOrbit.ShowCommand(now,active.Time,measuring || meter?.InWindow(now)==true,meter?.Executed==true);
                corridor?.Draw(body,now,command && meter?.Started!=true);
                if(Map.dashedLine!=null)
                {
                    var star=active.Kind==Maneuver.Correction ? body : body.parentBody;
                    var color=!command || now<opens || active.Time-now>BurnProgress.AutoSeconds && !measuring ? Preview : Dashed;
                    if(destination!=null && destination==MapFrame.Anchor && destination.mapHolder!=null)
                    {
                        if(nextApproach!=null) Map.dashedLine.DrawLine(nextApproach,destination,color,color);
                        if(nextExit!=null) Map.dashedLine.DrawLine(nextExit,destination,color,color);
                    }
                    else if(star!=null && star.mapHolder!=null && (star==MapFrame.Anchor || localGuide==null))
                    {
                        if(inboundGuide!=null) Map.dashedLine.DrawLine(inboundGuide,star,color,color);
                        if(cruiseGuide!=null) Map.dashedLine.DrawLine(cruiseGuide,star,color,color);
                    }
                    if(approachGuide!=null) Map.dashedLine.DrawLine(approachGuide,body,color,color);
                    if(localGuide!=null) Map.dashedLine.DrawLine(localGuide,body,color,color);
                }
                if(!command) return;
                double remaining=aimedSpeed>0 ? aimedSpeed : meter?.Remaining??Math.Abs(active.Burn);
                double amount=DisplaySpeed(remaining);
                if(remaining>0 && amount==0) amount=-1;
                if(locale!=T("Partida") || amount!=displayed)
                {
                    locale=T("Partida");
                    displayed=amount;
                    caption=Label(active.Kind,active.Coasting,remaining);
                }
                bool live=measuring && meter.Guided && aimedSpeed==0;
                bool following=live && meter.Started;
                var anchor=following ? MapFrame.Ship.location.planet.Value : body;
                if(anchor==null || anchor.mapHolder==null) return;
                var marker=following ? MapFrame.Ship.location.position.Value : position;
                bool cue=Cue(active.Coasting,remaining);
                var direction=live && cue ? meter.Correction.normalized : thrust;
                var labelSide=cue ? new Double2(-direction.y,direction.x) : normal;
                if(cue && labelSide.x*normal.x+labelSide.y*normal.y<0) labelSide=-labelSide;
                var dot=measuring && meter.Started ? FlightPanel.BurnColor(meter.Fraction) : White;
                MapDrawer.DrawPointWithText(14,dot,caption,32,White,MapDrawer.GetPosition(anchor,marker),labelSide,4,4);
                if(!cue || Map.solidLine==null) return;
                float length=Map.view.ToConstantSize(0.061f);
                if(!(length>0)) return;
                Vector3 tail=marker/1000;
                Vector3 axis=(Vector3)direction*length;
                var side=new Vector3(-axis.y,axis.x,0)*0.185f;
                var back=tail+axis*0.68f;
                shaft[0]=tail+axis*0.14f;
                shaft[1]=tail+axis*0.99f;
                chevron[0]=back+side;
                chevron[1]=tail+axis;
                chevron[2]=back-side;
                Map.solidLine.DrawLine(shaft,anchor,White,White);
                Map.solidLine.DrawLine(chevron,anchor,White,White);
            }
            catch(Exception e)
            {
                Clear();
                Flight.Report(e);
            }
        }
    }
}
