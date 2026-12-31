namespace RedControlUtility.Models;

[Flags]
public enum ProfileParts
{
    None = 0,
    Tuning = 1,
    Graphics = 2,
    Display = 4,
    Apps = 8,
    Overlay = 16,
    All = Tuning | Graphics | Display | Apps | Overlay
}
