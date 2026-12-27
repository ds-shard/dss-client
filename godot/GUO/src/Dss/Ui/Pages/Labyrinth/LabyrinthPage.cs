// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Input.Touch;
using GUO.Network;
using GUO.Utility.Logging;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Embedded sub-tabs for the five shard windows of the Labyrinth (windows 1..5 in <c>dss</c>
    /// <c>windows.rs</c>). When <see cref="GamePanel.On"/> is false, <see cref="ShardWindows"/>
    /// continues opening those windows as standalone <see cref="ShardWindow"/>s.
    /// </summary>
    internal sealed class LabyrinthPage : PanelPage
    {
        private const int EmbeddedTextWidth = 660, EmbeddedBarWidth = 110;

        private readonly LabyrinthModel _model = new();

        private Button _back, _forward, _refresh, _emptyRefresh;
        private PartTabs _tabs;
        private Label _hint, _loadingHead, _loadingDetail, _emptyHead, _emptyDetail;
        private VBoxContainer _loadingView, _emptyView, _treeBody;
        private ScrollContainer _scroll;
        private UiTreeView _view;
        private Action<byte[]> _send = packet => NetClient.Socket.Send(packet);
        private int _mountedTreeVersion = -1;
        private int _drawnVersion = -1;

        public LabyrinthPage() : base(PageId.Labyrinth) { }

        /// <summary>Whether a wire window number belongs to the Labyrinth sub-tabs (1..5).</summary>
        public static bool Handles(uint number) => LabyrinthModel.IsLabyrinthWindow(number);

        /// <summary>Routes an update for windows 1..5 from <see cref="ShardWindows.OnUpdate"/>.</summary>
        public static void OnServerUpdate(uint number, UiUpdate update, Action<byte[]> send)
        {
            if (PanelBook.Of(PageId.Labyrinth) is LabyrinthPage page)
            {
                page.Receive(number, update, send);
                return;
            }
            send(UiWire.CloseEvent(number));
        }

        // --- key routing -------------------------------------------------------------------------------

        public override bool Answers(KeyAction action) => LabyrinthModel.Answers(action);

        public override bool Shows(KeyAction action) =>
            LabyrinthModel.TabOfAction(action) is { } tab && _model.ActiveTab == tab;

        public override void Turn(KeyAction action)
        {
            if (LabyrinthModel.TabOfAction(action) is not { } tab)
                return;
            // Record history when switching between tabs while the panel is already on Labyrinth.
            bool recordHistory = Shown && _model.ActiveTab != tab;
            ApplySwitch(_model.Select(tab, NowMs(), recordHistory: recordHistory, force: _model.State != LabyrinthLoadState.Ready));
        }

        // --- layout ------------------------------------------------------------------------------------

        public override IEnumerable<Control> Controls
        {
            get
            {
                if (_back != null) yield return _back;
                if (_forward != null) yield return _forward;
                if (_refresh != null) yield return _refresh;
                if (_tabs != null)
                    foreach (Button tab in _tabs.Tabs)
                        yield return tab;
                if (_emptyRefresh != null) yield return _emptyRefresh;
                if (_view != null)
                    foreach (Control button in _view.Buttons)
                        yield return button;
                if (_scroll != null)
                {
                    yield return _scroll.GetVScrollBar();
                    yield return _scroll.GetHScrollBar();
                }
            }
        }

        public override Control Start
        {
            get
            {
                if (_model.State == LabyrinthLoadState.Ready && _view?.Buttons.FirstOrDefault() is { } first)
                    return first;
                if (_model.State is LabyrinthLoadState.Empty or LabyrinthLoadState.Error && _emptyRefresh != null)
                    return _emptyRefresh;
                return _tabs?.Tabs.FirstOrDefault(tab => !tab.Disabled) ?? (Control) _refresh;
            }
        }

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                yield return ("Enter", "Escolher");
                yield return ("F5", "Atualizar");
                if (_model.CanBack)
                    yield return ("Apagar", "Aba anterior");
            }
        }

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(6);
            head.AddChild(Parts.Gap());

            _back = Parts.Tip(Parts.Press("←", () => ApplySwitch(_model.GoBack(NowMs())), 34), "Voltar para a aba anterior (Esc ou Apagar)");
            _back.AddThemeColorOverride("font_disabled_color", new Color(UoTheme.Cream, 0.75f));
            head.AddChild(_back);

            _forward = Parts.Tip(Parts.Press("→", () => ApplySwitch(_model.GoForward(NowMs())), 34), "Avançar para a próxima aba");
            _forward.AddThemeColorOverride("font_disabled_color", new Color(UoTheme.Cream, 0.75f));
            head.AddChild(_forward);

            _refresh = Parts.Tip(Parts.Press("Atualizar", () => ApplySwitch(_model.Refresh(NowMs())), 90), "Pedir novamente os dados desta aba (F5)");
            head.AddChild(_refresh);
            return head;
        }

        public override Control Build()
        {
            _mountedTreeVersion = -1;
            _drawnVersion = -1;

            VBoxContainer page = Parts.Column(6);

            HBoxContainer bar = Parts.Row(8);
            _tabs = new PartTabs(LabyrinthModel.Tabs.Select(info => info.Label), index =>
            {
                LabyrinthTab next = LabyrinthModel.TabAt(index);
                ApplySwitch(_model.Select(next, NowMs(), recordHistory: true));
                Fill();
            });
            for (int i = 0; i < LabyrinthModel.Tabs.Count; i++)
            {
                LabyrinthTabInfo info = LabyrinthModel.Tabs[i];
                string tip = info.Key == KeyAction.None
                    ? info.About
                    : $"{info.About} ({GameKeys.Map.Cap(info.Key)})";
                Parts.Tip(_tabs.Tabs[i], tip);
            }
            bar.AddChild(_tabs);
            bar.AddChild(Parts.Gap());

            _hint = Parts.Text("", UoTheme.Ink);
            _hint.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            bar.AddChild(_hint);
            page.AddChild(bar);

            VBoxContainer holder = Parts.Column(0);
            holder.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            _loadingView = Parts.Empty("Carregando...", "Aguardando resposta do servidor.");
            _loadingHead = (Label) _loadingView.GetChild(0);
            _loadingDetail = (Label) _loadingView.GetChild(1);
            holder.AddChild(_loadingView);

            _emptyView = Parts.Empty("", " ");
            _emptyHead = (Label) _emptyView.GetChild(0);
            _emptyDetail = (Label) _emptyView.GetChild(1);
            _emptyRefresh = Parts.Press("Atualizar", () =>
            {
                ApplySwitch(_model.Refresh(NowMs()));
                Fill();
            }, 126);
            _emptyRefresh.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            _emptyView.AddChild(_emptyRefresh);
            holder.AddChild(_emptyView);

            _treeBody = Parts.Column(4);
            _treeBody.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var pad = new MarginContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            pad.AddThemeConstantOverride("margin_left", 6);
            pad.AddThemeConstantOverride("margin_right", 6);
            pad.AddThemeConstantOverride("margin_top", 6);
            pad.AddThemeConstantOverride("margin_bottom", 6);
            pad.AddChild(_treeBody);

            _scroll = new ScrollContainer
            {
                MouseFilter = Control.MouseFilterEnum.Pass,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            };
            _scroll.AddChild(pad);
            holder.AddChild(_scroll);

            _view = new UiTreeView(_treeBody, OnTreeButtonPressed, EmbeddedTextWidth, EmbeddedBarWidth);

            page.AddChild(Parts.Sheet(holder));
            return page;
        }

        // --- data and lifecycle ------------------------------------------------------------------------

        public override void Read(World world)
        {
            if (ShardPane.Staged != null)
                return;
            if (_model.State == LabyrinthLoadState.Idle)
            {
                ApplySwitch(_model.Select(_model.ActiveTab, NowMs(), recordHistory: false, force: true));
                return;
            }
            _model.Tick(NowMs());
        }

        public override void Sample() => _model.LoadSample(LabyrinthTab.Progress);

        public override void Fill()
        {
            if (_tabs == null)
                return;

            _view?.Tick();

            if (_drawnVersion == _model.Version && _mountedTreeVersion == _model.TreeVersion)
                return;

            LabyrinthTabInfo info = _model.Active;
            _tabs.Open(LabyrinthModel.IndexOf(info.Tab));

            if (_back != null)
                _back.Disabled = !_model.CanBack;
            if (_forward != null)
                _forward.Disabled = !_model.CanForward;

            string keyHint = info.Key switch
            {
                KeyAction.Labyrinth => GameKeys.Map.Cap(KeyAction.Labyrinth),
                KeyAction.Progress => $"{GameKeys.Map.Cap(KeyAction.Progress)} / {GameKeys.Map.Cap(KeyAction.Essences)}",
                KeyAction.Rumours => GameKeys.Map.Cap(KeyAction.Rumours),
                _ => "",
            };
            _hint.Text = _model.State == LabyrinthLoadState.Loading
                ? "Atualizando..."
                : keyHint.Length > 0 ? $"Tecla: {keyHint}" : "";

            if (_mountedTreeVersion != _model.TreeVersion)
            {
                if (_model.State == LabyrinthLoadState.Ready && _model.Tree != null)
                    _view.Mount(_model.Tree);
                else
                    _view.Clear();
                _mountedTreeVersion = _model.TreeVersion;
                _scroll.ScrollVertical = 0;
                _scroll.ScrollHorizontal = 0;
            }

            _loadingView.Visible = _model.State == LabyrinthLoadState.Loading;
            _emptyView.Visible = _model.State is LabyrinthLoadState.Empty or LabyrinthLoadState.Error or LabyrinthLoadState.Idle;
            _scroll.Visible = _model.State == LabyrinthLoadState.Ready;

            if (_model.State == LabyrinthLoadState.Loading)
            {
                _loadingHead.Text = "Carregando...";
                _loadingDetail.Text = $"Pedindo «{info.Title}» ao servidor.";
            }
            else if (_model.State == LabyrinthLoadState.Error)
            {
                _emptyHead.Text = "Não foi possível mostrar esta aba.";
                _emptyDetail.Text = _model.ErrorMessage.Length > 0 ? _model.ErrorMessage : "Tente atualizar em instantes.";
            }
            else if (_model.State is LabyrinthLoadState.Empty or LabyrinthLoadState.Idle)
            {
                _emptyHead.Text = info.EmptyTitle;
                _emptyDetail.Text = info.EmptyDetail;
            }

            _drawnVersion = _model.Version;
        }

        public override bool Back()
        {
            if (!_model.CanBack)
                return false;
            ApplySwitch(_model.GoBack(NowMs()));
            Fill();
            return true;
        }

        public override bool Key(string key, bool shift, bool echo)
        {
            if (echo)
                return false;
            switch (key)
            {
                case "F5":
                    ApplySwitch(_model.Refresh(NowMs()));
                    Fill();
                    return true;
                case "Backspace" when _model.CanBack:
                    ApplySwitch(_model.GoBack(NowMs()));
                    Fill();
                    return true;
                default:
                    return false;
            }
        }

        public override void Closed()
        {
            if (_model.CloseAll() is { } open)
                SendClose(open);
            _view?.Clear();
            _view = null;
            _mountedTreeVersion = -1;
            _drawnVersion = -1;
        }

        // --- server routing ----------------------------------------------------------------------------

        private void Receive(uint number, UiUpdate update, Action<byte[]> send)
        {
            _send = send;
            switch (update?.Op)
            {
                case null:
                    if (_model.OnMalformed(number) is { } bad)
                        Refuse(bad, "it is malformed");
                    break;

                case UiOp.Open when UiTree.Open(update.Root) is { } tree:
                    LabyrinthOpenResult opened = _model.OnOpen(number, update.Title, tree, NowMs(), Shown);
                    if (opened.Action == LabyrinthOpenAction.CloseStale)
                    {
                        SendClose(number);
                        return;
                    }
                    if (opened.ClosePrevious is { } prev)
                        SendClose(prev);
                    if (opened.Action == LabyrinthOpenAction.Accept)
                    {
                        if (!Shown)
                            GamePanel.Open(PageId.Labyrinth);
                        else
                            Fill();
                    }
                    break;

                case UiOp.Open:
                    if (_model.OnMalformed(number) is { } tooBig)
                        Refuse(tooBig, "it breaks a limit");
                    break;

                case UiOp.Change:
                    LabyrinthChangeAction change = _model.OnChange(number);
                    if (change == LabyrinthChangeAction.CloseStale)
                    {
                        SendClose(number);
                        return;
                    }
                    if (change != LabyrinthChangeAction.Apply)
                        return;

                    bool ok = _view != null
                        ? _view.Apply(update.Changes)
                        : ApplyToModelTree(_model.Tree, update.Changes);
                    if (!ok)
                    {
                        if (_model.OnMalformed(number) is { } broken)
                            Refuse(broken, "a change does not fit it");
                    }
                    else
                    {
                        _model.MarkChanged();
                        if (Shown)
                            Fill();
                    }
                    break;

                case UiOp.Close:
                    _model.OnClose(number);
                    if (Shown)
                        Fill();
                    break;
            }
        }

        private static bool ApplyToModelTree(UiTree tree, List<UiChange> changes)
        {
            if (tree == null)
                return false;
            foreach (UiChange change in changes)
                if (!tree.Apply(change))
                    return false;
            return true;
        }

        private void ApplySwitch(LabyrinthSwitchResult result)
        {
            if (result.CloseWindow is { } toClose)
                SendClose(toClose);
            if (!string.IsNullOrEmpty(result.RequestWord) && ShardPane.Staged == null)
                GameKeys.Ask(result.RequestWord);
        }

        private void OnTreeButtonPressed(ushort nodeId)
        {
            if (_model.OpenWindow is not { } window)
                return;
            _model.NoteButtonPressed(NowMs());
            _send(UiWire.PressEvent(window, nodeId));
        }

        private void Refuse(uint number, string why)
        {
            Log.Warn($"Refused labyrinth window {number}: {why}");
            SendClose(number);
            if (Shown)
                Fill();
        }

        private void SendClose(uint number) => _send(UiWire.CloseEvent(number));

        private static ulong NowMs() => Godot.Time.GetTicksMsec();
    }
}
