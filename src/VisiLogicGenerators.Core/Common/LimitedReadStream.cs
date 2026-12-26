using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Common;

/// <summary>Read-only stream that aborts reading once the byte limit is exceeded.</summary>
public sealed class LimitedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _limit;
    private readonly string _what;
    private long _total;

    // [INTENT AND RATIONALE]
    // Counting the limit while reading protects against a "decompression bomb": a small GZip file or ZIP entry
    // can expand to gigabytes, and headers declaring the size can be forged.
    /// <summary>Wraps <paramref name="inner"/>; throws <see cref="InvalidDataException"/> after more than <paramref name="limit"/> bytes have been read.</summary>
    public LimitedReadStream(Stream inner, long limit, string what)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        _inner = inner;
        _limit = limit;
        _what = what;
    }

    /// <summary>Number of bytes read so far.</summary>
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
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Count(await _inner.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false));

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
            throw new InvalidDataException(Msg.Format(CoreText.Common_StreamLimit, _what, _limit));
        }

        return read;
    }
}
