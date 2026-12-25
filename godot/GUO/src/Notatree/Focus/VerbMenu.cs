// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Input;
using GUO.Input.Gamepad;
using GUO.Input.Touch;
using GUO.Notatree.Keys;
using GUO.Notatree.ShardUi;

namespace GUO.Notatree.Focus
{
    /// <summary>
    /// Everything that can be done with a thing, beside it. A deed is done with a click, with its number,
    /// or with the arrows and Enter. A press anywhere else, or a step, puts the list away.
    /// </summary>
    internal sealed partial class VerbMenu : ShardPane
    {
        private const int Width = 150;

        private static VerbMenu Menu => Front<VerbMenu>(_ => true);

        private readonly List<Control> _buttons = new();
        private readonly PanelContainer _card = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        private VBoxContainer _rows;
        private IReadOnlyList<Deed> _deeds;
        private uint _serial;
        private bool _byKey;

        public static void Open(Entity thing, IReadOnlyList<Deed> deeds, bool byKey)
        {
            Shut();
            new VerbMenu { Name = "NotatreeVerbMenu", _serial = thing.Serial, _byKey = byKey }.Build(thing, deeds);
        }

        public static void Shut() => Menu?.Remove();

        /// <summary>Once a frame: the list goes with the thing it is about.</summary>
        public static void Tend(World world)
        {
            if (Menu is { } menu && world.Get(menu._serial) is not { IsDestroyed: false })
                menu.Remove();
            else if (Menu is { _deeds: null } waiting)
                WorldFocus.Ask(waiting._serial);
        }

        /// <summary>The shard said what can be done with a thing, maybe the one this list is about.</summary>
        public static void Answered(uint serial, IReadOnlyList<Deed> deeds)
        {
            if (Menu is not { } menu || menu._serial != serial)
                return;
            if (deeds.Count == 0)
                menu.Remove();
            // Nothing jumps under the finger while the list is as it was.
            else if (menu._deeds == null || !Same(menu._deeds, deeds))
                menu.Fill(deeds);
        }

        private static bool Same(IReadOnlyList<Deed> a, IReadOnlyList<Deed> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        /// <summary>Takes a key for the open list.</summary>
        public static bool Take(string key)
        {
            if (Menu is not { } menu)
                return false;
            if (key.Length == 4 && key.StartsWith("Key", StringComparison.Ordinal) && char.IsAsciiDigit(key[3]))
            {
                int number = key[3] == '0' ? 10 : key[3] - '0';
                if (menu._deeds != null && number <= menu._deeds.Count)
                    menu.Choose(menu._deeds[number - 1], byKey: true);
                return true;
            }
            switch (GameKeys.Map.ActionOf(key, Keyboard.Shift))
            {
                case KeyAction.Actions:
                    menu.Remove();
                    return true;
                case KeyAction.Up when menu._byKey:
                    return WindowKeys.Take("Up", echo: false);
                case KeyAction.Down when menu._byKey:
                    return WindowKeys.Take("Down", echo: false);
                default:
                    return false;
            }
        }

        protected override IEnumerable<Control> Controls => _buttons;

        protected override bool CanMove => false;

        protected override void CloseByPlayer() => Remove();

        protected override void PressedElsewhere() => Remove();

        protected override void Moved(Compat.Point at) { }

        private void Build(Entity thing, IReadOnlyList<Deed> deeds)
        {
            _card.Theme = UoTheme.Theme;
            _rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            _rows.AddThemeConstantOverride("separation", 2);
            _card.AddChild(_rows);

            Vector2 at = thing is Item { OnGround: false }
                ? new Vector2(Mouse.Position.X + 16, Mouse.Position.Y)
                : RadarView.Foot(thing) / GUO.Client.Game.DpiScale + new Vector2(34, -20);
            Show(_card, Vector2I.One, new Compat.Point((int) at.X, (int) at.Y));
            Fill(deeds);
        }

        private void Fill(IReadOnlyList<Deed> deeds)
        {
            _deeds = deeds;
            _buttons.Clear();
            foreach (Node old in _rows.GetChildren())
            {
                _rows.RemoveChild(old);
                old.QueueFree();
            }
            int distance = GUO.Client.Game.UO.World.Get(_serial) is { } thing and not Item { OnGround: false } ? thing.Distance : 0;
            if (deeds == null)
                _rows.AddChild(UoTheme.Label("...", UoTheme.Muted));
            for (int i = 0; i < (deeds?.Count ?? 0); i++)
            {
                Deed deed = deeds[i];
                Button button = UoTheme.Button(i < 10 ? $"{(i + 1) % 10}  {deed.Name}" : deed.Name, Width);
                button.Alignment = HorizontalAlignment.Left;
                button.FocusMode = Control.FocusModeEnum.None;
                if (deed.IsHostile)
                    button.AddThemeColorOverride("font_color", UoTheme.Danger);
                button.Disabled = !deed.CanDo(distance);
                button.Pressed += () => Choose(deed, WindowKeys.Pressing);
                _rows.AddChild(button);
                _buttons.Add(button);
            }
            var size = (Vector2I) _card.GetCombinedMinimumSize().Ceil();
            _card.Size = size;
            Resize(size);
            if (_byKey && deeds != null)
                WindowKeys.Go(this);
        }

        private void Choose(Deed deed, bool byKey)
        {
            Remove();
            WindowKeys.Leave();
            WorldFocus.Do(_serial, deed, byKey);
        }
    }
}
