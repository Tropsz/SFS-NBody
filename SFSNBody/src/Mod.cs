using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ModLoader;
using SFS.World;
using SFS.WorldBase;
using SFS.World.Maps;
using UnityEngine;

[assembly: InternalsVisibleTo("NBodyTests")]

namespace SFSNBody
{
    public sealed class NBodyMod : Mod, IUnloadableMod
    {
        public override string ModNameID => "SFSNBody";
        public override string DisplayName => "SFS N-Body";
        public override string Author => "Tropsz";
        public override string MinimumGameVersionNecessary => "1.6.00.24";
        internal const string Version="0.8.10";
        public override string ModVersion => Version;
        public override string Description => "N-body gravity, orbit prediction and mission planning. Press F8.";

        // Loader reads this before Load(), even for disabled mods.
        public override string IconLink
        {
            get
            {
                var folder=string.IsNullOrEmpty(ModFolder) ?
                    System.IO.Path.GetDirectoryName(typeof(NBodyMod).Assembly.Location) : ModFolder;
                if(string.IsNullOrEmpty(folder)) return null;
                var file=System.IO.Path.Combine(folder,"NBodyIcon.png");
                return System.IO.File.Exists(file) ? new Uri(System.IO.Path.GetFullPath(file)).AbsoluteUri : null;
            }
        }

        private Harmony harmony;
        private GameObject panel;
        internal const string HookName = "SFS.World.I_Physics.OnFixedUpdate";

        // Filter the toast only. The flight recorder, mission replay and
        // challenge tracker still receive every change of reference body.
        public static bool ShowFlightNotice(SFS.Logs.LogId __0) =>
            !Flight.Active || __0.type != SFS.Logs.LogType.Changed_SOI;

