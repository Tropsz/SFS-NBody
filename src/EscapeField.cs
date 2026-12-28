using System;

namespace SFSNBody
{
    // At each position in the burn, solve for the velocity whose outgoing
    // hyperbola has the chosen excess velocity. Signed angular momentum
    // selects the same branch, even when thrust has taken many seconds.
    internal struct EscapeField
    {
        private Double2 direction;
        private double speed,mu;
        private int sense;

        internal static bool Build(State state,double gm,out EscapeField field)
        {
            field=default;
            double r=state.R.magnitude,h=Transfer.Cross(state.R,state.V);
            double excess2=state.V.sqrMagnitude-2*gm/r;
            if(!(gm>0 && excess2>0 && Math.Abs(h)>0)) return false;
            var peri=new Double2(state.V.y,-state.V.x)*(h/gm)-state.R/r;
            double angle=Math.Atan2(peri.y,peri.x)+Math.Sign(h)*(Math.PI/2+
                Math.Asin(Math.Min(1,1/peri.magnitude)));
            field=new EscapeField { direction=new Double2(Math.Cos(angle),Math.Sin(angle)),
                speed=Math.Sqrt(excess2),mu=gm,sense=Math.Sign(h) };
            return GravityField.Valid(field.direction);
        }

        internal bool At(Double2 position,out Double2 v)
        {
            v=default;
            double r=position.magnitude;
            double x=position.x*direction.x+position.y*direction.y;
            double y=Transfer.Cross(direction,position);
            double b=y*speed;
            double h=0.5*(sense*Math.Sqrt(b*b+4*mu*Math.Max(0,r-x))-b);
            if(!(Math.Abs(h)>1e-8 && r>0)) return false;
            double k=mu/(r*h);
            v=direction*(speed-k*y)+new Double2(-direction.y,direction.x)*(k*(x-r));
            return GravityField.Valid(v);
        }
    }

    internal sealed partial class DepartureAim
    {
        private EscapeField field;
        private Double2 driftX,driftY,tide;
        private void SetField(double mu)
        {
            if(!EscapeField.Build(start,mu,out field) ||
                !field.At(start.R+new Double2(0.1,0),out var x) ||
                !field.At(start.R+new Double2(0,0.1),out var y)) return;
            driftX=dx-(x-start.V)*10;
            driftY=dy-(y-start.V)*10;
            tide=acceleration+start.R*(mu/Math.Pow(start.R.magnitude,3));
        }

        // Correct the conic's local derivatives with the variational response
        // of the numerical shot. Refresh on a worker during a finite burn.
        internal bool Track(State ship,out Double2 remaining)
        {
            remaining=default;
            if(!field.At(ship.R,out var goal)) return false;
            double dt=ship.Time-start.Time;
            var delta=ship.R-start.R-start.V*dt;
            remaining=goal+tide*dt+driftX*delta.x+driftY*delta.y-ship.V;
            return GravityField.Valid(remaining);
        }
    }
}
