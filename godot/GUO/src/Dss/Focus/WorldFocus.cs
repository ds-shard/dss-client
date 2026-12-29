// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Input;
using GUO.Input.Touch;
using GUO.IO;
using GUO.Network;
using GUO.Dss.Capabilities;
using GUO.Dss.Keys;
using GUO.Utility.Logging;

namespace GUO.Dss.Focus
{
    /// <summary>
    /// The one thing in the world the player is about to act on, and what can be done with it. It is
    /// what the mouse is over while the mouse moves, else what the player picked with Tab or a click,
    /// else the nearest thing within reach. <see cref="FocusView"/> marks it and writes its words, one
    /// key does the first deed, another lists them all (<see cref="VerbMenu"/>). On unless the player
    /// says no: <c>--no-focus-card</c> after <c>--</c>, or <c>DSS_FOCUS=0</c>.
    /// </summary>
    /// <remarks>
    /// The shard says what a thing is (its property list, <c>0xD6</c>) and what can be done with it
    /// (<see cref="ThingWire"/>), so a new deed needs no new client. With a shard that does not, there
    /// are the client's own few: use, attack, look.
    /// </remarks>
    internal sealed partial class WorldFocus : Node
    {
        /// <summary>How far Tab reaches, and how near a thing must be to show interaction on hover or proximity (1–3 tiles).</summary>
        private const int Around = 14, Beside = 3;

        /// <summary>
        /// How old an answer may be, in milliseconds: of the thing in focus, and of one the shard had
        /// nothing to say of.
        /// </summary>
        private const ulong Fresh = 1000, Stale = 10000;

        /// <summary>
        /// How long the shard may say nothing to a question, in milliseconds, before that is the answer:
        /// it may have no list for a thing that nothing can be done with.
        /// </summary>
        private const ulong Silence = 3000;

        /// <summary>How long a walk towards a thing may take, in milliseconds.</summary>
        private const ulong WalkFor = 12000;

        /// <summary>The numbers of the client's own deeds, for a shard that offers none.</summary>
        private const ushort Use = 1, Strike = 2, Look = 3;

        private sealed class Answer
        {
            public List<Deed> Deeds;
            public ulong Asked;

            /// <summary>When the question that is still open was first asked; 0 while none is.</summary>
            public ulong Open;
        }

        private static WorldFocus _current;
        private static readonly Dictionary<uint, Answer> Answers = new();
        private static readonly List<Entity> Near = new();
        private static uint _picked;
        private static Vector2 _mouse;
        private static bool _mouseLeads;
        private static ulong _looked, _refreshed;
        private static Errand _errand;
        private static uint _listened;
        private static List<Deed> _heard;

        /// <summary>A walk towards a thing for a deed, and where the thing was when the path was found.</summary>
        private sealed record Errand(uint Thing, Deed Deed, bool ByKey, ulong Until)
        {
            public int X, Y;
        }

        private FocusView _view;

        public static void Attach(Node parent)
        {
            string environment = System.Environment.GetEnvironmentVariable("DSS_FOCUS");
            if (PlayerOption.Read(OS.GetCmdlineUserArgs(), "focus-card", environment, byDefault: !TouchInput.Enabled))
                parent.AddChild(new WorldFocus { Name = "DssFocus" });
        }

        public static bool On => _current != null;

        private static World World => GUO.Client.Game?.UO?.World is { InGame: true, Player: not null } world ? world : null;

        private static ulong Now => Godot.Time.GetTicksMsec();

        /// <summary>What the player is about to act on, or null.</summary>
        public static Entity Thing { get; private set; }

        /// <summary>Whether the card is about a thing now, so the client's own tooltip need not be.</summary>
        public static bool Describes(object thing) => On && thing != null && thing == Thing;

        /// <summary>Whether the player chose it, rather than stand beside it.</summary>
        public static bool Chosen { get; private set; }

        public override void _Ready()
        {
            _current = this;
            AddChild(_view = new FocusView { Name = "DssFocusView" });
        }

        public override void _ExitTree()
        {
            if (_current == this)
                _current = null;
        }

