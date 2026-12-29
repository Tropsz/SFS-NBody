using System;
using System.Collections.Generic;
using SFS.WorldBase;

namespace SFSNBody
{
    // Only the current level is visible. Selecting a name and navigating
    // into a body's satellite system are separate operations.
    internal sealed class BodyBrowser
    {
        private readonly List<Planet> all=new List<Planet>();
        internal readonly List<Planet> Rows=new List<Planet>();
        internal Planet Center { get; private set; }
        internal Planet Parent=>Center?.parentBody;

        internal void Clear()
        {
            Rows.Clear();
            all.Clear();
            Center=null;
        }

        internal bool HasChildren(Planet body) =>
            all.Exists(p=>ReferenceEquals(p.parentBody,body) && !ReferenceEquals(p,body));

        internal void Open(IEnumerable<Planet> planets,Planet local)
        {
            Clear();
            foreach (var body in planets)
                if (PhysicalBodies.Includes(body)) all.Add(body);
            if (!all.Exists(p=>ReferenceEquals(p,local)))
                local=all.Find(p=>ReferenceEquals(p.parentBody,null));
            if (ReferenceEquals(local,null)) return;
            // A moon without satellites belongs in its planet's list.
            if (!HasChildren(local) && !ReferenceEquals(local.parentBody,null))
                local=local.parentBody;
            Visit(local);
        }

        private static double Distance(Planet p)
        {
            double a=p.orbit?.sma ?? double.PositiveInfinity;
            return a>0 ? a : double.PositiveInfinity;
        }

        internal void Visit(Planet body)
        {
            if (ReferenceEquals(body,null)) return;
            Center=body;
            Rows.Clear();
            foreach (var p in all)
                if (ReferenceEquals(p.parentBody,body) && !ReferenceEquals(p,body)) Rows.Add(p);
            Rows.Sort((a,b)=>{
                int order=Distance(a).CompareTo(Distance(b));
                return order!=0 ? order : string.CompareOrdinal(a.codeName,b.codeName);
            });
            Rows.Insert(0,body);
        }
    }
}
