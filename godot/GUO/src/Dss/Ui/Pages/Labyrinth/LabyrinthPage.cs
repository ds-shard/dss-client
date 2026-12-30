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
    /// The five shard windows of the Labyrinth (windows 1..5 in <c>dss</c> <c>windows.rs</c>) as the
    /// bookmarks of one open book (<see cref="LabyrinthLeaf"/>). When <see cref="GamePanel.On"/> is false, <see cref="ShardWindows"/>
    /// continues opening those windows as standalone <see cref="ShardWindow"/>s.
    /// </summary>
    internal sealed class LabyrinthPage : PanelPage
    {
        private readonly LabyrinthModel _model = new();

        private Button _back, _forward, _refresh, _emptyRefresh;
        private PartTabs _tabs;
        private Label _loadingDetail, _emptyHead, _emptyDetail;
        private VBoxContainer _loadingView, _emptyView;
        private LabyrinthLeaf _leaf;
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

        public override bool InBook => true;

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
                if (_leaf != null)
                    foreach (Control control in _leaf.Controls)
                        yield return control;
            }
        }

        public override Control Start
        {
            get
            {
                if (_model.State == LabyrinthLoadState.Ready && _leaf?.Start is { } first)
                    return first;
                if (_model.State is LabyrinthLoadState.Empty or LabyrinthLoadState.Error && _emptyRefresh != null)
                    return _emptyRefresh;
                return _tabs?.Tabs.FirstOrDefault(tab => !tab.Disabled) ?? (Control) _refresh;
            }
        }

        /// <summary>Down from the head and the bookmarks is what the part has to say, whatever stands nearer at the foot of the page.</summary>
        public override Control Toward(Control from, int dx, int dy) =>
            dy > 0 && _model.State == LabyrinthLoadState.Ready && _leaf?.Start is { } first && _leaf.Controls.All(control => control != from) ? first : null;

        public override void Stood(Control on) => _leaf?.Stood(on);

        public override IEnumerable<(string Key, string Does)> Hints
        {
            get
            {
                yield return ("Enter", "Escolher");
                yield return ("F5", "Atualizar");
            }
        }

        public override PartTabs Marks()
        {
            _tabs = Book.Marks(new PartTabs(LabyrinthModel.Tabs.Select(info => info.Label), index =>
            {
                ApplySwitch(_model.Select(LabyrinthModel.TabAt(index), NowMs(), recordHistory: true));
                Fill();
            }));
            for (int i = 0; i < LabyrinthModel.Tabs.Count; i++)
            {
                LabyrinthTabInfo info = LabyrinthModel.Tabs[i];
                string key = info.Tab switch
                {
                    LabyrinthTab.Progress => $" ({GameKeys.Map.Cap(KeyAction.Progress)} ou {GameKeys.Map.Cap(KeyAction.Essences)})",
                    _ when info.Key != KeyAction.None => $" ({GameKeys.Map.Cap(info.Key)})",
                    _ => "",
                };
                Parts.Tip(_tabs.Tabs[i], info.About + key);
            }
            return _tabs;
        }

        public override Control Head()
        {
            HBoxContainer steps = Parts.Row(6);
            steps.AddChild(Parts.Gap());
            steps.AddChild(_back = Parts.Tip(Parts.Press("←", () => ApplySwitch(_model.GoBack(NowMs())), 34), "Voltar para a parte anterior (Esc ou Apagar)"));
            steps.AddChild(_forward = Parts.Tip(Parts.Press("→", () => ApplySwitch(_model.GoForward(NowMs())), 34), "Avançar para a parte seguinte"));

            HBoxContainer asks = Parts.Row(6);
            asks.AddChild(Parts.Gap());
            asks.AddChild(_refresh = Parts.Tip(Parts.Press("Atualizar", () => ApplySwitch(_model.Refresh(NowMs())), 90), "Pedir de novo os dados desta parte (F5)"));
            return new Spread(steps, asks);
        }

        public override Control Build()
        {
            _mountedTreeVersion = -1;
            _drawnVersion = -1;

            _leaf = new LabyrinthLeaf(OnTreeButtonPressed);

            _loadingView = Parts.Empty("Carregando...", "Aguardando resposta do servidor.");
            _loadingDetail = (Label) _loadingView.GetChild(1);
            _leaf.Right.AddChild(_loadingView);

            _emptyView = Parts.Empty(" ", " ");
            _emptyHead = (Label) _emptyView.GetChild(0);
            _emptyHead.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _emptyDetail = (Label) _emptyView.GetChild(1);
            _emptyRefresh = Parts.Press("Atualizar", () =>
            {
                ApplySwitch(_model.Refresh(NowMs()));
                Fill();
            }, 126);
            _emptyRefresh.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            _emptyView.AddChild(_emptyRefresh);
            _leaf.Right.AddChild(_emptyView);

            return new Spread(_leaf.Left, _leaf.Right);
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

            _leaf.Tick();

            if (_drawnVersion == _model.Version && _mountedTreeVersion == _model.TreeVersion)
                return;

            LabyrinthTabInfo info = _model.Active;
            _tabs.Open(LabyrinthModel.IndexOf(info.Tab));

            if (_back != null)
                _back.Disabled = !_model.CanBack;
            if (_forward != null)
                _forward.Disabled = !_model.CanForward;

            bool ready = _model.State == LabyrinthLoadState.Ready && _model.Tree != null;
            _leaf.Fill(info, ready ? _model.Tree : null);
            _leaf.Written = ready;
            if (_mountedTreeVersion != _model.TreeVersion)
                _leaf.ToTop();
            _mountedTreeVersion = _model.TreeVersion;

            _loadingView.Visible = _model.State == LabyrinthLoadState.Loading;
            _emptyView.Visible = _model.State is LabyrinthLoadState.Empty or LabyrinthLoadState.Error or LabyrinthLoadState.Idle;

            if (_model.State == LabyrinthLoadState.Loading)
            {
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
            _leaf = null;
            _tabs = null;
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

                    if (!ApplyToModelTree(_model.Tree, update.Changes))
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
