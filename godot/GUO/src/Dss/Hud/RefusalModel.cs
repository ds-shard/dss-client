// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace GUO.Dss.Hud
{
    /// <summary>One brief refusal message shown near the player's character.</summary>
    internal readonly record struct RefusalEntry(string Text, ulong ShownAtMs);

    /// <summary>
    /// Pure state and timing rules for brief refusal notices near the character (<c>0x27</c> lift/drop
    /// denials and any future server-marked refusal reply). Deduplicates repeated messages, caps stack
    /// height, and computes fade-out alpha without Godot or the world, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class RefusalModel
    {
        public const ulong DedupWindowMs = 1500;
        public const ulong LifetimeMs = 2500;
        public const ulong FadeMs = 600;
        public const int MaxEntries = 2;

        /// <summary>Fallback Portuguese text for UO <c>0x27</c> lift/drop denial codes.</summary>
        public static string DenyMoveText(byte code) => code switch
        {
            0 => "Você não pode pegar isso.",
            1 => "Longe demais.",
            2 => "Fora de vista.",
            3 => "Pertence a outro.",
            4 => "Você já está segurando algo.",
            _ => "Não foi possível mover o item.",
        };

        /// <summary>Opacity in [0, 1] for an entry at <paramref name="nowMs"/>.</summary>
        public static float Alpha(RefusalEntry entry, ulong nowMs)
        {
            if (nowMs <= entry.ShownAtMs)
                return 1f;
            ulong age = nowMs - entry.ShownAtMs;
            if (age >= LifetimeMs)
                return 0f;
            ulong solidMs = LifetimeMs - FadeMs;
            if (age <= solidMs)
                return 1f;
            return Math.Clamp(1f - (age - solidMs) / (float) FadeMs, 0f, 1f);
        }
    }

    /// <summary>Small deduplicated queue of active refusal notices.</summary>
    internal sealed class RefusalFeed
    {
        private readonly List<RefusalEntry> _entries = new();

        public IReadOnlyList<RefusalEntry> Entries => _entries;

        /// <summary>
        /// Adds <paramref name="text"/> unless empty or already shown within
        /// <see cref="RefusalModel.DedupWindowMs"/>. Returns true when the visible list changed.
        /// </summary>
        public bool Push(string text, ulong nowMs)
        {
            string clean = (text ?? "").Trim();
            if (clean.Length == 0)
                return false;

            bool pruned = Prune(nowMs);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Text, clean, StringComparison.Ordinal)
                    && nowMs >= _entries[i].ShownAtMs
                    && nowMs - _entries[i].ShownAtMs < RefusalModel.DedupWindowMs)
                    return pruned;
            }

            _entries.Add(new RefusalEntry(clean, nowMs));
            while (_entries.Count > RefusalModel.MaxEntries)
                _entries.RemoveAt(0);
            return true;
        }

        /// <summary>Removes entries past <see cref="RefusalModel.LifetimeMs"/>.</summary>
        public bool Prune(ulong nowMs)
        {
            int removed = _entries.RemoveAll(entry => nowMs >= entry.ShownAtMs + RefusalModel.LifetimeMs);
            return removed > 0;
        }

        public void Clear() => _entries.Clear();
    }
}
