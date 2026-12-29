using System;

namespace SFSNBody
{
    internal sealed partial class MutualSystem
    {
        // A planet pack can contain satellite systems that are stable only
        // on the prescribed SFS paths. Isolate a real local contact instead
        // of resetting every planet. No change to unrelated systems.
        private sealed class FamilyContact : ArithmeticException
        {
            internal readonly int First,Second;
            internal FamilyContact(int i,int j):base("Local body contact") { First=i; Second=j; }
        }
        private readonly Double2[] saved;
        private Propagator prescribed;
        internal int RailsCount { get;private set; }
        internal string RailsNames {get;private set;}
        internal bool OnRails(int i)=>groups[groupOf[i]].Rails;

        private void Snapshot()
        {
            Array.Copy(R,0,saved,0,R.Length);
            Array.Copy(V,0,saved,R.Length,R.Length);
            Array.Copy(error,0,saved,2*R.Length,R.Length);
        }
        private void Restore()
        {
            Array.Copy(saved,0,R,0,R.Length);
            Array.Copy(saved,R.Length,V,0,V.Length);
            Array.Copy(saved,2*R.Length,error,0,error.Length);
        }

        private void Hold(int g)
        {
            var family=groups[g];
            if (family.Rails) return;
            family.Rails=true;
            RailsNames+=(RailsCount==0 ? "" : ", ")+Model.Bodies[family.Members[0]].Display;
            RailsCount++;
            if (prescribed==null) prescribed=new Propagator(Model);
            prescribed.IncludeFamily(family.Members);
        }

        private void ProjectFamilies(double t)
        {
            foreach(var family in groups) if (family.Rails) ProjectFamily(family,t,0);
        }

        // Relative SFS locations are translated onto the moving group
        // barycentre, preserving the total momentum and centre of mass.
        private void ProjectFamily(Family family,double t,double drift)
        {
            prescribed.At(t);
            int p=family.Members[0];
            var parentR=prescribed.Offset(p);
            var parentV=prescribed.RelativeVelocity(p);
            Double2 offset=default,velocity=default;
            double mass=0;
            foreach(int i in family.Members)
            {
                mass+=masses[i];
                offset+=((R[i]-R[p])-(prescribed.Offset(i)-parentR))*masses[i];
                velocity+=((V[i]-V[p])-(prescribed.RelativeVelocity(i)-parentV))*masses[i];
            }
            var anchor=R[p]+offset/mass;
            var speed=V[p]+velocity/mass;
            Double2 momentum=default;
            foreach(int i in family.Members) momentum+=V[i]*masses[i];
            anchor+=momentum*(drift/mass);
            foreach(int i in family.Members)
            {
                R[i]=anchor+(prescribed.Offset(i)-parentR);
                V[i]=speed+(prescribed.RelativeVelocity(i)-parentV);
                error[i]=default;
            }
        }

        private void CorrectFrameAcceleration(double t)
        {
            prescribed.At(t);
            ShareExternalForce(true);
        }

        private void ShareExternalForce(bool includeRelative,Double2[] destination=null)
        {
            if (destination==null) destination=A;
            foreach(var family in groups)
            {
                if (!family.Rails) continue;
                int p=family.Members[0];
                double mass=0;
                Double2 sum=default;
                foreach(int i in family.Members)
                {
                    mass+=masses[i];
                    var local=includeRelative ? prescribed.RelativeAcceleration(i)-prescribed.RelativeAcceleration(p) : default;
                    sum+=(A[i]-local)*masses[i];
                }
                var mean=sum/mass;
                foreach(int i in family.Members)
                    destination[i]=includeRelative ? mean+(prescribed.RelativeAcceleration(i)-prescribed.RelativeAcceleration(p)) : mean;
            }
        }

        internal Double2[] SampleRails(double t,bool externalReady)
        {
            // Held families have no internal pair forces. At a group step
            // boundary External has already summed and shared their forces.
            // Only held entries in the scratch array are valid. Keep A
            // intact for the next kick at the same coordinates.
            if (!externalReady) Accelerations();
            prescribed.At(t);
            ShareExternalForce(true,shifted);
            return shifted;
        }
    }
}
