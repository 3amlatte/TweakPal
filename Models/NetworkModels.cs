using System.Text.Json;
using TweakPal.Infrastructure;

namespace TweakPal.Models;

public sealed class NetworkAdapter
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string Speed { get; init; } = string.Empty;
    public string Mac { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Ip { get; init; } = string.Empty;
    public string Dns { get; init; } = string.Empty;

    public bool IsUp => Status.Equals("Up", StringComparison.OrdinalIgnoreCase);
    public string StatusText => string.IsNullOrWhiteSpace(Status) ? "Unknown" : Status;
    public string Detail => string.Join("  ·  ", new[] { Type, Speed, Mac }.Where(p => !string.IsNullOrWhiteSpace(p)));
    public string AddressText => string.IsNullOrWhiteSpace(Ip) ? "No IPv4 address" : $"IP {Ip}";
}

public sealed record NetworkSnapshot(
    List<NetworkAdapter> Adapters,
    string Gateway,
    string NetworkName,
    string NetworkType,
    string? Error);
