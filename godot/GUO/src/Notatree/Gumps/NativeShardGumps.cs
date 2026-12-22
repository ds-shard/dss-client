// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Game;
using GUO.Input.Touch.Modern;
using GUO.UI.Authoring;
using GUO.Utility.Logging;

namespace GUO.Notatree.Gumps
{
    /// <summary>
    /// Draws the shard's gumps (<c>0xB0</c>/<c>0xDD</c>) as Godot Control nodes, with the client's
    /// gump art and UoTheme's unicode font, instead of ClassicUO's own controls. Off unless the
    /// player asks for it: <c>--native-gumps</c> after <c>--</c>, or <c>NOTATREE_NATIVE_GUMPS=1</c>.
    /// </summary>
    /// <remarks>
    /// The wire does not change, so no capability bit gates this (RFC-0017 §3 covers only what the
    /// client sends or expects). A gump with any command that has no native control goes to the
    /// classic renderer whole (<see cref="ShardGumpDocument.Supported"/>). The window is GUO's
    /// <see cref="ModernAuthoredGump"/>: one at a time, centred, modal, with desktop and touch
    /// input already routed. Closing it without a choice answers the shard with button 0, as a
    /// right-click on a classic gump does.
    /// </remarks>
    internal static class NativeShardGumps
    {
        private static bool? _enabled;

        /// <summary>Whether shard gumps are drawn natively. Read once, at the first gump.</summary>
        public static bool Enabled
        {
            get
            {
                _enabled ??= ReadEnabled();
                return _enabled.Value;
            }
            set => _enabled = value;
        }

        private static Open _open;

        private sealed class Open
        {
            public uint Sender;
            public uint GumpId;
            public ModernAuthoredGump Host;
            public bool Answered;
        }

        /// <summary>
        /// Shows a shard gump natively. False leaves it to the classic renderer: the option is off,
        /// a command has no native control, or the art is not loaded.
        /// </summary>
        public static bool TryOpen(World world, uint sender, uint gumpId, string layout, string[] lines)
        {
            if (!Enabled || world?.Player == null)
                return false;

            GumpDocument doc;
            try
            {
                doc = ShardGumpDocument.FromServer(gumpId, layout, lines, TextColor);
            }
            catch (Exception ex)
            {
                Log.Warn($"native gumps: 0x{gumpId:X8} stays classic ({ex.Message})");
                return false;
            }
            if (doc == null)
                return false;

            // A new gump from the shard replaces the open one without answering for it: the shard
            // already moved on (ClassicUO also replaces a gump of the same serial silently).
            if (_open != null)
                _open.Answered = true;

            var open = new Open { Sender = sender, GumpId = gumpId };
            ModernAuthoredGump host = ModernAuthoredGump.Show(world, doc, reply => Answer(open, reply.ButtonId, reply.Switches, reply.Entries));
            open.Host = host;
            host.TreeExiting += () =>
            {
                if (!open.Answered)
                    Answer(open, ShardGumpDocument.CloseReply, Array.Empty<uint>(), Array.Empty<Tuple<ushort, string>>());
                if (_open == open)
                    _open = null;
            };
            _open = open;
            StyleText(host, doc);
            Log.Trace($"native gumps: 0x{gumpId:X8} from 0x{sender:X8} drawn natively");
            return true;
        }

        /// <summary>
        /// The shard closes a gump (<c>0xBF</c> subcommand 4). True when it was the native one.
        /// A non-zero button answers with that button first, as ClassicUO does.
        /// </summary>
        public static bool TryClose(uint gumpId, int button)
        {
            Open open = _open;
            if (open == null || open.GumpId != gumpId)
                return false;

            if (button != 0)
                Answer(open, button, Array.Empty<uint>(), Array.Empty<Tuple<ushort, string>>());
            open.Answered = true;
            if (GodotObject.IsInstanceValid(open.Host))
                open.Host.Close();
            return true;
        }

        private static void Answer(Open open, int button, uint[] switches, Tuple<ushort, string>[] entries)
        {
            if (open.Answered)
                return;
            open.Answered = true;
            GameActions.ReplyGump(open.Sender, open.GumpId, button, switches, entries);
            if (GodotObject.IsInstanceValid(open.Host))
                open.Host.Close();
        }

        /// <summary>Text entries sit on the shard's own frame (usually resizepic 0x0BB8): no second box.</summary>
        private static void StyleText(ModernAuthoredGump host, GumpDocument doc)
        {
            if (host?.View == null)
                return;
            foreach (GumpElement e in ShardGumpDocument.TextElements(doc))
            {
                if (e.Kind == GumpElementKind.TextEntry && host.View.Elements.TryGetValue(e.Id, out Control c) && c is LineEdit edit)
                {
                    edit.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
                    edit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                }
            }
        }

        private static string TextColor(int layoutHue)
        {
            var hues = Client.Game?.UO?.FileManager?.Hues;
            if (hues == null)
                return null;
            // 0x00BBGGRR, the colour unicode text is drawn in (ModernHuePicker, Mannequin).
            return ShardGumpDocument.Hex(hues.GetPolygoneColor(16, ShardGumpDocument.LabelHue(layoutHue)));
        }

        private static bool ReadEnabled()
        {
            foreach (string arg in OS.GetCmdlineUserArgs())
                if (arg == "--native-gumps")
                    return true;
            string env = System.Environment.GetEnvironmentVariable("NOTATREE_NATIVE_GUMPS");
            return env == "1" || string.Equals(env, "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
