using System;
using System.IO;
using static System.FormattableString;

namespace Studio;

internal enum EdgeMode { Crop, Maintain, Mask }

internal readonly record struct FrameSize(int Width,int Height,double Aspect)
{
    public bool Known=>Width>0 && Height>0;
    public string Label=>Invariant($"{Width} × {Height}  ·  ")+
        (Math.Abs(Aspect-4d/3)<.0001?"4:3":Math.Abs(Aspect-16d/9)<.0001?"16:9":Invariant($"{Aspect:0.###}:1"));
}

internal readonly record struct Edges(FrameSize Output,int X,int Y,int W,int H)
{
    public static Edges Resolve(Restoration r,FrameSize source)
    {
        int w=source.Width-r.Left-r.Right,h=source.Height-r.Top-r.Bottom;
        if(!source.Known || w<2 || h<2)throw new InvalidDataException("Check source dimensions and edge amounts.");
        int x=r.Left,y=r.Top;
        if(r.Edge==EdgeMode.Mask)return new(source,x,y,w,h);
        if(r.Edge==EdgeMode.Maintain)
        {
            // Keep requested trims as minimums. Split extra trim on even chroma boundaries.
            double scale=Math.Min((double)w/source.Width,(double)h/source.Height);
            int width=Math.Min(w,2*(int)Math.Round(source.Width*scale/2));
            int height=Math.Min(h,2*(int)Math.Round(source.Height*scale/2));
            if(width<2 || height<2)throw new InvalidDataException("Reduce edge amounts.");
            x+=(w-width)/4*2;
            y+=(h-height)/4*2;
            w=width; h=height;
        }
        double aspect=r.Edge==EdgeMode.Maintain?source.Aspect:source.Aspect*w/source.Width*source.Height/h;
        return new(new(w,h,aspect),x,y,w,h);
    }
}