        public override void _Process(double delta)
        {
            World world = World;
            if (world == null)
            {
                if (Thing != null || Answers.Count > 0)
                    Forget();
                _view.Hide();
                return;
            }

            if (Now - _looked > 120)
            {
                _looked = Now;
                LookAround(world);
            }
            Thing = Find(world);
            Walk(world);
            if (Thing != null)
                Refresh(world, Thing);
            _view.Show(world, Thing);
        }

        private static void Forget()
        {
            Thing = null;
            Chosen = false;
            _picked = 0;
            _errand = null;
            _mouseLeads = false;
            Near.Clear();
            Answers.Clear();
            VerbMenu.Shut();
        }

        // --- which thing -------------------------------------------------------------------------

        /// <summary>What there is around the player, the nearest first.</summary>
        private static void LookAround(World world)
        {
            Near.Clear();
            foreach (Mobile mobile in world.Mobiles.Values)
                if (mobile != world.Player && !mobile.IsDestroyed && mobile.Distance <= Around && !Sight.SightFades.Lost(mobile.Serial))
                    Near.Add(mobile);
            foreach (Item item in world.Items.Values)
                if (item is { IsDestroyed: false, OnGround: true, IsMulti: false } && item.Distance <= Around && Interesting(item))
                    Near.Add(item);
            Near.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Serial.CompareTo(b.Serial));
        }

        /// <summary>
        /// Whether a thing on the ground is one to act on. The shard says so when it is asked, once the
        /// player is near; until then, and on a shard that does not, whatever is not fixed to the ground.
        /// A lamp that is only there to be looked at takes no place among them: the mouse points at it.
        /// </summary>
        private static bool Interesting(Item item)
        {
            if (FromShard && Answers.TryGetValue(item.Serial, out Answer answer) && answer.Deeds != null)
            {
                bool some = answer.Deeds.Exists(deed => !deed.IsLook);
                if (!some && item.Distance <= 2 * Beside && Now - answer.Asked > Stale)
                    Ask(item.Serial);
                return some;
            }
            if (FromShard && item.Distance <= 2 * Beside)
                Ask(item.Serial);
            return item.IsCorpse || item.ItemData.IsDoor || item.ItemData.IsContainer || !item.IsLocked;
        }

        private static Entity Find(World world)
        {
            Entity under = UnderMouse(world);
            Entity picked = _picked == 0 ? null : world.Get(_picked);
            if (picked is not { IsDestroyed: false } || picked.Distance > world.ClientViewRange || picked is Item { OnGround: false })
            {
                picked = null;
                _picked = 0;
            }
            Chosen = under != null || picked != null;
            return under ?? picked ?? Nearest(world);
        }

        /// <summary>The keyboard put the pointer on something in a window: that was not the mouse.</summary>
        public static void PointerWasPut()
        {
            _mouse = new Vector2(Mouse.Position.X, Mouse.Position.Y);
            _mouseLeads = false;
        }

        /// <summary>What the mouse is over, until the player walks or picks by key.</summary>
        private static Entity UnderMouse(World world)
        {
            var at = new Vector2(Mouse.Position.X, Mouse.Position.Y);
            if (at != _mouse)
            {
                _mouse = at;
                _mouseLeads = true;
            }
            if (!_mouseLeads || !UIManager.IsMouseOverWorld)
                return null;
            Entity over = SelectedObject.Object switch
            {
                Entity entity => entity,
                TextObject { Owner: Entity speaker } => speaker,
                _ => null,
            };
            return over is { IsDestroyed: false }
                && over != world.Player
                && over.Distance <= Beside
                && (over is Mobile || over is Item item && !IsScenery(item)) ? over : null;
        }

        /// <summary>A thing the shard was asked about and offers nothing for.</summary>
        private static bool IsScenery(Item item) =>
            FromShard && Answers.TryGetValue(item.Serial, out Answer answer) && answer.Deeds is { Count: 0 };

        /// <summary>The nearest thing within reach; of two as near, the one the player faces.</summary>
        private static Entity Nearest(World world)
        {
            Entity best = null;
            int least = int.MaxValue;
            foreach (Entity thing in Near)
            {
                if (thing.IsDestroyed || thing.Distance > Beside)
                    continue;
                // One's own animals are always near: they come into focus only when picked.
                if (thing is Mobile { IsRenamable: true })
                    continue;
                int turned = Turned(world.Player, thing);
                int far = thing.Distance * 10 + turned + (thing is Mobile ? 0 : 2);
                if (far < least)
                    (best, least) = (thing, far);
            }
            return best;
        }

