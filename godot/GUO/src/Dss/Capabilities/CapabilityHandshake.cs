// SPDX-License-Identifier: AGPL-3.0-or-later
// Moved from the project's earlier ClassicUO client, 9387b92 Capabilities/CapabilityHandshake.cs

using System;
using System.Buffers.Binary;
using GUO.IO;
using GUO.Utility.Logging;

namespace GUO.Dss.Capabilities
{
    /// <summary>
    /// The capability handshake with dss (dss-client #2, dss RFC-0017 §3 and
    /// RFC-0002 item 10).
    ///
    /// Right after <c>0x91</c> the client sends <c>0xBF</c> subcommand <see cref="Subcommand"/>
    /// with the bits it supports. dss answers once, with the same subcommand and the
    /// bits it will use. A stock server never answers (it skips the unknown subcommand), so
    /// <see cref="Accepted"/> stays <see cref="Capability.None"/> and the client is plain
    /// GUO. A shard feature checks <see cref="Has"/> before it sends or expects anything
    /// beyond the classic protocol.
    /// </summary>
    internal static partial class CapabilityHandshake
    {
        /// <summary><c>0xBF</c> subcommand of the handshake, both directions ("NT").</summary>
        public const ushort Subcommand = 0x4E54;

        /// <summary>The whole packet: id, length, subcommand and a <c>u32</c> bitset.</summary>
        public const int PacketLength = 9;

        /// <summary>
        /// Bits this client supports. A shard feature adds its bit here when it lands: the agent
        /// surface in `Dss/Agent/` (dss-client #4), body scale in `Dss/Body/` (#20), the miasma's
        /// grey in `Dss/Miasma/` (#21), the shard's windows in `Dss/ShardUi/` (#40), what can
        /// be done with a thing in `Dss/Focus/`, the shard's skills in `Dss/Skills/` (#52),
        /// what the player sees in `Dss/Sight/` (dss RFC-0066) and maps that start from the
        /// shard's land in `Dss/LiveMap/` (#39).
        /// </summary>
        public const Capability Supported = Capability.AgentSurface | Capability.BodyScale
            | Capability.MiasmaGrey | Capability.UiTree | Capability.MenuText | Capability.SkillsExt
            | Capability.BimStructures | Capability.FieldOfView | Capability.MapDefs;

        /// <summary>Bits announced on this connection: the supported ones the player did not switch off.</summary>
        public static Capability Announced { get; private set; } = Supported;

        /// <summary>Bits the server accepted on this connection; none until it answers.</summary>
        public static Capability Accepted { get; private set; }

        /// <summary>Whether the server answered the announcement on this connection.</summary>
        public static bool Answered { get; private set; }

        /// <summary>Whether the server accepted <paramref name="bit"/>.</summary>
        public static bool Has(Capability bit) => (Accepted & bit) == bit && bit != Capability.None;

        /// <summary>Builds the announcement packet for <paramref name="bits"/>.</summary>
        public static byte[] BuildAnnouncement(Capability bits)
        {
            byte[] packet = new byte[PacketLength];
            packet[0] = 0xBF;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(1), PacketLength);
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(3), Subcommand);
            BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(5), (uint) bits);

            return packet;
        }

        /// <summary>
        /// Forgets the previous connection's answer and returns the announcement to send, but for the
        /// bits <paramref name="without"/> names, which the player switched off. The
        /// socket side is in <c>CapabilityHandshake.Net.cs</c>, so the tests need no network.
        /// </summary>
        public static byte[] StartAnnouncement(Capability without = Capability.None)
        {
            Reset();
            Announced = Supported & ~without;

            return BuildAnnouncement(Announced);
        }

        /// <summary>
        /// Handles the server's answer; <paramref name="p"/> sits after the subcommand. Any
        /// payload other than the four-byte bitset is ignored.
        /// </summary>
        public static void OnAnswer(ref StackDataReader p)
        {
            if (p.Remaining != sizeof(uint))
            {
                Log.Warn($"Ignored a capability answer with a {p.Remaining}-byte payload");

                return;
            }

            Apply((Capability) p.ReadUInt32BE());
        }

        /// <summary>
        /// Records the server's answer. Bits this client did not announce are dropped: the
        /// server may only narrow the set.
        /// </summary>
        public static void Apply(Capability answered)
        {
            Accepted = answered & Announced;
            Answered = true;
            Log.Info($"Shard accepted capabilities: {Describe(Accepted)} (announced {Describe(Announced)})");
        }

        /// <summary>Forgets the answer, for a new connection.</summary>
        public static void Reset()
        {
            Accepted = Capability.None;
            Answered = false;
            Bim.BimStructureStore.Shared.Clear();
            Miasma.MiasmaFilter.Reset();
            Sight.FieldOfView.Reset();
            LiveMap.OwnBase.Reset();
        }

        /// <summary>The set as RFC-0017 names it, for logs: <c>none</c> when empty.</summary>
        public static string Describe(Capability bits)
        {
            if (bits == Capability.None)
            {
                return "none";
            }

            var names = new System.Collections.Generic.List<string>();

            for (int n = 0; n < 32; n++)
            {
                var bit = (Capability) (1u << n);

                if ((bits & bit) == 0)
                {
                    continue;
                }

                names.Add(Name(bit) ?? $"bit{n}");
            }

            return string.Join(",", names);
        }

        private static string Name(Capability bit) =>
            bit switch
            {
                Capability.UiTree => "ui_tree",
                Capability.MapDefs => "map_defs",
                Capability.Patches => "patches",
                Capability.SkillsExt => "skills_ext",
                Capability.ViewExt => "view_ext",
                Capability.UnicodeNames => "unicode_names",
                Capability.AgentSurface => "agent_surface",
                Capability.SlotsExt => "slots_ext",
                Capability.BodyScale => "body_scale",
                Capability.MiasmaGrey => "miasma_grey",
                Capability.MenuText => "menu_text",
                Capability.BimStructures => "bim_structures",
                Capability.FieldOfView => "field_of_view",
                _ => null
            };
    }
}
