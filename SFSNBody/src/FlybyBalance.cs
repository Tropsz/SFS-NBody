using System;

namespace SFSNBody
{
    internal sealed partial class MissionPlanner
    {
        // For a ballistic assist, incoming and outgoing speeds at periapsis
        // must agree. Vary dates jointly, so fixing one bend doesn't destroy
        // the previous one. Trial still enforces every radius and budget.
        private void BalanceFlybys(double[] x)
        {
            int m=n-2;
            var kicks=new double[m];
            var test=new double[m];
            var jac=new double[m,n];
            var a=new double[m,m+1];
            var direction=new double[n];
            var trial=new double[n];
            double Unit(int j)=>j==0 ? Math.Min(1,fastPeriod/span) : Math.Min(1,fastPeriod/scale[j]);
            double Residual(double[] at,double[] f)
            {
                double cost=Evaluate(at,epoch+span*at[0],null,out bool ok,out _,f);
                if(!ok || !GravityField.Finite(cost)) return double.PositiveInfinity;
                double sum=0;
                for(int i=0;i<m;i++) sum+=f[i]*f[i];
                return sum;
            }
            double error=Residual(x,kicks);
            if(!GravityField.Finite(error)) return;
            for(int step=0;step<12 && error>0;step++)
            {
                token.ThrowIfCancellationRequested();
                for(int j=0;j<n;j++)
                {
                    Array.Copy(x,trial,n);
                    double h=1e-6*Unit(j);
                    trial[j]+=h;
                    if(!GravityField.Finite(Evaluate(trial,epoch+span*trial[0],null,out _,out _,test))) return;
                    for(int i=0;i<m;i++) jac[i,j]=(test[i]-kicks[i])*1e6;
                }
                // Minimum-norm date adjustment from the damped normal equations.
                for(int i=0;i<m;i++)
                {
                    for(int k=0;k<m;k++)
                    {
                        double dot=0;
                        for(int j=0;j<n;j++) dot+=jac[i,j]*jac[k,j];
                        a[i,k]=dot;
                    }
                    a[i,i]+=Math.Max(1e-8,1e-9*a[i,i]);
                    a[i,m]=-kicks[i];
                }
                for(int i=0;i<m;i++)
                {
                    double d=a[i,i];
                    if(!(d>0)) return;
                    for(int k=i;k<=m;k++) a[i,k]/=d;
                    for(int r=0;r<m;r++) if(r!=i)
                    {
                        double v=a[r,i];
                        for(int k=i;k<=m;k++) a[r,k]-=v*a[i,k];
                    }
                }
                for(int j=0;j<n;j++)
                {
                    double d=0;
                    for(int i=0;i<m;i++) d+=jac[i,j]*a[i,m];
                    direction[j]=d*Unit(j);
                }
                bool moved=false;
                for(double w=1;w>=1.0/256;w*=0.5)
                {
                    bool valid=true;
                    for(int j=0;j<n;j++)
                    {
                        trial[j]=x[j]+w*direction[j];
                        if(!(trial[j]>=0 && trial[j]<=1)) valid=false;
                    }
                    if(!valid) continue;
                    double next=Residual(trial,test);
                    if(!(next<error)) continue;
                    Trial(trial);
                    Array.Copy(trial,x,n);
                    Array.Copy(test,kicks,m);
                    error=next;
                    moved=true;
                    break;
                }
                if(!moved) return;
            }
        }
    }
}
