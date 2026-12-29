// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Configuration;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;
using GUO.Resources;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// What was said and what happened, with filters by kind, search, copying a line, and replying
    /// from the same page. Replaces the classic journal gump when the panel is on.
    /// </summary>
    internal sealed class JournalPage : PanelPage
    {
        private const string FilterKept = "diario.filtro";
        private const ulong CopiedNoticeMs = 2200;

        private readonly JournalModel _model = new();
        private readonly List<JournalRow> _rows = new();

        private LineEdit _search, _talk;
        private Label _count, _notice;
        private PartTabs _tabs;
        private Button _target, _look, _reply, _copy, _channel, _send;
        private ScrollContainer _scroll;
        private VBoxContainer _list, _empty;
        private Label _emptyHead, _emptyDetail;

        private int _drawnVersion = -1;
        private int _lastEntryCount = -1;
        private long _lastEntryId = -1;
        private int _lastTranslationRevision = -1;
        private int _lastIgnoredCount = -1;
        private int _lastVisibleCount = -1;
        private long _lastVisibleTailId = -1;
        private bool _follow = true;
        private int _placedScroll = -1;
        private ulong _noticeUntil;
        private string _noticeText = "";

        public JournalPage() : base(PageId.Journal)
        {
            if (Enum.TryParse(Remembered.Get(FilterKept), out JournalKind saved) && Enum.IsDefined(saved))
                _model.SetKind(saved);
        }

        public override bool Takes(Gump classic) => classic is JournalGump or ResizableJournal;

        public override void OpenClassic(World world) => GameActions.OpenJournal(world);

        public override LineEdit Search => _search;

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_search != null) yield return _search;
                if (_tabs != null)
                    foreach (Button tab in _tabs.Tabs)
                        yield return tab;
                if (_target != null && _target.Visible) yield return _target;
                if (_look != null && _look.Visible) yield return _look;
                if (_reply != null && _reply.Visible) yield return _reply;
                if (_copy != null) yield return _copy;
                if (_scroll != null) yield return _scroll.GetVScrollBar();
                foreach (JournalRow row in _rows)
                    yield return row;
                if (_channel != null) yield return _channel;
                if (_talk != null) yield return _talk;
                if (_send != null) yield return _send;
            }
        }

        public override Control Start => SelectedRow() ?? VisibleRows().LastOrDefault() ?? (Control) _talk;

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                yield return ("Enter", "Copiar linha");
                yield return ("Y", "Falar");
            }
        }

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(8);
            _search = Parts.Search(_model.Query, query =>
            {
                _follow = true;
                _model.SetQuery(query);
                Fill();
            }, "Procurar no diário...");
            head.AddChild(_search);

            _count = Parts.Text("", UoTheme.Ink);
            _count.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            head.AddChild(_count);
            return head;
        }

        public override Control Build()
        {
            _rows.Clear();
            _drawnVersion = -1;
            _lastEntryCount = -1;
            _lastEntryId = -1;
            _lastTranslationRevision = -1;
            _lastIgnoredCount = -1;
            _lastVisibleCount = -1;
            _lastVisibleTailId = -1;
            _follow = true;
            _placedScroll = -1;

            VBoxContainer page = Parts.Column(6);

            HBoxContainer bar = Parts.Row(6);
            _tabs = new PartTabs(JournalModel.Kinds.Select(JournalModel.KindName), index =>
            {
                JournalKind next = JournalModel.Kinds[index];
                _follow = true;
                _model.SetKind(next);
                Remembered.Set(FilterKept, next.ToString());
                Fill();
            });
            bar.AddChild(_tabs);
            bar.AddChild(Parts.Gap());

            _notice = Parts.Text("", UoTheme.Ink);
            _notice.Visible = false;
            bar.AddChild(_notice);

            _target = Parts.Tip(Parts.Press("Mirar", TargetSelected, 64), "Seleciona quem falou como alvo");
            _look = Parts.Tip(Parts.Press("Olhar", LookSelected, 62), "Examina quem falou");
            _reply = Parts.Tip(Parts.Press("Responder", FocusTalk, 84), "Responde no canal de quem falou");
            _target.Visible = _look.Visible = _reply.Visible = false;
            bar.AddChild(_target);
            bar.AddChild(_look);
            bar.AddChild(_reply);

            _copy = Parts.Tip(Parts.Press("Copiar", CopySelected, 68), "Copia a linha selecionada (ou Enter na linha)");
            bar.AddChild(_copy);
            page.AddChild(bar);

            _list = Parts.Column(0);
            _empty = Parts.Empty("", " ");
            _emptyHead = (Label) _empty.GetChild(0);
            _emptyDetail = (Label) _empty.GetChild(1);
            _empty.Visible = false;
            _list.AddChild(_empty);

            _scroll = Parts.Scroll(_list);
            VScrollBar scrollBar = _scroll.GetVScrollBar();
            scrollBar.ValueChanged += _ => OnScrollValueChanged();
            scrollBar.Changed += OnScrollRangeChanged;
            page.AddChild(Parts.Sheet(_scroll));

            HBoxContainer talkBar = Parts.Row(6);
            _channel = Parts.Tip(Parts.Press("", () =>
            {
                _model.CycleChannel();
                Fill();
            }, 150), "Troca o canal da fala (Falar, Grupo, Guilda, Aliança, Sussurrar, Gritar, Ação)");
            talkBar.AddChild(_channel);

            _talk = new LineEdit
            {
                PlaceholderText = "Escreva para falar... (Enter envia)",
                MaxLength = 250,
                ClearButtonEnabled = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(140, 0),
            };
            _talk.TextChanged += _ => UpdateSendState();
            _talk.TextSubmitted += _ => SubmitSpeech();
            talkBar.AddChild(_talk);

            _send = Parts.Press("Enviar", SubmitSpeech, 76);
            talkBar.AddChild(_send);
            page.AddChild(talkBar);

            return page;
        }

        public override Control Toward(Control from, int dx, int dy)
        {
            List<JournalRow> visible = VisibleRows();
            if (from is JournalRow r)
            {
                // Parts.Fill reuses row controls across filter changes, so follow the selected entry if the row was recycled.
                JournalRow anchor = (r.EntryId == _model.SelectedId ? r : SelectedRow()) ?? r;
                int rowIndex = visible.IndexOf(anchor);
                if (rowIndex >= 0)
                {
                    if (dy < 0)
                        return rowIndex > 0 ? visible[rowIndex - 1] : FirstActiveTab();
                    if (dy > 0)
                        return rowIndex + 1 < visible.Count ? visible[rowIndex + 1] : _talk;
                    if (dx > 0)
                        return FirstActionButton() ?? from;
                    return null; // Left reaches the panel rail
                }
            }

            if (_tabs != null && _tabs.Tabs.Contains(from as Button))
            {
                if (dy > 0)
                    return visible.FirstOrDefault() ?? (Control) _talk;
                if (dy < 0)
                    return _search;
                return null;
            }

            if (from == _target || from == _look || from == _reply || from == _copy)
            {
                if (dy > 0)
                    return SelectedRow() ?? visible.LastOrDefault() ?? (Control) _talk;
                if (dy < 0)
                    return _search;
                List<Button> actions = ActionButtons();
                int idx = actions.IndexOf((Button) from);
                if (idx >= 0)
                {
                    if (dx > 0 && idx + 1 < actions.Count)
                        return actions[idx + 1];
                    if (dx < 0 && idx > 0)
                        return actions[idx - 1];
                }
                return null;
            }

            if (from == _channel || from == _talk || from == _send)
            {
                if (dy < 0)
                    return visible.LastOrDefault() ?? FirstActiveTab();
                if (dx > 0)
                    return from == _channel ? _talk : from == _talk && !_send.Disabled ? _send : from;
                if (dx < 0)
                    return from == _send ? _talk : from == _talk ? _channel : null;
                return from;
            }

            return null;
        }

        public override void Stood(Control on)
        {
            if (on is JournalRow row && row.EntryId != _model.SelectedId)
            {
                _model.Select(row.EntryId);
                Fill();
            }
        }

        public override bool Key(string key, bool shift, bool echo)
        {
            if (echo || shift)
                return false;
            if (key == "Y")
            {
                FocusTalk();
                return true;
            }
            return false;
        }

        public override bool Back()
        {
            if (!string.IsNullOrEmpty(_model.Query))
            {
                _model.SetQuery("");
                if (_search != null)
                    _search.Text = "";
                _follow = true;
                return true;
            }
            if (_model.Kind != JournalKind.All)
            {
                _model.SetKind(JournalKind.All);
                Remembered.Set(FilterKept, JournalKind.All.ToString());
                _follow = true;
                return true;
            }
            return false;
        }

        public override void Read(World world)
        {
            var entries = JournalManager.Entries;
            int count = entries.Count;
            long tailId = count > 0 ? entries[count - 1]?.Id ?? -1 : -1;
            int translationRev = JournalManager.TranslationRevision;
            int ignoredCount = world.IgnoreManager.IgnoredCharsList.Count;

            if (count == _lastEntryCount && tailId == _lastEntryId
                && translationRev == _lastTranslationRevision && ignoredCount == _lastIgnoredCount)
                return;

            _lastEntryCount = count;
            _lastEntryId = tailId;
            _lastTranslationRevision = translationRev;
            _lastIgnoredCount = ignoredCount;

            var snapshot = new List<JournalLine>(count);
            for (int i = 0; i < count; i++)
            {
                JournalEntry entry = entries[i];
                if (entry == null)
                    continue;
                if (!string.IsNullOrEmpty(entry.Name) && world.IgnoreManager.IgnoredCharsList.Contains(entry.Name))
                    continue;

                JournalTone tone = ToneOf(entry);
                string speaker = entry.Name ?? "";
                snapshot.Add(new JournalLine(
                    entry.Id,
                    entry.Time.ToString("HH:mm"),
                    speaker,
                    entry.Text ?? "",
                    entry.Translation,
                    tone,
                    JournalModel.KindOf(tone, speaker),
                    entry.Serial));
            }
            _model.SetEntries(snapshot);
        }

        public override void Sample()
        {
            _model.Sample();
            _follow = true;
        }

        public override void Fill()
        {
            if (_list == null)
                return;

            UpdateNotice();
            UpdateSendState();

            if (_drawnVersion == _model.Version)
                return;
            _drawnVersion = _model.Version;

            _tabs.Open((int) _model.Kind);
            _count.Text = _model.Summary();
            _channel.Text = $"Canal: {JournalModel.ChannelName(_model.Channel)}";
            _copy.Disabled = _model.SelectedLine == null;
            UpdateSpeakerActions();

            IReadOnlyList<JournalLine> visible = _model.Visible;
            Parts.Fill(_list, _rows, visible, () => new JournalRow(OnRowPressed),
                (row, line) => row.Fill(line, line.Id == _model.SelectedId));

            bool empty = visible.Count == 0;
            _empty.Visible = empty;
            if (empty)
            {
                (string title, string detail) = _model.EmptyMessage();
                _emptyHead.Text = title;
                _emptyDetail.Text = detail;
            }

            long tailId = visible.Count > 0 ? visible[^1].Id : -1;
            bool listChanged = visible.Count != _lastVisibleCount || tailId != _lastVisibleTailId;
            _lastVisibleCount = visible.Count;
            _lastVisibleTailId = tailId;

            if (_follow && listChanged && !empty)
                ScrollToBottomSoon();
        }

        public override void Closed()
        {
            _rows.Clear();
            _search = _talk = null;
            _count = _notice = _emptyHead = _emptyDetail = null;
            _tabs = null;
            _target = _look = _reply = _copy = _channel = _send = null;
            _scroll = null;
            _list = _empty = null;
            _drawnVersion = -1;
            _lastEntryCount = -1;
            _lastEntryId = -1;
            _lastTranslationRevision = -1;
            _lastIgnoredCount = -1;
            _lastVisibleCount = -1;
            _lastVisibleTailId = -1;
            _placedScroll = -1;
        }

        private void OnRowPressed(JournalRow row)
        {
            bool wasSelected = _model.SelectedId == row.EntryId;
            _model.Select(row.EntryId);
            Fill();
            if (WindowKeys.Pressing || wasSelected)
                CopySelected();
        }

        private void UpdateSpeakerActions()
        {
            if (_target == null || _look == null || _reply == null)
                return;
            JournalLine? line = _model.SelectedLine;
            World world = ShardPane.Staged == null ? Client.Game?.UO?.World : null;
            uint playerSerial = world?.Player?.Serial ?? 0;
            bool inView = line is { Serial: > 0 } l
                && world != null
                && world.Mobiles.TryGetValue(l.Serial, out Mobile mob)
                && !mob.IsDestroyed;
            SpeakerOffer offer = JournalModel.Offer(line, playerSerial, inView);

            _target.Visible = _look.Visible = _reply.Visible = offer.Visible;
            _target.Disabled = !offer.CanTarget;
            _look.Disabled = !offer.CanLook;
            _reply.Disabled = !offer.CanReply;

            string targetTip = offer.CanTarget ? "Seleciona quem falou como alvo" : offer.Status;
            string lookTip = offer.CanLook ? "Examina quem falou" : offer.Status;
            Parts.Tip(_target, targetTip);
            Parts.Tip(_look, lookTip);
            if (offer.Visible && !string.IsNullOrEmpty(offer.Status) && Godot.Time.GetTicksMsec() >= _noticeUntil)
            {
                _notice.Text = offer.Status;
                _notice.Visible = true;
            }
        }

        private void TargetSelected()
        {
            if (_model.SelectedLine is not { Serial: > 0 } line || Client.Game?.UO?.World is not { InGame: true } world)
                return;
            if (!world.Mobiles.TryGetValue(line.Serial, out Mobile mob) || mob.IsDestroyed)
            {
                ShowNotice($"{line.Speaker.Trim()} está fora de vista.");
                UpdateSpeakerActions();
                return;
            }
            if (world.TargetManager.IsTargeting)
                world.TargetManager.Target(line.Serial);
            else
                world.TargetManager.LastTargetInfo.SetEntity(line.Serial);
            ShowNotice($"Alvo: {line.Speaker.Trim()}");
        }

        private void LookSelected()
        {
            if (_model.SelectedLine is not { Serial: > 0 } line || Client.Game?.UO?.World is not { InGame: true } world)
                return;
            if (!world.Mobiles.TryGetValue(line.Serial, out Mobile mob) || mob.IsDestroyed)
            {
                ShowNotice($"{line.Speaker.Trim()} está fora de vista.");
                UpdateSpeakerActions();
                return;
            }
            GameActions.SingleClick(world, line.Serial);
            GameActions.RequestMobileStatus(world, line.Serial);
        }

        private List<Button> ActionButtons()
        {
            var buttons = new List<Button>(4);
            if (_target is { Visible: true, Disabled: false }) buttons.Add(_target);
            if (_look is { Visible: true, Disabled: false }) buttons.Add(_look);
            if (_reply is { Visible: true, Disabled: false }) buttons.Add(_reply);
            if (_copy is { Disabled: false }) buttons.Add(_copy);
            return buttons;
        }

        private Control FirstActionButton() => ActionButtons().FirstOrDefault();

        private void CopySelected()
        {
            string copied = _model.CopySelected();
            if (string.IsNullOrEmpty(copied))
                return;
            if (ShardPane.Staged == null)
                DisplayServer.ClipboardSet(copied);
            ShowNotice("Copiado!");
        }

        private void FocusTalk()
        {
            if (_talk == null)
                return;
            if (_model.AdoptChannelFromSelection())
                Fill();
            _talk.GrabFocus();
            _talk.CaretColumn = _talk.Text.Length;
        }

        private void SubmitSpeech()
        {
            if (_talk == null)
                return;
            var prepared = JournalModel.PrepareSpeech(_model.Channel, _talk.Text);
            if (prepared is not { } speech)
            {
                _talk.ReleaseFocus();
                GamePanel.ToThePage();
                return;
            }

            _talk.Text = "";
            UpdateSendState();
            _follow = true;

            if (ShardPane.Staged != null || Client.Game?.UO?.World is not { InGame: true } world)
                return;

            SendSpeech(world, speech.Channel, speech.Text);
        }

        private static void SendSpeech(World world, TalkChannel channel, string text)
        {
            Profile profile = ProfileManager.CurrentProfile;
            foreach (string part in JournalModel.SplitSpeech(text))
            {
                switch (channel)
                {
                    case TalkChannel.Say:
                        GameActions.Say(part, profile.SpeechHue, MessageType.Regular);
                        break;
                    case TalkChannel.Whisper:
                        GameActions.Say(part, profile.WhisperHue, MessageType.Whisper);
                        break;
                    case TalkChannel.Yell:
                        GameActions.Say(part, profile.YellHue, MessageType.Yell);
                        break;
                    case TalkChannel.Emote:
                        GameActions.Say(JournalModel.FormatEmote(part), profile.EmoteHue, MessageType.Emote);
                        break;
                    case TalkChannel.Party:
                        if (world.Party.Leader != 0)
                            GameActions.SayParty(part, 0);
                        else
                            GameActions.Print(world, string.Format(ResGumps.NoteToSelf0, part), 0, MessageType.System, 3, false);
                        break;
                    case TalkChannel.Guild:
                        GameActions.Say(part, profile.GuildMessageHue, MessageType.Guild);
                        break;
                    case TalkChannel.Alliance:
                        GameActions.Say(part, profile.AllyMessageHue, MessageType.Alliance);
                        break;
                }
            }
        }

        private static JournalTone ToneOf(JournalEntry entry)
        {
            if (entry.TextType == TextType.SYSTEM)
                return JournalTone.System;
            if (entry.TextType == TextType.CLIENT)
                return JournalTone.Client;
            return entry.MessageType switch
            {
                MessageType.Party => JournalTone.Party,
                MessageType.Guild => JournalTone.Guild,
                MessageType.Alliance => JournalTone.Alliance,
                MessageType.Whisper => JournalTone.Whisper,
                MessageType.Yell => JournalTone.Yell,
                MessageType.Emote => JournalTone.Emote,
                MessageType.System or MessageType.GmChat => JournalTone.System,
                MessageType.Label or MessageType.Focus => JournalTone.Label,
                MessageType.Spell or MessageType.Limit3Spell => JournalTone.Spell,
                _ => entry.TextType == TextType.GUILD_ALLY ? JournalTone.Guild : JournalTone.Regular,
            };
        }

        private void UpdateSendState()
        {
            if (_send != null && _talk != null)
                _send.Disabled = string.IsNullOrWhiteSpace(_talk.Text);
        }

        private void ShowNotice(string text)
        {
            _noticeText = text;
            _noticeUntil = Godot.Time.GetTicksMsec() + CopiedNoticeMs;
            UpdateNotice();
        }

        private void UpdateNotice()
        {
            if (_notice == null)
                return;
            bool active = _noticeText.Length > 0 && Godot.Time.GetTicksMsec() < _noticeUntil;
            _notice.Visible = active;
            if (active)
                _notice.Text = _noticeText;
            else
                _noticeText = "";
        }

        private void OnScrollValueChanged()
        {
            if (_scroll == null)
                return;
            if (_placedScroll >= 0 && _scroll.ScrollVertical != _placedScroll)
            {
                VScrollBar bar = _scroll.GetVScrollBar();
                _follow = _scroll.ScrollVertical >= bar.MaxValue - bar.Page - 4;
            }
            _placedScroll = _scroll.ScrollVertical;
        }

        private void OnScrollRangeChanged()
        {
            if (_follow)
                ScrollToBottomSoon();
        }

        private void ScrollToBottomSoon()
        {
            ScrollContainer scroll = _scroll;
            Callable.From(() =>
            {
                if (scroll == null || !GodotObject.IsInstanceValid(scroll) || !_follow)
                    return;
                VScrollBar bar = scroll.GetVScrollBar();
                int bottom = Math.Max(0, (int) Math.Ceiling(bar.MaxValue - bar.Page));
                _placedScroll = bottom;
                scroll.ScrollVertical = bottom;
            }).CallDeferred();
        }

        private List<JournalRow> VisibleRows() => _rows.Where(row => row.Visible).ToList();

        private JournalRow SelectedRow() => _model.SelectedId is long id
            ? _rows.FirstOrDefault(row => row.Visible && row.EntryId == id)
            : null;

        private Control FirstActiveTab() => _tabs?.Tabs.FirstOrDefault(tab => !tab.Disabled) ?? (Control) _copy;
    }
}
