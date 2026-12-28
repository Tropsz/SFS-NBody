using System;

namespace SFSNBody
{
    internal sealed partial class MissionPlanner
    {
        internal readonly bool Flexible;
        private MissionPlan nominal;
        private readonly State[] joins=new State[3];

        internal double Reserve=>Math.Min(Math.Max(0,Budget-(nominal?.CruiseCost??0)),
            Math.Min(500,Math.Max(50,bestCost*0.10)));
        internal bool Within(double t)=>Direct(t) || CorrectLaunch(t,false,out _);

        private void PrepareCorrections(MissionPlan plan)
        {
            nominal=plan;
            var arc=plan.Events[0].Cruise;
            for(int i=0;i<joins.Length;i++)
            {
                double date=plan.Departure+(arc.End-plan.Departure)*(i+1)/4;
                if(!arc.At(date,out joins[i])) joins[i]=default;
            }
        }

        private Encounter CorrectionAt(State start,Double2 impulse,double end)
        {
            double angle=Math.Atan2(start.R.y,start.R.x);
            return new Encounter(-1,Maneuver.Correction,start.Time,start.R.magnitude,
                Math.Sign(Transfer.Cross(start.R,start.V)),angle,impulse.magnitude)
            { Correction=impulse,Cruise=new CruiseArc(start,end,mu) };
        }

        // A shifted launch can rejoin the nominal cruise before the first
        // encounter, preserving every later flight time and flyby asymptote.
        // The second Lambert endpoint supplies the full vector impulse.
        private bool CorrectLaunch(double date,bool build,out MissionPlan result)
        {
            result=null;
            if(!Flexible || nominal==null || !(date>=epoch && date<=epoch+span)) return false;
            var departure=route[0].At(date);
            double lowest=double.PositiveInfinity;
            for(int j=0;j<joins.Length;j++)
            {
                var join=joins[j];
                if(!(join.Time>date+60 && join.Time<nominal.Events[0].Cruise.End) || !Transfer.Lambert(mu,centralRadius,departure.R,join.R,
                    join.Time-date,sense,out var v1,out var v2)) continue;
                var excess=v1-departure.V;
                var impulse=join.V-v2;
                double launch=stops[0].Exit(excess.sqrMagnitude);
                double cost=nominal.Cost-nominal.Events[0].Burn+launch+impulse.magnitude;
                if(!(impulse.magnitude<=Reserve && cost<=nominal.Cost+Reserve && cost-launch<=Budget && cost<lowest)) continue;
                if(!build) return true;
                lowest=cost;
                double angle=StopProfile.Periapsis(route[0].Mu,stops[0].Radius,sense,excess,true);
                result=new MissionPlan(nominal.Events.Length+1) { Cost=cost,Evaluations=evaluations,
                    Open=nominal.Open,Close=nominal.Close };
                result.Events[0]=new Encounter(0,Maneuver.Departure,date,stops[0].Altitude,sense,
                    angle,launch,0,excess.magnitude)
                { Cruise=new CruiseArc(new State(date,departure.R,v1),join.Time,mu) };
                result.Events[1]=CorrectionAt(join,impulse,nominal.Events[0].Cruise.End);
                Array.Copy(nominal.Events,1,result.Events,2,nominal.Events.Length-1);
            }
            return result!=null;
        }
    }
}
