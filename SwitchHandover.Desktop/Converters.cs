using Avalonia.Data.Converters;
using Avalonia.Media;
using SwitchHandover.Core.Models;
using SwitchHandover.Core.Services;

namespace SwitchHandover.Desktop;

/// <summary>Small converters used by the workspace tables, status line and result lists.</summary>
public static class Conv
{
    static readonly IBrush Green = new SolidColorBrush(Color.Parse("#10B981"));
    static readonly IBrush Blue = new SolidColorBrush(Color.Parse("#3B82F6"));
    static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#F59E0B"));
    static readonly IBrush Red = new SolidColorBrush(Color.Parse("#EF4444"));
    static readonly IBrush Grey = new SolidColorBrush(Color.Parse("#94A3B8"));

    public static readonly IValueConverter IsZero = new FuncValueConverter<int, bool>(c => c == 0);
    public static readonly IValueConverter IsPositive = new FuncValueConverter<int, bool>(c => c > 0);

    public static readonly IValueConverter StatusBrush = new FuncValueConverter<StatusKind, IBrush>(k => k switch
    {
        StatusKind.Busy => Blue,
        StatusKind.Warning => Amber,
        StatusKind.Error => Red,
        StatusKind.Ready => Grey,
        _ => Green
    });

    /// <summary>Colour for readiness severities, source statuses and live-capture statuses.</summary>
    public static readonly IValueConverter SeverityBrush = new FuncValueConverter<string?, IBrush>(s => s switch
    {
        "Critical" or SourceResult.Failed or DeviceCaptureResult.Failed or DeviceCaptureResult.AuthFailed => Red,
        "Warning" or SourceResult.NotRecognised or SourceResult.Duplicate or DeviceCaptureResult.Unreachable => Amber,
        "Info" or SourceResult.Skipped => Blue,
        _ => Green
    });
}
