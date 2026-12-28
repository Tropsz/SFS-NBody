using System;
using SFS.WorldBase;

namespace SFSNBody
{
    // A pack may attach clouds, surface props, lighting and invisible
    // reference objects to the same tree as its planets. Keep them on SFS
    // rails, along with any dependent layers. Do not change their transforms.
    internal static class PhysicalBodies
    {
        internal static bool Includes(Planet p)
        {
            for(int depth=0;depth<128;depth++)
            {
                if (ReferenceEquals(p,null) || !(p.mass>0) || !GravityField.Finite(p.mass)) return false;
                var parent=p.parentBody;
                if (ReferenceEquals(parent,null)) return true;
                var o=p.orbit;
                if (o==null || o.direction==0 || !(o.sma>parent.Radius) || !GravityField.Finite(o.sma))
                    return false;
                p=parent;
            }
            return false;
        }
    }
}
