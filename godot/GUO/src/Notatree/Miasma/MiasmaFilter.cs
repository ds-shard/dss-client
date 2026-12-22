// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GUO.IO;
using GUO.Notatree.Capabilities;

namespace GUO.Notatree.Miasma
{
    /// <summary>
    /// The grey of the witch's miasma (notatree-guo #21, notatree-uo RFC-0033 §1): while the
    /// player stands in a grey cell, the world is drawn without colour. The server decides which
    /// cells are grey and says so on entering and on leaving; the client only draws. The dimming
    /// that goes with it is the classic light packet, which stock clients see too.
    ///
    /// This file holds what needs no engine, so the tests can link it.
    /// </summary>
    internal static partial class MiasmaFilter
    {
        /// <summary><c>0xBF</c> subcommand, server to client ("NV").</summary>
        public const ushort Subcommand = 0x4E56;

        /// <summary>After the subcommand: one byte, 1 in the grey and 0 out of it.</summary>
        public const int PayloadLength = 1;

        /// <summary>Steps of each colour channel in the lookup table.</summary>
        public const int LutSize = 16;

        /// <summary>What the server last said on this connection.</summary>
        public static bool InGrey { get; private set; }

        /// <summary>Whether to draw the world grey now: never without the negotiated bit.</summary>
        public static bool Active => InGrey && CapabilityHandshake.Has(Capability.MiasmaGrey);

        /// <summary>Reads an update; <paramref name="p"/> sits after the subcommand.</summary>
        public static bool TryRead(ref StackDataReader p, out bool grey)
        {
            grey = false;

            if (p.Remaining != PayloadLength)
            {
                return false;
            }

            byte value = p.ReadUInt8();
            grey = value == 1;

            return value <= 1;
        }

        public static void Set(bool grey) => InGrey = grey;

        /// <summary>Forgets the server's word, for a new connection.</summary>
        public static void Reset() => InGrey = false;

        /// <summary>A colour in the grey: its luma, with the weights GUO's mono look uses.</summary>
        public static byte Grey(byte r, byte g, byte b) =>
            (byte) Math.Clamp((int) MathF.Round(0.299f * r + 0.587f * g + 0.114f * b), 0, 255);

        /// <summary>
        /// The filter as RGB bytes in the layout of GUO's <c>lut.gdshader</c>: a strip of
        /// <see cref="LutSize"/> square tiles, red across a tile, green down it, blue by tile.
        /// </summary>
        public static byte[] BuildLut()
        {
            const int n = LutSize;
            byte[] pixels = new byte[n * n * n * 3];

            for (int g = 0, at = 0; g < n; g++)
            for (int b = 0; b < n; b++)
            for (int r = 0; r < n; r++, at += 3)
            {
                byte grey = Grey(Level(r), Level(g), Level(b));
                pixels[at] = pixels[at + 1] = pixels[at + 2] = grey;
            }

            return pixels;

            static byte Level(int step) => (byte) (step * 255 / (n - 1));
        }
    }
}
