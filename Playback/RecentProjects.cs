using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Studio;

// The local bookmark belongs to the exact saved project revision. It never
// changes the project file and cannot override a newer revision from another PC.
public sealed record RecentProjectEntry(string Path,Guid? ProjectId=null,long? Revision=null,double? Position=null);

internal static class RecentProjectHistory
{
    internal const int Limit=10;
    internal static RecentProjectEntry[] Normalize(IEnumerable<RecentProjectEntry>? entries)
    {
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result=new List<RecentProjectEntry>();
        foreach(var entry in entries??Array.Empty<RecentProjectEntry>())
        {
            if(entry==null || string.IsNullOrWhiteSpace(entry.Path))continue;
            try
            {
                if(!System.IO.Path.IsPathFullyQualified(entry.Path) ||
                   !ProjectFile.IsProjectPath(entry.Path))continue;
                string path=System.IO.Path.GetFullPath(entry.Path);
                if(!seen.Add(path))continue;
                var good=entry.ProjectId is Guid id && id!=Guid.Empty && entry.Revision is >=0 &&
                    entry.Position is double position && double.IsFinite(position) && position>=0;
                result.Add(good?entry with{Path=path}:new(path));
                if(result.Count==Limit)break;
            }
            catch(ArgumentException){}
            catch(NotSupportedException){}
        }
        return result.ToArray();
    }
    internal static RecentProjectEntry[] Touch(IEnumerable<RecentProjectEntry>? entries,string path,
        Guid id,long revision,double position)=>
        Normalize(new[]{new RecentProjectEntry(path,id,revision,position)}
            .Concat((entries??Array.Empty<RecentProjectEntry>()).Where(e=>e!=null &&
                !string.Equals(e.Path,path,StringComparison.OrdinalIgnoreCase))));

    internal static double? Bookmark(IEnumerable<RecentProjectEntry>? entries,string path,Guid id,long revision)=>
        Normalize(entries).FirstOrDefault(e=>string.Equals(e.Path,path,StringComparison.OrdinalIgnoreCase) &&
            e.ProjectId==id && e.Revision==revision)?.Position;
}
