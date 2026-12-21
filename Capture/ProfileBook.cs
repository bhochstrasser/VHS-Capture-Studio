using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;

namespace Studio;

public sealed record NamedProfile(Guid Id, string Name, CaptureProfile Settings);

// Stable IDs keep renaming and editing independent of the startup selection.
public sealed record ProfileBook(Guid DefaultId, NamedProfile[] Items)
{
    public static ProfileBook Empty => new(Guid.Empty, []);
    public NamedProfile? Find(Guid id) => Items.FirstOrDefault(item => item.Id == id);
    private NamedProfile Require(Guid id) => Find(id) ?? throw new InvalidOperationException("Profile not found.");

    public string CheckedName(string input, Guid except = default)
    {
        string name = input.Trim();
        if (name.Length is 0 or > 60 || name.Any(char.IsControl))
            throw new ArgumentException("Enter a name of 1 to 60 characters on a single line.");
        if (Items.Any(p => p.Id != except && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That name is already in use. Choose another name.");
        return name;
    }

    public ProfileBook Add(string input, CaptureProfile settings)
    {
        var entry = new NamedProfile(Guid.NewGuid(), CheckedName(input), settings);
        return new(Items.Length == 0 ? entry.Id : DefaultId, [.. Items, entry]);
    }

    public ProfileBook Rename(Guid id, string input) => Replace(Require(id) with { Name = CheckedName(input, id) });
    public ProfileBook Update(Guid id, CaptureProfile settings) => Replace(Require(id) with { Settings = settings });
    private ProfileBook Replace(NamedProfile entry) =>
        this with { Items = Items.Select(p => p.Id == entry.Id ? entry : p).ToArray() };

    public ProfileBook MakeDefault(Guid id) => this with { DefaultId = Require(id).Id };

    public ProfileBook Remove(Guid id)
    {
        Require(id);
        var rest = Items.Where(entry => entry.Id != id).ToArray();
        return new(id == DefaultId ? rest.FirstOrDefault()?.Id ?? Guid.Empty : DefaultId, rest);
    }

    public static string SuggestName(CaptureProfile settings)
    {
        string video = settings.VideoName.Contains("VCDE8", StringComparison.OrdinalIgnoreCase)
            ? "VIDBOX VCDE8" : settings.VideoName;
        var parts = settings.ModeKey.Split(':');
        string suffix = parts.Length >= 3 ? " – " + parts[2].Replace("x", "×") : "";
        return (video.Length <= 38 ? video : "Capture") + (suffix.Length <= 18 ? suffix : "");
    }

    private void Validate()
    {
        if (Items == null) throw new InvalidDataException("Missing profile list.");
        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Items)
        {
            if (p == null || p.Id == Guid.Empty || !ids.Add(p.Id) || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > 60 || p.Name.Trim() != p.Name || p.Name.Any(char.IsControl) || !names.Add(p.Name) ||
                p.Settings is not CaptureProfile s ||
                new[] { s.VideoId, s.VideoName, s.AudioId, s.AudioName, s.ModeKey }.Any(string.IsNullOrWhiteSpace) ||
                s.Aspect is not ("4:3" or "16:9") ||
                s.FieldOrder is not ("Top field first" or "Bottom field first" or "Use source flag"))
                throw new InvalidDataException("Invalid or duplicate capture profile.");
        }
        if (Items.Length == 0 ? DefaultId != Guid.Empty : !ids.Contains(DefaultId))
            throw new InvalidDataException("Invalid default profile.");
    }

    public static ProfileBook Open(string file, CaptureProfile? legacy)
    {
        // An empty saved book is intentional. Never resurrect the deleted 0.2.0 entry.
        if (!File.Exists(file))
        {
            if (legacy == null) return Empty;
            var imported = Empty.Add(SuggestName(legacy), legacy);
            imported.Write(file, false);
            return imported;
        }
        var book = JsonSerializer.Deserialize<ProfileBook>(File.ReadAllText(file))
                   ?? throw new InvalidDataException("Empty profile file.");
        book.Validate();
        return book;
    }

    public void Write(string file, bool overwrite = true)
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, file, overwrite);
        }
        finally { File.Delete(temp); }
    }
}
