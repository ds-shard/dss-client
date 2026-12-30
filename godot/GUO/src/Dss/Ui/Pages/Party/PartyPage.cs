// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;
using GUO.Network;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The character's party: companions with their life, stamina and mana bars, inviting by targeting,
    /// leaving or disbanding, kicking, toggling corpse loot permission, and sending messages to the party.
    /// </summary>
    internal sealed partial class PartyPage : PanelPage
    {
        private static readonly Color HitsColour = new("b8483e"), StaminaColour = new("5d4309"), ManaColour = new("3f6fc4"),
            PoisonInk = new("245e1e"), WhisperTint = new("e0b050", 0.20f);

        private const ulong ConfirmMs = 3500;
        private readonly PartyModel _model = new();
        private readonly List<PartyCompanion> _buffer = new(PartyModel.MaxMembers);
        private readonly List<CompanionRow> _rows = new(PartyModel.MaxMembers);
        private uint _confirmKickSerial;
        private ulong _confirmKickUntil, _confirmDisbandUntil;

        private Label _summary, _inviteLabel;
        private Button _invite, _accept, _decline, _leave, _recipient, _send;
        private CheckBox _loot;
        private LineEdit _message;
        private PanelContainer _inviteBanner, _emptySheet, _listSheet;
        private ScrollContainer _scroll;
        private VBoxContainer _list;
        private HBoxContainer _controlsBar, _messageBar;

        public PartyPage() : base(PageId.Party) { }

        public override bool Takes(Gump classic) => classic is PartyGump;

        public override void OpenClassic(World world) => UIManager.Add(new PartyGump(world,
            Client.Game.ClientBounds.Width / 2 - 272, Client.Game.ClientBounds.Height / 2 - 240, world.Party.CanLoot));

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_invite != null) yield return _invite;
                if (_accept != null) yield return _accept;
                if (_decline != null) yield return _decline;
                if (_scroll != null) yield return _scroll.GetVScrollBar();
                foreach (CompanionRow row in _rows)
                {
                    yield return row.Tell;
                    yield return row.Kick;
                }
                if (_loot != null) yield return _loot;
                if (_leave != null) yield return _leave;
                if (_recipient != null) yield return _recipient;
                if (_message != null) yield return _message;
                if (_send != null) yield return _send;
            }
        }

        public override Control Start
        {
            get
            {
                if (_model.HasInvite && _accept != null)
                    return _accept;
                if (!_model.InParty)
                    return _invite;
                CompanionRow first = _rows.FirstOrDefault(row => row.Visible && row.Tell.Visible);
                return (Control) first?.Tell ?? (Control) _message ?? _loot;
            }
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                yield return ("Enter", _model.InParty ? "Escolher" : _model.HasInvite ? "Responder" : "Chamar");
            }
        }

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(8);
            head.AddChild(_summary = Parts.Text("", UoTheme.Ink));
            head.AddChild(Parts.Gap());
            _invite = Parts.Tip(Parts.Press("Chamar alguém", Invite, 138), "Abre o cursor para apontar outro jogador no mundo.");
            head.AddChild(_invite);
            return head;
        }

        public override Control Build()
        {
            _rows.Clear();
            VBoxContainer page = Parts.Column(6);

            // Pending party invitation from another player.
            HBoxContainer inviteRow = Parts.Row(8);
            inviteRow.AddChild(_inviteLabel = Parts.Prose("", UoTheme.Ink));
            _accept = Parts.Press("Aceitar", AcceptInvite, 78);
            _decline = Parts.Press("Recusar", DeclineInvite, 78, danger: true);
            inviteRow.AddChild(_accept);
            inviteRow.AddChild(_decline);
            _inviteBanner = Parts.Sheet(inviteRow);
            _inviteBanner.SizeFlagsVertical = Control.SizeFlags.Fill;
            _inviteBanner.Visible = false;
            page.AddChild(_inviteBanner);

            // Empty state when the character is not in a party.
            _emptySheet = Parts.Sheet(Parts.Empty(
                "Você não está em um grupo.",
                "Use «Chamar alguém» acima e aponte para outro jogador no mundo."));
            page.AddChild(_emptySheet);

            // Scrollable list of companions with their three bars.
            _list = Parts.Column(0);
            _scroll = Parts.Scroll(_list);
            _listSheet = Parts.Sheet(_scroll);
            page.AddChild(_listSheet);

            // Loot permission and leave/disband button on the stone card below the list.
            _controlsBar = Parts.Row(8);
            _loot = Parts.Tip(Parts.Tick("O grupo pode me saquear", false, ToggleLoot),
                "Permite ou impede que companheiros saqueiem seu corpo.");
            _controlsBar.AddChild(_loot);
            _controlsBar.AddChild(Parts.Gap());
            _leave = Parts.Press("Sair do grupo", Leave, 142, danger: true);
            _controlsBar.AddChild(_leave);
            page.AddChild(_controlsBar);

            // Party message bar: optional private recipient chip, text field, and send button.
            _messageBar = Parts.Row(6);
            _recipient = Parts.Tip(Parts.Press("", ClearWhisper), "Clique para voltar a falar com todo o grupo.");
            _recipient.Visible = false;
            _messageBar.AddChild(_recipient);

            _message = new LineEdit
            {
                Text = _model.Draft,
                PlaceholderText = "Mensagem para o grupo...",
                MaxLength = PartyModel.MaxMessageLength,
                ClearButtonEnabled = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(120, 0),
            };
            _message.TextChanged += text =>
            {
                _model.SetDraft(text);
                UpdateMessageControls();
            };
            _message.TextSubmitted += _ =>
            {
                SendMessage();
                _message.ReleaseFocus();
                GamePanel.ToThePage();
            };
            _messageBar.AddChild(_message);

            _send = Parts.Press("Enviar", SendMessage, 80);
            _messageBar.AddChild(_send);
            page.AddChild(_messageBar);

            return page;
        }

        public override void Read(World world)
        {
            if (world?.Party is not { } party)
                return;
            PlayerMobile player = world.Player;
            uint playerSerial = player?.Serial ?? 0;
            uint leader = party.Leader;
            uint inviter = party.Inviter;
            string inviterName = inviter != 0 ? world.Mobiles.Get(inviter)?.Name ?? "" : "";

            _buffer.Clear();
            if (leader != 0)
            {
                for (int i = 0; i < party.Members.Length; i++)
                {
                    PartyMember member = party.Members[i];
                    if (member == null || member.Serial == 0)
                        continue;
                    Mobile mobile = member.Serial == playerSerial ? player : world.Mobiles.Get(member.Serial);
                    string name = mobile != null && !string.IsNullOrEmpty(mobile.Name) ? mobile.Name : member.Name;
                    var hits = mobile != null && mobile.HitsMax > 0 ? new PartyVital(mobile.Hits, mobile.HitsMax, true) : default;
                    var stamina = mobile != null && mobile.StaminaMax > 0 ? new PartyVital(mobile.Stamina, mobile.StaminaMax, true) : default;
                    var mana = mobile != null && mobile.ManaMax > 0 ? new PartyVital(mobile.Mana, mobile.ManaMax, true) : default;
                    _buffer.Add(new PartyCompanion(
                        member.Serial, name, member.Serial == playerSerial, member.Serial == leader,
                        InSight: mobile != null,
                        IsDead: mobile?.IsDead ?? false,
                        IsPoisoned: mobile?.IsPoisoned ?? false,
                        IsParalyzed: mobile?.IsParalyzed ?? false,
                        IsYellowHits: mobile?.IsYellowHits ?? false,
                        hits, stamina, mana));
                }
            }
            _model.Update(playerSerial, leader, inviter, inviterName, party.CanLoot, _buffer);
        }

        public override void Sample() => _model.LoadSample();

        public override void Fill()
        {
            string summary = _model.Summary();
            if (_summary.Text != summary)
                _summary.Text = summary;

            _invite.Disabled = !_model.CanInvite;
            Parts.Tip(_invite, _model.CanInvite
                ? "Abre o cursor para apontar outro jogador no mundo."
                : _model.InParty && !_model.IsPlayerLeader
                    ? "Só quem lidera o grupo pode chamar alguém."
                    : "O grupo já atingiu o limite de companheiros.");

            _inviteBanner.Visible = _model.HasInvite;
            if (_model.HasInvite)
            {
                string prompt = _model.InvitePrompt();
                if (_inviteLabel.Text != prompt)
                    _inviteLabel.Text = prompt;
            }

            bool inParty = _model.InParty;
            _emptySheet.Visible = !inParty;
            _listSheet.Visible = inParty;
            _controlsBar.Visible = inParty;
            _messageBar.Visible = inParty;

            if (inParty)
            {
                ulong now = Godot.Time.GetTicksMsec();
                if (_confirmKickSerial != 0 && now >= _confirmKickUntil)
                    _confirmKickSerial = 0;
                if (_confirmDisbandUntil != 0 && now >= _confirmDisbandUntil)
                    _confirmDisbandUntil = 0;

                Parts.Fill(_list, _rows, _model.Members,
                    () => new CompanionRow(StartWhisper, Kick),
                    (row, member) => row.Fill(
                        member,
                        _model.CanWhisper(member),
                        _model.CanKick(member),
                        _model.WhisperTo == member.Serial,
                        _confirmKickSerial == member.Serial && now < _confirmKickUntil));

                if (_loot.ButtonPressed != _model.CanLoot)
                    _loot.SetPressedNoSignal(_model.CanLoot);

                string leaveText = _model.IsPlayerLeader && _confirmDisbandUntil > now ? "Confirmar?" : _model.LeaveCaption;
                if (_leave.Text != leaveText)
                    _leave.Text = leaveText;
            }
            else if (_message.Text.Length > 0)
            {
                _message.Text = "";
            }

            UpdateMessageControls();
        }

        public override bool Back()
        {
            if (_confirmKickSerial != 0 || _confirmDisbandUntil != 0)
            {
                _confirmKickSerial = 0;
                _confirmDisbandUntil = 0;
                Fill();
                return true;
            }
            if (_model.WhisperTo != 0)
            {
                _model.ClearWhisper();
                return true;
            }
            if (_message != null && _message.Text.Length > 0)
            {
                _message.Text = "";
                _model.SetDraft("");
                return true;
            }
            return false;
        }

        public override void Closed()
        {
            _rows.Clear();
            _confirmKickSerial = 0;
            _confirmDisbandUntil = 0;
            _summary = _inviteLabel = null;
            _invite = _accept = _decline = _leave = _recipient = _send = null;
            _loot = null;
            _message = null;
            _inviteBanner = _emptySheet = _listSheet = null;
            _scroll = null;
            _list = null;
            _controlsBar = _messageBar = null;
        }

        // --- actions (classic 0xBF 0x06 party protocol) --------------------------------------------------

        private void Invite()
        {
            if (!_model.CanInvite || Client.Game?.UO?.World is not { InGame: true })
                return;
            // Close the panel so the player can click another character in the world with the target cursor.
            GamePanel.Shut(Id);
            GameActions.RequestPartyInviteByTarget();
        }

        private void AcceptInvite()
        {
            if (Client.Game?.UO?.World is not { InGame: true } world || world.Party.Inviter == 0 || world.Party.Leader != 0)
                return;
            uint inviter = world.Party.Inviter;
            GameActions.RequestPartyAccept(inviter);
            world.Party.Leader = inviter;
            world.Party.Inviter = 0;
        }

        private void DeclineInvite()
        {
            if (Client.Game?.UO?.World is not { InGame: true } world || world.Party.Inviter == 0 || world.Party.Leader != 0)
                return;
            uint inviter = world.Party.Inviter;
            NetClient.Socket.Send_PartyDecline(inviter);
            world.Party.Inviter = 0;
            UIManager.GetGump<PartyInviteGump>()?.Dispose();
        }

        private void ToggleLoot(bool allow)
        {
            if (!_model.CanToggleLoot || Client.Game?.UO?.World is not { InGame: true } world || world.Party.Leader == 0)
                return;
            world.Party.CanLoot = allow;
            _model.SetCanLoot(allow);
            GameActions.RequestPartyLootState(allow);
        }

        private void Leave()
        {
            if (!_model.CanLeave || Client.Game?.UO?.World is not { InGame: true } world || world.Party.Leader == 0)
                return;
            if (_model.IsPlayerLeader)
            {
                ulong now = Godot.Time.GetTicksMsec();
                if (now >= _confirmDisbandUntil)
                {
                    _confirmDisbandUntil = now + ConfirmMs;
                    _confirmKickSerial = 0;
                    Fill();
                    return;
                }
                _confirmDisbandUntil = 0;
            }
            GameActions.RequestPartyQuit(world.Player);
        }

        private void Kick(uint serial)
        {
            if (serial == 0 || !_model.IsPlayerLeader || Client.Game?.UO?.World is not { InGame: true } world || world.Party.Leader == 0)
                return;
            ulong now = Godot.Time.GetTicksMsec();
            if (_confirmKickSerial != serial || now >= _confirmKickUntil)
            {
                _confirmKickSerial = serial;
                _confirmKickUntil = now + ConfirmMs;
                _confirmDisbandUntil = 0;
                Fill();
                return;
            }
            _confirmKickSerial = 0;
            GameActions.RequestPartyRemoveMember(serial);
        }

        private void StartWhisper(uint serial)
        {
            _model.SetWhisperTo(serial);
            Fill();
            _message?.GrabFocus();
        }

        private void ClearWhisper()
        {
            _model.ClearWhisper();
            Fill();
        }

        private void SendMessage()
        {
            if (!_model.TryTakeMessage(out string text, out uint toSerial))
            {
                _message?.GrabFocus();
                return;
            }
            if (_message != null)
                _message.Text = "";
            UpdateMessageControls();
            if (Client.Game?.UO?.World is { InGame: true } world && world.Party.Leader != 0)
                GameActions.SayParty(text, toSerial);
        }

        private void UpdateMessageControls()
        {
            if (_message == null)
                return;
            string badge = _model.RecipientBadge;
            _recipient.Visible = badge.Length > 0;
            if (_recipient.Visible && _recipient.Text != badge)
                _recipient.Text = badge;

            string placeholder = _model.MessagePlaceholder;
            if (_message.PlaceholderText != placeholder)
                _message.PlaceholderText = placeholder;
        }

        // --- one companion row inside the parchment sheet ------------------------------------------------

        private sealed partial class CompanionRow : PanelContainer
        {
            private readonly Label _name, _tags;
            private readonly Meter _hits, _stamina, _mana;
            private readonly StyleBoxEmpty _plain = new();
            private readonly StyleBoxFlat _whisperBox = new() { BgColor = WhisperTint, AntiAliasing = false };

            private uint _serial;
            private PartyCompanion _last;
            private bool _hasLast, _lastCanWhisper, _lastCanKick, _lastWhispering, _lastConfirming;

            public Button Tell { get; }
            public Button Kick { get; }

            public CompanionRow(Action<uint> onTell, Action<uint> onKick)
            {
                MouseFilter = MouseFilterEnum.Ignore;
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                AddThemeStyleboxOverride("panel", _plain);

                VBoxContainer box = Parts.Column(3);
                var pad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                pad.AddThemeConstantOverride("margin_left", 6);
                pad.AddThemeConstantOverride("margin_right", 6);
                pad.AddThemeConstantOverride("margin_top", 4);
                pad.AddThemeConstantOverride("margin_bottom", 4);
                pad.AddChild(box);
                AddChild(pad);

                HBoxContainer top = Parts.Row(6);
                _name = Parts.Text("", UoTheme.Ink);
                if (!PlayerFont.Classic)
                    _name.AddThemeFontOverride("font", GameFont.Bold.Open());
                _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _name.ClipText = true;
                _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                _name.CustomMinimumSize = new Vector2(80, 0);
                top.AddChild(_name);

                _tags = Parts.Text("", UoTheme.Heading);
                top.AddChild(_tags);

                Tell = Parts.Tip(Parts.Press("Falar", () => onTell(_serial), 66), "Mandar mensagem privada para este companheiro.");
                top.AddChild(Tell);

                Kick = Parts.Tip(Parts.Press("Expulsar", () => onKick(_serial), 88, danger: true), "Tirar este companheiro do grupo.");
                top.AddChild(Kick);
                box.AddChild(top);

                HBoxContainer bars = Parts.Row(6);
                bars.AddChild(_hits = new Meter(HitsColour));
                bars.AddChild(_stamina = new Meter(StaminaColour));
                bars.AddChild(_mana = new Meter(ManaColour));
                box.AddChild(bars);

                var rule = new HSeparator { MouseFilter = MouseFilterEnum.Ignore };
                rule.AddThemeConstantOverride("separation", 2);
                box.AddChild(rule);
            }

            public void Fill(PartyCompanion member, bool canWhisper, bool canKick, bool whispering, bool confirmingKick)
            {
                if (_hasLast && member == _last && canWhisper == _lastCanWhisper && canKick == _lastCanKick
                    && whispering == _lastWhispering && confirmingKick == _lastConfirming)
                    return;
                _hasLast = true;
                _last = member;
                _lastCanWhisper = canWhisper;
                _lastCanKick = canKick;
                _lastWhispering = whispering;
                _lastConfirming = confirmingKick;
                _serial = member.Serial;

                _name.Text = PartyModel.DisplayName(member.Name);
                _name.AddThemeColorOverride("font_color", member.IsDead || !member.InSight ? UoTheme.Muted : UoTheme.Ink);

                string tags = PartyModel.Tags(member);
                _tags.Visible = tags.Length > 0;
                _tags.Text = tags;
                _tags.AddThemeColorOverride("font_color", TagColour(member));

                Tell.Visible = canWhisper;
                Kick.Visible = canKick;
                string kickText = confirmingKick ? "Confirmar?" : "Expulsar";
                if (Kick.Text != kickText)
                    Kick.Text = kickText;
                AddThemeStyleboxOverride("panel", whispering ? _whisperBox : _plain);

                (float hitsRatio, string hitsText) = PartyModel.Bar(PartyVitalKind.Hits, member);
                _hits.Fill(hitsRatio, hitsText);
                (float stamRatio, string stamText) = PartyModel.Bar(PartyVitalKind.Stamina, member);
                _stamina.Fill(stamRatio, stamText);
                (float manaRatio, string manaText) = PartyModel.Bar(PartyVitalKind.Mana, member);
                _mana.Fill(manaRatio, manaText);
            }

            private static Color TagColour(PartyCompanion member) => member switch
            {
                { IsDead: true } => UoTheme.Danger,
                { InSight: false } => UoTheme.Muted,
                { IsPoisoned: true } => PoisonInk,
                _ => UoTheme.Heading,
            };
        }
    }
}
