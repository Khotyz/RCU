using RedControlUtility.Services;

namespace RedControlUtility;

public static class UiHelper
{
    public static LocalizationService Localization => App.Localization;

    public static DateTime LastTuningApplyUtc { get; set; } = DateTime.MinValue;
    public static DateTime AutoTuneUntilUtc { get; set; } = DateTime.MinValue;

    public static string L(string key) => Localization.Get(key);

    public static string L(string key, params object[] args) => Localization.Get(key, args);
}
