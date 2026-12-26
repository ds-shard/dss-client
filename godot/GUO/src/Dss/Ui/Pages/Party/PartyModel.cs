// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>The three bars shown for every party companion.</summary>
    internal enum PartyVitalKind { Hits, Stamina, Mana }

    /// <summary>One bar of a companion: current value, maximum, and whether the client has received them.</summary>
    internal readonly record struct PartyVital(int Current, int Max, bool Known)
    {
        public float Ratio => Known && Max > 0 ? Math.Clamp(Current / (float) Max, 0f, 1f) : 0f;
    }

    /// <summary>A member of the party as the page shows them. Pure: no engine, so <c>tools/dss_tests</c> checks it.</summary>
    internal readonly record struct PartyCompanion(
        uint Serial,
        string Name,
        bool IsSelf,
        bool IsLeader,
        bool InSight,
        bool IsDead,
        bool IsPoisoned,
        bool IsParalyzed,
        bool IsYellowHits,
        PartyVital Hits,
        PartyVital Stamina,
        PartyVital Mana);

    /// <summary>
    /// The state and rules of the Party page (<see cref="PartyPage"/>): who is in the party, what actions
    /// the classic party protocol allows, who a message goes to, and the Portuguese labels for every state.
    /// Pure: no Godot and no <c>World</c>, so <c>tools/dss_tests</c> checks it directly.
    /// </summary>
    internal sealed class PartyModel
    {
        /// <summary>Classic Ultima Online party slots (<c>PartyManager.PARTY_SIZE</c>).</summary>
        public const int MaxMembers = 10;

        /// <summary>Maximum length of a party message on the shard.</summary>
        public const int MaxMessageLength = 128;

        private readonly List<PartyCompanion> _members = new();

        public uint PlayerSerial { get; private set; }
        public uint LeaderSerial { get; private set; }
        public uint InviterSerial { get; private set; }
        public string InviterName { get; private set; } = "";
        public bool CanLoot { get; private set; }
        public uint WhisperTo { get; private set; }
        public string Draft { get; private set; } = "";

        public IReadOnlyList<PartyCompanion> Members => _members;

        /// <summary>Whether the character is currently in a party.</summary>
        public bool InParty => LeaderSerial != 0 && _members.Count > 0;

        /// <summary>Whether another player invited the character and the invitation is still waiting.</summary>
        public bool HasInvite => !InParty && InviterSerial != 0;

        /// <summary>Whether the character leads the current party.</summary>
        public bool IsPlayerLeader => InParty && LeaderSerial == PlayerSerial;

        /// <summary>Solo players may start a party by inviting; once in a party, only the leader may invite.</summary>
        public bool CanInvite => (!InParty || IsPlayerLeader) && _members.Count < MaxMembers;

        /// <summary>Only members in a party may leave or disband it.</summary>
        public bool CanLeave => InParty;

        /// <summary>The shard accepts loot permission changes only while in a party.</summary>
        public bool CanToggleLoot => InParty;

        /// <summary>Whether the draft holds non-empty text ready to send to the party.</summary>
        public bool CanSendMessage => InParty && PrepareMessage(Draft) != null;

        /// <summary>The companion selected for a private message, or null when writing to the whole party.</summary>
        public PartyCompanion? WhisperTarget =>
            WhisperTo == 0 ? null : _members.Where(member => member.Serial == WhisperTo && !member.IsSelf).Cast<PartyCompanion?>().FirstOrDefault();

        /// <summary>Whether the player may kick <paramref name="member"/> from the party.</summary>
        public bool CanKick(PartyCompanion member) => InParty && IsPlayerLeader && !member.IsSelf && member.Serial != 0;

        /// <summary>Whether the player may send a private party message to <paramref name="member"/>.</summary>
        public bool CanWhisper(PartyCompanion member) => InParty && !member.IsSelf && member.Serial != 0;

        /// <summary>Updates the model from a fresh snapshot of the party state.</summary>
        public void Update(uint playerSerial, uint leaderSerial, uint inviterSerial, string inviterName, bool canLoot, IReadOnlyList<PartyCompanion> members)
        {
            PlayerSerial = playerSerial;
            LeaderSerial = leaderSerial;
            InviterSerial = inviterSerial;
            InviterName = inviterName ?? "";
            CanLoot = canLoot;

            _members.Clear();
            if (leaderSerial != 0 && members != null)
            {
                var seen = new HashSet<uint>();
                // Leader stands first so the player always sees who runs the party at the top of the list.
                foreach (PartyCompanion member in members)
                    if (member.Serial == leaderSerial && member.Serial != 0 && seen.Add(member.Serial) && _members.Count < MaxMembers)
                        _members.Add(member);
                foreach (PartyCompanion member in members)
                    if (member.Serial != 0 && seen.Add(member.Serial) && _members.Count < MaxMembers)
                        _members.Add(member);
            }

            if (!InParty)
            {
                WhisperTo = 0;
                Draft = "";
            }
            else if (WhisperTarget == null)
            {
                WhisperTo = 0;
            }
        }

        /// <summary>Selects a companion for a private party message, or resets to the whole party if invalid.</summary>
        public void SetWhisperTo(uint serial)
        {
            WhisperTo = InParty && serial != 0 && _members.Any(member => member.Serial == serial && !member.IsSelf) ? serial : 0;
        }

        /// <summary>Returns the message destination to the whole party.</summary>
        public void ClearWhisper() => WhisperTo = 0;

        /// <summary>Records the current text in the party message field.</summary>
        public void SetDraft(string text) => Draft = text ?? "";

        /// <summary>Updates the local loot flag immediately when the player toggles the checkbox.</summary>
        public void SetCanLoot(bool allow)
        {
            if (InParty)
                CanLoot = allow;
        }

        /// <summary>
        /// Prepares a message for <c>0xBF 0x06</c>: trims surrounding whitespace, rejects blank text,
        /// and caps it at <see cref="MaxMessageLength"/> characters to match the shard.
        /// </summary>
        public static string PrepareMessage(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string trimmed = text.Trim();
            return trimmed.Length <= MaxMessageLength ? trimmed : trimmed[..MaxMessageLength];
        }

        /// <summary>Takes the prepared message and target serial (0 for whole party), clearing the draft.</summary>
        public bool TryTakeMessage(out string text, out uint toSerial)
        {
            text = InParty ? PrepareMessage(Draft) : null;
            if (text == null)
            {
                toSerial = 0;
                return false;
            }
            toSerial = WhisperTarget?.Serial ?? 0;
            Draft = "";
            return true;
        }

        /// <summary>Short header status next to the page title.</summary>
        public string Summary()
        {
            if (HasInvite)
                return "Convite pendente";
            if (!InParty)
                return "Sem grupo";
            string count = Words.Count(_members.Count, "companheiro", "companheiros");
            return IsPlayerLeader ? $"{count} · líder" : count;
        }

        /// <summary>Prompt shown when another player invited the character.</summary>
        public string InvitePrompt() => $"{DisplayName(InviterName)} convida você para o grupo.";

        /// <summary>Label of the leave/disband button.</summary>
        public string LeaveCaption => IsPlayerLeader ? "Desfazer grupo" : "Sair do grupo";

        /// <summary>Placeholder inside the party message input.</summary>
        public string MessagePlaceholder => WhisperTarget is { } target
            ? $"Mensagem só para {DisplayName(target.Name)}..."
            : "Mensagem para o grupo...";

        /// <summary>Label of the private-message chip when whispering to a single companion.</summary>
        public string RecipientBadge => WhisperTarget is { } target ? $"Só para {DisplayName(target.Name)} ×" : "";

        /// <summary>Fallback when a companion's name has not arrived yet.</summary>
        public static string DisplayName(string name) => string.IsNullOrWhiteSpace(name) ? "Sem nome" : name.Trim();

        /// <summary>Role and health condition tags shown beside a companion's name.</summary>
        public static string Tags(PartyCompanion member)
        {
            var parts = new List<string>(4);
            if (member.IsSelf)
                parts.Add("Você");
            if (member.IsLeader)
                parts.Add("Líder");
            if (member.IsDead)
                parts.Add("Caído");
            else if (!member.InSight)
                parts.Add("Fora de vista");
            else
            {
                if (member.IsParalyzed)
                    parts.Add("Paralisado");
                if (member.IsPoisoned)
                    parts.Add("Envenenado");
                if (member.IsYellowHits)
                    parts.Add("Sem cura");
            }
            return string.Join(" · ", parts);
        }

        /// <summary>Bar fill ratio and centered text for one vital of a companion.</summary>
        public static (float Ratio, string Text) Bar(PartyVitalKind kind, PartyCompanion member)
        {
            (string label, PartyVital vital) = kind switch
            {
                PartyVitalKind.Hits => ("Vida", member.Hits),
                PartyVitalKind.Stamina => ("Fôlego", member.Stamina),
                _ => ("Mana", member.Mana),
            };
            if (member.IsDead && kind == PartyVitalKind.Hits)
                return (0f, vital.Known && vital.Max > 0 ? $"Vida 0 / {Words.Number(vital.Max)}" : "Vida 0");
            if (!vital.Known || vital.Max <= 0)
                return (0f, $"{label} —");
            return (vital.Ratio, $"{label} {Words.Number(vital.Current)} / {Words.Number(vital.Max)}");
        }

        /// <summary>
        /// Sample data for <c>tools/dss_ui/run.py cards --page grupo</c>: covers leader/self tags, a very
        /// long accented name, poisoned/paralyzed/fallen/out-of-sight states, and full/low/unknown bars.
        /// </summary>
        public void LoadSample()
        {
            Update(
                playerSerial: 1,
                leaderSerial: 1,
                inviterSerial: 0,
                inviterName: "",
                canLoot: true,
                members: new PartyCompanion[]
                {
                    new(1, "Joana da Serra", IsSelf: true, IsLeader: true, InSight: true, IsDead: false,
                        IsPoisoned: false, IsParalyzed: false, IsYellowHits: false,
                        new PartyVital(92, 100, true), new PartyVital(74, 75, true), new PartyVital(40, 40, true)),
                    new(2, "Sebastião Cristóvão de Albuquerques e Conceição da Serra Branca do Norte das Terras Altas do Oeste", IsSelf: false, IsLeader: false, InSight: true, IsDead: false,
                        IsPoisoned: false, IsParalyzed: false, IsYellowHits: false,
                        new PartyVital(148, 160, true), new PartyVital(88, 110, true), new PartyVital(12, 25, true)),
                    new(3, "Íngrid", IsSelf: false, IsLeader: false, InSight: true, IsDead: false,
                        IsPoisoned: true, IsParalyzed: false, IsYellowHits: false,
                        new PartyVital(28, 95, true), new PartyVital(35, 80, true), new PartyVital(64, 90, true)),
                    new(4, "Tomás", IsSelf: false, IsLeader: false, InSight: true, IsDead: false,
                        IsPoisoned: false, IsParalyzed: true, IsYellowHits: false,
                        new PartyVital(55, 110, true), new PartyVital(10, 70, true), new PartyVital(0, 100, true)),
                    new(5, "Bárbara", IsSelf: false, IsLeader: false, InSight: true, IsDead: true,
                        IsPoisoned: false, IsParalyzed: false, IsYellowHits: false,
                        new PartyVital(0, 85, true), new PartyVital(0, 65, true), new PartyVital(0, 45, true)),
                    new(6, "Estêvão", IsSelf: false, IsLeader: false, InSight: false, IsDead: false,
                        IsPoisoned: false, IsParalyzed: false, IsYellowHits: false,
                        default, default, default),
                });
        }
    }
}
