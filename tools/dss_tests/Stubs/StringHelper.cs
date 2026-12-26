// SPDX-License-Identifier: AGPL-3.0-or-later
// Test-only stand-in for godot/GUO/src/Utility/StringHelper.cs, which pulls in GUO.Platform.
// StackDataReader needs only these members, and no check here reads a string.
namespace GUO.Utility
{
    internal static class StringHelper
    {
        public static string Cp1252ToString(ReadOnlySpan<byte> bytes) => System.Text.Encoding.Latin1.GetString(bytes);

        // Same rule as the real one.
        public static bool IsSafeChar(int c) => c >= 0x20 && c < 0xFFFE;
    }
}
