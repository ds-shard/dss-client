// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Configuration;
using GUO.Dss.ShardUi;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Input;
using GUO.Input.Touch;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// What the player holds with the pointer: an item, which the client keeps, or something of a window
    /// that is no item (a skill on its way to the bar of keys). A pane is told where it is let go
    /// (<see cref="ShardPane"/>); what nobody takes goes back to where it was.
    /// </summary>
    internal static class Hand
    {
        /// <summary>A skill, by its number in the shard's catalog.</summary>
        public const string Skill = "skill";

        /// <summary>A macro of the player's, by its name.</summary>
        public const string Macro = "macro";

        /// <summary>A key's action (<see cref="Keys.KeyAction"/>), by its number.</summary>
        public const string Action = "action";

        /// <summary>
        /// Something that is no item: a <see cref="Skill"/>, a <see cref="Macro"/> or an <see cref="Action"/>.
        /// An item is really picked up (<see cref="Take"/>); a pane that only wants to know which it is, as the
        /// bar of keys does, remembers it and says it was not to be had, and it goes back.
        /// </summary>
        internal sealed record Thing(string Kind, uint Id, string Name, Texture2D Icon = null);

        private static ItemHold Held => Client.Game?.UO?.GameCursor?.ItemHold;

        /// <summary>What is held that is no item, or null.</summary>
        public static Thing Carried { get; private set; }

        /// <summary>The item that is held, or 0.</summary>
        public static uint Item => Held is { Enabled: true, IsFixedPosition: false } held ? held.Serial : 0;

        public static bool Full => Carried != null || Item != 0;

        /// <summary>What the held item looks like.</summary>
        public static ItemLook Look => Held is { Enabled: true } held
            ? new ItemLook(held.Serial, held.DisplayedGraphic, held.Hue, held.IsPartialHue, held.Amount, held.ItemData.Name)
            : default;

        /// <summary>Whether the held item is one to wear.</summary>
        public static bool CanWear => Item != 0 && Held.ItemData.IsWearable;

        /// <summary>Picks up something that is no item.</summary>
        public static void Carry(Thing thing)
        {
            if (!Full)
                Carried = thing;
        }

        /// <summary>
        /// Picks up an item, the whole of a pile unless an amount is said. False when it cannot be: the
        /// player is dead, or it is locked down or too far.
        /// </summary>
        public static bool Take(uint serial, int amount = 0)
        {
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true } || Full || world.Items.Get(serial) is not { } item)
                return false;
            return GameActions.PickUp(world, serial, 0, 0, amount > 0 ? Math.Min(amount, (int) item.Amount) : item.Amount);
        }

        /// <summary>Puts the held item into a bag, wherever there is room in it.</summary>
        public static bool Into(uint bag)
        {
            if (Item == 0 || bag == 0)
                return false;
            GameActions.DropItem(Item, 0xFFFF, 0xFFFF, 0, bag);
            return Item == 0;
        }

        /// <summary>
        /// Puts the held item where the player let go of it in a bag: into the bag that lies there, onto the
        /// pile of the same thing, or else into the bag they look at.
        /// </summary>
        public static bool Onto(uint there, uint bag)
        {
            if (Item == 0)
                return false;
            Item under = Client.Game.UO.World.Items.Get(there);
            if (under != null && under.Serial != Item)
            {
                if (under.ItemData.IsContainer)
                    return Into(under);
                if (under.ItemData.IsStackable && under.Graphic == Held.Graphic && under.Hue == Held.Hue)
                {
                    GameActions.DropItem(Item, under.X, under.Y, 0, under);
                    return Item == 0;
                }
            }
            return Into(bag);
        }

        /// <summary>Puts the held item on.</summary>
        public static bool Wear()
        {
            if (!CanWear)
                return false;
            GameActions.Equip(Client.Game.UO.World);
            return Item == 0;
        }

        /// <summary>Gives the held item back to where it was taken from.</summary>
        public static void PutBack()
        {
            if (Item == 0)
                return;
            ItemHold held = Held;
            if (SerialHelper.IsMobile(held.Container))
                GameActions.Equip(Client.Game.UO.World, held.Container);
            else if (held.OnGround)
                GameActions.DropItem(held.Serial, held.X, held.Y, held.Z, 0xFFFF_FFFF);
            else if (held.Amount < held.TotalAmount)
                Into(held.Container); // the rest of the pile is there still, and it joins it
            else
                GameActions.DropItem(held.Serial, held.X, held.Y, 0, held.Container);
        }

        /// <summary>Lets go over the game itself, which knows what is there: the ground, a chest, a window of its own.</summary>
        public static void PutDownInTheWorld()
        {
            if (!Client.Game.Scene.OnMouseUp(MouseButtonType.Left))
                GUO.Game.Managers.UIManager.OnMouseButtonUp(MouseButtonType.Left);
        }

        /// <summary>Forgets what is held that is no item.</summary>
        public static void Empty() => Carried = null;
    }

    /// <summary>A control that stands for something of a window that is no item, as the line of a skill does.</summary>
    internal interface IHasThing
    {
        Hand.Thing Thing { get; }
    }

    /// <summary>
    /// Draws what is held over the panes. Over its own part of the screen the client draws an item itself.
    /// </summary>
    internal sealed partial class HandView : Control
    {
        private Texture2D _picture;
        private string _name;
        private Vector2 _at;

        public HandView() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Process(double delta)
        {
            Texture2D picture = Hand.Carried is { } thing ? thing.Icon
                : Hand.Item != 0 && ShardPane.PointerIsOver ? ItemArt.Of(Hand.Look) : null;
            // A skill and a macro have no picture: their name is what one sees go.
            string name = picture == null ? Hand.Carried?.Name : null;
            if (picture == _picture && name == _name && (picture == null && name == null || _at == ShardPane.Pointer))
                return;
            (_picture, _name, _at) = (picture, name, ShardPane.Pointer);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_name == null && _picture == null)
                return;
            float scale = Math.Max(0.5f, Client.Game?.DpiScale ?? 1f);
            if (_name != null)
            {
                Font font = UoTheme.Font;
                int letters = Math.Max(1, (int) MathF.Round(UoTheme.FontSize * scale));
                Vector2 wide = font.GetStringSize(_name, HorizontalAlignment.Left, -1, letters) + new Vector2(12, 4) * scale;
                var plate = new Rect2((_at - wide / 2f).Round(), wide.Round());
                DrawRect(plate, new Color("14100bF0"));
                DrawRect(plate, new Color("8a6a2c"), filled: false, width: scale);
                DrawString(font, plate.Position + new Vector2(6 * scale, 2 * scale + font.GetAscent(letters)), _name, HorizontalAlignment.Left, -1, letters, UoTheme.Gold);
            }
            if (_picture == null)
                return;
            Vector2 size = _picture.GetSize() * scale;
            DrawTextureRect(_picture, new Rect2((_at - size / 2f).Round(), size), false);
        }
    }
}
