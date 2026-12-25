// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace GUO.Notatree
{
    /// <summary>
    /// Reads what the shard's own packets are made of: big-endian numbers and UTF-8 texts after their
    /// length. Never past the end, where <c>StackDataReader</c> gives zeros: it throws
    /// <see cref="InvalidDataException"/>, or <see cref="DecoderFallbackException"/> for a text that is
    /// not UTF-8.
    /// </summary>
    internal ref struct WireBytes
    {
        private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

        private readonly int _maxText;
        private ReadOnlySpan<byte> _left;

        public WireBytes(ReadOnlySpan<byte> bytes, int maxText)
        {
            _left = bytes;
            _maxText = maxText;
        }

        public readonly int Left => _left.Length;

        public byte U8() => Take(1)[0];

        public ushort U16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

        public uint U32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

        public string Text()
        {
            int length = U16();
            if (length > _maxText)
                throw new InvalidDataException("a text too long");
            return Utf8.GetString(Take(length));
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count > _left.Length)
                throw new InvalidDataException("cut short");
            ReadOnlySpan<byte> taken = _left[..count];
            _left = _left[count..];
            return taken;
        }
    }
}
