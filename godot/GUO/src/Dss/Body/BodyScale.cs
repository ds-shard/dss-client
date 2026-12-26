// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using GUO.IO;

namespace GUO.Dss.Body
{
    /// <summary>
    /// The body scale of a mobile (dss-client #20, dss RFC-0041 §1): a percentage the
    /// server sends in <c>0xBF</c> subcommand <see cref="Subcommand"/> once it accepted
    /// <see cref="Capabilities.Capability.BodyScale"/>. The client draws the body and every worn
    /// layer that much larger or smaller around the feet, from the same sprites.
    ///
    /// This half is the packet and the arithmetic, so the tests need no engine. The packet's
    /// hook is in <c>BodyScale.Net.cs</c> and the drawing is in <c>Mobile.BodyScale.cs</c>.
    /// </summary>
    internal static partial class BodyScale
    {
        /// <summary><c>0xBF</c> subcommand of an update, server to client only.</summary>
        public const ushort Subcommand = 0x4E55;

        /// <summary>What follows the subcommand: a <c>u32</c> serial and a <c>u16</c> percentage.</summary>
        public const int PayloadLength = 6;

        public const ushort Minimum = 50;
        public const ushort Default = 100;
        public const ushort Maximum = 250;

        /// <summary>
        /// The bit of the hue shader's mode byte that asks for sharp bilinear sampling
        /// (<c>sharp_bilinear.gdshaderinc</c>). GUO uses it only together with its water bit
        /// (0x40), so alone it is free.
        /// </summary>
        public const int SharpModeBit = 0x20;

        private const int WaterModeBit = 0x40;

        /// <summary>Whether a mode byte asks for sharp bilinear sampling.</summary>
        public static bool IsSharp(int mode) => (mode & (SharpModeBit | WaterModeBit)) == SharpModeBit;

        /// <summary>
        /// Reads an update; <paramref name="p"/> sits after the subcommand. False for a payload
        /// of another length or a percentage outside the range the server may send.
        /// </summary>
        public static bool TryRead(ref StackDataReader p, out uint serial, out ushort percent)
        {
            serial = 0;
            percent = Default;

            if (p.Remaining != PayloadLength)
            {
                return false;
            }

            serial = p.ReadUInt32BE();
            ushort sent = p.ReadUInt16BE();

            if (sent < Minimum || sent > Maximum)
            {
                return false;
            }

            percent = sent;

            return true;
        }

        /// <summary>
        /// Whether a scale has texel edges that fall between pixels. A whole multiple keeps every
        /// texel a whole number of pixels, and nearest sampling is already exact.
        /// </summary>
        public static bool IsFractional(ushort percent) => percent % Default != 0;

        /// <summary>A coordinate of the unscaled drawing, moved away from (or to) the feet.</summary>
        public static float FromFeet(float value, float feet, ushort percent) =>
            percent == Default ? value : feet + (value - feet) * percent / Default;

        /// <summary>
        /// The inverse, for the mouse: the pixel of the unscaled drawing that is drawn under
        /// pixel <paramref name="value"/>, taken at the pixel's centre.
        /// </summary>
        public static int ToUnscaled(int value, int feet, ushort percent) =>
            percent == Default
                ? value
                : feet + (int) Math.Floor((value - feet + 0.5) * Default / percent);

        /// <summary>Grows a span measured from the feet to whole pixels that cover it.</summary>
        public static void ScaleSpan(ref int from, ref int to, ushort percent)
        {
            if (percent == Default)
            {
                return;
            }

            from = (int) Math.Floor(from * (double) percent / Default);
            to = (int) Math.Ceiling(to * (double) percent / Default);
        }

        /// <summary>
        /// Effective body scale: <see cref="Default"/> whenever the server did not accept
        /// <see cref="Capabilities.Capability.BodyScale"/>.
        /// </summary>
        public static ushort EffectivePercent(ushort percent, bool capable) =>
            capable ? percent : Default;

        /// <summary>
        /// Effective body scale against the current capability handshake.
        /// </summary>
        public static ushort EffectivePercent(ushort percent) =>
            EffectivePercent(percent, Capabilities.CapabilityHandshake.Has(Capabilities.Capability.BodyScale));

        /// <summary>
        /// Scales a body dimension (height above the feet, width, or frame center) by
        /// <paramref name="percent"/>. At <see cref="Default"/> it returns <paramref name="value"/>
        /// unchanged.
        /// </summary>
        public static int ScaleDimension(int value, ushort percent) =>
            percent == Default
                ? value
                : (int) Math.Round(value * (double) percent / Default, MidpointRounding.AwayFromZero);

        /// <summary>
        /// Extra vertical lift, in world pixels above the unscaled head, so overhead text, name
        /// plates and health indicators keep their clearance above a scaled mobile's head around
        /// the feet. Zero at <see cref="Default"/>.
        /// </summary>
        public static int OverheadShift(int heightAndCenterY, bool isMounted, bool isGargoyleFlying, ushort percent)
        {
            if (percent == Default)
            {
                return 0;
            }

            int stanceLift = isGargoyleFlying ? 44 : isMounted ? 22 : 0;
            int aboveFeet = heightAndCenterY + stanceLift;

            return ScaleDimension(aboveFeet, percent) - aboveFeet;
        }

        /// <summary>
        /// Scales the dimensions returned by <c>GetAnimationDimensions</c> around the feet, keeping
        /// the top (<c>height + centerY</c>) equal to <see cref="ScaleDimension"/> of the unscaled
        /// top. Unchanged at <see cref="Default"/>.
        /// </summary>
        public static void ScaleDimensions(ref int centerY, ref int width, ref int height, ushort percent)
        {
            if (percent == Default)
            {
                return;
            }

            int top = height + centerY;
            centerY = ScaleDimension(centerY, percent);
            width = ScaleDimension(width, percent);
            height = ScaleDimension(top, percent) - centerY;
        }
    }
}
