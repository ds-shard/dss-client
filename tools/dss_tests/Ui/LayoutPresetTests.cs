// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>Pure tests for named window layout presets, 4K-to-1080p clamping, and damaged JSON recovery (#98).</summary>
internal static class LayoutPresetTests
{
    public static void Run(Action<bool, string> check)
    {
        var store = new LayoutPresetStore();
        check(store.Presets.Count == 0, "new preset store starts empty");

        // Save, rename, delete.
        var town = new PanelPlacement(100, 50, Open: true, Page: PageId.Bag, Compact: true, RailHidden: true);
        check(store.Save("Cidade", 1920, 1080, town), "saves named layout preset");
        check(!store.Save("   ", 1920, 1080, town), "rejects blank layout name");
        check(store.Find("cidade")?.Panel.Page == PageId.Bag, "lookup is case-insensitive");

        check(store.Save("Labirinto", 3840, 2160, new PanelPlacement(3000, 1600, Open: true, Page: PageId.Map)),
            "saves second layout preset");
        check(!store.Rename("Cidade", "Labirinto"), "refuses rename onto existing preset name");
        check(store.Rename("Cidade", "Oficina"), "renames existing preset");
        check(store.Find("Cidade") == null && store.Find("Oficina") != null, "rename replaces old name");

        // Roundtrip JSON.
        string json = store.ToJson();
        var reloaded = new LayoutPresetStore();
        check(reloaded.TryLoad(json, out string warn) && warn == null && reloaded.Presets.Count == 2,
            "roundtrips saved layouts through JSON cleanly");

        // Pages in windows of their own go along; a layout from before them has none.
        var apart = new WindowPlacement(PageId.Map, Open: true, 500, 60, 420, 400);
        store.Save("Janelas", 1920, 1080, town with { Windows = new[] { apart } });
        check(reloaded.TryLoad(store.ToJson(), out _)
            && reloaded.Find("Janelas")?.Panel.Windows?.Single() == apart
            && reloaded.Find("Oficina")?.Panel.Windows == null,
            "a layout keeps the windows that pages have of their own");

        // Damaged JSON falls back to default and reports a warning.
        check(!reloaded.TryLoad("{broken json", out string badWarn)
            && !string.IsNullOrEmpty(badWarn)
            && reloaded.Presets.Count == 0,
            "damaged JSON clears store and returns warning");
        check(!reloaded.TryLoad("[{\"Name\":\"\",\"ScreenWidth\":1280,\"ScreenHeight\":720,\"Panel\":null}]", out string corruptWarn)
            && !string.IsNullOrEmpty(corruptWarn)
            && reloaded.Presets.Count == 0,
            "corrupt preset entry falls back to default with warning");

        // 4K -> 1080p keeps the entire window whole and on screen.
        (int cx, int cy) = LayoutPresetStore.ClampWindow(3000, 1600, winW: 860, winH: 560, srcW: 3840, srcH: 2160, dstW: 1920, dstH: 1080);
        check(cx >= 0 && cy >= 0 && cx + 860 <= 1920 && cy + 560 <= 1080,
            $"4K layout clamps cleanly inside 1080p viewport ({cx},{cy})");

        // Delete.
        check(store.Delete("Oficina") && store.Find("Oficina") == null && !store.Delete("Oficina"),
            "deletes existing preset and reports missing");
    }
}
