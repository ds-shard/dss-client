// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using ShardUiNode = GUO.Dss.ShardUi.UiNode;

namespace GUO.Dss.Ui
{
    /// <summary>The five shard windows shown as sub-tabs of the Labyrinth page (dss windows.rs).</summary>
    internal enum LabyrinthTab : uint
    {
        Hour = 1,
        Progress = 2,
        Bestiary = 3,
        Epitaphs = 4,
        Tales = 5,
    }

    internal enum LabyrinthLoadState
    {
        Idle,
        Loading,
        Ready,
        Empty,
        Error,
    }

    internal enum LabyrinthOpenAction
    {
        Accept,
        CloseStale,
        Ignore,
    }

    internal enum LabyrinthChangeAction
    {
        Apply,
        CloseStale,
        Ignore,
    }

    internal readonly record struct LabyrinthTabInfo(
        LabyrinthTab Tab,
        uint Window,
        string Label,
        string Title,
        string About,
        string Word,
        KeyAction Key,
        string EmptyTitle,
        string EmptyDetail);

    internal readonly record struct LabyrinthSwitchResult(uint? CloseWindow, string RequestWord);

    internal readonly record struct LabyrinthOpenResult(LabyrinthOpenAction Action, uint? ClosePrevious);

    /// <summary>
    /// State and routing rules for the Labyrinth sub-tabs, independent of Godot and <c>World</c>
    /// so <c>tools/dss_tests</c> can verify them directly.
    /// </summary>
    internal sealed class LabyrinthModel
    {
        /// <summary>How long to wait for a shard window before treating the tab as empty.</summary>
        public const ulong LoadingTimeoutMs = 3500;

        public const int MaxHistory = 32;

        public static readonly IReadOnlyList<LabyrinthTabInfo> Tabs = new LabyrinthTabInfo[]
        {
            new(
                LabyrinthTab.Hour, 1, "Hora", "A hora do Labirinto",
                "As marés, os portais e o que muda com a hora.",
                "[labirinto", KeyAction.Labyrinth,
                "Sem ciclo ativo no momento.",
                "Não há informações de portais ou andares agora. Tente atualizar."),
            new(
                LabyrinthTab.Progress, 2, "Progresso", "Seu progresso",
                "Como você está, e as essências que juntou.",
                "[progresso", KeyAction.Progress,
                "Sem dados de progresso.",
                "O servidor ainda não enviou seu progresso de explorador."),
            new(
                LabyrinthTab.Bestiary, 3, "Bestiário", "Bestiário",
                "O que você já sabe das criaturas que encontrou.",
                "[bestiario", KeyAction.None,
                "Seu bestiário está vazio.",
                "Derrote uma criatura do Labirinto para registrá-la aqui."),
            new(
                LabyrinthTab.Epitaphs, 4, "Epitáfios", "Epitáfios",
                "Quem ficou lá dentro, e como.",
                "[epitafios", KeyAction.None,
                "Nenhum epitáfio ainda.",
                "Nenhum explorador da sua conta caiu em definitivo."),
            new(
                LabyrinthTab.Tales, 5, "Boatos", "Boatos",
                "O que você ouviu por aí.",
                "[boatos", KeyAction.Rumours,
                "Nenhum boato ouvido.",
                "Converse pela praça e pelo Labirinto para ouvir histórias."),
        };

        private readonly List<LabyrinthTab> _back = new();
        private readonly List<LabyrinthTab> _forward = new();
        private readonly HashSet<uint> _stale = new();
        private ulong _jumpAllowedUntilMs;

        public LabyrinthTab ActiveTab { get; private set; } = LabyrinthTab.Hour;

        public LabyrinthTabInfo Active => Info(ActiveTab);

        public LabyrinthLoadState State { get; private set; } = LabyrinthLoadState.Idle;

        public UiTree Tree { get; private set; }

        public string TreeTitle { get; private set; } = "";

        public string ErrorMessage { get; private set; } = "";

        public uint? OpenWindow { get; private set; }

        public ulong RequestedAtMs { get; private set; }

        public int Version { get; private set; }

        /// <summary>Bumped whenever the view must mount or clear the whole widget tree.</summary>
        public int TreeVersion { get; private set; }

        public bool CanBack => _back.Count > 0;

        public bool CanForward => _forward.Count > 0;

        public IReadOnlyList<LabyrinthTab> BackHistory => _back;

        public IReadOnlyList<LabyrinthTab> ForwardHistory => _forward;

        public static LabyrinthTabInfo Info(LabyrinthTab tab) => Tabs[IndexOf(tab)];

