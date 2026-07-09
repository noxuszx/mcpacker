namespace DrxPacker.Services;

public interface ILogger
{
    void Log(string message);
    string GetFullLog();
    void Clear();
}
