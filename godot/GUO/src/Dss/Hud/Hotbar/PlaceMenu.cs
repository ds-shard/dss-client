// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// What can be done with one place of the bar of keys: use it, empty it, or give it one of the player's
    /// macros, which no page of the panel lists.
    /// </summary>
    internal sealed partial class PlaceMenu : ShardPane
    {
        private const int Wide = 300, Lines = 7;

        private readonly List<Control> _controls = new();

        /// <summary>A macro as the list has it.</summary>
        internal readonly record struct MacroLine(string Name, bool Speaks);

        public static bool IsOpen => Front<PlaceMenu>(_ => true) != null;

        public static void Shut() => Front<PlaceMenu>(_ => true)?.Remove();

        /// <summary>Opens over the bar. <paramref name="above"/> is the middle of the place and the top of the bar, in client pixels.</summary>
        public static void OpenFor(int at, Place place, string why, IReadOnlyList<MacroLine> macros, Vector2 above, Action use, Action empty, Action<string> give)
        {
            Shut();
            var menu = new PlaceMenu { Name = "DssPlaceMenu" };
            menu.Build(at, place, why, macros, above, use, empty, give);
            if (WindowKeys.Pressing)
                WindowKeys.GoSoon(menu);
        }

        protected override IEnumerable<Control> Controls => _controls;

        protected override void CloseByPlayer() => Remove();

        protected override void PressedElsewhere() => Remove();

        protected override void Moved(Compat.Point at) { }

        private T Own<T>(T control) where T : Control
        {
            _controls.Add(control);
            return control;
        }

        /// <summary>Words that go on in the next line. How wide they are has to be said: the window is as high as they need.</summary>
        private static Label Told(string text)
        {
            Label label = Parts.Prose(text);
            label.CustomMinimumSize = label.Size = new Vector2(Wide - 36, 0);
            return label;
        }

        private Action Then(Action does) => () =>
        {
            Remove();
            does();
        };

        private void Build(int at, Place place, string why, IReadOnlyList<MacroLine> macros, Vector2 above, Action use, Action empty, Action<string> give)
        {
            bool filled = place.Kind != PlaceKind.Empty;
            var card = new PanelContainer { Theme = UoTheme.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer body = Parts.Column(6);
            Label head = GameFont.Heading($"Lugar {HotbarModel.Cap(at)}: {(filled ? place.Name : "vazio")}");
            head.AddThemeColorOverride("font_color", UoTheme.Ink);
            head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            head.CustomMinimumSize = new Vector2(Wide - 36, 0);
            body.AddChild(head);
            if (filled)
            {
                if (why.Length > 0)
                    body.AddChild(Told(why));
                HBoxContainer row = Parts.Row(6);
                row.AddChild(Own(Parts.Press("Usar", Then(use), 90)));
                row.AddChild(Own(Parts.Press("Esvaziar", Then(empty), 90)));
                body.AddChild(row);
                body.AddChild(Told("Para mudar de lugar, arraste. Para esvaziar, arraste para fora da barra."));
            }
            else
            {
                body.AddChild(Told("Arraste para cá um item da Bolsa ou uma skill da página Skills. Pelo teclado, pare em cima dele e aperte "
                    + $"Shift+{HotbarModel.Cap(at)}."));
            }

            Label title = Parts.Heading(filled ? "Trocar por um macro seu" : "Um macro seu");
            title.AddThemeColorOverride("font_color", UoTheme.Ink);
            body.AddChild(title);
            if (macros.Count == 0)
            {
                body.AddChild(Told("Você ainda não tem macros. Eles são feitos na janela de opções de sempre."));
            }
            else
            {
                VBoxContainer list = Parts.Column(0);
                foreach (MacroLine macro in macros)
                {
                    ListRow line = Own(new ListRow(Then(() => give(macro.Name))));
                    line.Fill(new RowText(macro.Name, macro.Speaks ? "fala: não vai" : ""), faint: macro.Speaks);
                    list.AddChild(line);
                }
                ScrollContainer scroll = Parts.Scroll(list);
                scroll.CustomMinimumSize = new Vector2(0, Math.Min(macros.Count, Lines) * ListRow.Height);
                _controls.Insert(0, scroll.GetVScrollBar());
                var inside = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                foreach ((string side, int margin) in new[] { ("left", 6), ("right", 6), ("top", 2), ("bottom", 4) })
                    inside.AddThemeConstantOverride("margin_" + side, margin);
                inside.AddChild(scroll);
                body.AddChild(Parts.Sheet(inside));
            }
            card.AddChild(body);

            // On the screen first: the theme has to be there before the height is known.
            Show(card, Vector2I.One, new Compat.Point());
            card.Size = new Vector2(Wide, 0);
            var size = new Vector2I(Wide, (int) MathF.Ceiling(card.GetCombinedMinimumSize().Y));
            card.Size = size;
            Resize(size);
            Vector2 client = (Vector2) size / ClientToArt, free = (Screen - client).Max(Vector2.Zero);
            MoveTo(new Compat.Point((int) Math.Clamp(above.X - client.X / 2f, 0, free.X), (int) Math.Clamp(above.Y - client.Y - 4, 0, free.Y)));
        }
    }
}
