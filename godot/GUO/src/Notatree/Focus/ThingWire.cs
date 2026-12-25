// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using GUO.IO;

namespace GUO.Notatree.Focus
{
    /// <summary>What the client must know of a deed beyond its name.</summary>
    [Flags]
    internal enum DeedKind : byte
    {
        None = 0,

        /// <summary>The one a single key does.</summary>
        First = 1,

        /// <summary>Whoever it is done to may take it as an attack.</summary>
        Hostile = 2,

        /// <summary>It looks closely at the thing: what the key for that does.</summary>
        Look = 4,
    }

    /// <summary>
    /// Something the player can do with a thing: its number, how near they must stand to it in tiles
    /// (<see cref="Anywhere"/> when it does not matter), and its name in the shard's words.
    /// </summary>
    internal readonly record struct Deed(ushort Id, byte Reach, DeedKind Kind, string Name)
    {
        public const byte Anywhere = 0xFF;

        public bool IsFirst => (Kind & DeedKind.First) != 0;
        public bool IsHostile => (Kind & DeedKind.Hostile) != 0;
        public bool IsLook => (Kind & DeedKind.Look) != 0;
    }

    /// <summary>
    /// The bytes of what can be done with a thing, <c>0xBF</c> <c>0x4E5A</c>: notatree-uo RFC-0052 has
    /// the layout, and its <c>uo-protocol/src/deeds.rs</c> the other end. Pure: no engine, so
    /// <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal static class ThingWire
    {
        /// <summary><c>0xBF</c> subcommand, both directions ("NZ").</summary>
        public const ushort Subcommand = 0x4E5A;

        public const int MostDeeds = 32, LongestName = 64;

        private const byte Ask = 1, Do = 2, Offered = 1;

        private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

        /// <summary>Asks what can be done with a thing.</summary>
        public static byte[] AskAbout(uint serial) => Packet(Ask, serial, 10);

        /// <summary>Does one of those deeds.</summary>
        public static byte[] DoIt(uint serial, ushort deed)
        {
            byte[] packet = Packet(Do, serial, 12);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(10), deed);
            return packet;
        }

        private static byte[] Packet(byte op, uint serial, ushort length)
        {
            byte[] packet = new byte[length];
            packet[0] = 0xBF;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), length);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(3), Subcommand);
            packet[5] = op;
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(6), serial);
            return packet;
        }

        /// <summary>Reads the answer; <paramref name="p"/> sits after the subcommand. Null when it is malformed.</summary>
        public static List<Deed> Read(ref StackDataReader p, out uint serial)
        {
            serial = 0;
            ReadOnlySpan<byte> bytes = p.Buffer.Slice(p.Position, p.Remaining);
            if (bytes.Length < 6 || bytes[0] != Offered || bytes[5] > MostDeeds)
                return null;
            serial = BinaryPrimitives.ReadUInt32BigEndian(bytes[1..]);
            int count = bytes[5];
            bytes = bytes[6..];
            var deeds = new List<Deed>(count);
            for (int i = 0; i < count; i++)
            {
                if (bytes.Length < 5 || bytes[4] is 0 or > LongestName || bytes.Length < 5 + bytes[4])
                    return null;
                try
                {
                    deeds.Add(new Deed(BinaryPrimitives.ReadUInt16BigEndian(bytes), bytes[2], (DeedKind) bytes[3],
                        Utf8.GetString(bytes.Slice(5, bytes[4]))));
                }
                catch (DecoderFallbackException)
                {
                    return null;
                }
                bytes = bytes[(5 + bytes[4])..];
            }
            return bytes.Length == 0 ? deeds : null;
        }
    }
}
