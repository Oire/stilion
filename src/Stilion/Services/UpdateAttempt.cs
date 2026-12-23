namespace Oire.Stilion.Services;

/// <summary>How the last update Stilion closed for ended, as the next start finds out (<see cref="IUpdateService.TakeLastAttempt"/>).</summary>
/// <param name="Version">The version its installer was started for.</param>
/// <param name="IsInstalled">Whether this copy is that version, or a newer one.</param>
internal sealed record UpdateAttempt(Version Version, bool IsInstalled);
