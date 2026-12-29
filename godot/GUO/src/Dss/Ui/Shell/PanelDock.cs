// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Compact button left on the main screen when <see cref="GamePanel"/> is minimized so the player
    /// can restore the panel on the same page with one click.
    /// </summary>
    internal sealed partial class PanelDock : ShardPane
    {
        private const int DockWidth = 136, DockHeight = 28, DockX = 12, DockY = 40;

        private const string XKept = "painel.dock.x", YKept = "painel.dock.y";

        private static PanelDock Current => Front<PanelDock>(_ => true);

        private Button _button;

        public override bool Stays => true;
        protected override bool CanMove => true;

        protected override IEnumerable<Control> Controls => new Control[] { _button };

        protected override bool Covers(Vector2 at) => _button?.GetGlobalRect().HasPoint(at) == true;

        protected override void CloseByPlayer() { }

        protected override void Moved(Compat.Point at)
        {
            Remembered.Set(XKept, at.X);
            Remembered.Set(YKept, at.Y);
        }

        public static void Show(PageId id)
        {
            Dismiss();
            new PanelDock { Name = "DssPanelDock" }.Build(id);
        }

        public static new void Dismiss() => Current?.Remove();

        private void Build(PageId id)
        {
            var box = new PanelContainer { Theme = Guise.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", Guise.Night());
            _button = Parts.Press($"▸ {PanelMap.Name(id)}", () => GamePanel.Open(id), DockWidth);
            _button.CustomMinimumSize = new Vector2(DockWidth, DockHeight);
            box.AddChild(_button);
            var size = new Vector2I(DockWidth + 8, DockHeight + 8);
            box.Size = size;
            Show(box, size, new Compat.Point(Remembered.Get(XKept, DockX), Remembered.Get(YKept, DockY)));
        }
    }
}
