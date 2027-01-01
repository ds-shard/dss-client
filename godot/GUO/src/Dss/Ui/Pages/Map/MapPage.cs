// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using GUO.Assets;
using GUO.Configuration;
using GUO.Dss.LiveMap;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// The world map inside the panel: the land of a <see cref="MapSurface"/>, zoom,
    /// drag/keyboard panning, markers, party companions and display options.
    /// </summary>
    internal sealed class MapPage : PanelPage
    {
        private const int SideWidth = 264;

        private const string ZoomKey = "mapa.zoom",
            FlipKey = "mapa.girar",
            MarkersKey = "mapa.marcadores",
            NamesKey = "mapa.nomes",
            PartyKey = "mapa.grupo",
            MobilesKey = "mapa.criaturas",
            CoordsKey = "mapa.coordenadas",
            GridKey = "mapa.grade";

        private readonly MapModel _model = new();
        private readonly MapSurface _surface = new();
        private readonly List<ListRow> _markerRows = new();
        private readonly List<ListRow> _partyRows = new();
        private readonly List<Button> _facetButtons = new();

        private bool _markersLoaded;
        private bool _addingMarker;
        private string _newMarkerColor = "blue";
        private List<MapMarker> _shownMarkers = new();
        private List<MapCompanion> _shownCompanions = new();

        // Head controls
        private LineEdit _search;
        private Button _zoomOut, _zoomIn, _center;
        private Label _zoomLabel;

        // Body controls
        private MapCanvas _canvas;
        private PartTabs _tabs;
        private Control _markersPane, _partyPane, _optionsPane;
        private VBoxContainer _markersList, _partyList, _markersEmpty, _partyEmpty, _addForm;
        private ScrollContainer _markersScroll, _partyScroll, _optionsScroll;
        private Label _markersEmptyHead, _markersEmptyWhy;
        private HBoxContainer _markerActions;
        private Button _addButton, _removeButton;
        private LineEdit _markName, _markX, _markY;
        private Button _markColor, _markSave, _markCancel;
        private Label _markError;
        private CheckBox _flipBox, _markersBox, _namesBox, _partyBox, _mobilesBox, _coordsBox, _gridBox;

        public MapPage() : base(PageId.Map) => LoadRemembered();

        public override bool Takes(Gump classic) => classic is WorldMapGump;

        public override void OpenClassic(World world) => GameActions.OpenWorldMap(world);

        public override LineEdit Search => _narrow ? null : _search;

        public override IEnumerable<Control> Controls
        {
            get
            {
                yield return _search;
                yield return _zoomOut;
                yield return _zoomIn;
                yield return _center;
                yield return _canvas;
                if (_tabs != null)
                    foreach (Button tab in _tabs.Tabs)
                        yield return tab;
                if (_model.Tab == MapTab.Markers)
                {
                    if (_addingMarker)
                    {
                        yield return _markName;
                        yield return _markX;
                        yield return _markY;
                        yield return _markColor;
                        yield return _markSave;
                        yield return _markCancel;
                    }
                    else
                    {
                        foreach (ListRow row in _markerRows)
                            yield return row;
                        yield return _markersScroll?.GetVScrollBar();
                        yield return _addButton;
                        yield return _removeButton;
                    }
                }
                else if (_model.Tab == MapTab.Party)
                {
                    foreach (ListRow row in _partyRows)
                        yield return row;
                    yield return _partyScroll?.GetVScrollBar();
                }
                else
                {
                    yield return _flipBox;
                    yield return _markersBox;
                    yield return _namesBox;
                    yield return _partyBox;
                    yield return _mobilesBox;
                    yield return _coordsBox;
                    yield return _gridBox;
                    foreach (Button facet in _facetButtons)
                        yield return facet;
                    yield return _optionsScroll?.GetVScrollBar();
                }
            }
        }

        public override Control Start
        {
            get
            {
                if (_addingMarker)
                    return _markName;
                if (_narrow)
                    return _zoomIn;
                if (_model.Tab == MapTab.Markers)
                    return (Control) _markerRows.FirstOrDefault(r => r.Visible) ?? _addButton;
                if (_model.Tab == MapTab.Party)
                    return (Control) _partyRows.FirstOrDefault(r => r.Visible) ?? _tabs?.Tabs[1];
                return _flipBox;
            }
        }

        /// <summary>
        /// From a marker of the player's own the arrow to the right goes to what removes it: on the way down
        /// there the keyboard stands on other markers, and those of the cities are not to be removed.
        /// </summary>
        public override Control Toward(Control from, int dx, int dy) =>
            dx > 0 && from is ListRow row && _markerRows.Contains(row) && !_removeButton.Disabled ? _removeButton : null;

        public override IEnumerable<(string Key, string Does)> Hints => _addingMarker
            ? new[] { ("Enter", "Salvar marcador"), ("Esc", "Cancelar") }
            : _narrow ? new[] { ("Home", "Centralizar") }
            : new[] { ("+/-", "Zoom"), ("Shift+Setas", "Mover"), ("Home", "Centralizar") };

        // --- building controls --------------------------------------------------------------------------

        /// <summary>From how wide on there is room for the search and the list beside the map.</summary>
        private const float WideFrom = 580, LabelFrom = 344;

        private bool _narrow;
        private Control _frame, _side;

        public override void Fit(float wide)
        {
            _narrow = wide < WideFrom;
            _zoomLabel.Visible = wide >= LabelFrom;
            Divide();
        }

        /// <summary>A narrow page is all map, or all of the form while a marker is made.</summary>
        private void Divide()
        {
            if (_frame == null)
                return;
            _frame.Visible = !_narrow || !_addingMarker;
            _side.Visible = !_narrow || _addingMarker;
            _side.SizeFlagsHorizontal = _narrow ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill;
            _tabs.Visible = _search.Visible = _center.Visible = !_narrow;
        }

        public override Control Head()
        {
            HBoxContainer head = Parts.Row(6);
            _search = Parts.Search(_model.Search, text =>
            {
                _model.Search = text;
                Fill();
            }, "Procurar lugar...");
            head.AddChild(_search);

            _zoomOut = Parts.Tip(Parts.Press("-", () => StepZoom(-1), 30), "Afastar (-)");
            _zoomLabel = Parts.Text(MapModel.ZoomText(_model.Zoom));
            _zoomLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _zoomLabel.CustomMinimumSize = new Vector2(46, 0);
            _zoomIn = Parts.Tip(Parts.Press("+", () => StepZoom(1), 30), "Aproximar (+)");
            _center = Parts.Tip(Parts.Press("Centralizar", CenterOnPlayer, 100), "Voltar para o seu personagem (Home)");

            head.AddChild(_zoomOut);
            head.AddChild(_zoomLabel);
            head.AddChild(_zoomIn);
            head.AddChild(_center);
            return head;
        }

        public override Control Build()
        {
            _markerRows.Clear();
            _partyRows.Clear();
            _facetButtons.Clear();

            HBoxContainer body = Parts.Row(8);
            body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            // Left: dark-framed map viewport.
            var frame = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            frame.AddThemeStyleboxOverride("panel", UoTheme.Frame(UoTheme.DarkFrame, 4));
            _canvas = new MapCanvas(_model, _surface, OnCanvasChanged, OpenAddFormAt);
            frame.AddChild(_canvas);
            body.AddChild(_frame = frame);

            // Right: tabbed sidebar for markers, party companions and display options.
            VBoxContainer side = Parts.Column(6);
            side.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            side.CustomMinimumSize = new Vector2(SideWidth, 0);

            _tabs = new PartTabs(new[] { "Marcadores", "Aliados", "Camadas" }, index =>
            {
                _addingMarker = false;
                _model.Tab = (MapTab) index;
                Fill();
            });
            side.AddChild(_tabs);

            side.AddChild(_markersPane = BuildMarkersPane());
            side.AddChild(_partyPane = BuildPartyPane());
            side.AddChild(_optionsPane = BuildOptionsPane());
            body.AddChild(_side = side);
            return body;
        }

        private Control BuildMarkersPane()
        {
            VBoxContainer pane = Parts.Column(6);
            pane.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

            _markersList = Parts.Column(0);
            _markersEmpty = Parts.Column(4);
            _markersEmpty.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _markersEmpty.Alignment = BoxContainer.AlignmentMode.Center;
            _markersEmptyHead = Parts.Heading("Sem marcadores neste mapa.");
            _markersEmptyHead.HorizontalAlignment = HorizontalAlignment.Center;
            _markersEmptyWhy = Parts.Prose("Clique em Marcar aqui ou clique com o botão direito no mapa.", UoTheme.Muted);
            _markersEmptyWhy.HorizontalAlignment = HorizontalAlignment.Center;
            _markersEmpty.AddChild(_markersEmptyHead);
            _markersEmpty.AddChild(_markersEmptyWhy);
            _markersList.AddChild(_markersEmpty);

            _markersScroll = Parts.Scroll(_markersList);
            pane.AddChild(Parts.Sheet(_markersScroll));

            _addForm = BuildAddMarkerForm();
            pane.AddChild(Parts.Sheet(_addForm));

            _markerActions = Parts.Row(6);
            _addButton = Parts.Tip(Parts.Press("Marcar aqui", () =>
            {
                bool sameFacet = _model.ViewMap == _model.PlayerMap;
                OpenAddFormAt(
                    sameFacet ? _model.PlayerX : (int) MathF.Round(_model.CenterX),
                    sameFacet ? _model.PlayerY : (int) MathF.Round(_model.CenterY));
            }), "Criar marcador na posição atual");
            _addButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _removeButton = Parts.Tip(Parts.Press("Remover", RemoveSelectedMarker, danger: true), "Apagar o marcador escolhido");
            _removeButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _markerActions.AddChild(_addButton);
            _markerActions.AddChild(_removeButton);
            pane.AddChild(_markerActions);
            return pane;
        }

        private VBoxContainer BuildAddMarkerForm()
        {
            VBoxContainer form = Parts.Column(6);
            form.AddChild(Parts.Heading("Novo marcador"));

            _markName = new LineEdit
            {
                PlaceholderText = "Nome do lugar...",
                MaxLength = 25,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            _markName.TextSubmitted += _ => SaveAddForm();
            form.AddChild(_markName);

            HBoxContainer coords = Parts.Row(6);
            coords.AddChild(Parts.Text("X:"));
            _markX = new LineEdit { MaxLength = 5, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _markX.TextSubmitted += _ => SaveAddForm();
            coords.AddChild(_markX);
            coords.AddChild(Parts.Text("Y:"));
            _markY = new LineEdit { MaxLength = 5, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _markY.TextSubmitted += _ => SaveAddForm();
            coords.AddChild(_markY);
            form.AddChild(coords);

            _markColor = Parts.Press("", () =>
            {
                _newMarkerColor = MapModel.NextColor(_newMarkerColor);
                UpdateColorCaption();
            });
            _markColor.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            form.AddChild(_markColor);

            _markError = Parts.Prose("", UoTheme.Danger);
            _markError.Visible = false;
            form.AddChild(_markError);

            HBoxContainer buttons = Parts.Row(6);
            _markSave = Parts.Press("Salvar", SaveAddForm);
            _markSave.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _markCancel = Parts.Press("Cancelar", CancelAddForm);
            _markCancel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            buttons.AddChild(_markSave);
            buttons.AddChild(_markCancel);
            form.AddChild(buttons);
            return form;
        }

        private Control BuildPartyPane()
        {
            _partyList = Parts.Column(0);
            _partyEmpty = Parts.Empty("Você está só.", "Companheiros de grupo aparecem aqui e no mapa.");
            _partyList.AddChild(_partyEmpty);
            _partyScroll = Parts.Scroll(_partyList);
            return Parts.Sheet(_partyScroll);
        }

        private Control BuildOptionsPane()
        {
            VBoxContainer list = Parts.Column(4);
            list.AddChild(Parts.Heading("Mostrar no mapa"));
            list.AddChild(_flipBox = Parts.Tick("Girar mapa (45°)", _model.FlipMap, on => SetOption(FlipKey, on, v => _model.FlipMap = v)));
            list.AddChild(_markersBox = Parts.Tick("Marcadores", _model.ShowMarkers, on => SetOption(MarkersKey, on, v => _model.ShowMarkers = v)));
            list.AddChild(_namesBox = Parts.Tick("Nomes dos marcadores", _model.ShowMarkerNames, on => SetOption(NamesKey, on, v => _model.ShowMarkerNames = v)));
            list.AddChild(_partyBox = Parts.Tick("Companheiros de grupo", _model.ShowParty, on => SetOption(PartyKey, on, v =>
            {
                _model.ShowParty = v;
                Client.Game?.UO?.World?.WMapManager.SetEnable(v);
            })));
            list.AddChild(_mobilesBox = Parts.Tick("Criaturas próximas", _model.ShowMobiles, on => SetOption(MobilesKey, on, v => _model.ShowMobiles = v)));
            list.AddChild(_coordsBox = Parts.Tick("Coordenadas", _model.ShowCoordinates, on => SetOption(CoordsKey, on, v => _model.ShowCoordinates = v)));
            list.AddChild(_gridBox = Parts.Tick("Grade ao aproximar", _model.ShowGrid, on => SetOption(GridKey, on, v => _model.ShowGrid = v)));

            list.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
            list.AddChild(Parts.Heading("Outros mapas"));
            HFlowContainer facets = Parts.Grid(4);
            for (int i = 0; i < Math.Min(6, MapLoader.MAPS_COUNT); i++)
            {
                int mapId = i;
                Button button = Parts.Press(_model.NameOf(mapId), () => SwitchFacet(mapId), 100);
                Guise.Opened(button);
                _facetButtons.Add(button);
                facets.AddChild(button);
            }
            list.AddChild(facets);

            _optionsScroll = Parts.Scroll(list);
            return Parts.Sheet(_optionsScroll);
        }

        // --- reading world / sample ---------------------------------------------------------------------

        public override void Read(World world)
        {
            if (world?.Player == null)
                return;

            if (!_markersLoaded)
            {
                _markersLoaded = true;
                (List<MapMarker> user, List<MapMarker> packs) = MapSurface.LoadMarkers();
                _model.SetMarkers(user, packs);
            }

            _model.OwnLand = OwnBase.Names(0);
            (int width, int height) = MapDimensions(world.MapIndex);
            // A sextant reads the sky, and there is none over a floor.
            string sextant = !ExploredLand.Here.IsFloor(world.MapIndex) && Sextant.FormatString(new Compat.Point(world.Player.X, world.Player.Y), world.Map, out string formatted)
                ? formatted.Replace("o ", "° ")
                : "";
            _model.SetPlayer(world.Player.X, world.Player.Y, world.Player.Z, world.MapIndex, world.Player.Name, sextant, width, height);

            if (_model.ShowParty)
            {
                if (ProfileManager.CurrentProfile != null && !ProfileManager.CurrentProfile.WorldMapShowParty)
                    ProfileManager.CurrentProfile.WorldMapShowParty = true;
                world.WMapManager.SetEnable(true);
                world.WMapManager.RequestServerPartyGuildInfo();
            }

            ReadCompanions(world);
            ReadMobiles(world);
            Look(world);
        }

        /// <summary>The land of the cards, and how many blocks a side it has. A drill puts its own here.</summary>
        internal static LandPicture.Reader SampleLand = MapSurface.Island;
        internal static int SampleBlocks = 64;

        public override void Sample()
        {
            _markersLoaded = true;
            _model.FillSample();
            _model.OwnLand = OwnBase.Names(0);
        }

        public override void Fill()
        {
            _zoomLabel.Text = MapModel.ZoomText(_model.Zoom);
            _zoomOut.Disabled = _model.ZoomIndex <= 0;
            _zoomIn.Disabled = _model.ZoomIndex >= MapModel.Zooms.Length - 1;
            _center.Disabled = _model.Following && _model.ViewMap == _model.PlayerMap;

            _tabs.Open((int) _model.Tab);
            _markersPane.Visible = _model.Tab == MapTab.Markers;
            _partyPane.Visible = _model.Tab == MapTab.Party;
            _optionsPane.Visible = _model.Tab == MapTab.Options;

            FillMarkers();
            FillParty();
            FillOptions();

            if (_model.IsSample)
                _surface.Stage(_model.ViewMap, SampleLand, SampleBlocks);
            _canvas.Present(!ExploredLand.Here.Any(_model.ViewMap) ? "Você ainda não andou por aqui."
                : _surface.Map == _model.ViewMap && _surface.Pieces.Any() ? null : "Gerando o mapa...");
            Divide();
        }

        // --- input & navigation -------------------------------------------------------------------------

        public override bool Back()
        {
            if (_addingMarker)
            {
                CancelAddForm();
                return true;
            }
            if (!string.IsNullOrEmpty(_model.Search))
            {
                _model.Search = "";
                if (_search != null)
                    _search.Text = "";
                Fill();
                return true;
            }
            return false;
        }

        public override bool RightClicked(Control on)
        {
            if (on == _canvas && _canvas.TryRightClick())
                return true;
            return false;
        }

        public override bool Key(string key, bool shift, bool echo)
        {
            switch (key)
            {
                case "Equal" or "Plus" or "KpAdd":
                    StepZoom(1);
                    return true;
                case "Minus" or "KpSubtract":
                    StepZoom(-1);
                    return true;
                case "Home" or "Key0" or "Kp0" when !echo:
                    CenterOnPlayer();
                    return true;
                case "Up" when shift:
                    Pan(0, -1);
                    return true;
                case "Down" when shift:
                    Pan(0, 1);
                    return true;
                case "Left" when shift:
                    Pan(-1, 0);
                    return true;
                case "Right" when shift:
                    Pan(1, 0);
                    return true;
                default:
                    return false;
            }
        }

        public override void Stood(Control on)
        {
            int markerAt = _markerRows.IndexOf(on as ListRow);
            if (markerAt >= 0 && markerAt < _shownMarkers.Count)
            {
                _model.SelectedMarker = _shownMarkers[markerAt];
                _model.SelectedCompanion = null;
                Fill();
                return;
            }
            int partyAt = _partyRows.IndexOf(on as ListRow);
            if (partyAt >= 0 && partyAt < _shownCompanions.Count)
            {
                _model.SelectedCompanion = _shownCompanions[partyAt].Serial;
                _model.SelectedMarker = null;
                Fill();
            }
        }

        public override void Closed()
        {
            _addingMarker = false;
            _frame = _side = null;
            Client.Game?.UO?.World?.WMapManager.SetEnable(false);
        }

        // --- internals ----------------------------------------------------------------------------------

        private void FillMarkers()
        {
            Control listSheet = _markersScroll.GetParent<Control>();
            Control formSheet = _addForm.GetParent<Control>();
            listSheet.Visible = !_addingMarker;
            _markerActions.Visible = !_addingMarker;
            formSheet.Visible = _addingMarker;
            if (_addingMarker)
            {
                UpdateColorCaption();
                return;
            }

            _shownMarkers = _model.ListedMarkers();
            bool sameFacet = _model.ViewMap == _model.PlayerMap;
            Parts.Fill(_markersList, _markerRows, _shownMarkers,
                () =>
                {
                    int index = _markerRows.Count;
                    return new ListRow(() => PickMarker(index));
                },
                (row, marker) =>
                {
                    string coords = MapModel.CoordinatesText(marker.X, marker.Y);
                    string below = sameFacet
                        ? $"{marker.Source} · {MapModel.DistanceText(MapModel.DistanceTiles(marker.X, marker.Y, _model.PlayerX, _model.PlayerY))}"
                        : marker.Source;
                    row.Fill(new RowText(marker.Name, coords, below), picked: _model.SelectedMarker == marker);
                });

            _markersEmpty.Visible = _shownMarkers.Count == 0;
            if (_markersEmpty.Visible)
            {
                bool filtered = !string.IsNullOrWhiteSpace(_model.Search);
                _markersEmptyHead.Text = filtered ? "Nenhum marcador assim." : "Sem marcadores neste mapa.";
                _markersEmptyWhy.Text = filtered ? "Tente outro nome na busca." : "Clique em Marcar aqui ou clique com o botão direito no mapa.";
            }

            _removeButton.Disabled = _model.SelectedMarker is not { Editable: true };
        }

        private void FillParty()
        {
            _shownCompanions = _model.ListedCompanions();
            Parts.Fill(_partyList, _partyRows, _shownCompanions,
                () =>
                {
                    int index = _partyRows.Count;
                    return new ListRow(() => PickCompanion(index));
                },
                (row, companion) =>
                {
                    string role = companion.IsLeader ? "Líder" : companion.IsGuild ? "Guilda" : "Aliado";
                    string below;
                    string said;
                    float? far;
                    if (!companion.HasPosition)
                    {
                        below = $"{role} · fora de alcance";
                        said = "";
                        far = null;
                    }
                    else if (companion.MapId != _model.ViewMap)
                    {
                        below = $"{role} · em {_model.NameOf(companion.MapId)}";
                        said = $"{companion.HealthPercent}%";
                        far = companion.HealthPercent / 100f;
                    }
                    else
                    {
                        int dist = MapModel.DistanceTiles(companion.X, companion.Y, _model.PlayerX, _model.PlayerY);
                        below = $"{role} · {MapModel.DistanceText(dist)}";
                        said = $"{companion.HealthPercent}%";
                        far = companion.HealthPercent / 100f;
                    }
                    row.Fill(new RowText(companion.Name, said, below, far),
                        picked: _model.SelectedCompanion == companion.Serial,
                        faint: !companion.HasPosition || companion.MapId != _model.ViewMap);
                });
            _partyEmpty.Visible = _shownCompanions.Count == 0;
        }

        private void FillOptions()
        {
            _flipBox.SetPressedNoSignal(_model.FlipMap);
            _markersBox.SetPressedNoSignal(_model.ShowMarkers);
            _namesBox.SetPressedNoSignal(_model.ShowMarkerNames);
            _partyBox.SetPressedNoSignal(_model.ShowParty);
            _mobilesBox.SetPressedNoSignal(_model.ShowMobiles);
            _coordsBox.SetPressedNoSignal(_model.ShowCoordinates);
            _gridBox.SetPressedNoSignal(_model.ShowGrid);
            for (int i = 0; i < _facetButtons.Count; i++)
            {
                _facetButtons[i].Text = _model.NameOf(i);
                _facetButtons[i].Visible = !_model.OwnLand || OwnBase.Names(i);
                _facetButtons[i].Disabled = i == _model.ViewMap;
            }
        }

        private void ReadCompanions(World world)
        {
            var list = new List<MapCompanion>();
            var seen = new HashSet<uint>();
            if (world.Party != null)
            {
                foreach (PartyMember member in world.Party.Members)
                {
                    if (member == null || !SerialHelper.IsValid(member.Serial) || member.Serial == world.Player.Serial)
                        continue;
                    seen.Add(member.Serial);
                    Mobile mob = world.Mobiles.Get(member.Serial);
                    WMapEntity wme = world.WMapManager.GetEntity(member.Serial);
                    bool isLeader = member.Serial == world.Party.Leader;
                    if (mob != null && mob.Distance <= world.ClientViewRange)
                    {
                        int hp = mob.HitsMax > 0 ? Math.Clamp(mob.Hits * 100 / mob.HitsMax, 0, 100) : 100;
                        string name = !string.IsNullOrWhiteSpace(mob.Name) ? mob.Name : member.Name ?? "Companheiro";
                        list.Add(new MapCompanion(member.Serial, name, mob.X, mob.Y, world.MapIndex, hp, isLeader, false, true));
                    }
                    else if (wme != null)
                    {
                        string name = !string.IsNullOrWhiteSpace(wme.Name) ? wme.Name : member.Name ?? "Companheiro";
                        list.Add(new MapCompanion(member.Serial, name, wme.X, wme.Y, wme.Map, Math.Clamp(wme.HP, 0, 100), isLeader, false, true));
                    }
                    else
                    {
                        string name = !string.IsNullOrWhiteSpace(member.Name) ? member.Name : "Companheiro";
                        list.Add(new MapCompanion(member.Serial, name, 0, 0, world.MapIndex, 100, isLeader, false, false));
                    }
                }
            }

            foreach (WMapEntity wme in world.WMapManager.Entities.Values)
            {
                if (!wme.IsGuild || wme.Serial == world.Player.Serial || !seen.Add(wme.Serial))
                    continue;
                string name = !string.IsNullOrWhiteSpace(wme.Name) ? wme.Name : "Aliado";
                list.Add(new MapCompanion(wme.Serial, name, wme.X, wme.Y, wme.Map, Math.Clamp(wme.HP, 0, 100), false, true, true));
            }
            _model.SetCompanions(list);
        }

        private void ReadMobiles(World world)
        {
            var dots = new List<MapDot>();
            foreach (Mobile mobile in world.Mobiles.Values)
            {
                if (mobile == null || mobile == world.Player || world.Party.Contains(mobile.Serial))
                    continue;
                dots.Add(new MapDot(mobile.X, mobile.Y, (byte) mobile.NotorietyFlag));
            }
            _model.SetMobiles(dots);
        }

        private void StepZoom(int delta)
        {
            if (!_model.StepZoom(delta))
                return;
            Remembered.Set(ZoomKey, _model.ZoomIndex);
            Moved();
        }

        private void Pan(int dx, int dy)
        {
            _model.PanStep(dx, dy);
            Moved();
        }

        private void CenterOnPlayer()
        {
            _model.CenterOnPlayer();
            Moved();
        }

        private void SwitchFacet(int mapId)
        {
            (int width, int height) = MapDimensions(mapId);
            _model.SwitchViewMap(mapId, width, height);
            Moved();
        }

        /// <summary>Asks for the land that came into sight, and shows what there is.</summary>
        private void Moved()
        {
            Look(Client.Game?.UO?.World);
            Fill();
        }

        private void Look(World world)
        {
            if (_model.IsSample)
                return;
            Vector2 seen = _canvas is { } canvas && GodotObject.IsInstanceValid(canvas) ? canvas.Size : new Vector2(600, 400);
            _surface.Look(world, _model.ViewMap, _model.CenterX, _model.CenterY, _model.Reach(seen.X, seen.Y));
        }

        private void OnCanvasChanged()
        {
            Remembered.Set(ZoomKey, _model.ZoomIndex);
            Moved();
        }

        private void PickMarker(int index)
        {
            if (index < 0 || index >= _shownMarkers.Count)
                return;
            MapMarker marker = _shownMarkers[index];
            _model.SelectedMarker = marker;
            _model.SelectedCompanion = null;
            _model.FocusPoint(marker.X, marker.Y, marker.MapId);
            Moved();
        }

        private void PickCompanion(int index)
        {
            if (index < 0 || index >= _shownCompanions.Count)
                return;
            MapCompanion companion = _shownCompanions[index];
            _model.SelectedCompanion = companion.Serial;
            _model.SelectedMarker = null;
            if (companion.HasPosition)
            {
                if (companion.MapId != _model.ViewMap)
                    SwitchFacet(companion.MapId);
                _model.FocusPoint(companion.X, companion.Y, companion.MapId);
            }
            Moved();
        }

        private void OpenAddFormAt(int x, int y)
        {
            _model.Tab = MapTab.Markers;
            _addingMarker = true;
            _markName.Text = "";
            _markX.Text = Math.Clamp(x, 0, _model.MapWidth).ToString(CultureInfo.InvariantCulture);
            _markY.Text = Math.Clamp(y, 0, _model.MapHeight).ToString(CultureInfo.InvariantCulture);
            _markError.Visible = false;
            Fill();
            _markName.GrabFocus();
        }

        private void SaveAddForm()
        {
            if (!int.TryParse(_markX.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                || !int.TryParse(_markY.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
            {
                _markError.Text = "Informe números válidos para X e Y.";
                _markError.Visible = true;
                return;
            }
            if (_model.AddUserMarker(_markName.Text, x, y, _model.ViewMap, _newMarkerColor) is not MapMarker added)
            {
                _markError.Text = "Escreva um nome para o marcador.";
                _markError.Visible = true;
                return;
            }
            MapSurface.SaveUserMarkers(_model.UserMarkers);
            _addingMarker = false;
            _markName.ReleaseFocus();
            _markX.ReleaseFocus();
            _markY.ReleaseFocus();
            if (added.X != _model.PlayerX || added.Y != _model.PlayerY || added.MapId != _model.PlayerMap)
                _model.FocusPoint(added.X, added.Y, added.MapId);
            Fill();
            GamePanel.ToThePage();
        }

        private void CancelAddForm()
        {
            _addingMarker = false;
            _markName.ReleaseFocus();
            _markX.ReleaseFocus();
            _markY.ReleaseFocus();
            Fill();
            GamePanel.ToThePage();
        }

        private void RemoveSelectedMarker()
        {
            if (_model.SelectedMarker is not MapMarker selected || !_model.RemoveUserMarker(selected))
                return;
            MapSurface.SaveUserMarkers(_model.UserMarkers);
            Fill();
        }

        private void UpdateColorCaption() => _markColor.Text = $"Cor: {MapModel.ColorLabel(_newMarkerColor)}";

        private void SetOption(string key, bool value, Action<bool> apply)
        {
            apply(value);
            Remembered.Set(key, value ? "1" : "0");
            SyncProfile();
            Fill();
        }

        private void SyncProfile()
        {
            Profile profile = ProfileManager.CurrentProfile;
            if (profile == null)
                return;
            profile.WorldMapFlipMap = _model.FlipMap;
            profile.WorldMapShowMarkers = _model.ShowMarkers;
            profile.WorldMapShowMarkersNames = _model.ShowMarkerNames;
            profile.WorldMapShowParty = _model.ShowParty;
            profile.WorldMapShowMobiles = _model.ShowMobiles;
            profile.WorldMapShowCoordinates = _model.ShowCoordinates;
            profile.WorldMapShowGridIfZoomed = _model.ShowGrid;
            profile.WorldMapZoomIndex = _model.ZoomIndex;
        }

        private void LoadRemembered()
        {
            _model.SetZoomIndex(Remembered.Get(ZoomKey, MapModel.DefaultZoomIndex));
            _model.FlipMap = ReadBool(FlipKey, true);
            _model.ShowMarkers = ReadBool(MarkersKey, true);
            _model.ShowMarkerNames = ReadBool(NamesKey, true);
            _model.ShowParty = ReadBool(PartyKey, true);
            _model.ShowMobiles = ReadBool(MobilesKey, true);
            _model.ShowCoordinates = ReadBool(CoordsKey, true);
            _model.ShowGrid = ReadBool(GridKey, true);
        }

        private static bool ReadBool(string key, bool fallback) =>
            Remembered.Get(key) is { Length: > 0 } saved ? saved == "1" : fallback;

        private static (int Width, int Height) MapDimensions(int mapIndex)
        {
            MapLoader maps = Client.Game?.UO?.FileManager?.Maps;
            if (maps != null && mapIndex >= 0 && mapIndex < MapLoader.MAPS_COUNT)
            {
                int w = maps.MapsDefaultSize[mapIndex, 0];
                int h = maps.MapsDefaultSize[mapIndex, 1];
                if (w > 0 && h > 0)
                    return (w, h);
            }
            return (6144, 4096);
        }
    }
}
