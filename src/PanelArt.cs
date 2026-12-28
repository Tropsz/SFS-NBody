using System;
using UnityEngine;
using Image=UnityEngine.UI.Image;

namespace SFSNBody
{
    // A single, small sprite sheet for the HUD. Draw the linework in a
    // 32-unit square so mipmaps keep the strokes smooth at different scales.
    internal enum Symbol { None, Open, Hide, Local, Target, Clock, Orbit, Erase,
        Next, Back, Power, Camera, Marker, Curve, Bodies, Fade, Frame }

    internal static class IconSheet
    {
        internal const int Cell=64, Size=4*Cell;
        private static double Length(double x,double y)=>Math.Sqrt(x*x+y*y);
        private static bool Line(double x,double y,double a,double b,double c,double d,double radius=1.45)
        {
            double dx=c-a,dy=d-b;
            double t=Math.Max(0,Math.Min(1,((x-a)*dx+(y-b)*dy)/(dx*dx+dy*dy)));
            double u=x-a-t*dx,v=y-b-t*dy;
            return u*u+v*v<=radius*radius;
        }

        private static double Ink(Symbol id,double x,double y)
        {
            double u=x-16,v=y-16,r=Length(u,v);
            bool draw=false;
            switch(id)
            {
                case Symbol.Open:
                    if (x>=11 && Math.Abs(v)<(25-x)*0.54) return 1;
                    return r<=13 ? 0.74 : r<14.2 ? 0.16 : 0;
                case Symbol.Hide: draw=Line(Math.Abs(u),y,0,11,10,21,1.8); break;
                case Symbol.Next: draw=Line(x,Math.Abs(v),21,0,11,10,1.8); break;
                case Symbol.Back: draw=Line(x,Math.Abs(v),11,0,21,10,1.8); break;
                case Symbol.Local:
                    draw=Math.Abs(r-9)<1.3 || r<3.2 ||
                        (r>10 && r<15 && Math.Min(Math.Abs(u),Math.Abs(v))<1.4);
                    break;
                case Symbol.Target:
                    draw=r<4.8 || (Math.Abs(Math.Max(Math.Abs(u),Math.Abs(v))-11.6)<1.5 &&
                        Math.Min(Math.Abs(u),Math.Abs(v))>5);
                    break;
                case Symbol.Clock:
                    draw=Math.Abs(r-12)<1.45 || Line(x,y,16,9,16,16) || Line(x,y,16,16,22,19);
                    break;
                case Symbol.Orbit:
                    double a=0.866*u-0.5*v,b=0.5*u+0.866*v;
                    draw=r<4 || Math.Abs(Length(a,2*b)-14)<1.75 || Length(x-24,y-6.2)<3.3;
                    break;
                case Symbol.Erase:
                    draw=Line(x,Math.Abs(v),3,0,11,10) || Line(x,Math.Abs(v),11,10,28,10) ||
                        Line(x,y,28,6,28,26) || Line(x,y,15,12,23,20) || Line(x,y,15,20,23,12);
                    break;
                case Symbol.Power:
                    draw=(Math.Abs(r-11)<1.65 && (v>0 || Math.Abs(u)>5)) || Line(x,y,16,3,16,16,1.65);
                    break;
                case Symbol.Camera:
                    draw=(Math.Abs(u)<14 && Math.Abs(y-17.5)<9.5 && Math.Abs(Length(u,y-18)-5.5)>1.75)
                        || (y>=5 && y<=9 && Math.Abs(u)<6);
                    break;
                case Symbol.Marker:
                    draw=Math.Abs(r-9.5)<1.45 || r<3.6 || (y>25 && y<30 && Math.Abs(u)<30-y);
                    break;
                case Symbol.Curve:
                    draw=Math.Abs(Length(u,1.5*v)-13)<1.65 || Length(u+5,v)<3.2;
                    break;
                case Symbol.Bodies:
                    draw=Length(x-11,y-19)<7.6 || Length(x-23,y-8)<4.3 ||
                        (Math.Abs(Length(x-12,y-15)-13)<1.2 && v>0 && u>1);
                    break;
                case Symbol.Fade:
                    return r<12.5 ? (34-x)/32 : 0;
                case Symbol.Frame:
                    draw=Line(x,y,7,5,7,25) || Line(x,y,7,25,27,25) ||
                        Line(x,y,7,25,23,9) || Length(x-23,y-9)<3.8;
                    break;
            }
            return draw ? 1 : 0;
        }

        internal static Color32[] Pixels()
        {
            var pixels=new Color32[Size*Size];
            for(int i=0;i<(int)Symbol.Frame;i++)
            for(int y=0;y<Cell;y++)
            for(int x=0;x<Cell;x++)
            {
                int j=(i/4*Cell+Cell-1-y)*Size+(i%4*Cell+x);
                double alpha=Ink((Symbol)(i+1),(x+0.5)*0.5,(y+0.5)*0.5);
                pixels[j]=i==0 && alpha==0.74 ? new Color32(14,29,48,189) :
                    new Color32(255,255,255,(byte)(255*alpha));
            }
            return pixels;
        }
    }

    public sealed partial class FlightPanel
    {
        private Texture2D sheet;
        private readonly Sprite[] icons=new Sprite[(int)Symbol.Frame+1];
        private Sprite Icon(Symbol id)
        {
            if (sheet==null)
            {
                sheet=new Texture2D(IconSheet.Size,IconSheet.Size,TextureFormat.RGBA32,true)
                    {name="N-Body HUD",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
                sheet.SetPixels32(IconSheet.Pixels());
                sheet.Apply(true,true);
            }
            int i=(int)id-1;
            if (icons[i]==null)
            {
                int n=IconSheet.Cell;
                icons[i]=Sprite.Create(sheet,new Rect(i%4*n,i/4*n,n,n),new Vector2(0.5f,0.5f),
                    100,0,SpriteMeshType.FullRect);
            }
            return icons[i];
        }

        private Image Glyph(Transform parent,Symbol id,int x,int y,int size,Color color)
        {
            var rect=Group(id.ToString(),parent,size,size);
            Place(rect,x,y,size,size);
            var image=rect.gameObject.AddComponent<Image>();
            image.sprite=Icon(id);
            image.color=color;
            image.raycastTarget=false;
            return image;
        }

        private void ReleaseArt()
        {
            for(int i=0;i<icons.Length;i++)
            {
                if (icons[i]!=null) Destroy(icons[i]);
                icons[i]=null;
            }
            if (sheet!=null) Destroy(sheet);
            sheet=null;
        }
    }
}
