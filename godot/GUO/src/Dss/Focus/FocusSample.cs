// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Focus
{
    /// <summary>
    /// The cards of the thing in focus, the lists of deeds and the tips of items side by side, with the names
    /// and the numbers that look bad: <c>tools/dss_ui/run.py cards --page foco</c>.
    /// </summary>
    internal sealed partial class FocusSample : ShardPane
    {
        private static readonly FocusKeys Keys = new("E", "F", "X", "Espaço", "Esc");

        private readonly List<DeedList> _lists = new();

        protected override IEnumerable<Control> Controls => _lists.SelectMany(list => list.Controls);

        protected override void CloseByPlayer() => Remove();

        protected override void Moved(Compat.Point at) { }

        public static ShardPane Open()
        {
            var pane = new FocusSample { Name = "DssFocusSample" };
            pane.Build();
            return pane;
        }

        private void Build()
        {
            // As the sand of the world, which they are read over.
            var ground = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var sand = new StyleBoxFlat { BgColor = new Color("8a6a40") };
            sand.SetContentMarginAll(10);
            ground.AddThemeStyleboxOverride("panel", sand);
            HBoxContainer all = Parts.Row(14);
            ground.AddChild(all);
            Show(ground, new Vector2I(1360, 720), new Compat.Point());

            Deed[] priest =
            {
                new(1, 4, DeedKind.First, "Perguntar quanto custa recuperar a alma"),
                new(2, 4, DeedKind.None, "Pagar para recuperar a alma"),
                new(3, 4, DeedKind.None, "Perguntar sobre tirar uma essência"),
                new(4, Deed.Anywhere, DeedKind.None, "Perguntar as novidades"),
                new(5, Deed.Anywhere, DeedKind.None, "Ver"),
                new(6, 12, DeedKind.Look, "Examinar"),
            };
            Deed[] beast =
            {
                new(1, 1, DeedKind.First | DeedKind.Hostile, "Atacar"),
                new(2, 8, DeedKind.Hostile, "Provocar"),
                new(3, 1, DeedKind.Hostile | DeedKind.Waits, "Agarrar"),
                new(4, 1, DeedKind.Hostile, "Empurrar"),
                new(5, 3, DeedKind.Waits, "Domar"),
                new(6, Deed.Anywhere, DeedKind.Waits, "Montar"),
                new(7, 2, DeedKind.None, "Enfaixar"),
                new(8, 12, DeedKind.Look, "Examinar"),
            };

            VBoxContainer cards = Parts.Column(10);
            all.AddChild(cards);
            Card(cards, new("baú de madeira", Standing.Unknown, "", null, FocusModel.Hints(new Deed[] { new(1, 2, DeedKind.First, "Abrir"), new(2, 2, 0, "Pegar") }, 1, false, Keys)));
            Card(cards, new("Ilda, a sacerdotisa", Standing.Innocent, "Diga \"recuperar\" para se curar, ou \"tirar\" para perder uma essência", null, FocusModel.Hints(priest, 3, false, Keys)));
            Card(cards, new("Grão-mestre Constâncio de Albuquerque e Vasconcelos, o Inquisidor", Standing.Murderer, "Muito ferido\nEnvenenado", 7, FocusModel.Hints(beast, 6, false, Keys)));
            Card(cards, new("ogro das cavernas", Standing.Gray, "", 64, FocusModel.Hints(beast[1..], 6, true, Keys)));
            Card(cards, new("...", Standing.Ally, "", null, FocusModel.Hints(beast[1..], 6, false, Keys)));

            VBoxContainer lists = Parts.Column(10);
            all.AddChild(lists);
            List(lists, "Ilda, a sacerdotisa", FocusModel.Lines(priest, 6, Keys), 400);
            List(lists, "Lobo cinzento das montanhas geladas do extremo norte", FocusModel.Lines(beast, 4, Keys with { Interact = "" }), 400);
            List(lists, "lampião", new List<DeedLine>(), 400);

            VBoxContainer last = Parts.Column(10);
            all.AddChild(last);
            var many = Enumerable.Range(1, 24).Select(i => new Deed((ushort) i, Deed.Anywhere, i == 1 ? DeedKind.First : 0,
                i == 3 ? "Contar toda a história da fundação da cidade e das suas sete muralhas" : $"Ação número {i}")).ToArray();
            List(last, "Você", FocusModel.Lines(many, 0, Keys), 260);
            Tip(last, "adaga", "");
            Tip(last, "12.345 lingotes de ferro", "Peso: 1.234 pedras\nUse em uma forja para fazer aço");
            Tip(last, "Espada longa do capitão da guarda real, forjada em aço de Damasco",
                "Dano de 12 a 34, velocidade 45\n<basefont color=#FF0000>Força necessária: 95</basefont>\nMuito gasta\nEla pertenceu a três donos, e nenhum deles a perdeu em combate.");
        }

        private static void Card(Container to, FocusText text)
        {
            var card = new FocusCard { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            to.AddChild(card);
            card.Fill(text);
        }

        private void List(Container to, string name, IReadOnlyList<DeedLine> lines, float most)
        {
            var list = new DeedList(_ => { }) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            _lists.Add(list);
            to.AddChild(list);
            list.CustomMinimumSize = list.Fill(name, lines, "Não há nada a fazer com isso.", lines.Count > 0 ? new KeyHint[] { new("Enter", "fazer"), new("Esc", "fechar") } : new KeyHint[] { new("Esc", "fechar") }, new Vector2(460, most));
        }

        private static void Tip(Container to, string name, string lines)
        {
            var tip = new TipCard { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            to.AddChild(tip);
            tip.Fill(name, lines, 480);
        }
    }
}
