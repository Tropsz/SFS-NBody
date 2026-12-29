using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SFS.WorldBase;
using UnityEngine;

namespace SFSNBody
{
    internal readonly partial struct FlybyBody
    {
        internal void Write(BinaryWriter w)
        {
            w.Write(Name); w.Write(Mu); w.Write(Radius); w.Write(Minimum); w.Write(Maximum);
            w.Write(Axis); w.Write(Rate); w.Write(Surface); w.Write(ecc); w.Write(phase);
            w.Write(c); w.Write(s); w.Write(minor); w.Write(ParkingFloor);
        }

        internal FlybyBody(BinaryReader r,bool legacy)
        {
            Name=r.ReadString(); Mu=r.ReadDouble(); Radius=r.ReadDouble(); Minimum=r.ReadDouble();
            Maximum=r.ReadDouble(); Axis=r.ReadDouble(); Rate=r.ReadDouble(); Surface=r.ReadBoolean();
            ecc=r.ReadDouble(); phase=r.ReadDouble(); c=r.ReadDouble(); s=r.ReadDouble(); minor=r.ReadDouble();
            ParkingFloor=legacy ? Minimum : r.ReadDouble();
            if(!Valid || !GravityField.Finite(c+s+ParkingFloor) || Minimum<Radius || ParkingFloor<Radius)
                throw new InvalidDataException();
        }
    }

    internal sealed partial class MissionPlan
    {
        internal void Write(BinaryWriter w)
        {
            w.Write(Events.Length); w.Write(Open); w.Write(Close); w.Write(Evaluations);
            foreach(var e in Events)
            {
                w.Write(e.Body); w.Write((int)e.Kind); w.Write(e.Time); w.Write(e.Altitude);
                w.Write(e.Sense); w.Write(e.Angle); w.Write(e.Burn); w.Write(e.Incoming); w.Write(e.Outgoing);
                w.Write(e.Correction.x); w.Write(e.Correction.y);
                w.Write(e.Cruise.Valid);
                if(!e.Cruise.Valid) continue;
                var a=e.Cruise.Start;
                w.Write(a.Time); w.Write(a.R.x); w.Write(a.R.y); w.Write(a.V.x); w.Write(a.V.y);
                w.Write(e.Cruise.End); w.Write(e.Cruise.Mu);
            }
        }

        internal static MissionPlan Read(BinaryReader r,int stops)
        {
            int count=r.ReadInt32();
            if(count<2 || count>4096) throw new InvalidDataException();
            var p=new MissionPlan(count){Open=r.ReadDouble(),Close=r.ReadDouble(),Evaluations=r.ReadInt32()};
            if(!(p.Close>=p.Open && GravityField.Finite(p.Open+p.Close))) throw new InvalidDataException();
            for(int i=0;i<count;i++)
            {
                var e=new Encounter { Body=r.ReadInt32(),Kind=(Maneuver)r.ReadInt32(),Time=r.ReadDouble(),
                    Altitude=r.ReadDouble(),Sense=r.ReadInt32(),Angle=r.ReadDouble(),Burn=r.ReadDouble(),
                    Incoming=r.ReadDouble(),Outgoing=r.ReadDouble(),Correction=new Double2(r.ReadDouble(),r.ReadDouble()) };
                if(r.ReadBoolean())
                {
                    var state=new State(r.ReadDouble(),new Double2(r.ReadDouble(),r.ReadDouble()),
                        new Double2(r.ReadDouble(),r.ReadDouble()));
                    e.Cruise=new CruiseArc(state,r.ReadDouble(),r.ReadDouble());
                    if(!e.Cruise.Valid || !GravityField.Valid(state.R) || !GravityField.Valid(state.V) ||
                        !GravityField.Finite(state.Time+e.Cruise.End+e.Cruise.Mu)) throw new InvalidDataException();
                }
                if(e.Body< -1 || e.Body>stops || (e.Body<0)!=(e.Kind==Maneuver.Correction) ||
                    e.Kind<Maneuver.Departure || e.Kind>Maneuver.Correction || !GravityField.Valid(e.Correction) ||
                    !GravityField.Finite(e.Time+e.Altitude+e.Burn+e.Angle+e.Incoming+e.Outgoing) ||
                    (i==0 ? e.Body!=0 : e.Time<p.Events[i-1].Time)) throw new InvalidDataException();
                p.Events[i]=e;
                p.Cost+=Math.Abs(e.Burn);
            }
            return p;
        }
    }

