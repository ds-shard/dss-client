// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GUO.Dss.ShardUi
{
    /// <summary>Snapshot of one open server-driven <c>ShardUi</c> window (<c>0xBF 0x4E58</c>).</summary>
    internal sealed record ShardUiSnapshot(uint Window, string Title, UiTree Tree);

    /// <summary>
    /// Tracks open <c>ShardUi</c> windows independently of Godot visuals so headless <c>--agent</c>
    /// commands can inspect and answer them. Deep-copies nodes on insert/change so visual views
    /// never share mutable lists with the store. Pure: no engine, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal sealed class ShardUiStore
    {
        private readonly Dictionary<uint, ShardUiSnapshot> _windows = new();

        public IReadOnlyList<ShardUiSnapshot> All() =>
            _windows.Values.OrderBy(w => w.Window).ToList();

        public ShardUiSnapshot Find(uint window) =>
            _windows.TryGetValue(window, out ShardUiSnapshot snap) ? snap : null;

        public bool ApplyUpdate(uint window, UiUpdate update)
        {
            if (update == null)
            {
                _windows.Remove(window);
                return false;
            }

            switch (update.Op)
            {
                case UiOp.Open:
                {
                    UiTree tree = update.Root != null ? UiTree.Open(CloneNode(update.Root)) : null;
                    if (tree == null)
                    {
                        _windows.Remove(window);
                        return false;
                    }
                    _windows[window] = new ShardUiSnapshot(window, update.Title ?? "", tree);
                    return true;
                }
                case UiOp.Change:
                {
                    if (!_windows.TryGetValue(window, out ShardUiSnapshot snap) || update.Changes == null)
                        return false;
                    foreach (UiChange change in update.Changes)
                    {
                        if (!snap.Tree.Apply(CloneChange(change)))
                        {
                            _windows.Remove(window);
                            return false;
                        }
                    }
                    return true;
                }
                case UiOp.Close:
                    _windows.Remove(window);
                    return true;
                default:
                    _windows.Remove(window);
                    return false;
            }
        }

        public void Close(uint window) => _windows.Remove(window);

        public void Clear() => _windows.Clear();

        private static UiChange CloneChange(UiChange change) => new()
        {
            Kind = change.Kind,
            Id = change.Id,
            At = change.At,
            Node = change.Node != null ? CloneNode(change.Node) : null,
        };

        private static UiNode CloneNode(UiNode node) => new()
        {
            Id = node.Id,
            Kind = node.Kind,
            Text = node.Text,
            Value = node.Value,
            Max = node.Max,
            Held = node.Held?.Select(CloneNode).ToList(),
        };
    }

    /// <summary>
    /// Formatting and event-packet validation for the agent <c>shardui</c> commands.
    /// Pure: no engine, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class ShardUiModel
    {
        public static bool TryParseWindowId(string raw, out uint window)
        {
            window = 0;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            string s = raw.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out window);
            return uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out window);
        }

        public static List<string> FormatWindow(ShardUiSnapshot snap)
        {
            var lines = new List<string> { $"[SHARDUI] window=0x{snap.Window:X8} title=\"{snap.Title}\"" };
            if (snap.Tree?.Root != null)
                AppendNode(snap.Tree.Root, 1, lines);
            return lines;
        }

        private static void AppendNode(UiNode node, int depth, List<string> lines)
        {
            string indent = new(' ', depth * 2);
            switch (node.Kind)
            {
                case UiKind.Column:
                case UiKind.Row:
                    if (node.Held == null)
                        return;
                    foreach (UiNode child in node.Held)
                        AppendNode(child, depth, lines);
                    break;
                case UiKind.Text:
                    lines.Add($"{indent}[text #{node.Id}] {node.Text}");
                    break;
                case UiKind.Button:
                    lines.Add($"{indent}[button #{node.Id}] {node.Text}");
                    break;
                case UiKind.Bar:
                    lines.Add($"{indent}[bar #{node.Id}] {node.Value}/{node.Max}");
                    break;
                case UiKind.Countdown:
                    lines.Add($"{indent}[countdown #{node.Id}] {node.Value}s");
                    break;
            }
        }

        public static bool TryBuildClick(ShardUiStore store, uint window, ushort widget, out byte[] packet, out string error)
        {
            packet = null;
            ShardUiSnapshot snap = store?.Find(window);
            if (snap == null)
            {
                error = $"no shard UI window 0x{window:X8} is open";
                return false;
            }
            UiNode node = snap.Tree.Find(widget);
            if (node == null)
            {
                error = $"widget #{widget} not found in shard UI window 0x{window:X8}";
                return false;
            }
            if (node.Kind != UiKind.Button)
            {
                error = $"widget #{widget} in shard UI window 0x{window:X8} is {node.Kind}, not a Button";
                return false;
            }
            packet = UiWire.PressEvent(window, widget);
            error = null;
            return true;
        }

        public static bool TryBuildClose(ShardUiStore store, uint window, out byte[] packet, out string error)
        {
            packet = null;
            if (store?.Find(window) == null)
            {
                error = $"no shard UI window 0x{window:X8} is open";
                return false;
            }
            packet = UiWire.CloseEvent(window);
            error = null;
            return true;
        }
    }
}