        /// <summary>How many eighths of a turn the player looks away from a thing: 0 to 4.</summary>
        private static int Turned(PlayerMobile player, Entity thing)
        {
            if (thing.X == player.X && thing.Y == player.Y)
                return 0;
            int towards = (int) DirectionHelper.GetDirectionAB(player.X, player.Y, thing.X, thing.Y) & 7;
            int apart = Math.Abs(((int) player.Direction & 7) - towards);
            return Math.Min(apart, 8 - apart);
        }

        // --- what the shard says of it --------------------------------------------------------------

        private static bool FromShard => CapabilityHandshake.Has(Capability.MenuText);

        /// <summary>
        /// Whether a line of a property list is the shard's own words and none of the client's: it sends them
        /// under one number, whose text is all argument (dss RFC-0010 §3). Those are shown as they came.
        /// </summary>
        public static bool IsInShardWords(int cliloc) => cliloc == 1042971 && FromShard;

        /// <summary>Asks what can be done with a thing, at most once a second.</summary>
        public static void Ask(uint serial)
        {
            if (!Answers.TryGetValue(serial, out Answer answer))
                Answers[serial] = answer = new Answer();
            else if (Now - answer.Asked < Fresh)
                return;
            else if (answer.Open != 0 && Now - answer.Open > Silence)
            {
                // Nothing came: ask on, and take it for nothing meanwhile.
                answer.Deeds = new List<Deed>();
                VerbMenu.Answered(serial, answer.Deeds);
            }
            answer.Asked = Now;
            if (answer.Open == 0)
                answer.Open = Now;
            NetClient.Socket.Send(ThingWire.AskAbout(serial));
        }

        /// <summary>Asks again for the thing in focus now and then: a wound, a price or a deed can change.</summary>
        private static void Refresh(World world, Entity thing)
        {
            bool known = world.OPL.Contains(thing.Serial);
            if (known && Now - _refreshed > Fresh)
            {
                _refreshed = Now;
                PacketHandlers.AddMegaClilocRequest(thing.Serial);
            }
            if (FromShard)
                Ask(thing.Serial);
        }

        /// <summary>The shard's answer, from the hook in <c>PacketHandlers</c>.</summary>
        public static void OnDeeds(ref StackDataReader p)
        {
            List<Deed> deeds = ThingWire.Read(ref p, out uint serial);
            if (!FromShard || deeds == null)
            {
                Log.Warn("Ignored what can be done with a thing: malformed, or never asked for");
                return;
            }
            // On top, so that F and then Enter is E, and never something that costs.
            int first = deeds.FindIndex(deed => deed.IsFirst);
            if (first > 0)
            {
                Deed top = deeds[first];
                deeds.RemoveAt(first);
                deeds.Insert(0, top);
            }
            bool toAgent = serial == _listened;
            if (toAgent)
                _heard = deeds;
            if (!Answers.TryGetValue(serial, out Answer answer))
            {
                // The game's own click asked, with the thing in focus left out.
                if (!On && !toAgent && deeds.Count > 0 && World?.Get(serial) is { } thing)
                    VerbMenu.Open(thing, deeds, byKey: false);
                return;
            }
            answer.Deeds = deeds;
            answer.Open = 0;
            VerbMenu.Answered(serial, deeds);
        }

        /// <summary>
        /// The agent's <c>contextmenu</c> asked about this thing itself: its answer is kept for
        /// <see cref="Heard"/> and opens no list. 0 ends it.
        /// </summary>
        public static void Listen(uint serial) => (_listened, _heard) = (serial, null);

        /// <summary>What the shard answered the agent; null while nothing came.</summary>
        public static IReadOnlyList<Deed> Heard => _heard;

        /// <summary>What can be done with a thing; null while the shard was not heard yet.</summary>
        public static IReadOnlyList<Deed> DeedsOf(Entity thing)
        {
            if (FromShard)
                return Answers.TryGetValue(thing.Serial, out Answer answer) ? answer.Deeds : null;
            var own = new List<Deed>();
            bool war = World?.Player.InWarMode ?? false;
            if (thing is Mobile)
                own.Add(new Deed(Strike, Deed.Anywhere, war ? DeedKind.First | DeedKind.Hostile : DeedKind.Hostile, "Atacar"));
            own.Add(new Deed(Use, Beside, war && thing is Mobile ? DeedKind.None : DeedKind.First, thing is Item { IsCorpse: true } ? "Abrir" : "Usar"));
            own.Add(new Deed(Look, Deed.Anywhere, DeedKind.Look, "Olhar"));
            return own;
        }

