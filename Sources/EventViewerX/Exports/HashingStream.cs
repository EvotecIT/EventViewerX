using System;
using System.IO;
using System.Security.Cryptography;

namespace EventViewerX.Exports;

/// <summary>Computes the SHA-256 of everything that is written to another stream, which it does not dispose.</summary>
internal sealed class HashingStream : Stream {
    private readonly Stream _destination;
    private readonly SHA256 _sha256 = SHA256.Create();

    internal HashingStream(Stream destination) => _destination = destination;

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Finishes the hash. Nothing can be written afterwards.</summary>
    internal string GetHash() {
        _sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return BitConverter.ToString(_sha256.Hash!).Replace("-", string.Empty);
    }

    public override void Write(byte[] buffer, int offset, int count) {
        _destination.Write(buffer, offset, count);
        _sha256.TransformBlock(buffer, offset, count, null, 0);
    }

    public override void Flush() => _destination.Flush();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing) {
        if (disposing) {
            _sha256.Dispose();
        }
        base.Dispose(disposing);
    }
}
