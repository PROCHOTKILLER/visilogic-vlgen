namespace VisiLogicGenerators.Core.Common;

/// <summary>Strumień tylko do odczytu, który przerywa odczyt po przekroczeniu limitu bajtów.</summary>
public sealed class LimitedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _limit;
    private readonly string _what;
    private long _total;

    // [INTENCJA I POWÓD DZIAŁANIA]
    // Limit liczony w trakcie odczytu chroni przed "bombą dekompresyjną": mały plik GZip lub wpis ZIP
    // może rozwinąć się do gigabajtów, a nagłówki z deklarowanym rozmiarem mogą być fałszywe.
    /// <summary>Opakowuje <paramref name="inner"/>; po przeczytaniu więcej niż <paramref name="limit"/> bajtów zgłasza <see cref="InvalidDataException"/>.</summary>
    public LimitedReadStream(Stream inner, long limit, string what)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        _inner = inner;
        _limit = limit;
        _what = what;
    }

    /// <summary>Liczba bajtów przeczytanych do tej pory.</summary>
    public long BytesRead => _total;

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => _total;
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => Count(_inner.Read(buffer, offset, count));

    /// <inheritdoc />
    public override int Read(Span<byte> buffer) => Count(_inner.Read(buffer));

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private int Count(int read)
    {
        _total += read;
        if (_total > _limit)
        {
            throw new InvalidDataException($"{_what} przekracza dozwolone {_limit} bajtów po rozpakowaniu.");
        }

        return read;
    }
}
