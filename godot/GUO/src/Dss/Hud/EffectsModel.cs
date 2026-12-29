// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace GUO.Dss.Hud
{
    /// <summary>Kind of condition affecting the player character on the HUD.</summary>
    internal enum EffectKind
    {
        Poisoned,
        Paralyzed,
        WeightHigh,
        WeightFull,
        Overweight,
        Buff,
    }

    /// <summary>
    /// One active condition line shown on the HUD. Every item carries both a sign and words so
    /// colour alone is never used to tell conditions apart.
    /// </summary>
    internal readonly record struct EffectItem(
        EffectKind Kind,
        string Sign,
        string Label,
        string Detail = "",
        int? SecondsLeft = null)
    {
        /// <summary>Optional duration text when the shard sends a real remaining time (never invented).</summary>
        public string DisplayDetail =>
            SecondsLeft is int secs && secs >= 0
                ? (string.IsNullOrEmpty(Detail) ? $"{secs}s" : $"{Detail} · {secs}s")
                : Detail;
    }

    /// <summary>
    /// Where the active-effects column stands, in device pixels: top-right under the top bar, leaving
    /// center clear for <see cref="OpponentLayout"/> and the bottom clear for <see cref="OrbLayout"/>
    /// and <see cref="HotbarLayout"/>. Pure: no engine, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal readonly record struct EffectsLayout(int X, int Y, int Width, int RowHeight)
    {
        private const int BaseWidth = 184, BaseRowHeight = 22, TopClearance = 34, RightMargin = 8;

        public int Right => X + Width;

        public int HeightFor(int count, float scale)
        {
            if (count <= 0)
                return 0;
            int gap = Math.Max(1, (int) MathF.Round(3 * Math.Max(scale, 0.5f)));
            return count * RowHeight + (count - 1) * gap;
        }

        public static EffectsLayout For(int screenWidth, int screenHeight, float scale)
        {
            scale = Math.Max(scale, 0.5f);
            int width = Math.Max(1, Math.Min((int) MathF.Round(BaseWidth * scale), screenWidth));
            int rowHeight = Math.Max(12, (int) MathF.Round(BaseRowHeight * scale));
            int margin = (int) MathF.Round(RightMargin * scale);
            int x = Math.Max(0, screenWidth - width - margin);
            int y = Math.Min((int) MathF.Round(TopClearance * scale), Math.Max(0, screenHeight - rowHeight));
            return new EffectsLayout(x, y, width, rowHeight);
        }

        public bool Overlaps(int x, int y, int width, int height, int count = 1, float scale = 1f) =>
            count > 0 && X < x + width && Right > x && Y < y + height && Y + HeightFor(count, scale) > y;
    }

    /// <summary>
    /// Collects body conditions from the data the shard already sends (<c>IsPoisoned</c>,
    /// <c>IsParalyzed</c>, <c>Weight</c>/<c>WeightMax</c>), leaving room for timed buffs once
    /// ds-shard/dss#478 lands (<c>0xDF</c>) without inventing durations.
    /// Pure: no Godot or World, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class EffectsModel
    {
        public const int HeavyWeightPercent = 85;

        /// <summary>Returns the weight condition step when nearing or past max load, else null.</summary>
        public static EffectItem? WeightCondition(int weight, int weightMax)
        {
            if (weightMax <= 0)
                return null;
            string ratio = $"{weight}/{weightMax}";
            if (weight > weightMax)
                return new EffectItem(EffectKind.Overweight, "!", "Sobrecarregado", ratio);
            if (weight == weightMax)
                return new EffectItem(EffectKind.WeightFull, "⚖", "No limite", ratio);
            if (weight * 100 >= weightMax * HeavyWeightPercent)
                return new EffectItem(EffectKind.WeightHigh, "⚖", "Carga pesada", ratio);
            return null;
        }

        /// <summary>Collects active conditions in display order. Empty when nothing affects the character.</summary>
        public static List<EffectItem> Collect(
            bool poisoned,
            bool paralyzed,
            int weight,
            int weightMax,
            IReadOnlyList<EffectItem> timed = null)
        {
            var items = new List<EffectItem>();
            if (poisoned)
                items.Add(new EffectItem(EffectKind.Poisoned, "☠", "Envenenado"));
            if (paralyzed)
                items.Add(new EffectItem(EffectKind.Paralyzed, "❄", "Paralisado"));
            if (WeightCondition(weight, weightMax) is EffectItem w)
                items.Add(w);
            if (timed != null)
            {
                for (int i = 0; i < timed.Count; i++)
                    items.Add(timed[i]);
            }
            return items;
        }

        public static IReadOnlyList<EffectItem> SampleNone() => Array.Empty<EffectItem>();

        public static IReadOnlyList<EffectItem> SampleOne() =>
            Collect(poisoned: true, paralyzed: false, weight: 50, weightMax: 400);

        public static IReadOnlyList<EffectItem> SampleAll() =>
            Collect(
                poisoned: true,
                paralyzed: true,
                weight: 432,
                weightMax: 400,
                timed: new[]
                {
                    new EffectItem(EffectKind.Buff, "+", "Proteção contra fogo e veneno", SecondsLeft: 45),
                });
    }
}
