namespace DrxPacker.Readers;

public interface IDrxIndexReader
{
    Task<DrxIndex> ReadAsync(Uri indexUri, CancellationToken ct = default);
}
