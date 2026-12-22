namespace RedControlUtility.Desktop.Services;

public static class Fmt
{
    public static string Size(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1)
        {
            v /= 1024;
            i++;
        }

        return i == 0 ? $"{bytes} B" : $"{v:0.#} {units[i]}";
    }
}
