using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Studio;

internal sealed record MediaChapter(int Number,string Title,double Start,double End)
{
    internal string Display => string.IsNullOrWhiteSpace(Title)?$"Chapter {Number:00}":$"{Number:00} · {Title}";
    public string RowLabel => $"{Display}    ·    {Timing}";
    internal string Timing => $"{Transport.Clock(Start)}   ·   {Transport.Clock(End-Start)}";
}

internal static class Chapters
{
    internal const string Entries = "chapter=id,start_time,end_time:chapter_tags=title";
    internal static MediaChapter[] Parse(JsonElement root)
    {
        if(!root.TryGetProperty("chapters",out var items)||items.ValueKind!=JsonValueKind.Array)return [];
        var result=new List<MediaChapter>();
        int n=0;
        foreach(var item in items.EnumerateArray())
        {
            n++;
            if(item.ValueKind!=JsonValueKind.Object || !Time(item,"start_time",out double start) ||
                !Time(item,"end_time",out double end) || end<=start)continue;
            string title="";
            if(item.TryGetProperty("tags",out var tags)&&tags.ValueKind==JsonValueKind.Object)
                foreach(var tag in tags.EnumerateObject())
                    if(tag.Name.Equals("title",StringComparison.OrdinalIgnoreCase)){title=tag.Value.ToString();break;}
            result.Add(new(n,title,start,end));
        }
        return result.OrderBy(c=>c.Start).ThenBy(c=>c.Number).ToArray();
    }
    private static bool Time(JsonElement item,string key,out double value)
    {
        value=0;
        return item.TryGetProperty(key,out var v)&&double.TryParse(v.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
    }

    // Keep the original timestamps for verification; only clamp the editor's ranges
    // to the actual playable movie length. Ignore empty/outside markers.
    internal static MediaChapter[] Playable(IEnumerable<MediaChapter> list,double duration)
    {
        if(!double.IsFinite(duration)||duration<=0)return [];
        return list.Select(c=>c with {Start=Math.Clamp(c.Start,0,duration),End=Math.Clamp(c.End,0,duration)})
            .Where(c=>c.End>c.Start).OrderBy(c=>c.Start).ThenBy(c=>c.Number).ToArray();
    }

    internal static double? Jump(IReadOnlyList<MediaChapter> list,double position,bool forward)
    {
        // Seek tolerance avoids repeating the same boundary when decoding lands
        // a fraction of a frame before or after it.
        const double epsilon=.05;
        if(forward)
            return list.Where(c=>c.Start>position+epsilon).Select(c=>(double?)c.Start).FirstOrDefault();
        return list.Where(c=>c.Start<position-epsilon).Select(c=>(double?)c.Start).LastOrDefault();
    }

    internal static bool Consecutive(IReadOnlyList<MediaChapter> all,IReadOnlyList<MediaChapter> selected)
    {
        if(selected.Count<2)return false;
        int start=Array.IndexOf(all.ToArray(),selected[0]);
        return start>=0 && start+selected.Count<=all.Count &&
            selected.SequenceEqual(all.Skip(start).Take(selected.Count));
    }

    internal static List<Cut> AddRanges(IReadOnlyList<Cut> existing,IReadOnlyList<MediaChapter> all,
        IEnumerable<MediaChapter> selection,string stem,double length,bool merge)
    {
        var selected=selection.OrderBy(c=>c.Start).ThenBy(c=>c.Number).Distinct().ToArray();
        if(selected.Length==0 || selected.Any(c=>!all.Contains(c)))throw new InvalidDataException("Select one or more playable chapters.");
        if(merge&&!Consecutive(all,selected))throw new InvalidDataException("Select consecutive chapters to create one range.");
        // Generated names use safe, stable chapter numbers; metadata titles may
        // contain reserved filename characters. Never overwrite an existing range.
        stem=new string(stem.Select(c=>Path.GetInvalidFileNameChars().Contains(c)||c is '/' or '\\'?'_':c).ToArray()).Trim(' ','.');
        if(stem.Length>100)stem=stem[..100];
        if(string.IsNullOrWhiteSpace(stem))stem="Video";
        var list=existing.ToList();
        var names=new HashSet<string>(existing.Select(c=>c.Name),StringComparer.OrdinalIgnoreCase);
        void Add(string baseName,double start,double end)
        {
            string name=baseName;int suffix=2;
            while(!names.Add(name))name=$"{baseName}_{suffix++:00}";
            list.Add(new(name,start,end));
        }
        if(merge)Add($"{stem}_Ch{selected[0].Number:00}-{selected[^1].Number:00}",selected[0].Start,selected.Max(c=>c.End));
        else foreach(var c in selected)Add($"{stem}_Ch{c.Number:00}",c.Start,c.End);
        Edits.Validate(list,length);
        return list;
    }

    internal static void Verify(MediaChapter[] expected,int expectedCount,MediaChapter[] output,int outputCount)
    {
        if(expectedCount!=outputCount || expected.Length!=expectedCount || output.Length!=outputCount)
            throw new InvalidDataException($"Chapter verification failed: expected {expectedCount} valid chapters; output has {outputCount} ({output.Length} valid).");
        // Matroska timestamps and muxer start adjustments can round by a few
        // frames. Compare indexed source times, never the fast scan estimates.
        const double tolerance=.25;
        for(int i=0;i<expected.Length;i++)
            if(Math.Abs(expected[i].Start-output[i].Start)>tolerance ||
                Math.Abs(expected[i].End-output[i].End)>tolerance)
                throw new InvalidDataException($"Chapter {i+1} start/end differs from the indexed DVD by more than {tolerance:0.00} s.");
    }
}