    internal sealed partial class MissionPlanner
    {
        internal void Write(BinaryWriter w)
        {
            w.Write(n); w.Write(mu); w.Write(centralRadius); w.Write(epoch); w.Write(span);
            w.Write(stops[0].Altitude); w.Write(Flexible);
            for(int i=0;i<n;i++) { route[i].Write(w); w.Write((int)stops[i].Mode); w.Write(best[i]); }
            nominal.Write(w);
        }

        internal static MissionPlanner Read(BinaryReader r,int index,bool legacy,double custom,out MissionPlan result)
        {
            int count=r.ReadInt32();
            if(count<2 || count>VisitOrder.Limit+1) throw new InvalidDataException();
            double gm=r.ReadDouble(),avoid=r.ReadDouble(),date=r.ReadDouble(),range=r.ReadDouble(),alt=r.ReadDouble();
            bool tune=r.ReadBoolean();
            var path=new FlybyBody[count];
            var modes=new Arrival[count-1];
            var values=new double[count];
            for(int i=0;i<count;i++)
            {
                path[i]=new FlybyBody(r,legacy);
                var mode=(Arrival)r.ReadInt32();
                if(i>0) modes[i-1]=mode;
                values[i]=r.ReadDouble();
                if(!(values[i]>=0 && values[i]<=1)) throw new InvalidDataException();
            }
            var solver=new MissionPlanner(path,gm,avoid,date,range,alt,modes,tune,(Priority)index,custom);
            Array.Copy(values,solver.best,count);
            result=MissionPlan.Read(r,count-1);
            solver.bestCost=solver.bestScore=result.Cost;
            solver.evaluations=result.Evaluations;
            solver.nominal=result;
            if(tune) solver.PrepareCorrections(result);
            return solver;
        }

        internal bool Compatible(Dictionary<string,Planet> lookup,Planet star)
        {
            if(!ReferenceEquals(star,null) && star.mass==mu)
            {
                foreach(var b in route)
                    if(!lookup.TryGetValue(b.Name,out var p) || !ReferenceEquals(p.parentBody,star) ||
                        p.mass!=b.Mu || p.Radius!=b.Radius) return false;
                return true;
            }
            return false;
        }
    }

    // Only mod-owned numeric snapshots and body IDs go to disk. Never
    // serialize a Unity object, save file, user-supplied type or executable.
    internal sealed class MissionMemory
    {
        internal string[] Names;
        internal Arrival[] Modes;
        internal MissionOptions Options;
        internal MissionPlan Selected;
        internal int Choice,Stage;
        internal double Limit=-1;
        internal double Parking,Offset,AppliedAt;
        internal bool AutoAssist,Guide,Dynamic;
        internal bool RestorePhase(double now)=>Offset!=0 && PlanetEpoch.Offset==0 && now>=AppliedAt;

        internal static string FileName(string key)
        {
            ulong id=14695981039346656037UL;
            foreach(char c in key) id=unchecked((id^c)*1099511628211UL);
            return id.ToString("x16")+".mission";
        }