        public static int IndexOf(LabyrinthTab tab) => tab switch
        {
            LabyrinthTab.Hour => 0,
            LabyrinthTab.Progress => 1,
            LabyrinthTab.Bestiary => 2,
            LabyrinthTab.Epitaphs => 3,
            LabyrinthTab.Tales => 4,
            _ => 0,
        };

        public static LabyrinthTab TabAt(int index) =>
            Tabs[Math.Clamp(index, 0, Tabs.Count - 1)].Tab;

        public static LabyrinthTab? TabOfWindow(uint number) => number switch
        {
            1 => LabyrinthTab.Hour,
            2 => LabyrinthTab.Progress,
            3 => LabyrinthTab.Bestiary,
            4 => LabyrinthTab.Epitaphs,
            5 => LabyrinthTab.Tales,
            _ => null,
        };

        public static bool IsLabyrinthWindow(uint number) => TabOfWindow(number) != null;

        public static LabyrinthTab? TabOfAction(KeyAction action) => action switch
        {
            KeyAction.Labyrinth => LabyrinthTab.Hour,
            KeyAction.Progress or KeyAction.Essences => LabyrinthTab.Progress,
            KeyAction.Rumours => LabyrinthTab.Tales,
            _ => null,
        };

        public static bool Answers(KeyAction action) => TabOfAction(action) != null;

        /// <summary>Selects a sub-tab, returning any previous server window to close and the word to request.</summary>
        public LabyrinthSwitchResult Select(LabyrinthTab tab, ulong nowMs, bool recordHistory = true, bool force = false)
        {
            if (!force && tab == ActiveTab && State is LabyrinthLoadState.Loading or LabyrinthLoadState.Ready)
                return default;

            if (recordHistory && tab != ActiveTab)
            {
                Push(_back, ActiveTab);
                _forward.Clear();
            }

            uint? toClose = null;
            if (OpenWindow is { } open && open != (uint) tab)
            {
                toClose = open;
                _stale.Add(open);
                OpenWindow = null;
            }

            ActiveTab = tab;
            _stale.Remove((uint) tab);
            _jumpAllowedUntilMs = 0;
            Tree = null;
            TreeTitle = "";
            ErrorMessage = "";
            State = LabyrinthLoadState.Loading;
            RequestedAtMs = nowMs;
            TreeVersion++;
            Version++;
            return new LabyrinthSwitchResult(toClose, Info(tab).Word);
        }

        /// <summary>Re-requests the active sub-tab from the server.</summary>
        public LabyrinthSwitchResult Refresh(ulong nowMs) =>
            Select(ActiveTab, nowMs, recordHistory: false, force: true);

        /// <summary>Steps back in sub-tab history. Returns default when there is nowhere to go back.</summary>
        public LabyrinthSwitchResult GoBack(ulong nowMs)
        {
            if (_back.Count == 0)
                return default;

            Push(_forward, ActiveTab);
            LabyrinthTab target = _back[^1];
            _back.RemoveAt(_back.Count - 1);
            return Select(target, nowMs, recordHistory: false, force: true);
        }

        /// <summary>Steps forward in sub-tab history. Returns default when there is nowhere to go forward.</summary>
        public LabyrinthSwitchResult GoForward(ulong nowMs)
        {
            if (_forward.Count == 0)
                return default;

            Push(_back, ActiveTab);
            LabyrinthTab target = _forward[^1];
            _forward.RemoveAt(_forward.Count - 1);
            return Select(target, nowMs, recordHistory: false, force: true);
        }

        /// <summary>Allows a server-initiated tab jump shortly after pressing a button inside the embedded tree.</summary>
        public void NoteButtonPressed(ulong nowMs)
        {
            _jumpAllowedUntilMs = nowMs + LoadingTimeoutMs;
        }

