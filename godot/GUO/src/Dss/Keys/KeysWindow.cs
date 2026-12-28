// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// What every key does, and the place to change it: a press on a key asks for another, and the next
    /// one the player presses takes its place.
    /// </summary>
    internal sealed partial class KeysWindow : ShardPane
    {
        private const int KeyWidth = 74, NameWidth = 210;

        private static KeysWindow Window => Front<KeysWindow>(_ => true);

        private readonly List<Control> _controls = new();
        private readonly SortedDictionary<KeyAction, Button> _caps = new();
        private Label _says;
        private KeyAction _asks;

        public static void Toggle()
        {
            if (Window is { } open)
            {
                open.Remove();
                return;
            }
            WindowKeys.Expect();
            new KeysWindow { Name = "DssKeysWindow" }.Build();
        }

        public static void Shut() => Window?.Remove();

        /// <summary>Takes the key the player gives to the action they picked.</summary>
        public static bool Take(string key, bool shift, bool echo)
        {
            if (GUO.Dss.Ui.OptionsPage.TakeKey(key, shift, echo))
                return true;
            if (Window is not { _asks: not KeyAction.None } open)
                return false;
            // A press on its way to Shift+something is not the answer yet, nor is the one that asked.
            if (echo || key is "Shift" or "Ctrl" or "Alt" or "Meta")
                return true;
            string name = KeyMap.Defaults.First(e => e.Action == open._asks).Name;
            string given = shift ? "Shift+" + key : key;
            open.Say(GameKeys.Give(open._asks, given) ? $"{name}: {KeyMap.Shown(given)}."
                : $"{KeyMap.Shown(given)} é a única tecla de outra ação, e não pode sair dela.");
            open._asks = KeyAction.None;
            open.Fill();
            return true;
        }

        protected override IEnumerable<Control> Controls => _controls;

        /// <summary>Escape first lets go of the action that waits for a key.</summary>
        protected override void CloseByPlayer()
        {
            if (_asks == KeyAction.None)
            {
                Remove();
                return;
            }
            _asks = KeyAction.None;
            Say("Nada mudou.");
            Fill();
        }

        protected override void Moved(Compat.Point at) { }

        private void Build()
        {
            var card = new PanelContainer { Theme = Guise.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
            var body = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            body.AddThemeConstantOverride("separation", 5);
            body.AddChild(GameFont.Name("Teclas"));
            body.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            var columns = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            columns.AddThemeConstantOverride("separation", 24);
            body.AddChild(columns);
            VBoxContainer left = Column(columns), right = Column(columns);
            foreach (IGrouping<string, KeyMap.Entry> group in KeyMap.Defaults.GroupBy(e => e.Group))
            {
                // What opens windows is as long as the two other groups together.
                VBoxContainer column = group.Any(e => e.Action == KeyAction.Talk) ? right : left;
                column.AddChild(GameFont.Heading(group.Key));
                foreach (KeyMap.Entry entry in group)
                    column.AddChild(Line(entry));
            }
            left.AddChild(GameFont.Heading("Dentro de uma janela"));
            foreach ((string what, string key) in new[]
                { ("Escolher", "Setas"), ("Clicar ou usar", "Enter"), ("Rolar", "PgUp PgDn"), ("Correr", "Shift") })
                left.AddChild(Fixed(what, key));

            body.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
            body.AddChild(_says = UoTheme.Label("Escolha uma tecla para trocá-la.", UoTheme.Muted));
            var foot = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            foot.AddThemeConstantOverride("separation", 12);
            foot.AddChild(Pressed("Voltar ao começo", 0, () =>
            {
                GameKeys.Restore();
                Say("As teclas voltaram a ser as do começo.");
                Fill();
            }));
            foot.AddChild(Pressed("Fechar", 0, Remove));
            body.AddChild(foot);
            card.AddChild(body);
            Fill();

            var size = (Vector2I) card.GetCombinedMinimumSize().Ceil();
            Show(card, size, Centred(size));
            size = (Vector2I) card.GetCombinedMinimumSize().Ceil();
            Resize(size);
            MoveTo(Centred(size));
        }

        private static VBoxContainer Column(Node holder)
        {
            var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 3);
            holder.AddChild(column);
            return column;
        }

        private HBoxContainer Line(KeyMap.Entry entry)
        {
            HBoxContainer line = Named(entry.Name);
            line.AddChild(_caps[entry.Action] = Pressed("", KeyWidth, () =>
            {
                _asks = entry.Action;
                Say($"{entry.Name}: aperte a tecla nova, ou Esc para deixar como está.");
                Fill();
            }));
            return line;
        }

        private static HBoxContainer Fixed(string what, string key)
        {
            HBoxContainer line = Named(what);
            Label cap = UoTheme.Label(key, UoTheme.Muted);
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cap.CustomMinimumSize = new Vector2(KeyWidth, UoTheme.ButtonHeight);
            line.AddChild(cap);
            return line;
        }

        private static HBoxContainer Named(string name)
        {
            var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            Label label = UoTheme.Label(name, UoTheme.Ink);
            label.CustomMinimumSize = new Vector2(NameWidth, UoTheme.ButtonHeight);
            line.AddChild(label);
            return line;
        }

        private Button Pressed(string text, float width, Action does)
        {
            Button button = UoTheme.Button(text, width);
            button.FocusMode = Control.FocusModeEnum.None;
            button.Pressed += does;
            _controls.Add(button);
            return button;
        }

        private void Fill()
        {
            foreach ((KeyAction action, Button cap) in _caps)
                cap.Text = action == _asks ? "..." : string.Join(" ", GameKeys.Map.KeysOf(action).Take(2).Select(KeyMap.Shown));
        }

        private void Say(string words) => _says.Text = words;
    }
}
