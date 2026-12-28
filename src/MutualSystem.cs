using System;
using System.Collections.Generic;

namespace SFSNBody
{
    // Barycentric coordinates. This object contains only numeric state, and
    // is cloned before prediction so the worker cannot move the live system.
    internal sealed partial class MutualSystem
    {
        internal readonly Ephemeris Model;
        internal readonly Double2[] R,V,A;
        internal readonly double MaxStep;
        internal System.Threading.CancellationToken Cancellation;
        internal double Time {get;private set;}
        private readonly Dictionary<string,int> names;
        private readonly Double2[] error;
        private const double Outer=1.3512071919596578,Inner=1-2*Outer;
        private const double W1=-1.177679984178871,W2=0.23557321335935813,W3=0.7845136104775573;
        private const double W0=1-2*(W1+W2+W3);

        private MutualSystem(Ephemeris model,MutualSystem layout=null)
        {
            Model=model;
            int count=model.Bodies.Length;
            R=new Double2[count]; V=new Double2[count]; A=new Double2[count];
            error=new Double2[count];
            saved=new Double2[count*3];
            if (layout!=null && ReferenceEquals(layout.Model,model))
            {
                // Only immutable layout data is shared. Each worker owns
                // its numerical state, flags, cancellation and scratch arrays.
                names=layout.names;
                groupOf=layout.groupOf;
                masses=layout.masses;
                radii=layout.radii;
                largestMu=layout.largestMu;
                outerStep=layout.outerStep;
                shifted=new Double2[count];
                local=new LocalBody[count];
                groups=new Family[layout.groups.Length];
                for(int i=0;i<groups.Length;i++)
                {
                    var g=layout.groups[i];
                    groups[i]=new Family{Members=g.Members,Step=g.Step};
                }
                return;
            }
            names=new Dictionary<string,int>(count);
            for(int i=0;i<count;i++) names.Add(model.Bodies[i].Name,i);
            BuildGroups();
        }

        internal MutualSystem(Ephemeris model,double epoch):this(model)
        {
            Time=epoch;
            var original=new Propagator(model);
            original.At(epoch);
            double total=0;
            Double2 center=default,velocity=default;
            MaxStep=3600;
            for(int i=0;i<R.Length;i++)
            {
                var b=model.Bodies[i];
                R[i]=original.Offset(i);
                V[i]=original.RelativeVelocity(i);
                center+=R[i]*b.Mu;
                total+=b.Mu;
                if (b.Parent<0) continue;
                MaxStep=Math.Min(MaxStep,0.055*InitialScale(i));
            }
            if (!(MaxStep>0) || !(total>0) || !GravityField.Finite(epoch))
                throw new ArithmeticException("Invalid initial system");
            SeedBinaries();
            for(int i=0;i<R.Length;i++) velocity+=V[i]*masses[i];
            for(int i=0;i<R.Length;i++)
            {
                R[i]-=center/total;
                V[i]-=velocity/total;
            }
            Accelerations();
        }

        internal int Index(string name)=>names[name];
        internal MutualSystem Fork(Ephemeris model)=>new MutualSystem(this,model);

        private MutualSystem(MutualSystem source,Ephemeris model):this(model,source)
        {
            Time=source.Time;
            MaxStep=source.MaxStep;
            if (ReferenceEquals(source.Model,model))
            {
                Array.Copy(source.R,R,R.Length);
                Array.Copy(source.V,V,V.Length);
                Array.Copy(source.A,A,A.Length);
                Array.Copy(source.error,error,error.Length);
                if (source.RailsCount>0)
                    for(int g=0;g<groups.Length;g++)
                        if (source.groups[g].Rails) Hold(g);
                return;
            }
            for(int i=0;i<R.Length;i++)
            {
                int j=source.Index(model.Bodies[i].Name);
                R[i]=source.R[j]; V[i]=source.V[j]; A[i]=source.A[j]; error[i]=source.error[j];
                if (source.OnRails(j)) Hold(groupOf[i]);
            }
        }

        private void Accelerations()
        {
            Array.Clear(A,0,A.Length);
            var b=Model.Bodies;
            for(int i=0;i<R.Length;i++)
            {
                double x=R[i].x,y=R[i].y,mu=masses[i],ax=A[i].x,ay=A[i].y;
                bool held=RailsCount>0 && OnRails(i);
                for(int j=i+1;j<R.Length;j++)
                {
                    if (held && groupOf[i]==groupOf[j]) continue;
                    double dx=R[j].x-x,dy=R[j].y-y,r2=dx*dx+dy*dy;
                    double radius=radii[i]+radii[j];
                    if (!(r2>radius*radius))
                    {
                        if (r2<=radius*radius && groupOf[i]==groupOf[j]) throw new FamilyContact(i,j);
                        throw new ArithmeticException("Celestial contact: "+b[i].Name+" / "+b[j].Name);
                    }
                    double inv=1/(r2*Math.Sqrt(r2));
                    double alpha=inv*masses[j],beta=inv*mu;
                    ax+=dx*alpha; ay+=dy*alpha;
                    A[j].x-=dx*beta; A[j].y-=dy*beta;
                }
                A[i].x=ax; A[i].y=ay;
            }
            if (RailsCount>0) ShareExternalForce(false);
        }

