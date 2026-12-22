using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Collections.Generic;

namespace Studio;

internal static class ScanCache
{
    internal static string FileFor(string root,Clip clip,double start,double end)=>
        Path.Combine(root,$"v1-{Edits.Key(clip)}-{BitConverter.DoubleToInt64Bits(start):X}-{BitConverter.DoubleToInt64Bits(end):X}.gz");

    internal static ClippingScan? Load(string file,double from,double to)
    {
        try
        {
            using var r=new BinaryReader(new GZipStream(File.OpenRead(file),CompressionMode.Decompress));
            if(r.ReadInt32()!=1 || r.ReadDouble()!=from || r.ReadDouble()!=to)return null;
            var scan=new ClippingScan(from,to,r.ReadInt32(),r.ReadInt32());
            void Read(List<(int First,int Last)> bins)
            {
                int n=r.ReadInt32(),prev=-1;
                if(n<0 || n>(to-from)*100+2)throw new InvalidDataException();
                while(n-->0)
                {
                    int a=r.ReadInt32(),b=r.ReadInt32();
                    if(a<=prev || b<a || b>(to-from)*100+1)throw new InvalidDataException();
                    bins.Add((a,b));
                    prev=b;
                }
            }
            foreach(var lane in new[]{scan.Left,scan.Right})
            {
                lane.Hits=r.ReadInt64(); lane.Singles=r.ReadInt64();
                lane.Runs=r.ReadInt64(); lane.Longest=r.ReadInt64();
                Read(lane.Bins); Read(lane.Yellow);
            }
            return r.ReadInt32()==12345 && r.BaseStream.ReadByte()==-1?scan:null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){return null;}
    }

    internal static void Save(string file,ClippingScan scan,CancellationToken token,Action<string> log)
    {
        string temp=file+Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using(var w=new BinaryWriter(new GZipStream(File.Create(temp),CompressionLevel.Fastest)))
            {
                w.Write(1);w.Write(scan.Start);w.Write(scan.End);w.Write(scan.Rate);w.Write(scan.Stereo?2:1);
                foreach(var lane in new[]{scan.Left,scan.Right})
                {
                    w.Write(lane.Hits);w.Write(lane.Singles);w.Write(lane.Runs);w.Write(lane.Longest);
                    foreach(var bins in new[]{lane.Bins,lane.Yellow})
                    {
                        w.Write(bins.Count);
                        foreach(var (a,b) in bins){token.ThrowIfCancellationRequested();w.Write(a);w.Write(b);}
                    }
                }
                w.Write(12345);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,file,true);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){log(e.Message);}
        finally { try{File.Delete(temp);}catch(Exception e){log(e.Message);} }
    }
}
