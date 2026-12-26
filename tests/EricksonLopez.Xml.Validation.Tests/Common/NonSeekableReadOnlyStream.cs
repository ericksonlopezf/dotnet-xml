// Copyright © Erickson Lopez. MIT License.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace EricksonLopez.Xml.Validation.Tests.Common;

public sealed class NonSeekableReadOnlyStream : Stream
{
    private readonly byte[] _buffer;
    private int _offset;
    private readonly int _maxChunkSize;

    public NonSeekableReadOnlyStream(byte[] buffer, int maxChunkSize = 64)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        _buffer = buffer;
        _maxChunkSize = Math.Max(1, maxChunkSize);
    }

    public bool IsDisposed { get; private set; }

    public override bool CanRead => !IsDisposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException("Non-seekable stream does not support Length.");

    public override long Position
    {
        get => throw new NotSupportedException("Non-seekable stream does not support getting Position.");
        set => throw new NotSupportedException("Non-seekable stream does not support setting Position.");
    }

    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        var remaining = _buffer.Length - _offset;
        if (remaining <= 0)
        {
            return 0;
        }

        var toCopy = Math.Min(Math.Min(count, _maxChunkSize), remaining);
        Buffer.BlockCopy(_buffer, _offset, buffer, offset, toCopy);
        _offset += toCopy;
        return toCopy;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(IsDisposed, this);

        var remaining = _buffer.Length - _offset;
        if (remaining <= 0)
        {
            return ValueTask.FromResult(0);
        }

        var toCopy = Math.Min(Math.Min(buffer.Length, _maxChunkSize), remaining);
        _buffer.AsMemory(_offset, toCopy).CopyTo(buffer);
        _offset += toCopy;
        return ValueTask.FromResult(toCopy);
    }

    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException("Non-seekable stream does not support Seek.");

    public override void SetLength(long value) =>
        throw new NotSupportedException("Non-seekable stream does not support SetLength.");

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Read-only stream does not support Write.");

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}