        internal void Save(string directory,string key)
        {
            Directory.CreateDirectory(directory);
            string file=Path.Combine(directory,FileName(key));
            string staging=file+".tmp";
            using(var w=new BinaryWriter(File.Create(staging),Encoding.UTF8))
            {
                w.Write("SFSNBody/3"); w.Write(key);
                w.Write(Names.Length);
                for(int i=0;i<Names.Length;i++) { w.Write(Names[i]); if(i>0) w.Write((int)Modes[i-1]); }
                w.Write(Choice); w.Write(Stage); w.Write(Limit); w.Write(Parking); w.Write(Offset);
                w.Write(AppliedAt);
                w.Write(AutoAssist); w.Write(Guide); w.Write(Dynamic);
                foreach(var solver in Options.Solvers) { w.Write(solver!=null); solver?.Write(w); }
                bool custom=Selected!=Options.Plans[Choice];
                w.Write(custom);
                if(custom) Selected.Write(w);
                w.Write(Selected.Extra);
                foreach(double value in Selected.Used) w.Write(value);
            }
            if(File.Exists(file)) File.Replace(staging,file,null);
            else File.Move(staging,file);
        }

        internal static MissionMemory Load(string directory,string key)
        {
            string file=Path.Combine(directory,FileName(key));
            if(!File.Exists(file)) return null;
            using(var r=new BinaryReader(File.OpenRead(file),Encoding.UTF8))
            {
                if(r.BaseStream.Length>2000000) return null;
                string version=r.ReadString();
                bool legacy=version=="SFSNBody/1";
                if((!legacy && version!="SFSNBody/2" && version!="SFSNBody/3") || r.ReadString()!=key) return null;
                int length=r.ReadInt32();
                if(length<2 || length>VisitOrder.Limit+1) return null;
                var m=new MissionMemory { Names=new string[length],Modes=new Arrival[length-1] };
                for(int i=0;i<length;i++)
                {
                    m.Names[i]=r.ReadString();
                    if(i>0)
                    {
                        var mode=(Arrival)r.ReadInt32();
                        if(mode<Arrival.Flyby || mode>Arrival.Land) return null;
                        m.Modes[i-1]=mode;
                    }
                }
                m.Choice=r.ReadInt32(); m.Stage=r.ReadInt32();
                if(legacy) r.ReadInt32(); else m.Limit=r.ReadDouble();
                m.Parking=r.ReadDouble(); m.Offset=r.ReadDouble();
                m.AppliedAt=r.ReadDouble();
                m.AutoAssist=r.ReadBoolean(); m.Guide=r.ReadBoolean(); m.Dynamic=r.ReadBoolean();
                if(m.Choice<0 || m.Choice>=MissionOptions.Count || !GravityField.Finite(m.Limit) ||
                    (m.Limit<0 && m.Limit!=-1) ||
                    !(m.Parking>0) || !GravityField.Finite(m.Parking+m.Offset+m.AppliedAt) ||
                    m.Offset<0 || m.Offset>1.1e13) return null;
                var o=m.Options=new MissionOptions();
                for(int i=0;i<(legacy ? 3 : MissionOptions.Count);i++)
                    if(r.ReadBoolean()) o.Solvers[i]=MissionPlanner.Read(r,i,legacy,m.Limit,out o.Plans[i]);
                if(o.Plans[m.Choice]==null) return null;
                m.Selected=r.ReadBoolean() ? MissionPlan.Read(r,o.Solvers[m.Choice].StopCount) : o.Plans[m.Choice];
                if(m.Selected.CruiseCost>o.Solvers[m.Choice].Budget+1e-6) return null;
                if(version=="SFSNBody/3")
                {
                    m.Selected.Extra=r.ReadDouble();
                    for(int i=0;i<m.Selected.Used.Length;i++) m.Selected.Used[i]=r.ReadDouble();
                    if(m.Selected.Extra<0 || Array.Exists(m.Selected.Used,x=>x<0) ||
                        !GravityField.Finite(m.Selected.Spent+m.Selected.Used[0])) return null;
                }
                if(m.Stage<0 || m.Stage>=m.Selected.Events.Length || r.BaseStream.Position!=r.BaseStream.Length)
                    return null;
                return m;
            }
        }
    }

