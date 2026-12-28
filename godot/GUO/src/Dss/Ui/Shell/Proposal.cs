// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// A look to choose, drawn and not yet played: the character and the party with the client's own
    /// figure, plain dark ground, room around things and one thing to do in gold. Only
    /// <c>tools/dss_ui/run.py cards --page desenho-personagem,desenho-grupo</c> opens it.
    /// </summary>
    internal sealed partial class Proposal : ShardPane
    {
        protected override IEnumerable<Control> Controls => Array.Empty<Control>();

        protected override void CloseByPlayer() => Remove();

        protected override void Moved(Compat.Point at) { }

        public static ShardPane Open(bool party, bool framed = false)
        {
            var pane = new Proposal { Name = "DssProposal" };
            Vector2I size = party ? new Vector2I(332, 468) : new Vector2I(532, 440);
            pane.Show(new Sheet(party, framed) { Size = size, Theme = UoTheme.Theme }, size, pane.Centred(size));
            return pane;
        }

        private sealed partial class Sheet : Control
        {
            private static readonly Color Ground = new("1d1814"), Well = new("292019"), Line = new("453729"), Edge = new("0b0907"),
                Ink = new("f0e7d3"), Quiet = new("ab9d86"), Gold = new("d8a748"), Dark = new("1d1408"),
                Red = new("b5382b"), Amber = new("c98f2c"), Blue = new("4a78c2"), Green = new("8fb35a"), Warn = new("e2765f");

            private readonly bool _party, _framed;
            private readonly CharacterModel _who = new();
            private readonly Texture2D _doll;
            private readonly FontVariation _serif;
            private readonly StyleBox _frame = UoTheme.Frame(UoTheme.DarkFrame);
            private readonly Font _sans = GameFont.Sans.Open(), _medium = GameFont.SansMedium.Open();

            public Sheet(bool party, bool framed)
            {
                _framed = framed;
                _party = party;
                MouseFilter = MouseFilterEnum.Ignore;
                _serif = new FontVariation { BaseFont = GameFont.Serif.Open(), VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = 600 } };
                _who.Sample();
                // The night robe would hide the armour under it.
                _doll = party ? null : Doll.Of(false, 0x83EA, _who.Equipped, EquipLayer.Robe);
            }

            public override void _Process(double delta) => QueueRedraw(); // pictures of items come a frame later

            public override void _Draw()
            {
                DrawRect(new Rect2(Vector2.Zero, Size), Edge);
                DrawRect(new Rect2(1, 1, Size.X - 2, Size.Y - 2), Gold.Darkened(0.45f));
                DrawRect(new Rect2(2, 2, Size.X - 4, Size.Y - 4), Ground);
                if (_framed)
                    DrawStyleBox(_frame, new Rect2(Vector2.Zero, Size));
                if (_party)
                    Party();
                else
                    Character();
            }

            private void Character()
            {
                float right = Size.X - 28;
                Say(_serif, 28, 44, "Aldric de Valença", Ink, 21);
                Say(_sans, 28, 60, "Guardião da Aurora Quebrada", Quiet, 11);
                Say(_sans, right, 41, "Esc", Quiet, 10, HorizontalAlignment.Right);
                Say(_medium, right - 26, 41, "Fechar", Ink, 12, HorizontalAlignment.Right);
                Tabs(28, 88, 0, "Corpo", "Números", "Efeitos  6");
                Say(_sans, right, 88, "Abrir mochila", Gold, 11, HorizontalAlignment.Right);

                // The person, and what they wear on both sides.
                const float top = 120;
                var well = new Rect2(72, top, 184, 248);
                DrawRect(well, Well);
                if (_doll != null)
                    DrawTexture(_doll, (well.Position + (well.Size - _doll.GetSize()) / 2).Round());
                else
                    Say(_sans, well.GetCenter().X, well.GetCenter().Y, "figura do Paper Doll", Quiet, 11, HorizontalAlignment.Center);
                EquipLayer[] left = { EquipLayer.Helmet, EquipLayer.Necklace, EquipLayer.Torso, EquipLayer.Arms, EquipLayer.Gloves, EquipLayer.Pants };
                EquipLayer[] other = { EquipLayer.Cloak, EquipLayer.Tunic, EquipLayer.Waist, EquipLayer.Shoes, EquipLayer.Ring, EquipLayer.Bracelet };
                for (int i = 0; i < 6; i++)
                {
                    Slot(28, top + i * 42, left[i]);
                    Slot(262, top + i * 42, other[i]);
                }
                Slot(72, top + 256, EquipLayer.OneHanded, true);
                Slot(114, top + 256, EquipLayer.TwoHanded);
                Slot(156, top + 256, EquipLayer.Earrings);
                Press(210, top + 263, 90, "Em guerra", false, Warn);

                const float x = 332;
                float w = right - x;
                Gauge(x, 132, w, "Vida", 94, 120, Red);
                Gauge(x, 164, w, "Fôlego", 78, 100, Amber);
                Gauge(x, 196, w, "Mana", 42, 80, Blue);
                string[] names = { "Força", "Destreza", "Intelig." }, values = { "100", "80", "45" };
                for (int i = 0; i < 3; i++)
                {
                    float at = x + i * 62;
                    Say(_serif, at, 252, values[i], Ink, 20);
                    Say(_sans, at, 268, names[i], Quiet, 10);
                    Mark(at + _serif.GetStringSize(values[i], fontSize: 20).X + 6, 245, i);
                }
                Pair(x, 300, w, "Dano", "15 a 21", Ink);
                Pair(x, 320, w, "Armadura", "64", Ink);
                Pair(x, 340, w, "Peso", "385 de 420", Warn);

                Say(_serif, x, 380, "Espada longa", Ink, 15);
                Press(x, 390, 84, "Usar", true);
                Press(x + 92, 390, 80, "Mais...", false);
            }

            private void Party()
            {
                float x = 28, right = Size.X - 28, w = right - x;
                Say(_serif, x, 44, "Grupo", Ink, 21);
                Say(_sans, right, 41, "Esc", Quiet, 10, HorizontalAlignment.Right);
                Say(_medium, right - 26, 41, "Fechar", Ink, 12, HorizontalAlignment.Right);
                (string Name, string State, Color Colour, int Hits, int Max, float Stamina, float Mana)[] all =
                {
                    ("Joana da Serra", "líder", Gold, 92, 100, 0.98f, 1), ("Sebastião Cristóvão", "", Quiet, 148, 160, 0.8f, 0.48f),
                    ("Íngrid", "veneno", Green, 28, 95, 0.44f, 0.71f), ("Tomás", "paralisia", Amber, 55, 110, 0.14f, 0),
                    ("Bárbara", "caída", Warn, 0, 85, 0, 0), ("Estêvão", "longe daqui", Quiet, -1, 1, 0, 0),
                };
                float y = 72;
                for (int i = 0; i < all.Length; i++)
                {
                    var one = all[i];
                    bool picked = i == 2;
                    if (picked)
                    {
                        DrawRect(new Rect2(14, y - 4, Size.X - 28, 74), Well);
                        DrawRect(new Rect2(14, y - 4, 2, 74), Gold);
                    }
                    Say(_serif, x, y + 14, one.Name, one.Hits > 0 ? Ink : Quiet, 14);
                    float after = x + _serif.GetStringSize(one.Name, fontSize: 14).X + 8;
                    Say(_sans, after, y + 13, one.State, one.Colour, 10);
                    if (one.Hits >= 0)
                    {
                        Say(_medium, right, y + 13, $"{one.Hits} / {one.Max}", one.Hits * 3 < one.Max ? Warn : Ink, 11, HorizontalAlignment.Right);
                        Bar(x, y + 21, w, 6, one.Hits / (float) one.Max, Red);
                        Bar(x, y + 29, w / 2 - 2, 2, one.Stamina, Amber);
                        Bar(x + w / 2 + 2, y + 29, w / 2 - 2, 2, one.Mana, Blue);
                    }
                    if (picked)
                    {
                        Press(x, y + 40, 72, "Falar", false);
                        Press(x + 80, y + 40, 100, "Ver no mapa", false);
                        Press(right - 72, y + 40, 72, "Tirar...", false);
                    }
                    y += picked ? 80 : i == 5 ? 26 : 42;
                }
                DrawRect(new Rect2(x, 352, w, 1), Line);
                DrawRect(new Rect2(x, 366, 12, 12), Gold);
                DrawPolyline(new Vector2[] { new(x + 2.5f, 372), new(x + 5, 375), new(x + 9.5f, 369) }, Dark, 1.5f);
                Say(_sans, x + 20, 376, "O grupo pode me saquear", Ink, 11);
                DrawRect(new Rect2(x, 390, w, 26), Edge);
                Say(_sans, x + 10, 407, "Mensagem para o grupo...", Quiet, 11);
                Press(x, 428, 112, "Chamar...", true);
                Say(_medium, right, 443, "Desfazer grupo...", Warn, 11, HorizontalAlignment.Right);
            }

            private void Say(Font font, float x, float y, string text, Color colour, int size, HorizontalAlignment side = HorizontalAlignment.Left)
            {
                float width = font.GetStringSize(text, fontSize: size).X;
                DrawString(font, new Vector2(side == HorizontalAlignment.Right ? x - width : side == HorizontalAlignment.Center ? x - width / 2 : x, y), text, fontSize: size, modulate: colour);
            }

            private void Tabs(float x, float y, int on, params string[] names)
            {
                DrawRect(new Rect2(28, y + 10, Size.X - 56, 1), Line);
                for (int i = 0; i < names.Length; i++)
                {
                    float width = _medium.GetStringSize(names[i], fontSize: 12).X;
                    Say(i == on ? _medium : _sans, x, y, names[i], i == on ? Ink : Quiet, 12);
                    if (i == on)
                        DrawRect(new Rect2(x, y + 9, width, 2), Gold);
                    x += width + 24;
                }
            }

            private void Slot(float x, float y, EquipLayer layer, bool picked = false)
            {
                var box = new Rect2(x, y, 38, 38);
                DrawRect(box, picked ? Gold : Well);
                if (picked)
                    DrawRect(box.Grow(-1), Well.Lightened(0.06f));
                if (!_who.Equipped.TryGetValue(layer, out EquipItem item) || ItemArt.Of(item.Look) is not { } art)
                    return;
                Vector2 size = art.GetSize() * Math.Min(1, Math.Min(34 / art.GetSize().X, 34 / art.GetSize().Y));
                DrawTextureRect(art, new Rect2((box.Position + (box.Size - size) / 2).Round(), size), false);
            }

            private void Gauge(float x, float y, float w, string name, int now, int most, Color colour)
            {
                Say(_sans, x, y, name, Quiet, 11);
                Say(_medium, x + w, y, $"{now} / {most}", Ink, 12, HorizontalAlignment.Right);
                Bar(x, y + 6, w, 6, now / (float) most, colour);
            }

            private void Bar(float x, float y, float w, float h, float far, Color colour)
            {
                DrawRect(new Rect2(x, y, w, h), Edge);
                if (far > 0)
                    DrawRect(new Rect2(x, y, MathF.Round(w * far), h), colour);
            }

            private void Pair(float x, float y, float w, string name, string value, Color colour)
            {
                Say(_sans, x, y, name, Quiet, 11);
                Say(_medium, x + w, y, value, colour, 12, HorizontalAlignment.Right);
            }

            /// <summary>Whether an attribute goes up, goes down or stays.</summary>
            private void Mark(float x, float y, int which)
            {
                if (which == 2)
                    DrawRect(new Rect2(x, y - 1, 7, 2), Quiet);
                else
                    for (int i = 0; i < 4; i++)
                        DrawRect(new Rect2(x + 3 - i, which == 0 ? y - 2 + i : y + 2 - i, 2 * i + 1, 1), which == 0 ? Green : Warn);
            }

            private void Press(float x, float y, float w, string text, bool first, Color? ink = null)
            {
                var box = new Rect2(x, y, w, 24);
                DrawRect(box, first ? Gold : Line);
                if (!first)
                    DrawRect(box.Grow(-1), Ground);
                Say(_medium, x + w / 2, y + 16, text, first ? Dark : ink ?? Ink, 11, HorizontalAlignment.Center);
            }
        }
    }
}
