// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using ShardUiNode = GUO.Dss.ShardUi.UiNode;

namespace GUO.Dss.Ui
{
    /// <summary>One thing said in a table: words, or how full something is.</summary>
    internal readonly record struct LeafCell(string Says, float? Far = null);

    /// <summary>What a table says of one line: its name, and the rest with the head of its column.</summary>
    internal sealed record LeafEntry(string Name, IReadOnlyList<(string Head, LeafCell Cell)> Facts);

    /// <summary>
    /// How a window the shard draws lies on the two pages of a book. A table is too wide for one, so its first
    /// column is the list on the left page, and what the others say of the picked line is on the right.
    /// </summary>
    internal sealed class LabyrinthLeafModel
    {
        /// <summary>A second column of no more letters than this stands beside the name in the list, as a grade does.</summary>
        private const int Brief = 3;

        /// <summary>What is no table, in order.</summary>
        public IReadOnlyList<ShardUiNode> Notes { get; private set; } = Array.Empty<ShardUiNode>();

        /// <summary>The lines of the table, or none.</summary>
        public IReadOnlyList<LeafEntry> Entries { get; private set; } = Array.Empty<LeafEntry>();

        /// <summary>The buttons that turn the table, with where it stands between them; or null when it has one page.</summary>
        public ShardUiNode Pager { get; private set; }

        /// <summary>Which line is picked.</summary>
        public int Picked { get; private set; }

        public LeafEntry Entry => Picked < Entries.Count ? Entries[Picked] : null;

        /// <summary>Takes what the shard sent. The picked line stays picked while it is there, wherever it went.</summary>
        public void Read(UiTree tree)
        {
            string name = Entry?.Name;
            var notes = new List<ShardUiNode>();
            Entries = Array.Empty<LeafEntry>();
            Pager = null;
            foreach (ShardUiNode node in tree?.Root is not { } root ? Array.Empty<ShardUiNode>() : root.Held ?? (IReadOnlyList<ShardUiNode>) new[] { root })
            {
                if (Entries.Count == 0 && Table(node) is { Count: > 0 } entries)
                    Entries = entries;
                else if (Pager == null && Entries.Count > 0 && Turns(node))
                    Pager = node;
                else if (!Known(node))
                    notes.Add(node);
            }
            Notes = notes;
            if (Entry?.Name != name || name == null)
                Picked = Math.Max(0, Entries.ToList().FindIndex(entry => entry.Name == name));
        }

        public void Pick(int at) => Picked = Math.Clamp(at, 0, Math.Max(0, Entries.Count - 1));

        /// <summary>A line of the list: the name, what can be said in a word beside it, and how full it is if it is something that fills.</summary>
        public static RowText Line(LeafEntry entry)
        {
            (string head, LeafCell first) = entry.Facts.FirstOrDefault();
            bool brief = first.Far == null && first.Says?.Length is > 0 and <= Brief;
            float? far = entry.Facts.Select(fact => fact.Cell.Far).FirstOrDefault(cell => cell != null);
            return new RowText(entry.Name, brief ? $"{head} {first.Says}" : "", Far: far);
        }

        /// <summary>A line with a name, how full it is and that in words; or null.</summary>
        public static (string Name, LeafCell Cell)? Gauge(ShardUiNode node) =>
            node is { Kind: UiKind.Row, Held: { Count: 3 } held } && held[0].Kind == UiKind.Text && held[1].Kind == UiKind.Bar && held[2].Kind == UiKind.Text
                ? (held[0].Text ?? "", new LeafCell(held[2].Text ?? "", Far(held[1]))) : null;

        /// <summary>A row of columns of one height, with a head over each, is a table.</summary>
        private static IReadOnlyList<LeafEntry> Table(ShardUiNode node)
        {
            if (node is not { Kind: UiKind.Row, Held: { Count: > 1 } columns }
                || columns.Any(column => column.Kind != UiKind.Column || column.Held == null || column.Held.Count != columns[0].Held.Count
                    || column.Held.Any(cell => cell.Kind is not (UiKind.Text or UiKind.Bar))))
                return null;
            return Enumerable.Range(1, Math.Max(0, columns[0].Held.Count - 1)).Select(line => new LeafEntry(
                columns[0].Held[line].Text ?? "",
                columns.Skip(1).Select(column => (column.Held[0].Text ?? "", Cell(column.Held[line]))).ToList())).ToList();
        }

        private static LeafCell Cell(ShardUiNode node) =>
            node.Kind == UiKind.Bar ? new LeafCell($"{MathF.Round(Far(node) * 100f)}%", Far(node)) : new LeafCell(node.Text ?? "");

        private static float Far(ShardUiNode bar) => bar.Max > 0 ? Math.Clamp(bar.Value / (float) bar.Max, 0f, 1f) : 0f;

        private static bool Turns(ShardUiNode node) =>
            node is { Kind: UiKind.Row, Held: { Count: 3 } held } && held[0].Kind == UiKind.Button && held[1].Kind == UiKind.Text && held[2].Kind == UiKind.Button;

        /// <summary>Buttons that only go where the bookmarks go too.</summary>
        private static bool Known(ShardUiNode node) =>
            node is { Kind: UiKind.Row, Held: { Count: > 0 } held }
            && held.All(button => button.Kind == UiKind.Button && LabyrinthModel.Tabs.Any(tab => tab.Label == button.Text));
    }
}