        /// <summary>Routes an incoming <c>UiOp.Open</c> for windows 1..5.</summary>
        public LabyrinthOpenResult OnOpen(uint number, string title, UiTree tree, ulong nowMs, bool panelShowingLabyrinth)
        {
            if (TabOfWindow(number) is not { } tab)
                return new LabyrinthOpenResult(LabyrinthOpenAction.Ignore, null);

            bool jumpAllowed = _jumpAllowedUntilMs > 0 && nowMs <= _jumpAllowedUntilMs;
            if (!jumpAllowed && tab != ActiveTab)
            {
                if (State == LabyrinthLoadState.Loading || _stale.Contains(number) || panelShowingLabyrinth)
                    return new LabyrinthOpenResult(LabyrinthOpenAction.CloseStale, null);
            }

            uint? closePrevious = OpenWindow is { } prev && prev != number ? prev : null;
            if (closePrevious is { } closing)
                _stale.Add(closing);

            if (tab != ActiveTab)
            {
                if (panelShowingLabyrinth)
                {
                    Push(_back, ActiveTab);
                    _forward.Clear();
                }
                ActiveTab = tab;
            }

            _stale.Remove(number);
            _jumpAllowedUntilMs = 0;
            OpenWindow = number;
            Tree = tree;
            TreeTitle = title ?? "";
            ErrorMessage = "";
            State = LabyrinthLoadState.Ready;
            TreeVersion++;
            Version++;
            return new LabyrinthOpenResult(LabyrinthOpenAction.Accept, closePrevious);
        }

        /// <summary>Decides how to handle an incoming <c>UiOp.Change</c> for windows 1..5.</summary>
        public LabyrinthChangeAction OnChange(uint number)
        {
            if (!IsLabyrinthWindow(number))
                return LabyrinthChangeAction.Ignore;
            if (OpenWindow != number || Tree == null)
                return LabyrinthChangeAction.CloseStale;
            return LabyrinthChangeAction.Apply;
        }

        /// <summary>Handles a malformed update or a change that did not fit the open tree.</summary>
        public uint? OnMalformed(uint number)
        {
            if (!IsLabyrinthWindow(number))
                return null;
            if (OpenWindow == number)
            {
                OpenWindow = null;
                Tree = null;
                TreeTitle = "";
                ErrorMessage = "A resposta do servidor veio inválida.";
                State = LabyrinthLoadState.Error;
                TreeVersion++;
                Version++;
            }
            _stale.Remove(number);
            return number;
        }

        /// <summary>Handles an incoming <c>UiOp.Close</c> for windows 1..5.</summary>
        public void OnClose(uint number)
        {
            _stale.Remove(number);
            if (OpenWindow != number)
                return;
            OpenWindow = null;
            Tree = null;
            TreeTitle = "";
            if (State == LabyrinthLoadState.Ready)
                State = LabyrinthLoadState.Empty;
            TreeVersion++;
            Version++;
        }

        /// <summary>Notes that an incremental tree change succeeded.</summary>
        public void MarkChanged() => Version++;

        /// <summary>Checks whether a pending request timed out (server sent text instead of a window).</summary>
        public bool Tick(ulong nowMs)
        {
            if (State != LabyrinthLoadState.Loading)
                return false;
            if (nowMs < RequestedAtMs + LoadingTimeoutMs)
                return false;

            State = LabyrinthLoadState.Empty;
            TreeVersion++;
            Version++;
            return true;
        }

        /// <summary>Closes the active server window and resets transient state when the panel closes.</summary>
        public uint? CloseAll()
        {
            uint? toClose = OpenWindow;
            if (toClose is { } open)
                _stale.Add(open);

            OpenWindow = null;
            Tree = null;
            TreeTitle = "";
            ErrorMessage = "";
            _jumpAllowedUntilMs = 0;
            _back.Clear();
            _forward.Clear();
            State = LabyrinthLoadState.Idle;
            TreeVersion++;
            Version++;
            return toClose;
        }

        /// <summary>Loads realistic sample content for <c>tools/dss_ui</c> cards.</summary>
        public void LoadSample(LabyrinthTab tab = LabyrinthTab.Progress)
        {
            _back.Clear();
            _forward.Clear();
            _stale.Clear();
            if (tab != LabyrinthTab.Hour)
                _back.Add(LabyrinthTab.Hour);

            ActiveTab = tab;
            OpenWindow = null;
            ErrorMessage = "";
            UiTree sample = SampleTree(tab);
            Tree = sample;
            TreeTitle = Info(tab).Title;
            State = sample != null ? LabyrinthLoadState.Ready : LabyrinthLoadState.Empty;
            TreeVersion++;
            Version++;
        }

