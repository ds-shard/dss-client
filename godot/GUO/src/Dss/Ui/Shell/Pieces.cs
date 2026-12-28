// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Every piece of the kit and every font role on one card, for whoever changes one of them or makes a page
    /// with them: <c>tools/dss_ui/run.py cards --page pecas</c>.
    /// </summary>
    internal sealed partial class Pieces : ShardPane
    {
        private const string Whole = "À noite, vovô Kowalsky vê o ímã cair no pé do pinguim queixoso e o vovô põe açúcar no chá de tâmaras.";

        private readonly List<Control> _controls = new();

        protected override IEnumerable<Control> Controls => _controls;

        protected override void CloseByPlayer() => Remove();

        protected override void Moved(Compat.Point at) { }

        public static ShardPane Open()
        {
            var pane = new Pieces { Name = "DssPieces" };
            pane.Build();
            return pane;
        }

        private void Build()
        {
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            HBoxContainer all = Parts.Row(10);

            VBoxContainer letters = Parts.Column(4);
            letters.AddChild(GameFont.Name("Portões do Labirinto"));
            letters.AddChild(GameFont.Heading("Um título: Ação, Não, Você, Às 12h30"));
            letters.AddChild(Parts.Prose(Whole));
            letters.AddChild(Parts.Prose(Whole, UoTheme.Muted));
            letters.AddChild(Parts.Text("ÁÀÂÃÇÉÊÍÓÔÕÚ áàâãçéêíóôõú 0123456789"));
            letters.AddChild(Parts.Text("R$ 1.234,56 (100%) [a+b=c] \u201Cassim\u201D \u2014 fim; e mais: \u2026"));
            letters.AddChild(Bold("Em negrito: Força 100, Destreza 85"));
            letters.AddChild(new HSeparator());
            var tabs = new PartTabs(new[] { "Tudo", "Fala", "Sistema" }, _ => { });
            tabs.Open(0);
            _controls.AddRange(tabs.Tabs);
            letters.AddChild(tabs);
            HBoxContainer buttons = Parts.Row(6);
            buttons.AddChild(Own(Parts.Press("Confirmar", () => { }, 100)));
            buttons.AddChild(Own(Parts.Press("Descartar", () => { }, 100, danger: true)));
            Button off = Own(Parts.Press("Não dá", () => { }, 90));
            off.Disabled = true;
            buttons.AddChild(off);
            letters.AddChild(buttons);
            letters.AddChild(Own(Parts.Tick("Mostrar os nomes", true, _ => { })));
            letters.AddChild(Own(Parts.Search("", _ => { })));
            letters.AddChild(Own(Parts.Search("poção de cura", _ => { })));
            all.AddChild(letters);

            VBoxContainer things = Parts.Column(6);
            HFlowContainer grid = Parts.Grid();
            (ItemLook Look, bool Picked, bool Faint)[] cells =
            {
                (new ItemLook(1, 0x0F5E, 0, false, 1, "espada"), false, false), (new ItemLook(2, 0x0EEF, 0, false, 12345, "ouro"), false, false),
                (new ItemLook(3, 0x0F0C, 0, false, 27, "poção"), true, false), (new ItemLook(4, 0x1F03, 0x0026, false, 1, "robe"), false, false),
                (new ItemLook(5, 0x0E76, 0x0044, false, 1, "bolsa"), false, false), (new ItemLook(6, 0x1415, 0x0480, false, 1, "peitoral"), false, true),
                default, default,
            };
            foreach ((ItemLook look, bool picked, bool faint) in cells)
            {
                ItemCell cell = Own(new ItemCell());
                cell.Fill(look, picked, faint);
                grid.AddChild(cell);
            }
            things.AddChild(grid);
            VBoxContainer list = Parts.Column(0);
            foreach ((RowText text, bool picked, ItemLook look) in new (RowText, bool, ItemLook)[]
            {
                (new RowText("Uma linha", "12"), false, default), (new RowText("A que está escolhida", "C"), true, default),
                (new RowText("Com barra", "50,5", "", 0.5f), false, default),
                (new RowText("Uma que não cabe de jeito nenhum no espaço que tem", "1.234"), false, default),
                (new RowText("Poção de cura", "27", "Cura maior, na bolsa vermelha"), false, new ItemLook(3, 0x0F0C, 0, false, 27)),
                (new RowText("Duas linhas", "agora", "A segunda conta o que falta da primeira"), false, default),
            })
            {
                ListRow row = Own(new ListRow());
                row.Fill(text, picked, look: look);
                list.AddChild(row);
            }
            things.AddChild(Parts.Sheet(list));
            foreach ((string colour, long now) in new[] { ("b8483e", 87L), ("3f6fc4", 40L), ("c9a23b", 100L) })
            {
                var bar = new Meter(new Color(colour));
                bar.Fill(now, 100);
                things.AddChild(bar);
            }
            things.AddChild(Parts.Empty("Nada por aqui.", "Quando houver alguma coisa, ela aparece neste lugar."));
            HFlowContainer hints = Parts.Grid(12);
            foreach ((string key, string does) in new[] { ("E", "Usar"), ("F", "Ações"), ("Ctrl+Tab", "Próxima página"), ("Esc", "Fechar") })
                hints.AddChild(Parts.Hint(key, does));
            things.AddChild(hints);
            all.AddChild(things);

            card.AddChild(all);
            var size = new Vector2I(760, 500);
            card.Size = size;
            Show(card, size, Centred(size));
        }

        private T Own<T>(T control) where T : Control
        {
            _controls.Add(control);
            return control;
        }

        private static Label Bold(string text)
        {
            Label label = Parts.Text(text);
            if (!PlayerFont.Classic)
                label.AddThemeFontOverride("font", GameFont.Bold.Open());
            return label;
        }
    }
}
