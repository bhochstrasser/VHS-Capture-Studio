using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using static System.FormattableString;

namespace Studio;

// Value-based records keep range snapshots, undo and old JSON compatible.
internal sealed record EqBand(bool Enabled,int Frequency,double Gain,double Q)
{
    internal bool Active=>Enabled&&Gain!=0;
    internal void Validate(int rate=0)
    {
        if(Frequency is <20 or >20000||!double.IsFinite(Gain)||Gain is <-24 or >12||
            !double.IsFinite(Q)||Q is <.2 or >30)
            throw new InvalidDataException("EQ: 20–20,000 Hz, −24 to +12 dB, Q 0.2–30.");
        if(Active&&rate>0&&Frequency>=rate/2d)
            throw new InvalidDataException($"EQ frequency {Frequency} Hz must be below half the {rate} Hz sample rate.");
    }
    internal string Filter=>Invariant($"equalizer=f={Frequency}:width_type=q:width={Q:0.######}:g={Gain:0.######}:precision=f64");
    internal double Response(double frequency,int rate)
    {
        if(!Active||Frequency>=rate/2d)return 0;
        // RBJ peaking biquad, matching FFmpeg equalizer width_type=q.
        double a=Math.Pow(10,Gain/40),w0=2*Math.PI*Frequency/rate,alpha=Math.Sin(w0)/(2*Q),c=-2*Math.Cos(w0);
        Complex z=Complex.FromPolarCoordinates(1,-2*Math.PI*frequency/rate),z2=z*z;
        Complex top=1+alpha*a+c*z+(1-alpha*a)*z2;
        Complex bottom=1+alpha/a+c*z+(1-alpha/a)*z2;
        return 20*Math.Log10((top/bottom).Magnitude);
    }
}

internal sealed record EqProfile(EqBand B1,EqBand B2,EqBand B3,EqBand B4,EqBand B5)
{
    internal static EqProfile Flat=>new(new(false,60,0,2),new(false,120,0,2),new(false,400,0,1),
        new(false,2000,0,1),new(false,8000,0,1));
    internal EqBand[] Bands=>[B1,B2,B3,B4,B5];
    internal bool Active=>Bands.Any(b=>b.Active);
    internal void Validate(int rate=0)
    {
        foreach(var b in Bands)
        {
            if(b==null)throw new InvalidDataException("Invalid EQ band.");
            b.Validate(rate);
        }
    }
    internal string Filter(int rate=0)
    {
        Validate(rate);
        return string.Join(",",Bands.Where(b=>b.Active).Select(b=>b.Filter));
    }
    internal double Response(double hz,int rate)=>Bands.Sum(b=>b.Response(hz,rate));
    internal static EqProfile? Normalize(EqProfile profile)=>profile==Flat?null:profile;
}
