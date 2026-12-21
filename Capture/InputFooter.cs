namespace Studio;

internal readonly record struct InputFooter(string Text, bool PreviewOnly)
{
    internal static InputFooter Describe(InputMode? mode, string? aspect, bool scanning, bool settings)
    {
        if (scanning) return new("Input · Checking devices…", false);
        if (mode == null) return new("Input · No video mode selected", false);
        bool previewOnly = !ArchivePlan.Supports(mode);
        if (!settings && !previewOnly)
            return new("Recording format · MKV / FFV1 level 3 · 4:2:2 · PCM 48 kHz", false);

        string ratio = string.IsNullOrEmpty(aspect) ? "" : " · " + aspect;
        return new($"Input · {mode.Width} × {mode.Height} · {mode.Fps:0.###} fps · {mode.Format.ToUpperInvariant()}{ratio}", previewOnly);
    }
}
