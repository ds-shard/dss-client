// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Some words as they were drawn: the room they need, the room they have, and whether three dots say that more follows.</summary>
    internal readonly record struct Written(string Says, float Needs, float Room, bool Dots = false);

    /// <summary>Something on a page: where it is, what it says, and whether it answers to a click.</summary>
    /// <param name="Name">What the player reads on it, to find it by.</param>
    /// <param name="At">All of it, in the page's art pixels, what is scrolled away too.</param>
    /// <param name="Through">The opening it is scrolled behind, or null.</param>
    /// <param name="Target">Whether the player has to hit it.</param>
    /// <param name="Parent">The place in the list of what it is a part of, or -1.</param>
    /// <param name="Shaped">Whether it answers only where it is seen (<see cref="IShaped"/>): then its box may lie over another's, and says nothing of its size.</param>
    internal sealed record Placed(string Name, Box At, Box? Through = null, bool Target = false, int Parent = -1, IReadOnlyList<Written> Words = null, bool Shaped = false);

    /// <summary>
    /// Tells what is wrong with a page from where things are on it. <c>tools/dss_ui/run.py cards</c> asks it of
    /// every page it draws (<see cref="LayoutCheck"/>).
    /// </summary>
    internal static class LayoutModel
    {
        /// <summary>Less than this is rounding, in art pixels.</summary>
        private const float Slack = 1f;

        /// <summary>What is wrong, each with the name of what it is wrong with. <paramref name="smallest"/> is the least a target may measure, either way.</summary>
        public static IEnumerable<string> Faults(Box window, IReadOnlyList<Placed> all, float smallest) =>
            Cut(all).Concat(Outside(window, all)).Concat(Small(all, smallest)).Concat(Overlaps(all));

        private static IEnumerable<string> Cut(IReadOnlyList<Placed> all) =>
            from it in all
            from words in it.Words ?? new List<Written>()
            where !words.Dots && words.Needs > words.Room + Slack
            select $"{it.Name}: \"{words.Says}\" is cut without \"...\": it needs {words.Needs:0} and has {words.Room:0}";

        private static IEnumerable<string> Outside(Box window, IReadOnlyList<Placed> all)
        {
            foreach (Placed it in all)
            {
                // What scrolls may be above or below its opening, never beside it.
                Box free = it.Through is { } opening ? opening with { Top = float.MinValue, Bottom = float.MaxValue } : window;
                if (it.At.Left < free.Left - Slack || it.At.Top < free.Top - Slack || it.At.Right > free.Right + Slack || it.At.Bottom > free.Bottom + Slack)
                    yield return $"{it.Name}: it leaves {(it.Through == null ? "the window" : "what it scrolls in")}: {it.At} is not in {it.Through ?? window}";
            }
        }

        private static IEnumerable<string> Small(IReadOnlyList<Placed> all, float smallest) =>
            from it in all
            where it.Target && !it.Shaped && (it.At.Width < smallest - 0.5f || it.At.Height < smallest - 0.5f)
            select $"{it.Name}: it is {it.At.Width:0}x{it.At.Height:0}, and the least to hit is {smallest:0}";

        private static IEnumerable<string> Overlaps(IReadOnlyList<Placed> all)
        {
            // Where each is seen: what is scrolled away lies over nothing.
            Box[] seen = all.Select(it => it.Through is { } opening ? it.At.Common(opening) : it.At).ToArray();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    Box both = seen[i].Common(seen[j]);
                    if (both.Width > Slack && both.Height > Slack && !(all[i].Shaped && all[j].Shaped) && !IsIn(all, i, j) && !IsIn(all, j, i))
                        yield return $"{all[i].Name}: it overlaps {all[j].Name} by {both.Width:0}x{both.Height:0}";
                }
        }

        private static bool IsIn(IReadOnlyList<Placed> all, int part, int whole)
        {
            for (int at = all[part].Parent; at >= 0; at = all[at].Parent)
                if (at == whole)
                    return true;
            return false;
        }
    }
}
