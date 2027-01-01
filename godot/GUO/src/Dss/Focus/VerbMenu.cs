// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Input;
using GUO.Input.Gamepad;
using GUO.Input.Touch;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Focus
{
    /// <summary>
    /// Everything that can be done with a thing, beside it. A deed is done with a click, with its number,
    /// or with the arrows and Enter. Escape, a press anywhere else, or a step puts the list away.
    /// </summary>
    internal sealed partial class VerbMenu : ShardPane
    {
        /// <summary>What is left free above and below a long list, in client pixels: the top bar, and as much below.</summary>
        private const int Free = 28;

        private static VerbMenu Menu => Front<VerbMenu>(_ => true);

        private readonly DeedList _list;
        private readonly uint _serial;
        private bool _byKey;
        private IReadOnlyList<Deed> _deeds;
        private List<DeedLine> _lines = new();
        private (float Left, float Top, float Right, float Bottom) _beside;
        private string _name = "";
        private bool _filled;
        private double _since;

        /// <summary>The deed the keyboard stands on, to stay on it when the shard changes the list.</summary>
        private ushort? _stood;

        private VerbMenu(uint serial, bool byKey)
        {
            (_serial, _byKey) = (serial, byKey);
            _list = new DeedList(line => Choose(line, WindowKeys.Pressing));
        }

        public static void Open(Entity thing, IReadOnlyList<Deed> deeds, bool byKey)
        {
            Shut();
            var menu = new VerbMenu(thing.Serial, byKey) { Name = "DssVerbMenu" };
            menu._beside = PlaceOf(thing);
            menu.Show(menu._list, Vector2I.One, new Compat.Point());
            menu.Fill(deeds);
        }

        /// <summary>The card, the list and the tips with things made up, for <c>tools/dss_ui</c>.</summary>
        public static ShardPane Sample() => FocusSample.Open();

        public static void Shut() => Menu?.Remove();

        /// <summary>Whether a list is open.</summary>
        public static bool IsUp => Menu != null;

        /// <summary>Whether the open list is about a thing.</summary>
        public static bool IsOf(uint serial) => Menu is { } menu && menu._serial == serial;

        /// <summary>Whether a list is open that the pointer is not in: no tip comes up then, for it would lie over the list.</summary>
        public static bool IsBesidePointer => Menu is { } menu && !menu.Bounds.HasPoint(Pointer);

        /// <summary>The shard said what can be done with a thing, maybe the one this list is about.</summary>
        public static void Answered(uint serial, IReadOnlyList<Deed> deeds)
        {
            if (Menu is { } menu && menu._serial == serial)
                menu.Fill(deeds);
        }

        /// <summary>Takes a key for the open list.</summary>
        public static bool Take(string key)
        {
            if (Menu is not { } menu)
                return false;
            if (key.Length == 4 && key.StartsWith("Key", StringComparison.Ordinal) && char.IsAsciiDigit(key[3]))
            {
                int number = key[3] == '0' ? 10 : key[3] - '0';
                if (number <= menu._lines.Count)
                    menu.Choose(menu._lines[number - 1], byKey: true);
                return true;
            }
            // Whoever opened it with the mouse may go on with the arrows.
            if (key is "Up" or "Down" && !WindowKeys.IsIn(menu))
            {
                menu._byKey = true;
                menu._filled = false;
                menu.Fill(menu._deeds);
                WindowKeys.Navigate();
                WindowKeys.Go(menu);
                return true;
            }
            switch (GameKeys.Map.ActionOf(key, Keyboard.Shift))
            {
                case KeyAction.Actions:
                    menu.Remove();
                    return true;
                case KeyAction.Up when WindowKeys.IsIn(menu):
                    return WindowKeys.Take("Up", echo: false);
                case KeyAction.Down when WindowKeys.IsIn(menu):
                    return WindowKeys.Take("Down", echo: false);
                // In a list the keyboard is in, this key is Enter's.
                case KeyAction.Interact when !WindowKeys.IsIn(menu):
                    return menu.Press(line => line.Deed.IsFirst);
                case KeyAction.Examine:
                    return menu.Press(line => line.Deed.IsLook);
                default:
                    return false;
            }
        }

        /// <summary>Does the deed a key stands for. The key is the list's even when there is none: it is not about what is in focus.</summary>
        private bool Press(Predicate<DeedLine> which)
        {
            int at = _lines.FindIndex(which);
            if (at >= 0)
                Choose(_lines[at], byKey: true);
            return true;
        }

        protected override IEnumerable<Control> Controls => _list.Controls;

        public override Control Start => _list.Rows.FirstOrDefault(row => !row.Disabled && row.Line.Deed.Id == _stood)
            ?? _list.Rows.FirstOrDefault(row => !row.Disabled);

        public override void Stood(Control on) => _stood = (on as DeedRow)?.Line.Deed.Id;

        protected override bool CanMove => false;

        protected override void CloseByPlayer() => Remove();

        protected override void PressedElsewhere() => Remove();

        protected override void Moved(Compat.Point at) { }

        public override void _Process(double delta)
        {
            base._Process(delta);
            if (Gone)
                return;
            // The list goes with the thing it is about.
            if (GUO.Client.Game.UO.World.Get(_serial) is not { IsDestroyed: false })
                Remove();
            else if (_deeds == null)
                WorldFocus.Ask(_serial);
            else if ((_since += delta) > 0.2)
                Fill(_deeds); // the thing may walk off, and be too far for a deed
        }

        /// <summary>What the list stands beside, in client pixels: the thing, or the pointer for one in a window.</summary>
        private static (float, float, float, float) PlaceOf(Entity thing)
        {
            if (thing is Item { OnGround: false })
                return (Mouse.Position.X - 8, Mouse.Position.Y - 8, Mouse.Position.X + 16, Mouse.Position.Y + 16);
            Vector2 foot = RadarView.Foot(thing) / GUO.Client.Game.DpiScale;
            return (foot.X - 34, foot.Y - 20, foot.X + 34, foot.Y + 24);
        }

        private void Fill(IReadOnlyList<Deed> deeds)
        {
            Entity thing = GUO.Client.Game.UO.World.Get(_serial);
            if (thing == null) { Remove(); return; }
            int distance = thing is Item { OnGround: false } ? 0 : thing.Distance;
            FocusKeys keys = GameKeys.On ? FocusView.Keys : default;
            // With the keyboard in it, E does what the ring is on.
            List<DeedLine> lines = FocusModel.Lines(deeds, distance, _byKey ? keys with { Interact = "" } : keys);
            string name = thing == GUO.Client.Game.UO.World.Player ? "Você" : FocusView.NameOf(thing);
            bool waited = _deeds == null;
            (_deeds, _since) = (deeds, 0);
            // Nothing jumps under the finger while the list is as it was.
            if (_filled && name == _name && waited == (deeds == null) && lines.SequenceEqual(_lines))
                return;
            bool others = !lines.Select(line => (line.Deed.Id, line.Ready)).SequenceEqual(_lines.Select(line => (line.Deed.Id, line.Ready)));
            (_filled, _name, _lines) = (true, name, lines);

            var foot = new List<KeyHint>();
            if (keys.Cancel is { Length: > 0 } leaves)
            {
                if (_byKey && lines.Count > 0)
                    foot.Add(new KeyHint("Enter", "fazer"));
                foot.Add(new KeyHint(leaves, "fechar"));
            }
            Vector2 screen = Screen;
            Vector2I size = _list.Fill(name, lines, deeds == null ? "Vendo o que dá para fazer..." : "Não há nada a fazer com isso.", foot,
                (screen - new Vector2(0, 2 * Free)) * ClientToArt);
            Resize(size);
            Vector2 seen = (Vector2) size / ClientToArt;
            (float x, float y) = TipModel.Beside(_beside, (seen.X, seen.Y), (screen.X, screen.Y - Free));
            MoveTo(new Compat.Point((int) x, (int) Math.Max(y, Free)));
            if (others && lines.Count > 0 && (_byKey || WindowKeys.IsIn(this)))
                WindowKeys.GoSoon(this);
        }

        private void Choose(DeedLine line, bool byKey)
        {
            if (!line.Ready)
            {
                // The list stays: there may be something else to do.
                GameActions.Print(GUO.Client.Game.UO.World, $"{line.Deed.Name}: agora não dá para fazer isso.");
                return;
            }
            Remove();
            WindowKeys.Leave();
            WorldFocus.Do(_serial, line.Deed, byKey);
        }
    }
}
