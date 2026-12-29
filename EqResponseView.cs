using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Studio;

// Theoretical EQ transfer function, not a measured spectrum. Log-frequency axis.
public sealed class EqResponseView : FrameworkElement
{
    private EqProfile profile=EqProfile.Flat;
    private int rate=48000;
    internal void Show(EqProfile value,int sampleRate)
    {int next=sampleRate>0?sampleRate:48000;if(profile==value&&rate==next)return;profile=value;rate=next;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        double width=ActualWidth,height=ActualHeight;
        Brush BrushFor(string key,Brush fallback)=>TryFindResource(key) as Brush??fallback;
        var bg=BrushFor("CanvasBrush",Brushes.Black);
        var muted=BrushFor("Muted",Brushes.Gray);
        var accent=BrushFor("Accent",Brushes.MediumSeaGreen);
        dc.DrawRectangle(bg,null,new Rect(0,0,width,height));
        if(width<80||height<40||rate<80)return;
        double left=32,right=width-7,top=8,bottom=height-18,hi=Math.Min(20000,rate*.49);
        double X(double hz)=>left+(right-left)*Math.Log(hz/20)/Math.Log(hi/20);
        // Fit the sum of enabled gains so a steep multi-band response never clips visually.
        double bound=24;
        foreach(var b in profile.Bands)if(b.Active)bound+=Math.Abs(b.Gain);
        double peak=0;
        for(int i=0;i<=100;i++)peak=Math.Max(peak,Math.Abs(profile.Response(20*Math.Pow(hi/20,i/100d),rate)));
        bound=Math.Max(12,Math.Min(bound,Math.Ceiling(peak/12)*12));
        double Y(double db)=>(top+bottom)/2-db*(bottom-top)/(2*bound);
        void Label(string s,double x,double y)
        {
            var t=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),10,muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(t,new Point(x,y));
        }
        var grid=new Pen(muted,.5);
        foreach(double v in new[]{bound,0,-bound})
        {double y=Y(v);dc.DrawLine(grid,new Point(left,y),new Point(right,y));Label(v.ToString("+0;-0;0"),2,y-6);}
        foreach(int hz in new[]{20,100,1000,10000})
        {
            if(hz>hi)continue;
            double x=X(hz);
            dc.DrawLine(grid,new Point(x,top),new Point(x,bottom));
            Label(hz>=1000?(hz/1000)+"k":hz.ToString(),Math.Min(x-6,right-20),bottom+2);
        }
        var geom=new StreamGeometry();
        using(var g=geom.Open())
        {
            for(int i=0;i<=220;i++)
            {
                double hz=20*Math.Pow(hi/20,i/220d);
                var point=new Point(X(hz),Math.Clamp(Y(profile.Response(hz,rate)),top,bottom));
                if(i==0)g.BeginFigure(point,false,false);else g.LineTo(point,true,false);
            }
        }
        geom.Freeze();
        dc.DrawGeometry(null,new Pen(accent,1.7),geom);
    }
}