        /// <summary>Builds a sample <see cref="UiTree"/> for a sub-tab, or null for the empty-tab case.</summary>
        public static UiTree SampleTree(LabyrinthTab tab)
        {
            static ShardUiNode Text(ushort id, string text) => new() { Id = id, Kind = UiKind.Text, Text = text };
            static ShardUiNode Button(ushort id, string text) => new() { Id = id, Kind = UiKind.Button, Text = text };
            static ShardUiNode Bar(ushort id, uint value, uint max) => new() { Id = id, Kind = UiKind.Bar, Value = value, Max = max };
            static ShardUiNode Clock(ushort id, uint seconds) => new() { Id = id, Kind = UiKind.Countdown, Value = seconds };
            static ShardUiNode Row(ushort id, params ShardUiNode[] held) => new() { Id = id, Kind = UiKind.Row, Held = held.ToList() };
            static ShardUiNode Col(ushort id, params ShardUiNode[] held) => new() { Id = id, Kind = UiKind.Column, Held = held.ToList() };

            ShardUiNode root = tab switch
            {
                LabyrinthTab.Hour => Col(1,
                    Text(2, "As marés do Labirinto viram a cada ciclo. Enquanto o portal permanecer aberto na praça, exploradores podem descer e voltar com essências e pedras mágicas."),
                    Row(10, Text(11, "O portal Azul fecha em"), Clock(12, 845)),
                    Row(20, Text(21, "O portal Vermelho abre em"), Clock(22, 3930)),
                    Row(30, Text(31, "O 1º andar expulsa a todos em"), Clock(32, 2115)),
                    Button(40, "Ver seu progresso")),

                LabyrinthTab.Progress => Col(1,
                    Row(10, Text(11, "Nível 7"), Bar(12, 420, 600), Text(13, "1.820 de 2.000 de experiência")),
                    Row(20, Text(21, "Poder da alma"), Bar(22, 68, 100), Text(23, "68 de 100")),
                    Text(30, "Quedas que você ainda aguenta: 2 de 3"),
                    Text(31, "Ciclos no Labirinto: 14; seguidos sem cair: 5"),
                    Text(32, "Essências: 3 de 7 — algumas criaturas só revelam seus segredos após a primeira derrota confirmada na conta."),
                    Row(35, Text(36, "Próximo portal Azul fecha em"), Clock(37, 765)),
                    Row(80,
                        Col(100, Text(101, "Criatura"), Text(102, "Goblin das Cinzas"), Text(103, "Sentinela de Bronze"), Text(104, "Aranha do Véu")),
                        Col(200, Text(201, "Grau"), Text(202, "3"), Text(203, "5"), Text(204, "4")),
                        Col(300, Text(301, "Cor"), Text(302, "verde"), Text(303, "azul"), Text(304, "vermelha")),
                        Col(400, Text(401, "Domada"), Bar(402, 85, 100), Bar(403, 40, 100), Bar(404, 15, 100)),
                        Col(500, Text(501, "Poder"), Text(502, "\"essência 0\""), Text(503, "\"essência 1\""), Text(504, "nenhum"))),
                    Row(90, Button(91, "Voltar"), Text(92, "1 de 3"), Button(93, "Avançar")),
                    Row(40, Button(41, "Bestiário"), Button(42, "Epitáfios"), Button(43, "Boatos"))),

                LabyrinthTab.Bestiary => Col(1,
                    Row(80,
                        Col(100, Text(101, "Espécie"), Text(102, "Goblin das Cinzas"), Text(103, "Morcego do Poço")),
                        Col(200, Text(201, "Grau"), Text(202, "3"), Text(203, "1")),
                        Col(300, Text(301, "Vida"), Text(302, "48"), Text(303, "22")),
                        Col(400, Text(401, "Dano"), Text(402, "5 a 11"), Text(403, "2 a 5")),
                        Col(500, Text(501, "Essência"), Text(502, "verde"), Text(503, "amarela")),
                        Col(600, Text(601, "Pedras"), Text(602, "1 a 3"), Text(603, "nada")),
                        Col(700, Text(701, "Mortes"), Text(702, "12"), Text(703, "4"))),
                    Row(90, Button(91, "Voltar"), Text(92, "1 de 2"), Button(93, "Avançar"))),

                LabyrinthTab.Epitaphs => null, // Empty-tab case.

                LabyrinthTab.Tales => Col(1,
                    Row(80,
                        Col(100, Text(101, "O que dizem"), Text(102, "A porta leste do terceiro andar só cede quando a maré baixa.")),
                        Col(200, Text(201, "Quem diz"), Text(202, "velho ferreiro")),
                        Col(300, Text(301, "Quem nega"), Text(302, "ninguém")))),

                _ => null,
            };

            return root != null ? UiTree.Open(root) : null;
        }

        private static void Push(List<LabyrinthTab> stack, LabyrinthTab tab)
        {
            if (stack.Count > 0 && stack[^1] == tab)
                return;
            stack.Add(tab);
            if (stack.Count > MaxHistory)
                stack.RemoveAt(0);
        }
    }
}