        // --- what the player does ----------------------------------------------------------------------

        /// <summary>Goes to the next thing around, or the one before it, from the nearest to the farthest.</summary>
        public static bool Step(int by)
        {
            if (!On || World is not { } world)
                return false;
            LookAround(world);
            if (Near.Count == 0)
                return true;
            int at = Thing == null ? -1 : Near.IndexOf(Thing);
            // The nearest thing comes into focus by itself: the first press only takes hold of it.
            int next = at < 0 ? (by > 0 ? 0 : Near.Count - 1) : _picked == 0 ? at : (at + by + Near.Count) % Near.Count;
            Pick(Near[next].Serial);
            return true;
        }

        private static void Pick(uint serial)
        {
            _picked = serial;
            _mouseLeads = false;
        }

        /// <summary>Lets go of what was picked. The nearest thing comes back into focus.</summary>
        public static void Clear()
        {
            _picked = 0;
            _errand = null;
        }

        /// <summary>The player walks by hand: a walk towards a thing ends.</summary>
        public static void Walked()
        {
            WindowKeys.Leave();
            VerbMenu.Shut();
            _mouseLeads = false;
            if (_errand == null)
                return;
            _errand = null;
            World?.Player.Pathfinder.StopAutoWalk();
        }

        // Each of the keys below is the game's when there is no focus.

        /// <summary>Does the first deed with the thing in focus, or gives it to a target cursor.</summary>
        public static bool Interact()
        {
            if (!On)
                return false;
            if (World is not { } world || Thing is not { } thing)
                return true;
            if (world.TargetManager.IsTargeting)
            {
                world.TargetManager.Target(thing.Serial);
                return true;
            }
            if (DeedsOf(thing) is not { Count: > 0 } deeds)
                GameActions.DoubleClick(world, thing.Serial);
            else if (First(deeds) is { } first)
                Do(thing.Serial, first, byKey: true);
            else
                ActionsOf(thing.Serial, byKey: true);
            return true;
        }

        /// <summary>
        /// The deed one key does. Null when the shard names none: which of the others spends or harms is
        /// not for the client to guess, so the player picks.
        /// </summary>
        public static Deed? First(IReadOnlyList<Deed> deeds)
        {
            foreach (Deed deed in deeds)
                if (deed.IsFirst)
                    return deed;
            return null;
        }

        /// <summary>Lists what can be done with the thing in focus; with nothing around, with oneself.</summary>
        public static bool Actions()
        {
            if (On && World is { } world && (Thing != null || FromShard))
                ActionsOf((Thing ?? world.Player).Serial, byKey: true);
            return On;
        }

        /// <summary>Lists what can be done with a thing, one in a window too.</summary>
        public static void ActionsOf(uint serial, bool byKey)
        {
            if (World?.Get(serial) is not { } thing)
                return;
            if (thing is not Item { OnGround: false } && thing != World.Player)
                Pick(serial);
            if (FromShard)
                Ask(serial);
            VerbMenu.Open(thing, DeedsOf(thing), byKey);
        }

        /// <summary>
        /// A click on a thing, from the hook in <c>GameActions.OpenPopupMenu</c>: it comes into focus and
        /// says what can be done with it. False when this is off, and on a shard that has only the classic
        /// menu for it.
        /// </summary>
        public static bool Clicked(uint serial)
        {
            if (!On || !FromShard || World == null)
                return false;
            ActionsOf(serial, byKey: false);
            return true;
        }

        /// <summary>Looks at the thing in focus as closely as the shard lets one.</summary>
        public static bool Examine()
        {
            if (!On)
                return false;
            if (World is not { } world || Thing is not { } thing)
                return true;
            foreach (Deed deed in DeedsOf(thing) ?? Array.Empty<Deed>())
                if (deed.IsLook)
                {
                    Do(thing.Serial, deed, byKey: true);
                    return true;
                }
            GameActions.SingleClick(world, thing.Serial);
            return true;
        }

