namespace DrxPacker.Helpers;

public static class StringHelper
{
    public static string FirstNonEmpty(params string[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }
        return string.Empty;
    }

    public static string FirstOrFallback(string value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    public static string BlankOrValue(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }

    public static string FormatBool(bool? value)
    {
        return value?.ToString() ?? "(unknown)";
    }

    public static string FormatTime(DateTimeOffset? value)
    {
        return value?.ToString("yyyy-MM-dd HH:mm:ss zzz") ?? "(none)";
    }
}
