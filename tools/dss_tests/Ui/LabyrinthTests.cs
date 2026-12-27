// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The Labyrinth page model: wire window IDs, key routing, history, stale responses and empty timeouts.</summary>
internal static class LabyrinthTests
{
    public static void Run(Action<bool, string> check)
    {
        // Wire window numbers and command words match dss/crates/uo-world/src/windows.rs and bestiary.rs.
        check(LabyrinthModel.Tabs.Count == 5, "labyrinth has five sub-tabs");
        check(LabyrinthModel.TabOfWindow(1) == LabyrinthTab.Hour
            && LabyrinthModel.TabOfWindow(2) == LabyrinthTab.Progress
            && LabyrinthModel.TabOfWindow(3) == LabyrinthTab.Bestiary
            && LabyrinthModel.TabOfWindow(4) == LabyrinthTab.Epitaphs
            && LabyrinthModel.TabOfWindow(5) == LabyrinthTab.Tales
            && LabyrinthModel.TabOfWindow(0) == null
            && LabyrinthModel.TabOfWindow(6) == null, "only wire windows 1..5 map to labyrinth sub-tabs");
        check(LabyrinthModel.Info(LabyrinthTab.Hour).Word == "[labirinto"
            && LabyrinthModel.Info(LabyrinthTab.Progress).Word == "[progresso"
            && LabyrinthModel.Info(LabyrinthTab.Bestiary).Word == "[bestiario"
            && LabyrinthModel.Info(LabyrinthTab.Epitaphs).Word == "[epitafios"
            && LabyrinthModel.Info(LabyrinthTab.Tales).Word == "[boatos", "command words match the server");

        // Key routing: Labyrinth, Progress, Essences and Rumours are answered by the right sub-tabs.
        check(LabyrinthModel.Answers(KeyAction.Labyrinth)
            && LabyrinthModel.Answers(KeyAction.Progress)
            && LabyrinthModel.Answers(KeyAction.Essences)
            && LabyrinthModel.Answers(KeyAction.Rumours)
            && !LabyrinthModel.Answers(KeyAction.Backpack)
            && !LabyrinthModel.Answers(KeyAction.None), "answers only labyrinth-related key actions");
        check(LabyrinthModel.TabOfAction(KeyAction.Labyrinth) == LabyrinthTab.Hour
            && LabyrinthModel.TabOfAction(KeyAction.Progress) == LabyrinthTab.Progress
            && LabyrinthModel.TabOfAction(KeyAction.Essences) == LabyrinthTab.Progress
            && LabyrinthModel.TabOfAction(KeyAction.Rumours) == LabyrinthTab.Tales, "key actions map to sub-tabs");

        static UiTree Tree(ushort id, string text) =>
            UiTree.Open(new UiNode { Id = id, Kind = UiKind.Text, Text = text })!;

        var model = new LabyrinthModel();
        check(model.ActiveTab == LabyrinthTab.Hour && model.State == LabyrinthLoadState.Idle, "starts idle on hour tab");

        // Select hour, receive open.
        LabyrinthSwitchResult sw = model.Select(LabyrinthTab.Hour, nowMs: 1000, recordHistory: false);
        check(sw.CloseWindow == null && sw.RequestWord == "[labirinto" && model.State == LabyrinthLoadState.Loading, "selecting hour sends [labirinto");
        LabyrinthOpenResult op = model.OnOpen(1, "The Labyrinth", Tree(1, "Portal aberto"), nowMs: 1200, panelShowingLabyrinth: true);
        check(op.Action == LabyrinthOpenAction.Accept && op.ClosePrevious == null
            && model.State == LabyrinthLoadState.Ready && model.OpenWindow == 1, "open for active tab is accepted");

        // Switch to bestiary: closes window 1, pushes Hour to back history.
        sw = model.Select(LabyrinthTab.Bestiary, nowMs: 2000);
        check(sw.CloseWindow == 1 && sw.RequestWord == "[bestiario"
            && model.ActiveTab == LabyrinthTab.Bestiary && model.CanBack && !model.CanForward, "switching tab closes previous and records history");

        // Late open for stale window 1 is rejected and closed.
        op = model.OnOpen(1, "The Labyrinth", Tree(1, "Velho"), nowMs: 2100, panelShowingLabyrinth: true);
        check(op.Action == LabyrinthOpenAction.CloseStale && model.ActiveTab == LabyrinthTab.Bestiary
            && model.State == LabyrinthLoadState.Loading, "stale open for old tab is closed and ignored");

        // Empty-window timeout when server prints a system message instead of sending UiOp.Open.
        check(!model.Tick(nowMs: 2000 + LabyrinthModel.LoadingTimeoutMs - 1) && model.State == LabyrinthLoadState.Loading, "stays loading before timeout");
        check(model.Tick(nowMs: 2000 + LabyrinthModel.LoadingTimeoutMs) && model.State == LabyrinthLoadState.Empty, "transitions to empty after timeout");

        // Back and forward history.
        sw = model.GoBack(nowMs: 6000);
        check(sw.RequestWord == "[labirinto" && model.ActiveTab == LabyrinthTab.Hour
            && !model.CanBack && model.CanForward, "back returns to hour");
        sw = model.GoForward(nowMs: 6100);
        check(sw.RequestWord == "[bestiario" && model.ActiveTab == LabyrinthTab.Bestiary
            && model.CanBack && !model.CanForward, "forward returns to bestiary");

        // Server-initiated cross-link after pressing an embedded button.
        sw = model.Select(LabyrinthTab.Hour, nowMs: 7000);
        model.OnOpen(1, "The Labyrinth", Tree(1, "Portal"), nowMs: 7100, panelShowingLabyrinth: true);
        model.NoteButtonPressed(nowMs: 7200);
        op = model.OnOpen(2, "How you stand", Tree(1, "Progresso"), nowMs: 7300, panelShowingLabyrinth: true);
        check(op.Action == LabyrinthOpenAction.Accept && op.ClosePrevious == 1
            && model.ActiveTab == LabyrinthTab.Progress && model.OpenWindow == 2, "button jump opens target tab and closes previous");

        // Change routing: active window applies, unrelated window closes stale.
        check(model.OnChange(2) == LabyrinthChangeAction.Apply, "change for active window applies");
        check(model.OnChange(1) == LabyrinthChangeAction.CloseStale, "change for non-active window closes stale");
        check(model.OnChange(99) == LabyrinthChangeAction.Ignore, "change for non-labyrinth window is ignored");

        // Close event and CloseAll.
        model.OnClose(2);
        check(model.OpenWindow == null && model.State == LabyrinthLoadState.Empty, "server close clears open window");
        model.OnOpen(2, "How you stand", Tree(1, "De novo"), nowMs: 8000, panelShowingLabyrinth: true);
        check(model.CloseAll() == 2 && model.OpenWindow == null && model.State == LabyrinthLoadState.Idle && !model.CanBack, "CloseAll returns window to close and resets state");

        // Chat-initiated open when panel is not showing Labyrinth switches to that tab.
        op = model.OnOpen(5, "What they say", Tree(1, "Boato"), nowMs: 9000, panelShowingLabyrinth: false);
        check(op.Action == LabyrinthOpenAction.Accept && model.ActiveTab == LabyrinthTab.Tales
            && model.OpenWindow == 5 && model.State == LabyrinthLoadState.Ready, "chat open accepts and switches to tales");

        // Malformed updates.
        check(model.OnMalformed(5) == 5 && model.State == LabyrinthLoadState.Error && model.OpenWindow == null, "malformed update moves to error and returns window to close");

        // Sample trees are valid UiTrees, with epitaphs exercising the empty case.
        check(LabyrinthModel.SampleTree(LabyrinthTab.Hour) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Progress) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Bestiary) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Tales) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Epitaphs) == null, "sample trees validate and include an empty tab");
    }
}
