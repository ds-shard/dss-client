// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using GUO.Dss.Capabilities;
using GUO.Dss.ShardUi;

namespace GUO.Dss.Agent
{
    /// <summary>
    /// Agent commands for server-driven <c>ShardUi</c> (<c>0xBF 0x4E58/0x4E59</c>) windows (#91):
    /// <c>shardui</c>, <c>shardui-click</c>, and <c>shardui-close</c>.
    /// </summary>
    internal sealed partial class CommandEngine
    {
        private void RegisterShardUi()
        {
            Register("shardui", "shardui", "List open server-driven ShardUi (0xBF 0x4E58) windows and widgets", ctx =>
            {
                (List<string> lines, bool hasUiTree) = ctx.Game(_ =>
                {
                    var outLines = new List<string>();
                    foreach (ShardUiSnapshot snap in ShardWindows.Store.All())
                        outLines.AddRange(ShardUiModel.FormatWindow(snap));
                    return (outLines, CapabilityHandshake.Has(Capability.UiTree));
                });

                if (lines.Count == 0)
                {
                    ctx.Print(hasUiTree
                        ? "No shard UI windows open"
                        : "No shard UI windows open (ui_tree not negotiated; pass --shard-windows or DSS_SHARD_WINDOWS=1)");
                    return;
                }

                foreach (string line in lines)
                    ctx.Print(line);
            }, "sui");

            Register("shardui-click", "shardui-click <window> <widget>", "Click a button widget in an open ShardUi window", ctx =>
            {
                if (!ShardUiModel.TryParseWindowId(ctx.Arg(0), out uint window)
                    || !ushort.TryParse(ctx.Arg(1), out ushort widget))
                {
                    ctx.Warn("usage: shardui-click <window> <widget>   (run 'shardui' first to read ids)");
                    return;
                }

                (bool ok, string error) = ctx.Game(_ =>
                {
                    if (!ShardUiModel.TryBuildClick(ShardWindows.Store, window, widget, out byte[] packet, out string err))
                        return (false, err);
                    ShardWindows.SendEvent(packet);
                    return (true, null);
                });

                if (!ok)
                {
                    ctx.Warn(error);
                    return;
                }

                ctx.Print($"Clicked widget #{widget} in shard UI window 0x{window:X8}");
            }, "suic");

            Register("shardui-close", "shardui-close <window>", "Close an open ShardUi window", ctx =>
            {
                if (!ShardUiModel.TryParseWindowId(ctx.Arg(0), out uint window))
                {
                    ctx.Warn("usage: shardui-close <window>   (run 'shardui' first to read window id)");
                    return;
                }

                (bool ok, string error) = ctx.Game(_ =>
                {
                    if (!ShardUiModel.TryBuildClose(ShardWindows.Store, window, out byte[] packet, out string err))
                        return (false, err);
                    ShardWindow.Find(window)?.Remove();
                    ShardWindows.Store.Close(window);
                    ShardWindows.SendEvent(packet);
                    return (true, null);
                });

                if (!ok)
                {
                    ctx.Warn(error);
                    return;
                }

                ctx.Print($"Closed shard UI window 0x{window:X8}");
            }, "suix");
        }
    }
}
