using System;

namespace Studio;

internal static class WaveformViewport
{
    internal static string ZoomLabel(double duration,double span)
        =>(duration>0 && span>0 && double.IsFinite(duration) && double.IsFinite(span)
            ?Math.Max(1,duration/span):1).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"×";

    internal static double ClampStart(double duration,double span,double start)
        =>Math.Clamp(start,0,Math.Max(0,duration-span));

    internal static double Center(double duration,double span,double position)
        =>ClampStart(duration,span,Math.Clamp(position,0,duration)-span/2);

    internal static double Follow(double duration,double span,double start,double position)
    {
        position=Math.Clamp(position,0,duration);
        return position<start||position>start+span?Center(duration,span,position):start;
    }

    internal static double Zoom(double duration,double span,double minimum,bool inward)
        =>inward?Math.Min(span,Math.Max(Math.Min(duration,minimum),span/2)):Math.Min(duration,span*2);

    internal static bool TryRange(double duration,double from,double to,out double start,out double span)
    {
        start=Math.Clamp(from,0,duration);
        span=Math.Clamp(to,0,duration)-start;
        return span>0&&double.IsFinite(start)&&double.IsFinite(span);
    }
}
