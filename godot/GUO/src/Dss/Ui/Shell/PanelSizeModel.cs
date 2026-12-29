// SPDX-License-Identifier: AGPL-3.0-or-later

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Full and compact dimensions for <c>GamePanel</c>, kept free of Godot so <c>tools/dss_tests</c>
    /// can verify screen coverage (issue #135).
    /// </summary>
    internal static class PanelSizeModel
    {
        public const int FullWide = 1120, FullHigh = 664;
        public const int CompactWide = 660, CompactHigh = 460;

        /// <summary>Fraction of the screen area covered by a panel of art size (<paramref name="wide"/>, <paramref name="high"/>) at <paramref name="scale"/>.</summary>
        public static double Coverage(int wide, int high, int scale, int screenWide, int screenHigh)
        {
            double drawnWide = System.Math.Min(wide * scale, screenWide);
            double drawnHigh = System.Math.Min(high * scale, screenHigh);
            return (drawnWide * drawnHigh) / ((double) screenWide * screenHigh);
        }
    }
}
