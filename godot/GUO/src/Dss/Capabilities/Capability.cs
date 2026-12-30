// SPDX-License-Identifier: AGPL-3.0-or-later
// Moved from the project's earlier ClassicUO client, 9387b92 Capabilities/Capability.cs

using System;

namespace GUO.Dss.Capabilities
{
    /// <summary>
    /// Shard capability bits, as dss RFC-0017 §3 numbers them. Bit <c>n</c> is
    /// <c>1 &lt;&lt; n</c>. The server keeps the same set in <c>uo-types</c>.
    /// </summary>
    [Flags]
    internal enum Capability : uint
    {
        None = 0,

        /// <summary>Bit 0: draws the shard's windows, <c>0xBF 0x4E58</c> (`Dss/ShardUi/`, RFC-0010 §2).</summary>
        UiTree = 1u << 0,

        /// <summary>Bit 1: starts its copy of the shard's maps from the land <c>0xBF 0x4E5D</c> names (`Dss/LiveMap/`, RFC-0017 §3).</summary>
        MapDefs = 1u << 1,

        /// <summary>Bit 2: fetches content-addressed client-data patches.</summary>
        Patches = 1u << 2,

        /// <summary>Bit 3: shows the shard's own skills, <c>0xBF 0x4E57</c> (`Dss/Skills/`, RFC-0046 §4).</summary>
        SkillsExt = 1u << 3,

        /// <summary>Bit 4: accepts a view range above 18.</summary>
        ViewExt = 1u << 4,

        /// <summary>Bit 5: accepts the Unicode name packets.</summary>
        UnicodeNames = 1u << 5,

        /// <summary>Bit 6: exposes state and commands to a local agent (`Dss/Agent/`).</summary>
        AgentSurface = 1u << 6,

        /// <summary>Bit 7: accepts more than 7 character slots.</summary>
        SlotsExt = 1u << 7,

        /// <summary>Bit 8: draws the body scale of <c>0xBF 0x4E55</c> (`Dss/Body/`, RFC-0041 §1).</summary>
        BodyScale = 1u << 8,

        /// <summary>Bit 9: draws the miasma's grey, <c>0xBF 0x4E56</c> (`Dss/Miasma/`, RFC-0033 §1).</summary>
        MiasmaGrey = 1u << 9,

        /// <summary>Bit 10: draws menus whose lines are words, <c>0xBF 0x4E5A</c> (`Dss/Focus/`, RFC-0010 §3).</summary>
        MenuText = 1u << 10,

        /// <summary>Bit 11: draws parametric BIM-lite buildings and deltas, <c>0xBF 0x4E5B</c> (`Dss/Bim/`, RFC-0065 §5).</summary>
        BimStructures = 1u << 11,

        /// <summary>Bit 12: darkens what the player does not see, <c>0xBF 0x4E5C</c> (`Dss/Sight/`, RFC-0066 §6).</summary>
        FieldOfView = 1u << 12
    }
}
