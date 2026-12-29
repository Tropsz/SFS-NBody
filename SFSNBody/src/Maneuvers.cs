using System;

namespace SFSNBody
{
    internal enum Arrival { Flyby, Orbit, Land }
    internal enum Maneuver { Departure, Flyby, Capture, Descent, Touchdown, Liftoff, Circularize, Correction }

    internal struct Encounter
    {
        internal int Body, Sense;
        internal Maneuver Kind;
        internal double Time,Altitude,Burn,Incoming,Outgoing,Angle;
        internal CruiseArc Cruise;
        internal Double2 Correction;

        internal Encounter(int index,Maneuver kind,double time,double altitude,int sense,
            double angle,double burn,double incoming=0,double outgoing=0)
        {
            Body=index;
            Kind=kind;
            Time=time;
            Altitude=altitude;
            Sense=sense;
            Angle=(angle*180/Math.PI+720)%360;
            Burn=burn;
            Incoming=incoming;
            Outgoing=outgoing;
            Cruise=default;
            Correction=default;
        }

        internal bool Coasting=>Kind==Maneuver.Correction ? Math.Abs(Burn)<0.000001 :
            Kind==Maneuver.Flyby && Math.Abs(Burn)<0.005;
        internal Double2 Radial
        {
            get
            {
                double a=Angle*Math.PI/180;
                return new Double2(Math.Cos(a),Math.Sin(a));
            }
        }
        internal Double2 Position(double radius)=>Kind==Maneuver.Correction ? Cruise.Start.R : Radial*(radius+Altitude);
        internal Double2 Thrust
        {
            get
            {
                if(Kind==Maneuver.Correction) return Coasting ? default : Correction.normalized;
                Double2 radial=Radial;
                return new Double2(-radial.y,radial.x)*(Coasting ? 0 : Sense*Math.Sign(Burn));
            }
        }
    }

    // Planet-relative geometry. Angles are in radians until copied into
    // the display events. The worker only uses the frozen planet data.
    internal readonly struct StopProfile
    {
        internal const double OnSurface=60;
        internal readonly Arrival Mode;
        internal readonly int Sense;
        internal readonly double Radius,Altitude,Circular,Omega,HalfTrip,AtTop,AtSurface;
        private readonly double mu;

        internal StopProfile(FlybyBody body,Arrival mode,double r)
        {
            if(mode==Arrival.Land && !body.Surface) throw new ArgumentException("No terrain");
            if(mode<Arrival.Flyby || mode>Arrival.Land) throw new ArgumentException("Unknown arrival");
            Mode=mode;
            Sense=Math.Sign(body.Rate);
            mu=body.Mu;
            Radius=r;
            Altitude=r-body.Radius;
            Circular=Math.Sqrt(mu/r);
            Omega=Circular/r;
            // Vacuum reference ellipse from the parking altitude to the
            // nominal surface. The opposite coast is used for a relaunch.
            double axis=(r+body.Radius)/2;
            HalfTrip=Math.PI*axis*Math.Sqrt(axis/mu);
            AtTop=Math.Sqrt(mu*(2/r-1/axis));
            AtSurface=Math.Sqrt(mu*(2/body.Radius-1/axis));
        }

        internal double Exit(double speed2)=>Math.Sqrt(speed2+2*mu/Radius)-Circular;
        internal static double Periapsis(double gm,double r,int sense,Double2 excess,bool outgoing)=>
            Math.Atan2(excess.y,excess.x)-sense*(Math.PI/2+
                (outgoing ? 1 : -1)*Transfer.HalfTurn(gm,r,excess.sqrMagnitude));

        // Returning to the same ground site and heading brings the ship
        // back to the original apoapsis. Coast on the circular orbit to
        // meet the outgoing asymptote rather than teleporting to it.
        internal double Ready(double time)=>Mode==Arrival.Land ? time+2*HalfTrip+OnSurface : time;
        internal double Wait(double entry,double exit)
        {
            double phase=(Sense*(exit-entry)+4*Math.PI)%(2*Math.PI);
            return phase/Omega;
        }

        internal int Count(bool last)=>Mode==Arrival.Flyby ? 1 :
            Mode==Arrival.Orbit ? (last ? 1 : 2) : (last ? 2 : 5);

        internal double Arrive(int index,double t,Double2 incoming,double angle,bool last,
            Encounter[] events,ref int slot)
        {
            double v=Math.Sqrt(incoming.sqrMagnitude+2*mu/Radius);
            bool land=Mode==Arrival.Land;
            double burn=Mode==Arrival.Flyby ? 0 : (land ? AtTop : Circular)-v;
            if(events!=null)
            {
                var kind=Mode==Arrival.Flyby ? Maneuver.Flyby : land ? Maneuver.Descent : Maneuver.Capture;
                events[slot++]=new Encounter(index,kind,t,Altitude,Sense,angle,burn,incoming.magnitude);
                if(land)
                {
                    events[slot++]=new Encounter(index,Maneuver.Touchdown,t+HalfTrip,0,Sense,angle+Math.PI,-AtSurface);
                    if(!last)
                    {
                        events[slot++]=new Encounter(index,Maneuver.Liftoff,t+HalfTrip+OnSurface,0,Sense,angle+Math.PI,AtSurface);
                        events[slot++]=new Encounter(index,Maneuver.Circularize,Ready(t),Altitude,Sense,angle,Circular-AtTop);
                    }
                }
            }
            return Math.Abs(burn)+(land ? AtSurface+(last ? 0 : AtSurface+Circular-AtTop) : 0);
        }
    }
}
