using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using SFS.World;
using SFS.WorldBase;
using SFSNBody;
using State=SFSNBody.State;
using Vector3=UnityEngine.Vector3;
using TimewarpTo=SFS.World.Maps.TimewarpTo;

static class NBodyTests
{
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string file = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Run(args[1]);
        for(int i=2;i<args.Length;i++) TestPack(args[i]);
    }

    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }

    // Data-only instances: no Unity scene, GameObjects, save files or native calls.
    static Planet Body(string name, double mu)
    {
        Planet p = (Planet)FormatterServices.GetUninitializedObject(typeof(Planet));
        p.mass = mu;
        p.codeName = name;
        p.data=new PlanetData { basics=new SFS.World.PlanetModules.BasicModule { radius=0.01 } };
        return p;
    }

    static void Link(Planet p, Planet parent, double sma, double e = 0, double arg = 0, int dir = 1)
    {
        p.parentBody = parent;
        p.orbit = new Orbit(sma, e, arg, dir, parent, (PathType)0, null);
    }

    static Double2 Extra(GravityField f, Dictionary<string, Planet> sys, Planet home, double t, Double2 r)
    {
        Check(f.Prepare(sys, home, t), "invalid snapshot " + home.codeName);
        Check(f.TryCorrection(r, out var extra), "invalid correction");
        Check(f.Count == sys.Count - 1, "duplicate or missing source");
        return extra;
    }

    static void Run(string data)
    {
        var mod = new NBodyMod();
        var method = typeof(Rocket).GetMethod(NBodyMod.HookName, BindingFlags.Instance | BindingFlags.NonPublic);
        Check(method != null && method.GetParameters().Length == 1 &&
              method.GetParameters()[0].ParameterType == typeof(UnityEngine.Vector2), "hook signature");
        Check(typeof(ModLoader.Mod).IsAssignableFrom(mod.GetType()), "loader");
        Console.WriteLine("PASS SFS mod metadata and Rocket hook signature " + mod.ModVersion);
        Check(mod.Author=="Tropsz" && mod.ModVersion=="0.8.10" &&
            mod.Description.Contains("mission planning") && mod.Description.Length<=70,"author and short English description");
        var icon=new Uri(mod.IconLink);
        var bytes=File.ReadAllBytes(icon.LocalPath);
        Check(icon.IsFile && Path.GetFileName(icon.LocalPath)=="NBodyIcon.png" && bytes.Length>32 &&
            bytes[0]==137 && bytes[1]==80 && bytes[2]==78 && bytes[3]==71 &&
            bytes[18]==2 && bytes[19]==0 && bytes[22]==2 && bytes[23]==0,"packaged 512 px local PNG");
        Console.WriteLine("PASS 0.8.7 local SFS mod icon resolved through IconLink");
        var all=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        int langCount=0;
        foreach(var language in Words.Supported)
        {
            Check(Words.Valid(language),"translation table: "+language);
            Words.Use(language);
            Check(!string.IsNullOrEmpty(Words.T("Referencial")),"frame label: "+language);
            langCount++;
        }
        Check(langCount==21,"official language count");
        Words.Use("Spanish");
        Check(Words.T("Seguir nave")=="Seguir nave" && Words.T("Previsão orbital")=="Predicción orbital","Spanish");
        Words.Use("English");
        Check(Words.T("Previsão orbital")=="Orbit prediction" && Words.T("Anos")=="Years","English");
        Words.Use("Brazilian");
        Check(Words.T("Previsão orbital")=="Previsão orbital","Portuguese");
        Check(Words.T("Janela de lançamento")=="Janela de lançamento","Portuguese window");
        Words.Use("English");
        Check(Words.T("Janela de lançamento")=="Launch window" && Words.T("Livre")=="Free cam" &&
             Words.T("Seguir nave")=="Lock on ship","English planner and camera");
        Words.Use("Brazilian");
        Check(Words.T("Δv restante")=="Δv restante","Portuguese maneuver");
        Words.Use("English");
        Check(Words.T("Δv restante")=="Δv remaining" && Words.T("Medir agora")=="Track now","English burn status");
        Words.Use("Brazilian");
        Check(Words.T("Corrigir curso")=="Corrigir curso","correction label");
        Check(Words.T("Retomar missão")=="Retomar missão","resume label");
        Words.Use("English");
        Check(Words.T("Personalizado")=="Custom" && Words.T("Armar impulso")=="Arm impulse","impulse UI");
        Words.Use("Brazilian");
        Console.WriteLine("PASS 21 locales and live language selection");
        CheckBurnMeter();
        CheckFlightMarker();
        CheckWarpAndCamera(all);
        Check(ForecastTime.Format(0)=="Auto" && ForecastTime.Format(315360000)=="3650 d" &&
            ForecastTime.Format(7*86400+3675)=="7d 01:01:15","exact time text");
        int last=0;
        var draft=new ForecastTime();
        for(int i=0;i<=10000;i++)
        {
            int t=ForecastTime.FromFraction(i/10000.0);
            Check(t>=last && t<=315360000,"monotonic slider");
            Check(ForecastTime.FromFraction(ForecastTime.Fraction(t))==t,"seconds round trip");
            draft.Load(t);
            Check(draft.Total==t,"duration editor round trip");
            last=t;
        }
        Check(last==315360000 && ForecastTime.FromFraction(-1)==0,"ten years / auto");
        draft.Load(0);
        draft.Digit(1);
        draft.Select(1); draft.Digit(3); draft.Digit(7);
        draft.Select(2); draft.Digit(1); draft.Digit(9);
        draft.Select(3); draft.Digit(4);
        draft.Select(4); draft.Digit(2); draft.Digit(8); draft.Backspace(); draft.Digit(7);
        Check(draft.Seconds==(365+37)*86400+19*3600+4*60+27,"custom interval");
        draft.Select(0); draft.Digit(1); draft.Digit(0);
        Check(draft.Total>315360000 && draft.Seconds==315360000,"editor cap");
        draft.Load(0); draft.Select(3); draft.Digit(9); draft.Digit(0);
        Check(draft.Seconds==5400,"minutes overflow");
        OrbitalMap.SetLength(3876543);
        Check(OrbitalMap.Length==3876543,"manual seconds retained");
        OrbitalMap.SetLength(int.MaxValue);
        Check(OrbitalMap.Length==315360000,"duration cap");
        OrbitalMap.SetLength(-1);
        Check(OrbitalMap.Length==0,"auto cap");
        Check(FlightPanel.ScrollIndex(-0.3,16)==0 && FlightPanel.ScrollIndex(2,16)==16,"scroll boundaries");
        Check(FlightPanel.ClampFirst(1,40)==1 && FlightPanel.ClampFirst(-1,40)==0 &&
            FlightPanel.ClampFirst(45,40)==31 && FlightPanel.ClampFirst(8,3)==0,"list bounds");
        Check(FlightPanel.ClampInset(-500,1080,34)==0 && FlightPanel.ClampInset(1280,1080,34)==1046,"panel bounds");
        Console.WriteLine("PASS 10001 slider samples, typed intervals, 10-year cap, list and drag limits");
        for(int i=0;i<=100;i++)
        {
            float prior=(100-i)/100f, target=i/100f;
            float center=-42+prior*213;
            float mouse=-42+target*213;
            float position=FlightPanel.CenteredFraction(mouse,center,prior,213);
            Check(Math.Abs(-42+position*213-mouse)<0.001,"handle centre");
        }
        Check(FlightPanel.ExpandedInset(700,1920,122,418)==404 && FlightPanel.ExpandedInset(6,1920,122,418)==0,
            "left edge fixed when opening right and clamped near edge");
        Console.WriteLine("PASS continuous handle alignment, rightward expansion and screen edge");
        Check(Array.IndexOf(typeof(NBodyMod).Assembly.GetTypes(),typeof(FlightPanel))>=0,"native panel class loading");
        foreach(var field in typeof(FlightPanel).GetFields(all))
            Check(field.FieldType!=null,"UI dependency "+field.Name);
        foreach(string name in new[]{"AttachToCanvas","CreateButton","CreateLabel","CreateSlider","CreateBox","CreateWindow"})
            Check(typeof(SFS.UI.ModGUI.Builder).GetMethod(name,all)?.IsPublic==true,"ModGUI "+name);
        Console.WriteLine("PASS mod type discovery, UI references and six SFS native builders");
        CheckMonitor();
        var notice=typeof(SFS.Stats.StatsRecorder).GetMethod("ShowMsg_Big",all,null,new[]{
            typeof(SFS.Logs.LogId),typeof(double),typeof(string)},null);
        Check(notice!=null && notice.IsStatic && notice.ReturnType==typeof(void),"notification hook");
        int cases=0;
        foreach(bool active in new[]{false,true})
        foreach(SFS.Logs.LogType type in Enum.GetValues(typeof(SFS.Logs.LogType)))
        foreach(int variant in new[]{0,1})
        {
            Flight.Active=active;
            var id=new SFS.Logs.LogId(type,variant,"Moon");
            bool hide=active && type==SFS.Logs.LogType.Changed_SOI;
            Check(NBodyMod.ShowFlightNotice(id)!=hide,"notice type "+type);
            cases++;
        }
        Console.WriteLine("PASS {0} notification cases with mod on/off, including entry and escape",cases);
        Check(typeof(SFS.World.Physics).GetMethod("Update",all)!=null,"physics update");
        var load=typeof(SFS.World.GameManager).GetMethod("LoadSave",all);
        Check(load!=null && load.GetParameters()[0].ParameterType==typeof(WorldSave) &&
            load.ReturnType==typeof(void),"shared save/revert hook");
        Check(typeof(SFS.World.Maps.MapManager).GetMethod("DrawTrajectories",all)!=null,"map update");
        Check(typeof(SFS.World.Maps.TrajectoryDrawer).GetMethod("DrawSolid",all).GetParameters()[0].ParameterType==typeof(Trajectory),"solid");
        foreach(string name in new[]{"OnViewChange","OnDrag","OnZoom"})
            Check(typeof(SFS.World.Maps.MapView).GetMethod(name,all)!=null,name);
        foreach(string name in new[]{"OnInputEnd","DrawMap"})
            Check(typeof(SFS.World.Maps.MapManager).GetMethod(name,all)!=null,name);
        Check(typeof(SFS.World.Maps.TrajectoryDrawer).GetMethod("DrawOrbit",all,null,new[]{
            typeof(Orbit),typeof(UnityEngine.Color),typeof(bool),typeof(bool),typeof(bool),typeof(SFS.World.Maps.LineDrawer)},null)!=null,"guide hook");
        Check(Prediction.Opacity(1,1,21)==1 && Prediction.Opacity(21,1,21)==0,"fade endpoints");
        for (int i=1;i<=20;i++)
            Check(Prediction.Opacity(i+1,1,21)<Prediction.Opacity(i,1,21),"fade progression");
        Console.WriteLine("PASS camera, map input, guide hooks and time fade");
        for(int mask=0;mask<32;mask++)
            Check(OrbitalFlight.Ready((mask&1)>0,(mask&2)>0,(mask&4)>0,(mask&8)>0,(mask&16)>0?2:1)==(mask==31),"mode recovery");
        Console.WriteLine("PASS map and physics hooks, 32 mode recovery combinations");
        var star = Body("a", 100);
        var sys = new Dictionary<string, Planet> { ["a"] = star };
        var f = new GravityField();
        var r = new Double2(1,0);
        Check(Extra(f,sys,star,0,r).sqrMagnitude == 0, "isolated");
        var single=new Ephemeris(sys,star);
        MapFrame.Camera=MapFrame.Tracking.Free;
        MapFrame.SwitchCamera();
        Check(MapFrame.Camera==MapFrame.Tracking.Ship,"camera locks on ship");
        MapFrame.SwitchCamera();
        Check(MapFrame.Camera==MapFrame.Tracking.Free,"camera returns directly to free");
        MapFrame.Camera=MapFrame.Tracking.Ship;
        MapFrame.Mode=2;
        MapFrame.EnterSolarFrame(star);
        Check(MapFrame.Camera==MapFrame.Tracking.Free && ReferenceEquals(MapFrame.Center,star) && MapFrame.Mode==0,
            "solar transition must not lock the camera");
        Console.WriteLine("PASS solar transition selects free camera and solar plot");
        var testState=new State(0,r,new Double2(0,10));
        var one=new Propagator(single);
        Check(one.Advance(ref testState,Math.PI/5,500),"two body period");
        Check((testState.R-r).magnitude<1e-7,"closed orbit");
        var old=testState;
        Check(!one.Advance(ref testState,1000000,2) && testState.Time==old.Time,"transactional warp");
        Console.WriteLine("PASS closed orbit and warp budget");
        var circle=new Prediction(single,new State(0,r,new Double2(0,10)),0).Calculate(1,Math.PI/5);
        var curve=new PlotPath(circle,null);
        double oldSag=0,newSag=0;
        for(int i=1;i<circle.Points.Count;i++)
            oldSag=Math.Max(oldSag,Math.Abs(1-((circle.Points[i-1]+circle.Points[i])*0.5).magnitude));
        for(int i=1;i<curve.Positions.Length;i++)
        {
            Check(curve.Times[i]>curve.Times[i-1],"smooth increasing times");
            newSag=Math.Max(newSag,Math.Abs(1-((curve.Positions[i-1]+curve.Positions[i])*0.5).magnitude));
        }
        Check(newSag<oldSag/12,"circular plot smoothing");
        var advanced=new State(0,r,new Double2(0,10));
        Check(one.Advance(ref advanced,0.025,100),"advance into next forecast");
        var next=new Prediction(single,advanced,0).Calculate(1,Math.PI/5);
        var aligned=new PlotPath(next,circle);
        Check(PlotPath.OldWeight(0,0.08)==1 && PlotPath.OldWeight(0.08,0.08)==0,"blend timing");
        foreach(var change in aligned.Differences) Check(change.magnitude<1e-5,"same-time alignment");
        Check(aligned.Positions[0].x==advanced.R.x && aligned.Differences[0].sqrMagnitude==0,"ship head pinned");
        Console.WriteLine("PASS time alignment and circular plot; max chord midpoint deviation {0:E4} to {1:E4}",oldSag,newSag);
        var world = Body("b", 2);
        Link(world, star, 10);
        sys.Add("b",world);
        var extra = Extra(f,sys,star,0,r);
        Check(Math.Abs(extra.x - 2.0 / 81.0) < 1e-12 && Math.Abs(extra.y) < 1e-12, "inverse square");
        Check(!f.TryCorrection(new Double2(10,0),out _), "singularity");
        Check(!f.TryCorrection(new Double2(double.NaN,0),out _), "nonfinite");
        extra = Extra(f,sys,world,0,r);
        Check(Math.Abs(extra.x - (1.0 - 100.0 / 121.0)) < 1e-12, "frame sign");
        Check(Extra(f,sys,world,0,default).sqrMagnitude < 1e-24, "frame origin");
        Check(!f.Prepare(sys,world,double.NaN), "time");
        Link(star,world,100);
        Check(!f.Prepare(sys,world,2), "cycle");
        Console.WriteLine("PASS isolated body, inverse square, frame acceleration, invalid inputs and cycle");
        double residue = 0;
        float v = 1800;
        for (int i = 0; i < 10000; i++) v += Carry.Kick(v,0,1e-6,ref residue);
        Check(Math.Abs(v + residue - 1800.01) < 1e-7, "rounding");
        Console.WriteLine("PASS 10000 sub-ULP kicks");
        if (data == "-") { Console.WriteLine("SKIP Example not present"); return; }
        sys.Clear();
        var rows = File.ReadAllLines(data);
        foreach (var row in rows)
        {
            string[] s = row.Split('\t');
            sys.Add(s[0], Body(s[0], Kepler.GetMass(double.Parse(s[2]),double.Parse(s[1]))));
            sys[s[0]].data.basics.radius=double.Parse(s[1]);
        }
        foreach (var row in rows)
        {
            string[] s = row.Split('\t');
            if (s[3].Length > 0) Link(sys[s[0]],sys[s[3]],double.Parse(s[4]),double.Parse(s[5]),
                double.Parse(s[6]) * Math.PI / 180, -int.Parse(s[7]));
        }
        var earth = sys["Earth"];
        var moon = sys["Moon"];
        var sun = sys["Sun"];
        var menu=new BodyBrowser();
        menu.Open(sys.Values,sun);
        string planets=string.Join(",",menu.Rows.ConvertAll(b=>b.codeName));
        Check(planets.StartsWith("Sun,Mercury,Venus,Earth,Mars,") && !planets.Contains("Moon"),"solar list");
        Check(menu.HasChildren(earth) && !menu.HasChildren(moon),"expandable body");
        menu.Open(sys.Values,sys["Jupiter"]);
        string moons=string.Join(",",menu.Rows.ConvertAll(b=>b.codeName));
        Check(moons=="Jupiter,Thebe,Io,Europa,Ganymede,Callisto","Jupiter list");
        menu.Visit(menu.Parent);
        Check(ReferenceEquals(menu.Center,sun) && menu.Parent==null,"return to parent");
        menu.Visit(earth);
        Check(ReferenceEquals(menu.Rows[0],earth) && menu.Rows.Contains(moon),"Earth branch");
        menu.Open(sys.Values,moon);
        Check(ReferenceEquals(menu.Center,earth),"open a moon's family");
        Console.WriteLine("PASS system menu: {0} / {1}",planets,moons);
        Check(MapFrame.ExitedPlanet(earth,sun) && MapFrame.ExitedPlanet(sys["Mars"],sun),"solar exit");
        Check(!MapFrame.ExitedPlanet(moon,earth) && !MapFrame.ExitedPlanet(earth,moon) &&
            !MapFrame.ExitedPlanet(sun,earth) && !MapFrame.ExitedPlanet(moon,sun) &&
            !MapFrame.ExitedPlanet(earth,earth) && !MapFrame.ExitedPlanet(null,sun),"no spurious centering");
        sun.satellites=new[]{sys["Mars"],earth,sys["Jupiter"]};
        Check(ReferenceEquals(MapFrame.FindPair(sun,null,sun),sys["Jupiter"]),"root frame without navigation");
        Check(ReferenceEquals(MapFrame.FindPair(sun,null,moon),earth),"local planet frame");
        Check(ReferenceEquals(MapFrame.FindPair(sun,earth,sun),earth),"explicit planet");
        Check(ReferenceEquals(MapFrame.FindPair(earth,moon,sun),moon),"explicit moon");
        Check(ReferenceEquals(MapFrame.FindPair(moon,null,moon),earth),"moon parent frame");
        Console.WriteLine("PASS solar reference only on planet exit, and reference pairing with/without a target");
        ForecastChecks(sys,earth,moon);
        TestMutual(sys,earth,moon,sun);
        TestViewAndWarp(sys,earth,moon);
        TestTimeline(sys,earth,moon,sun);
        TestMission(sys);
        double maxError = 0;
        for (int i = 0; i < 120; i++)
        {
            double t = i * 10003.25;
            Double2 rel = moon.orbit.GetLocation(t).position;
            Double2 craft = rel * 0.85;
            Double2 a = Extra(f,sys,earth,t,craft) + f.FrameAcceleration + earth.GetGravity(craft);
            Double2 b = Extra(f,sys,moon,t,craft-rel) + f.FrameAcceleration + moon.GetGravity(craft-rel);
            maxError = Math.Max(maxError, (a-b).magnitude);
            Check(maxError < 1e-10, "Earth/Moon continuity");
        }
        Console.WriteLine("PASS Example: {0} bodies, 120 Earth/Moon frame comparisons; max error {1:E3} m/s^2",sys.Count,maxError);
        foreach (var p in sys.Values) Extra(f,sys,p,123.45,new Double2(150000,20000));
        var launch = Extra(f,sys,earth,0,new Double2(0,355000));
        Check(launch.magnitude > 0 && launch.magnitude < 0.01, "LEO magnitude");
        Console.WriteLine("PASS all origins; Earth sample at t=0, r=355 km: {0:E4} m/s^2 extra",launch.magnitude);

        // Follow two initially identical low orbits with the same fixed steps.
        // This is a numerical comparison, not a Unity physics session.
        double separation = Fly(f,sys,earth,30);
        double finer = Fly(f,sys,earth,60);
        Check(separation > 0.1 && Math.Abs(separation-finer) < 0.001*finer, "trajectory convergence");
        Console.WriteLine("PASS 600 s coast: separation {0:F4} m at 30 Hz and {1:F4} m at 60 Hz",separation,finer);
    }

    static void CheckEscapeCorridor(FlybyBody earth,Encounter burn)
    {
        var path=new State[BurnOrbit.Segments+1];
        var blue=BurnOrbit.Local(burn,earth.Mu,earth.Radius,earth.Maximum/0.85,path);
        double floor=earth.Radius+30000;
        var band=new CorridorProfile(path,earth.Mu,floor,10);
        Check(blue!=null && band.Widest>0 && (path[120].R-path[0].R).magnitude>earth.Radius,
            "guide leaves parking orbit");
        int covered=0;
        for(int i=0;i<blue.Length;i++)
        {
            var slice=band.Sections[i];
            var vertex=LaunchCorridor.Vertex(slice,0);
            Check((vertex-blue[i]).magnitude<Math.Max(0.001,blue[i].magnitude*1e-6),"ribbon centered on dashed line");
            if(i>0) Check(path[i].Time>path[i-1].Time,"escape time increasing");
            if(!(slice.Left>0 && slice.Right>0)) continue;
            covered++;
            foreach(double offset in new[]{-slice.Left,0.5*slice.Right,slice.Right})
            {
                var state=path[i];
                state.R+=slice.Normal*offset;
                Check(state.R.magnitude>floor && slice.Cost(state)<=10.000001,"feasible two-impulse trim");
            }
        }
        Check(covered>230 && band.Sections[256].Right==0,"continuous budget envelope and closed tip");
        var s=band.Sections[60];
        var v=path[60];
        v.R+=s.Normal*(s.Right*0.6);
        Check(band.AtShip(v,10,out _,out _,out var ok) && ok,"inside with nominal velocity");
        v.V=-v.V;
        Check(band.AtShip(v,10,out _,out _,out ok) && !ok,"same position with wrong velocity cannot be green");
        v=path[60]; v.R+=s.Normal*(s.Right*2);
        Check(!band.AtShip(v,10,out _,out _,out _),"outside ribbon");
        var narrow=new CorridorSection(path[60],band.End,earth.Mu,floor,2);
        var zero=new CorridorSection(path[60],band.End,earth.Mu,floor,0);
        var wide=new CorridorSection(path[60],band.End,earth.Mu,floor,double.PositiveInfinity);
        Check(narrow.Left<s.Left && narrow.Right<s.Right && narrow.Right>0 && zero.Right==0 &&
            wide.Right>=s.Right && GravityField.Finite(wide.Right),"width follows reserve");
        var p=new MissionPlan(2);
        p.Events[0]=burn;
        p.Events[1]=new Encounter(1,Maneuver.Capture,band.End+1,50000,1,0,-4);
        Check(CorridorProfile.Spare(p,10)==6,"departure excluded, future burn reserved");
        p.Charge(1,5);p.Charge(-1,3);
        Check(CorridorProfile.Spare(p,10)==2 && CorridorProfile.Spare(p,5)==0,"measured spending shrinks ribbon");
        foreach(bool linear in new[]{false,true})
        for(int n=-100;n<=100;n++)
        {
            var shade=LaunchCorridor.Shade(n/100f,linear);
            Check(shade.r==shade.g && shade.g==shade.b && shade.a>=0 && shade.a<=0.079f,
                "neutral corridor with low opacity");
            double value=shade.r*shade.a;
            if(linear) value=value<=0.0031308 ? 12.92*value : 1.055*Math.Pow(value,1.0/2.4)-0.055;
            Check(Math.Abs(value*255-Math.Max(0,Math.Abs(n)-60)*0.5)<0.001,
                "symmetric black center and dark gray edges");
        }
        Console.WriteLine("PASS 0.8.10 corridor gradient 0 to 20/255, gamma and linear");
        Console.WriteLine("PASS 0.8.9 blue escape ribbon, {0}/256 samples, 10 m/s reserve, width {1:F0} m at burn and {2:F0} m at sample 60",
            covered,band.Sections[0].Left+band.Sections[0].Right,s.Left+s.Right);
        var cruise=new State[path.Length];
        var transfer=BurnOrbit.TransferPath(burn.Cruise,cruise);
        var leg=new CorridorProfile(cruise,burn.Cruise.Mu,0,10);
        var half=leg.Sections[128];
        Check(half.Right>0 && half.Left>0 && (LaunchCorridor.Vertex(half,0)-transfer[128]).magnitude<1 &&
              leg.AtShip(cruise[128],10,out _,out _,out ok) && ok,"solar arc");
        Console.WriteLine("PASS 0.8.9 solar transfer uses its own frame and velocity");
    }

    static void CheckFlightMarker()
    {
        Check(ManeuverGuide.Label(Maneuver.Departure,false,1827.01)=="Δv 1827 m/s" &&
            ManeuverGuide.Label(Maneuver.Correction,false,0.41836)=="Δv 0.418 m/s" &&
            ManeuverGuide.Label(Maneuver.Correction,false,0.00022)=="Δv <0.001 m/s","readable marker precision");
        Check(ManeuverGuide.Cue(false,1827) && ManeuverGuide.Cue(false,0.0002) &&
            !ManeuverGuide.Cue(true,0) && !ManeuverGuide.Cue(false,0),
            "shaft and head for all pending maneuvers only");
        Console.WriteLine("PASS 0.8.8 compact label and visible direction during planning");
    }

    static void CheckBurnMeter()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        foreach(var module in new[]{typeof(SFS.Parts.Modules.EngineModule),typeof(SFS.Parts.Modules.RcsModule)})
        {
            var hook=module.GetMethod("FixedUpdate",flags);
            Check(hook!=null && hook.GetParameters().Length==0 && hook.ReturnType==typeof(void),"propulsion callback");
            var name=module.Name=="EngineModule" ? "Engine" : "Rcs";
            var before=typeof(BurnMeter).GetMethod(name).GetParameters();
            Check(before[0].ParameterType==module && before[1].IsOut &&
                before[1].ParameterType==typeof(BurnMeter.Sample).MakeByRefType(),"propulsion sample prefix");
        }
        Check(typeof(BurnMeter).GetMethod("After").GetParameters()[0].ParameterType==typeof(BurnMeter.Sample) &&
            typeof(UnityEngine.Rigidbody2D).GetProperty("totalForce").PropertyType==typeof(UnityEngine.Vector2),
            "Unity force sample API");
        var first=new Encounter(0,Maneuver.Departure,10000,37000,1,0,1113);
        var meter=new BurnProgress(first);
        Check(!meter.Ready(9879) && meter.Ready(9880) && meter.Ready(10120) &&
            !meter.Ready(10121) && meter.Remaining==1113,"automatic window bounds");
        meter.Record(9000,0,500,1,1);
        meter.Record(9990,0,0,5,0.02);
        meter.Record(9990,500,0,5,0.02);
        meter.Record(9990,0,double.NaN,1,0.02);
        meter.Record(9990,0,500,0,0.02);
        Check(!meter.Started && meter.Remaining==1113,"no early, coasting, perpendicular or invalid credit");
        for(int i=0;i<500;i++) meter.Record(9990+i*0.02,0,240,4,0.02);
        Check(meter.Started && Math.Abs(meter.Remaining-513)<1e-7,"force * dt / mass");
        meter.Record(10001,0,60,3,0.05);
        meter.Record(10001,0,-60,3,0.05);
        Check(Math.Abs(meter.Remaining-513)<1e-7,"opposing thrusters cancel");
        meter.Record(10015,0,2565,2.5,0.5);
        Check(meter.Remaining<1e-7 && Math.Abs(meter.Fraction-1)<1e-7,"pause, mass and step changes");
        meter.Record(10016,0,80,2,0.05);
        Check(meter.Remaining==0 && meter.Fraction==1 && Math.Abs(meter.Excess-2)<1e-7,"overshoot");
        meter.Record(10016,0,-100,2,0.1);
        Check(Math.Abs(meter.Remaining-3)<1e-7,"backward burn undoes credit");
        meter.Record(11000,0,500,1,1);
        Check(Math.Abs(meter.Remaining-3)<1e-7,"ignore unrelated later burn");
        meter.Toggle(11000);
        meter.Record(11000,0,10,1,0.1);
        Check(Math.Abs(meter.Remaining-2)<1e-7,"manual resume");
        meter.Toggle(11001);
        Check(!meter.Started && meter.Remaining==1113 && meter.Fraction==0,"reset stage");
        Console.WriteLine("PASS 0.8.1 engine and RCS signatures, 1113 m/s counter, coast, mass, directions, reset and overshoot");

        var plan=new MissionPlan(3);
        plan.Events[0]=first;
        plan.Events[1]=new Encounter(1,Maneuver.Capture,99999,30000,1,Math.PI/2,-60);
        plan.Events[2]=new Encounter(2,Maneuver.Flyby,100000,30000,1,0,0.001);
        var log=new BurnMeter.Log(plan);
        var a=(Rocket)FormatterServices.GetUninitializedObject(typeof(Rocket));
        var b=(Rocket)FormatterServices.GetUninitializedObject(typeof(Rocket));
        var brake=log.For(a,1);
        brake.Toggle(900);
        brake.Toggle(900);
        Check(!brake.Ready(900),"cancel manual sampling");
        brake.Toggle(900);
        brake.Record(900,200,0,2,0.2);
        var coast=log.For(a,2);
        coast.Toggle(100000);
        coast.Record(100000,100,100,1,1);
        Check(coast.Remaining==0 && !coast.Started && coast.Fraction==0,"no burn pass");
        Check(log.For(a,0).Remaining==1113 && log.For(b,1).Remaining==60 && log.For(a,1).Remaining==40,
            "retrograde manual booking, per-ship and per-event histories");
        Console.WriteLine("PASS 0.8.1 manual braking, cancellation, no-burn flyby and isolated stage counters on two ships");
        int active=log.Active(a,2,first.Time+1);
        Check(active==0,"departure stays live while viewing another event");
        var tracked=log.For(a,active);
        tracked.Record(first.Time+1,0,1113,1,1);
        tracked.Target(new Double2(30,40));
        Check(log.Active(a,1,first.Time+2)==0 && tracked.Remaining==50 && tracked.Started &&
            log.For(b,0).Remaining==1113,"projected zero cannot hide a lateral miss or affect other rockets");
        var red=FlightPanel.BurnColor(0); var amber=FlightPanel.BurnColor(0.5); var green=FlightPanel.BurnColor(1);
        Check(red.r>red.g && amber.g>red.g && green.r<green.g && green.g>amber.g,"burn gradient");
        Console.WriteLine("PASS 0.8.5 display-independent sampling, vector residual, red to green progress and ship isolation");
        var nearby=new MissionPlan(3);
        nearby.Events[0]=first;
        nearby.Events[1]=new Encounter(1,Maneuver.Capture,10010,30000,1,0,-60);
        nearby.Events[2]=new Encounter(-1,Maneuver.Correction,10100,1,1,0,1){Correction=new Double2(1,0)};
        var earth=Body("Earth",1);var venus=Body("Venus",1);var star=Body("Sun",1);
        var hosts=new[]{earth,venus,star};
        var history=new BurnMeter.Log(nearby);
        Check(history.Active(a,0,10000,hosts,venus)==1 && history.Active(a,1,10010,hosts,earth)==0,
            "selected event on another planet cannot shadow a local burn");
        Check(history.Active(a,0,10060,hosts,star)==2,"correction eligible after changing local frame");
        history.For(a,2).Record(10210,0.2,0,1,1);
        Check(history.Active(a,1,10260,hosts,star)==2 && history.Active(a,1,10331,hosts,star)<0,
            "track long thrust beyond original window and expire when idle");
        Check(history.Active(b,0,10000,hosts,earth)==0,"separate active windows per ship");
        nearby.Charge(0,1200);nearby.Charge(-1,double.NaN);
        Check(nearby.Spent==0 && !nearby.SpendingChanged,"initial departure excluded");
        nearby.Charge(2,0.2);nearby.Charge(-1,0.3);
        Check(nearby.Spent==0.5 && nearby.SpendingChanged,"scheduled and off-window accounting");
        Console.WriteLine("PASS 0.8.7 overlapping burns, cross-body priority, long manual thrust and spend tracking");
        var launchWindow=new MissionPlan(3){Open=1000,Close=25000};
        Array.Copy(plan.Events,launchWindow.Events,3);
        var book=new BurnMeter.Log(launchWindow);
        Check(book.Active(a,2,999,hosts,earth)<0 && book.Active(a,2,1000,hosts,earth)==0 &&
            book.Active(a,2,1000,hosts,venus)<0 && book.Active(a,2,24999,hosts,earth)==0,
            "stage zero armed at opening even while browsing another event");
        var early=book.For(a,0);
        Check(!early.Visible(1000),"no idle overlay days before the burn");
        early.Record(1000,-300,0,2,0.1,new State(1000,new Double2(0,350000),new Double2(-1500,0)));
        early.Record(1000.1,-100,0,2,0.1);
        Check(early.Started && early.Visible(1000.1) && early.WindowBurn && early.Delivered==20 &&
            early.Ignition?.Time==1000 && early.Remaining==1093 && book.Active(a,1,1001,hosts,earth)==0,
            "first fixed tick, tangential impulse and route-tab continuity");
        var retimed=new BurnProgress(new Encounter(0,Maneuver.Departure,1000,37000,1,Math.PI/2,1100),launchWindow);
        retimed.ContinueFrom(early);
        Check(retimed.Started && !retimed.WindowBurn && retimed.Remaining==1080,"retiming preserves measured thrust");
        Check(book.Active(b,1,25000,hosts,earth)==0 && book.Active(b,1,25000.1,hosts,earth)<0,
            "close inclusive without starting late");
        var late=book.For(b,0);
        late.Record(25000,0,100,2,0.1);
        late.Record(25001,0,200,2,0.1);
        Check(late.Delivered==15 && late.Ready(25121) && !late.Ready(25122),"finish in-progress burn after close");
        Check(!book.For(b,1).Ready(1000) && !book.For(b,2).Ready(1000),"other maneuvers keep local timing");
        Console.WriteLine("PASS 0.8.8 full launch window, second tab, initial impulse carried once and late cutoff");
        var offAxis=new BurnProgress(first,launchWindow);
        offAxis.Record(2000,100,0,2,0.1,new State(2000,new Double2(350000,0),new Double2(0,1500)));
        Check(offAxis.Started && offAxis.WindowBurn && offAxis.Applied==5 && offAxis.Remaining==1113,
            "show perpendicular thrust without crediting it as prograde");
        offAxis.Record(2001,0,200,2,0.1);
        Check(offAxis.Applied==15 && offAxis.Remaining==1103,"signed remaining and total engine delta-v");
        offAxis.Toggle(2002);
        Check(!offAxis.Started && !offAxis.WindowBurn && offAxis.Applied==0 && !offAxis.Ignition.HasValue,
            "reset clears measured window state");
        Console.WriteLine("PASS 0.8.8 off-axis launch, measured vs useful impulse and reset");
    }

    static void TestMission(Dictionary<string,Planet> sys)
    {
        var earth=sys["Earth"];
        var star=sys["Sun"];
        var moon=sys["Moon"];
        MapFrame.Camera=MapFrame.Tracking.Free;
        MapFrame.Select(earth);
        Check(MapFrame.Camera==MapFrame.Tracking.Free,"reference leaves camera free");
        MapFrame.SwitchCamera();
        MapFrame.Select(moon);
        Check(MapFrame.Camera==MapFrame.Tracking.Ship,"map selection preserves ship tracking");
        MapFrame.SwitchCamera();
        var order=new VisitOrder{Origin=earth};
        Check(ReferenceEquals(VisitOrder.Primary(moon),earth) && ReferenceEquals(VisitOrder.Primary(star),null),
            "planet of departure");
        order.Stops.Add(new Visit(earth));
        Check(order.Valid(),"repeated planet without intermediate stop");
        order.Stops[0].Cycle();
        order.Stops.Add(new Visit(sys["Venus"]));
        Check(order.Move(1,-1) && order.Valid() && ReferenceEquals(order.Stops[1].Body,earth) &&
            order.Stops[1].Mode==Arrival.Orbit && order.Stops[0].Mode==Arrival.Flyby,"planet reorder and revisit");
        order.Stops.Add(new Visit(moon));
        Check(!order.Valid(),"mixed primary rejected");
        Console.WriteLine("PASS 0.7.9 free/ship camera, planet order, return flyby and departure planet");

        foreach(int sign in new[]{1,-1})
        foreach(double e in new[]{0.0,0.31,0.74})
        foreach(double period in new[]{0.04,0.25,0.45,0.69,0.94})
        {
            var p=Body("Test",1e10);
            Link(p,star,earth.orbit.sma,e,0.72,sign);
            var model=new FlybyBody(p,p.orbit,0);
            double t=116600,dt=period*2*Math.PI/Math.Abs(model.Rate);
            var a=p.orbit.GetLocation(t);
            var b=p.orbit.GetLocation(t+dt);
            Check((a.position-model.At(t).R).magnitude<0.01,"mission orbit position");
            Check(Transfer.Lambert(star.mass,star.Radius,a.position,b.position,dt,sign,out var v1,out var v2) &&
                (v1-a.velocity).magnitude<0.001 && (v2-b.velocity).magnitude<0.001,"Lambert direct transfer");
        }
        // Exact parabolic motion from periapsis to true anomaly 90 degrees.
        Check(Transfer.Lambert(1,0.1,new Double2(1,0),new Double2(0,2),4*Math.Sqrt(2)/3,1,
            out var parabolic,out _) && Math.Abs(parabolic.y-Math.Sqrt(2))<1e-7,"parabolic Lambert solution");
        Check(!Transfer.Lambert(1,0.1,new Double2(1,0),new Double2(1,0),1,1,out _,out _),"coincident positions");
        // Hyperbola with eccentricity 2, |a|=1 and true anomaly 90°.
        Check(Transfer.Lambert(1,0.1,new Double2(1,0),new Double2(0,3),
            2*Math.Sqrt(3)-Math.Log(2+Math.Sqrt(3)),1,out var hyperbolic,out _) &&
            Math.Abs(hyperbolic.y-Math.Sqrt(3))<1e-7,"hyperbolic Lambert solution");
        Check(!Transfer.Lambert(1,0.95,new Double2(1,0),new Double2(0,1),0.25,1,out _,out _),
            "reject central-body collision");
        Console.WriteLine("PASS 0.7.9 Lambert vs SFS: 30 elliptic arcs, both directions, parabolic and hyperbolic checks");

        FlybyBody BodyAt(string key)
        {
            Planet p=sys[key];
            double multiplier=key=="Earth" || key=="Mars" ? 2.5 : key=="Jupiter" || key=="Saturn" ? 1.5 : 2;
            double saved=p.SOI;
            p.SOI=Kepler.GetSphereOfInfluence(p.orbit.sma,p.mass,star.mass,multiplier);
            try { return new FlybyBody(p,p.orbit,key=="Earth" ? 30000 : key=="Mars" ? 20000 : 100000); }
            finally { p.SOI=saved; }
        }
        var route=Array.ConvertAll(new[]{"Earth","Jupiter","Saturn","Uranus","Neptune"},BodyAt);
        double start=831717143.5556171;
        TestImpulse(sys,BodyAt,star,start);
        TestReturns(sys,BodyAt,star,start);
        TestGuidance(sys,BodyAt,star,start);
        var search=new MissionPlanner(route,star.mass,star.Radius+300000,start,10*ForecastTime.Year,40000);
        var plan=search.Search();
        Check(plan!=null && plan.Events.Length==5 && plan.Open>=start && plan.Close<=start+10*ForecastTime.Year &&
            plan.Open<=plan.Departure && plan.Close>=plan.Departure && plan.Close-plan.Open>1,"launch interval");
        double dv=0,worst=0;
        for(int i=0;i<plan.Events.Length;i++)
        {
            var hit=plan.Events[i];
            if(i>0) Check(hit.Time>plan.Events[i-1].Time,"chronological visits");
            if(i+1<route.Length)
            {
                // Reconstruct the outgoing asymptote using the reported burn
                // direction. Propagate it with the game's own Kepler solver.
                var point=route[i].At(hit.Time);
                double alpha=hit.Angle*Math.PI/180+hit.Sense*(Math.PI/2+
                    Transfer.HalfTurn(route[i].Mu,route[i].Radius+hit.Altitude,hit.Outgoing*hit.Outgoing));
                var v=point.V+new Double2(Math.Cos(alpha),Math.Sin(alpha))*hit.Outgoing;
                var arc=new Orbit(new Location(hit.Time,star,point.R,v),true,false);
                double end=plan.Events[i+1].Time;
                var observed=arc.GetLocation(end);
                var destination=route[i+1].At(end);
                worst=Math.Max(worst,(observed.position-destination.R).magnitude);
                Check(Math.Abs((observed.velocity-destination.V).magnitude-plan.Events[i+1].Incoming)<0.001,
                    "encounter speed vs SFS");
            }
            if(i>0 && i<route.Length-1)
            {
                double r=hit.Altitude+route[i].Radius;
                Check(r>=route[i].Minimum && r<=route[i].Maximum,"flyby altitude");
                double kick=Math.Sqrt(hit.Outgoing*hit.Outgoing+2*route[i].Mu/r)-
                    Math.Sqrt(hit.Incoming*hit.Incoming+2*route[i].Mu/r);
                Check(Math.Abs(kick-hit.Burn)<0.0001,"periapsis impulse");
            }
            dv+=Math.Abs(hit.Burn);
        }
        Check(plan.Cost>0 && plan.Cost<2000 && Math.Abs(dv-plan.Cost)<1e-8 &&
            plan.Events[4].Burn==0,"sum of burns, no capture at last flyby");
        for(int i=0;i<=256;i++)
        {
            double t=plan.Open+(plan.Close-plan.Open)*i/256;
            var actual=search.AtLaunch(t);
            Check(actual!=null && actual.Cost<=plan.Cost*1.05 &&
                Math.Abs(actual.Duration-plan.Duration)<1e-4,"window and fixed leg times");
        }
        Check(!search.Within(plan.Open-1) && !search.Within(plan.Close+1),"window edges");
        Console.WriteLine("Voyager max endpoint error vs SFS: {0:F2} m",worst);
        Check(worst<1000,"predicted planet positions vs SFS");
        Console.WriteLine("PASS 0.7.9 Voyager 4 stops, {0} trials, {1:F1} m/s, {2:F2} h window, 257 tested dates",
            plan.Evaluations,plan.Cost,(plan.Close-plan.Open)/3600);
        var direct=new MissionPlanner(new[]{BodyAt("Earth"),BodyAt("Mars")},star.mass,star.Radius,start,
            ForecastTime.Year,40000);
        Check(direct.Search()?.Events.Length==2,"one planet");
        try { direct.Search(new System.Threading.CancellationToken(true));throw new Exception("ignored cancellation"); }
        catch(OperationCanceledException) { }
        Check(Transfer.Assist(route[1],new Double2(1000,0),new Double2(-1000,0),out _,out _,out _)>0,
            "reject impossible turn through atmosphere");
        Console.WriteLine("PASS 0.7.9 direct Earth-Mars, cancellation and infeasible deflection");
        TestMissionClock(sys,star,start,route);
        TestArrivals(sys,BodyAt,star,start,route);
    }

    static void TestReturns(Dictionary<string,Planet> sys,Func<string,FlybyBody> body,Planet star,double start)
    {
        var path=new[]{body("Earth"),body("Venus"),body("Venus")};
        var solver=new MissionPlanner(path,star.mass,star.Radius,start,30*ForecastTime.Year,35000,
            null,true,Priority.Custom,5);
        var p=solver.Search();
        Check(p!=null && p.Events.Length==3 && p.Committed()<=5,"two consecutive Venus encounters");
        var first=p.Events[1];
        var arc=first.Cruise;
        double turns=(arc.End-arc.Start.Time)*Math.Abs(path[1].Rate)/(2*Math.PI);
        Check(turns>=0.999999 && Math.Abs(turns-Math.Round(turns))<1e-6 && first.Outgoing>1 &&
            arc.At(arc.End,out var arrival) && (arrival.R-arc.Start.R).magnitude<2 &&
            (arrival.V-arc.Start.V).magnitude<0.01 && BurnOrbit.TransferPath(arc)?.Length>100,
            "resonant transfer closes at nonzero excess velocity");
        Check(!Transfer.Return(star.mass,star.Radius,path[1],path[1].At(start),0.5/7,out _,out _),
            "reject co-orbit with identical velocity");
        Console.WriteLine("PASS 0.8.6 Earth-Venus-Venus, {0:0} planet revolution(s), {1:F2} m/s excess",turns,first.Outgoing);

        var sat=body("Saturn");
        var flyby=new Encounter(4,Maneuver.Flyby,start,52517155,1,5.65,0,848,848);
        var entrySamples=new State[BurnOrbit.Segments+1];
        var exitSamples=new State[BurnOrbit.Segments+1];
        var approach=BurnOrbit.Approach(flyby,sat.Mu,sat.Radius,sat.Maximum/0.85,entrySamples);
        var exit=BurnOrbit.Local(flyby,sat.Mu,sat.Radius,sat.Maximum/0.85,exitSamples);
        Check(approach!=null && exit!=null && (approach[0]-exit[0]).sqrMagnitude<0.01 &&
            (approach[80]-exit[80]).sqrMagnitude>1000 &&
            !BurnOrbit.ShowCommand(start+90000,start,false,false),"past flyby, two branches and no stale command");
        Console.WriteLine("PASS 0.8.6 Saturn approach and departure at the same periapsis");
        var incomingBand=new CorridorProfile(entrySamples,sat.Mu,sat.Radius,10);
        Check(entrySamples[80].Time<start && exitSamples[80].Time>start &&
            (entrySamples[0].V-exitSamples[0].V).magnitude<1e-5 &&
            incomingBand.Sections[80].Left>0 && incomingBand.Sections[80].Right>0 &&
            incomingBand.Sections[0].Left==0 && incomingBand.Sections[0].Right==0,
            "approach narrows toward, not away from, the upcoming encounter");
        Console.WriteLine("PASS 0.8.9 Saturn ribbon follows the approach toward periapsis");

        var model=new Ephemeris(sys,star);
        int v=Array.FindIndex(model.Bodies,b=>b.Name=="Venus");
        var sim=new Propagator(model);
        sim.At(first.Time);
        var radial=first.Radial;
        var expected=new State(first.Time,sim.Offset(v)+first.Position(path[1].Radius),
            sim.RelativeVelocity(v)+new Double2(-radial.y,radial.x)*(first.Sense*
            Math.Sqrt(first.Incoming*first.Incoming+2*path[1].Mu/(path[1].Radius+first.Altitude))));
        var ship=expected;
        double from=expected.Time-Math.Min(86400*2,(expected.Time-p.Departure)*0.35);
        while(ship.Time>from) Check(sim.Backstep(ref ship,from,0.016),"reverse encounter");
        ship.V+=new Double2(0.4,-0.2);
        var aim=solver.Correct(p,ship,model,null,5);
        Check(aim.Plan!=null && aim.First==1 && aim.Plan.Committed()<=5,"N-body adjustment within budget");
        var repeat=solver.Correct(aim.Plan,ship,model,null,5);
        Check(repeat.Plan!=null && repeat.Plan.Events.Length==aim.Plan.Events.Length &&
            Math.Abs(repeat.Plan.Committed()-aim.Plan.Committed())<1e-6,"replace unflown corrections on retry");
        var early=aim.Plan.Snapshot();
        early.Charge(aim.First,0.125);
        var replaced=solver.Correct(early,ship,model,null,5);
        Check(replaced.Plan!=null && replaced.First==aim.First &&
            replaced.Plan.Events.Length==repeat.Plan.Events.Length && replaced.Plan.Spent==0.125 &&
            Math.Abs(replaced.Plan.Committed()-repeat.Plan.Committed()-0.125)<1e-6,
            "replace early, partially executed trim without duplicating its reservation");
        var again=solver.Correct(replaced.Plan,ship,model,null,5);
        Check(again.Plan!=null && again.Plan.Spent==0.125 &&
            Math.Abs(again.Plan.Committed()-replaced.Plan.Committed())<1e-6,"repeat tune does not duplicate charge");
        Console.WriteLine("PASS 0.8.7 early manual course adjustment, two retries, charged once");
        var over=aim.Plan.Snapshot();
        over.Extra=4.999;
        var rejected=solver.Correct(over,ship,model,null,5);
        Check(rejected.Plan==null && rejected.Cost>5 && !over.CanSpend(1,0.1,5),"respect earlier manual burns");
        var replay=ship;
        for(int i=1;i<aim.Plan.Events.Length && aim.Plan.Events[i].Kind==Maneuver.Correction;i++)
        {
            var impulse=aim.Plan.Events[i];
            Check(sim.Advance(ref replay,impulse.Time,12000) &&
                ScheduledImpulse.Validate(impulse,replay,star.mass,star.Radius),"real correction timing and state");
            replay.V+=impulse.Correction;
        }
        Check(sim.Advance(ref replay,expected.Time,12000),"flight after trim");
        double miss=Math.Abs((replay.R-sim.Offset(v)).magnitude-path[1].Radius-first.Altitude);
        Check(miss<Math.Max(100,0.004*(path[1].Radius+first.Altitude)),"Venus arrival after full numerical replay");
        Console.WriteLine("PASS 0.8.6 N-body retarget, repeated tuning and hard cap, altitude error {0:F2} m",miss);

        var e=new Encounter(-1,Maneuver.Correction,10,1,1,0,1){Correction=new Double2(1,0)};
        var meter=new BurnProgress(e);
        meter.Record(10,1,0.25,1,1);
        Check(meter.Guided && Math.Abs(meter.Remaining-0.25)<1e-8,"perpendicular thrust cannot complete correction");
        meter.Record(10,0,-0.25,1,1);
        Check(meter.Remaining<1e-8,"cancel transverse impulse");
        var options=new MissionOptions();
        options.Solvers[3]=solver;options.Plans[3]=p;
        over.Used[1]=0.02;
        var memory=new MissionMemory {Names=new[]{"Earth","Venus","Venus"},Modes=new Arrival[2],
            Options=options,Selected=over,Choice=3,Limit=5,Parking=35,Stage=1};
        var folder=Path.Combine(AppContext.BaseDirectory,"MissionTests");
        memory.Save(folder,"Venus twice");
        var saved=MissionMemory.Load(folder,"Venus twice");
        Check(saved!=null && Math.Abs(saved.Selected.Spent-5.019)<1e-10 &&
            !saved.Selected.CanSpend(1,0.3,saved.Limit),"restore overrun and block new impulses");
        Console.WriteLine("PASS 0.8.6 transverse corrections, persistent post-departure spending");
    }

    static void TestGuidance(Dictionary<string,Planet> sys,Func<string,FlybyBody> body,Planet star,double start)
    {
        var pair=new[]{body("Earth"),body("Venus")};
        var noOrbit=new MissionPlanner(pair,star.mass,star.Radius,start,10000,31000,new[]{Arrival.Orbit});
        Check(MissionOptions.UntilFound(noOrbit,default,null,0)==null,"reject proven impossible cap");
        // Synthetic exclusion radius makes every trial miss. The worker
        // must start another population rather than reporting failure.
        var job=new MissionPlanner(pair,star.mass,1e15,start,10000,31000);
        job.Counter=new MissionPlanner.Progress();
        using(var cancel=new System.Threading.CancellationTokenSource())
        {
            var worker=System.Threading.Tasks.Task.Run(()=>MissionOptions.UntilFound(job,cancel.Token));
            bool repeats=System.Threading.SpinWait.SpinUntil(()=>job.Counter.Rounds>1,10000);
            cancel.Cancel();
            bool stopped=false;
            try { worker.GetAwaiter().GetResult(); } catch(OperationCanceledException) { stopped=true; }
            Check(repeats && stopped && job.Counter.Trials>0,"retry, progress and user cancel");
        }
        Console.WriteLine("PASS 0.8.5 continuous search, cancellation and impossible capture bound");

        // Earth / Venus / Mercury. State after a finite, imperfect manual
        // burn. Replay at a different integration step and float precision.
        var launch=new Encounter(0,Maneuver.Departure,9056320521.594648,31000,-1,
            188.25924023319908*Math.PI/180,780.1872911646806,0,643.6524827358119);
        var venus=new Encounter(1,Maneuver.Flyby,9059713256.354517,166595.41261020623,1,
            355.43109957605077*Math.PI/180,0,1162.105559737981,1162.1055598400446);
        var mercury=new Encounter(2,Maneuver.Flyby,9061823901.153748,3122.8017803683615,-1,
            208.16068727588367*Math.PI/180,0,2019.5572149523039,0);
        var state=new State(9056320596.97532,new Double2(-348514.26003494114,112835.88179069012),
            new Double2(149.94336462020874,2381.759157061577));
        var model=new Ephemeris(sys,sys["Earth"]);
        var meter=new BurnProgress(launch);
        meter.ObserveDeparture(state.Time,state.V.magnitude,Math.Sqrt(pair[0].Mu/state.R.magnitude));
        Check(meter.Started,"recover pending finite departure");
        var shot=DepartureAim.Solve(model,null,state,launch,venus,"Venus",default,null,mercury,"Mercury");
        Check(shot!=null,"numerical departure solution after manual burn");
        Check(shot.Track(state,out var dv),"vector feedback");
        meter.Target(dv);
        Check(meter.Remaining>34 && meter.Remaining<40 && dv.x>0 && dv.y>0,"remaining velocity at late pass");
        var sim=new Propagator(model);
        Check(sim.Advance(ref state,state.Time+5,128),"five second forecast");
        var finish=DepartureAim.Solve(model,null,state,launch,venus,"Venus",default,shot,mercury,"Mercury");
        Check(finish!=null && finish.FlybyResidual<1000,"assist steering");
        double max=0;
        foreach(double lag in new[]{0,0.01,0.02,0.04,0.1})
        {
            var s=state;
            var replay=new Propagator(model);
            Check(replay.Advance(ref s,s.Time+lag,10),"frame lag");
            Check(finish.Track(s,out var burn),"real-time correction");
            var velocity=s.V+burn;
            s.V=new Double2((float)velocity.x,(float)velocity.y);
            var coast=new CoastTimeline(replay,s);
            for(double t=s.Time+48;t<venus.Time;t+=1500) Check(coast.Advance(t,out _),"warp to Venus");
            Check(coast.Advance(venus.Time,out _),"Venus pass");
            int v=Array.FindIndex(model.Bodies,z=>z.Name=="Venus");
            double miss=(coast.Current.R-replay.Offset(v)-venus.Position(sys["Venus"].Radius)).magnitude;
            max=Math.Max(miss,max);
            Check(miss<20000,"numerical Venus target with float precision");
            replay.Focus=Array.FindIndex(model.Bodies,z=>z.Name=="Mercury");
            replay.Closest=double.PositiveInfinity;
            for(double t=venus.Time+300;t<mercury.Time+140000;t+=1500)
                Check(coast.Advance(t,out _),"coast to second flyby");
            Console.WriteLine("Frame {0}s Venus position error {1:F1} km, Mercury closest altitude {2:F1} km",
                lag,miss/1000,replay.Closest/1000);
            Check(replay.Closest>0 && replay.Closest<15000000,"second flyby");
        }
        Console.WriteLine("PASS 0.8.5 Earth-Venus-Mercury, recovered {0:F2} m/s, five delayed burns, peak Venus error {1:F1} km",
            dv.magnitude,max/1000);
    }

    static void TestImpulse(Dictionary<string,Planet> sys,Func<string,FlybyBody> body,Planet star,double start)
    {
        Check(FlybyBody.ParkingKm(40000,500)==41 && FlybyBody.ParkingKm(0,0)==1 &&
            FlybyBody.ParkingKm(0,1251)==3 && FlybyBody.ParkingKm(30000,300)==31,"atmosphere and terrain");
        var input=new SpeedInput();
        input.Load(500);
        foreach(char c in "5,0359") input.Key(c);
        Check(input.TryRead(out var limit) && limit==5.035,"custom limit decimal comma");
        input.Load(-1); input.Key('0');
        Check(input.TryRead(out limit) && limit==0,"zero cap is distinct from auto");
        input.Key('\b');Check(!input.TryRead(out _),"blank is not zero");
        string[] names={"Earth","Venus","Mars","Venus","Earth"};
        var path=Array.ConvertAll(names,key=>body(key));
        MissionPlanner Make(double h)=>new MissionPlanner(path,star.mass,star.Radius+300000,start,
            FlightPanel.SearchDuration,h,null,false);
        bool invalid=false;
        try { Make(30000); } catch(ArgumentException) { invalid=true; }
        Check(invalid,"reject below atmosphere plus 1 km");
        Console.WriteLine("PASS 0.8.4 parking floor, terrain, zero and fractional custom budgets");
        var choices=MissionOptions.Compare(Make(31000),default,null,5);
        Check(choices!=null && choices.Plans[3]!=null,"find 5 m/s tour");
        var plan=choices.Plans[3];
        var solver=choices.Solvers[3];
        Check(plan.Events.Length==5 && plan.CruiseCost<=5 && plan.Events[0].Burn>500 && solver.Budget==5,
            "only the first burn is excluded");
        for(int i=0;i<=64;i++)
        {
            var shifted=solver.AtLaunch(plan.Open+(plan.Close-plan.Open)*i/64);
            Check(shifted!=null && shifted.CruiseCost<=5.00000001,"entire window respects cap");
        }
        var folder=Path.Combine(AppContext.BaseDirectory,"MissionTests");
        var memory=new MissionMemory {Names=names,Modes=new Arrival[4],Options=choices,Selected=plan,
            Choice=3,Limit=5,Parking=31,Stage=0};
        memory.Save(folder,"Tour 5");
        var saved=MissionMemory.Load(folder,"Tour 5");
        Check(saved!=null && saved.Limit==5 && saved.Choice==3 && saved.Parking==31 &&
            saved.Options.Solvers[3].AtLaunch(plan.Departure).CruiseCost<=5,"restore custom plan");
        Console.WriteLine("PASS 0.8.4 Earth-Venus-Mars-Venus-Earth at 31 km, 65 launch dates and saved limit. Launch {0:F4} m/s, cruise {1:F6} m/s, flight {2:F2} d",
            plan.Events[0].Burn,plan.CruiseCost,plan.Duration/86400);
        var e=plan.Events[0];var next=plan.Events[1];
        var park=new State(e.Time,e.Position(path[0].Radius),e.Thrust*Math.Sqrt(path[0].Mu/(path[0].Radius+e.Altitude)));
        bool Valid(State s)=>ScheduledImpulse.Validate(e,s,path[0].Mu,path[0].Radius);
        Check(Valid(park) && !Valid(new State(e.Time+1,park.R,park.V)) && !Valid(new State(e.Time-1,park.R,park.V)) &&
            !Valid(new State(e.Time,-park.R,park.V)) && !Valid(new State(e.Time,park.R,-park.V)) &&
            !Valid(new State(e.Time,park.R,park.V+e.Thrust*e.Burn)),"clock, location, speed and no second burn");
        var model=new Ephemeris(sys,sys["Earth"]);
        var fit=DepartureAim.Solve(model,null,park,e,next,"Venus");
        Check(fit!=null,"converged departure");
        double Error(State ship,Double2 dv)
        {
            var sim=new Propagator(model);
            ship.V+=dv;
            while(ship.Time<next.Time) if(!sim.Step(ref ship,next.Time,0.008)) return double.PositiveInfinity;
            sim.At(ship.Time);
            return (ship.R-sim.Offset(Array.FindIndex(model.Bodies,z=>z.Name=="Venus"))-next.Position(path[1].Radius)).magnitude;
        }
        var actual=fit.Required(park);
        double before=Error(park,e.Thrust*e.Burn),after=Error(park,actual);
        Console.WriteLine("Venus independent half-step miss {0:F1} m -> {1:F2} m, injection {2:F4} m/s",before,after,actual.magnitude);
        Check(after<before && after<5000,"first target error with half integration step");
        var late=park;
        Check(new Propagator(model).Advance(ref late,e.Time+0.02,20) && Valid(late),"one frame after target");
        var velocity=late.V+fit.Required(late);
        var rounded=new Double2((float)velocity.x,(float)velocity.y);
        double delayed=Error(late,rounded-late.V);
        Console.WriteLine("Venus frame delay and float velocity miss {0:F1} m",delayed);
        Check(delayed<20000,"single precision velocity and frame offset");
        var zero=new MissionPlanner(path,star.mass,star.Radius+300000,start,
            FlightPanel.SearchDuration,31000,null,true,Priority.Custom,0);
        var ballot=zero.Search();
        Check(ballot!=null && ballot.CruiseCost==0 && zero.Reserve==0 &&
            zero.Correct(ballot,ballot.Events[0].Cruise.Start,new Ephemeris(sys,star),null,0).Plan==null,
            "ballistic only, no correction reserve");
        Console.WriteLine("PASS 0.8.4 zero after departure, no extra impulse, delayed frame and float replay");
        var bodies=new MutualSystem(new Ephemeris(sys,star),park.Time-700);
        var dynamicFit=DepartureAim.Solve(model,bodies.Fork(model),park,e,next,"Venus");
        Check(dynamicFit!=null && dynamicFit.Error<10 && bodies.Time==park.Time-700,"moving bodies without live changes");
        var replay=new Propagator(model,bodies.Fork(model));
        var injection=park;
        injection.V+=dynamicFit.Required(park);
        Check(replay.Advance(ref injection,next.Time,24000),"replay corrected departure");
        var target=replay.Offset(Array.FindIndex(model.Bodies,b=>b.Name=="Venus"))+next.Position(path[1].Radius);
        Check((injection.R-target).magnitude<5000,"dynamic first flyby replay");
        Console.WriteLine("PASS 0.8.4 dynamic planets and independent first encounter replay");
        var meter=new BurnProgress(e);
        meter.Finish(actual.magnitude);meter.Finish(333);meter.Toggle(e.Time);meter.Record(e.Time,30,45,1,1);
        Check(meter.Executed && meter.Remaining==0 && !meter.Ready(e.Time) && meter.Delivered==actual.magnitude,"single charge");
        double used=ImpulseFuel.Required(12.83,actual.magnitude,280);
        Check(Math.Abs(9.8*280*Math.Log(12.83/(12.83-used))-actual.magnitude)<1e-8 &&
            double.IsNaN(ImpulseFuel.Required(12,5,0)),"fuel mass and invalid Isp");
        Console.WriteLine("PASS 0.8.4 one-shot meter, timing and state guards, fuel equation and first flyby targeting");
    }

    static void TestMissionClock(Dictionary<string,Planet> sys,Planet star,double start,FlybyBody[] path)
    {
        double span=1000.0*ForecastTime.Year;
        MissionPlanner Direct()=>new MissionPlanner(new[]{path[0],path[4]},star.mass,star.Radius+300000,start,span,37000,null,true);
        var gravity=new MissionPlanner(new[]{path[0],path[1],path[4]},star.mass,star.Radius+300000,start,span,37000,null,true);
        var previous=MissionOptions.Compare(Direct());
        var o=MissionOptions.Compare(Direct(),default,gravity);
        var first=o.Plans[0];
        Check(first.Events.Length==3 && o.Solvers[0].Via=="Jupiter" && FlightPanel.Between(path[0],path[1],path[4]) &&
            first.Cost<1500 && first.Cost<previous.Plans[0].Cost && first.Departure-start<ForecastTime.Year &&
            previous.Plans[0].Departure-start<ForecastTime.Year,"early window and lower-cost extra flyby");
        Check(MissionOptions.Limit(0)==100 && MissionOptions.Limit(1)==500 && double.IsPositiveInfinity(MissionOptions.Limit(2)),
            "three post-departure budgets");
        for(int i=0;i<3;i++)
        {
            var p=o.Plans[i];
            Check(p.Cost>500 && p.CruiseCost<=MissionOptions.Limit(i),"initial burn exempt from cap");
            Console.WriteLine("Neptune {0} wait {1:F4} d, cruise {2:F2} d, total {3:F3} m/s, after {4:F3} m/s, opens +{5:F4} d, closes +{6:F4} d",
                i,(p.Departure-start)/86400,p.Duration/86400,p.Cost,p.CruiseCost,(p.Open-start)/86400,(p.Close-start)/86400);
            for(int j=0;j<=128;j++)
            {
                var shifted=o.Solvers[i].AtLaunch(p.Open+j*(p.Close-p.Open)/128);
                Check(shifted!=null && shifted.CruiseCost<=MissionOptions.Limit(i)+1e-7,"launch cap throughout advertised window");
            }
        }
        var arc=first.Events[0].Cruise;
        Check(arc.At(arc.Start.Time+0.2*(arc.End-arc.Start.Time),out var actual),"sample assisted route");
        actual.V+=new Double2(2500,7500);
        Check(o.Solvers[0].Correct(first,actual,new Ephemeris(sys,star),null,100).Plan==null,"in-flight corrections obey cap");
        Console.WriteLine("PASS 0.8.3 Earth to Neptune, 1000 y, earlier window, optional Jupiter assist, 387 launch dates and three budgets");
        double open=first.Open,departure=first.Departure;
        var earth=sys["Earth"].orbit;
        var moon=sys["Moon"].orbit;
        var earthNow=earth.GetLocation(start).position;
        var moonNow=moon.GetLocation(start).position;
        var expected=earth.GetLocation(open-300).position;
        earth.GetLocation(start);
        double elapsed=open-start-300;
        PlanetEpoch.Set(sys.Values,star,elapsed,start);
        o.Shift(elapsed,first);
        Check(Math.Abs(first.Open-start-300)<0.00001 && Math.Abs(first.Departure-departure+elapsed)<0.00001 &&
            (earth.GetLocation(start).position-expected).magnitude<0.01 &&
            (moon.GetLocation(start).position-moonNow).magnitude<0.00001,"instant five-minute planet offset, no satellite displacement");
        PlanetEpoch.Set(sys.Values,star,elapsed+240,start);
        o.Shift(240,first);
        var num=new Ephemeris(sys,star);
        o.Solvers[0].AlignPlanets(num);
        var moving=new MutualSystem(num,start);
        Check(moving.Time==start && Math.Abs(first.Open-start-60)<0.00001 &&
            (earth.GetLocation(first.Departure).position-first.Events[0].Cruise.Start.R).magnitude<0.1 &&
            first.Events[0].Cruise.Start.Time==first.Departure &&
            o.Solvers[0].AtLaunch(first.Departure)!=null,"instant one-minute orbit phase and recomputable timeline");
        Console.WriteLine("PASS 0.8.3 immediate planet placement at -5 / -1 minutes with stock orbits and dynamic initialization");
        var choice=o.Solvers[0].AtLaunch(first.Open+10);
        Check(choice!=null,"at shifted start");
        var save=new MissionMemory{Names=new[]{"Earth","Neptune"},Modes=new[]{Arrival.Flyby},Options=o,Selected=choice,
            Choice=0,Stage=1,Parking=37,AutoAssist=true,Guide=true,Offset=PlanetEpoch.Offset,AppliedAt=start};
        string folder=Path.Combine(AppContext.BaseDirectory,"MissionTests");
        const string id="Test / Δv, 世界";
        save.Save(folder,id);
        save.Save(folder,id);
        var loaded=MissionMemory.Load(folder,id);
        Check(loaded!=null && loaded.Stage==1 && loaded.Choice==0 && loaded.Limit==-1 && loaded.Guide &&
            loaded.Options.Solvers[0].Compatible(sys,star) && loaded.Options.Solvers[0].BodyName(1)=="Jupiter" &&
            loaded.Selected.Events.Length==choice.Events.Length && loaded.Selected.Events[1].Time==choice.Events[1].Time &&
            loaded.Selected.Events[1].Burn==choice.Events[1].Burn && MissionMemory.Load(folder,id+"2")==null,
            "mission, shifted launch, stage, cost and world isolation");
        PlanetEpoch.Clear();
        Check(loaded.RestorePhase(start+1) && !loaded.RestorePhase(start-1),"only resume the shift after its date");
        loaded.Options.Shift(-loaded.Offset,loaded.Selected);
        var restored=loaded.Options.Plans[0];
        Check((earth.GetLocation(start).position-earthNow).magnitude<0.01 && Math.Abs(restored.Open-open)<1e-5 &&
            Math.Abs(restored.Departure-departure)<1e-5 && loaded.Options.Solvers[0].AtLaunch(departure)!=null &&
            Math.Abs(loaded.Selected.Departure-open-10)<0.0001,"undo offsets and resume at original date without searching");
        Console.WriteLine("PASS 0.8.3 mission disk round trip, selected encounter, window, planet reset and world isolation");
    }

    static void TestArrivals(Dictionary<string,Planet> sys,Func<string,FlybyBody> snapshot,Planet star,
        double start,FlybyBody[] voyager)
    {
        sys["Mars"].data.hasTerrain=true;
        sys["Earth"].data.hasTerrain=true;
        var visit=new Visit(sys["Mars"]);
        visit.Cycle();visit.Cycle();
        Check(visit.Mode==Arrival.Land,"land on terrain");
        visit.Replace(sys["Jupiter"]);
        Check(visit.Mode==Arrival.Orbit,"prevent landing on giant after replacement");
        visit.Cycle();
        Check(visit.Mode==Arrival.Flyby,"cycle gas giant without landing");
        sys["Venus"].data.hasTerrain=true;
        var earth=snapshot("Earth");
        var mars=snapshot("Mars");
        var venus=snapshot("Venus");
        var jupiter=snapshot("Jupiter");
        MissionPlanner Make(FlybyBody[] path,params Arrival[] modes)=>
            new MissionPlanner(path,star.mass,star.Radius+300000,start,10*ForecastTime.Year,40000,modes);
        try { Make(new[]{earth,jupiter},Arrival.Land); throw new Exception("gas giant landing allowed"); }
        catch(ArgumentException) {}

        void Verify(FlybyBody[] path,MissionOptions result,int count)
        {
            Check(result!=null,"mission with requested arrivals found");
            Check(result.First>=0 && result.Plans[2]!=null,"uncapped option always available for these routes");
            for(int option=0;option<3;option++)
            {
                var p=result.Plans[option];
                if(p==null) { Check(option<result.First,"no hole in budgets");continue; }
                Check(p.Events.Length==count && p.Cost>0 && p.Open<=p.Departure && p.Departure<=p.Close,"event count and window");
                Check(p.CruiseCost<=MissionOptions.Limit(option),"post-departure budget");
                double sum=0;
                for(int i=0;i<count;i++)
                {
                    var e=p.Events[i];
                    var b=path[e.Body];
                    double r=b.Radius+e.Altitude;
                    Check(e.Angle>=0 && e.Angle<360 && Math.Abs(e.Position(b.Radius).magnitude-r)<1e-5,"marker radius");
                    Check(Math.Abs(e.Thrust.x*e.Radial.x+e.Thrust.y*e.Radial.y)<1e-9 &&
                        Math.Abs(Transfer.Cross(e.Radial,e.Thrust)-(e.Coasting ? 0 : Math.Sign(e.Burn)*e.Sense))<1e-9,
                        "tangential burn and braking arrow");
                    if(i>0) Check(e.Time>=p.Events[i-1].Time,"maneuvers in time order");
                    if(e.Kind==Maneuver.Departure && i>0)
                    {
                        var prev=p.Events[i-1];
                        double phi=prev.Angle*Math.PI/180+e.Sense*Math.Sqrt(b.Mu/(r*r*r))*(e.Time-prev.Time);
                        Check((e.Radial-new Double2(Math.Cos(phi),Math.Sin(phi))).magnitude<1e-5,"parking phase continuity");
                    }
                    if(e.Kind==Maneuver.Departure || (e.Kind==Maneuver.Flyby && i<count-1))
                    {
                        var next=p.Events[i+1];
                        var dest=path[next.Body];
                        var a=b.At(e.Time);
                        var z=dest.At(next.Time);
                        Check(Transfer.Lambert(star.mass,star.Radius,a.R,z.R,next.Time-e.Time,
                            Math.Sign(earth.Rate),out var v1,out var v2),"rebuild leg");
                        double beta=next.Angle*Math.PI/180+next.Sense*(Math.PI/2-
                            Transfer.HalfTurn(dest.Mu,dest.Radius+next.Altitude,next.Incoming*next.Incoming));
                        Check((new Double2(Math.Cos(beta),Math.Sin(beta))*next.Incoming+z.V-v2).magnitude<0.02,
                            "incoming asymptote and marker position");
                        double alpha=e.Angle*Math.PI/180+e.Sense*(Math.PI/2+Transfer.HalfTurn(b.Mu,r,e.Outgoing*e.Outgoing));
                        Check((new Double2(Math.Cos(alpha),Math.Sin(alpha))*e.Outgoing+a.V-v1).magnitude<0.02,
                            "outgoing asymptote and marker position");
                    }
                    if(e.Kind==Maneuver.Capture)
                        Check(e.Burn<0 && Math.Abs(Math.Sqrt(e.Incoming*e.Incoming+2*b.Mu/r)+e.Burn-
                            Math.Sqrt(b.Mu/r))<0.0001,"capture ends in circular orbit");
                    if(e.Kind==Maneuver.Touchdown)
                    {
                        var descent=p.Events[i-1];
                        double top=b.Radius+descent.Altitude;
                        double u=Math.Sqrt(descent.Incoming*descent.Incoming+2*b.Mu/top)+descent.Burn;
                        Check(e.Altitude==0 && e.Burn<0 && Math.Abs(top*u+b.Radius*e.Burn)<0.1 &&
                            (e.Radial+descent.Radial).magnitude<1e-7,"landing ellipse and surface braking");
                    }
                    sum+=Math.Abs(e.Burn);
                }
                Check(Math.Abs(sum-p.Cost)<1e-6,"sum of event impulses");
                foreach(double t in new[]{p.Open,p.Departure,p.Close})
                {
                    var shifted=result.Solvers[option].AtLaunch(t);
                    Check(shifted!=null && shifted.Cost<=p.Cost*1.05 && shifted.Events.Length==count,"adjusted launch");
                }
                Console.WriteLine("Plan {0} {1}: {2:F2} m/s, {3:F3} d, window {4:F1} h",
                    count,(Priority)option,p.Cost,p.Duration/86400,(p.Close-p.Open)/3600);
            }
        }
        var direct=new[]{earth,mars};
        foreach(Arrival mode in Enum.GetValues(typeof(Arrival)))
        {
            var options=MissionOptions.Compare(Make(direct,mode));
            Verify(direct,options,mode==Arrival.Land ? 3 : 2);
            var last=options.Plans[options.First].Events[1];
            Check(mode==Arrival.Flyby ? last.Coasting && last.Burn==0 : last.Burn<0,"terminal encounter");
            if(mode==Arrival.Flyby) Check(options.Plans[2].Duration<options.Plans[0].Duration,"faster alternative");
            if(mode==Arrival.Land) Check(options.First==2,"reject impossible low budgets for landing");
            if(mode==Arrival.Flyby)
            {
                var search=options.Solvers[0];
                var window=options.Plans[0];
                var origin=sys["Earth"];
                var model=new Ephemeris(sys,origin);
                double time=window.Departure;
                double radius=earth.Radius+40000, speed=Math.Sqrt(earth.Mu/radius);
                double period=2*Math.PI*radius/speed;
                var burn=window.Events[0];
                {
                    var position=burn.Position(earth.Radius);
                    var tangent=burn.Thrust*speed;
                    Check(search.LaunchAtState(window,new State(time,position,tangent))!=null &&
                        search.LaunchAtState(window,new State(time,-position,tangent))==null &&
                        search.LaunchAtState(window,new State(time,position,-tangent))==null &&
                        search.LaunchAtState(window,new State(time,position*1.003,tangent))==null &&
                        search.LaunchAtState(window,new State(time,position,tangent*1.011))==null,
                        "only feasible prograde parking states align");
                    Check(search.LaunchAtState(window,new State(window.Close+1,position,tangent))==null,
                        "closed window prevents automatic departure shift");
                    CheckEscapeCorridor(earth,burn);
                }
                Console.WriteLine("PASS 0.8.9 Earth-Mars launch timing, heading, radius and velocity");
                var state=new State(time,-burn.Position(earth.Radius),-burn.Thrust*speed);
                foreach(int frame in new[]{0,1,2})
                {
                    var path=new Prediction(model,state,frame).Calculate(2,period*1.3);
                    var aligned=search.Align(path,time,window,time,out double miss);
                    Check(aligned!=null && miss<50 && aligned.Departure-time>period*0.45 &&
                        aligned.Departure-time<period*0.55,"departure aligns to actual coasting ship");
                    Check(search.Align(path,time+period*2,window,time,out _)==null,"no past or extrapolated alignment");
                }
                var reverse=new Prediction(model,new State(time,state.R,-state.V),0).Calculate(2,period*1.3);
                Check(search.Align(reverse,time,window,time,out _)==null,"opposite heading rejected");
                Console.WriteLine("PASS 0.8.0 launch aligned to raw ship forecast in three frames, opposite heading rejected");
            }
        }
        Console.WriteLine("PASS 0.8.0 Mars flyby, capture, landing, comparison, budget, gas giant exclusion");
        var tour=new[]{earth,mars,venus,earth};
        var landed=MissionOptions.Compare(Make(tour,Arrival.Land,Arrival.Orbit,Arrival.Land));
        Verify(tour,landed,10);
        foreach(var e in landed.Plans[landed.First].Events)
        {
            var planet=tour[e.Body];
            var track=BurnOrbit.Local(e,planet.Mu,planet.Radius,planet.Maximum/0.85);
            if(e.Kind==Maneuver.Touchdown) { Check(track==null,"no trajectory below the surface");continue; }
            Check(track!=null,"post-burn guide exists");
            if(e.Kind==Maneuver.Descent || e.Kind==Maneuver.Liftoff)
            {
                double target=e.Kind==Maneuver.Descent ? planet.Radius : planet.Minimum;
                Check(Math.Abs(track[track.Length-1].magnitude*1000-target)<2,"landing and relaunch guide heights");
            }
        }
        Console.WriteLine("PASS 0.8.0 intermediate landing, relaunch, orbit wait, final descent and map arrows");
        var capture=MissionOptions.Compare(Make(voyager,Arrival.Flyby,Arrival.Flyby,Arrival.Flyby,Arrival.Orbit));
        Verify(voyager,capture,5);
        var best=capture.Plans[capture.First];
        Console.WriteLine("Voyager capture: open {0} departure {1} close {2}",best.Open-start,best.Departure-start,best.Close-start);
        foreach(var e in best.Events) Console.WriteLine("Stage {0} +{1} {2} m/s, h {3}, {4} deg, {5}, in {6} out {7}",
            e.Body,e.Time-start,e.Burn,e.Altitude,e.Angle,e.Sense,e.Incoming,e.Outgoing);
        Console.WriteLine("PASS 0.8.0 three assists and capture, arrival vectors, windows, total delta-v");
        TestFineTuning(sys,star,voyager,start,capture,direct);
    }

    static void TestFineTuning(Dictionary<string,Planet> sys,Planet star,FlybyBody[] path,double start,MissionOptions strict,FlybyBody[] direct)
    {
        Check(FlightPanel.WindowSpan(0.125).Contains("125"),"fractional window length retained");
        foreach(double speed in new[]{1.0,Math.Sqrt(2),2.25})
        {
            var sample=new State(0,new Double2(1,0),new Double2(0,speed));
            var conic=new CruiseArc(sample,2,1);
            Check(conic.At(2,out var at) && Math.Abs(0.5*at.V.sqrMagnitude-1/at.R.magnitude-
                (speed*speed*0.5-1))<1e-11 && Math.Abs(Transfer.Cross(at.R,at.V)-speed)<1e-11,
                "circular, parabolic and hyperbolic energy and angular momentum");
            var backwards=new CruiseArc(new State(0,at.R,-at.V),2,1);
            Check(backwards.At(2,out var back) && (back.R-sample.R).magnitude<1e-10 &&
                (back.V+sample.V).magnitude<1e-10,"reverse solar cruise");
        }
        Console.WriteLine("PASS 0.8.2 fractional windows, escape, reverse cruise, descent and ascent guides");
        var modes=new[]{Arrival.Flyby,Arrival.Flyby,Arrival.Flyby,Arrival.Orbit};
        var flex=MissionOptions.Compare(new MissionPlanner(path,star.mass,star.Radius+300000,
            start,10.0*ForecastTime.Year,40000,modes,true));
        Check(flex!=null,"flexible search");
        int corrections=0;
        for(int i=0;i<3;i++)
        {
            var p=flex.Plans[i];
            var prior=strict.Plans[i];
            var solver=flex.Solvers[i];
            if(p==null) { Check(prior==null && i<flex.First,"unavailable budget"); continue; }
            Console.WriteLine("Window: {0} fixed {1:F3} s, tuned {2:F3} s, extra budget {3:F2} m/s",
                (Priority)i,prior.Close-prior.Open,p.Close-p.Open,solver.Reserve);
            Check(p.Open<=prior.Open+0.01 && p.Close>=prior.Close-0.01 && p.Close-p.Open>=60,
                "window stays open, no loss of strict window");
            foreach(int k in new[]{1,5})
            {
                Check(WindowWarp.Destination(start,p.Open,k,out double date) && Math.Abs(p.Open-date-60*k)<0.00001 &&
                    !WindowWarp.Destination(date,p.Open,k,out _) && !WindowWarp.Destination(p.Close,p.Open,k,out _),
                    "native warp epoch before window, never rewind");
            }
            for(int j=0;j<=256;j++)
            {
                double date=p.Open+(p.Close-p.Open)*j/256;
                var shifted=solver.AtLaunch(date);
                Check(shifted!=null && shifted.Open==p.Open && shifted.Close==p.Close,"no gap in advertised window");
                if(shifted.Events.Length==p.Events.Length) continue;
                corrections++;
                var burn=shifted.Events[1];
                Check(shifted.Cost<=p.Cost+solver.Reserve+1e-7 && burn.Burn<=solver.Reserve &&
                    burn.Kind==Maneuver.Correction && burn.Body==-1 && shifted.Events[2].Time==p.Events[1].Time,
                    "extra impulse counted and original encounter retained");
                var departure=shifted.Events[0];
                double sum=0;
                foreach(var item in shifted.Events) sum+=Math.Abs(item.Burn);
                Check(Math.Abs(sum-shifted.Cost)<1e-6 && departure.Cruise.At(burn.Time,out var approach) &&
                    (approach.R-burn.Cruise.Start.R).magnitude<200 &&
                    (approach.V+burn.Correction-burn.Cruise.Start.V).magnitude<0.001,
                    "propagation to correction, velocity match and cost");
                Check(burn.Cruise.At(burn.Cruise.End,out var end) &&
                    (end.R-path[1].At(end.Time).R).magnitude<200,"post-correction encounter");
            }
        }
        Check(corrections>0,"correction actually widens a window");
        var plan=flex.Plans[flex.First];
        var arc=plan.Events[0].Cruise;
        Check(arc.At(plan.Departure+(arc.End-plan.Departure)*0.35,out var live),"sample cruise");
        live.V+=new Double2(4,-3);
        var model=new Ephemeris(sys,star);
        var solution=flex.Solvers[flex.First].Correct(plan,live,model,null,double.PositiveInfinity);
        var retarget=solution.Plan;
        Check(retarget!=null && solution.First==1 && (retarget.Events.Length==6 || retarget.Events.Length==7) &&
            retarget.Cost>plan.Cost && retarget.Events[1].Time==live.Time+60,"numerical cruise correction");
        var sim=new Propagator(model);
        foreach(var impulse in retarget.Events)
        {
            if(impulse.Kind!=Maneuver.Correction) continue;
            Check(sim.Advance(ref live,impulse.Time,30000) && (live.R-impulse.Cruise.Start.R).magnitude<10 &&
                (live.V+impulse.Correction-impulse.Cruise.Start.V).magnitude<0.001 &&
                (impulse.Correction-impulse.Thrust*impulse.Burn).magnitude<1e-6,"replay numerical cruise");
            live.V+=impulse.Correction;
        }
        Check(sim.Advance(ref live,plan.Events[1].Time,30000),"reach next planet");
        var encounter=retarget.Events[retarget.Events.Length-4];
        int target=Array.FindIndex(model.Bodies,b=>b.Name==path[1].Name);
        Check(Math.Abs((live.R-sim.Offset(target)).magnitude-path[1].Radius-encounter.Altitude)<
            0.001*(path[1].Radius+encounter.Altitude),"in-flight correction reaches target altitude");
        Check(BurnOrbit.ShowCommand(plan.Open,plan.Departure,false,false) &&
            !BurnOrbit.ShowCommand(plan.Departure,plan.Departure,false,true) &&
            !BurnOrbit.ShowCommand(plan.Departure+121,plan.Departure,false,false),"expired commands");
        var guide=BurnOrbit.TransferPath(arc);
        Check(guide!=null && arc.At(arc.End,out var final) &&
            (guide[guide.Length-1]-(Vector3)(final.R/1000)).sqrMagnitude<1,"solar guide arrival");
        foreach(var e in plan.Events)
        {
            var planet=path[e.Body];
            var points=BurnOrbit.Local(e,planet.Mu,planet.Radius,planet.Maximum/0.85);
            Check(points!=null && (points[0]-(Vector3)(e.Position(planet.Radius)/1000)).sqrMagnitude<0.1,
                "dashed local arc begins at planned point");
            if(e.Kind==Maneuver.Capture)
                Check((points[0]-points[points.Length-1]).sqrMagnitude<0.001,"capture circle");
        }
        Console.WriteLine("PASS 0.8.6 {0} tuned departures, N-body midcourse replay, guides and -1/-5 min warp times",corrections);
        double extended=FlightPanel.SearchDuration;
        var future=new MissionPlanner(direct,star.mass,star.Radius,start,extended,40000,null,true).Search();
        Check(extended>=1000.0*ForecastTime.Year && future!=null && future.Departure>=start &&
            future.Close<=start+extended && future.Evaluations>10000,"long horizon and larger search budget");
        Console.WriteLine("PASS 0.8.2 extended search, {0} y, best at +{1:F3} years, {2} trials",
            extended/ForecastTime.Year,(future.Departure-start)/ForecastTime.Year,future.Evaluations);
    }

    static void CheckMonitor()
    {
        foreach(var screen in new[]{(640,360),(800,600),(1280,720),(1440,900),(1920,1080),(2560,1440),(3840,2160)})
        {
            float scale=FlightPanel.PanelScale(screen.Item1,screen.Item2);
            float w=FlightPanel.Width*scale,h=FlightPanel.Height*scale,tab=FlightPanel.TabWidth*scale;
            Check(scale>0 && tab<w && w<=screen.Item1 && h<=screen.Item2,"window fits screen");
            for(int x=0;x<=screen.Item1;x+=13)
            {
                float right=FlightPanel.ExpandedInset(x,screen.Item1,tab,w);
                Check(right>=0 && right+w<=screen.Item1+0.001,"clamped expansion");
            }
        }
        Check(FlightPanel.PanelScale(1920,1080)*FlightPanel.TabWidth==273,"collapsed width");
        float y=FlightPanel.DurationY+FlightPanel.DurationH/2;
        Check(FlightPanel.InDuration(FlightPanel.SliderX,y) &&
            FlightPanel.InDuration(FlightPanel.SliderX+FlightPanel.SliderWidth,y) &&
            !FlightPanel.InDuration(220,y) && !FlightPanel.InDuration(540,y) &&
            !FlightPanel.InDuration(680,y) && !FlightPanel.InDuration(380,y+52),"slider and adjacent keys");
        for(int i=0;i<9;i++)
        {
            int row=FlightPanel.BodyTop+i*FlightPanel.BodyPitch;
            Check(FlightPanel.InList(row) && FlightPanel.InList(row+FlightPanel.BodyHeight-1),"row in scroll area");
        }
        Check(!FlightPanel.InList(FlightPanel.TitleHeight) && !FlightPanel.InList(909),"list excludes controls");
        var sheet=IconSheet.Pixels();
        for(int i=0;i<(int)Symbol.Frame;i++)
        {
            int n=IconSheet.Cell,lit=0;
            for(int v=0;v<n;v++)
            for(int u=0;u<n;u++)
            {
                byte alpha=sheet[(i/4*n+v)*IconSheet.Size+i%4*n+u].a;
                if (v==0 || u==0 || v==n-1 || u==n-1) Check(alpha==0,"border around HUD icon");
                if(alpha>0) lit++;
            }
            Check(lit>64 && lit<n*n*0.7,"valid icon "+(Symbol)(i+1));
        }
        Console.WriteLine("PASS 0.7.8 panel and tab, seven resolutions, nine rows, slider controls, 16 HUD icons");
    }

    static double Number(string s)=>string.IsNullOrWhiteSpace(s) ? 0 : double.Parse(s);

    static void TestPack(string path)
    {
        var system=new Dictionary<string,Planet>();
        var rows=File.ReadAllLines(path);
        foreach (string row in rows)
        {
            string[] s=row.Split('\t');
            var body=Body(s[0],Kepler.GetMass(s[2].Length==0 ? -1 : Number(s[2]),Number(s[1])));
            body.data.basics.radius=Number(s[1]);
            system.Add(s[0],body);
        }
        foreach (string row in rows)
        {
            string[] s=row.Split('\t');
            if (s[3].Length>0) Link(system[s[0]],system[s[3]],Number(s[4]),Number(s[5]),
                Number(s[6])*Math.PI/180,s[7].Length==0 ? -1 : -(int)Number(s[7]));
        }
        string pack=Path.GetFileNameWithoutExtension(path);
        var physical=new List<Planet>(system.Values).FindAll(PhysicalBodies.Includes);
        var root=physical.Find(p=>ReferenceEquals(p.parentBody,null));
        var model=new Ephemeris(system,root);
        Console.WriteLine("Testing {0}, {1} gravitating / {2} loaded",pack,physical.Count,system.Count);
        Check(model.Bodies.Length==physical.Count && model.LoadedCount==system.Count,"catalogue");
        bool roleplay=system.ContainsKey("Ghaia〡The Green dot");
        if (pack=="LSS 1.6" && system.Count==92) Check(physical.Count==58,"LSS atmosphere layers");
        if (pack=="Visuals Beyønd" && system.Count==152) Check(physical.Count==15,"nested visual layers");
        if (roleplay)
        {
            Check(model.Bodies.Length==20 && system.Count==24,"Celestian physical set");
            foreach(string prop in new[]{"USA_Flag","USA_Lander","USSR_Flag","USSR_Lander"})
                Check(!PhysicalBodies.Includes(system[prop]),"excluded "+prop);
            var family=new BodyBrowser();
            family.Open(system.Values,system["Ghaia〡The Green dot"]);
            Check(family.Rows.Count==3 && family.Rows[1].codeName.StartsWith("Boyka") &&
                family.Rows[2].codeName.StartsWith("Perona") && !family.HasChildren(family.Rows[1]),"pack menu");
            Check(Words.Name(family.Rows[0])=="Ghaia | The Green dot","separator fallback");
        }
        var home=roleplay ? system["Ghaia〡The Green dot"] :
            system.TryGetValue("Earth",out var earth) ? earth : root;
        var relative=new Ephemeris(system,home);
        var field=new GravityField();
        double radius=home.Radius+50000;
        double[] epochs=roleplay ? new[]{0.0,4924143.30912592,4924274.90680759,5337981.04621661} : new[]{0.0};
        foreach(double t in epochs)
        {
            var live=new MutualSystem(model,t);
            var craft=new State(t,new Double2(radius,0),new Double2(0,Math.Sqrt(home.mass/radius)));
            Check(field.Prepare(system,home,t) && field.Count==physical.Count-1,"pack standard sources");
            Check(field.Prepare(system,home,t,live) && field.Count==physical.Count-1,"pack dynamic sources");
            Check(field.TryCorrection(craft.R,out var correction),"ship correction available");
            var solver=new Propagator(relative,live.Fork(relative));
            solver.At(t);
            Check((solver.Force(craft.R,craft.V,true)-home.GetGravity(craft.R)-correction).magnitude<1e-9,
                "live and forecast forces agree");
            var line=new Prediction(relative,craft,0,-1,live.Fork(relative)).Calculate(3,3600);
            Check(line.Duration==3600 && line.Points.Count>=2 && live.Time==t,"pack forecast");
            if (roleplay)
            {
                var nearGround=new State(t,new Double2(home.Radius+8.3,0),default);
                var impact=new Prediction(relative,nearGround,0,-1,live.Fork(relative)).Calculate(3);
                Check(impact.End.Contains("Ghaia") && impact.Duration<10 && live.Time==t,
                    "launchpad impact forecast independent of decorative objects");
                var clean=new Dictionary<string,Planet>();
                foreach(var p in physical) clean.Add(p.codeName,p);
                var comparison=new MutualSystem(new Ephemeris(clean,root),t);
                var modelCopy=live.Fork(model);
                modelCopy.Advance(t+43200);
                comparison.Advance(t+43200);
                Check(Separation(modelCopy,comparison)<1e-6,"markers do not perturb the system");
            }
            for(int i=1;i<=30;i++) live.Advance(t+i/30.0);
            var tape=new WarpTrack();
            live.Advance(t+86400,tape);
            Check(tape.Covers(t+1,t+86400) && field.Prepare(system,home,t+86400,live),"pack warp");
            int days=System.Environment.GetEnvironmentVariable("SFS_PACK_EXTENDED")=="1" ? 60 : 7;
            for(int i=2;i<=days;i++) live.Advance(t+86400*i);
            if (roleplay) Check(live.RailsCount==0,"decorations must not cause local fallback");
            if (live.RailsCount>0)
            {
                Console.WriteLine("Local SFS fallback: "+live.RailsNames);
                Check(!live.OnRails(live.Index(home.codeName)),"home remains dynamic");
                var fork=live.Fork(relative);
                Check(fork.RailsCount==live.RailsCount,"forecast fork preserves local fallback");
                var epoch=live.Time;
                live.Advance(epoch+1000,tape);
                Check(tape.Covers(epoch,epoch+1000) && field.Prepare(system,home,live.Time,live),"continued flight");
                var original=new Propagator(model);
                original.At(live.Time);
                for(int j=0;j<model.Bodies.Length;j++)
                {
                    int parent=model.Bodies[j].Parent;
                    if (!live.OnRails(j) || parent<1) continue;
                    Check((live.R[j]-live.R[parent]-(original.Offset(j)-original.Offset(parent))).magnitude<0.01,
                        "restored local positions");
                    Check((live.V[j]-live.V[parent]-(original.RelativeVelocity(j)-original.RelativeVelocity(parent))).magnitude<1e-6,
                        "restored local velocities");
                }
            }
            Console.WriteLine("PASS {0} t={1:F3}, 1 h prediction, {3} d dynamic, {2} external sources",pack,t,field.Count,days);
        }
    }

    static void CheckWarpAndCamera(BindingFlags all)
    {
        Check(typeof(TimewarpTo).GetField("selected",all)?.FieldType==typeof(TimewarpTo.Select),"selected type");
        var ray=typeof(TimewarpTo).GetMethod("RaycastOrbits",all);
        Check(ray.IsStatic && ray.ReturnType==typeof(TimewarpTo.Select_Point) &&
            ray.GetParameters()[0].ParameterType==typeof(UnityEngine.Vector2),"warp hit test signature");
        var location=typeof(TimewarpTo).GetMethod("GetPosition",all);
        Check(location.IsStatic && location.GetParameters()[1].ParameterType==typeof(Vector3).MakeByRefType() &&
            location.ReturnType==typeof(bool),"marker hook");
        Check(typeof(TimewarpTo).GetMethod("StartTimewarp",all).ReturnType==typeof(void),"warp command");
        foreach (string n in new[]{"OnDrag","OnZoom","OnInputEnd"})
            Check(typeof(PlayerController).GetMethod(n,all).ReturnType==typeof(void),"flight input "+n);
        for(int i=0;i<8;i++) Check(FlightPanel.CanPass((i&1)!=0,(i&2)!=0,(i&4)!=0)==(i==0),"input capture");
        foreach(float scale in new[]{0.001f,1f,100000f})
        {
            var line=new []{new Vector3(0,0),new Vector3(10*scale,0),new Vector3(10*scale,20*scale),
                new Vector3(0,0),new Vector3(10*scale,0)};
            var times=new double[]{10,20,100,150,200};
            double t=OrbitalMap.PickTime(line,times,0,10,10,10*scale,5*scale,scale);
            Check(Math.Abs(t-40)<0.0001,"nearest forecast segment with irregular spacing");
            Check(OrbitalMap.LocateTime(line,times,0,10,t,out var point) &&
                Math.Abs(point.y-5*scale)<scale*0.00001,"marker on purple polyline");
            Check(Math.Abs(OrbitalMap.PickTime(line,times,0,10,10,5*scale,0,scale)-15)<0.0001,"next revolution");
            Check(Math.Abs(OrbitalMap.PickTime(line,times,1,30,30,5*scale,0,scale)-175)<0.001,"past arc ignored");
            Check(double.IsNaN(OrbitalMap.PickTime(line,times,0,10,10,100*scale,0,scale)),"off line rejected");
            Check(!OrbitalMap.LocateTime(line,times,1,30,28,out _) &&
                !OrbitalMap.LocateTime(line,times,0,10,210,out _),"expired point hidden");
        }
        Console.WriteLine("PASS timewarp pick, projection, overlapping and expired arcs at 3 scales; camera capture");
    }

    static void TestTimeline(Dictionary<string,Planet> sys,Planet earth,Planet moon,Planet sun)
    {
        MapFrame.RestoreLocal(null);
        MapFrame.Observe(null,earth,100);
        MapFrame.Observe(null,sun,120);
        Check(ReferenceEquals(MapFrame.Center,sun),"automatic solar frame");
        MapFrame.Mode=2;
        MapFrame.Pair=earth;
        MapFrame.Observe(null,moon,90);
        Check(ReferenceEquals(MapFrame.Center,moon) && ReferenceEquals(MapFrame.Pair,null) &&
            MapFrame.Mode==0 && MapFrame.Camera==MapFrame.Tracking.Free,"30 second rewind to moon");
        MapFrame.EnterSolarFrame(sun);
        Flight.BeforeLoad();
        MapFrame.RestoreLocal(null);
        MapFrame.Observe(null,earth,180);
        Check(ReferenceEquals(MapFrame.Center,earth),"forward quickload to Earth");
        MapFrame.Select(moon);
        MapFrame.Observe(null,earth,200);
        Check(ReferenceEquals(MapFrame.Center,moon),"manual frame during forward flight");
        MapFrame.RestoreLocal(null);
        Console.WriteLine("PASS 0.7.6 solar exit, rewind, forward quickload and manual frame");

        var oldSatellites=earth.satellites;
        double oldEarth=earth.SOI, oldMoon=moon.SOI;
        try
        {
            earth.satellites=new[]{moon};
            earth.SOI=Kepler.GetSphereOfInfluence(earth.orbit.sma,earth.mass,sun.mass,2.5);
            moon.SOI=Kepler.GetSphereOfInfluence(moon.orbit.sma,moon.mass,earth.mass,1.35);
            var model=new Ephemeris(sys,earth);
            var secondary=new Ephemeris(sys,moon);
            TestCoastTimeline(model,earth,moon);
            // A high Earth orbit with repeated approaches and a lunar flyby.
            var start=new State(824095222.40913808,new Double2(-6192571.6078,-6768399.0591),
                new Double2(-220.879313435,150.457531723));
            var path=new Prediction(model,start,0).Calculate(6,187*86400);
            Check(path.Duration==187*86400,"full flyby forecast");
            double worst=0;
            foreach(int fps in new[]{30,60,90})
            {
                var home=earth;
                var state=start;
                var solver=new Propagator(model);
                int changes=0;
                double stop=start.Time+73*86400;
                while(state.Time<stop)
                {
                    double next=Math.Min(stop,state.Time+250000.0/fps);
                    Check(solver.AdvanceWarp(ref state,next),"250000x encounter advance");
                    var previous=home;
                    Check(OrbitalFlight.Recenter(ref home,ref state),"coordinate handoff");
                    if(!ReferenceEquals(previous,home))
                    {
                        changes++;
                        solver=new Propagator(ReferenceEquals(home,moon) ? secondary : model);
                    }
                }
                Check(changes==2 && ReferenceEquals(home,earth),"enter and leave lunar frame");
                Check(path.Expected(stop,out var position,out _) &&
                    (position-state.R).magnitude<2,"post-flyby state matches forecast");
                var updated=new Prediction(model,state,0).Calculate(6,187*86400);
                foreach(int day in new[]{99,130,150,180,187})
                {
                    double at=start.Time+day*86400;
                    Check(path.Expected(at,out var original,out _),"initial projected state");
                    Check(updated.Expected(at,out var revised,out _),"updated projected state");
                    worst=Math.Max(worst,(original-revised).magnitude);
                }
            }
            Check(worst<100,"long-term forecast convergence");
            Console.WriteLine("PASS 0.7.6 lunar flyby 250000x, 30/60/90 fps, max sample shift {0:F3} m",worst);
        }
        finally
        {
            earth.satellites=oldSatellites;
            earth.SOI=oldEarth;
            moon.SOI=oldMoon;
        }
    }

    static void TestCoastTimeline(Ephemeris model,Planet earth,Planet moon)
    {
        // Repeated lunar encounters. A tiny error at the first encounter can
        // change the final impact by hours. No save or Unity scene required.
        var start=new State(831717143.5556171,new Double2(5307160.58300801,-5968661.606276242),
            new Double2(-260.21234326446677,-219.68993970424177));
        var first=new Prediction(model,start,0).Calculate(6,ForecastTime.Maximum);
        double impact=first.Start.Time+first.Duration;
        int lunar=Array.FindIndex(model.Bodies,b=>b.Name=="Moon");
        Check(first.End.Contains("Moon") && first.Duration>40*86400,"long coast lunar encounter");
        Check(first.Impact && Prediction.Opacity(impact-600,start.Time,impact,true)>0.47 &&
            Prediction.Opacity(impact-60,start.Time,impact,true)>0.045 &&
            Prediction.Opacity(impact,start.Time,impact,true)==0,"contact fade in the final approach");
        var preview=new Prediction(model,start,0).Calculate(6,ForecastTime.Maximum,default,true);
        Check(preview.Partial && OrbitalMap.KeepLongPath(first,preview,start,0,true,false,true) &&
            !OrbitalMap.KeepLongPath(first,preview,start,0,true,true,true) &&
            !OrbitalMap.KeepLongPath(first,preview,start,0,true,false,false),"no short/full oscillation, except burns and horizon changes");
        var nudged=new State(start.Time,start.R,start.V+new Double2(0.05,0));
        var late=new Prediction(model,nudged,0).Calculate(6,7200);
        Check(!late.Partial && OrbitalMap.KeepLongPath(first,late,start,0.03,false,false,true) &&
            !OrbitalMap.KeepLongPath(first,late,nudged,0.03,false,false,true) &&
            !OrbitalMap.KeepLongPath(null,late,start,0.03,false,false,true),"reject stale results only with a better live forecast");
        Check(first.Expected(start.Time+first.Duration/2,out var r0,out var v0),"middle state");
        Check(!first.Refresh(new State(start.Time+first.Duration/2,r0,v0),false,true,0) &&
            first.Refresh(new State(start.Time+first.Duration/2,r0,v0+new Double2(0.05,0)),false,true,0),"terminal coast stable and responsive to impulse");
        Console.WriteLine("PASS 0.8.2 10-year request, visible lunar approach, coasting stability and responsive course changes");
        double worst=0,shift=0;
        State? final=null;
        foreach(int fps in new[]{30,60,90,0})
        {
            var flight=new CoastTimeline(new Propagator(model),start);
            int frame=0,crossings=0;
            Planet home=earth;
            bool checkedMoon=false;
            foreach(double day in new[]{700.0/86400,12,21.26,30,40})
            {
                double stop=start.Time+day*86400;
                while(flight.Current.Time<stop)
                {
                    int rate=fps==0 ? 24+(frame++*37)%91 : fps;
                    double dt=(day<1 ? 100.0 : 250000.0)/rate;
                    double next=Math.Min(stop,flight.Current.Time+dt);
                    Check(flight.Advance(next,out _) && flight.Current.Time==next,"coast step");
                    var local=flight.Current;
                    var prior=home;
                    home=earth;
                    Check(OrbitalFlight.Recenter(ref home,ref local),"coast local projection");
                    if(!ReferenceEquals(home,prior)) crossings++;
                    var orbit=new Orbit(new Location(next,home,local.R,local.V),true,false);
                    var check=orbit.GetLocation(next);
                    Check(CoastTimeline.SameState(local,new State(next,check.position,check.velocity)),
                        "SFS orbit round trip during flyby");
                    if(!checkedMoon && ReferenceEquals(home,moon))
                    {
                        var rotated=new Prediction(model,flight.Current,2,model.Home,null,lunar,
                            flight.Seed,lunar).Calculate(6,ForecastTime.Maximum);
                        Check(rotated.Frame==2 && (rotated.Points[0]-local.R).magnitude<0.1 &&
                            rotated.End==first.End && Math.Abs(rotated.Start.Time+rotated.Duration-impact)<0.01,
                            "lunar rotating view preserves impact");
                        checkedMoon=true;
                    }
                }
                var path=new Prediction(model,flight.Current,0,coast:flight.Seed,
                    local:ReferenceEquals(home,moon) ? lunar : model.Home).Calculate(6,ForecastTime.Maximum);
                Check(path.Start.Time==stop && path.Times[0]==stop && path.End==first.End,"coast refresh");
                shift=Math.Max(shift,Math.Abs(path.Start.Time+path.Duration-impact));
                foreach(double dayAhead in new[]{35.0,41,42,43})
                {
                    double t=start.Time+dayAhead*86400;
                    if(t<=stop || t>=impact) continue;
                    Check(first.Expected(t,out var a,out _),"first future position");
                    Check(path.Expected(t,out var b,out _),"revised future position");
                    worst=Math.Max(worst,(b-a).magnitude);
                }
            }
            Check(checkedMoon && crossings>=6,"repeated SOI passages");
            if(final.HasValue) Check(CoastTimeline.SameState(final.Value,flight.Current),"frame independent ship state");
            final=flight.Current;
            var burn=flight.Current;
            burn.V.x+=0.05;
            Check(!CoastTimeline.SameState(burn,flight.Current),"drop coast after small impulse");
            var saved=flight.Current;
            Check(!flight.Advance(start.Time,out _) && !flight.Advance(impact+100,out bool budget) &&
                !budget && CoastTimeline.SameState(saved,flight.Current),"rewind and impact never commit a node");
        }
        Check(shift<0.01 && worst<0.05,"stable future through repeated lunar passes");
        var low=new State(start.Time,new Double2(355000,0),new Double2(0,Math.Sqrt(earth.mass/355000)));
        var lowSolver=new Propagator(model);
        var quick=new CoastTimeline(lowSolver,low);
        Check(!quick.Advance(low.Time+86400,out bool exhausted) && exhausted &&
            CoastTimeline.SameState(low,quick.Current),"extreme low-orbit budget leaves original state intact");
        Check(lowSolver.AdvanceWarp(ref low,low.Time+86400),"fast ellipse fallback still available");
        Console.WriteLine("PASS 0.7.7 3650 d requested, 100x to 250000x, 30/60/90/variable fps, max impact shift {0:F6} s, future shift {1:F6} m",shift,worst);
    }

    static void TestViewAndWarp(Dictionary<string,Planet> sys,Planet earth,Planet moon)
    {
        var model=new Ephemeris(sys,earth);
        int lunar=Array.FindIndex(model.Bodies,b=>b.Name==moon.codeName);
        int primary=model.Home;
        var low=new State(0,new Double2(355000,0),new Double2(0,Math.Sqrt(earth.mass/355000)));
        var before=low;
        Check(!new Propagator(model).Advance(ref before,50000.0/60,128) && before.Time==0,
            "reproduce old 50,000x cap");
        foreach(bool dynamicBodies in new[]{false,true})
        {
            var start=new State(21644174.49775,new Double2(14683282,-1400616),new Double2(16.5207,-155.9634));
            var live=dynamicBodies ? new MutualSystem(model,start.Time) : null;
            var local=new Prediction(model,start,0,-1,live?.Fork(model)).Calculate(6,86400);
            var lens=new Prediction(model,start,0,-1,live?.Fork(model),lunar).Calculate(6,86400);
            var pair=new Prediction(model,start,1,primary,live?.Fork(model),lunar).Calculate(6,86400);
            var rotating=new Prediction(model,start,2,primary,live?.Fork(model),lunar).Calculate(6,86400);
            var paths=new[]{local,lens,pair,rotating};
            var at=start.Time+18000;
            double pointTime=0,maxError=0;
            for (int view=0;view<paths.Length;view++)
            {
                var p=paths[view];
                Check(p.Duration==86400 && p.Times.Count==local.Times.Count,"same coverage across views");
                for(int i=0;i<p.Times.Count;i++)
                {
                    Check(p.Times[i]==local.Times[i],"frame-independent steps");
                    Check(p.Expected(p.Times[i],out var r,out var v) &&
                        (r-local.Points[i]).magnitude<1e-6 && (v-local.Tangents[i]).magnitude<1e-7,
                        "same spacecraft in every view");
                    if(view==2) Check((p.Points[i]-local.Points[i]).magnitude<1e-6,"Earth pair projection");
                    if(view==3) Check(Math.Abs(p.Points[i].magnitude-lens.Points[i].magnitude)<1e-5,
                        "rotating view radius");
                }
                var plot=new PlotPath(p,null);
                double c=Math.Cos(0.7),s=Math.Sin(0.7);
                var line=Array.ConvertAll(plot.Positions,q=>view==3 ?
                    new Vector3((float)((q.x*c-q.y*s)/1000),(float)((q.x*s+q.y*c)/1000),0) :
                    new Vector3((float)(q.x/1000),(float)(q.y/1000),0));
                var anchor=new Vector3(238*view-341,-64*view+73,0);
                double selected=view==0 ? at : pointTime;
                Check(OrbitalMap.LocateWorld(line,plot.Times,0,start.Time,start.Time,anchor,selected,out var shown),
                    "world marker after view change");
                double picked=OrbitalMap.PickWorld(line,plot.Times,0,start.Time,start.Time,anchor,
                    new UnityEngine.Vector2(shown.x,shown.y),0.03,true);
                if(view==0)pointTime=picked;
                maxError=Math.Max(maxError,Math.Abs(picked-selected));
                Check(Math.Abs(picked-selected)<0.1,"timewarp click round trip through view");
                Check(!OrbitalMap.LocateWorld(line,plot.Times,0,start.Time,selected,anchor,selected,out _),
                    "expired projected marker");
            }
            Console.WriteLine("VIEW dynamic={0}, 4 views, marker time error {1:F6} s",dynamicBodies,maxError);
            var longPath=new Prediction(model,low,0,-1,live==null ? null : new MutualSystem(model,0),lunar)
                .Calculate(6,187*86400+6589);
            foreach(int factor in new[]{2500,50000})
            {
                var state=low;
                var system=dynamicBodies ? new MutualSystem(model,0) : null;
                var tape=dynamicBodies ? new WarpTrack() : null;
                var solver=new Propagator(model,null,tape);
                var prediction=new Prediction(model,low,0,-1,system?.Fork(model),lunar).Calculate(6,86400);
                var direct=low;
                var fine=new Propagator(model,null,tape);
                int count=0;
                int unnecessary=0;
                double wideR=0,wideV=0;
                double drift=0,dv=0;
                while(state.Time<21600)
                {
                    double end=Math.Min(21600,state.Time+factor/(count%3==0 ? 30.0 : 60.0));
                    system?.Advance(end,tape);
                    Check(solver.AdvanceWarp(ref state,end),"no stock fallback");
                    Check(fine.Advance(ref direct,end,8192),"warp reference");
                    Check(prediction.CanDisplay(state,true),"current warp result");
                    Check(prediction.Expected(end,out var r,out var v),"complete validation history");
                    drift=Math.Max(drift,(r-state.R).magnitude);
                    dv=Math.Max(dv,(v-state.V).magnitude);
                    if(longPath.Refresh(state,false,true,0)) unnecessary++;
                    Check(longPath.Expected(end,out var wide,out var velocity),"long arc validation history");
                    wideR=Math.Max(wideR,(wide-state.R).magnitude);
                    wideV=Math.Max(wideV,(velocity-state.V).magnitude);
                    count++;
                }
                var obsolete=state; obsolete.V.x+=10;
                Check(!prediction.CanDisplay(obsolete,true),"discard a stale post-maneuver result");
                Console.WriteLine("WARP {0}x dynamic={1}, {2} frames, forecast {3:F5} m, {4:F6} m/s, vs RK4 {5:F4} m",
                    factor,dynamicBodies,count,drift,dv,(direct.R-state.R).magnitude);
                Check(drift<2 && dv<0.02 && (direct.R-state.R).magnitude<5,"coast agreement");
                Console.WriteLine("WARP long path {0} refreshes, max {1:F5} m {2:F6} m/s",unnecessary,wideR,wideV);
                Check(unnecessary==0 && wideR<0.05 && wideV<0.003,"stable long-horizon coast");
                var nudge=state;
                nudge.V.y+=0.05;
                Check(longPath.Refresh(nudge,false,true,0),"sparse trajectory still detects a maneuver");
            }
        }
        var faint=new[]{new Vector3(0,0),new Vector3(1,0),new Vector3(2,0)};
        var late=new[]{0.0,999.0,1000.0};
        Check(double.IsNaN(OrbitalMap.PickTime(faint,late,0,0,0,1.8,0,0.05,true)) &&
            !double.IsNaN(OrbitalMap.PickTime(faint,late,0,0,0,1.8,0,0.05,false)),
            "invisible endpoints do not intercept clicks");
        Console.WriteLine("PASS 0.7.5 projected click, coast and warp with fixed and moving bodies");
    }

    static void CheckReuse(Ephemeris model,State start,MutualSystem live,Prediction baseline)
    {
        var countdown=new OrbitalMap.Countdown();
        foreach(double edge in new[]{0.5,59.5,60,63,3597,3600,3618,86400,86832,315359568})
            foreach(double offset in new[]{1,0.51,0.01,1e-8,0,-1e-8,-0.01,-0.49})
            {
                double t=edge+offset;
                Check(countdown.Caption("Moon",t)=="Moon +"+Prediction.Span(t),"marker rounding");
            }
        Check(countdown.Caption("Earth",10000)=="Earth +"+Prediction.Span(10000),"marker replaced");
        var line=new Vector3[24];
        var piece=new OrbitalMap.Piece(5);
        for(int frame=0;frame<80;frame++)
        {
            int first=frame/10;
            if(frame%17==0)
                for(int i=0;i<line.Length;i++) line[i]=new Vector3(i,frame,0);
            line[first]=new Vector3(-frame,frame,0);
            int begin=first+(frame%8<4 ? 0 : 7);
            piece.Sync(line,begin,first,frame/17);
            for(int j=0;j<5;j++) Check(piece.Buffer[j].Equals(line[begin+j]),"band contents");
        }
        var retired=new PlotPath(baseline,baseline);
        var active=new PlotPath(baseline,baseline);
        for(int i=0;i<retired.Times.Length;i++)
        {
            retired.Times[i]=double.NaN;
            retired.Positions[i]=retired.Differences[i]=new Double2(1,2);
        }
        var next=new PlotPath(baseline,baseline,new PlotPath.Storage(retired));
        Check(ReferenceEquals(next.Times,retired.Times) && ReferenceEquals(next.Positions,retired.Positions)
            && ReferenceEquals(next.Differences,retired.Differences),"retired plot buffers");
        for(int i=0;i<next.Times.Length;i++)
            Check(next.Times[i]==active.Times[i] && (next.Positions[i]-active.Positions[i]).sqrMagnitude==0 &&
                (next.Differences[i]-active.Differences[i]).sqrMagnitude==0,"reused plot overwritten");
        var tape=new WarpTrack();
        var copy=live.Fork(model);
        var fork=copy.Fork(model);
        fork.Advance(start.Time+100,tape);
        var reader=new Propagator(model,null,tape);
        var full=new Propagator(model,null,tape);
        double sample=start.Time+72.33;
        reader.At(sample,true);
        reader.At(sample);
        full.At(sample);
        for(int i=0;i<model.Bodies.Length;i++)
            Check((reader.RelativeVelocity(i)-full.RelativeVelocity(i)).sqrMagnitude==0,"velocity cache upgrade");
        System.Threading.Tasks.Parallel.For(0,8,i=>{
            var p=new Prediction(model,start,0,-1,copy.Fork(model)).Calculate(3,3600);
            Check(p.Points.Count==baseline.Points.Count,"concurrent forecast length");
            for(int j=0;j<p.Points.Count;j++)
                Check(p.Times[j]==baseline.Times[j] && (p.Points[j]-baseline.Points[j]).sqrMagnitude==0
                    && (p.Tangents[j]-baseline.Tangents[j]).sqrMagnitude==0,"concurrent forecast data");
        });
        Check(copy.Time==start.Time && live.Time==start.Time,"worker isolation");
        Console.WriteLine("PASS optimized marker, band, plot and velocity caches, 8 independent forecasts");
    }

    static void CheckStability(Ephemeris model,State start,MutualSystem live,Prediction baseLine)
    {
        var pair=new Prediction(model,start,1,model.Parent,live.Fork(model)).Calculate(6,3600);
        var rotated=new Prediction(model,start,2,model.Parent,live.Fork(model)).Calculate(6,3600);
        var probe=new Propagator(model,live.Fork(model));
        State now=start;
        double maxR=0,maxV=0;
        int redraws=0;
        for(int k=1;k<=600;k++)
        {
            double sample=start.Time+k/60.0;
            Check(probe.Advance(ref now,sample,8),"coast sample");
            Check(baseLine.Expected(sample,out var r,out var v),"state interpolation");
            maxR=Math.Max(maxR,(now.R-r).magnitude);
            maxV=Math.Max(maxV,(now.V-v).magnitude);
            var observed=now;
            observed.Time+=k%2==0 ? 0.007 : -0.007;
            observed.V.x+=k%2==0 ? 0.0002 : -0.0002;
            if(baseLine.Refresh(observed,false,false,0.03)) redraws++;
            Check(!pair.Refresh(observed,false,false,0.03) && !rotated.Refresh(observed,false,false,0.03),"plot frame independent");
        }
        Console.WriteLine("Coast jitter: {0}/600 redraw requests; max error {1:E3} m {2:E3} m/s",redraws,maxR,maxV);
        Check(redraws==0 && maxR<0.05 && maxV<0.003,"no coast churn");
        Check(baseLine.Refresh(now,true,false,0.03),"burn refresh");
        var kick=now;
        kick.V.y+=0.05;
        Check(baseLine.Refresh(kick,false,false,0.03),"RCS impulse detected");
        kick=now; kick.Time=start.Time-1;
        Check(baseLine.Refresh(kick,false,false,0.03),"time reset detected");
        kick.Time=start.Time+baseLine.Duration;
        Check(baseLine.Refresh(kick,false,true,0),"expired in warp");
        Check(!baseLine.Refresh(now,false,true,0),"small warp step keeps line");
        Check(!baseLine.Refresh(start,false,false,0),"paused prediction");
        var shortPath=new Prediction(model,start,0,-1,live.Fork(model)).Calculate(6,7*86400,default,true);
        Check(shortPath.Partial && shortPath.Refresh(start,false,false,0.03),"preliminary path schedules extension");
        var extended=new Prediction(model,start,0,-1,live.Fork(model)).Calculate(6,7*86400);
        var path=new PlotPath(extended,shortPath);
        Check(path.Differences.Length<path.Times.Length &&
            path.Times[path.Differences.Length-1]<=shortPath.Times[shortPath.Times.Count-1] &&
            path.Times[path.Differences.Length]>shortPath.Times[shortPath.Times.Count-1],"compact blend interval");
        Check(!extended.Partial && extended.Duration==7*86400 && path.Times.Length<=24000 && live.Time==start.Time,
            "7 day dynamic extension independent of live system");
        double d=0;
        for(int k=0;k<350;k++) d=Math.Max(d,(extended.Points[k]-shortPath.Points[k]).magnitude);
        Check(d<1,"same near arc in extension");
        for(int k=1;k<path.Times.Length;k++)
            Check(path.Times[k]>path.Times[k-1] && GravityField.Valid(path.Positions[k]),"dynamic path order");
        var displayed=Array.ConvertAll(path.Positions,p=>new Vector3((float)(p.x/1000),(float)(p.y/1000),0));
        const int first=12;
        const int index=136;
        double headTime=0.5*(path.Times[first]+path.Times[first+1]);
        double clickTime=0.5*(path.Times[index]+path.Times[index+1]);
        Check(OrbitalMap.LocateTime(displayed,path.Times,first,headTime,clickTime,out var click),"long path location");
        double picked=OrbitalMap.PickTime(displayed,path.Times,first,headTime,headTime,click.x,click.y,0.05);
        Check(Math.Abs(picked-clickTime)<0.001,"Timewarp Here on extended orbit");
        Check(!OrbitalMap.LocateTime(displayed,path.Times,first,headTime,path.Times[first-1],out _),"trimmed arc expired");
        var auto=new Prediction(model,start,0,-1,live.Fork(model)).Calculate(6);
        Check(auto.Duration>baseLine.Duration*2,"six-period horizon");
        var cancel=new System.Threading.CancellationTokenSource();
        cancel.Cancel();
        bool stopped=false;
        try { new Prediction(model,start,0,-1,live.Fork(model)).Calculate(6,86400*20,cancel.Token); }
        catch(OperationCanceledException){ stopped=true; }
        Check(stopped && live.Time==start.Time,"dynamic cancellation");
        Console.WriteLine("PASS long path timewarp selection, {0:F7} s error, Auto {1:F1} s",picked-clickTime,auto.Duration);
        Console.WriteLine("PASS 7 d dynamic forecast, preview extension max near arc shift {0:E3} m",d);
    }

    static void TestMutual(Dictionary<string,Planet> system,Planet earth,Planet moon,Planet sun)
    {
        var root=new Ephemeris(system,sun);
        var model=new Ephemeris(system,earth);
        var live=new MutualSystem(root,0.0);
        bool wasCancelled=false;
        try
        {
            var stale=live.Fork(root);
            stale.Cancellation=new System.Threading.CancellationToken(true);
            stale.Advance(86400);
        }
        catch(OperationCanceledException) { wasCancelled=true; }
        Check(wasCancelled && live.Time==0,"independent cancellation");
        int s=live.Index("Sun"),e=live.Index("Earth"),m=live.Index("Moon");
        var original=new Propagator(root);
        original.At(0);
        Check((live.R[m]-live.R[e]-(original.Offset(m)-original.Offset(e))).magnitude<0.001,"moon seed");
        Check(live.A[s].magnitude>0 && live.A[e].magnitude>0,"moving sun");
        var field=new GravityField();
        Check(field.Prepare(system,earth,0,live) && field.TryCorrection(default,out var zero) &&
            zero.magnitude<1e-12,"accelerating frame correction");
        var position=new Double2(355000,0);
        var reference=new Propagator(model,live.Fork(model));
        reference.At(0);
        Check(field.TryCorrection(position,out var other) &&
            (reference.Force(position,default,false)-earth.GetGravity(position)-other).magnitude<1e-10,
            "predicted and live forces agree");
        var initial=new State(0,position,new Double2(0,Math.Sqrt(earth.mass/355000)));
        var forecast=new Prediction(model,initial,0,-1,live.Fork(model)).Calculate(3,3600);
        Check(live.Time==0 && forecast.Duration==3600 && forecast.Points.Count>100,"prediction isolation");
        CheckStability(model,initial,live,forecast);
        CheckReuse(model,initial,live,forecast);
        var ship=initial;
        Check(reference.Advance(ref ship,3600,4096) &&
            (ship.R-forecast.Points[forecast.Points.Count-1]).magnitude<3,"dynamic warp vs line");
        var track=new WarpTrack();
        var recorded=live.Fork(root);
        recorded.Advance(3600,track);
        Check(track.Covers(0,3600) && !track.Covers(-1,100),"history range");
        var fromHistory=new Propagator(model,null,track);
        var oldState=initial;
        Check(fromHistory.Advance(ref oldState,3600,4096) && (oldState.R-ship.R).magnitude<0.01,
            "cached vs direct rocket advance");
        double worstP=0,worstV=0;
        var exact=live.Fork(root);
        for(int k=0;k<=360;k++)
        {
            int t=10*k;
            exact.Advance(t);
            fromHistory.At(t);
            for(int i=0;i<model.Bodies.Length;i++)
            {
                int n=exact.Index(model.Bodies[i].Name);
                worstP=Math.Max(worstP,(fromHistory.Offset(i)-(exact.R[n]-exact.R[e])).magnitude);
                worstV=Math.Max(worstV,(fromHistory.RelativeVelocity(i)-(exact.V[n]-exact.V[e])).magnitude);
            }
        }
        Console.WriteLine("Warp history 361 samples, {0:F5} m, {1:F7} m/s vs direct",worstP,worstV);
        Check(worstP<1 && worstV<0.01,"history interpolation");
        var accelerated=initial;
        Check(fromHistory.AdvanceWarp(ref accelerated,3600),"fast orbit advance");
        Console.WriteLine("1 h accelerated coast vs RK4: {0:F5} m",(accelerated.R-ship.R).magnitude);
        Check((accelerated.R-ship.R).magnitude<1,"high warp velocity kicks");
        var longTrack=new WarpTrack();
        var day=live.Fork(root);
        day.Advance(86400,longTrack);
        var longSolver=new Propagator(model,null,longTrack);
        var fastCraft=initial;
        var fineCraft=initial;
        Check(longSolver.AdvanceWarp(ref fastCraft,86400),"one-day ship advance");
        Check(longSolver.Advance(ref fineCraft,86400,40000),"RK4 reference coast");
        Console.WriteLine("1 d accelerated coast vs RK4: {0:F4} m, {1:F6} m/s",
            (fastCraft.R-fineCraft.R).magnitude,(fastCraft.V-fineCraft.V).magnitude);
        Check((fastCraft.R-fineCraft.R).magnitude<100,"stable fast orbit over a day");
        var mapTimer=System.Diagnostics.Stopwatch.StartNew();
        var transfer=new State(0,new Double2(9.2e9,0),new Double2(0,Math.Sqrt(sun.mass/9.2e9)));
        var line=new Prediction(root,transfer,0,-1,live.Fork(root)).Calculate(3,86400*4);
        Check(line.Duration==86400*4 && live.Time==0,"cached four-day flight prediction");
        var rotated=new Prediction(model,initial,2,reference.Model.Parent,live.Fork(model)).Calculate(3,3600);
        Check(rotated.Duration==3600 && rotated.Points.Count>100 && GravityField.Valid(rotated.Between(1,0.5)),
            "rotating dynamic prediction");
        Check(GravityField.Valid(line.Between(0,0.5)),"curve independent of pooled history");
        Console.WriteLine("PASS dynamic forecasts, 4 days around Sun, 1 h rotating frame in {0} ms",mapTimer.ElapsedMilliseconds);
        TestWarpSequence(root,model,initial);
        var fine=live.Fork(root);
        double energy=SystemEnergy(live);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        live.Advance(86400);
        long elapsed=timer.ElapsedMilliseconds;
        for(int i=1;i<=8640;i++) fine.Advance(i*10);
        var cm=default(Double2); var momentum=default(Double2); double total=0;
        double worst=0;
        for(int i=0;i<live.R.Length;i++)
        {
            double mu=root.Bodies[i].Mu;
            total+=mu;
            cm+=live.R[i]*mu;
            momentum+=live.V[i]*mu;
            worst=Math.Max(worst,(live.R[i]-fine.R[i]).magnitude);
        }
        original.At(86400);
        double perturbation=(live.R[m]-live.R[e]-(original.Offset(m)-original.Offset(e))).magnitude;
        double drift=Math.Abs((SystemEnergy(live)-energy)/energy);
        Console.WriteLine("Mutual gravity 1 d, {0} bodies, h <= {1:F2} s, {2} ms, relative energy drift {3:E3}, CM {4:E3} m, max vs 10s {5:F3} m, Moon vs stock {6:F3} m",
            live.R.Length,live.MaxStep,elapsed,drift,cm.magnitude/total,worst,perturbation);
        Check(perturbation>1 && drift<1e-7 && cm.magnitude/total<0.001 && momentum.magnitude/total<1e-8,
            "mutual perturbation, energy and momentum");
        Check(worst<10,"convergence");
        TestHighWarp(root,fine);
        var dynamicLocation=new Location(live.Time,sun,live.R[e]-live.R[s],live.V[e]-live.V[s]);
        sun.SOI=double.PositiveInfinity;
        var ellipse=new Orbit(dynamicLocation,true,false);
        Check(ellipse.ecc<1 && Math.Abs(ellipse.sma-earth.orbit.sma)>1,"osculating orbit changes");
        Console.WriteLine("PASS moving celestial bodies, dynamic force, osculating orbit, forecast isolation and timewarp");
    }

    static void TestWarpSequence(Ephemeris root,Ephemeris model,State initial)
    {
        var source=new MutualSystem(root,0);
        var track=new WarpTrack();
        var craft=new Propagator(model,null,track);
        var fast=initial;
        var direct=initial;
        var speed=typeof(WorldTime).GetMethod("GetTimewarpSpeed_Rails",
            BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static);
        foreach(int index in new[]{6,7,8,9,10,11,10,9,8,7,6})
        {
            double factor=(double)speed.Invoke(null,new object[]{index});
            double end=source.Time+factor/60.0;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            source.Advance(end,track);
            double elapsed=timer.Elapsed.TotalMilliseconds;
            Check(craft.AdvanceWarp(ref fast,end),"complete warp step "+factor);
            timer.Stop();
            Console.WriteLine("Full frame {0}x: system {1:F2} ms, with ship {2:F2} ms",
                factor,elapsed,timer.Elapsed.TotalMilliseconds);
            var slow=new Propagator(model,null,track);
            Check(slow.Advance(ref direct,end,200000),"reference advance");
        }
        Console.WriteLine("Warp sequence {0:F2} days, difference vs RK4 {1:F3} m",fast.Time/86400,
            (fast.R-direct.R).magnitude);
        Check(Math.Abs(fast.R.magnitude-355000)<500 && (fast.R-direct.R).magnitude<2000,"warp sequence orbit");
    }

    static void TestHighWarp(Ephemeris model,MutualSystem reference)
    {
        var speed=typeof(WorldTime).GetMethod("GetTimewarpSpeed_Rails",
            BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static);
        Check(speed!=null && typeof(Celestial).GetMethod("LimitWarp")==null,"native rail speeds");
        var watch=new System.Diagnostics.Stopwatch();
        for(int level=6;level<=11;level++)
        {
            double factor=(double)speed.Invoke(null,new object[]{level});
            var sim=new MutualSystem(model,0);
            int frames=0;
            watch.Restart();
            while(sim.Time<86400)
            {
                sim.Advance(Math.Min(86400,sim.Time+factor/60.0));
                frames++;
            }
            watch.Stop();
            double max=Separation(sim,reference);
            Console.WriteLine("PASS SFS {0:F0}x / {1} frames / 1 d: {2:F2} ms, max vs 10 s {3:F4} m",
                factor,frames,watch.Elapsed.TotalMilliseconds,max);
            Check(max<10,"native warp convergence");
        }
        var fast=new MutualSystem(model,0.0);
        var slow=fast.Fork(model);
        var direct=fast.Fork(model);
        for(int k=1;k<=12000;k++) direct.Advance(k*10);
        var check=fast.Fork(model);
        check.Advance(120000);
        Check(Separation(check,direct)<15,"binary stability with direct integration");
        for(int k=1;k<=1000;k++) slow.Advance(1000*k);
        double before=SystemEnergy(fast);
        watch.Restart();
        fast.Advance(1000000);
        watch.Stop();
        Console.WriteLine("One 1,000,000 s jump: {0:F2} ms",watch.Elapsed.TotalMilliseconds);
        double worst=Separation(fast,slow);
        Console.WriteLine("Large jump vs 1000 small steps: {0:F4} m",worst);
        Check(worst<50 && Math.Abs((SystemEnergy(fast)-before)/before)<1e-9,"large jump consistency");
        watch.Restart();
        for(int day=12;day<=40;day++) fast.Advance(day*86400);
        Check(Math.Abs((SystemEnergy(fast)-before)/before)<1e-8,"40-day energy stability");
        Console.WriteLine("40 days: relative energy change {0:E2}, {1:F2} ms/day",
            (SystemEnergy(fast)-before)/before,watch.Elapsed.TotalMilliseconds/29);
        if (System.Environment.GetEnvironmentVariable("SFS_EXTENDED")=="1")
        {
            for(int day=41;day<=365;day++) fast.Advance(day*86400);
            Check(Math.Abs((SystemEnergy(fast)-before)/before)<1e-8,"365-day energy stability");
            Console.WriteLine("365 days: relative energy change {0:E2}",(SystemEnergy(fast)-before)/before);
        }
    }

    static double Separation(MutualSystem a,MutualSystem b)
    {
        double max=0;
        for(int i=0;i<a.R.Length;i++) max=Math.Max(max,(a.R[i]-b.R[i]).magnitude);
        return max;
    }

    static double SystemEnergy(MutualSystem system)
    {
        double sum=0;
        var bodies=system.Model.Bodies;
        for(int i=0;i<system.R.Length;i++)
        {
            sum+=bodies[i].Mu*system.V[i].sqrMagnitude/2;
            for(int j=0;j<i;j++) sum-=bodies[i].Mu*bodies[j].Mu/(system.R[i]-system.R[j]).magnitude;
        }
        return sum;
    }

    static void ForecastChecks(Dictionary<string,Planet> system,Planet earth,Planet moon)
    {
        var model=new Ephemeris(system,earth);
        var solver=new Propagator(model);
        var check=new GravityField();
        double worst=0;
        for(int i=0;i<60;i++)
        {
            double t=100033.0*i;
            var point=new Double2(3350000,2488100);
            var expected=earth.GetGravity(point)+Extra(check,system,earth,t,point);
            solver.At(t);
            var got=solver.Force(point,default,true);
            worst=Math.Max(worst,(got-expected).magnitude);
        }
        Console.WriteLine("Peak forecast/stock ephemeris force difference {0:E4} m/s^2",worst);
        Check(worst<1e-8,"forecast ephemeris agreement");
        var start=new State(0,new Double2(355000,0),new Double2(0,Math.Sqrt(earth.mass/355000)));
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var coast=new Prediction(model,start,0).Calculate(3);
        Console.WriteLine("Three revolutions: {0} samples in {1} ms",coast.Points.Count,watch.ElapsedMilliseconds);
        Check(coast.Points.Count>500 && coast.End=="Previsão","coast");
        var burn=start;
        burn.V.y+=120;
        var raised=new Prediction(model,burn,0).Calculate(3);
        Check(raised.Duration>coast.Duration && raised.Marks.Count>=2,"prograde burn");
        burn.V.y-=500;
        var drop=new Prediction(model,burn,0).Calculate(1);
        Check(drop.End.Contains("Impacto") && Math.Abs(drop.Points[drop.Points.Count-1].magnitude-earth.Radius)<1,"impact");
        var lunar=new Ephemeris(system,moon);
        var around=new State(0,new Double2(120000,0),new Double2(0,Math.Sqrt(moon.mass/120000)));
        var parent=new Prediction(lunar,around,1).Calculate(1);
        var rotated=new Prediction(lunar,around,2).Calculate(1);
        foreach (var path in new[]{parent,rotated,coast,drop})
        {
            var drawing=new PlotPath(path,null);
            Check((drawing.Positions[drawing.Positions.Length-1]-path.Points[path.Points.Count-1]).magnitude<1e-8,
                "end of arc preserved");
        }
        var longDraw=new PlotPath(new Prediction(model,start,0).Calculate(1,14*86400),null);
        Check(longDraw.Positions.Length<=24000 && longDraw.Times.Length==longDraw.Positions.Length,"bounded long forecast");
        Check(longDraw.Forecast.End=="Limite" && longDraw.Forecast.Duration>7*86400,"low orbit limit reported");
        Console.WriteLine("PASS bounded 14 d low orbit request; {0} vertices, {1:F3} days covered",
            longDraw.Positions.Length,longDraw.Forecast.Duration/86400);
        var sun=system["Sun"];
        var solar=new Ephemeris(system,sun);
        var cruise=new State(123.0,new Double2(9.2e9,0),new Double2(0,Math.Sqrt(sun.mass/9.2e9)));
        watch.Restart();
        var decade=new Prediction(solar,cruise,0).Calculate(1,ForecastTime.Maximum+3600);
        Console.WriteLine("Solar forecast: {0} s, {1} samples, {2} ms, {3}",
            decade.Duration,decade.Points.Count,watch.ElapsedMilliseconds,decade.End);
        Check(decade.Duration==315360000 && decade.Points.Count<=Prediction.PointLimit &&
            decade.Times[decade.Times.Count-1]==cruise.Time+315360000,"ten year forecast");
        foreach(var path in new[]{longDraw.Forecast,decade})
        {
            Check(path.Tangents.Count==path.Times.Count && path.Times.Count==path.Points.Count,"sample alignment");
            for(int i=1;i<path.Times.Count;i++) Check(path.Times[i]>path.Times[i-1],"decimation order");
        }
        bool cancelled=false;
        try { new Prediction(solar,cruise,0).Calculate(1,3650*86400,new System.Threading.CancellationToken(true)); }
        catch (OperationCanceledException) { cancelled=true; }
        Check(cancelled,"superseded forecast");
        var custom=new Prediction(model,start,0).Calculate(1,9876);
        Check(custom.Duration==9876,"non-preset interval");
        Check((parent.Points[0]-around.R-moon.orbit.GetLocation(0).position).magnitude<0.01,"parent");
        Check((rotated.Points[0]-around.R).magnitude<0.01,"rotating");
        var transfer=start;
        transfer.V.y*=1.5;
        var escape=new Prediction(model,transfer,0).Calculate(1);
        Check(escape.Points[escape.Points.Count-1].magnitude>11200000,"escape");
        int target=Array.FindIndex(model.Bodies,b=>b.Name=="Moon");
        var shortArc=new Prediction(model,start,0).Calculate(3,300);
        var longArc=new Prediction(model,start,0).Calculate(3,3600);
        Check(shortArc.Duration==300 && longArc.Duration==3600 &&
            longArc.Points.Count>shortArc.Points.Count,"manual horizon");
        double peak=0;
        for (int i=0;i<12;i++)
        {
            double t=12345+1234*i;
            var ep=moon.orbit.GetLocation(t);
            var local=new State(t,new Double2(600000+i*130000,240000),new Double2(-126,98));
            var earthState=new State(t,local.R+ep.position,local.V+ep.velocity);
            var mapped=solver.InPlotFrame(local,target);
            Check((mapped.R-earthState.R).magnitude<0.001 && (mapped.V-earthState.V).magnitude<0.00001,
                "switch without a position or velocity jump");
            var before=new Prediction(model,earthState,0,target).Calculate(3,43200);
            var after=new Prediction(model,mapped,0,target).Calculate(3,43200);
            Check(before.Points.Count==after.Points.Count,"preserve sampling");
            for(int k=0;k<before.Points.Count;k++)
                peak=Math.Max(peak,(after.Points[k]-before.Points[k]).magnitude);
        }
        Check(peak<0.01,"plot continuity");
        Console.WriteLine("PASS 5 min and 1 h horizon, 12 lunar flybys (12 h); largest curve difference {0:E4} m",peak);
        var lunarProjection=new Propagator(lunar);
        int earthIndex=Array.FindIndex(lunar.Bodies,b=>b.Name=="Earth");
        for(int i=0;i<24;i++)
        {
            double t=i*9500;
            var inverse=lunarProjection.InPlotFrame(new State(t,default,default),earthIndex);
            var guide=-moon.orbit.GetPositionAtTrueAnomaly(moon.orbit.GetTrueAnomaly(t));
            Check((inverse.R-guide).magnitude<0.001,"relative Earth guide");
        }
        Console.WriteLine("PASS lunar camera: 24 positions of Earth on its inverted guide");
        var synodic=new Prediction(model,transfer,2,target).Calculate(1);
        Check(synodic.Times.Count==escape.Points.Count,"rotating samples");
        for(int i=0;i<escape.Points.Count;i++)
        {
            if (i>0) Check(synodic.Times[i]>synodic.Times[i-1],"warp clipping");
            var axis=moon.orbit.GetLocation(synodic.Times[i]).position.normalized;
            var p=escape.Points[i];
            var q=synodic.Points[i];
            Check(Math.Abs(axis.x*p.x+axis.y*p.y-synodic.Axis.x*q.x-synodic.Axis.y*q.y)<0.01,"synodic projection");
        }
        Console.WriteLine("PASS rotating Earth/Moon and monotonic timestamps for warp clipping");
        var modelMoon=new Propagator(lunar);
        double at=12345;
        solver.At(at);
        modelMoon.At(at);
        var rel=moon.orbit.GetLocation(at);
        State em=new State(at,rel.position*0.86,rel.velocity);
        State mm=new State(at,em.R-rel.position,em.V-rel.velocity);
        Check(solver.Advance(ref em,at+600,512) && modelMoon.Advance(ref mm,at+600,512),"flyby");
        Check((em.R-mm.R-moon.orbit.GetLocation(at+600).position).magnitude<1,"switch frame");
        Console.WriteLine("PASS prograde and retrograde burns, impact, rotating frame, escape and Earth/Moon transfer");
    }

    static double Fly(GravityField f, Dictionary<string,Planet> sys, Planet earth, int hz)
    {
        double dt = 1.0/hz;
        Double2 r0 = new Double2(0,355000), r1 = r0;
        Double2 v0 = new Double2(Math.Sqrt(earth.mass/355000),0), v1 = v0;
        for (int step = 0; step < 600*hz; step++)
        {
            v0 += earth.GetGravity(r0)*dt;
            v1 += (earth.GetGravity(r1) + Extra(f,sys,earth,step*dt,r1))*dt;
            r0 += v0*dt;
            r1 += v1*dt;
        }
        return (r1-r0).magnitude;
    }
}