        private void Drift(double dt)
        {
            for(int i=0;i<R.Length;i++)
            {
                // Short physics ticks can be tiny compared to a solar coordinate.
                var increment=V[i]*dt-error[i];
                var next=R[i]+increment;
                error[i]=(next-R[i])-increment;
                R[i]=next;
            }
        }
        private void Kick(double dt)
        {
            Accelerations();
            for(int i=0;i<V.Length;i++) V[i]+=A[i]*dt;
        }

        internal void Advance(double time,WarpTrack track=null)=>TryAdvance(time,track,true);

        // A forecast can retry a shorter window *before* any family is
        // switched to prescribed motion. The live path always allows it.
        internal bool TryAdvance(double time,WarpTrack track,bool allowFallback)
        {
            if (time==Time) return true;
            double delta=time-Time;
            if (!GravityField.Finite(delta) || Math.Abs(delta)>Math.Max(MaxStep,outerStep)*65536)
                throw new ArithmeticException("Celestial time jump");
            Snapshot();
            while(true)
            {
                try
                {
                    StepSystem(delta,time,track);
                    return true;
                }
                catch(FamilyContact collision)
                {
                    int group=groupOf[collision.First];
                    if (group==0 || group!=groupOf[collision.Second] || groups[group].Rails) throw;
                    Restore();
                    if (!allowFallback)
                    {
                        track?.Clear();
                        Accelerations();
                        if (RailsCount>0) CorrectFrameAcceleration(Time);
                        return false;
                    }
                    Hold(group);
                    ProjectFamilies(Time);
                    Accelerations();
                    CorrectFrameAcceleration(Time);
                    Snapshot();
                }
            }
        }

        private void StepSystem(double delta,double time,WarpTrack track)
        {
            if (RailsCount>0 || (outerStep>MaxStep && Math.Abs(delta)>MaxStep)) AdvanceGroups(delta,time,track);
            else
            {
                int count=Math.Max(1,(int)Math.Ceiling(Math.Abs(delta)/MaxStep));
                track?.Begin(this,time,count);
                if (track!=null && count>1)
                {
                    for(int k=0;k<count;k++) { Direct(delta/count,MaxStep); track.Record(k+1); }
                }
                else { Direct(delta,MaxStep); track?.Record(1); }
            }
            Accelerations();
            if (RailsCount>0) CorrectFrameAcceleration(time);
            for(int i=0;i<R.Length;i++)
                if (!GravityField.Valid(R[i]) || !GravityField.Valid(V[i]) || !GravityField.Valid(A[i]))
                    throw new ArithmeticException("Invalid celestial state");
            Time=time;
        }

        private void Direct(double delta,double limit)
        {
            if (!(limit>0) || Math.Abs(delta)>limit*65536) throw new ArithmeticException("Unresolved encounter");
            int count=Math.Max(1,(int)Math.Ceiling(Math.Abs(delta)/limit));
            double h=delta/count;
            // Yoshida's symmetric sixth-order composition on long steps.
            // The fourth-order form suffices at the smaller flight cadence.
            for(int k=0;k<count;k++)
            {
                if ((k&31)==0) Cancellation.ThrowIfCancellationRequested();
                if (Math.Abs(h)>limit*0.1)
                {
                    Drift(h*W3/2);
                    Kick(h*W3);
                    Drift(h*(W3+W2)/2);
                    Kick(h*W2);
                    Drift(h*(W2+W1)/2);
                    Kick(h*W1);
                    Drift(h*(W1+W0)/2);
                    Kick(h*W0);
                    Drift(h*(W0+W1)/2);
                    Kick(h*W1);
                    Drift(h*(W1+W2)/2);
                    Kick(h*W2);
                    Drift(h*(W2+W3)/2);
                    Kick(h*W3);
                    Drift(h*W3/2);
                    continue;
                }
                Drift(h*Outer/2);
                Kick(h*Outer);
                Drift(h*(Outer+Inner)/2);
                Kick(h*Inner);
                Drift(h*(Outer+Inner)/2);
                Kick(h*Outer);
                Drift(h*Outer/2);
            }
        }
    }
}
