namespace TweakPal.Models;

public sealed class AutorunItem
{
    public string Category { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;

    public string Glyph => Category switch
    {
        "Service" => "\uE950",
        "Task" => "\uE823",
        "Driver" => "\uE7F4",
        "Shell" => "\uE71D",
        _ => "\uE7F4"
    };

    public bool IsEnabled => !State.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
}
