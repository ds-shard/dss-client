// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Godot;
using GUO.Dss.Ui;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Input.Touch;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// Short top-right HUD column listing what currently affects the character (poison, paralysis,
    /// and weight steps). Shows nothing when nothing is wrong, takes no input meant for the world,
    /// and leaves space for <see cref="OpponentView"/>, <see cref="OrbHud"/> and <see cref="HotbarView"/>.
    /// </summary>
    /// <remarks>
    /// Disabled via <c>--no-effects</c>, <c>DSS_EFFECTS=0</c>, or the <c>Efeitos ativos no HUD</c>
    /// option. Ready to display timed buffs once the shard sends <c>0xDF</c> (ds-shard/dss#478)
    /// without inventing durations on the client.
    /// </remarks>
    internal sealed partial class EffectsView : Node
    {
        /// <summary>Same HUD layer as <see cref="OrbHud"/> and <see cref="OpponentView"/>.</summary>
        private const int LayerIndex = 60;

        private const string PrefKey = "hud.efeitos";
        private const int FontSize = 14, RowGap = 3;

        private static bool _cliEnabled = true;

        /// <summary>Live toggle controlled from Options and persisted in <see cref="Remembered"/>.</summary>
        public static bool Enabled
        {
            get => _cliEnabled && Remembered.Get(PrefKey, 1) != 0;
            set => Remembered.Set(PrefKey, value ? 1 : 0);
        }

        private CanvasLayer _layer;
        private VBoxContainer _column;
        private bool _built;
        private string _lastKey = "";

        public override void _Ready()
        {
            _cliEnabled = PlayerOption.Read(
                OS.GetCmdlineUserArgs(),
                "effects",
                System.Environment.GetEnvironmentVariable("DSS_EFFECTS"),
                byDefault: true);
        }

        public override void _Process(double delta)
        {
            World world = Client.Game?.UO?.World;
            PlayerMobile player = world is { InGame: true } ? world.Player : null;
            if (!Enabled || player == null)
            {
                HideColumn();
                return;
            }

            List<EffectItem> items = EffectsModel.Collect(
                player.IsPoisoned,
                player.IsParalyzed,
                player.Weight,
                player.WeightMax);
            if (items.Count == 0)
            {
                HideColumn();
                return;
            }

            if (!_built)
                Build();

            FillColumn(_column, items, ref _lastKey);
            Place();
            _layer.Visible = true;
        }

        /// <summary>Builds a standalone sample column for <c>tools/dss_ui</c> cards.</summary>
        public static Control Sample(IReadOnlyList<EffectItem> items)
        {
            var box = MakeColumn();
            string key = "";
            FillColumn(box, items ?? Array.Empty<EffectItem>(), ref key);
            return box;
        }

        private void HideColumn()
        {
            if (_layer != null)
                _layer.Visible = false;
        }

        private void Build()
        {
            _built = true;
            _layer = new CanvasLayer { Layer = LayerIndex, Visible = false };
            AddChild(_layer);
            _column = MakeColumn();
            _layer.AddChild(_column);
            _lastKey = "";
        }

        private static VBoxContainer MakeColumn()
        {
            var col = new VBoxContainer
            {
                Name = "EffectsColumn",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            col.AddThemeConstantOverride("separation", RowGap);
            return col;
        }

        private static void FillColumn(VBoxContainer column, IReadOnlyList<EffectItem> items, ref string lastKey)
        {
            string key = "";
            for (int i = 0; i < items.Count; i++)
                key += $"{items[i].Kind}|{items[i].Sign}|{items[i].Label}|{items[i].DisplayDetail}\n";
            if (key == lastKey)
                return;
            lastKey = key;

            while (column.GetChildCount() > items.Count)
            {
                Node extra = column.GetChild(column.GetChildCount() - 1);
                column.RemoveChild(extra);
                extra.QueueFree();
            }
            while (column.GetChildCount() < items.Count)
                column.AddChild(MakeRow());

            for (int i = 0; i < items.Count; i++)
                BindRow((PanelContainer) column.GetChild(i), items[i]);
        }

        private static PanelContainer MakeRow()
        {
            var pill = new PanelContainer
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 5);

            var sign = MakeLabel(HorizontalAlignment.Center);
            sign.CustomMinimumSize = new Vector2(14, 0);
            var label = MakeLabel(HorizontalAlignment.Left);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            var detail = MakeLabel(HorizontalAlignment.Right);

            row.AddChild(sign);
            row.AddChild(label);
            row.AddChild(detail);
            pill.AddChild(row);
            return pill;
        }

        private static Label MakeLabel(HorizontalAlignment align)
        {
            var lbl = new Label
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = align,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (UoTheme.Font is Font font)
                lbl.AddThemeFontOverride("font", font);
            lbl.AddThemeFontSizeOverride("font_size", FontSize);
            lbl.AddThemeColorOverride("font_color", UoTheme.Cream);
            lbl.AddThemeColorOverride("font_shadow_color", Colors.Black);
            lbl.AddThemeConstantOverride("shadow_offset_x", 1);
            lbl.AddThemeConstantOverride("shadow_offset_y", 1);
            return lbl;
        }

        private static void BindRow(PanelContainer pill, EffectItem item)
        {
            (Color bg, Color border, Color accent) = Palette(item.Kind);
            pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = bg,
                BorderColor = border,
                BorderWidthLeft = 3,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 2,
                CornerRadiusTopRight = 2,
                CornerRadiusBottomLeft = 2,
                CornerRadiusBottomRight = 2,
                ContentMarginLeft = 6,
                ContentMarginRight = 6,
                ContentMarginTop = 2,
                ContentMarginBottom = 2,
            });

            var row = (HBoxContainer) pill.GetChild(0);
            var sign = (Label) row.GetChild(0);
            var label = (Label) row.GetChild(1);
            var detail = (Label) row.GetChild(2);

            sign.Text = item.Sign;
            sign.AddThemeColorOverride("font_color", accent);
            label.Text = item.Label;
            string extra = item.DisplayDetail;
            detail.Text = extra;
            detail.Visible = extra.Length > 0;
        }

        private static (Color Bg, Color Border, Color Accent) Palette(EffectKind kind) => kind switch
        {
            EffectKind.Poisoned => (new Color(0.08f, 0.17f, 0.07f, 0.88f), new Color("4ea83a"), new Color("9be06a")),
            EffectKind.Paralyzed => (new Color(0.08f, 0.14f, 0.21f, 0.88f), new Color("6ca9cf"), new Color("cfeaff")),
            EffectKind.Overweight => (new Color(0.22f, 0.07f, 0.06f, 0.90f), new Color("d4503d"), new Color("ff9e8e")),
            EffectKind.WeightFull => (new Color(0.20f, 0.12f, 0.05f, 0.88f), new Color("d18a32"), new Color("ffd180")),
            EffectKind.WeightHigh => (new Color(0.16f, 0.13f, 0.06f, 0.85f), new Color("b8963e"), new Color("f0d890")),
            _ => (new Color(0.10f, 0.14f, 0.18f, 0.88f), new Color("6e9bc2"), new Color("b7dcff")),
        };

        private void Place()
        {
            float scale = Math.Max(0.5f, Client.Game?.DpiScale ?? 1f);
            Vector2 seen = _column.GetViewportRect().Size;
            if (Client.Game?.Window != null)
            {
                Compat.Rectangle window = Client.Game.Window.ClientBounds;
                seen = seen.Min(new Vector2(window.Width, window.Height));
            }
            var layout = EffectsLayout.For((int) seen.X, (int) seen.Y, scale);
            _column.Scale = new Vector2(scale, scale);
            _column.Size = new Vector2(layout.Width / scale, 0);
            _column.Position = new Vector2(layout.X, layout.Y);
        }
    }
}
