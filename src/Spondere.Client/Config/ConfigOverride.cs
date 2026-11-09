using System.Text.Json;
using Spondere.Core.Config;

namespace Spondere.Client.Config;

/// <summary>One config override recorded on a stream's tape.</summary>
public sealed record ConfigOverride(
    long Seq,
    string Key,
    JsonElement? OldValue,
    JsonElement? NewValue,
    ConfigSource? Source);
