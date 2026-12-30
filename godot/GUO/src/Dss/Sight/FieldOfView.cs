// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GUO.IO;
using GUO.Dss.Capabilities;

namespace GUO.Dss.Sight
{
    /// <summary>
    /// What the player sees by where the character looks (dss RFC-0066). The server decides whom
    /// it sees and sends nobody else; it also says how wide the character sees and how far it
    /// notices what is around it, and the client darkens the ground outside of that. A server
    /// that hides nobody says nothing, and the client draws as it always did.
    ///
    /// This file holds what needs no engine, so the tests can link it.
    /// </summary>
    internal static partial class FieldOfView
    {
        /// <summary><c>0xBF</c> subcommand, server to client.</summary>
        public const ushort Subcommand = 0x4E5C;

        /// <summary>After the subcommand: the cone in degrees (2 bytes) and the circle in half tiles (1).</summary>
        public const int PayloadLength = 3;

        /// <summary>The widest cone there is: all around.</summary>
        public const int MaxCone = 360;

        /// <summary>How wide the character sees, in degrees; 0 while the server hides nobody.</summary>
        public static int Cone { get; private set; }

        /// <summary>How far it notices what is around it, in half tiles.</summary>
        public static int Near { get; private set; }

        /// <summary>Whether to darken what is not seen: never without the negotiated bit.</summary>
        public static bool Active => Cone > 0 && CapabilityHandshake.Has(Capability.FieldOfView);

        /// <summary>Reads an update; <paramref name="p"/> sits after the subcommand.</summary>
        public static bool TryRead(ref StackDataReader p, out int cone, out int near)
        {
            cone = near = 0;

            if (p.Remaining != PayloadLength)
            {
                return false;
            }

            cone = p.ReadUInt16BE();
            near = p.ReadUInt8();

            return cone <= MaxCone;
        }

        public static void Set(int cone, int near)
        {
            Cone = cone;
            Near = near;
        }

        /// <summary>Forgets the server's word, for a new connection.</summary>
        public static void Reset() => Set(0, 0);

        /// <summary>
        /// Whether one who looks <paramref name="facing"/> (0 north, then clockwise) has a place so
        /// many tiles off before the eyes, or so near that it is noticed anyway. What stands
        /// between is <see cref="SightMask"/>'s matter.
        /// </summary>
        public static bool Looks(int facing, int dx, int dy, int cone, int near)
        {
            int far = dx * dx + dy * dy;

            if (4 * far <= near * near)
            {
                return true;
            }

            (int fx, int fy) = Ahead(facing);
            double cosine = (fx * dx + fy * dy) / Math.Sqrt((double) (fx * fx + fy * fy) * far);

            return cosine >= Math.Cos(cone * Math.PI / 360.0) - 1e-9;
        }

        /// <summary>How long whoever goes out of sight stays as they were last seen, in milliseconds.</summary>
        public const uint Lingers = 600;

        /// <summary>How long they then take to fade, in milliseconds.</summary>
        public const uint Fades = 900;

        /// <summary>
        /// How opaque one is drawn who went out of sight so many milliseconds ago, from 255 (as
        /// they were) to 0 (gone).
        /// </summary>
        public static byte Opacity(uint passed) => passed switch
        {
            <= Lingers => 255,
            >= Lingers + Fades => 0,
            _ => (byte) (255 * (Lingers + Fades - passed) / Fades)
        };

        /// <summary>One step ahead of who looks <paramref name="facing"/>.</summary>
        private static (int X, int Y) Ahead(int facing) => (facing & 7) switch
        {
            0 => (0, -1),
            1 => (1, -1),
            2 => (1, 0),
            3 => (1, 1),
            4 => (0, 1),
            5 => (-1, 1),
            6 => (-1, 0),
            _ => (-1, -1)
        };
    }
}
