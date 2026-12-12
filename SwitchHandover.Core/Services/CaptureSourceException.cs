using SwitchHandover.Core.Models;

namespace SwitchHandover.Core.Services;

/// <summary>Thrown when no selected capture could be used; carries the per-file reasons so the UI can list them.</summary>
public sealed class CaptureSourceException(string message, IReadOnlyList<SourceResult> sources) : IOException(message)
{
    public IReadOnlyList<SourceResult> Sources { get; } = sources;
}
