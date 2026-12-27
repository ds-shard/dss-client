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
    /// The character page: wearable equipment slots, backpack shortcut, attributes, stat locks,
    /// resistances, combat summary and active effects (buffs). Replaces the player's own classic
    /// paperdoll and status windows.
    /// </summary>
    internal sealed partial class CharacterPage : PanelPage
    {
        private const ushort LockUpGump = 0x0984;
        private const ushort LockDownGump = 0x0986;
        private const ushort LockLockedGump = 0x082C;

        private static readonly Color HitsColour = new("b8483e");
        private static readonly Color StaminaColour = new("c9a23b");
        private static readonly Color ManaColour = new("3f6fc4");

        private readonly CharacterModel _model = new();
        private readonly List<ItemCell> _slotCells = new();
        private readonly Dictionary<ItemCell, EquipLayer> _cellLayers = new();
        private readonly List<BuffRow> _buffRows = new();

        private Label _identityLabel, _warBadge, _noticeLabel;
        private Button _warBtn;
        private HBoxContainer _handBar;
        private Label _heldLabel;
        private Button _wearBtn, _storeBtn, _putBackBtn;

        private Button _backpackBtn;
        private Label _detailName, _detailSub, _detailLines;
        private ItemCell _detailPreview;
        private ScrollContainer _detailScroll;
        private Button _useBtn, _actionsBtn, _takeBtn, _unequipBtn;

        private Label _statsCapLabel, _sexLabel;
        private Meter _hitsMeter, _staminaMeter, _manaMeter;
        private Label _strValue, _dexValue, _intValue;
        private Button _strLockBtn, _dexLockBtn, _intLockBtn;
        private Label _resPhys, _resFire, _resCold, _resPoison, _resEnergy;
        private Label _damageValue, _weightValue, _goldValue, _followersValue, _luckValue, _tithingValue;
        private Label _bonusLine;

        private Label _buffsCountLabel, _buffsEmptyLabel;
        private ScrollContainer _buffsScroll;
        private VBoxContainer _buffsList;

        private Control _focused;
        private string _notice = "";
        private ulong _noticeUntil;

        public CharacterPage() : base(PageId.Character) { }

        public override bool Takes(Gump classic) => classic is StatusGumpBase
            || classic is PaperDollGump && classic.LocalSerial == Client.Game.UO.World.Player?.Serial;

        public override void OpenClassic(World world) => GameActions.OpenPaperdoll(world, world.Player);

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_warBtn != null) yield return _warBtn;
                if (_wearBtn != null) yield return _wearBtn;
                if (_storeBtn != null) yield return _storeBtn;
                if (_putBackBtn != null) yield return _putBackBtn;
                foreach (ItemCell cell in _slotCells)
                    yield return cell;
                if (_backpackBtn != null) yield return _backpackBtn;
                if (_detailScroll != null) yield return _detailScroll.GetVScrollBar();
                if (_useBtn != null) yield return _useBtn;
                if (_actionsBtn != null) yield return _actionsBtn;
                if (_takeBtn != null) yield return _takeBtn;
                if (_unequipBtn != null) yield return _unequipBtn;
                if (_strLockBtn != null) yield return _strLockBtn;
                if (_dexLockBtn != null) yield return _dexLockBtn;
                if (_intLockBtn != null) yield return _intLockBtn;
                if (_buffsScroll != null) yield return _buffsScroll.GetVScrollBar();
            }
        }

        public override Control Start =>
            FindCell(_model.SelectedLayer)
            ?? _slotCells.FirstOrDefault(cell => cell.Serial != 0)
            ?? (Control) _slotCells.FirstOrDefault()
            ?? _strLockBtn;

        public override Control Toward(Control from, int dx, int dy)
        {
            if (from is ItemCell cell && _cellLayers.TryGetValue(cell, out EquipLayer layer))
            {
                int index = IndexOfLayer(layer);
                if (index >= 0 && dx > 0 && index % CharacterModel.GridColumns == CharacterModel.GridColumns - 1)
                {
                    int row = index / CharacterModel.GridColumns;
                    return row switch
                    {
                        0 => _strLockBtn,
                        1 => _dexLockBtn,
                        _ => _intLockBtn,
                    };
                }
            }
            if (dx < 0 && (from == _strLockBtn || from == _dexLockBtn || from == _intLockBtn))
            {
                int row = from == _strLockBtn ? 0 : from == _dexLockBtn ? 1 : 2;
                int index = Math.Min(_slotCells.Count - 1, row * CharacterModel.GridColumns + CharacterModel.GridColumns - 1);
                if (index >= 0)
                    return _slotCells[index];
            }
            return null;
        }

        public override void Stood(Control on)
        {
            _focused = on;
            if (on is ItemCell cell && _cellLayers.TryGetValue(cell, out EquipLayer layer) && _model.SelectedLayer != layer)
            {
                _model.SelectedLayer = layer;
                FillSlots();
                FillDetail();
            }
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
            HBoxContainer head = Parts.Row(8);
            _identityLabel = Parts.Text("", UoTheme.Ink);
            _identityLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _identityLabel.ClipText = true;
            _identityLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _identityLabel.CustomMinimumSize = new Vector2(80, 0);

            _warBadge = Parts.Text("", UoTheme.Ink);
            _warBtn = Parts.Press("Paz", ToggleWarMode, 112);
            Parts.Tip(_warBtn, "Alternar entre modo de paz e modo de guerra");

            head.AddChild(_identityLabel);
            head.AddChild(_warBadge);
            head.AddChild(_warBtn);
            return head;
        }

        public override Control Build()
        {
            _slotCells.Clear();
            _cellLayers.Clear();
            _buffRows.Clear();
            _focused = null;

            VBoxContainer page = Parts.Column(6);

            // Shown while holding an item so equipping, stowing or returning works by keyboard too.
            _handBar = Parts.Row(6);
            _handBar.Visible = false;
            _heldLabel = Parts.Text("", UoTheme.Ink);
            _heldLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _heldLabel.ClipText = true;
            _heldLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _wearBtn = Parts.Press("Vestir", WearHeld, 76);
            _storeBtn = Parts.Press("Mochila", StoreHeld, 82);
            _putBackBtn = Parts.Press("Devolver", PutHeldBack, 86);
            _handBar.AddChild(_heldLabel);
            _handBar.AddChild(_wearBtn);
            _handBar.AddChild(_storeBtn);
            _handBar.AddChild(_putBackBtn);
            page.AddChild(_handBar);

            // Main two-column area: equipment on the left, stats and active buffs on the right.
            HBoxContainer main = Parts.Row(8);
            main.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            main.AddChild(Parts.Sheet(BuildEquipment(), width: 332));

            VBoxContainer right = Parts.Column(6);
            right.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            PanelContainer statsSheet = Parts.Sheet(BuildStats());
            statsSheet.SizeFlagsVertical = Control.SizeFlags.Fill;
            right.AddChild(statsSheet);
            right.AddChild(Parts.Sheet(BuildBuffs()));
            main.AddChild(right);

            page.AddChild(main);
            return page;
        }

        private VBoxContainer BuildEquipment()
        {
            VBoxContainer column = Parts.Column(3);
            column.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            HBoxContainer header = Parts.Row(6);
            header.AddChild(Parts.Heading("Equipamento"));
            header.AddChild(Parts.Gap());
            _backpackBtn = Parts.Press("Abrir mochila", OpenBag, 114);
            Parts.Tip(_backpackBtn, "Abrir a bolsa (ou solte um item aqui para guardar na mochila)");
            header.AddChild(_backpackBtn);
            column.AddChild(header);

            var grid = new GridContainer { Columns = CharacterModel.GridColumns, MouseFilter = Control.MouseFilterEnum.Ignore };
            grid.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddThemeConstantOverride("h_separation", 4);
            grid.AddThemeConstantOverride("v_separation", 2);

            foreach (EquipSlotDef slot in CharacterModel.Slots)
            {
                VBoxContainer slotBox = Parts.Column(0);
                slotBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

                var cell = new ItemCell(38)
                {
                    Clicked = OnSlotClicked,
                    Used = OnSlotUsed,
                    Dragged = OnSlotDragged,
                };
                cell.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
                _slotCells.Add(cell);
                _cellLayers[cell] = slot.Layer;

                Label caption = SmallLabel(slot.Label, UoTheme.Muted, 12);
                caption.HorizontalAlignment = HorizontalAlignment.Center;
                caption.ClipText = true;
                caption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;

                slotBox.AddChild(cell);
                slotBox.AddChild(caption);
                grid.AddChild(slotBox);
            }
            column.AddChild(grid);

            _noticeLabel = SmallLabel("", UoTheme.Danger, 13);
            _noticeLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _noticeLabel.CustomMinimumSize = new Vector2(1, 0);
            _noticeLabel.Visible = false;
            column.AddChild(_noticeLabel);

            column.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            // Selected equipment slot details and actions.
            HBoxContainer titleRow = Parts.Row(8);
            _detailPreview = new ItemCell(38) { MouseFilter = Control.MouseFilterEnum.Ignore };
            VBoxContainer titleText = Parts.Column(1);
            _detailName = Parts.Text("", UoTheme.Ink);
            if (!PlayerFont.Classic)
                _detailName.AddThemeFontOverride("font", GameFont.Bold.Open());
            _detailName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detailName.CustomMinimumSize = new Vector2(1, 0);
            _detailSub = SmallLabel("", UoTheme.Muted, 13);
            titleText.AddChild(_detailName);
            titleText.AddChild(_detailSub);
            titleRow.AddChild(_detailPreview);
            titleRow.AddChild(titleText);
            column.AddChild(titleRow);

            _detailLines = SmallLabel("", UoTheme.Ink, 13);
            _detailLines.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _detailLines.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _detailLines.CustomMinimumSize = new Vector2(1, 0);
            var detailPad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            detailPad.AddThemeConstantOverride("margin_right", 10);
            detailPad.AddChild(_detailLines);
            _detailScroll = Parts.Scroll(detailPad);
            column.AddChild(_detailScroll);

            HBoxContainer actions = Parts.Row(4);
            _useBtn = Parts.Press("Usar", UseSelected);
            _useBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _unequipBtn = Parts.Press("Tirar", UnequipSelected);
            _unequipBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _takeBtn = Parts.Press("Segurar", TakeSelected);
            _takeBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _actionsBtn = Parts.Press("Ações", ActionsSelected);
            _actionsBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            actions.AddChild(_useBtn);
            actions.AddChild(_unequipBtn);
            actions.AddChild(_takeBtn);
            actions.AddChild(_actionsBtn);
            column.AddChild(actions);

            return column;
        }

        private VBoxContainer BuildStats()
        {
            VBoxContainer column = Parts.Column(3);

            HBoxContainer header = Parts.Row(6);
            header.AddChild(Parts.Heading("Atributos e combate"));
            header.AddChild(Parts.Gap());
            _sexLabel = SmallLabel("", UoTheme.Muted, 13);
            _statsCapLabel = Parts.Text("", UoTheme.Heading);
            Parts.Tip(_statsCapLabel, "Soma atual e limite de atributos");
            header.AddChild(_sexLabel);
            header.AddChild(_statsCapLabel);
            column.AddChild(header);

            // Vitals bars (matching PartyPage colours).
            HBoxContainer vitals = Parts.Row(6);
            vitals.AddChild(_hitsMeter = new Meter(HitsColour, height: 18));
            vitals.AddChild(_staminaMeter = new Meter(StaminaColour, height: 18));
            vitals.AddChild(_manaMeter = new Meter(ManaColour, height: 18));
            Parts.Tip(_hitsMeter, "Pontos de vida");
            Parts.Tip(_staminaMeter, "Fôlego");
            Parts.Tip(_manaMeter, "Mana");
            column.AddChild(vitals);

            // Primary attributes with stat lock cycling buttons.
            VBoxContainer attrs = Parts.Column(2);
            attrs.AddChild(MakeStatRow("Força", out _strValue, out _strLockBtn, () => CycleLock(StatKind.Strength)));
            attrs.AddChild(MakeStatRow("Destreza", out _dexValue, out _dexLockBtn, () => CycleLock(StatKind.Dexterity)));
            attrs.AddChild(MakeStatRow("Inteligência", out _intValue, out _intLockBtn, () => CycleLock(StatKind.Intelligence)));
            column.AddChild(attrs);

            var sep1 = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
            sep1.AddThemeConstantOverride("separation", 3);
            column.AddChild(sep1);

            // Resistances row.
            HBoxContainer resists = Parts.Row(6);
            resists.AddChild(MakeStatChip("Fís. / AR", "Resistência física (Armadura)", out _resPhys));
            resists.AddChild(MakeStatChip("Fogo", "Resistência ao fogo", out _resFire));
            resists.AddChild(MakeStatChip("Frio", "Resistência ao frio", out _resCold));
            resists.AddChild(MakeStatChip("Veneno", "Resistência ao veneno", out _resPoison));
            resists.AddChild(MakeStatChip("Energia", "Resistência à energia", out _resEnergy));
            column.AddChild(resists);

            var sep2 = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
            sep2.AddThemeConstantOverride("separation", 3);
            column.AddChild(sep2);

            // Combat, cargo and resource summary.
            var infoGrid = new GridContainer { Columns = 3, MouseFilter = Control.MouseFilterEnum.Ignore };
            infoGrid.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            infoGrid.AddThemeConstantOverride("h_separation", 8);
            infoGrid.AddThemeConstantOverride("v_separation", 2);
            infoGrid.AddChild(MakePair("Dano", out _damageValue));
            infoGrid.AddChild(MakePair("Peso", out _weightValue));
            infoGrid.AddChild(MakePair("Ouro", out _goldValue));
            infoGrid.AddChild(MakePair("Seguidores", out _followersValue));
            infoGrid.AddChild(MakePair("Sorte", out _luckValue));
            infoGrid.AddChild(MakePair("Dízimo", out _tithingValue));
            column.AddChild(infoGrid);

            _bonusLine = SmallLabel("", UoTheme.Muted, 12);
            _bonusLine.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _bonusLine.CustomMinimumSize = new Vector2(1, 0);
            _bonusLine.Visible = false;
            column.AddChild(_bonusLine);

            return column;
        }

        private VBoxContainer BuildBuffs()
        {
            VBoxContainer column = Parts.Column(3);
            column.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            HBoxContainer header = Parts.Row(6);
            header.AddChild(Parts.Heading("Efeitos ativos"));
            header.AddChild(Parts.Gap());
            _buffsCountLabel = SmallLabel("", UoTheme.Muted, 13);
            header.AddChild(_buffsCountLabel);
            column.AddChild(header);

            _buffsEmptyLabel = Parts.Prose("Nenhum efeito ativo no momento.", UoTheme.Muted);
            column.AddChild(_buffsEmptyLabel);

            _buffsList = Parts.Column(2);
            var listPad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            listPad.AddThemeConstantOverride("margin_right", 10);
            listPad.AddChild(_buffsList);
            _buffsScroll = Parts.Scroll(listPad);
            column.AddChild(_buffsScroll);

            return column;
        }

        private static HBoxContainer MakeStatRow(string label, out Label valueLabel, out Button lockBtn, Action onCycle)
        {
            HBoxContainer row = Parts.Row(6);
            Label name = Parts.Text(label, UoTheme.Ink);
            name.CustomMinimumSize = new Vector2(96, 0);
            if (!PlayerFont.Classic)
                name.AddThemeFontOverride("font", GameFont.Bold.Open());

            valueLabel = Parts.Text("0", UoTheme.Heading);
            valueLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

            lockBtn = Parts.Press("", onCycle, 118);
            row.AddChild(name);
            row.AddChild(valueLabel);
            row.AddChild(lockBtn);
            return row;
        }

        private static VBoxContainer MakeStatChip(string shortLabel, string tip, out Label valueLabel)
        {
            VBoxContainer box = Parts.Column(0);
            box.MouseFilter = Control.MouseFilterEnum.Pass;
            Parts.Tip(box, tip);

            Label label = SmallLabel(shortLabel, UoTheme.Muted, 12);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            valueLabel = Parts.Text("0", UoTheme.Ink);
            valueLabel.HorizontalAlignment = HorizontalAlignment.Center;
            if (!PlayerFont.Classic)
                valueLabel.AddThemeFontOverride("font", GameFont.Bold.Open());

            box.AddChild(label);
            box.AddChild(valueLabel);
            return box;
        }

        private static VBoxContainer MakePair(string label, out Label valueLabel)
        {
            VBoxContainer box = Parts.Column(0);
            Label caption = SmallLabel(label, UoTheme.Muted, 12);
            valueLabel = SmallLabel("", UoTheme.Ink, 14);
            valueLabel.ClipText = true;
            valueLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            box.AddChild(caption);
            box.AddChild(valueLabel);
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

        public override void Sample() => _model.Sample();

        public override void Fill()
        {
            if (_identityLabel == null)
                return;

            SetText(_identityLabel, _model.IdentityText());
            string warState = _model.InWarMode ? "Modo: Guerra" : "Modo: Paz";
            SetText(_warBadge, warState);
            _warBadge.AddThemeColorOverride("font_color", _model.InWarMode ? UoTheme.Danger : UoTheme.Ink);
            string warBtnText = _model.InWarMode ? "Entrar em paz" : "Entrar em guerra";
            if (_warBtn.Text != warBtnText)
                _warBtn.Text = warBtnText;

            FillHandBar();
            FillSlots();
            FillNotice();
            FillDetail();
            FillStats();
            FillBuffs();
        }

        private void FillHandBar()
        {
            bool holding = _model.Held != 0;
            _handBar.Visible = holding;
            if (!holding)
                return;

            string name = string.IsNullOrWhiteSpace(_model.HeldName) ? "um item" : _model.HeldName;
            SetText(_heldLabel, $"Segurando: {name}");
            bool canWear = _model.CanWearHeld();
            _wearBtn.Disabled = !canWear;
            Parts.Tip(_wearBtn, canWear ? $"Vestir em {CharacterModel.LayerName(_model.HeldLayer)}" : _model.EquipBlockedReason());
            _storeBtn.Disabled = _model.BackpackSerial == 0;
        }

        private void FillSlots()
        {
            for (int i = 0; i < _slotCells.Count; i++)
            {
                ItemCell cell = _slotCells[i];
                EquipLayer layer = _cellLayers[cell];
                bool picked = layer == _model.SelectedLayer;
                if (_model.Equipped.TryGetValue(layer, out EquipItem item))
                {
                    bool faint = _model.Held != 0 && item.Look.Serial == _model.Held;
                    cell.Fill(item.Look, picked, faint);
                    Parts.Tip(cell, "");
                }
                else
                {
                    cell.Fill(default, picked);
                    Parts.Tip(cell, $"{CharacterModel.LayerName(layer)} (vazio)");
                }
            }
            if (_backpackBtn != null)
                _backpackBtn.Disabled = _model.BackpackSerial == 0 && ShardPane.Staged == null;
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

        private void FillDetail()
        {
            EquipItem? selected = _model.SelectedItem();
            string slotName = CharacterModel.LayerName(_model.SelectedLayer);
            if (selected is not { } item)
            {
                _detailPreview.Fill(default);
                SetText(_detailName, slotName);
                SetText(_detailSub, "Espaço vazio");
                SetText(_detailLines, "Arraste um item para cá ou use o botão Vestir com um item na mão.");
                _useBtn.Disabled = true;
                _unequipBtn.Disabled = true;
                _takeBtn.Disabled = true;
                _actionsBtn.Disabled = true;
                return;
            }

            _detailPreview.Fill(item.Look);
            string name = string.IsNullOrWhiteSpace(item.Look.Name) ? "Item equipado" : item.Look.Name;
            SetText(_detailName, name);
            SetText(_detailSub, slotName);
            SetText(_detailLines, string.IsNullOrWhiteSpace(item.Details) ? "Sem outras informações." : item.Details);

            _useBtn.Disabled = false;
            _unequipBtn.Disabled = _model.BackpackSerial == 0 || Hand.Full;
            _takeBtn.Disabled = Hand.Full;
            _actionsBtn.Disabled = false;
        }

        private void FillStats()
        {
            SetText(_sexLabel, CharacterModel.SexText(_model.IsFemale));
            SetText(_statsCapLabel, $"Total: {_model.StatsCapText()}");

            _hitsMeter.Fill(_model.Hits, Math.Max(1, _model.HitsMax), $"Vida: {_model.Hits} / {_model.HitsMax}");
            _staminaMeter.Fill(_model.Stamina, Math.Max(1, _model.StaminaMax), $"Fôlego: {_model.Stamina} / {_model.StaminaMax}");
            _manaMeter.Fill(_model.Mana, Math.Max(1, _model.ManaMax), $"Mana: {_model.Mana} / {_model.ManaMax}");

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
            // Keep high-contrast dark ink on the light marble plate; icon + symbol + word convey state.
            button.AddThemeColorOverride("font_color", UoTheme.Ink);
            button.AddThemeColorOverride("font_hover_color", UoTheme.Ink);
            Parts.Tip(button, CharacterModel.LockTip(statName, state));
        }

        private void FillBuffs()
        {
            SetText(_buffsCountLabel, _model.BuffCountText());
            bool empty = _model.Buffs.Count == 0;
            _buffsEmptyLabel.Visible = empty;
            _buffsScroll.Visible = !empty;
            if (!empty)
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

        private void OnSlotClicked(ItemCell cell)
        {
            if (!_cellLayers.TryGetValue(cell, out EquipLayer layer))
                return;
            World world = Client.Game?.UO?.World;
            if (cell.Serial != 0 && world is { InGame: true } && world.TargetManager.IsTargeting)
            {
                world.TargetManager.Target(cell.Serial);
                return;
            }
            _model.SelectedLayer = layer;
            FillSlots();
            FillDetail();
        }

        private void OnSlotUsed(ItemCell cell)
        {
            if (!_cellLayers.TryGetValue(cell, out EquipLayer layer))
                return;
            _model.SelectedLayer = layer;
            UseItem(cell.Serial);
        }

        private void OnSlotDragged(ItemCell cell)
        {
            if (cell.Serial == 0)
                return;
            if (_cellLayers.TryGetValue(cell, out EquipLayer layer))
                _model.SelectedLayer = layer;
            if (Hand.Take(cell.Serial))
            {
                SyncHand();
                Fill();
            }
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
            if (on is ItemCell cell && _cellLayers.TryGetValue(cell, out EquipLayer layer) && cell.Serial != 0)
            {
                _model.SelectedLayer = layer;
                FillSlots();
                FillDetail();
                WorldFocus.ActionsOf(cell.Serial, byKey: false);
                return true;
            }
            return false;
        }

        public override bool Dropped(Control on)
        {
            if (Hand.Item == 0)
                return false;
            if (on == _putBackBtn)
                return false;
            if (on == _backpackBtn || on == _storeBtn)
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
            _slotCells.Clear();
            _cellLayers.Clear();
            _buffRows.Clear();
            _focused = null;
            _identityLabel = _warBadge = _noticeLabel = null;
            _warBtn = _wearBtn = _storeBtn = _putBackBtn = _backpackBtn = null;
            _useBtn = _actionsBtn = _takeBtn = _unequipBtn = null;
            _strLockBtn = _dexLockBtn = _intLockBtn = null;
            _buffsScroll = _detailScroll = null;
            _buffsList = null;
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

        private ItemCell FindCell(EquipLayer layer) =>
            _slotCells.FirstOrDefault(cell => _cellLayers.TryGetValue(cell, out EquipLayer other) && other == layer);

        private static int IndexOfLayer(EquipLayer layer)
        {
            for (int i = 0; i < CharacterModel.Slots.Count; i++)
                if (CharacterModel.Slots[i].Layer == layer)
                    return i;
            return -1;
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
                _name.CustomMinimumSize = new Vector2(60, 0);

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
