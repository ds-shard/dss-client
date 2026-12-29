// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Godot;
using GUO.Dss.Hud;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>What our own windows share on the screen: what is in the hand, and the words that come up beside the pointer.</summary>
    internal sealed partial class UiNode : Node
    {
        /// <summary>Over the panes (65) and the ring of the keyboard (66), under GUO's cards (90 and up).</summary>
        private const int TipLayer = 67, HandLayer = 68;

        public static void Attach(Node parent)
        {
            parent.AddChild(new UiNode { Name = "DssUi" });
            string cards = OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith(Rehearsal.Flag, StringComparison.Ordinal));
            if (cards != null)
                parent.AddChild(new Rehearsal(cards[Rehearsal.Flag.Length..]) { Name = "DssRehearsal" });
        }

        public override void _Ready()
        {
            Over(TipLayer, new TipView());
            Over(HandLayer, new HandView());
            AddChild(new OpponentView { Name = "DssOpponent" });
            AddChild(new RefusalView { Name = "DssRefusals" });
            AddChild(new EffectsView { Name = "DssEffects" });
        }

        private void Over(int layer, Control view)
        {
            var over = new CanvasLayer { Layer = layer };
            AddChild(over);
            view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            view.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
            over.AddChild(view);
        }

        public override void _Process(double delta)
        {
            if (Client.Game?.UO?.World is { InGame: true })
                HotbarView.Update();
            else if (ShardPane.Staged == null)
                Hand.Empty();
        }
    }
}
