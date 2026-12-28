using System;

namespace SFSNBody
{
    // Immutable drawing data. Built on the forecast worker, never used by
    // the physical integrator, orbit editor, maneuver logic or save system.
    internal sealed class PlotPath
    {
        internal readonly Prediction Forecast;
        internal readonly double[] Times;
        internal readonly Double2[] Positions;
        internal readonly Double2[] Differences;
        internal const int VertexLimit=24000;
        // Only arrays from an already retired plot may be handed to another
        // worker. Forecast samples can still be read by cancelled jobs.
        internal readonly struct Storage
        {
            internal readonly double[] Times;
            internal readonly Double2[] Positions,Differences;
            internal Storage(PlotPath retired)
            {
                Times=retired?.Times;
                Positions=retired?.Positions;
                Differences=retired?.Differences;
            }
        }
        internal PlotPath(Prediction current,Prediction previous,Storage spare=default)
        {
            Forecast=current;
            int intervals=current.Points.Count-1;
            // Never change the density of the near arc when the tail grows
            // past a point threshold. Spend the remaining budget on the tail.
            int dense=Math.Min(384,intervals);
            int tail=intervals-dense;
            int tailSamples=Math.Min(tail*3,VertexLimit-1-4*dense);
            int count=4*dense+tailSamples+1;
            Times=spare.Times?.Length==count ? spare.Times : new double[count];
            Positions=spare.Positions?.Length==count ? spare.Positions : new Double2[count];
            for (int i=0, k=0;i<intervals;i++)
            {
                int subdivisions=i<dense ? 4 :
                    (i+1-dense)*tailSamples/tail-(i-dense)*tailSamples/tail;
                for(int j=0;j<subdivisions;j++,k++)
                {
                    double u=(double)j/subdivisions;
                    Times[k]=current.Times[i]+(current.Times[i+1]-current.Times[i])*u;
                    Positions[k]=j==0 ? current.Points[i] : current.Between(i,u);
                }
            }
            Positions[count-1]=current.Points[intervals];
            Times[count-1]=current.Times[intervals];
            foreach(var point in Positions)
                if (!GravityField.Valid(point) || Math.Abs(point.x)>1e35 || Math.Abs(point.y)>1e35)
                    throw new ArithmeticException("Invalid plot coordinate");
            if (previous==null || previous.Frame!=current.Frame || previous.Reference!=current.Reference ||
                previous.Points.Count<2 || previous.Start.Time>current.Start.Time ||
                previous.Start.Time+previous.Duration<=current.Start.Time || intervals<1) return;

            // Align by absolute simulation time, never by array index. This
            // prevents dragging the old trajectory along during fast timewarp.
            var axis=current.Axis;
            var old=previous.Axis;
            double c=old.x*axis.x+old.y*axis.y, s=old.x*axis.y-old.y*axis.x;
            int segment=0;
            double oldEnd=previous.Times[previous.Times.Count-1];
            int overlap=Array.BinarySearch(Times,oldEnd);
            overlap=overlap<0 ? ~overlap : overlap+1;
            if (overlap<=1) return;
            if (spare.Differences?.Length==overlap)
            {
                Differences=spare.Differences;
                Array.Clear(Differences,0,overlap);
            }
            else Differences=new Double2[overlap];
            for(int i=1;i<overlap;i++)
            {
                double t=Times[i];
                while(segment+1<previous.Times.Count && previous.Times[segment+1]<t) segment++;
                if (segment+1>=previous.Times.Count) break;
                double dt=previous.Times[segment+1]-previous.Times[segment];
                if (dt<=0) continue;
                var p=previous.Between(segment,(t-previous.Times[segment])/dt);
                if (current.Frame==2) p=new Double2(c*p.x-s*p.y,s*p.x+c*p.y);
                var diff=p-Positions[i];
                // Do not bridge discontinuities, save reloads or different flybys.
                double span=(previous.Points[segment+1]-previous.Points[segment]).magnitude;
                if (span<=0 || diff.sqrMagnitude>=span*span) continue;
                double fade=Math.Min(1,(oldEnd-t)/dt);
                Differences[i]=diff*(fade*(1-diff.sqrMagnitude/(span*span)));
            }
        }

        internal static double OldWeight(double elapsed,double duration)
        {
            double x=Math.Max(0,Math.Min(1,elapsed/duration));
            return 1-x*x*(3-2*x);
        }
    }
}