        public override void Load()
        {
            if (harmony != null) return;
            var target = AccessTools.DeclaredMethod(typeof(Rocket), HookName, new[] { typeof(Vector2) });
            if (target == null) throw new MissingMethodException(typeof(Rocket).FullName, HookName);
            try
            {
                Flight.Reset();
                harmony = new Harmony("sfsnbody.flight.01");
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(Flight), nameof(Flight.BeforeGravity)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SFS.Parts.Modules.EngineModule),"FixedUpdate"),
                    prefix:new HarmonyMethod(typeof(BurnMeter),nameof(BurnMeter.Engine)),
                    postfix:new HarmonyMethod(typeof(BurnMeter),nameof(BurnMeter.After)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SFS.Parts.Modules.RcsModule),"FixedUpdate"),
                    prefix:new HarmonyMethod(typeof(BurnMeter),nameof(BurnMeter.Rcs)),
                    postfix:new HarmonyMethod(typeof(BurnMeter),nameof(BurnMeter.After)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SFS.World.GameManager),"LoadSave"),
                    prefix:new HarmonyMethod(typeof(Flight),nameof(Flight.BeforeLoad)),
                    postfix:new HarmonyMethod(typeof(MapFrame),nameof(MapFrame.AfterLoad)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SFS.Stats.StatsRecorder),"ShowMsg_Big",
                    new[]{ typeof(SFS.Logs.LogId),typeof(double),typeof(string) }),
                    prefix: new HarmonyMethod(typeof(NBodyMod),nameof(ShowFlightNotice)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(SFS.World.Physics),"Update"),
                    prefix: new HarmonyMethod(typeof(OrbitalFlight),nameof(OrbitalFlight.BeforeUpdate)),
                    postfix: new HarmonyMethod(typeof(OrbitalFlight),nameof(OrbitalFlight.AfterUpdate)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapManager),"DrawTrajectories"),
                    postfix: new HarmonyMethod(typeof(OrbitalMap),nameof(OrbitalMap.Draw)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TrajectoryDrawer),"DrawSolid"),
                    prefix: new HarmonyMethod(typeof(OrbitalMap),nameof(OrbitalMap.DrawStock)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapManager),"DrawMap"),
                    prefix: new HarmonyMethod(typeof(MapFrame),nameof(MapFrame.ApplyCamera)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapView),"OnViewChange"),
                    prefix: new HarmonyMethod(typeof(MapFrame),nameof(MapFrame.CanTrackAutomatically)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapView),"OnDrag"),
                    prefix: new HarmonyMethod(typeof(MapFrame),nameof(MapFrame.AllowDrag)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapView),"OnZoom"),
                    prefix: new HarmonyMethod(typeof(FlightPanel),nameof(FlightPanel.AllowMapInput)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MapManager),"OnInputEnd"),
                    prefix: new HarmonyMethod(typeof(FlightPanel),nameof(FlightPanel.AllowMapInput)));
                foreach (string name in new[]{"OnDrag","OnZoom","OnInputEnd"})
                    harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerController),name),
                        prefix:new HarmonyMethod(typeof(FlightPanel),nameof(FlightPanel.AllowMapInput)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TimewarpTo),"RaycastOrbits"),
                    prefix:new HarmonyMethod(typeof(OrbitalMap),nameof(OrbitalMap.SelectForecast)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TimewarpTo),"GetPosition"),
                    prefix:new HarmonyMethod(typeof(OrbitalMap),nameof(OrbitalMap.ShowForecastPoint)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TimewarpTo),"StartTimewarp"),
                    prefix:new HarmonyMethod(typeof(OrbitalMap),nameof(OrbitalMap.StartForecastWarp)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(WorldTime),"Update"),
                    prefix:new HarmonyMethod(typeof(Celestial),nameof(Celestial.BeginTick)),
                    postfix:new HarmonyMethod(typeof(Celestial),nameof(Celestial.Tick)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Orbit),"GetLocation",new[]{typeof(double)}),
                    prefix:new HarmonyMethod(typeof(Celestial),nameof(Celestial.LocationAt)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Planet),"GetSolarSystemPosition",new[]{typeof(double)}),
                    prefix:new HarmonyMethod(typeof(Celestial),nameof(Celestial.SolarPosition)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TrajectoryDrawer),"DrawOrbit",new[]{
                    typeof(Orbit),typeof(Color),typeof(bool),typeof(bool),typeof(bool),typeof(LineDrawer)}),
                    prefix: new HarmonyMethod(typeof(MapFrame),nameof(MapFrame.DrawBodyOrbit)));
                panel = new GameObject("SFSNBody.HUD");
                UnityEngine.Object.DontDestroyOnLoad(panel);
                panel.AddComponent<FlightPanel>();
                Debug.Log("[SFSNBody] "+Version+" carregado. F8 abre a aba N-Body.");
            }
            catch
            {
                Unload();
                throw;
            }
        }

        public void Unload()
        {
            PlanetEpoch.Clear();
            harmony?.UnpatchSelf();
            harmony = null;
            if (panel != null) UnityEngine.Object.Destroy(panel);
            Flight.Reset();
        }
    }

    internal static class Flight
    {
        private static GravityField field;
        private static ConditionalWeakTable<Rocket, Carry> carry;
        internal static bool Active = true;
        private static float nextReport;
        internal static Planet ReferenceBody;
        internal static double Extra;
        internal static float LastSample;
        internal static int Sources => field.Count;

        // Both quickload and the timed reverts reuse the existing world
        // controller. Discard the abandoned timeline before SFS spawns ships.
        public static void BeforeLoad()
        {
            try { Reset(); PlanetEpoch.Clear(); }
            catch (Exception e) { Report(e); }
        }

        internal static void Reset()
        {
            FlightPanel.ForgetMission();
            Celestial.Reset();
            field = new GravityField();
            carry = new ConditionalWeakTable<Rocket, Carry>();
            LastSample = float.NegativeInfinity;
            ReferenceBody=null;
            OrbitalFlight.Reset();
            OrbitalMap.Reset();
            nextReport=0;
        }

        internal static void Report(Exception error)
        {
            if (Time.unscaledTime<nextReport) return;
            nextReport=Time.unscaledTime+10;
            Debug.LogWarning("[SFSNBody] Passo ignorado, nova tentativa automática. "+error);
        }

        // In 1.6.00.24 the argument is a velocity increment, already scaled by dt.
        // This explicit interface implementation belongs to rockets only.
        public static void BeforeGravity(Rocket __instance, ref Vector2 __0)
        {
            if (!Active || (__0.x == 0f && __0.y == 0f)) return;
            try
            {
                var world = WorldTime.main;
                var loader = SFS.Base.planetLoader;
                if (world == null || loader == null || !world.realtimePhysics.Value) return;
                var location = __instance.location;
                Planet origin = location.planet.Value;
                double t = world.worldTime;
                if (!field.Prepare(loader.planets, origin, t,Celestial.Current()) ||
                    !field.TryCorrection(location.position.Value, out var a)) return;
                if (field.Count == 0) return;
                var memory = carry.GetValue(__instance, CreateCarry);
                if (!ReferenceEquals(memory.Origin, origin) || t < memory.Time || t - memory.Time > 0.5)
                    memory.X = memory.Y = 0;
                memory.Time = t;
                memory.Origin = origin;
                Vector2 v = ((I_Physics)__instance).LocalVelocity;
                double dt = Time.fixedDeltaTime;
                float dx = Carry.Kick(v.x, __0.x, a.x * dt, ref memory.X);
                float dy = Carry.Kick(v.y, __0.y, a.y * dt, ref memory.Y);
                if (!GravityField.Finite(dx) || !GravityField.Finite(dy) ||
                    !GravityField.Finite(v.x + dx) || !GravityField.Finite(v.y + dy))
                {
                    memory.X = memory.Y = 0;
                    return;
                }
                __0 = new Vector2(dx, dy);
                if (PlayerController.main!=null && ReferenceEquals(PlayerController.main.player.Value,__instance))
                {
                    ReferenceBody = origin;
                    Extra = Math.Sqrt(a.x * a.x + a.y * a.y);
                    LastSample = Time.unscaledTime;
                }
            }
            catch (Exception error)
            {
                carry.Remove(__instance);
                Report(error);
            }
        }

        private static readonly ConditionalWeakTable<Rocket,Carry>.CreateValueCallback CreateCarry =
            rocket=>new Carry();
    }

    public sealed partial class FlightPanel : MonoBehaviour
    {
        private bool visible;
        private bool inWorld;
        private float nextRefresh;
        private string status;

        private void OpenPanel()
        {
            visible=true;
            if(showPlan && selectedPlan!=null)
            {
                choosing=editing=false;
                planning=true;
                viewPage=0;
            }
            syncAt=nextRefresh=0;
        }

        private void Update()
        {
            if (Words.Use(SFS.Translations.Loc.languageName))
            {
                RemoveNative();
                nativeRetry=nextRefresh=0;
                OrbitalMap.ClearForecast();
                if (inWorld && choosing && !planning) Choose();
            }
            if (WorldTime.main == null)
            {
                if (inWorld) { Flight.Reset(); PlanetEpoch.Clear(); ForgetMenu(); }
                inWorld = false;
                return;
            }
            inWorld = true;
            PollPlanner(WorldTime.main.worldTime);
            if (Flight.Active) OrbitalMap.Controls();
            if (Flight.Active && Input.GetKeyDown(KeyCode.F7) &&
                !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift)) EditTime();
            if (visible && editing) TimeKeyboard();
            if (visible && planning && budgetEditing) BudgetKeyboard();
            if (Input.GetKeyDown(KeyCode.F8))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    ToggleFlight();
                    visible = true;
                }
                else
                {
                    if(visible) visible=choosing=editing=planning=budgetEditing=false;
                    else OpenPanel();
                }
                nextRefresh = 0;
            }
            if (!visible || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.2f;
            if (!Flight.Active) status = "N-Body • "+Words.T("Desligado");
            else if (!WorldTime.main.realtimePhysics.Value) status = Words.T("Avanço orbital")+" • "+OrbitalFlight.Mode;
            else if (Time.timeScale==0) status=Words.T("Pausa");
            else if (Time.unscaledTime - Flight.LastSample > 0.5f) status = Words.T("Aguardando foguete");
            else status = $"{Words.Name(Flight.ReferenceBody)} + {Flight.Sources} • Δa {Flight.Extra:0.00E+0} m/s²";
        }

    }
}
