// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>The filters shown at the top of the journal page.</summary>
    internal enum JournalKind
    {
        All,
        Speech,
        Party,
        Guild,
        System,
        World,
    }

    /// <summary>The kind of a single journal line, independent of the engine's own message enums.</summary>
    internal enum JournalTone
    {
        Regular,
        Whisper,
        Yell,
        Emote,
        Party,
        Guild,
        Alliance,
        System,
        Label,
        Spell,
        Client,
    }

    /// <summary>The channel the player speaks on from the journal page.</summary>
    internal enum TalkChannel
    {
        Say,
        Party,
        Guild,
        Alliance,
        Whisper,
        Yell,
        Emote,
    }

    /// <summary>A single line in the journal, without engine types so <c>tools/dss_tests</c> can check it.</summary>
    internal readonly record struct JournalLine(
        long Id,
        string Time,
        string Speaker,
        string Text,
        string Translation,
        JournalTone Tone,
        JournalKind Kind,
        uint Serial = 0);

    /// <summary>What can currently be done with the speaker of a selected journal line.</summary>
    internal readonly record struct SpeakerOffer(bool CanTarget, bool CanLook, bool CanReply, string Status)
    {
        public bool Visible => CanTarget || CanLook || CanReply;
    }

    /// <summary>
    /// State and pure logic for the journal and talking page: classification, filtering, accent-insensitive
    /// search, copying a line, and preparing player-typed speech. Pure: no Godot and no World.
    /// </summary>
    internal sealed class JournalModel
    {
        public const int MaxSpeechLength = 100;

        public static readonly IReadOnlyList<JournalKind> Kinds = new[]
        {
            JournalKind.All,
            JournalKind.Speech,
            JournalKind.Party,
            JournalKind.Guild,
            JournalKind.System,
            JournalKind.World,
        };

        public static readonly IReadOnlyList<TalkChannel> Channels = new[]
        {
            TalkChannel.Say,
            TalkChannel.Party,
            TalkChannel.Guild,
            TalkChannel.Alliance,
            TalkChannel.Whisper,
            TalkChannel.Yell,
            TalkChannel.Emote,
        };

        private readonly List<JournalLine> _all = new();
        private readonly List<JournalLine> _visible = new();

        public IReadOnlyList<JournalLine> All => _all;
        public IReadOnlyList<JournalLine> Visible => _visible;
        public JournalKind Kind { get; private set; } = JournalKind.All;
        public string Query { get; private set; } = "";
        public long? SelectedId { get; private set; }
        public TalkChannel Channel { get; private set; } = TalkChannel.Say;
        public int Version { get; private set; } = 1;

        public JournalLine? SelectedLine
        {
            get
            {
                if (SelectedId is not long id)
                    return null;
                foreach (JournalLine line in _visible)
                    if (line.Id == id)
                        return line;
                return null;
            }
        }

        public static string KindName(JournalKind kind) => kind switch
        {
            JournalKind.All => "Tudo",
            JournalKind.Speech => "Fala",
            JournalKind.Party => "Grupo",
            JournalKind.Guild => "Guilda",
            JournalKind.System => "Sistema",
            JournalKind.World => "Mundo",
            _ => "Tudo",
        };

        public static string ChannelName(TalkChannel channel) => channel switch
        {
            TalkChannel.Say => "Falar",
            TalkChannel.Party => "Grupo",
            TalkChannel.Guild => "Guilda",
            TalkChannel.Alliance => "Aliança",
            TalkChannel.Whisper => "Sussurrar",
            TalkChannel.Yell => "Gritar",
            TalkChannel.Emote => "Ação",
            _ => "Falar",
        };

        public static TalkChannel NextChannel(TalkChannel current)
        {
            int index = 0;
            for (int i = 0; i < Channels.Count; i++)
            {
                if (Channels[i] == current)
                {
                    index = (i + 1) % Channels.Count;
                    break;
                }
            }
            return Channels[index];
        }

        public static bool IsSystemName(string speaker) =>
            string.IsNullOrWhiteSpace(speaker)
            || speaker.Equals("System", StringComparison.OrdinalIgnoreCase)
            || speaker.Equals("Sistema", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Offers actions on a journal line's speaker: nothing for system lines, missing serials, or the
        /// player themselves; otherwise Reply always, and Target/Look only while the speaker is in view.
        /// </summary>
        public static SpeakerOffer Offer(JournalLine? line, uint playerSerial, bool inView)
        {
            if (line is not JournalLine l)
                return default;
            if (l.Kind == JournalKind.System || IsSystemName(l.Speaker) || l.Serial == 0)
                return default;
            if (playerSerial != 0 && l.Serial == playerSerial)
                return default;
            string name = (l.Speaker ?? "").Trim();
            return new SpeakerOffer(
                CanTarget: inView,
                CanLook: inView,
                CanReply: true,
                Status: inView ? "" : $"{name} está fora de vista.");
        }

        public static JournalKind KindOf(JournalTone tone, string speaker) => tone switch
        {
            JournalTone.Party => JournalKind.Party,
            JournalTone.Guild or JournalTone.Alliance => JournalKind.Guild,
            JournalTone.System => JournalKind.System,
            JournalTone.Regular when IsSystemName(speaker) => JournalKind.System,
            JournalTone.Regular or JournalTone.Whisper or JournalTone.Yell or JournalTone.Emote => JournalKind.Speech,
            JournalTone.Label or JournalTone.Spell or JournalTone.Client => JournalKind.World,
            _ => JournalKind.System,
        };

        public static TalkChannel? ChannelFor(JournalTone tone) => tone switch
        {
            JournalTone.Party => TalkChannel.Party,
            JournalTone.Guild => TalkChannel.Guild,
            JournalTone.Alliance => TalkChannel.Alliance,
            JournalTone.Whisper => TalkChannel.Whisper,
            JournalTone.Yell => TalkChannel.Yell,
            _ => null,
        };

        /// <summary>Formats a line as shown on the parchment sheet (without timestamp or translation).</summary>
        public static string DisplayLine(JournalLine line)
        {
            string text = line.Text ?? "";
            string speaker = (line.Speaker ?? "").Trim();
            if (line.Kind == JournalKind.System && IsSystemName(speaker))
                return text;
            if (speaker.Length == 0)
                return text;
            if (line.Tone == JournalTone.Label && string.Equals(speaker, text, StringComparison.OrdinalIgnoreCase))
                return text;

            string prefix = TonePrefix(line.Tone, speaker);
            if (line.Tone == JournalTone.Emote && text.StartsWith('*'))
                return $"{prefix}{speaker} {text}";
            return $"{prefix}{speaker}: {text}";
        }

        private static string TonePrefix(JournalTone tone, string speaker)
        {
            if (speaker.StartsWith('['))
                return "";
            return tone switch
            {
                JournalTone.Whisper => "[Sussurro] ",
                JournalTone.Yell => "[Grito] ",
                JournalTone.Party => "[Grupo] ",
                JournalTone.Guild => "[Guilda] ",
                JournalTone.Alliance => "[Aliança] ",
                _ => "",
            };
        }

        /// <summary>Formats a line for the clipboard, keeping time, speaker, message and translation.</summary>
        public static string CopyText(JournalLine line)
        {
            string head = string.IsNullOrEmpty(line.Time) ? DisplayLine(line) : $"[{line.Time}] {DisplayLine(line)}";
            return string.IsNullOrWhiteSpace(line.Translation) ? head : $"{head}\n{line.Translation}";
        }

        /// <summary>
        /// Resolves standard UO chat prefixes typed by the player (such as <c>/</c> for party or <c>! </c>
        /// for yell) against the chosen channel. Returns null when nothing remains to send.
        /// </summary>
        public static (TalkChannel Channel, string Text)? PrepareSpeech(TalkChannel selected, string rawText)
        {
            string text = (rawText ?? "").TrimStart();
            if (text.Length == 0)
                return null;

            TalkChannel channel = selected;
            if (text[0] == '/')
            {
                channel = TalkChannel.Party;
                text = text[1..].Trim();
            }
            else if (text[0] == '\\')
            {
                channel = TalkChannel.Guild;
                text = text[1..].Trim();
            }
            else if (text[0] == '|')
            {
                channel = TalkChannel.Alliance;
                text = text[1..].Trim();
            }
            else if (text.StartsWith("; ", StringComparison.Ordinal))
            {
                channel = TalkChannel.Whisper;
                text = text[2..].Trim();
            }
            else if (text.StartsWith("! ", StringComparison.Ordinal))
            {
                channel = TalkChannel.Yell;
                text = text[2..].Trim();
            }
            else if (text.StartsWith(": ", StringComparison.Ordinal))
            {
                channel = TalkChannel.Emote;
                text = text[2..].Trim();
            }
            else
            {
                text = text.TrimEnd();
            }

            return text.Length == 0 ? null : (channel, text);
        }

        /// <summary>Splits long player speech at spaces so the wire limit never drops the tail.</summary>
        public static IReadOnlyList<string> SplitSpeech(string text, int maxLength = MaxSpeechLength)
        {
            var parts = new List<string>();
            string rest = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (rest.Length == 0 || maxLength <= 0)
                return parts;

            while (rest.Length > maxLength)
            {
                int cut = rest.LastIndexOf(' ', maxLength);
                if (cut <= 0)
                    cut = maxLength;
                parts.Add(rest[..cut].TrimEnd());
                rest = rest[cut..].TrimStart();
            }
            if (rest.Length > 0)
                parts.Add(rest);
            return parts;
        }

        /// <summary>Wraps an emote in asterisks unless the player already typed them.</summary>
        public static string FormatEmote(string text)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.Length == 0)
                return "";
            if (trimmed.StartsWith('*') && trimmed.EndsWith('*') && trimmed.Length >= 2)
                return trimmed;
            return $"*{trimmed}*";
        }

        public void SetEntries(IReadOnlyList<JournalLine> entries)
        {
            _all.Clear();
            if (entries != null)
                _all.AddRange(entries);
            Rebuild();
        }

        public void SetKind(JournalKind kind)
        {
            if (Kind == kind)
                return;
            Kind = kind;
            Rebuild();
        }

        public void SetQuery(string query)
        {
            string next = query ?? "";
            if (Query == next)
                return;
            Query = next;
            Rebuild();
        }

        public void Select(long? id)
        {
            long? valid = id is long target && _visible.Any(line => line.Id == target) ? target : null;
            if (SelectedId == valid)
                return;
            SelectedId = valid;
            Version++;
        }

        public void SetChannel(TalkChannel channel)
        {
            if (Channel == channel)
                return;
            Channel = channel;
            Version++;
        }

        public void CycleChannel() => SetChannel(NextChannel(Channel));

        /// <summary>Matches the reply channel to the selected line when that line came from a specific channel.</summary>
        public bool AdoptChannelFromSelection()
        {
            if (SelectedLine is not JournalLine line || ChannelFor(line.Tone) is not TalkChannel match)
                return false;
            SetChannel(match);
            return true;
        }

        public string CopySelected() => SelectedLine is JournalLine line ? CopyText(line) : null;

        public string Summary()
        {
            if (_all.Count == 0)
                return "Vazio";
            if (Kind == JournalKind.All && string.IsNullOrWhiteSpace(Query))
                return Words.Count(_all.Count, "linha", "linhas");
            return $"{Words.Number(_visible.Count)} de {Words.Count(_all.Count, "linha", "linhas")}";
        }

        public (string Title, string Detail) EmptyMessage()
        {
            if (_all.Count == 0)
                return ("Nenhuma mensagem ainda.", "As falas, avisos do sistema e mensagens de grupo aparecem aqui.");
            if (!string.IsNullOrWhiteSpace(Query))
                return ("Nenhuma linha encontrada.", "Tente outras palavras ou limpe a busca com Esc.");
            return ($"Nenhuma mensagem em {KindName(Kind)}.", "Escolha outro filtro acima ou volte para Tudo.");
        }

        /// <summary>Populates representative Portuguese entries, including edge cases, for off-shard cards.</summary>
        public void Sample()
        {
            Kind = JournalKind.All;
            Query = "";
            Channel = TalkChannel.Say;

            long id = 1;
            JournalLine Make(string time, string speaker, string text, JournalTone tone, string translation = null) =>
                new(id++, time, speaker, text, translation, tone, KindOf(tone, speaker));

            var lines = new List<JournalLine>
            {
                Make("19:02", "Sistema", "Você entrou em Rafdônia. A maré do Labirinto vira em breve.", JournalTone.System),
                Make("19:03", "Estalajadeiro", "Boa noite! Há pão fresco, poções de cura e notícias frescas da estrada.", JournalTone.Regular),
                Make("19:04", "Sistema", "Espadas subiu para 80,2 (+0,1).", JournalTone.System),
                Make("19:05", "Você vê", "uma bolsa de couro gasta e cheia de moedas", JournalTone.Label),
                Make("19:06", "Aldous", "Alguém viu o ferreiro perto da praça?", JournalTone.Regular),
                Make("19:07", "Beatriz", "Ele fechou a forja há pouco para buscar minério de ferro.", JournalTone.Regular),
                Make("19:08", "Caio", "*aponta para o portão norte com um gesto lento*", JournalTone.Emote),
                Make("19:09", "[Grupo][Marta]", "Já estou no banco com as ataduras e o pergaminho de retorno.", JournalTone.Party),
                Make("19:10", "[Grupo][Joana]", "Ótimo, encontro você na ponte em dois minutos.", JournalTone.Party),
                Make("19:11", "Sistema", "Você está um pouco mais leve depois de guardar os lingotes.", JournalTone.System),
                Make("19:12", "[Guilda][Henrique]", "Alguém precisa de flechas antes da descida ao segundo andar?", JournalTone.Guild),
                Make("19:13", "[Aliança][Clarice]", "O portal oeste abriu há pouco; levem tochas extras.", JournalTone.Alliance),
                Make("19:14", "Mago Errante", "Kal Ort Por", JournalTone.Spell),
                Make("19:15", "Sombra", "cuidado com o corredor estreito atrás do altar", JournalTone.Whisper),
                Make("19:16", "Guarda da Ponte", "Atenção! O portão fecha ao anoitecer!", JournalTone.Yell),
                Make("19:17", "Viajante", "Good evening, friend! Is the healer still open?", JournalTone.Regular,
                    "Boa noite, amigo! O curandeiro ainda está aberto?"),
                Make("19:18", "Sistema", "Sua habilidade em Cura despertou: 12,0.", JournalTone.System),
                Make("19:19", "Arquivista", "À noite, vovô Kowalsky vê o ímã cair no pé do pinguim queixoso e anota cada ação, coração, poção e feitiço no diário para que nenhuma palavra com acento ou frase comprida demais seja cortada na margem do pergaminho.", JournalTone.Regular),
                Make("19:20", "[Grupo][Marta]", "Pronta! Quando quiser responder, é só digitar aqui embaixo.", JournalTone.Party),
            };

            SetEntries(lines);
            Select(lines[^2].Id);
        }

        private void Rebuild()
        {
            _visible.Clear();
            bool hasQuery = !string.IsNullOrWhiteSpace(Query);
            foreach (JournalLine line in _all)
            {
                if (Kind != JournalKind.All && line.Kind != Kind)
                    continue;
                if (hasQuery && !Matches(line, Query))
                    continue;
                _visible.Add(line);
            }
            if (SelectedId is long id && !_visible.Any(line => line.Id == id))
                SelectedId = null;
            Version++;
        }

        private static bool Matches(JournalLine line, string query)
        {
            string haystack = string.IsNullOrWhiteSpace(line.Translation)
                ? $"{line.Time} {line.Speaker} {line.Text}"
                : $"{line.Time} {line.Speaker} {line.Text} {line.Translation}";
            return Words.Has(haystack, query);
        }
    }
}
