// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Focus
{
    /// <summary>What somebody is before the law, as the shard's packets say it (the client's <c>NotorietyFlag</c>).</summary>
    internal enum Standing : byte
    {
        Unknown, Innocent, Ally, Gray, Criminal, Enemy, Murderer, Invulnerable,
    }

    /// <summary>A key and what it does, on the card of the thing in focus.</summary>
    internal readonly record struct KeyHint(string Key, string Does);

    /// <summary>The names of the keys the card and the list speak of; empty for one the player gave none.</summary>
    internal readonly record struct FocusKeys(string Interact, string Actions, string Examine, string Self, string Cancel);

    /// <summary>One line of the list of deeds.</summary>
    /// <param name="Deed">What it does.</param>
    /// <param name="Number">The number key that does it, or nothing past the tenth.</param>
    /// <param name="Note">What there is to know before it is done, in a word or two.</param>
    /// <param name="Key">The key that does it without the list, or nothing.</param>
    /// <param name="Ready">Whether it can be done now, if need be after a walk.</param>
    internal readonly record struct DeedLine(Deed Deed, string Number, string Note, string Key, bool Ready);

    /// <summary>
    /// What the card of the thing in focus and the list of its deeds say, without Godot or the world, so
    /// <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class FocusModel
    {
        /// <summary>The notes of a line. A line that cannot be picked always has the first: grey alone says nothing.</summary>
        public const string NotNow = "agora não", Walks = "anda até lá", IsAttack = "é um ataque";

        /// <summary>
        /// The lines of the list, in the shard's order. Of a grey deed the shard says only whether to come
        /// nearer would help, so no other reason is given for it.
        /// </summary>
        public static List<DeedLine> Lines(IReadOnlyList<Deed> deeds, int distance, FocusKeys keys)
        {
            var lines = new List<DeedLine>(deeds?.Count ?? 0);
            bool looked = false;
            for (int i = 0; i < (deeds?.Count ?? 0); i++)
            {
                Deed deed = deeds[i];
                bool ready = deed.CanDo(distance);
                // Each key does the first deed of its kind.
                bool looks = deed.IsLook && !looked;
                looked |= deed.IsLook;
                string key = !ready ? "" : deed.IsFirst ? keys.Interact : looks ? keys.Examine : "";
                lines.Add(new DeedLine(deed, i < 10 ? ((i + 1) % 10).ToString() : "", NoteOf(deed, distance), key ?? "", ready));
            }
            return lines;
        }

        /// <summary>What there is to know of a deed before it is done.</summary>
        public static string NoteOf(Deed deed, int distance)
        {
            if (!deed.CanDo(distance))
                return NotNow;
            // "Atacar" says so itself.
            string attack = deed.IsHostile && !Words.Plain(deed.Name).StartsWith("atac", StringComparison.Ordinal) ? IsAttack : "";
            string walk = deed.Reach != Deed.Anywhere && distance > deed.Reach ? Walks : "";
            return attack.Length > 0 && walk.Length > 0 ? $"{attack}, {walk}" : attack + walk;
        }

        /// <summary>
        /// The keys on the card: while a target is asked for, what they do with it; else what one key does
        /// with the thing, and how many other deeds there are.
        /// </summary>
        public static List<KeyHint> Hints(IReadOnlyList<Deed> deeds, int distance, bool targets, FocusKeys keys)
        {
            var hints = new List<KeyHint>();
            void Add(string key, string does)
            {
                if (!string.IsNullOrEmpty(key))
                    hints.Add(new KeyHint(key, does));
            }
            if (targets)
            {
                Add(keys.Interact, "Escolher");
                Add(keys.Self, "Você");
                Add(keys.Cancel, "Cancelar");
                return hints;
            }
            if (deeds is not { Count: > 0 })
                return hints;
            foreach (Deed deed in deeds)
                if (deed.IsFirst)
                {
                    string note = NoteOf(deed, distance);
                    Add(keys.Interact, note.Length > 0 ? $"{deed.Name} ({note})" : deed.Name);
                    if (deeds.Count > 1)
                        Add(keys.Actions, $"mais {deeds.Count - 1}");
                    return hints;
                }
            Add(string.IsNullOrEmpty(keys.Interact) ? keys.Actions : keys.Interact, Words.Count(deeds.Count, "ação", "ações"));
            return hints;
        }

        /// <summary>What a colour says of somebody, in words. Nothing where the shard said nothing.</summary>
        public static string Said(Standing standing) => standing switch
        {
            Standing.Innocent => "inocente",
            Standing.Ally => "aliado",
            Standing.Gray => "pode ser atacado",
            Standing.Criminal => "criminoso",
            Standing.Enemy => "inimigo",
            Standing.Murderer => "assassino",
            Standing.Invulnerable => "invulnerável",
            _ => "",
        };

        /// <summary>
        /// How much life somebody has left, in parts of a hundred: the shard sends that of others only as
        /// a part. Null when there is nothing to show, for they are whole or their life was not sent.
        /// </summary>
        public static int? Life(int hits, int most) =>
            most <= 0 || hits >= most ? null : hits <= 0 ? 0 : Math.Clamp((int) (100L * hits / most), 1, 99);
    }
}
