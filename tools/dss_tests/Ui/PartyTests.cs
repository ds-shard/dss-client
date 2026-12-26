// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The party page's pure model: membership rules, vitals formatting, invitations, and messages.</summary>
internal static class PartyTests
{
    public static void Run(Action<bool, string> check)
    {
        PartyCompanion Member(uint serial, string name, bool self = false, bool leader = false, bool sight = true,
            bool dead = false, bool poisoned = false, bool paralyzed = false, bool yellow = false,
            PartyVital hits = default, PartyVital stamina = default, PartyVital mana = default) =>
            new(serial, name, self, leader, sight, dead, poisoned, paralyzed, yellow, hits, stamina, mana);

        // Solo state: not in a party, may invite, cannot leave/loot/send.
        {
            var model = new PartyModel();
            model.Update(playerSerial: 1, leaderSerial: 0, inviterSerial: 0, inviterName: "", canLoot: false, Array.Empty<PartyCompanion>());
            check(!model.InParty && !model.HasInvite && !model.IsPlayerLeader, "a solo character is not in a party");
            check(model.CanInvite && !model.CanLeave && !model.CanToggleLoot && !model.CanSendMessage, "solo may invite, not leave, loot or message");
            check(model.Summary() == "Sem grupo", "solo summary says Sem grupo");
        }

        // Pending invitation while solo.
        {
            var model = new PartyModel();
            model.Update(playerSerial: 2, leaderSerial: 0, inviterSerial: 1, inviterName: "Helena", canLoot: false, Array.Empty<PartyCompanion>());
            check(!model.InParty && model.HasInvite, "an invitation shows while not in a party");
            check(model.Summary() == "Convite pendente", "header notes the pending invite");
            check(model.InvitePrompt() == "Helena convida você para o grupo.", "invite prompt names the inviter");

            model.Update(playerSerial: 2, leaderSerial: 0, inviterSerial: 1, inviterName: "  ", canLoot: false, Array.Empty<PartyCompanion>());
            check(model.InvitePrompt() == "Sem nome convida você para o grupo.", "blank inviter name falls back cleanly");
        }

        // Leader state: ordering puts leader first, deduplicates, allows invite/kick/disband/loot/whisper.
        {
            var model = new PartyModel();
            PartyCompanion[] raw =
            {
                Member(2, "Beto"),
                Member(1, "Ana", self: true, leader: true),
                Member(2, "Beto duplicado"),
                Member(0, "Inválido"),
                Member(3, "Clara"),
            };
            model.Update(1, 1, 0, "", canLoot: true, raw);
            check(model.InParty && model.IsPlayerLeader, "leader knows they lead");
            check(model.Members.Select(m => m.Serial).SequenceEqual(new uint[] { 1, 2, 3 }), "leader stands first and duplicates/zero are dropped");
            check(model.CanInvite && model.CanLeave && model.CanToggleLoot, "leader can invite, disband and toggle loot");
            check(model.LeaveCaption == "Desfazer grupo", "leader disbands the party");
            check(model.Summary() == "3 companheiros · líder", "leader summary counts companions and notes leadership");
            check(!model.CanKick(model.Members[0]) && model.CanKick(model.Members[1]), "leader can kick companions, never self");
            check(!model.CanWhisper(model.Members[0]) && model.CanWhisper(model.Members[1]), "cannot whisper self, can whisper companions");

            // Whisper target and message preparation.
            model.SetWhisperTo(1);
            check(model.WhisperTo == 0, "cannot target self for private message");
            model.SetWhisperTo(2);
            check(model.WhisperTarget is { Serial: 2, Name: "Beto" }, "selecting a companion targets private messages");
            check(model.RecipientBadge == "Só para Beto ×", "recipient chip names the companion");
            check(model.MessagePlaceholder == "Mensagem só para Beto...", "placeholder adapts to private target");

            model.SetDraft("   ");
            check(!model.CanSendMessage && !model.TryTakeMessage(out _, out _), "blank messages are refused");

            model.SetDraft("  cuidado com a armadilha  ");
            check(model.CanSendMessage && model.TryTakeMessage(out string text, out uint to)
                && text == "cuidado com a armadilha" && to == 2 && model.Draft == "", "private message trims, targets companion, and clears draft");

            // Long message is capped at 128 characters to match the shard.
            model.ClearWhisper();
            check(model.WhisperTo == 0 && model.RecipientBadge == "" && model.MessagePlaceholder == "Mensagem para o grupo...", "clearing whisper returns to whole party");
            model.SetDraft(new string('á', 200));
            check(model.TryTakeMessage(out string capped, out uint all) && capped.Length == PartyModel.MaxMessageLength && all == 0,
                "messages longer than 128 characters are trimmed to the shard limit");

            // If the whispered companion leaves, target falls back to the whole party.
            model.SetWhisperTo(3);
            model.Update(1, 1, 0, "", canLoot: true, new[] { Member(1, "Ana", self: true, leader: true), Member(2, "Beto") });
            check(model.WhisperTo == 0 && model.WhisperTarget == null, "whisper target resets when that companion leaves");

            // Leaving the party clears whisper and draft.
            model.SetDraft("ainda escrevendo");
            model.Update(1, 0, 0, "", canLoot: false, Array.Empty<PartyCompanion>());
            check(!model.InParty && model.Draft == "" && model.WhisperTo == 0, "leaving the party clears draft and whisper target");
        }

        // Non-leader member: cannot invite or kick, leaves instead of disbanding.
        {
            var model = new PartyModel();
            model.Update(2, 1, 0, "", canLoot: false, new[]
            {
                Member(1, "Ana", leader: true),
                Member(2, "Beto", self: true),
            });
            check(model.InParty && !model.IsPlayerLeader, "non-leader is in party but does not lead");
            check(!model.CanInvite && model.CanLeave && model.CanToggleLoot, "non-leader cannot invite, can leave and toggle loot");
            check(model.LeaveCaption == "Sair do grupo", "non-leader leaves the party");
            check(model.Summary() == "2 companheiros", "non-leader summary omits leader label");
            check(!model.CanKick(model.Members[0]) && !model.CanKick(model.Members[1]), "non-leader cannot kick anyone");
            model.SetCanLoot(true);
            check(model.CanLoot, "loot permission updates locally when toggled");
        }

        // Capacity limit: classic party holds at most 10 members.
        {
            var model = new PartyModel();
            PartyCompanion[] full = Enumerable.Range(1, 12)
                .Select(i => Member((uint) i, $"Jogador {i}", self: i == 1, leader: i == 1)).ToArray();
            model.Update(1, 1, 0, "", false, full);
            check(model.Members.Count == PartyModel.MaxMembers && !model.CanInvite, "party caps at 10 members and disables invite when full");
        }

        // Tags and vital bars formatting.
        {
            PartyCompanion selfLeader = Member(1, "Ana", self: true, leader: true,
                hits: new PartyVital(80, 100, true), stamina: new PartyVital(1200, 1200, true), mana: new PartyVital(15, 50, true));
            check(PartyModel.Tags(selfLeader) == "Você · Líder", "self leader tag");
            check(PartyModel.Bar(PartyVitalKind.Hits, selfLeader) == (0.8f, "Vida 80 / 100"), "hits bar formats ratio and numbers");
            check(PartyModel.Bar(PartyVitalKind.Stamina, selfLeader) == (1f, "Fôlego 1.200 / 1.200"), "stamina bar uses Portuguese thousands separator");
            check(PartyModel.Bar(PartyVitalKind.Mana, selfLeader) == (0.3f, "Mana 15 / 50"), "mana bar formats ratio and numbers");

            PartyCompanion fallen = Member(2, "Bárbara", dead: true, poisoned: true, hits: new PartyVital(10, 85, true));
            check(PartyModel.Tags(fallen) == "Caído", "dead state takes precedence over ailments");
            check(PartyModel.Bar(PartyVitalKind.Hits, fallen) == (0f, "Vida 0 / 85"), "dead hits bar is drained");

            PartyCompanion far = Member(3, "Estêvão", sight: false);
            check(PartyModel.Tags(far) == "Fora de vista", "out of sight tag");
            check(PartyModel.Bar(PartyVitalKind.Hits, far) == (0f, "Vida —")
                && PartyModel.Bar(PartyVitalKind.Stamina, far) == (0f, "Fôlego —")
                && PartyModel.Bar(PartyVitalKind.Mana, far) == (0f, "Mana —"), "unknown vitals show a dash");

            PartyCompanion afflicted = Member(4, "Íngrid", poisoned: true, paralyzed: true, yellow: true);
            check(PartyModel.Tags(afflicted) == "Paralisado · Envenenado · Sem cura", "active ailments list cleanly");
        }

        // Sample data covers all showcase edge cases cleanly.
        {
            var model = new PartyModel();
            model.LoadSample();
            check(model.InParty && model.IsPlayerLeader && model.Members.Count == 6 && model.CanLoot, "sample loads a 6-member party led by the player");
            check(model.Members.Any(m => m.IsDead) && model.Members.Any(m => m.IsPoisoned)
                && model.Members.Any(m => m.IsParalyzed) && model.Members.Any(m => !m.InSight), "sample includes fallen, poisoned, paralyzed, and out-of-sight companions");
        }
    }
}
