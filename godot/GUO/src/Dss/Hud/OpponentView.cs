// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Focus;
using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.GameObjects;
using GUO.Input.Touch;

namespace GUO.Dss.Hud
{
    /// <summary>
    /// Compact HUD frame keeping the current opponent (from <c>TargetManager.LastAttack</c> or
    /// <c>LastTargetInfo</c> while fighting/targeting) visible at the top-center of the screen with
    /// name, notoriety standing, and a health bar without raw numbers (the shard sends others' life
    /// out of 25).
    /// </summary>
    /// <remarks>
    /// Disabled via <c>--no-opponent</c>, <c>DSS_OPPONENT=0</c>, or the <c>Quadro do oponente</c>
    /// toggle in Options. Leaves clicks to the world unless a target cursor is active, in which case
    /// clicking the frame targets that opponent.
    /// </remarks>
    internal sealed partial class OpponentView : Node
    {
        /// <summary>Same HUD layer as <see cref="OrbHud"/>: above the world, below focus cards and panes.</summary>
        private const int LayerIndex = 60;

        private const string PrefKey = "hud.oponente";
        private const int BarWidth = 180, BarHeight = 14;

        private static readonly Color Blood = new("8c1c12"), Friend = new("2c5a1c"), Blue = new("1d4777");
        private static readonly Color HealthBar = new("a02a20");

        private static bool _cliEnabled = true;

        /// <summary>Live toggle controlled from Options and persisted in <see cref="Remembered"/>.</summary>
        public static bool Enabled
        {
            get => _cliEnabled && Remembered.Get(PrefKey, 1) != 0;
            set => Remembered.Set(PrefKey, value ? 1 : 0);
        }

        private CanvasLayer _layer;
        private PanelContainer _card;
        private Label _name, _standing;
        private Meter _life;
        private bool _drawnInArt;
        private uint _shownSerial;
        private OpponentLayout _layout;

        public override void _Ready()
        {
            _cliEnabled = PlayerOption.Read(
                OS.GetCmdlineUserArgs(),
                "opponent",
                System.Environment.GetEnvironmentVariable("DSS_OPPONENT"),
                byDefault: true);
        }

        public override void _Process(double delta)
        {
            World world = Client.Game?.UO?.World;
            if (!Enabled || world is not { InGame: true } || world.Player == null)
            {
                HideFrame();
                return;
            }

            uint lastTarget = world.TargetManager.LastTargetInfo.Serial;
            uint serial = OpponentModel.PickSerial(
                world.Player.Serial,
                world.TargetManager.LastAttack,
                lastTarget,
                SerialHelper.IsMobile(lastTarget),
                world.Player.InWarMode,
                world.TargetManager.IsTargeting);

            Mobile opponent = null;
            bool exists = serial != 0 && world.Mobiles.TryGetValue(serial, out opponent);
            if (!OpponentModel.ShouldShow(exists, opponent?.IsDestroyed == true, opponent?.IsDead == true, opponent?.Serial == world.Player.Serial))
            {
                HideFrame();
                return;
            }

            if (_layer == null || (!_drawnInArt && UoTheme.Ready))
                Build();

            _shownSerial = opponent.Serial;
            bool targeting = world.TargetManager.IsTargeting;
            _card.MouseFilter = targeting ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
            _card.MouseDefaultCursorShape = targeting ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;

            UpdateContent(world, opponent);
            Place();
            _layer.Visible = true;
        }

        private void HideFrame()
        {
            _shownSerial = 0;
            if (_layer != null)
                _layer.Visible = false;
        }

        private void Build()
        {
            _layer?.QueueFree();
            _drawnInArt = UoTheme.Ready;
            _layer = new CanvasLayer { Layer = LayerIndex, Visible = false };
            AddChild(_layer);

            _card = new PanelContainer
            {
                Name = "OpponentCard",
                Theme = Guise.Theme,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _card.AddThemeStyleboxOverride("panel", TipCard.Paper());
            _card.GuiInput += OnCardInput;

            VBoxContainer body = Parts.Column(2);
            HBoxContainer head = Parts.Row(6);
            _name = Parts.Text("", UoTheme.Ink);
            _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _standing = Parts.Text("", UoTheme.Muted);
            _standing.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            head.AddChild(_name);
            head.AddChild(_standing);

            _life = new Meter(HealthBar, BarWidth, BarHeight)
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };

            body.AddChild(head);
            body.AddChild(_life);
            _card.AddChild(body);
            _layer.AddChild(_card);
            _layout = default;
        }

        private void UpdateContent(World world, Mobile opponent)
        {
            world.OPL.TryGetNameAndData(opponent.Serial, out string oplName, out _);
            string displayName = TipModel.Plain(oplName) is { Length: > 0 } plain ? plain : FocusView.NameOf(opponent);
            var standing = (Standing) opponent.NotorietyFlag;
            (float fill, bool hasLife) = OpponentModel.LifeFill(opponent.Hits, opponent.HitsMax);
            var reading = new OpponentReading(
                opponent.Serial,
                displayName,
                standing,
                fill,
                hasLife,
                opponent.IsPoisoned,
                opponent.IsParalyzed,
                standing == Standing.Invulnerable);

            if (_name.Text != reading.Name)
                _name.Text = reading.Name;

            string standingText = FocusModel.Said(reading.Standing);
            if (_standing.Text != standingText)
                _standing.Text = standingText;
            _standing.Visible = standingText.Length > 0;
            _standing.AddThemeColorOverride("font_color", reading.Standing switch
            {
                Standing.Murderer or Standing.Enemy => Blood,
                Standing.Ally => Friend,
                Standing.Innocent => Blue,
                _ => UoTheme.Muted,
            });

            _life.Visible = reading.HasLife;
            if (reading.HasLife)
                _life.Fill(reading.Fill, reading.StatusTag);
        }

        private void Place()
        {
            float scale = Math.Max(0.5f, Client.Game?.DpiScale ?? 1f);
            Vector2 seen = _card.GetViewportRect().Size;
            if (Client.Game?.Window != null)
            {
                Compat.Rectangle window = Client.Game.Window.ClientBounds;
                seen = seen.Min(new Vector2(window.Width, window.Height));
            }
            var layout = OpponentLayout.For((int) seen.X, (int) seen.Y, scale);
            _card.Scale = new Vector2(scale, scale);
            _card.Size = new Vector2(layout.Width / scale, 0);
            _card.Position = new Vector2(layout.X, layout.Y);
            _layout = layout;
        }

        private void OnCardInput(InputEvent e)
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                return;
            World world = Client.Game?.UO?.World;
            if (world is not { InGame: true } || !world.TargetManager.IsTargeting || _shownSerial == 0)
                return;
            world.TargetManager.Target(_shownSerial);
            _card.AcceptEvent();
        }
    }
}
