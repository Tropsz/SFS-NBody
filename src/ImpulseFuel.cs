using System;
using System.Collections.Generic;
using SFS.Parts.Modules;
using SFS.World;

namespace SFSNBody
{
    // Match SFS mass units, difficulty multiplier and connected tank groups.
    // Validate the entire debit first, including tanks shared by engines.
    internal sealed class ImpulseFuel
    {
        private readonly Dictionary<ResourceModule,double> debit=new Dictionary<ResourceModule,double>();
        internal static double Required(double mass,double dv,double isp)=>
            mass>0 && isp>0 && dv>0 && GravityField.Finite(mass+dv+isp)
                ? mass*(1-Math.Exp(-dv/(9.8*isp))) : double.NaN;

        internal static string Prepare(Rocket ship,double dv,out ImpulseFuel fuel)
        {
            fuel=new ImpulseFuel();
            if(ship.throttle.output_Throttle.Value>0) return "Zere a potência";
            var engines=new List<EngineModule>();
            var rates=new List<double>();
            double thrust=0,rate=0;
            foreach(var engine in ship.partHolder.GetModules<EngineModule>())
            {
                if(!ReferenceEquals(engine.Rocket,ship) || !engine.engineOn.Value) continue;
                if(engine.throttle_Out.Value>0) return "Zere a potência";
                double weight=engine.thrust.Value*engine.transform.TransformVector(engine.thrustNormal.Value).magnitude;
                double isp=engine.ISP.Value*SFS.Base.worldBase.settings.difficulty.IspMultiplier;
                if(!(isp>0 && weight>0 && GravityField.Finite(weight+isp))) return "Ative um motor";
                engines.Add(engine);
                rates.Add(weight/isp);
                thrust+=weight;
                rate+=weight/isp;
            }
            if(engines.Count==0) return "Ative um motor";
            if(SandboxSettings.main.settings.infiniteFuel) return null;
            var tanks=new HashSet<ResourceModule>(ship.partHolder.GetModules<ResourceModule>());
            double mass=ship.rb2d.mass;
            double used=Required(mass,dv,thrust/rate);
            if(!(used>0 && used<mass)) return "Combustível insuficiente";
            for(int i=0;i<engines.Count;i++)
            {
                var channels=engines[i].source?.sources;
                if(channels==null) return "Combustível insuficiente";
                double unit=0;
                foreach(var flow in channels)
                    if(flow.flowType==FlowModule.FlowType.Negative && flow.flowPercent>0)
                        unit+=flow.flowPercent*flow.resourceType.resourceMass;
                if(!(unit>0 && GravityField.Finite(unit))) return "Combustível insuficiente";
                foreach(var flow in channels)
                {
                    if(flow.flowType!=FlowModule.FlowType.Negative || flow.flowPercent<=0) continue;
                    double amount=used*(rates[i]/rate)*flow.flowPercent/unit;
                    if(flow.sources==null) return "Combustível insuficiente";
                    double sum=0;
                    foreach(var tank in flow.sources)
                    {
                        if(tank==null || !tanks.Contains(tank)) return "Combustível insuficiente";
                        sum+=tank.ResourceAmount;
                    }
                    if(!(sum>=amount && GravityField.Finite(sum))) return "Combustível insuficiente";
                    foreach(var tank in flow.sources)
                    {
                        if(!(tank.ResourceAmount>0)) continue;
                        fuel.debit.TryGetValue(tank,out double prior);
                        double total=prior+amount*(tank.ResourceAmount/sum);
                        if(!(total>0 && total<=tank.ResourceAmount)) return "Combustível insuficiente";
                        fuel.debit[tank]=total;
                    }
                }
            }
            return null;
        }

        internal void Apply(Rocket ship,Double2 velocity)
        {
            I_Physics physics=ship;
            var local=physics.LocalVelocity;
            var global=ship.location.velocity.Value;
            var backup=new Dictionary<ResourceModule,double>();
            void Save(ResourceModule tank)
            {
                if(tank==null || backup.ContainsKey(tank)) return;
                backup.Add(tank,tank.resourcePercent.Value);
                Save(tank.parent);
                if(tank.children!=null) foreach(var child in tank.children) Save(child);
            }
            foreach(var pair in debit) Save(pair.Key);
            try
            {
                foreach(var pair in debit)
                {
                    double before=pair.Key.ResourceAmount;
                    if(before<pair.Value) throw new InvalidOperationException("Tank group changed");
                    pair.Key.TakeResource(pair.Value);
                    if(Math.Abs(before-pair.Key.ResourceAmount-pair.Value)>1e-7*Math.Max(1,before))
                        throw new InvalidOperationException("Incomplete debit");
                }
                physics.LocalVelocity=WorldView.ToLocalVelocity(velocity);
                ship.location.velocity.Value=WorldView.ToGlobalVelocity(physics.LocalVelocity);
            }
            catch
            {
                physics.LocalVelocity=local;
                ship.location.velocity.Value=global;
                foreach(var pair in backup) pair.Key.resourcePercent.Value=pair.Value;
                throw;
            }
        }
    }
}