    public sealed partial class FlightPanel
    {
        private MissionMemory savedMission;
        private string missionKey;
        private static string MissionDirectory=>Path.Combine(Application.persistentDataPath,"SFSNBody","Missions");
        private static string WorldKey()
        {
            var world=SFS.Base.worldBase;
            string name=world?.paths?.worldName;
            if(string.IsNullOrEmpty(name) || world.settings==null) return null;
            return name+"\n"+world.settings.solarSystem?.name+"\n"+world.settings.difficulty;
        }

        private void ReadMission()
        {
            string key=WorldKey();
            if(key==null || missionKey==key) return;
            missionKey=key;
            savedMission=null;
            try { savedMission=MissionMemory.Load(MissionDirectory,key); }
            catch(Exception e) { Flight.Report(e); }
        }

        private float nextSave;
        private void SaveConsumption(bool flush=false)
        {
            if(selectedPlan==null || !selectedPlan.SpendingChanged || savedMission?.Selected!=selectedPlan ||
                missionKey==null || !flush && UnityEngine.Time.unscaledTime<nextSave) return;
            nextSave=UnityEngine.Time.unscaledTime+1;
            try { savedMission.Save(MissionDirectory,missionKey); selectedPlan.SpendingChanged=false; }
            catch(Exception e) { Flight.Report(e); }
        }

        private void Remember()
        {
            if(!showPlan || selectedPlan==null) return;
            var names=new string[route.Stops.Count+1];
            names[0]=route.Origin.codeName;
            for(int i=1;i<names.Length;i++) names[i]=route.Stops[i-1].Body.codeName;
            savedMission=new MissionMemory{Names=names,Modes=route.Stops.ConvertAll(v=>v.Mode).ToArray(),
                Options=options,Selected=selectedPlan,Choice=option,Stage=eventIndex,Limit=customLimit,Parking=parkingKm,
                Offset=PlanetEpoch.Offset,AppliedAt=PlanetEpoch.AppliedAt,AutoAssist=autoAssist,Guide=guide,Dynamic=dynamicPlan};
            try
            {
                missionKey=WorldKey();
                if(missionKey!=null) savedMission.Save(MissionDirectory,missionKey);
                selectedPlan.SpendingChanged=false;
            }
            catch(Exception e) { Flight.Report(e); }
        }

        private string ResumeText()=>Words.T(savedMission!=null && savedMission.RestorePhase(SFS.World.WorldTime.main.worldTime)
            ? "Retomar + planetas" : "Retomar missão");

        private void ResumeMission()
        {
            if(computation!=null || savedMission==null || SFS.Base.planetLoader==null) return;
            var m=savedMission;
            var lookup=new Dictionary<string,Planet>();
            foreach(var p in SFS.Base.planetLoader.planets.Values) lookup[p.codeName]=p;
            plannerNote="Sem rota viável";
            foreach(string name in m.Names) if(!lookup.ContainsKey(name)) return;
            var origin=lookup[m.Names[0]];
            foreach(var solver in m.Options.Solvers)
                if(solver!=null && !solver.Compatible(lookup,origin.parentBody)) return;
            DiscardResult();
            route.Origin=origin;
            route.Stops.Clear();
            for(int i=1;i<m.Names.Length;i++) route.Stops.Add(new Visit(lookup[m.Names[i]],m.Modes[i-1]));
            customLimit=m.Limit; parkingKm=m.Parking; option=m.Choice; eventIndex=m.Stage; guide=m.Guide;
            autoAssist=m.AutoAssist;
            dynamicPlan=Celestial.Enabled;
            options=m.Options; selectedPlan=m.Selected;
            options.Shift(PlanetEpoch.Offset-m.Offset,selectedPlan);
            plan=options.Plans[option]; optimizer=options.Solvers[option]; fineTune=optimizer.Flexible;
            optimizer.Restrict(customLimit);
            firstVisit=viewPage=0;
            choosing=editing=false;
            planning=showPlan=true;
            if(m.RestorePhase(SFS.World.WorldTime.main.worldTime)) SetPlanetOffset(m.Offset,m.AppliedAt);
            else SyncGuide();
        }
    }
}
