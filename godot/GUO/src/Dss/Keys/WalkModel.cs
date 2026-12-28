// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// How the keyboard goes from one thing in a window to the next (<see cref="WindowKeys"/>), told in places
    /// alone, and whether a walk gets everywhere, which <c>tools/dss_ui</c> asks of every page it draws.
    /// </summary>
    internal static class WalkModel
    {
        /// <summary>A step that changes nothing: there is nothing that way.</summary>
        public const int Stays = -1;

        /// <summary>A step to something that is not on the screen, or does not answer: the keyboard is lost there.</summary>
        public const int Lost = -2;

        /// <summary>The nearest spot in a direction, or <see cref="Stays"/>. What is off to the side counts for more than what is far.</summary>
        public static int Nearest(IReadOnlyList<Box> spots, int from, int dx, int dy)
        {
            int best = Stays;
            float least = float.MaxValue;
            for (int i = 0; i < spots.Count; i++)
            {
                float x = spots[i].MiddleX - spots[from].MiddleX, y = spots[i].MiddleY - spots[from].MiddleY;
                float along = x * dx + y * dy, aside = Math.Abs(x * dy) + Math.Abs(y * dx);
                if (i == from || along < 1f)
                    continue;
                float far = along + aside * 2.5f;
                if (far < least)
                    (best, least) = (i, far);
            }
            return best;
        }

        /// <summary>
        /// The spots as one reads them: by lines, from left to right. What scrolls is read whole where its
        /// opening begins: by its own place it would come before or after its neighbours as far as it is
        /// scrolled, and Tab, which scrolls it, would go round in it for ever.
        /// </summary>
        /// <param name="through">The opening each is scrolled in, or null.</param>
        public static List<int> InOrder(IReadOnlyList<Box> spots, IReadOnlyList<Box?> through, float scale)
        {
            float Line(float y) => MathF.Round(y / (12 * scale));
            // Lines are counted from the first thing in the opening, which scrolls along.
            Dictionary<Box, float> tops = Enumerable.Range(0, spots.Count).Where(i => through[i] != null)
                .GroupBy(i => through[i].Value).ToDictionary(held => held.Key, held => held.Min(i => spots[i].Top));
            return Enumerable.Range(0, spots.Count)
                .OrderBy(i => Line(through[i] is { } opening ? opening.Top + spots[i].Height / 2f : spots[i].MiddleY))
                .ThenBy(i => through[i]?.Left ?? spots[i].Left)
                .ThenBy(i => through[i] is { } opening ? Line(spots[i].MiddleY - tops[opening]) : 0)
                .ThenBy(i => spots[i].Left)
                .ToList();
        }

        /// <summary>
        /// What is wrong with a walk that begins at <paramref name="start"/>. <paramref name="next"/> is where
        /// Tab goes from each spot, <paramref name="arrows"/> where the arrows go. A spot that is not
        /// <paramref name="always"/> there, such as a button for some items only, may be passed over by Tab.
        /// </summary>
        public static IEnumerable<string> Faults(IReadOnlyList<string> names, IReadOnlyList<bool> always, int start, IReadOnlyList<int> next, IReadOnlyList<IReadOnlyList<int>> arrows)
        {
            if (names.Count == 0)
                yield break;
            for (int i = 0; i < names.Count; i++)
                if (next[i] == Lost || arrows[i].Contains(Lost))
                    yield return $"{names[i]}: the keyboard goes from it to something that is not there";

            HashSet<int> tabbed = From(start, i => new[] { next[i] }), walked = From(start, i => arrows[i]);
            for (int i = 0; i < names.Count; i++)
            {
                if (!tabbed.Contains(i) && !walked.Contains(i))
                    yield return $"{names[i]}: the keyboard cannot reach it";
                else if (always[i] && !tabbed.Contains(i))
                    yield return $"{names[i]}: Tab never comes to it";
                // Who came with the arrows has to get away with them, back to where they began.
                else if (walked.Contains(i) && !From(i, at => arrows[at]).Contains(start))
                    yield return $"{names[i]}: the arrows get stuck there";
            }
        }

        private static HashSet<int> From(int start, Func<int, IEnumerable<int>> steps)
        {
            var seen = new HashSet<int> { start };
            var left = new Queue<int>(seen);
            while (left.TryDequeue(out int at))
                foreach (int to in steps(at))
                    if (to >= 0 && seen.Add(to))
                        left.Enqueue(to);
            return seen;
        }
    }
}
