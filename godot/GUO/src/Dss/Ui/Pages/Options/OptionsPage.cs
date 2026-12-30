// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Configuration;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Curated options and keybindings inside the panel, with live search across both. Takes the place
    /// of the classic options window, while offering a button to open it for less common settings.
    /// </summary>
    internal sealed class OptionsPage : PanelPage
    {
        private const int KeyWidth = 104, SliderWidth = 136, ValueWidth = 52, StepButtonWidth = 34;

        private static OptionsPage _current;

        private readonly OptionsModel _model = new();
        private readonly Dictionary<OptionId, OptionRow> _optionRows = new();
        private readonly Dictionary<OptionGroup, VBoxContainer> _optionSections = new();
        private readonly Dictionary<KeyAction, KeyRow> _keyRows = new();
        private readonly Dictionary<string, VBoxContainer> _keySections = new();
        private readonly List<Control> _controls = new();

        private LineEdit _search;
        private Button _classicBtn, _restoreBtn;
        private PartTabs _tabs;
        private Label _summary;
        private ScrollContainer _scroll;
        private VBoxContainer _generalBox, _keysBox, _fixedSection, _emptyBox;
        private HBoxContainer _keysColumns;
        private VBoxContainer _keysLeft, _keysRight, _layoutsList;
        private LineEdit _layoutName;
        private Label _layoutFeedback;
        private LayoutPresetStore _layouts = new();
        private readonly List<Control> _layoutControls = new();
        private Label _feedback;

        private sealed record OptionRow(
            VBoxContainer Root,
            CheckBox Toggle,
            HSlider Slider,
            Button Minus,
            Button Plus,
            Label Value);

        private sealed record KeyRow(HBoxContainer Root, Button Cap);

        public OptionsPage() : base(PageId.Options)
        {
            _current = this;
        }

        /// <summary>
        /// Intercepts the next key press while awaiting a key rebind. Called from
        /// <see cref="KeysWindow.Take"/> so mouse-click rebinding still works after
        /// <c>WindowKeys.Leave()</c> clears keyboard focus in the panel.
        /// </summary>
        public static bool TakeKey(string key, bool shift, bool echo)
        {
            if (_current is not { Shown: true } open || open._model.PendingKey == KeyAction.None)
                return false;
            if (echo || key is "Shift" or "Ctrl" or "Alt" or "Meta")
                return true;
            KeyAction action = open._model.PendingKey;
            string given = shift ? "Shift+" + key : key;
            bool ok = ShardPane.Staged != null
                ? open._model.Keys.Give(action, given)
                : GameKeys.Give(action, given);
            if (ShardPane.Staged == null)
                open._model.Keys = GameKeys.Map;
            open._model.FinishRebind(action, given, ok);
            open.Fill();
            return true;
        }

        public override bool Takes(Gump classic) => classic is OptionsGump;

        public override void OpenClassic(World world) => GameActions.OpenSettings(world);

        public override LineEdit Search => _search;

        public override IEnumerable<Control> Controls => _controls.Concat(_layoutControls).Concat(new Control[] { _search, _classicBtn }.Where(control => control != null));

        public override Control Start
        {
            get
            {
                if (_model.Tab == OptionsTab.Keys || (_model.Searching && _model.MatchingOptions().Count == 0))
                {
                    foreach (KeyMap.Entry entry in KeyMap.Defaults)
                        if (_keyRows.TryGetValue(entry.Action, out KeyRow row) && row.Root.Visible)
                            return row.Cap;
                }
                foreach (OptionDef def in OptionsModel.Definitions)
                {
                    if (!_optionRows.TryGetValue(def.Id, out OptionRow row) || !row.Root.Visible)
                        continue;
                    if (row.Toggle != null)
                        return row.Toggle;
                    if (row.Minus != null)
                        return row.Minus;
                }
                return _tabs?.Tabs.FirstOrDefault(b => !b.Disabled) ?? (Control) _search;
            }
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                if (_model.PendingKey != KeyAction.None)
                {
                    yield return ("Tecla", "Atribuir");
                    yield return ("Esc", "Cancelar");
                    yield break;
                }
                if (_model.Tab == OptionsTab.Keys || (_model.Searching && _model.MatchingKeys().Count > 0))
                    yield return ("Enter", "Trocar tecla");
                else
                    yield return ("Enter", "Alterar");
            }
        }

        public override Control Head()
        {
            _search = Parts.Search(_model.Search, OnSearch, "Procurar opção ou tecla...");
            _classicBtn = Parts.Press("Mais opções...", () => ClassicWindows.Open(this), 132);
            Parts.Tip(_classicBtn, "Abrir todas as opções clássicas do cliente");
            HBoxContainer head = Parts.Row(8);
            head.AddChild(_search);
            head.AddChild(_classicBtn);
            return head;
        }

        public override Control Build()
        {
            _controls.Clear();
            _layoutControls.Clear();
            _optionRows.Clear();
            _optionSections.Clear();
            _keyRows.Clear();
            _keySections.Clear();

            VBoxContainer page = Parts.Column(6);

            // Top bar on stone: sub-tabs at the left, match summary at the right.
            HBoxContainer top = Parts.Row(10);
            _tabs = new PartTabs(new[] { OptionsModel.TabName(OptionsTab.General), OptionsModel.TabName(OptionsTab.Keys) }, index =>
            {
                _model.Tab = index == 1 ? OptionsTab.Keys : OptionsTab.General;
                if (_model.Tab != OptionsTab.Keys)
                    _model.ClearPending();
                Fill();
            });
            foreach (Button tab in _tabs.Tabs)
                _controls.Add(tab);
            _summary = Parts.Text("", UoTheme.Ink);
            top.AddChild(_tabs);
            top.AddChild(Parts.Gap());
            top.AddChild(_summary);
            page.AddChild(top);

            // Scrollable parchment body holding both curated options and keybindings.
            VBoxContainer content = Parts.Column(6);
            content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

            _generalBox = BuildGeneral();
            content.AddChild(_generalBox);

            _keysBox = BuildKeys();
            content.AddChild(_keysBox);

            _emptyBox = Parts.Empty("Nada encontrado.", "Limpe a busca para ver todas as opções e teclas.");
            _emptyBox.Visible = false;
            content.AddChild(_emptyBox);

            var padded = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            padded.AddThemeConstantOverride("margin_left", 4);
            padded.AddThemeConstantOverride("margin_right", 8);
            padded.AddThemeConstantOverride("margin_top", 2);
            padded.AddThemeConstantOverride("margin_bottom", 4);
            padded.AddChild(content);

            _scroll = Parts.Scroll(padded);
            _controls.Add(_scroll.GetVScrollBar());
            page.AddChild(Parts.Sheet(_scroll));

            return page;
        }

        private VBoxContainer BuildGeneral()
        {
            VBoxContainer box = Parts.Column(8);
            foreach (OptionGroup group in new[] { OptionGroup.Display, OptionGroup.Audio, OptionGroup.Gameplay, OptionGroup.Uohd })
            {
                VBoxContainer section = Parts.Column(4);
                section.AddChild(Parts.Heading(OptionsModel.GroupName(group)));
                section.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

                foreach (OptionDef def in OptionsModel.Definitions.Where(d => d.Group == group))
                {
                    OptionRow row = MakeOptionRow(def);
                    _optionRows[def.Id] = row;
                    section.AddChild(row.Root);
                }

                _optionSections[group] = section;
                box.AddChild(section);
            }

            box.AddChild(BuildLayouts());
            return box;
        }

        private VBoxContainer BuildLayouts()
        {
            VBoxContainer section = Parts.Column(4);
            section.AddChild(Parts.Heading("Layouts de janela"));
            section.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

            HBoxContainer create = Parts.Row(6);
            _layoutName = new LineEdit
            {
                PlaceholderText = "Nome (ex.: Cidade, Labirinto)",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MaxLength = 32,
            };
            _controls.Add(_layoutName);
            Button saveBtn = Parts.Press("Salvar", () =>
            {
                string name = _layoutName?.Text ?? "";
                if (ShardPane.Staged != null)
                {
                    if (_layouts.Save(name, 1280, 720, LayoutPresetStore.Default.Panel))
                        SetLayoutFeedback($"Layout \"{name.Trim()}\" salvo.");
                    else
                        SetLayoutFeedback("Informe um nome para o layout.");
                    FillLayouts();
                    return;
                }
                LayoutPreset captured = GamePanel.CapturePreset(name);
                if (_layouts.Save(name, captured.ScreenWidth, captured.ScreenHeight, captured.Panel))
                {
                    GamePanel.SavePresets(_layouts);
                    if (_layoutName != null)
                        _layoutName.Text = "";
                    SetLayoutFeedback($"Layout \"{name.Trim()}\" salvo.");
                }
                else
                {
                    SetLayoutFeedback("Informe um nome para o layout.");
                }
                FillLayouts();
            }, 68);
            Button resetBtn = Parts.Press("Restaurar padrão", () =>
            {
                if (ShardPane.Staged == null)
                    GamePanel.ApplyPreset(LayoutPresetStore.Default);
                SetLayoutFeedback("Layout padrão restaurado.");
            }, 126);
            _controls.Add(saveBtn);
            _controls.Add(resetBtn);
            create.AddChild(_layoutName);
            create.AddChild(saveBtn);
            create.AddChild(resetBtn);
            section.AddChild(create);

            _layoutFeedback = Parts.Prose("", UoTheme.Muted);
            _layoutFeedback.Visible = false;
            section.AddChild(_layoutFeedback);

            _layoutsList = Parts.Column(4);
            section.AddChild(_layoutsList);
            return section;
        }

        private void SetLayoutFeedback(string message)
        {
            if (_layoutFeedback == null)
                return;
            _layoutFeedback.Text = message;
            _layoutFeedback.Visible = !string.IsNullOrEmpty(message);
        }

        private void FillLayouts()
        {
            if (_layoutsList == null)
                return;
            _layoutControls.Clear();
            Parts.Clear(_layoutsList);
            if (_layouts.Presets.Count == 0)
            {
                _layoutsList.AddChild(Parts.Text("Nenhum layout salvo para este personagem.", UoTheme.Muted));
                return;
            }
            foreach (LayoutPreset preset in _layouts.Presets.ToArray())
            {
                string currentName = preset.Name;
                HBoxContainer row = Parts.Row(6);
                Label label = Parts.Text(currentName, UoTheme.Ink);
                label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                Button applyBtn = Parts.Press("Aplicar", () =>
                {
                    if (ShardPane.Staged == null)
                        GamePanel.ApplyPreset(preset);
                    SetLayoutFeedback($"Layout \"{currentName}\" aplicado.");
                }, 70);
                Button renameBtn = Parts.Press("Renomear", () =>
                {
                    string target = _layoutName?.Text?.Trim() ?? "";
                    if (!_layouts.Rename(currentName, target))
                    {
                        SetLayoutFeedback("Digite um novo nome livre no campo acima.");
                        return;
                    }
                    if (ShardPane.Staged == null)
                        GamePanel.SavePresets(_layouts);
                    if (_layoutName != null)
                        _layoutName.Text = "";
                    SetLayoutFeedback($"Layout renomeado para \"{target}\".");
                    FillLayouts();
                }, 80);
                Button deleteBtn = Parts.Press("Excluir", () =>
                {
                    if (_layouts.Delete(currentName) && ShardPane.Staged == null)
                        GamePanel.SavePresets(_layouts);
                    SetLayoutFeedback($"Layout \"{currentName}\" removido.");
                    FillLayouts();
                }, 66, danger: true);
                _layoutControls.Add(applyBtn);
                _layoutControls.Add(renameBtn);
                _layoutControls.Add(deleteBtn);
                row.AddChild(label);
                row.AddChild(applyBtn);
                row.AddChild(renameBtn);
                row.AddChild(deleteBtn);
                _layoutsList.AddChild(row);
            }
        }

        private OptionRow MakeOptionRow(OptionDef def)
        {
            VBoxContainer root = Parts.Column(0);

            if (def.Kind == OptionKind.Toggle)
            {
                CheckBox toggle = Parts.Tick(def.Name, false, on => SetOptionBool(def.Id, on));
                _controls.Add(toggle);
                root.AddChild(toggle);
                Label desc = Parts.Prose(def.Description, UoTheme.Muted);
                MarginContainer indent = Indent(desc, 26);
                root.AddChild(indent);
                return new OptionRow(root, toggle, null, null, null, null);
            }

            if (def.Kind == OptionKind.Slider)
            {
                HBoxContainer row = Parts.Row(8);
                VBoxContainer text = Parts.Column(0);
                text.AddChild(Parts.Text(def.Name, UoTheme.Ink));
                text.AddChild(Parts.Prose(def.Description, UoTheme.Muted));
                row.AddChild(text);

                HBoxContainer picker = Parts.Row(4);
                picker.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
                picker.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;

                Button minus = Parts.Press("-", () => SetOptionInt(def.Id, _model.GetInt(def.Id) - def.ButtonStep), StepButtonWidth);
                var slider = new HSlider
                {
                    MinValue = def.Min,
                    MaxValue = def.Max,
                    Step = def.Step,
                    FocusMode = Control.FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(SliderWidth, 0),
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                };
                slider.ValueChanged += val => SetOptionInt(def.Id, (int) Math.Round(val));
                Button plus = Parts.Press("+", () => SetOptionInt(def.Id, _model.GetInt(def.Id) + def.ButtonStep), StepButtonWidth);
                Label value = Parts.Text("", UoTheme.Heading);
                value.CustomMinimumSize = new Vector2(ValueWidth, 0);
                value.HorizontalAlignment = HorizontalAlignment.Right;

                _controls.Add(minus);
                _controls.Add(slider);
                _controls.Add(plus);
                picker.AddChild(minus);
                picker.AddChild(slider);
                picker.AddChild(plus);
                picker.AddChild(value);
                row.AddChild(picker);

                root.AddChild(row);
                return new OptionRow(root, null, slider, minus, plus, value);
            }

            // Read-only informational option (e.g. startup-only font selection).
            HBoxContainer infoRow = Parts.Row(8);
            VBoxContainer infoText = Parts.Column(0);
            infoText.AddChild(Parts.Text(def.Name, UoTheme.Ink));
            infoText.AddChild(Parts.Prose(def.Description, UoTheme.Muted));
            infoRow.AddChild(infoText);

            Label mode = Parts.Text("", UoTheme.Heading);
            mode.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            infoRow.AddChild(mode);
            root.AddChild(infoRow);
            return new OptionRow(root, null, null, null, null, mode);
        }

        private VBoxContainer BuildKeys()
        {
            VBoxContainer box = Parts.Column(6);

            // Feedback banner and restore button stay visible at the top of the Keys section.
            HBoxContainer bar = Parts.Row(10);
            _feedback = Parts.Prose(_model.Feedback, UoTheme.Muted);
            _feedback.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _restoreBtn = Parts.Press("Voltar ao começo", RestoreKeys, 160);
            Parts.Tip(_restoreBtn, "Restaura todas as teclas para o padrão do cliente");
            _controls.Add(_restoreBtn);
            bar.AddChild(_feedback);
            bar.AddChild(_restoreBtn);
            box.AddChild(bar);

            _keysColumns = Parts.Row(18);
            _keysLeft = Parts.Column(8);
            _keysRight = Parts.Column(8);

            foreach (IGrouping<string, KeyMap.Entry> group in KeyMap.Defaults.GroupBy(e => e.Group))
            {
                VBoxContainer section = Parts.Column(3);
                section.AddChild(Parts.Heading(group.Key));
                section.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

                foreach (KeyMap.Entry entry in group)
                {
                    KeyAction action = entry.Action;
                    HBoxContainer line = Parts.Row(8);
                    Label name = Parts.Prose(entry.Name, UoTheme.Ink);
                    name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                    Button cap = Parts.Press("", () => StartRebind(action), KeyWidth);
                    Parts.Tip(cap, "Clique ou pressione Enter e depois a tecla nova");
                    _controls.Add(cap);
                    line.AddChild(name);
                    line.AddChild(cap);
                    _keyRows[action] = new KeyRow(line, cap);
                    section.AddChild(line);
                }

                _keySections[group.Key] = section;
                // "Abrir e fechar" is as tall as the other two groups plus the fixed shortcuts together.
                VBoxContainer target = group.Any(e => e.Action == KeyAction.Talk) ? _keysRight : _keysLeft;
                target.AddChild(section);
            }

            // Read-only navigation keys inside windows.
            _fixedSection = Parts.Column(3);
            _fixedSection.AddChild(Parts.Heading("Dentro de uma janela"));
            _fixedSection.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
            foreach ((string what, string key) in OptionsModel.FixedKeys)
            {
                HBoxContainer line = Parts.Row(8);
                Label label = Parts.Prose(what, UoTheme.Muted);
                Label cap = Parts.Text(key, UoTheme.Muted);
                cap.HorizontalAlignment = HorizontalAlignment.Center;
                cap.CustomMinimumSize = new Vector2(KeyWidth, UoTheme.ButtonHeight);
                line.AddChild(label);
                line.AddChild(cap);
                _fixedSection.AddChild(line);
            }
            _keysLeft.AddChild(_fixedSection);

            _keysColumns.AddChild(_keysLeft);
            _keysColumns.AddChild(_keysRight);
            box.AddChild(_keysColumns);

            return box;
        }

        private static MarginContainer Indent(Control child, int left)
        {
            var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            margin.AddThemeConstantOverride("margin_left", left);
            margin.AddChild(child);
            return margin;
        }

        public override void Read(World world)
        {
            Settings settings = Settings.GlobalSettings;
            Profile profile = ProfileManager.CurrentProfile;

            _model.SetInt(OptionId.UiScale, (int) MathF.Round(settings.ScreenScale * 100f));
            _model.SetInt(OptionId.Fps, settings.FPS);
            _model.SetInt(OptionId.SpeechSize, WorldText.SpeechSize);
            _model.SetInt(OptionId.ChatSize, WorldText.ChatSize);
            _model.SetBool(OptionId.LoginMusic, settings.LoginMusic);
            _model.FontModeText = PlayerFont.Classic
                ? "Clássica (arquivos do jogo)"
                : PlayerFont.Own != null
                    ? "Personalizada (--font / DSS_FONT)"
                    : "Fonte do servidor (padrão)";

            if (profile != null)
            {
                _model.SetBool(OptionId.ReduceFpsWhenInactive, profile.ReduceFPSWhenInactive);
                _model.SetBool(OptionId.ReduceMotion, profile.TouchReduceMotion);
                _model.SetBool(OptionId.EnableSound, profile.EnableSound);
                _model.SetInt(OptionId.SoundVolume, profile.SoundVolume);
                _model.SetBool(OptionId.EnableMusic, profile.EnableMusic);
                _model.SetInt(OptionId.MusicVolume, profile.MusicVolume);
                _model.SetBool(OptionId.EnableFootstepsSound, profile.EnableFootstepsSound);
                _model.SetBool(OptionId.EnableCombatMusic, profile.EnableCombatMusic);
                _model.SetBool(OptionId.ReproduceSoundsInBackground, profile.ReproduceSoundsInBackground);
                _model.SetBool(OptionId.AlwaysRun, profile.AlwaysRun);
                _model.SetBool(OptionId.AutoOpenDoors, profile.AutoOpenDoors);
                _model.SetBool(OptionId.AutoOpenCorpses, profile.AutoOpenCorpses);
                _model.SetBool(OptionId.UseTooltip, profile.UseTooltip);
                _model.SetBool(OptionId.ShowSkillsChangedMessage, profile.ShowSkillsChangedMessage);
                _model.SetBool(OptionId.ShowStatsChangedMessage, profile.ShowStatsChangedMessage);
                _model.SetBool(OptionId.HoldShiftToSplitStack, profile.HoldShiftToSplitStack);
                _model.SetBool(OptionId.HoldShiftForContext, profile.HoldShiftForContext);
                _model.SetBool(OptionId.EnableBlackWhiteEffect, profile.EnableBlackWhiteEffect);
                _model.SetBool(OptionId.SaveJournalToFile, profile.SaveJournalToFile);
            }

            _model.SetBool(OptionId.ShowOpponentFrame, GUO.Dss.Hud.OpponentView.Enabled);
            _model.SetBool(OptionId.ShowEffectsHud, GUO.Dss.Hud.EffectsView.Enabled);
            _model.UohdAvailable = GUO.Renderer.Uohd.WorldView.Available;
            if (profile != null)
            {
                _model.SetBool(OptionId.UohdSubTileMovement, profile.UohdSubTileMovement);
                _model.SetBool(OptionId.UohdRelativeArrows, profile.UohdRelativeArrows);
                _model.SetBool(OptionId.UohdWorldModels, profile.UohdWorldModels);
                _model.SetBool(OptionId.UohdProps, profile.UohdProps);
                _model.SetBool(OptionId.UohdMobileModels, profile.UohdMobileModels);
                _model.SetBool(OptionId.UohdLighting, profile.UohdLighting);
                _model.SetBool(OptionId.RoomAwareRoofPeeling, profile.RoomAwareRoofPeeling);
                _model.SetBool(OptionId.UohdFollowHeading, profile.UohdFollowHeading);
            }
            _model.Keys = GameKeys.Map;
            _layouts = GamePanel.LoadPresets();
        }

        public override void Sample() => _model.Sample();

        public override void Fill()
        {
            if (_generalBox == null)
                return;

            if (_search != null && _search.Text != _model.Search)
                _search.Text = _model.Search;

            _tabs.Open(_model.Tab == OptionsTab.Keys ? 1 : 0);

            bool searching = _model.Searching;
            IReadOnlyList<OptionDef> matchedOptions = _model.MatchingOptions();
            IReadOnlyList<KeyMap.Entry> matchedKeys = _model.MatchingKeys();

            string summary = _model.SummaryText(matchedOptions.Count, matchedKeys.Count);
            if (_summary.Text != summary)
                _summary.Text = summary;

            bool showGeneral = searching ? matchedOptions.Count > 0 : _model.Tab == OptionsTab.General;
            bool showKeys = searching ? matchedKeys.Count > 0 : _model.Tab == OptionsTab.Keys;
            bool none = searching && matchedOptions.Count == 0 && matchedKeys.Count == 0;

            _generalBox.Visible = showGeneral;
            _keysBox.Visible = showKeys;
            _emptyBox.Visible = none;

            if (showGeneral)
            {
                FillOptions(matchedOptions);
                FillLayouts();
            }

            if (showKeys)
                FillKeys(matchedKeys, searching);
        }

        private void FillOptions(IReadOnlyList<OptionDef> matched)
        {
            var visibleIds = new HashSet<OptionId>(matched.Select(d => d.Id));
            foreach (OptionGroup group in new[] { OptionGroup.Display, OptionGroup.Audio, OptionGroup.Gameplay, OptionGroup.Uohd })
            {
                bool anyInGroup = false;
                foreach (OptionDef def in OptionsModel.Definitions.Where(d => d.Group == group))
                {
                    if (!_optionRows.TryGetValue(def.Id, out OptionRow row))
                        continue;
                    bool show = visibleIds.Contains(def.Id);
                    row.Root.Visible = show;
                    if (!show)
                        continue;
                    anyInGroup = true;

                    if (row.Toggle != null)
                    {
                        bool on = _model.GetBool(def.Id);
                        if (row.Toggle.ButtonPressed != on)
                            row.Toggle.SetPressedNoSignal(on);
                    }
                    else if (row.Slider != null)
                    {
                        int val = _model.GetInt(def.Id);
                        if ((int) Math.Round(row.Slider.Value) != val)
                            row.Slider.SetValueNoSignal(val);
                        string formatted = _model.FormatValue(def);
                        if (row.Value.Text != formatted)
                            row.Value.Text = formatted;
                    }
                    else if (row.Value != null)
                    {
                        string text = _model.FormatValue(def);
                        if (row.Value.Text != text)
                            row.Value.Text = text;
                    }
                }
                _optionSections[group].Visible = anyInGroup;
            }
        }

        private void FillKeys(IReadOnlyList<KeyMap.Entry> matched, bool searching)
        {
            if (_feedback.Text != _model.Feedback)
                _feedback.Text = _model.Feedback;
            Color tone = _model.FeedbackKind switch
            {
                KeyFeedbackKind.Pending => UoTheme.Heading,
                KeyFeedbackKind.Refused => UoTheme.Danger,
                KeyFeedbackKind.Success => UoTheme.Ink,
                _ => UoTheme.Muted,
            };
            _feedback.AddThemeColorOverride("font_color", tone);

            var visibleActions = new HashSet<KeyAction>(matched.Select(e => e.Action));
            bool anyLeft = false, anyRight = false;

            foreach (IGrouping<string, KeyMap.Entry> group in KeyMap.Defaults.GroupBy(e => e.Group))
            {
                bool anyInGroup = false;
                foreach (KeyMap.Entry entry in group)
                {
                    if (!_keyRows.TryGetValue(entry.Action, out KeyRow row))
                        continue;
                    bool show = visibleActions.Contains(entry.Action);
                    row.Root.Visible = show;
                    if (!show)
                        continue;
                    anyInGroup = true;
                    string cap = _model.KeyCapText(entry.Action);
                    if (row.Cap.Text != cap)
                        row.Cap.Text = cap;
                }
                _keySections[group.Key].Visible = anyInGroup;
                if (anyInGroup)
                {
                    if (group.Any(e => e.Action == KeyAction.Talk))
                        anyRight = true;
                    else
                        anyLeft = true;
                }
            }

            _fixedSection.Visible = !searching;
            if (!searching)
                anyLeft = true;
            _keysLeft.Visible = anyLeft;
            _keysRight.Visible = anyRight;
        }

        // --- player actions --------------------------------------------------------------------------

        private void OnSearch(string text)
        {
            _model.Search = text ?? "";
            Fill();
        }

        private void StartRebind(KeyAction action)
        {
            // Ensure typing does not go into the search box while waiting for the new key.
            _search?.ReleaseFocus();
            _model.StartRebind(action);
            Fill();
        }

        private void RestoreKeys()
        {
            _search?.ReleaseFocus();
            if (ShardPane.Staged != null)
                _model.Keys = new KeyMap();
            else
            {
                GameKeys.Restore();
                _model.Keys = GameKeys.Map;
            }
            _model.MarkKeysRestored();
            Fill();
        }

        private void SetOptionBool(OptionId id, bool value)
        {
            _model.SetBool(id, value);
            if (ShardPane.Staged != null)
                return;

            Settings settings = Settings.GlobalSettings;
            Profile profile = ProfileManager.CurrentProfile;

            switch (id)
            {
                case OptionId.LoginMusic:
                    settings.LoginMusic = value;
                    settings.Save();
                    return;
                case OptionId.ReduceFpsWhenInactive when profile != null:
                    profile.ReduceFPSWhenInactive = value;
                    break;
                case OptionId.ReduceMotion when profile != null:
                    profile.TouchReduceMotion = value;
                    break;
                case OptionId.EnableSound when profile != null:
                    profile.EnableSound = value;
                    Client.Game?.Audio?.UpdateCurrentSoundsVolume();
                    if (!value)
                        Client.Game?.Audio?.StopSounds();
                    break;
                case OptionId.EnableMusic when profile != null:
                    profile.EnableMusic = value;
                    Client.Game?.Audio?.UpdateCurrentMusicVolume();
                    if (!value)
                        Client.Game?.Audio?.StopMusic();
                    break;
                case OptionId.EnableFootstepsSound when profile != null:
                    profile.EnableFootstepsSound = value;
                    break;
                case OptionId.EnableCombatMusic when profile != null:
                    profile.EnableCombatMusic = value;
                    break;
                case OptionId.ReproduceSoundsInBackground when profile != null:
                    profile.ReproduceSoundsInBackground = value;
                    break;
                case OptionId.AlwaysRun when profile != null:
                    profile.AlwaysRun = value;
                    break;
                case OptionId.AutoOpenDoors when profile != null:
                    profile.AutoOpenDoors = value;
                    break;
                case OptionId.AutoOpenCorpses when profile != null:
                    profile.AutoOpenCorpses = value;
                    break;
                case OptionId.UseTooltip when profile != null:
                    profile.UseTooltip = value;
                    break;
                case OptionId.ShowSkillsChangedMessage when profile != null:
                    profile.ShowSkillsChangedMessage = value;
                    break;
                case OptionId.ShowStatsChangedMessage when profile != null:
                    profile.ShowStatsChangedMessage = value;
                    break;
                case OptionId.HoldShiftToSplitStack when profile != null:
                    profile.HoldShiftToSplitStack = value;
                    break;
                case OptionId.HoldShiftForContext when profile != null:
                    profile.HoldShiftForContext = value;
                    break;
                case OptionId.EnableBlackWhiteEffect when profile != null:
                    profile.EnableBlackWhiteEffect = value;
                    break;
                case OptionId.SaveJournalToFile when profile != null:
                    profile.SaveJournalToFile = value;
                    break;
                case OptionId.ShowOpponentFrame:
                    GUO.Dss.Hud.OpponentView.Enabled = value;
                    return;
                case OptionId.ShowEffectsHud:
                    GUO.Dss.Hud.EffectsView.Enabled = value;
                    return;
                case OptionId.UohdSubTileMovement when profile != null:
                    profile.UohdSubTileMovement = value;
                    break;
                case OptionId.UohdRelativeArrows when profile != null:
                    profile.UohdRelativeArrows = value;
                    break;
                case OptionId.UohdWorldModels when profile != null:
                    profile.UohdWorldModels = value;
                    break;
                case OptionId.UohdProps when profile != null:
                    profile.UohdProps = value;
                    break;
                case OptionId.UohdMobileModels when profile != null:
                    profile.UohdMobileModels = value;
                    break;
                case OptionId.UohdLighting when profile != null:
                    profile.UohdLighting = value;
                    break;
                case OptionId.RoomAwareRoofPeeling when profile != null:
                    profile.RoomAwareRoofPeeling = value;
                    break;
                case OptionId.UohdFollowHeading when profile != null:
                    profile.UohdFollowHeading = value;
                    break;
                default:
                    return;
            }

            SaveProfile(profile);
        }

        private void SetOptionInt(OptionId id, int rawValue)
        {
            _model.SetInt(id, rawValue);
            int value = _model.GetInt(id);

            if (_optionRows.TryGetValue(id, out OptionRow row))
            {
                if (row.Slider != null && (int) Math.Round(row.Slider.Value) != value)
                    row.Slider.SetValueNoSignal(value);
                string formatted = _model.FormatValue(OptionsModel.Def(id));
                if (row.Value != null && row.Value.Text != formatted)
                    row.Value.Text = formatted;
            }

            if (ShardPane.Staged != null)
                return;

            Settings settings = Settings.GlobalSettings;
            Profile profile = ProfileManager.CurrentProfile;

            switch (id)
            {
                case OptionId.UiScale:
                {
                    float scale = value / 100f;
                    settings.ScreenScale = scale;
                    if (Client.Game != null && Math.Abs(Client.Game.ScreenScale - scale) > 0.001f)
                        Client.Game.ScreenScale = scale;
                    ShardPane.RescaleAll();
                    settings.Save();
                    return;
                }
                case OptionId.SpeechSize:
                    WorldText.SpeechSize = value;
                    return;
                case OptionId.ChatSize:
                    WorldText.ChatSize = value;
                    return;
                case OptionId.Fps:
                    if (Client.Game != null)
                        Client.Game.SetRefreshRate(value);
                    else
                        settings.FPS = value;
                    settings.Save();
                    return;
                case OptionId.SoundVolume when profile != null:
                    profile.SoundVolume = value;
                    Client.Game?.Audio?.UpdateCurrentSoundsVolume();
                    SaveProfile(profile);
                    return;
                case OptionId.MusicVolume when profile != null:
                    profile.MusicVolume = value;
                    Client.Game?.Audio?.UpdateCurrentMusicVolume();
                    SaveProfile(profile);
                    return;
            }
        }

        private static void SaveProfile(Profile profile)
        {
            if (profile != null && !string.IsNullOrEmpty(ProfileManager.ProfilePath))
                ProfileManager.Save(profile, ProfileManager.ProfilePath);
        }

        public override bool Back()
        {
            if (_model.CancelRebind())
            {
                Fill();
                return true;
            }
            if (_model.Searching)
            {
                _model.Search = "";
                if (_search != null)
                    _search.Text = "";
                Fill();
                return true;
            }
            return false;
        }

        public override void Closed()
        {
            _model.ClearPending();
            _controls.Clear();
            _layoutControls.Clear();
            _optionRows.Clear();
            _optionSections.Clear();
            _keyRows.Clear();
            _keySections.Clear();
            _search = null;
            _classicBtn = null;
            _restoreBtn = null;
            _tabs = null;
            _summary = null;
            _scroll = null;
            _generalBox = null;
            _keysBox = null;
            _fixedSection = null;
            _emptyBox = null;
            _feedback = null;
            _layoutsList = null;
            _layoutName = null;
            _layoutFeedback = null;
        }
    }
}
