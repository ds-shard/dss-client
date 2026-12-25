// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GUO.IO;

namespace GUO.Notatree.ShardUi
{
    internal enum UiOp : byte
    {
        Open = 1,
        Change = 2,
        Close = 3,
    }

    /// <summary>What the shard says of one of its windows.</summary>
    internal sealed class UiUpdate
    {
        public UiOp Op { get; init; }
        public uint Window { get; init; }

        /// <summary>The title of a window that opens.</summary>
        public string Title { get; init; }

        /// <summary>The outermost widget of a window that opens.</summary>
        public UiNode Root { get; init; }

        /// <summary>What changes in an open window, in order.</summary>
        public List<UiChange> Changes { get; init; }
    }

    /// <summary>
    /// The bytes of the shard's windows, <c>0xBF</c> <c>0x4E58</c> and <c>0x4E59</c>: notatree-uo
    /// RFC-0010 §2 has the layout, and its <c>uo-protocol/src/ui_tree.rs</c> the other end. Pure: no
    /// engine, so <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal static class UiWire
    {
        /// <summary><c>0xBF</c> subcommand of an update, server to client ("NX").</summary>
        public const ushort UpdateSubcommand = 0x4E58;

        /// <summary><c>0xBF</c> subcommand of an event, client to server ("NY").</summary>
        public const ushort EventSubcommand = 0x4E59;

        public const int MaxText = 512, MaxChanges = 256;

        private const byte Closed = 1, Pressed = 2;

        private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

        /// <summary>
        /// Reads an update; <paramref name="p"/> sits after the subcommand. Null when it is malformed;
        /// <paramref name="window"/> is still the one it is about, when it is long enough to say.
        /// </summary>
        public static UiUpdate Read(ref StackDataReader p, out uint? window)
        {
            var bytes = new Cursor(p.Buffer.Slice(p.Position, p.Remaining));
            window = bytes.Left >= 5 ? BinaryPrimitives.ReadUInt32BigEndian(p.Buffer.Slice(p.Position + 1)) : null;
            try
            {
                UiUpdate update = ReadUpdate(ref bytes);
                return bytes.Left == 0 ? update : null;
            }
            catch (Exception ex) when (ex is InvalidDataException or DecoderFallbackException)
            {
                return null;
            }
        }

        /// <summary>The packet that tells the shard the player closed a window.</summary>
        public static byte[] CloseEvent(uint window) => Event(Closed, window, 10);

        /// <summary>The packet that tells the shard the player pressed a button.</summary>
        public static byte[] PressEvent(uint window, ushort button)
        {
            byte[] packet = Event(Pressed, window, 12);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(10), button);
            return packet;
        }

        private static byte[] Event(byte op, uint window, ushort length)
        {
            byte[] packet = new byte[length];
            packet[0] = 0xBF;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), length);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(3), EventSubcommand);
            packet[5] = op;
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(6), window);
            return packet;
        }

        private static UiUpdate ReadUpdate(ref Cursor bytes)
        {
            var op = (UiOp) bytes.U8();
            uint window = bytes.U32();
            switch (op)
            {
                case UiOp.Open:
                    string title = bytes.Text();
                    return new UiUpdate { Op = op, Window = window, Title = title, Root = ReadNode(ref bytes, 1) };
                case UiOp.Change:
                    int count = bytes.U16();
                    if (count is 0 or > MaxChanges)
                        throw new InvalidDataException("no changes, or too many");
                    var changes = new List<UiChange>();
                    for (int i = 0; i < count; i++)
                        changes.Add(ReadChange(ref bytes));
                    return new UiUpdate { Op = op, Window = window, Changes = changes };
                case UiOp.Close:
                    return new UiUpdate { Op = op, Window = window };
                default:
                    throw new InvalidDataException("no such update");
            }
        }

        private static UiChange ReadChange(ref Cursor bytes)
        {
            var kind = (UiChangeKind) bytes.U8();
            switch (kind)
            {
                case UiChangeKind.Replace:
                    UiNode node = ReadNode(ref bytes, 1);
                    return new UiChange { Kind = kind, Id = node.Id, Node = node };
                case UiChangeKind.Insert:
                    ushort holder = bytes.U16(), at = bytes.U16();
                    return new UiChange { Kind = kind, Id = holder, At = at, Node = ReadNode(ref bytes, 1) };
                case UiChangeKind.Remove:
                    return new UiChange { Kind = kind, Id = bytes.U16() };
                default:
                    throw new InvalidDataException("no such change");
            }
        }

        private static UiNode ReadNode(ref Cursor bytes, int depth)
        {
            // Read no deeper than a window goes; the rest of the limits are UiTree's.
            if (depth > UiTree.MaxDepth)
                throw new InvalidDataException("too deep");

            ushort id = bytes.U16();
            var kind = (UiKind) bytes.U8();
            switch (kind)
            {
                case UiKind.Column:
                case UiKind.Row:
                    int count = bytes.U16();
                    var held = new List<UiNode>();
                    for (int i = 0; i < count; i++)
                        held.Add(ReadNode(ref bytes, depth + 1));
                    return new UiNode { Id = id, Kind = kind, Held = held };
                case UiKind.Text:
                case UiKind.Button:
                    return new UiNode { Id = id, Kind = kind, Text = bytes.Text() };
                case UiKind.Bar:
                    uint value = bytes.U32(), max = bytes.U32();
                    if (max == 0 || value > max)
                        throw new InvalidDataException("a bar past its end");
                    return new UiNode { Id = id, Kind = kind, Value = value, Max = max };
                case UiKind.Countdown:
                    return new UiNode { Id = id, Kind = kind, Value = bytes.U32() };
                default:
                    throw new InvalidDataException("no such widget");
            }
        }

        /// <summary>Reads big-endian numbers and never past the end, where StackDataReader gives zeros.</summary>
        private ref struct Cursor
        {
            private ReadOnlySpan<byte> _left;

            public Cursor(ReadOnlySpan<byte> bytes) => _left = bytes;

            public readonly int Left => _left.Length;

            public byte U8() => Take(1)[0];

            public ushort U16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

            public uint U32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

            public string Text()
            {
                int length = U16();
                if (length > MaxText)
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
}
