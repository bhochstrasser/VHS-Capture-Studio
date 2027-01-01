using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Studio;

internal sealed record ProjectReplacementConsent(string Path,PortableProject Previous,string Digest);

internal static class ProjectFile
{
    internal const string Extension=".vhs";
    internal const string LegacyExtension=".vcs";
    internal static bool IsProjectPath(string path)
    {
        string extension=Path.GetExtension(path);
        return extension.Equals(Extension,StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(LegacyExtension,StringComparison.OrdinalIgnoreCase);
    }
    internal static readonly JsonSerializerOptions Options=new()
    {
        WriteIndented=true,
        RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new JsonStringEnumConverter(allowIntegerValues:false)}
    };

    private static string PathFor(string path)
    {
        string full=Path.GetFullPath(path);
        if(!IsProjectPath(full))
            throw new InvalidDataException("Choose a .vhs project file or a legacy .vcs project.");
        return full;
    }

    internal static string NewPath(string path)
    {
        string full=Path.GetFullPath(path);
        if(!Path.GetExtension(full).Equals(Extension,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("New VCS projects use the .vhs extension. Choose a .vhs filename.");
        return full;
    }

    // Windows Explorer passes the quoted filename as a single argument.
    internal static string? StartupPath(string[] arguments)
    {
        if(arguments.Length==0)return null;
        if(arguments.Length!=1 || string.IsNullOrWhiteSpace(arguments[0]))
            throw new InvalidDataException("VCS opens one .vhs project (or legacy .vcs project) at a time.");
        return PathFor(arguments[0]);
    }

    internal static PortableProject Read(string path)=>ReadFile(PathFor(path));
    // Recovery is explicit; opening a damaged main file does not silently
    // roll back edits or overwrite the damaged file.
    internal static PortableProject ReadBackup(string path)=>ReadFile(PathFor(path)+".bak");

    private static PortableProject ReadFile(string path)
    {
        using var stream=File.OpenRead(path);
        return ReadStream(stream);
    }

    private static PortableProject ReadStream(Stream stream)
    {
        try
        {
            using var json=JsonDocument.Parse(stream);
            var header=json.RootElement;
            if(header.ValueKind!=JsonValueKind.Object ||
                !header.TryGetProperty(nameof(PortableProject.Format),out var format) ||
                format.ValueKind!=JsonValueKind.String || format.GetString()!=PortableProject.FormatName ||
                !header.TryGetProperty(nameof(PortableProject.SchemaVersion),out var schema) ||
                schema.ValueKind!=JsonValueKind.Number || !schema.TryGetInt32(out int version) ||
                version!=PortableProject.CurrentSchema)
                throw new InvalidDataException("This VCS project format or schema is unsupported.");
            var project=header.Deserialize<PortableProject>(Options)
                ??throw new InvalidDataException("Empty project.");
            project.Validate();
            return project;
        }
        catch(JsonException ex){throw new InvalidDataException("Invalid VCS project JSON.",ex);}
    }

    private static void WriteTemporary(string path,PortableProject project)
    {
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        JsonSerializer.Serialize(stream,project,Options);
        stream.Flush(flushToDisk:true);
    }

    internal static void SaveNew(string path,PortableProject project)
    {
        path=NewPath(path);
        project.Validate();
        if(project.Revision!=0)throw new InvalidDataException("A new project must start at revision zero.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            WriteTemporary(temp,project);
            File.Move(temp,path,false);
        }
        finally{File.Delete(temp);}
    }

    // Returns the new saved revision. Callers must retain it for the next save.
    // A persistent zero-byte lock coordinates cooperating VCS writers. It is
    // opened exclusively during the revision check and atomic replacement.
    internal static PortableProject SaveChanges(string path,PortableProject project)
    {
        path=PathFor(path);
        project.Validate();
        using var gate=Lock(path);
        var prior=ReadFile(path);
        if(prior.ProjectId!=project.ProjectId || prior.Revision!=project.Revision ||
            prior.ModifiedUtc!=project.ModifiedUtc)
            throw new IOException("The project changed on disk. Reload it or save an independent copy.");
        return WriteReplacement(path,project);
    }

    // Capture the exact valid destination the user sees at confirmation time.
    internal static ProjectReplacementConsent PrepareReplacement(string path)
    {
        path=NewPath(path);
        byte[] bytes=File.ReadAllBytes(path);
        using var stream=new MemoryStream(bytes,false);
        return new(path,ReadStream(stream),Convert.ToHexString(SHA256.HashData(bytes)));
    }

    // The recovered snapshot still carries the exact saved base identity,
    // revision and timestamp. Never let a stale recovery overwrite a newer
    // project, even if the user would confirm an ordinary Save As.
    internal static ProjectReplacementConsent PrepareRecoveryReplacement(string path,PortableProject recovered)
    {
        var consent=PrepareReplacement(path);
        var disk=consent.Previous;
        if(disk.ProjectId!=recovered.ProjectId || disk.Revision!=recovered.Revision ||
            disk.ModifiedUtc!=recovered.ModifiedUtc)
            throw new IOException("The original project changed since the recovery checkpoint. Save the recovered work under a different name.");
        return consent;
    }

    internal static PortableProject ReplaceConfirmed(string path,PortableProject replacement,ProjectReplacementConsent consent)
    {
        path=NewPath(path);
        replacement.Validate();
        if(replacement.Revision!=0 || !string.Equals(path,consent.Path,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Replacement needs a new project and confirmation for this exact destination.");
        using var gate=Lock(path);
        var current=PrepareReplacement(path);
        if(current.Digest!=consent.Digest)
            throw new IOException("The destination project changed after confirmation. Review it and try again.");
        // Retain the destination identity and advance its revision. This keeps
        // the backup compatible and rejects stale saves from other instances.
        var prior=current.Previous;
        return WriteReplacement(path,replacement with{ProjectId=prior.ProjectId,Revision=prior.Revision,
            CreatedUtc=prior.CreatedUtc,ModifiedUtc=prior.ModifiedUtc},consent.Digest);
    }

    private static FileStream Lock(string path)
    {
        var gate=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        // The lock file is persistent; hide it on Windows without changing
        // exclusive-handle semantics. Attribute failure cannot prevent a save.
        if(OperatingSystem.IsWindows())
        {
            try{File.SetAttributes(path+".lock",File.GetAttributes(path+".lock")|FileAttributes.Hidden);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){}
        }
        return gate;
    }

    private static PortableProject WriteReplacement(string path,PortableProject project,string? expectedDigest=null)
    {
        var now=DateTimeOffset.UtcNow;
        var next=project with{Revision=checked(project.Revision+1),
            ModifiedUtc=now>project.ModifiedUtc?now:project.ModifiedUtc.AddTicks(1)};
        next.Validate();
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        string backup=path+".bak";
        // Avoid replacing an unrelated file that occupies the backup name.
        if(File.Exists(backup) && ReadFile(backup).ProjectId!=project.ProjectId)
            throw new IOException("The project backup path belongs to a different project.");
        try
        {
            WriteTemporary(temp,next);
            if(expectedDigest!=null && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))!=expectedDigest)
                throw new IOException("The destination project changed after confirmation. Review it and try again.");
            File.Replace(temp,path,backup);
            return next;
        }
        finally{File.Delete(temp);}
    }
}
