using System;
using System.Globalization;

namespace Studio;

// Keep manually entered values on the same bounded grid as the restoration sliders.
internal static class RestorationValue
{
    internal static string Format(double value,double step)=>
        value.ToString(step==.05?"0.00":step==.5?"0.0":"0",CultureInfo.CurrentCulture);

    internal static bool TryParse(string text,double min,double max,double step,out double value)
    {
        value=0;
        const NumberStyles style=NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
            NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if(!decimal.TryParse(text,style,CultureInfo.CurrentCulture,out decimal number) &&
            !decimal.TryParse(text,style,CultureInfo.InvariantCulture,out number))return false;
        decimal lower=(decimal)min, upper=(decimal)max, tick=(decimal)step;
        number=Math.Clamp(number,lower,upper);
        decimal snapped=lower+Math.Round((number-lower)/tick,0,MidpointRounding.AwayFromZero)*tick;
        value=(double)Math.Clamp(snapped,lower,upper);
        return true;
    }
}
