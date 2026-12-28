// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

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

        Leaves(check);

        // Sample trees are valid UiTrees, with epitaphs exercising the empty case.
        check(LabyrinthModel.SampleTree(LabyrinthTab.Hour) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Progress) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Bestiary) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Tales) != null
            && LabyrinthModel.SampleTree(LabyrinthTab.Epitaphs) == null, "sample trees validate and include an empty tab");
    }

    /// <summary>How a shard window lies on the two pages of the book.</summary>
    private static void Leaves(Action<bool, string> check)
    {
        var leaf = new LabyrinthLeafModel();
        leaf.Read(null);
        check(leaf.Entries.Count == 0 && leaf.Entry == null && leaf.Notes.Count == 0, "nothing sent is nothing written");

        leaf.Read(LabyrinthModel.SampleTree(LabyrinthTab.Bestiary));
        check(leaf.Entries.Select(entry => entry.Name).SequenceEqual(new[] { "Goblin das Cinzas", "Morcego do Poço" }), "the first column of a table is the list");
        check(leaf.Entry.Facts.Count == 6 && leaf.Entry.Facts[1] == ("Vida", new LeafCell("48")), "the other columns are said of the picked line, each under its head");
        check(leaf.Pager?.Held[2].Id == 93 && leaf.Notes.Count == 0, "the buttons that turn the table are no note");
        check(LabyrinthLeafModel.Line(leaf.Entry) == new RowText("Goblin das Cinzas", "Grau 3"), "a word as short as a grade stands beside the name");

        leaf.Pick(1);
        leaf.Read(LabyrinthModel.SampleTree(LabyrinthTab.Bestiary));
        check(leaf.Entry.Name == "Morcego do Poço", "the picked line stays picked when the shard sends the table again");
        leaf.Read(LabyrinthModel.SampleTree(LabyrinthTab.Progress));
        check(leaf.Picked == 0 && leaf.Entry.Name == "Goblin das Cinzas", "with another table the first line is picked");
        check(leaf.Entry.Facts[2].Cell.Far == 0.85f && LabyrinthLeafModel.Line(leaf.Entry).Far == 0.85f, "a bar in a table is how full something is");
        check(leaf.Notes.Count == 6 && LabyrinthLeafModel.Gauge(leaf.Notes[0]) is ("Nível 7", { Far: 0.7f }), "what is no table is a note, and a bar with its words a gauge");
        check(leaf.Notes.All(note => note.Id != 40), "buttons that go where the bookmarks go are left out");

        leaf.Read(LabyrinthModel.SampleTree(LabyrinthTab.Hour));
        check(leaf.Entries.Count == 0 && leaf.Notes.Count == 5, "a window without a table is all notes, its button too");
        leaf.Read(LabyrinthModel.SampleTree(LabyrinthTab.Tales));
        check(LabyrinthLeafModel.Line(leaf.Entry).Said == "", "a long second column does not stand beside the name");
    }
}
