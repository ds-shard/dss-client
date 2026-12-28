// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// A window with one of every fault <see cref="LayoutCheck"/> looks for. <c>tools/dss_ui/run.py cards</c>
    /// draws it with the others, and fails when one of its faults is not found: a check that cannot fail
    /// proves nothing about the pages.
    /// </summary>
    internal sealed partial class Broken : ShardPane
    {
        private readonly List<Control> _controls = new();
        private Control _root, _trap, _lost, _hidden;
        private LineEdit _search;

        protected override IEnumerable<Control> Controls => _controls;

        public override LineEdit Finder => _search;

        public override Control Start => _controls[0];

        public override Control Toward(Control from, int dx, int dy) => from == _trap ? _trap : from == _lost && dy < 0 ? _hidden : null;

        protected override void CloseByPlayer() { }

        protected override void Moved(Compat.Point at) { }

        public static ShardPane Open()
        {
            var pane = new Broken { Name = "DssBroken" };
            pane.Build();
            return pane;
        }

        /// <summary>What has to be found: the name of the control, and words of the fault.</summary>
        private static readonly (string Name, string Fault)[] Made =
        {
            ("Rótulo comprido demais", "is cut without"), ("Barra comprida demais", "is cut without"), ("Botão comprido demais", "is cut without"),
            ("Prosa que", "is cut without"), ("Debaixo", "it overlaps"), ("Fora", "it leaves the window"), ("Mais largo", "it leaves what it scrolls in"),
            ("Miúdo", "the least to hit is"), ("Esquecido", "is not among the window's Controls"), ("Beco", "the arrows get stuck there"),
            ("Perdido", "to something that is not there"), ("Procurar", "Escape does not empty the search"), ("DssBroken", "Escape does not close the window"),
        };

        /// <summary>The faults that were made and are not among those found, each as a fault of the check.</summary>
        public static List<string> Missed(IReadOnlyCollection<string> found) => Made
            .Where(made => !found.Any(fault => fault.Contains(made.Name, StringComparison.Ordinal) && fault.Contains(made.Fault, StringComparison.Ordinal)))
            .Select(made => $"the check does not see that \"{made.Name}\" is broken: \"{made.Fault}\"")
            .ToList();

        private void Build()
        {
            var size = new Vector2I(420, 300);
            _root = new Panel { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore, Size = size };

            Put(Own(Parts.Press("Bom", () => { })), 20, 20, 60);
            Label label = Parts.Text("Rótulo comprido demais");
            label.ClipText = true;
            Put(label, 100, 20, 50);
            Label prose = Parts.Prose("Prosa que tem mais linhas do que o lugar que lhe deram para dizer tudo");
            prose.MaxLinesVisible = 1;
            Put(prose, 220, 20, 120);
            var bar = new Meter(UoTheme.Danger, 40);
            bar.Fill(0.5f, "Barra comprida demais");
            Put(bar, 170, 20, 40, 16);
            Button narrow = Own(Parts.Press("Botão comprido demais", () => { }));
            narrow.ClipText = true;
            Put(narrow, 20, 60, 60);
            Put(Own(Parts.Press("Debaixo", () => { })), 100, 60, 80);
            Put(Own(Parts.Press("Em cima", () => { })), 150, 60, 80);
            Put(Own(Parts.Press("Fora", () => { })), 390, 60, 60);
            Button small = Own(Parts.Press("", () => { }));
            small.CustomMinimumSize = Vector2.Zero;
            Parts.Tip(small, "Miúdo");
            foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" })
                small.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
            Put(small, 20, 110, 12, 12);
            Put(Parts.Press("Esquecido", () => { }), 100, 100, 90);
            Put(_trap = Own(Parts.Press("Beco", () => { })), 220, 100, 60);
            Put(_lost = Own(Parts.Press("Perdido", () => { })), 300, 100, 80);
            Put(_hidden = Own(Parts.Press("Sumido", () => { })), 300, 140, 80);
            _hidden.Visible = false;
            Put(_search = Own(Parts.Search("", _ => { })), 20, 150, 120);
            var wide = new Control { CustomMinimumSize = new Vector2(100, 60) };
            Button wider = Own(Parts.Press("Mais largo que a lista", () => { }, 220));
            wide.AddChild(wider);
            Put(Parts.Scroll(wide), 20, 200, 160, 60);
            Show(_root, size, Centred(size));
        }

        private T Own<T>(T control) where T : Control
        {
            _controls.Add(control);
            return control;
        }

        private void Put(Control control, float x, float y, float width, float height = 0)
        {
            control.Position = new Vector2(x, y);
            control.Size = new Vector2(width, Math.Max(height, control.CustomMinimumSize.Y));
            _root.AddChild(control);
        }
    }
}