        /// <summary>Attacks who is in focus, else the nearest who may be attacked without a crime.</summary>
        public static bool Attack()
        {
            if (!On)
                return false;
            if (World is not { } world)
                return true;
            Mobile foe = Chosen ? Thing as Mobile : null;
            foe ??= Near.OfType<Mobile>().FirstOrDefault(Fair);
            if (foe == null)
            {
                GameActions.Print(world, "Ninguém por perto para atacar.");
                return true;
            }
            Pick(foe.Serial);
            // Nobody strikes with their weapon lowered.
            if (!world.Player.InWarMode)
                GameActions.RequestWarMode(world.Player, true);
            GameActions.Attack(world, foe.Serial);
            return true;
        }

        /// <summary>Whether an attack on somebody is no crime.</summary>
        public static bool Fair(Mobile mobile) => !mobile.IsRenamable && !mobile.IsDead
            && mobile.NotorietyFlag is NotorietyFlag.Gray or NotorietyFlag.Criminal or NotorietyFlag.Enemy or NotorietyFlag.Murderer;

        /// <summary>Does a deed, after a walk up to the thing when it is farther than the deed reaches.</summary>
        public static void Do(uint serial, Deed deed, bool byKey)
        {
            if (World is not { } world || world.Get(serial) is not { } thing)
                return;
            _errand = null;
            bool atHand = thing is Item { OnGround: false } || deed.Reach == Deed.Anywhere || thing.Distance <= deed.Reach;
            if (!deed.CanDo(atHand ? 0 : thing.Distance))
            {
                GameActions.Print(world, "Agora não dá para fazer isso.");
                return;
            }
            if (atHand || !On)
            {
                Finish(world, thing, deed, byKey);
                return;
            }
            var errand = new Errand(serial, deed, byKey, Now + WalkFor);
            if (GoTo(world, thing, errand))
                _errand = errand;
            else
                GameActions.Print(world, "Não há caminho até lá.");
        }

        private static bool GoTo(World world, Entity thing, Errand errand)
        {
            (errand.X, errand.Y) = (thing.X, thing.Y);
            return world.Player.Pathfinder.WalkTo(thing.X, thing.Y, thing.Z, errand.Deed.Reach);
        }

        /// <summary>Once a frame: does what the player walked up to a thing for.</summary>
        private static void Walk(World world)
        {
            if (_errand is not { } errand)
                return;
            Entity thing = world.Get(errand.Thing);
            if (thing is not { IsDestroyed: false } || Now > errand.Until)
            {
                _errand = null;
                return;
            }
            if (thing.Distance <= errand.Deed.Reach)
            {
                _errand = null;
                world.Player.Pathfinder.StopAutoWalk();
                Finish(world, thing, errand.Deed, errand.ByKey);
                return;
            }
            if (world.Player.Pathfinder.AutoWalking)
                return;
            // The walk is over, though the shard may still have its last steps to confirm: only then does
            // it let the deed be done.
            world.Player.GetEndPosition(out int x, out int y, out _, out _);
            int Off(int toX, int toY) => Math.Max(Math.Abs(x - toX), Math.Abs(y - toY));
            if (Off(thing.X, thing.Y) <= errand.Deed.Reach)
                return;
            // It got where the thing was, and the thing moved on: follow it. Else the player stopped it,
            // or the way was shut, and that is the end of it.
            bool moved = thing.X != errand.X || thing.Y != errand.Y;
            if (Off(errand.X, errand.Y) > Math.Max(1, (int) errand.Deed.Reach) || !moved || !GoTo(world, thing, errand))
                _errand = null;
        }

        private static void Finish(World world, Entity thing, Deed deed, bool byKey)
        {
            if (byKey)
                WindowKeys.Expect();
            if (FromShard)
            {
                NetClient.Socket.Send(ThingWire.DoIt(thing.Serial, deed.Id));
                return;
            }
            switch (deed.Id)
            {
                case Strike:
                    GameActions.Attack(world, thing.Serial);
                    break;
                case Look:
                    GameActions.SingleClick(world, thing.Serial);
                    break;
                default:
                    if (!GameActions.OpenCorpse(world, thing.Serial))
                        GameActions.DoubleClick(world, thing.Serial);
                    break;
            }
        }
    }
}
