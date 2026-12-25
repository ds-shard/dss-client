// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace GUO.Notatree.ShardUi
{
    /// <summary>The kinds of widget, as they are numbered on the wire (notatree-uo RFC-0010 §2).</summary>
    internal enum UiKind : byte
    {
        Column = 1,
        Row = 2,
        Text = 3,
        Bar = 4,
        Countdown = 5,
        Button = 6,
    }

    /// <summary>One widget of a window the shard draws, with all it holds.</summary>
    internal sealed class UiNode
    {
        public ushort Id { get; init; }
        public UiKind Kind { get; init; }

        /// <summary>What a text says, or a button's caption.</summary>
        public string Text { get; init; }

        /// <summary>A bar's value, or the seconds a countdown was sent with.</summary>
        public uint Value { get; init; }

        /// <summary>A bar's full value.</summary>
        public uint Max { get; init; }

        /// <summary>What a column or a row holds, in order; null for any other kind.</summary>
        public List<UiNode> Held { get; init; }
    }

    internal enum UiChangeKind : byte
    {
        Replace = 1,
        Insert = 2,
        Remove = 3,
    }

    /// <summary>One change to an open window.</summary>
    internal sealed class UiChange
    {
        public UiChangeKind Kind { get; init; }

        /// <summary>The widget that is replaced or removed, or the row or column that gets a new one.</summary>
        public ushort Id { get; init; }

        /// <summary>How many widgets come before the new one.</summary>
        public ushort At { get; init; }

        /// <summary>The new widget; null for a removal.</summary>
        public UiNode Node { get; init; }
    }

    /// <summary>
    /// The widgets of one open window, as the shard's changes leave them. Pure: no engine, so
    /// <c>tools/notatree_tests</c> checks it. What a change may do, and the limits the window keeps
    /// to, are notatree-uo RFC-0010 §2.
    /// </summary>
    internal sealed class UiTree
    {
        public const int MaxNodes = 512, MaxDepth = 8;

        private readonly Dictionary<ushort, Place> _places = new();

        /// <summary>A widget, the one that holds it, and how deep it is; the outermost is 1 deep.</summary>
        private readonly record struct Place(UiNode Node, UiNode Holder, int Depth);

        public UiNode Root { get; private set; }

        private UiTree()
        {
        }

        /// <summary>The window around <paramref name="root"/>, or null when it breaks a limit.</summary>
        public static UiTree Open(UiNode root)
        {
            var tree = new UiTree { Root = root };
            return tree.Add(root, null, 1) ? tree : null;
        }

        /// <summary>The widget with a number, or null.</summary>
        public UiNode Find(ushort id) => _places.TryGetValue(id, out Place place) ? place.Node : null;

        /// <summary>
        /// Applies one change. False when it does not fit the window as it is; the window is then of
        /// no more use, for the shard thinks it another.
        /// </summary>
        public bool Apply(UiChange change)
        {
            if (!_places.TryGetValue(change.Id, out Place at))
                return false;

            switch (change.Kind)
            {
                case UiChangeKind.Replace:
                    Forget(at.Node);
                    if (at.Holder == null)
                        Root = change.Node;
                    else
                        at.Holder.Held[at.Holder.Held.IndexOf(at.Node)] = change.Node;
                    return Add(change.Node, at.Holder, at.Depth);
                case UiChangeKind.Insert:
                    if (at.Node.Held == null || change.At > at.Node.Held.Count)
                        return false;
                    at.Node.Held.Insert(change.At, change.Node);
                    return Add(change.Node, at.Node, at.Depth + 1);
                case UiChangeKind.Remove:
                    if (at.Holder == null)
                        return false;
                    at.Holder.Held.Remove(at.Node);
                    Forget(at.Node);
                    return true;
                default:
                    return false;
            }
        }

        private bool Add(UiNode node, UiNode holder, int depth)
        {
            if (node.Id == 0 || depth > MaxDepth || _places.Count >= MaxNodes || !_places.TryAdd(node.Id, new Place(node, holder, depth)))
                return false;
            if (node.Held != null)
                foreach (UiNode held in node.Held)
                    if (!Add(held, node, depth + 1))
                        return false;
            return true;
        }

        private void Forget(UiNode node)
        {
            _places.Remove(node.Id);
            if (node.Held != null)
                foreach (UiNode held in node.Held)
                    Forget(held);
        }
    }

    /// <summary>How long is left, as a countdown shows it.</summary>
    internal static class UiClock
    {
        /// <summary><c>1:05</c>, or <c>1:01:05</c> from an hour on. A second begun counts whole.</summary>
        public static string Read(long milliseconds)
        {
            long left = Math.Max(0, (milliseconds + 999) / 1000);
            long hours = left / 3600, minutes = left / 60 % 60, seconds = left % 60;
            return hours > 0 ? $"{hours}:{minutes:00}:{seconds:00}" : $"{minutes}:{seconds:00}";
        }
    }
}
