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

        /// <summary>It cannot be done yet: the player is too far, or has no hand free.</summary>
        Waits = 1,

        /// <summary>The one a single key does.</summary>
        First = 2,

        /// <summary>Whoever it is done to may take it as an attack.</summary>
        Hostile = 4,

        /// <summary>It looks closely at the thing: what the key for that does.</summary>
        Look = 8,
    }

    /// <summary>
    /// Something the player can do with a thing: its number, how near they must stand to it in tiles
    /// (<see cref="Anywhere"/> when it does not matter, or the shard did not say), and its name in the
    /// shard's words.
    /// </summary>
    internal readonly record struct Deed(ushort Id, byte Reach, DeedKind Kind, string Name)
    {
        public const byte Anywhere = 0xFF;

        public bool IsFirst => (Kind & DeedKind.First) != 0;
        public bool IsHostile => (Kind & DeedKind.Hostile) != 0;
        public bool IsLook => (Kind & DeedKind.Look) != 0;

        /// <summary>Whether it can be done with a thing so many tiles away, if need be after a walk.</summary>
        public bool CanDo(int distance) => (Kind & DeedKind.Waits) == 0 || Reach != Anywhere && distance > Reach;
    }

    /// <summary>
    /// The bytes of what can be done with a thing: the shard's menus in words, notatree-uo RFC-0010 §3,
    /// whose <c>uo-protocol/src/context_menu.rs</c> is the other end. The client asks and picks as in the
    /// classic menu. Pure: no engine, so <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal static class ThingWire
    {
        /// <summary><c>0xBF</c> subcommand of the answer ("NZ").</summary>
        public const ushort Subcommand = 0x4E5A;

        private const ushort Ask = 0x13, Do = 0x15;

        private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

        /// <summary>Asks what can be done with a thing.</summary>
        public static byte[] AskAbout(uint serial) => Packet(Ask, serial, 9);

        /// <summary>Does one of those deeds.</summary>
        public static byte[] DoIt(uint serial, ushort deed)
        {
            byte[] packet = Packet(Do, serial, 11);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(9), deed);
            return packet;
        }

        private static byte[] Packet(ushort subcommand, uint serial, ushort length)
        {
            byte[] packet = new byte[length];
            packet[0] = 0xBF;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), length);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(3), subcommand);
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(5), serial);
            return packet;
        }

        /// <summary>
        /// Reads the answer; <paramref name="p"/> sits after the subcommand. Null when it is malformed. The
        /// low byte of a line's flags is its <see cref="DeedKind"/>, and the high one how near one must
        /// stand, plus one: 0 where the shard does not say.
        /// </summary>
        public static List<Deed> Read(ref StackDataReader p, out uint serial)
        {
            serial = 0;
            ReadOnlySpan<byte> bytes = p.Buffer.Slice(p.Position, p.Remaining);
            if (bytes.Length < 5)
                return null;
            serial = BinaryPrimitives.ReadUInt32BigEndian(bytes);
            int count = bytes[4];
            bytes = bytes[5..];
            var deeds = new List<Deed>(count);
            for (int i = 0; i < count; i++)
            {
                if (bytes.Length < 6)
                    return null;
                ushort id = BinaryPrimitives.ReadUInt16BigEndian(bytes);
                byte reach = bytes[2] == 0 ? Deed.Anywhere : (byte) (bytes[2] - 1);
                var kind = (DeedKind) bytes[3];
                int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]);
                bytes = bytes[6..];
                if (length == 0 || length > bytes.Length)
                    return null;
                try
                {
                    deeds.Add(new Deed(id, reach, kind, Utf8.GetString(bytes[..length])));
                }
                catch (DecoderFallbackException)
                {
                    return null;
                }
                bytes = bytes[length..];
            }
            return bytes.Length == 0 ? deeds : null;
        }
    }
}
