namespace RedControlUtility.Services;

public static class AtomicFile
{
    private static readonly object Gate = new();

    public static void Write(string path, string content)
    {
        lock (Gate)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
