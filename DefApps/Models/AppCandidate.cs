using System.Windows.Media;

namespace DefApps.Models;

public sealed class AppCandidate : IEquatable<AppCandidate>
{
    public string ProgId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string? ExecutablePath { get; init; }
    public ImageSource? IconSource { get; init; }

    public bool Equals(AppCandidate? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return string.Equals(ProgId, other.ProgId, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj) => Equals(obj as AppCandidate);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(ProgId);

    public override string ToString() => DisplayName;
}
