// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The character page: the person in a clean native portrait frame (<see cref="Arch"/>), and on
    /// the scroll beside it what there is to know of the thing picked there, then the person's numbers and
    /// effects. It takes the place of the player's own classic paperdoll and status windows.
    /// </summary>
    internal sealed partial class CharacterPage : PanelPage
    {
        private const ushort LockUpGump = 0x0984;
        private const ushort LockDownGump = 0x0986;
        private const ushort LockLockedGump = 0x082C;

        private static readonly Color HitsColour = new("b8483e");
        private static readonly Color StaminaColour = new("5d4309");
        private static readonly Color ManaColour = new("3f6fc4");

        private readonly CharacterModel _model = new();
        private readonly List<BuffRow> _buffRows = new();

        private Arch _arch;
        private List<DollPiece> _dressed = new();
        private int _dressedAs;

        private Button _warBtn;
        private Label _noticeLabel, _heldLabel;
        private HBoxContainer _itemBar, _handBar;
        private Button _useBtn, _actionsBtn, _takeBtn, _unequipBtn;
        private Button _wearBtn, _storeBtn, _putBackBtn;

        private ScrollContainer _scroll;
        private ItemCard _card;
        private Label _statsCapLabel;
        private Meter _hitsMeter, _staminaMeter, _manaMeter;
        private Label _strValue, _dexValue, _intValue;
        private Button _strLockBtn, _dexLockBtn, _intLockBtn;
        private Label _resPhys, _resFire, _resCold, _resPoison, _resEnergy;
        private Label _damageValue, _weightValue, _goldValue, _followersValue, _luckValue, _tithingValue;
        private Label _bonusLine, _freeLine;
        private Control _freeSection;
        private Label _buffsCountLabel, _buffsEmptyLabel;
        private VBoxContainer _buffsList;

        private Control _focused;
        private string _notice = "";
        private ulong _noticeUntil;

        public CharacterPage() : base(PageId.Character) { }

        public override bool Takes(Gump classic) => classic is StatusGumpBase
            || classic is PaperDollGump && classic.LocalSerial == Client.Game.UO.World.Player?.Serial;

        public override void OpenClassic(World world) => GameActions.OpenPaperdoll(world, world.Player);

        public override IEnumerable<Control> Controls => (_arch?.Spots ?? Enumerable.Empty<Control>()).Concat(new Control[]
        {
            _scroll?.GetVScrollBar(), _strLockBtn, _dexLockBtn, _intLockBtn, _warBtn,
            _useBtn, _unequipBtn, _takeBtn, _actionsBtn, _wearBtn, _storeBtn, _putBackBtn,
        }).Where(control => control != null);

        public override Control Start => _arch.Of(_model.SelectedLayer) ?? _arch.Spots.FirstOrDefault();

        public override void Stood(Control on)
        {
            _focused = on;
            if (_arch.LayerOf(on) is var layer and not EquipLayer.Invalid && layer != _model.SelectedLayer)
                Pick(layer);
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                if (Hand.Item != 0)
                {
                    yield return ("Enter", _model.CanWearHeld() ? "Vestir" : "Devolver");
                    yield return ("Esc", "Devolver");
                    yield break;
                }
                if (_model.SelectedItem() != null)
                {
                    yield return ("Enter", "Usar");
                    yield return ("F", "Ações");
                }
                else
                {
                    yield return ("Enter", "Escolher");
                }
            }
        }

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(0);
            head.AddChild(Parts.Gap());
            head.AddChild(_warBtn = Parts.Press("", ToggleWarMode, 92));
            return head;
        }

        public override int SheetWidth => 336;

        public override Control Beside(Vector2 room, int scale) => _arch = new Arch(room, scale, OnPicked, OnUsed, OnDragged, OpenBag);

        public override Control Build()
        {
            _buffRows.Clear();
            _focused = null;

            VBoxContainer page = Parts.Column(8);

            // One thing under the other with room between them: the thing that was picked, then the person.
            VBoxContainer told = Parts.Column(16);
            told.AddChild(_card = new ItemCard());
            told.AddChild(BuildAttributes());
            told.AddChild(BuildBuffs());
            told.AddChild(BuildResistances());
            told.AddChild(BuildSummary());
            told.AddChild(_freeSection = Section("Sem nada", out VBoxContainer free));
            free.AddChild(_freeLine = Parts.Prose("", UoTheme.Muted));
            var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            pad.AddThemeConstantOverride("margin_right", 10);
            pad.AddChild(told);
            page.AddChild(_scroll = Parts.Scroll(pad));

            page.AddChild(_noticeLabel = Parts.Prose("", UoTheme.Danger));
            _noticeLabel.Visible = false;

            // What can be done with what is picked; with something in the hand, what can be done with that.
            page.AddChild(_itemBar = Parts.Row(4));
            _useBtn = Act(_itemBar, "Usar", UseSelected);
            _unequipBtn = Act(_itemBar, "Tirar", UnequipSelected);
            _takeBtn = Act(_itemBar, "Segurar", TakeSelected);
            _actionsBtn = Act(_itemBar, "Ações", ActionsSelected);
            page.AddChild(_heldLabel = Parts.Prose(""));
            page.AddChild(_handBar = Parts.Row(4));
            _wearBtn = Act(_handBar, "Vestir", WearHeld);
            _storeBtn = Act(_handBar, "Guardar", StoreHeld);
            _putBackBtn = Act(_handBar, "Devolver", PutHeldBack);
            return page;
        }

        private static Button Act(Container bar, string text, Action does)
        {
            Button button = Parts.Press(text, does);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            bar.AddChild(button);
            return button;
        }

        /// <summary>A part of the scroll with a heading, and at the end of its line a number that is about all of it.</summary>
        private static VBoxContainer Section(string name, out VBoxContainer body, Label total = null)
        {
            body = Parts.Column(5);
            HBoxContainer head = Parts.Row(6);
            head.AddChild(Parts.Heading(name));
            if (total != null)
            {
                head.AddChild(Parts.Gap());
                head.AddChild(total);
            }
            body.AddChild(head);
            return body;
        }

        private VBoxContainer BuildAttributes()
        {
            _statsCapLabel = Parts.Text("", UoTheme.Muted);
            VBoxContainer section = Section("Atributos", out VBoxContainer body, _statsCapLabel);

            HBoxContainer vitals = Parts.Row(8);
            vitals.AddChild(_hitsMeter = new Meter(HitsColour, height: 18));
            vitals.AddChild(_staminaMeter = new Meter(StaminaColour, height: 18));
            vitals.AddChild(_manaMeter = new Meter(ManaColour, height: 18));
            body.AddChild(vitals);

            HBoxContainer attributes = Parts.Row(8);
            attributes.AddChild(MakeAttribute("Força", out _strValue, out _strLockBtn, () => CycleLock(StatKind.Strength)));
            attributes.AddChild(MakeAttribute("Destreza", out _dexValue, out _dexLockBtn, () => CycleLock(StatKind.Dexterity)));
            attributes.AddChild(MakeAttribute("Inteligência", out _intValue, out _intLockBtn, () => CycleLock(StatKind.Intelligence)));
            body.AddChild(attributes);
            return section;
        }

        private VBoxContainer BuildBuffs()
        {
            _buffsCountLabel = Parts.Text("", UoTheme.Muted);
            VBoxContainer section = Section("Efeitos", out VBoxContainer body, _buffsCountLabel);
            body.AddChild(_buffsEmptyLabel = Parts.Prose("Nenhum efeito agora.", UoTheme.Muted));
            body.AddChild(_buffsList = Parts.Column(3));
            return section;
        }

        private VBoxContainer BuildResistances()
        {
            VBoxContainer section = Section("Resistências", out VBoxContainer body);
            HBoxContainer row = Parts.Row(4);
            row.AddChild(MakeNumber("Física", out _resPhys, centred: true));
            row.AddChild(MakeNumber("Fogo", out _resFire, centred: true));
            row.AddChild(MakeNumber("Frio", out _resCold, centred: true));
            row.AddChild(MakeNumber("Veneno", out _resPoison, centred: true));
            row.AddChild(MakeNumber("Energia", out _resEnergy, centred: true));
            body.AddChild(row);
            return section;
        }

        private VBoxContainer BuildSummary()
        {
            VBoxContainer section = Section("Combate e carga", out VBoxContainer body);
            var numbers = new GridContainer { Columns = 3, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            numbers.AddThemeConstantOverride("h_separation", 8);
            numbers.AddThemeConstantOverride("v_separation", 6);
            numbers.AddChild(MakeNumber("Dano", out _damageValue));
            numbers.AddChild(MakeNumber("Peso", out _weightValue));
            numbers.AddChild(MakeNumber("Ouro", out _goldValue));
            numbers.AddChild(MakeNumber("Seguidores", out _followersValue));
            numbers.AddChild(MakeNumber("Sorte", out _luckValue));
            numbers.AddChild(MakeNumber("Dízimo", out _tithingValue));
            body.AddChild(numbers);
            body.AddChild(_bonusLine = Parts.Prose("", UoTheme.Muted));
            return section;
        }

        /// <summary>An attribute: its number, and under it the button that says which way it goes.</summary>
        private static VBoxContainer MakeAttribute(string name, out Label value, out Button way, Action turns)
        {
            VBoxContainer box = MakeNumber(name, out value, centred: true, size: 20);
            box.AddChild(way = Parts.Press("", turns));
            return box;
        }

        /// <summary>What a number is of, small, and the number under it.</summary>
        private static VBoxContainer MakeNumber(string name, out Label value, bool centred = false, int size = 16)
        {
            VBoxContainer box = Parts.Column(0);
            Label caption = SmallLabel(name, UoTheme.Muted, 13);
            value = SmallLabel("", UoTheme.Ink, size);
            if (!PlayerFont.Classic)
                value.AddThemeFontOverride("font", GameFont.Bold.Open());
            caption.HorizontalAlignment = value.HorizontalAlignment = centred ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            box.AddChild(caption);
            box.AddChild(value);
            return box;
        }

        private static Label SmallLabel(string text, Color color, int size)
        {
            Label label = Parts.Text(text, color);
            if (!PlayerFont.Classic)
                label.AddThemeFontSizeOverride("font_size", size);
            return label;
        }

        // --- model reading & filling -------------------------------------------------------------------

        public override void Read(World world)
        {
            _model.Reset();
            PlayerMobile player = world?.Player;
            if (player == null)
                return;

            _model.Name = player.Name ?? "";
            _model.Title = player.Title ?? "";
            _model.IsFemale = player.IsFemale;
            _model.InWarMode = player.InWarMode;

            _model.Hits = player.Hits;
            _model.HitsMax = player.HitsMax;
            _model.Stamina = player.Stamina;
            _model.StaminaMax = player.StaminaMax;
            _model.Mana = player.Mana;
            _model.ManaMax = player.ManaMax;

            _model.Strength = player.Strength;
            _model.StrLock = (StatLockState) (byte) player.StrLock;
            _model.Dexterity = player.Dexterity;
            _model.DexLock = (StatLockState) (byte) player.DexLock;
            _model.Intelligence = player.Intelligence;
            _model.IntLock = (StatLockState) (byte) player.IntLock;
            _model.StatsCap = player.StatsCap;

            _model.PhysicalResistance = player.PhysicalResistance;
            _model.MaxPhysicalResistance = player.MaxPhysicResistence;
            _model.FireResistance = player.FireResistance;
            _model.MaxFireResistance = player.MaxFireResistence;
            _model.ColdResistance = player.ColdResistance;
            _model.MaxColdResistance = player.MaxColdResistence;
            _model.PoisonResistance = player.PoisonResistance;
            _model.MaxPoisonResistance = player.MaxPoisonResistence;
            _model.EnergyResistance = player.EnergyResistance;
            _model.MaxEnergyResistance = player.MaxEnergyResistence;

            _model.DamageMin = player.DamageMin;
            _model.DamageMax = player.DamageMax;
            _model.Weight = player.Weight;
            _model.WeightMax = player.WeightMax;
            _model.Gold = player.Gold;
            _model.Luck = player.Luck;
            _model.Followers = player.Followers;
            _model.FollowersMax = player.FollowersMax;
            _model.TithingPoints = player.TithingPoints;

            _model.HitChanceIncrease = player.HitChanceIncrease;
            _model.DefenseChanceIncrease = player.DefenseChanceIncrease;
            _model.MaxDefenseChanceIncrease = player.MaxDefenseChanceIncrease;
            _model.DamageIncrease = player.DamageIncrease;
            _model.SwingSpeedIncrease = player.SwingSpeedIncrease;
            _model.LowerManaCost = player.LowerManaCost;
            _model.LowerReagentCost = player.LowerReagentCost;
            _model.SpellDamageIncrease = player.SpellDamageIncrease;
            _model.FasterCasting = player.FasterCasting;
            _model.FasterCastRecovery = player.FasterCastRecovery;

            Dress(player);

            Item pack = player.FindItemByLayer(Layer.Backpack);
            _model.BackpackSerial = pack is { IsDestroyed: false } ? pack.Serial : 0;

            _model.Held = Hand.Item;
            if (Hand.Item != 0 && Client.Game?.UO?.GameCursor?.ItemHold is { Enabled: true } held)
            {
                _model.HeldName = Hand.Look.Name;
                _model.HeldWearable = held.ItemData.IsWearable;
                _model.HeldLayer = CharacterModel.ParseLayer(held.ItemData.Layer);
            }

            foreach (EquipSlotDef slot in CharacterModel.Slots)
            {
                Item item = player.FindItemByLayer((Layer) (byte) slot.Layer);
                if (item == null || item.IsDestroyed)
                    continue;
                world.OPL.Contains(item.Serial);
                world.OPL.TryGetNameAndData(item.Serial, out _, out string data);
                _model.Equipped[slot.Layer] = new EquipItem(slot.Layer, ItemArt.LookOf(item), data?.Trim() ?? "", item.ItemData.IsContainer);
            }

            long nowTicks = (long) GUO.Time.Ticks;
            foreach (BuffIcon icon in player.BuffIcons.Values)
            {
                if (icon == null)
                    continue;
                long remainingMs = icon.Timer == 0xFFFF_FFFF ? -1 : Math.Max(0, icon.Timer - nowTicks);
                (string name, string details) = CharacterModel.ParseBuffText(icon.Text, FormatBuffType(icon.Type));
                _model.Buffs.Add(new CharacterBuff((short) icon.Type, icon.Graphic, name, details, remainingMs));
            }
            _model.Buffs.Sort((a, b) =>
            {
                if (a.HasDuration != b.HasDuration)
                    return a.HasDuration ? -1 : 1;
                int byTime = a.RemainingMs.CompareTo(b.RemainingMs);
                return byTime != 0 ? byTime : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        /// <summary>What the person is drawn from, found again only when something they wear is another.</summary>
        private void Dress(PlayerMobile player)
        {
            var as_ = new HashCode();
            as_.Add(player.Graphic);
            as_.Add(player.Hue);
            as_.Add(player.IsFemale);
            for (byte layer = 1; layer <= (byte) Layer.Legs; layer++)
                if (player.FindItemByLayer((Layer) layer) is { IsDestroyed: false } item)
                    as_.Add((layer, item.Graphic, item.Hue));
            int now = as_.ToHashCode();
            if (now == _dressedAs && _dressed.Count > 0)
                return;
            (_dressed, _dressedAs) = (Doll.Of(player), now);
        }

        public override void Sample()
        {
            _model.Sample();
            _dressed = Doll.Of(_model.IsFemale, _model.Equipped);
        }

        public override void Fill()
        {
            if (_arch == null)
                return;

            string stance = _model.InWarMode ? "Em guerra" : "Em paz";
            if (_warBtn.Text != stance)
            {
                _warBtn.Text = stance;
                Guise.Warn(_warBtn, _model.InWarMode);
                Parts.Tip(_warBtn, _model.InWarMode ? "Aperte para ficar em paz." : "Aperte para entrar em guerra.");
            }
            FillPicked();
            FillHand();
            FillNotice();
            FillStats();
            FillBuffs();
        }

        /// <summary>The person, and the card and the buttons of what is picked on them.</summary>
        private void FillPicked()
        {
            _model.Settle();
            _arch.Fill(_dressed, _model.Equipped.Values, _model.SelectedLayer, _model.Held, _model.NameText(), _model.TitleText());
            _arch.Backpack.Disabled = _model.BackpackSerial == 0;

            EquipItem? selected = _model.SelectedItem();
            _useBtn.Disabled = _actionsBtn.Disabled = selected == null;
            _takeBtn.Disabled = selected == null || Hand.Full;
            _unequipBtn.Disabled = selected == null || Hand.Full || _model.BackpackSerial == 0;
            if (selected is not { } item)
                _card.Fill("Sem equipamento", "", "", "Solte aqui o que quiser vestir.");
            else
                _card.Fill(string.IsNullOrWhiteSpace(item.Look.Name) ? "Item equipado" : item.Look.Name, CharacterModel.LayerName(item.Layer), item.Details,
                    "Sem outras informações.");

            string free = _model.FreeText();
            _freeSection.Visible = free.Length > 0;
            SetText(_freeLine, free);
        }

        private void FillHand()
        {
            bool holding = _model.Held != 0;
            _itemBar.Visible = !holding;
            _handBar.Visible = _heldLabel.Visible = holding;
            if (!holding)
                return;
            bool canWear = _model.CanWearHeld();
            string name = string.IsNullOrWhiteSpace(_model.HeldName) ? "um item" : _model.HeldName;
            SetText(_heldLabel, canWear ? $"Na mão: {name}." : $"Na mão: {name}. {_model.EquipBlockedReason()}");
            _wearBtn.Disabled = !canWear;
            _storeBtn.Disabled = _model.BackpackSerial == 0;
        }

        private void FillNotice()
        {
            bool show = _notice.Length > 0 && Godot.Time.GetTicksMsec() < _noticeUntil;
            if (!show && _notice.Length > 0)
                _notice = "";
            _noticeLabel.Visible = show;
            if (show)
                SetText(_noticeLabel, _notice);
        }

        private void FillStats()
        {
            SetText(_statsCapLabel, $"Total {_model.StatsCapText()}");

            _hitsMeter.Fill(_model.Hits, Math.Max(1, _model.HitsMax), $"Vida {_model.Hits} / {_model.HitsMax}");
            _staminaMeter.Fill(_model.Stamina, Math.Max(1, _model.StaminaMax), $"Fôlego {_model.Stamina} / {_model.StaminaMax}");
            _manaMeter.Fill(_model.Mana, Math.Max(1, _model.ManaMax), $"Mana {_model.Mana} / {_model.ManaMax}");

            SetText(_strValue, Words.Number(_model.Strength));
            SetText(_dexValue, Words.Number(_model.Dexterity));
            SetText(_intValue, Words.Number(_model.Intelligence));

            FillLock(_strLockBtn, "Força", _model.StrLock);
            FillLock(_dexLockBtn, "Destreza", _model.DexLock);
            FillLock(_intLockBtn, "Inteligência", _model.IntLock);

            SetText(_resPhys, CharacterModel.ResistText(_model.PhysicalResistance, _model.MaxPhysicalResistance));
            SetText(_resFire, CharacterModel.ResistText(_model.FireResistance, _model.MaxFireResistance));
            SetText(_resCold, CharacterModel.ResistText(_model.ColdResistance, _model.MaxColdResistance));
            SetText(_resPoison, CharacterModel.ResistText(_model.PoisonResistance, _model.MaxPoisonResistance));
            SetText(_resEnergy, CharacterModel.ResistText(_model.EnergyResistance, _model.MaxEnergyResistance));

            SetText(_damageValue, _model.DamageText());
            SetText(_weightValue, _model.WeightText());
            _weightValue.AddThemeColorOverride("font_color", _model.Overweight ? UoTheme.Danger : UoTheme.Ink);
            SetText(_goldValue, Words.Number(_model.Gold));
            SetText(_followersValue, _model.FollowersText());
            SetText(_luckValue, Words.Number(_model.Luck));
            SetText(_tithingValue, Words.Number(_model.TithingPoints));

            string bonuses = _model.BonusLine();
            _bonusLine.Visible = bonuses.Length > 0;
            if (bonuses.Length > 0)
                SetText(_bonusLine, bonuses);
        }

        private static void FillLock(Button button, string statName, StatLockState state)
        {
            string text = CharacterModel.LockLabel(state);
            if (button.Text != text)
                button.Text = text;
            ushort gump = state switch
            {
                StatLockState.Up => LockUpGump,
                StatLockState.Down => LockDownGump,
                _ => LockLockedGump,
            };
            button.Icon = UoTheme.GumpTexture(gump);
            Parts.Tip(button, CharacterModel.LockTip(statName, state));
        }

        private void FillBuffs()
        {
            SetText(_buffsCountLabel, _model.BuffCountText());
            bool empty = _model.Buffs.Count == 0;
            _buffsEmptyLabel.Visible = empty;
            Parts.Fill(_buffsList, _buffRows, _model.Buffs, () => new BuffRow(), (row, buff) => row.Fill(buff));
        }

        // --- player actions ----------------------------------------------------------------------------

        private void ToggleWarMode()
        {
            if (Client.Game?.UO?.World is not { InGame: true, Player: { } player })
                return;
            GameActions.ToggleWarMode(player);
        }

        private void OpenBag()
        {
            GamePanel.Follow(PageId.Bag);
        }

        private void CycleLock(StatKind stat)
        {
            if (Client.Game?.UO?.World is not { InGame: true, Player: { } player })
                return;
            StatLockState current = stat switch
            {
                StatKind.Strength => (StatLockState) (byte) player.StrLock,
                StatKind.Dexterity => (StatLockState) (byte) player.DexLock,
                _ => (StatLockState) (byte) player.IntLock,
            };
            StatLockState next = CharacterModel.NextLock(current);
            var guoLock = (Lock) (byte) next;
            // Match classic StatusGumpBase: update player state and send 0xBF 0x1A.
            switch (stat)
            {
                case StatKind.Strength: player.StrLock = guoLock; _model.StrLock = next; break;
                case StatKind.Dexterity: player.DexLock = guoLock; _model.DexLock = next; break;
                default: player.IntLock = guoLock; _model.IntLock = next; break;
            }
            GameActions.ChangeStatLock((byte) stat, guoLock);
            FillStats();
        }

        private void Pick(EquipLayer layer)
        {
            _model.SelectedLayer = layer;
            _scroll.ScrollVertical = 0;
            FillPicked();
        }

        private void OnPicked(EquipLayer layer)
        {
            if (Client.Game?.UO?.World is { InGame: true } world && world.TargetManager.IsTargeting)
            {
                if (_model.Equipped.TryGetValue(layer, out EquipItem item))
                    world.TargetManager.Target(item.Look.Serial);
                return;
            }
            Pick(layer);
        }

        private void OnUsed(EquipLayer layer)
        {
            Pick(layer);
            UseSelected();
        }

        private void OnDragged(EquipLayer layer)
        {
            Pick(layer);
            TakeSelected();
        }

        private void UseSelected()
        {
            if (_model.SelectedItem() is { } item)
                UseItem(item.Look.Serial);
        }

        private static void UseItem(uint serial)
        {
            if (serial == 0 || Client.Game?.UO?.World is not { InGame: true } world)
                return;
            if (world.TargetManager.IsTargeting)
                world.TargetManager.Target(serial);
            else
                GameActions.DoubleClick(world, serial);
        }

        private void UnequipSelected()
        {
            if (_model.SelectedItem() is not { } item || _model.BackpackSerial == 0 || Hand.Full)
                return;
            if (Hand.Take(item.Look.Serial))
            {
                Hand.Into(_model.BackpackSerial);
                SyncHand();
                Fill();
            }
        }

        private void TakeSelected()
        {
            if (_model.SelectedItem() is not { } item || Hand.Full)
                return;
            if (Hand.Take(item.Look.Serial))
            {
                SyncHand();
                Fill();
            }
        }

        private void ActionsSelected()
        {
            if (_model.SelectedItem() is { } item)
                WorldFocus.ActionsOf(item.Look.Serial, byKey: WindowKeys.Pressing);
        }

        private void WearHeld()
        {
            if (Hand.Item == 0)
                return;
            if (!_model.CanWearHeld())
            {
                ShowNotice(_model.EquipBlockedReason());
                return;
            }
            if (Hand.Wear())
            {
                SyncHand();
                Fill();
            }
        }

        private void StoreHeld()
        {
            if (Hand.Item == 0 || _model.BackpackSerial == 0)
                return;
            if (Hand.Into(_model.BackpackSerial))
            {
                SyncHand();
                Fill();
            }
        }

        private void PutHeldBack()
        {
            if (!Hand.Full)
                return;
            Hand.PutBack();
            Hand.Empty();
            SyncHand();
            Fill();
        }

        public override bool Back()
        {
            if (Hand.Full)
            {
                PutHeldBack();
                return true;
            }
            return false;
        }

        public override bool RightClicked(Control on)
        {
            if (_arch.LayerOf(on) is not (var layer and not EquipLayer.Invalid))
                return false;
            Pick(layer);
            ActionsSelected();
            return true;
        }

        public override bool Dropped(Control on)
        {
            if (Hand.Item == 0)
                return false;
            if (on == _putBackBtn)
                return false;
            if (on == _arch.Backpack || on == _storeBtn)
            {
                bool stored = _model.BackpackSerial != 0 && Hand.Into(_model.BackpackSerial);
                if (stored)
                {
                    SyncHand();
                    Fill();
                }
                return stored;
            }
            if (!_model.CanWearHeld())
            {
                ShowNotice(_model.EquipBlockedReason());
                return false;
            }
            bool worn = Hand.Wear();
            if (worn)
            {
                SyncHand();
                Fill();
            }
            return worn;
        }

        public override bool Key(string key, bool shift, bool echo)
        {
            if (echo)
                return false;
            if (key is "Enter" or "KpEnter" && Hand.Item != 0)
            {
                if (!Dropped(_focused))
                    PutHeldBack();
                return true;
            }
            return false;
        }

        public override void Closed()
        {
            _buffRows.Clear();
            _arch = null;
            _focused = null;
        }

        // --- helpers -----------------------------------------------------------------------------------

        private void SyncHand()
        {
            _model.Held = Hand.Item;
            if (Hand.Item != 0 && Client.Game?.UO?.GameCursor?.ItemHold is { Enabled: true } held)
            {
                _model.HeldName = Hand.Look.Name;
                _model.HeldWearable = held.ItemData.IsWearable;
                _model.HeldLayer = CharacterModel.ParseLayer(held.ItemData.Layer);
            }
            else
            {
                _model.HeldName = "";
                _model.HeldWearable = false;
                _model.HeldLayer = EquipLayer.Invalid;
            }
        }

        private void ShowNotice(string text)
        {
            _notice = text ?? "";
            _noticeUntil = Godot.Time.GetTicksMsec() + 3500;
            FillNotice();
        }

        private static void SetText(Label label, string text)
        {
            if (label != null && label.Text != text)
                label.Text = text;
        }

        private static string FormatBuffType(BuffIconType type)
        {
            string raw = type.ToString();
            return System.Text.RegularExpressions.Regex.Replace(raw, "(?<!^)([A-Z])", " $1");
        }

        /// <summary>One active effect row inside the scrollable parchment list.</summary>
        private sealed partial class BuffRow : HBoxContainer
        {
            private readonly TextureRect _icon;
            private readonly Label _name, _time;
            private CharacterBuff _last;
            private bool _hasLast;

            public BuffRow()
            {
                MouseFilter = MouseFilterEnum.Ignore;
                SizeFlagsHorizontal = SizeFlags.ExpandFill;
                CustomMinimumSize = new Vector2(0, 24);
                AddThemeConstantOverride("separation", 6);

                _icon = new TextureRect
                {
                    CustomMinimumSize = new Vector2(20, 20),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                _name = SmallLabel("", UoTheme.Ink, 14);
                _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _name.ClipText = true;
                _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                _name.CustomMinimumSize = new Vector2(1, 0);

                _time = SmallLabel("", UoTheme.Heading, 13);
                _time.SizeFlagsVertical = SizeFlags.ShrinkCenter;

                AddChild(_icon);
                AddChild(_name);
                AddChild(_time);
            }

            public void Fill(CharacterBuff buff)
            {
                if (_hasLast && buff == _last)
                    return;
                bool graphicChanged = !_hasLast || buff.Graphic != _last.Graphic;
                _hasLast = true;
                _last = buff;

                if (graphicChanged)
                {
                    Texture2D texture = buff.Graphic != 0 ? UoTheme.GumpTexture(buff.Graphic) : null;
                    _icon.Texture = texture;
                    _icon.Visible = texture != null;
                }

                SetText(_name, buff.Name);
                string duration = CharacterModel.FormatDuration(buff.RemainingMs);
                _time.Visible = duration.Length > 0;
                SetText(_time, duration);

                string tip = string.IsNullOrWhiteSpace(buff.Details) ? buff.Name : $"{buff.Name}\n{buff.Details}";
                Parts.Tip(this, tip);
            }
        }
    }
}
