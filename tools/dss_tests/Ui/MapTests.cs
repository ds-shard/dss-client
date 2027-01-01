// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>Pure logic of the Map page: zoom, projection, panning, edge clamping, markers and companions.</summary>
internal static class MapTests
{
    public static void Run(Action<bool, string> check)
    {
        var model = new MapModel();
        model.SetPlayer(1400, 1600, 10, 1, "Joana", "10° 00'S, 20° 00'E", 6144, 4096);

        check(model.Following && model.CenterX == 1400 && model.CenterY == 1600 && model.ViewMap == 1,
            "following player centers camera on player and facet");
        check(model.Zoom == 1f && MapModel.ZoomText(model.Zoom) == "100%",
            "default zoom starts at 100%");

        // Whoever was looking elsewhere and goes through a portal sees where they came out.
        model.FocusPoint(900, 900);
        model.SetPlayer(1401, 1600, 10, 1, "Joana", "", 6144, 4096);
        check(!model.Following && model.CenterX == 900, "a step on the same map leaves the free view alone");
        model.SetPlayer(1877, 164, 0, 2, "Joana", "", 2304, 1600);
        check(model.Following && model.ViewMap == 2 && model.CenterX == 1877 && model.CenterY == 164 && model.MapWidth == 2304,
            "on another map the view goes with the player");
        model.SwitchViewMap(1, 6144, 4096);
        model.SetPlayer(1878, 164, 0, 2, "Joana", "", 2304, 1600);
        check(!model.Following && model.ViewMap == 1, "another map that is looked at stays until the player leaves theirs");
        model.SetPlayer(1400, 1600, 10, 1, "Joana", "10° 00'S, 20° 00'E", 6144, 4096);

        // Zoom stepping and clamping.
        check(model.StepZoom(1) && model.Zoom == 1.5f && MapModel.ZoomText(model.Zoom) == "150%",
            "stepping zoom in advances to next level");
        for (int i = 0; i < 20; i++)
            model.StepZoom(1);
        check(model.ZoomIndex == MapModel.Zooms.Length - 1 && !model.StepZoom(1) && model.ShouldDrawGrid,
            "zoom clamps at maximum and enables tile grid");
        for (int i = 0; i < 20; i++)
            model.StepZoom(-1);
        check(model.ZoomIndex == 0 && !model.StepZoom(-1) && !model.ShouldDrawGrid,
            "zoom clamps at minimum and hides tile grid");
        model.SetZoomIndex(MapModel.DefaultZoomIndex);

        // Coordinate projection round-trip for both rotated (45 deg) and north-up maps.
        foreach (bool flip in new[] { false, true })
        {
            model.FlipMap = flip;
            foreach (int zoomIdx in new[] { 1, 4, 6, 8 })
            {
                model.SetZoomIndex(zoomIdx);
                foreach ((int wx, int wy) in new[] { (1400, 1600), (1440, 1575), (1320, 1690), (1512, 1648) })
                {
                    (float cx, float cy) = model.WorldToCanvas(wx, wy, 500, 380);
                    (int rx, int ry) = model.CanvasToWorld(cx, cy, 500, 380);
                    check(Math.Abs(rx - wx) <= 1 && Math.Abs(ry - wy) <= 1,
                        $"projection round-trips ({wx},{wy}) at flip={flip} zoom={model.Zoom}");
                }
            }
        }

        // North (-1, -1 in UO) projects straight up when FlipMap is enabled.
        model.FlipMap = true;
        model.SetZoomIndex(MapModel.DefaultZoomIndex);
        (float centerCx, float centerCy) = model.WorldToCanvas(1400, 1600, 400, 300);
        (float northCx, float northCy) = model.WorldToCanvas(1350, 1550, 400, 300);
        check(MathF.Abs(northCx - centerCx) < 0.01f && northCy < centerCy - 50f,
            "with 45 degree rotation, UO north (-X,-Y) points straight up");

        // Drag panning shifts camera and leaves follow mode; CenterOnPlayer restores following.
        model.FlipMap = false;
        model.SetZoomIndex(4); // 1x
        model.PanByCanvasDelta(40, -25);
        check(!model.Following && MathF.Abs(model.CenterX - 1360) < 0.01f && MathF.Abs(model.CenterY - 1625) < 0.01f,
            "dragging right/up pans camera left/down and enables free view");

        model.PanByCanvasDelta(100_000, 100_000);
        check(model.CenterX == 0 && model.CenterY == 0, "panning clamps to map lower bounds");
        model.PanByCanvasDelta(-100_000, -100_000);
        check(model.CenterX == 6144 && model.CenterY == 4096, "panning clamps to map upper bounds");

        model.CenterOnPlayer();
        check(model.Following && model.CenterX == 1400 && model.CenterY == 1600,
            "CenterOnPlayer snaps back and resumes following");

        // Edge clamping keeps off-screen companions along the correct ray.
        (float insideX, float insideY, bool insideClamped) = MapModel.ClampToEdge(220, 140, 400, 300, 10);
        check(!insideClamped && insideX == 220 && insideY == 140, "in-bounds point is not clamped");
        (float eastX, float eastY, bool eastClamped) = MapModel.ClampToEdge(900, 150, 400, 300, 12);
        check(eastClamped && MathF.Abs(eastX - 388) < 0.01f && MathF.Abs(eastY - 150) < 0.01f,
            "point far to the right clamps to right margin");
        (float cornerX, float cornerY, bool cornerClamped) = MapModel.ClampToEdge(-400, -300, 400, 300, 10);
        check(cornerClamped && cornerX >= 9.9f && cornerY >= 9.9f && cornerX < 200 && cornerY < 150,
            "point far top-left clamps inside top-left quadrant");

        // Marker parsers: CSV/.usr, UOAM .map, Ultima Mapper .xml.
        List<MapMarker> csv = MapModel.ParseCsvMarkers(
            "1436,1696,1,Banco de Britain,bank,yellow,2\nbad,line\n1200,1300,0,Mina,,blue\n",
            "Pessoal", editable: true);
        check(csv.Count == 2 && csv[0].Name == "Banco de Britain" && csv[0].ColorName == "yellow" && csv[0].Editable,
            "CSV/usr parser loads valid rows and skips malformed ones");

        List<MapMarker> uoam = MapModel.ParseUoamMarkers(
            "3\n+BANK: 1436 1696 1 Banco Central\n-INN: 1500 1600 1 Estalagem do Sul\ninvalid line\n",
            "Cidades");
        check(uoam.Count == 2 && uoam[0].Name == "Banco Central" && uoam[1].X == 1500 && !uoam[0].Editable,
            "UOAM .map parser reads + and - entries");

        List<MapMarker> xml = MapModel.ParseXmlMarkers(
            "<Pack><Marker X=\"1410\" Y=\"1610\" Facet=\"1\" Name=\"Portão da Lua\" Icon=\"gate\" /></Pack>",
            "Portais");
        check(xml.Count == 1 && xml[0].Name == "Portão da Lua" && xml[0].MapId == 1,
            "XML parser reads Ultima Mapper markers");

        // User marker creation, formatting round-trip, search and removal.
        model.SetMarkers(csv, uoam);
        MapMarker? added = model.AddUserMarker("  Poção, Curandeiro  ", 1412, 1608, 1, "purple");
        check(added is { Name: "Poção  Curandeiro", Editable: true, ColorName: "purple" },
            "adding user marker cleans commas and whitespace");
        check(model.AddUserMarker("   ", 100, 100, 1) == null, "blank marker name is rejected");
        string serialized = MapModel.FormatUserMarkerLine(added!.Value);
        List<MapMarker> reparsed = MapModel.ParseCsvMarkers(serialized, "Pessoal", editable: true);
        check(reparsed.Count == 1 && reparsed[0].Name == added.Value.Name && reparsed[0].X == 1412 && reparsed[0].ColorName == "purple",
            "user marker serializes and parses back losslessly");

        model.Search = "pocao";
        List<MapMarker> found = model.ListedMarkers();
        check(found.Count == 1 && found[0].Name == added.Value.Name,
            "marker search ignores accents and filters to viewed facet");
        model.Search = "";
        check(model.ListedMarkers().All(m => m.MapId == 1),
            "listed markers belong only to the active facet");
        check(model.RemoveUserMarker(added.Value) && !model.RemoveUserMarker(uoam[0]),
            "editable user markers can be removed while pack markers cannot");

        // Companions sorting & search.
        model.SetCompanions(new[]
        {
            new MapCompanion(1, "Tomé", 120, 120, 0, 50, false, false, true),
            new MapCompanion(2, "Sebastião", 1450, 1610, 1, 40, false, false, true),
            new MapCompanion(3, "Marta", 1405, 1602, 1, 95, true, false, true),
        });
        List<MapCompanion> party = model.ListedCompanions();
        check(party.Count == 3 && party[0].Name == "Marta" && party[1].Name == "Sebastião" && party[2].Name == "Tomé",
            "companions sort same-facet nearest first");
        model.Search = "sebastiao";
        check(model.ListedCompanions().Count == 1, "companion search ignores accents");
        model.Search = "";

        // Distance & facet formatting.
        check(MapModel.DistanceText(0) == "aqui" && MapModel.DistanceText(1) == "a 1 passo" && MapModel.DistanceText(1200) == "a 1.200 passos",
            "Portuguese distance labels handle zero, singular and plural");
        check(MapModel.FacetName(0) == "Felucca" && MapModel.FacetName(1) == "Trammel" && MapModel.FacetName(9) == "Mapa 9",
            "facet names map known facets and fall back cleanly");

        check(model.NameOf(1) == "Trammel", "the maps of the client's files keep their names");
        model.OwnLand = true;
        check(model.NameOf(0) == "Rafdonia" && model.NameOf(2) == "2º andar do Labirinto", "a shard with land of its own has the city and the floors");
        model.OwnLand = false;
        check(model.Reach(600, 800) == 504, "a corner of the canvas is half its diagonal away");

        // Sample fills realistic edge cases for cards.
        model.FillSample();
        check(model.IsSample && model.ListedMarkers().Count >= 6 && model.Companions.Count >= 4,
            "Sample() fills markers and companions including edge cases");
    }
}
