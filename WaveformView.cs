using System;
using System.Windows;
using System.Windows.Media;

namespace Studio;

// Separate cached peak geometry from the moving playhead; no PCM is retained.
public sealed class WaveformView : FrameworkElement
{
    private WaveformEnvelope? data;
    private double start,end,head,markIn,markOut;
    private Geometry? peaks;
    private Size geometrySize;
    internal void SetData(WaveformEnvelope? value){data=value;peaks=null;InvalidateVisual();}
    internal void SetViewport(double from,double to){start=from;end=to;peaks=null;InvalidateVisual();}
    internal void SetPosition(double time,double from,double to)
    {
        if(head==time&&markIn==from&&markOut==to)return;
        head=time;markIn=from;markOut=to;InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var size=RenderSize;
        dc.DrawRectangle(TryFindResource("CanvasBrush") as Brush??Brushes.Black,null,new Rect(size));
        if(data==null||end<=start||size.Width<1||size.Height<1)return;
        double x(double time)=>(time-start)/(end-start)*size.Width;
        double left=Math.Clamp(x(markIn),0,size.Width),right=Math.Clamp(x(markOut),0,size.Width);
        if(right>left)
        {
            dc.PushOpacity(.13);
            dc.DrawRectangle(TryFindResource("Caution") as Brush??Brushes.Goldenrod,null,new Rect(left,0,right-left,size.Height));
            dc.Pop();
        }
        double lane=size.Height/data.Channels;
        var mid=new Pen(TryFindResource("Muted") as Brush??Brushes.Gray,.5);
        for(int c=0;c<data.Channels;c++)dc.DrawLine(mid,new Point(0,(c+.5)*lane),new Point(size.Width,(c+.5)*lane));
        if(peaks==null||geometrySize!=size)
        {
            var shape=new StreamGeometry();
            int columns=Math.Max(1,(int)Math.Ceiling(size.Width));
            double scale=data.Rate/(double)data.FramesPerBin;
            using(var g=shape.Open())
            for(int c=0;c<data.Channels;c++)
            for(int col=0;col<columns;col++)
            {
                double a=start+(end-start)*col/columns,b=start+(end-start)*(col+1)/columns;
                int first=(int)Math.Floor(a*scale),last=(int)Math.Ceiling(b*scale);
                var peak=data.Peak(c,first,last);
                double y(float v)=>(c+.5)*lane-Math.Clamp(v,-1f,1f)*lane*.46;
                double px=(col+.5)*size.Width/columns;
                g.BeginFigure(new Point(px,y(peak.Max)),false,false);
                g.LineTo(new Point(px,y(peak.Min)+.2),true,false);
            }
            shape.Freeze();peaks=shape;geometrySize=size;
        }
        dc.DrawGeometry(null,new Pen(TryFindResource("Accent") as Brush??Brushes.MediumSeaGreen,1),peaks);
        if(head>=start&&head<=end)
            dc.DrawLine(new Pen(TryFindResource("Ink") as Brush??Brushes.White,1.5),new Point(x(head),0),new Point(x(head),size.Height));
    }
}
