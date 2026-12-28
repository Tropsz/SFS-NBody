using System;

namespace SFSNBody
{
    // Store the request as integer seconds. The slider is just a coarse
    // log-scale input, never the source of truth for a typed duration.
    internal sealed class ForecastTime
    {
        internal const int Year=365*86400, Maximum=10*Year;
        private static readonly int[] factors={Year,86400,3600,60,1};
        private static readonly double logRange=Math.Log(Maximum+1.0);
        internal static double Fraction(int value)=>Math.Log(1.0+Clamp(value))/logRange;
        internal static int FromFraction(double position)=>position<=0 ? 0 : position>=1 ? Maximum :
            Math.Max(1,(int)Math.Round(Math.Exp(logRange*position)-1));
        internal static int Clamp(long value)=>(int)Math.Min(Maximum,Math.Max(0,value));
        internal static string Format(int seconds)
        {
            if (seconds==0) return Words.T("Auto");
            var t=TimeSpan.FromSeconds(seconds);
            if (seconds%86400==0) return t.Days+" d";
            if (seconds<60) return seconds+" s";
            string days=t.Days>0 ? t.Days+"d " : "";
            return days+$"{t.Hours:00}:{t.Minutes:00}:{t.Seconds:00}";
        }

        private readonly int[] fields=new int[5];
        internal int Active {get;private set;}
        private bool replace;
        internal int this[int i]=>fields[i];
        internal long Total
        {
            get
            {
                long sum=0;
                for(int i=0;i<fields.Length;i++) sum+=(long)fields[i]*factors[i];
                return sum;
            }
        }
        internal int Seconds=>Clamp(Total);
        internal void Load(int value)
        {
            value=Clamp(value);
            for(int i=0;i<fields.Length;i++)
            {
                fields[i]=value/factors[i];
                value%=factors[i];
            }
            Select(0);
        }
        internal void Select(int column)
        {
            Active=(column+fields.Length)%fields.Length;
            replace=true;
        }
        internal void Digit(int n)
        {
            long value=replace ? n : (long)fields[Active]*10+n;
            if (n>=0 && n<=9 && value<=Maximum)
            {
                fields[Active]=(int)value;
                replace=false;
            }
        }
        internal void Backspace()
        {
            fields[Active]=replace ? 0 : fields[Active]/10;
            replace=false;
        }
    }
}
