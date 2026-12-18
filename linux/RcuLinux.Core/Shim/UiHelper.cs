using RedControlUtility.Services;

namespace RedControlUtility;

public static class UiHelper
{
    public static LocalizationService Localization { get; } = new();

    public static string L(string key) => Localization.Get(key);

    public static string L(string key, params object[] args) => Localization.Get(key, args);
}
