using System.IO;

namespace DrxPacker.Helpers;

public static class FileSystemHelper
{
    public static bool LooksLikeMinecraftDir(string path)
    {
        var folderName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

        return string.Equals(folderName, "minecraft", StringComparison.OrdinalIgnoreCase)
            || string.Equals(folderName, ".minecraft", StringComparison.OrdinalIgnoreCase)
            || Directory.Exists(Path.Combine(path, "mods"))
            || Directory.Exists(Path.Combine(path, "config"))
            || Directory.Exists(Path.Combine(path, "versions"))
            || File.Exists(Path.Combine(path, "launcher_profiles.json"));
    }

    public static IEnumerable<string> SafeEnumerateDirs(string root, int maxDepth)
    {
        if (maxDepth <= 0)
            yield break;

        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(root);
        }
        catch
        {
            yield break;
        }

        foreach (var d in dirs)
        {
            yield return d;
            foreach (var sub in SafeEnumerateDirs(d, maxDepth - 1))
                yield return sub;
        }
    }
}
