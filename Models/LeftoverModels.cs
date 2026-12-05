namespace TweakPal.Models;

public sealed class LeftoverItem
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public bool IsFolder { get; init; }

    public string KindText => IsFolder ? "Folder" : "Registry key";
    public string Glyph => IsFolder ? "\uE8B7" : "\uE71D";
}
