using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

namespace Studio;

// Measured source spectrum, independent of the theoretical EQ response.
public sealed class SpectrumView : FrameworkElement
{
    private AudioSpectrum? data,filtered;
    private int channel;
    private double high=20000;
    internal void Show(AudioSpectrum? spectrum,int selected,double upper,AudioSpectrum? comparison=null)
    {data=spectrum;filtered=comparison;channel=selected;high=upper;ToolTip=null;InvalidateVisual();}
    private double Upper=>Math.Min(high,data==null?high:data.Rate/2d);
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(data==null||ActualWidth<80)return;
        double x=e.GetPosition(this).X;
        if(x<36||x>ActualWidth-8){ToolTip=null;return;}
        double hz=20*Math.Pow(Upper/20,(x-36)/(ActualWidth-44));
        int bin=Math.Clamp((int)Math.Round(hz/data.BinHz),1,data.Size/2);
        double original=data.Levels[channel][bin];
        ToolTip=$"{bin*data.BinHz:0.0} Hz · Original {original:0.0} dBFS"+
            (filtered==null?"":$" · EQ {filtered.Levels[channel][bin]:0.0} dBFS · Δ {filtered.Levels[channel][bin]-original:+0.0;-0.0;0.0} dB");
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight;
        Brush B(string key,Brush fallback)=>TryFindResource(key) as Brush??fallback;
        var muted=B("Muted",Brushes.Gray);var accent=B("Accent",Brushes.MediumSeaGreen);
        dc.DrawRectangle(B("CanvasBrush",Brushes.Black),null,new Rect(0,0,w,h));
        if(w<80||h<50||data==null)return;
        double left=36,right=w-8,top=9,bottom=h-19,upper=Upper;
        double X(double hz)=>left+(right-left)*Math.Log(hz/20)/Math.Log(upper/20);
        double Y(double db)=>top+(bottom-top)*(6-Math.Clamp(db,-120,6))/126;
        void Label(string s,double x,double y)
        {
            var t=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),10,muted,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(t,new Point(x,y));
        }
        var grid=new Pen(muted,.5);
        foreach(int db in new[]{0,-40,-80,-120})
        {double y=Y(db);dc.DrawLine(grid,new Point(left,y),new Point(right,y));Label(db.ToString(),2,y-6);}
        foreach(int hz in high<=500?new[]{20,50,100,200,500}:new[]{20,100,1000,10000})
        {
            if(hz>upper)continue;
            double x=X(hz);dc.DrawLine(grid,new Point(x,top),new Point(x,bottom));
            Label(hz>=1000?$"{hz/1000}k":hz.ToString(),Math.Min(x-6,right-19),bottom+2);
        }
        void Curve(double[] values,Brush color,bool dashed)
        {
            var curve=new StreamGeometry();
            using(var g=curve.Open())
            {
                int pixels=Math.Max(1,(int)(right-left));
                for(int p=0;p<pixels;p++)
                {
                    double f0=20*Math.Pow(upper/20,p/(double)pixels);
                    double f1=20*Math.Pow(upper/20,(p+1d)/pixels);
                    int a=Math.Clamp((int)Math.Floor(f0/data.BinHz),1,values.Length-1);
                    int b=Math.Clamp((int)Math.Ceiling(f1/data.BinHz),a,values.Length-1);
                    double max=values[a];
                    for(int i=a+1;i<=b;i++)max=Math.Max(max,values[i]);
                    var point=new Point(left+(right-left)*p/Math.Max(1,pixels-1),Y(max));
                    if(p==0)g.BeginFigure(point,false,false);else g.LineTo(point,true,false);
                }
            }
            curve.Freeze();
            var pen=new Pen(color,1.4);
            if(dashed)pen.DashStyle=DashStyles.Dash;
            dc.DrawGeometry(null,pen,curve);
        }
        Curve(data.Levels[channel],filtered==null?accent:B("Caution",Brushes.Orange),filtered!=null);
        if(filtered!=null)Curve(filtered.Levels[channel],accent,false);
    }
}
