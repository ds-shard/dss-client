// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Godot;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;
using GUO.IO;
using GUO.Network;
using GUO.Dss.Capabilities;
using GUO.Utility.Logging;

namespace GUO.Dss.Skills
{
    /// <summary>
    /// The skills of the character in the world, as the shard tells them (dss RFC-0046): asks for
    /// them when the character comes in, keeps them in <see cref="Book"/> and tells the player what practice
    /// did. On unless the player says no: <c>--no-skills</c> after <c>--</c>, or <c>DSS_SKILLS=0</c>.
    /// </summary>
    /// <remarks>
    /// When it is off the client does not announce <c>skills_ext</c>, and the shard sends the classic list
    /// that the client's own window shows. So it is on a touch screen, whose events do not reach
    /// <see cref="SkillsWindow"/>.
    /// </remarks>
    internal sealed partial class SkillSheet : Node
    {
        private const ushort Hue = 0x0058;

        private static bool? _enabled;
        private static bool _asked, _changed;

        /// <summary>Whether to announce the bit. Read once, at the first connection.</summary>
        public static bool Enabled => _enabled ??= !TouchInput.Enabled && PlayerOption.Read(
            OS.GetCmdlineUserArgs(), "skills", System.Environment.GetEnvironmentVariable("DSS_SKILLS"), byDefault: true);

        /// <summary>Whether the shard tells this client its own skills, in place of the classic ones.</summary>
        public static bool On => CapabilityHandshake.Has(Capability.SkillsExt);

        public static SkillBook Book { get; } = new();

        /// <summary>Whether there is something to show yet.</summary>
        public static bool Ready => Book.Hash != 0 && Book.HasStates;

        public static void Attach(Node parent) => parent.AddChild(new SkillSheet { Name = "DssSkillSheet" });

        public override void _Process(double delta)
        {
            bool playing = On && GUO.Client.Game?.UO?.World is { InGame: true };
            if (playing != _asked)
            {
                _asked = playing;
                Book.Leave();
                if (playing)
                {
                    NetClient.Socket.Send(SkillWire.AskCatalog(Book.Hash));
                    NetClient.Socket.Send(SkillWire.AskStates());
                }
            }
            if (playing)
                PutAwayTheClassic();
            if (!_changed)
                return;
            _changed = false;
            SkillsWindow.Refresh();
            Ui.SkillsPage.RefreshIfShown();
        }

        /// <summary>
        /// The client's own windows come back at login when they were open at logout. Nothing fills them
        /// here, and their padlocks name classic skills, which the shard would take for others of its own.
        /// </summary>
        private static void PutAwayTheClassic()
        {
            UIManager.GetGump<StandardSkillsGump>()?.Dispose();
            UIManager.GetGump<SkillGumpAdvanced>()?.Dispose();
        }

        /// <summary>Handles what the shard says, from the hook in <c>PacketHandlers</c>. Without the negotiated bit it does nothing.</summary>
        public static void OnNews(World world, ref StackDataReader p)
        {
            if (!On)
            {
                Log.Warn("Ignored the shard's skills: the server never accepted skills_ext");
                return;
            }
            var steps = new List<SkillStep>();
            if (SkillWire.Read(ref p) is not { } news || !Book.Take(news, steps))
            {
                Log.Warn("Ignored the shard's skills: malformed, or they do not hold together");
                return;
            }
            _changed = true;
            if (world?.Player == null || ProfileManager.CurrentProfile is not { ShowSkillsChangedMessage: true } profile)
                return;
            foreach (SkillStep step in steps)
                if (step.IsNew || System.Math.Abs(step.To - step.From) >= profile.ShowSkillsChangedDeltaValue)
                    GameActions.Print(world, SkillWords.Step(step), Hue, Game.Data.MessageType.System, 3, false);
        }

        /// <summary>Has practice teach a skill, or no more.</summary>
        public static void Learn(ushort skill, bool learns) =>
            NetClient.Socket.Send(SkillWire.SetLock(skill, learns ? SkillLock.Up : SkillLock.Locked));

        public static void Use(ushort skill) => NetClient.Socket.Send(SkillWire.Use(skill));
    }
}
