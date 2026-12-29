using System;
using SFS.World;
using SFS.World.Maps;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    // Camera tracking and the integration origin are independent of the
    // rocket's current stock sphere of influence.
    internal static class MapFrame
    {
        internal enum Tracking { Free, Ship }
        internal static void SwitchCamera()=>Camera=Camera==Tracking.Free ? Tracking.Ship : Tracking.Free;
        private static Tracking tracking;
        private static bool releasing;
        private static Rocket observed, followed;
        private static Planet previous, departure;
        private static double observedTime;
        internal static Tracking Camera
        {
            get => tracking;
            set
            {
                bool leave=tracking==Tracking.Ship && value!=Tracking.Ship;
                tracking=value;
                if (leave) ReleaseShip();
            }
        }
        internal static Planet Center, Pair;
        internal static int Mode;
        internal static Planet Anchor => Mode==1 && Pair!=null ? Pair : Center;
        internal static Planet Target => Map.navigation!=null && Map.navigation.target is MapPlanet item &&
            PhysicalBodies.Includes(item.planet)
            ? item.planet : null;
        internal static Rocket Ship => PlayerController.main!=null ? PlayerController.main.player.Value as Rocket : null;
        internal static bool Open => Map.manager!=null && Map.manager.mapMode.Value;
        private static Planet guideFor;
        private static Vector3[] guide;
        private static readonly Color guideColor=new Color(0.64f,0.73f,0.86f,0.32f);

        internal static void Reset()
        {
            Camera=Tracking.Free;
            previous=departure=null;
            observed=followed=null;
            observedTime=double.NaN;
            Mode=0;
            Center=Pair=guideFor=null;
            guide=null;
        }

        internal static bool ExitedPlanet(Planet from,Planet to)
            => !ReferenceEquals(from,null) && !ReferenceEquals(to,null) &&
               !ReferenceEquals(from,to) && ReferenceEquals(from.parentBody,to) &&
               ReferenceEquals(to.parentBody,null);

        internal static void Initialize()
        {
            if (!Flight.Active) return;
            var r=Ship;
            if (r==null || r.location==null || WorldTime.main==null) return;
            var current=r.location.planet.Value;
            if (!PhysicalBodies.Includes(current)) return;
            Observe(r,current,WorldTime.main.worldTime);
        }

        public static void AfterLoad()
        {
            try
            {
                // Leave the restored map position and zoom under SFS control.
                // If the player has not spawned yet Initialize will retry.
                RestoreLocal(null);
                Initialize();
            }
            catch (Exception e) { Flight.Report(e); }
        }

        internal static void RestoreLocal(Planet body)
        {
            tracking=Tracking.Free;
            followed=observed=null;
            observedTime=double.NaN;
            previous=departure=Pair=guideFor=null;
            Mode=0;
            Center=body;
            OrbitalMap.ClearForecast();
            OrbitalFlight.Reset();
        }

        internal static void Observe(Rocket r,Planet current,double t)
        {
            if (t<observedTime) RestoreLocal(current);
            bool outward=ReferenceEquals(observed,r) && t>=observedTime && ExitedPlanet(previous,current);
            if (outward) departure=previous;
            else if (!ReferenceEquals(r,observed) || t<observedTime) departure=null;
            previous=current;
            observed=r;
            observedTime=t;
            if (ReferenceEquals(Center,null)) Center=current;
            if (outward) EnterSolarFrame(current);
        }

        // Only the plot changes reference on escape. Do not pin the map,
        // zero its pan offset or force a solar-system-wide zoom.
        internal static void EnterSolarFrame(Planet root)
        {
            Camera=Tracking.Free;
            Center=root;
            Pair=null;
            Mode=0;
            OrbitalMap.ClearForecast();
        }

        internal static void Select(Planet body)
        {
            if (!PhysicalBodies.Includes(body)) return;
            Center=body;
            Pair=null;
            Mode=0;
            OrbitalMap.ClearForecast();
        }

        internal static Planet FindPair(Planet center,Planet selected,Planet local)
        {
            if (ReferenceEquals(center,null)) return null;
            if (PhysicalBodies.Includes(selected) && !ReferenceEquals(selected,center)) return selected;
            if (!ReferenceEquals(center.parentBody,null)) return center.parentBody;
            if (PhysicalBodies.Includes(local) && !ReferenceEquals(local,center))
            {
                var p=local;
                for (int depth=0;depth<64 && !ReferenceEquals(p,null);depth++,p=p.parentBody)
                    if (ReferenceEquals(p.parentBody,center)) return p;
            }
            Planet primary=null;
            if (center.satellites!=null)
                foreach(var child in center.satellites)
                    if (PhysicalBodies.Includes(child) && !ReferenceEquals(child,center) &&
                        (ReferenceEquals(primary,null) || child.mass>primary.mass)) primary=child;
            return primary;
        }

        internal static Planet AvailablePair()
        {
            var ship=Ship;
            var local=ship!=null && ship.location!=null ? ship.location.planet.Value : null;
            if (local==Center && departure!=null && departure.parentBody==Center) local=departure;
            return FindPair(Center,Target,local);
        }

        internal static void Cycle()
        {
            Initialize();
            if (Center==null) return;
            if (Mode==0)
            {
                Pair=AvailablePair();
                if (Pair==null) return;
            }
            Mode=(Mode+1)%3;
            if (Mode==0) Pair=null;
            OrbitalMap.ClearForecast();
        }

        // The stock "Stop Tracking" action normally changes the target to the
        // local planet. Keep the current map coordinates while releasing our pin.
        private static void ReleaseShip()
        {
            try
            {
                if (followed==null || Map.view==null) return;
                var view=Map.view.view;
                if (!ReferenceEquals(view.target.Value,followed.mapPlayer)) return;
                var location=followed.location;
                var home=location.planet.Value;
                if (home==null || home.mapPlanet==null) return;
                Double2 offset=location.position.Value+view.position.Value;
                releasing=true;
                view.target.Value=home.mapPlanet;
                view.position.Value=offset;
            }
            catch (Exception ex) { Flight.Report(ex); }
            finally { releasing=false; followed=null; }
        }

        public static bool CanTrackAutomatically() => !releasing && (!Flight.Active || Camera==Tracking.Free || !Open);
        public static bool AllowDrag() => CanTrackAutomatically() && FlightPanel.AllowMapInput();

        // Run before SFS positions all map holders. Keep its distance and zoom.
        public static void ApplyCamera()
        {
            if (!Flight.Active || !Open || Map.view==null) return;
            try
            {
                Initialize();
                if (Camera==Tracking.Free) return;
                SelectableObject pin=null;
                if (Camera==Tracking.Ship && Ship!=null) { followed=Ship; pin=followed.mapPlayer; }
                if (pin==null) return;
                var view=Map.view.view;
                if (!ReferenceEquals(view.target.Value,pin)) view.target.Value=pin;
                if (view.position.Value.sqrMagnitude>0) view.position.Value=Double2.zero;
            }
            catch (Exception e) { Camera=Tracking.Free; Flight.Report(e); }
        }

        // In a Moon-centred view the Earth's relative orbit is the negative
        // of the Moon's two-body ephemeris. Do not edit the SFS orbit cache.
        public static bool DrawBodyOrbit(ref Orbit __0, LineDrawer __5)
        {
            try
            {
                var original=__0;
                if (Celestial.Enabled) __0=Celestial.Guide(original);
                if (!Flight.Active || Camera!=Tracking.Free || Mode==2 || !Open || Map.view==null ||
                    !ReferenceEquals(__5,Map.solidLine)) return true;
                Planet p=Anchor;
                if (p==null || p.parentBody==null || p.mapHolder==null ||
                    !ReferenceEquals(Map.view.view.target.Value,p.mapPlanet) ||
                    !ReferenceEquals(original,p.orbit)) return true;
                if (!ReferenceEquals(guideFor,p) || guide==null || Celestial.Enabled)
                {
                    var points=guide ?? new Vector3[361];
                    guideFor=null;
                    for (int j=0;j<points.Length;j++)
                    {
                        Double2 q=-__0.GetPositionAtTrueAnomaly(Math.PI*2*j/360.0);
                        points[j]=new Vector3((float)(q.x/1000),(float)(q.y/1000),0);
                    }
                    guide=points;
                    guideFor=Celestial.Enabled ? null : p;
                }
                __5.DrawLine(guide,p,guideColor,guideColor);
                return false;
            }
            catch (Exception e) { Flight.Report(e); return true; }
        }
    }
}
