using System;
using System.Collections.Generic;
using SFS.WorldBase;

namespace SFSNBody
{
    // The stock integrator already supplies gravity from the reference planet.
    // This field contains only the remaining acceleration in its moving frame.
    internal sealed class GravityField
    {
        private struct Source
        {
            internal Double2 Offset;
            internal double Mu;
        }

        private Source[] sources = Array.Empty<Source>();
        private Planet center;
        private Dictionary<string, Planet> system;
        private double epoch;
        internal int Count { get; private set; }
        internal Double2 FrameAcceleration { get; private set; }

        internal static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        internal static bool Valid(Double2 v) => Finite(v.x) && Finite(v.y);

        // SFS calls its gravitational parameter (g_surface * radius^2) "mass".
        private static bool Add(ref Double2 sum, Double2 toSource, double mu)
        {
            double r2 = toSource.x * toSource.x + toSource.y * toSource.y;
            if (!(r2 > 0) || !Finite(r2) || !Finite(mu) || mu < 0) return false;
            double scale = mu / (r2 * Math.Sqrt(r2));
            sum.x += toSource.x * scale;
            sum.y += toSource.y * scale;
            return Valid(sum);
        }

        // Each Kepler orbit is relative to its parent. Summing the actual
        // accelerations along that chain accounts for the prescribed ephemeris.
        // In particular, a moon does not move its parent in stock SFS.
        private static bool ReadOrbit(Planet body, double time, int limit, bool needFrame,
            out Double2 position, out Double2 frame, out Planet root)
        {
            position = frame = default;
            root = body;
            while (!ReferenceEquals(root.parentBody, null))
            {
                if (--limit <= 0 || root.orbit == null) return false;
                Double2 offset = root.orbit.GetLocation(time).position;
                position += offset;
                root = root.parentBody;
                if (needFrame && !Add(ref frame, -offset, root.mass)) return false;
            }
            return Valid(position);
        }

        // Reuse the same snapshot for every rocket in the same simulation tick.
        private MutualSystem current;
        private int loadedCount;
        internal bool Prepare(Dictionary<string, Planet> planets, Planet origin, double time,MutualSystem moving=null)
        {
            if (planets == null || !PhysicalBodies.Includes(origin) || !Finite(time)) return false;
            if (ReferenceEquals(center, origin) && ReferenceEquals(system, planets)
                && ReferenceEquals(current,moving) && epoch == time && loadedCount==planets.Count) return true;

            center = null;
            Count = 0;
            current=moving;
            loadedCount=planets.Count;
            if (moving!=null)
            {
                if (moving.Time!=time || loadedCount!=moving.Model.LoadedCount) return false;
                if (sources.Length<moving.R.Length) sources=new Source[moving.R.Length];
                int index=moving.Index(origin.codeName);
                for(int i=0;i<moving.R.Length;i++)
                {
                    if (i==index) continue;
                    sources[Count++]=new Source {Offset=moving.R[i]-moving.R[index],Mu=moving.Model.Bodies[i].Mu};
                }
                FrameAcceleration=moving.A[index];
                epoch=time;
                system=planets;
                center=origin;
                return true;
            }
            if (!ReadOrbit(origin, time, planets.Count, true, out var home, out var frame, out var root))
                return false;
            if (sources.Length < planets.Count) sources = new Source[planets.Count];
            foreach (Planet p in planets.Values)
            {
                if (ReferenceEquals(p, origin) || !PhysicalBodies.Includes(p)) continue;
                if (!ReadOrbit(p, time, planets.Count, false, out var pos, out _, out var otherRoot)
                    || !ReferenceEquals(root, otherRoot)) return false;
                sources[Count++] = new Source { Offset = pos - home, Mu = p.mass };
            }
            FrameAcceleration = frame;
            epoch = time;
            system = planets;
            center = origin;
            return true;
        }

        internal bool TryCorrection(Double2 position, out Double2 correction)
        {
            correction = -FrameAcceleration;
            if (ReferenceEquals(center, null) || !Valid(position)) return false;
            for (int i = 0; i < Count; ++i)
            {
                ref readonly var s = ref sources[i];
                if (!(s.Mu>0)) continue;
                double x=s.Offset.x-position.x,y=s.Offset.y-position.y;
                double r2=x*x+y*y;
                if (!(r2>0 && r2<=double.MaxValue)) return false;
                double scale=s.Mu/(r2*Math.Sqrt(r2));
                correction.x+=x*scale;
                correction.y+=y*scale;
            }
            // A non-finite term cannot become finite through later additions.
            return Valid(correction);
        }
    }

    // Unity stores local velocity as floats. Retain sub-ULP perturbations for
    // the next tick without feeding back drag, engine or collision impulses.
    internal sealed class Carry
    {
        internal double X, Y;
        internal double Time = double.NaN;
        internal Planet Origin;
        internal static float Kick(float velocity, float stock, double extra, ref double residual)
        {
            float baseline = velocity + stock;
            double target = (double)baseline + extra + residual;
            float delta = (float)(target - velocity);
            float actual = velocity + delta;
            residual = target - actual;
            return delta;
        }
    }
}
