// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The journal page's model: classification, filters, search, copying, and speech preparation.</summary>
internal static class JournalTests
{
    public static void Run(Action<bool, string> check)
    {
        // Kind classification.
        check(JournalModel.KindOf(JournalTone.Regular, "Aldous") == JournalKind.Speech, "named regular speech is Speech");
        check(JournalModel.KindOf(JournalTone.Regular, "") == JournalKind.System
            && JournalModel.KindOf(JournalTone.Regular, "System") == JournalKind.System
            && JournalModel.KindOf(JournalTone.Regular, "Sistema") == JournalKind.System, "unnamed or System regular text is System");
        check(JournalModel.KindOf(JournalTone.Whisper, "Sombra") == JournalKind.Speech
            && JournalModel.KindOf(JournalTone.Yell, "Guarda") == JournalKind.Speech
            && JournalModel.KindOf(JournalTone.Emote, "Caio") == JournalKind.Speech, "whisper, yell and emote are Speech");
        check(JournalModel.KindOf(JournalTone.Party, "[Grupo][Marta]") == JournalKind.Party, "party lines are Party");
        check(JournalModel.KindOf(JournalTone.Guild, "[Guilda][Henrique]") == JournalKind.Guild
            && JournalModel.KindOf(JournalTone.Alliance, "[Aliança][Clarice]") == JournalKind.Guild, "guild and alliance share the Guild filter");
        check(JournalModel.KindOf(JournalTone.Label, "Você vê") == JournalKind.World
            && JournalModel.KindOf(JournalTone.Spell, "Mago") == JournalKind.World
            && JournalModel.KindOf(JournalTone.Client, "") == JournalKind.World, "labels, spells and client notices are World");

        // Display and copy formatting.
        JournalLine Make(long id, string time, string speaker, string text, JournalTone tone, string translation = null) =>
            new(id, time, speaker, text, translation, tone, JournalModel.KindOf(tone, speaker));

        check(JournalModel.DisplayLine(Make(1, "10:00", "Sistema", "Você entrou.", JournalTone.System)) == "Você entrou.",
            "system lines omit the redundant speaker prefix");
        check(JournalModel.DisplayLine(Make(2, "10:01", "Aldous", "Bom dia!", JournalTone.Regular)) == "Aldous: Bom dia!",
            "regular speech shows speaker and text");
        check(JournalModel.DisplayLine(Make(3, "10:02", "Sombra", "psiu", JournalTone.Whisper)) == "[Sussurro] Sombra: psiu",
            "whisper adds its Portuguese tag");
        check(JournalModel.DisplayLine(Make(4, "10:03", "Guarda", "Alto!", JournalTone.Yell)) == "[Grito] Guarda: Alto!",
            "yell adds its Portuguese tag");
        check(JournalModel.DisplayLine(Make(5, "10:04", "[Grupo][Marta]", "Oi", JournalTone.Party)) == "[Grupo][Marta]: Oi",
            "already-prefixed party speaker is not doubled");
        check(JournalModel.DisplayLine(Make(6, "10:05", "Marta", "Oi", JournalTone.Party)) == "[Grupo] Marta: Oi",
            "unprefixed party speaker gets its tag");
        check(JournalModel.DisplayLine(Make(7, "10:06", "Caio", "*acena*", JournalTone.Emote)) == "Caio *acena*",
            "emote starting with asterisk joins cleanly");
        check(JournalModel.DisplayLine(Make(9, "10:06", "Nadia the apothecary", "Nadia the apothecary", JournalTone.Label)) == "Nadia the apothecary",
            "label repeating the speaker name is shown once");
        check(JournalModel.CopyText(Make(8, "10:07", "Viajante", "Hello", JournalTone.Regular, "Olá")) == "[10:07] Viajante: Hello\nOlá",
            "copying includes time, display text and translation");

        // Filtering, accent-insensitive search, selection stability, and summary counts.
        var model = new JournalModel();
        check(model.Summary() == "Vazio" && model.EmptyMessage().Title.Contains("Nenhuma mensagem"), "empty model reports empty");

        JournalLine[] sample =
        {
            Make(10, "19:01", "Sistema", "Sua poção de cura acabou.", JournalTone.System),
            Make(11, "19:02", "Aldous", "Bom dia em Rafdônia!", JournalTone.Regular),
            Make(12, "19:03", "[Grupo][Marta]", "Venha para a ponte.", JournalTone.Party),
            Make(13, "19:04", "[Guilda][Henrique]", "Flechas prontas.", JournalTone.Guild),
            Make(14, "19:05", "Você vê", "uma espada longa", JournalTone.Label),
            Make(15, "19:06", "Viajante", "Safe travels", JournalTone.Regular, "Boa viagem"),
        };
        model.SetEntries(sample);
        check(model.Visible.Count == 6 && model.Summary() == "6 linhas", "all entries shown by default");

        model.Select(12);
        check(model.SelectedId == 12 && model.CopySelected() == "[19:03] [Grupo][Marta]: Venha para a ponte.", "selected line copies");
        check(model.AdoptChannelFromSelection() && model.Channel == TalkChannel.Party, "replying to a party line switches channel to Party");

        model.SetKind(JournalKind.Party);
        check(model.Visible.Count == 1 && model.Visible[0].Id == 12 && model.SelectedId == 12 && model.Summary() == "1 de 6 linhas",
            "party filter keeps matching selection");

        model.SetKind(JournalKind.System);
        check(model.Visible.Count == 1 && model.Visible[0].Id == 10 && model.SelectedId == null,
            "switching filter clears selection that is no longer visible");

        model.SetKind(JournalKind.All);
        model.SetQuery("pocao cura");
        check(model.Visible.Count == 1 && model.Visible[0].Id == 10, "search ignores accents, case and word order");

        model.SetQuery("viagem");
        check(model.Visible.Count == 1 && model.Visible[0].Id == 15, "search also matches translated text");

        model.SetQuery("inexistente");
        check(model.Visible.Count == 0 && model.EmptyMessage().Title.Contains("Nenhuma linha"), "unmatched search explains why it is empty");

        // Speech preparation, prefixes, emotes, and splitting.
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "   ") == null, "blank speech is not sent");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "  Olá mundo  ") == (TalkChannel.Say, "Olá mundo"), "plain text uses selected channel");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "/estou chegando") == (TalkChannel.Party, "estou chegando"), "slash selects party");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "\\oi guilda") == (TalkChannel.Guild, "oi guilda"), "backslash selects guild");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "|oi aliança") == (TalkChannel.Alliance, "oi aliança"), "pipe selects alliance");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "; segredo") == (TalkChannel.Whisper, "segredo"), "semicolon-space selects whisper");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "! socorro") == (TalkChannel.Yell, "socorro"), "bang-space selects yell");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, ": sorri") == (TalkChannel.Emote, "sorri"), "colon-space selects emote");
        check(JournalModel.PrepareSpeech(TalkChannel.Say, "/") == null && JournalModel.PrepareSpeech(TalkChannel.Say, "! ") == null,
            "prefix with no body is ignored");

        check(JournalModel.FormatEmote("acena") == "*acena*" && JournalModel.FormatEmote("*acena*") == "*acena*",
            "emotes wrap once in asterisks");

        IReadOnlyList<string> split = JournalModel.SplitSpeech("uma frase bem comprida com varias palavras separadas por espaco", 20);
        check(split.Count > 2 && split.All(p => p.Length <= 20) && string.Join(' ', split) == "uma frase bem comprida com varias palavras separadas por espaco",
            "long speech splits at word boundaries");
        IReadOnlyList<string> hard = JournalModel.SplitSpeech("abcdefghijklmnopqrstuvwx", 10);
        check(hard.SequenceEqual(new[] { "abcdefghij", "klmnopqrst", "uvwx" }), "unbroken words split at the limit");

        // Channel cycling and Sample() coverage.
        check(JournalModel.NextChannel(TalkChannel.Emote) == TalkChannel.Say, "channel cycling wraps around");
        model.Sample();
        check(model.All.Count >= 15 && model.SelectedLine != null && model.All.Any(l => !string.IsNullOrEmpty(l.Translation)),
            "sample covers many lines, selection and translations");
    }
}
