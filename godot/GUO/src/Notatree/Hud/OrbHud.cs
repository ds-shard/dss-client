// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Input.Touch;

namespace GUO.Notatree.Hud
{
    /// <summary>
    /// Life and spirit as two glass orbs in the bottom corners, Diablo-style, with stamina as a gold
    /// arc around the life orb. On unless the player says no: <c>--no-orbs</c> after <c>--</c>, or
    /// <c>NOTATREE_ORBS=0</c>. Client only: it reads the hits, mana and stamina the shard already
    /// sends (<c>0x11</c>, <c>0xA1</c>-<c>0xA3</c>), so no capability bit gates it.
    /// </summary>
    /// <remarks>
    /// The liquid shows the body's state: green when poisoned, pale and still when paralysed,
    /// drained when dead. The orbs are drawn by one canvas-item shader, with no new art. They take
    /// no input, so the world under them still gets every click.
    /// </remarks>
    internal sealed partial class OrbHud : Node
    {
        /// <summary>Above the world and the classic gumps, below GUO's cards (90 and up).</summary>
        private const int LayerIndex = 60;

        /// <summary>An orb's side, in art pixels; UoTheme's whole-number scale applies.</summary>
        private const int Side = 96;

        private const int Margin = 8;

        /// <summary>Under the orbs: the line the player types on, which stays free.</summary>
        private const int BottomMargin = 22;

        /// <summary>
        /// Adds the orbs under <paramref name="parent"/> unless the player switched them off. A touch
        /// screen has its stick and buttons in those corners, so there the player has to ask.
        /// </summary>
        public static void Attach(Node parent)
        {
            string environment = System.Environment.GetEnvironmentVariable("NOTATREE_ORBS");
            if (!PlayerOption.Read(OS.GetCmdlineUserArgs(), "orbs", environment, byDefault: !TouchInput.Enabled))
                return;
            parent.AddChild(new OrbHud { Name = "NotatreeOrbs" });
        }

        private static OrbHud _current;

        /// <summary>
        /// How far right, in the client's own pixels, the messages above the chat line must start so
        /// that the life orb does not cover them; 0 without orbs. <paramref name="x"/> is where the
        /// chat area begins.
        /// </summary>
        public static int ChatIndent(int x)
        {
            if (_current is not { _life: not null } || !_current._layer.Visible)
                return 0;
            int edge = (2 * Margin + Side) * Math.Max(1, UoTheme.PixelScale);
            return Math.Max(0, (int)(edge / GUO.Client.Game.DpiScale) - x);
        }

        private CanvasLayer _layer;
        private Control _root;
        private Orb _life, _spirit;

        public override void _Ready()
        {
            _layer = new CanvasLayer { Layer = LayerIndex, Visible = false };
            AddChild(_layer);
            _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            _layer.AddChild(_root);
            _current = this;
        }

        public override void _ExitTree()
        {
            if (_current == this)
                _current = null;
        }

        /// <summary>
        /// Keeps the orbs in the corners of the window. The client resizes its window behind the back
        /// of Godot's viewport, which may go on being larger, and corners of its own are then out of
        /// sight: 1280x720 in a window of 640x480, where nothing maximizes it.
        /// </summary>
        private void FillWindow()
        {
            Compat.Rectangle window = GUO.Client.Game.Window.ClientBounds;
            _root.Size = _root.GetViewportRect().Size.Min(new Vector2(window.Width, window.Height));
        }

        /// <summary>
        /// Made when the player is first in the world: UoTheme's font comes from the client data,
        /// which is not loaded yet when the node enters the tree.
        /// </summary>
        private void BuildOrbs()
        {
            int side = Side * Math.Max(1, UoTheme.PixelScale);
            _life = new Orb(side, "Vida");
            _spirit = new Orb(side, "Espírito");
            Place(_life.Root, left: true, side);
            Place(_spirit.Root, left: false, side);
            _root.AddChild(_life.Root);
            _root.AddChild(_spirit.Root);
        }

        private static void Place(Control c, bool left, int side)
        {
            int margin = Margin * Math.Max(1, UoTheme.PixelScale);
            int bottom = BottomMargin * Math.Max(1, UoTheme.PixelScale);
            c.SetAnchorsPreset(left ? Control.LayoutPreset.BottomLeft : Control.LayoutPreset.BottomRight);
            c.OffsetLeft = left ? margin : -margin - side;
            c.OffsetRight = left ? margin + side : -margin;
            c.OffsetTop = -bottom - side;
            c.OffsetBottom = -bottom;
        }

        public override void _Process(double delta)
        {
            var player = GUO.Client.Game?.UO?.World?.Player;
            _layer.Visible = player != null;
            if (player == null)
                return;

            if (_life == null)
                BuildOrbs();
            FillWindow();
            _life.Show(OrbReading.Life(player.Hits, player.HitsMax, player.Stamina, player.StaminaMax,
                player.IsPoisoned, player.IsParalyzed, player.IsDead));
            _spirit.Show(OrbReading.Spirit(player.Mana, player.ManaMax));
        }

        /// <summary>One orb: a shader-drawn glass ball with its value in the middle.</summary>
        private sealed class Orb
        {
            public readonly Control Root;
            private readonly ShaderMaterial _material;
            private readonly Label _value;
            private OrbLiquid? _liquid;

            public Orb(int side, string name)
            {
                Root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Name = name };
                _material = new ShaderMaterial { Shader = Shared };
                var ball = new ColorRect { Material = _material, MouseFilter = Control.MouseFilterEnum.Ignore };
                ball.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                Root.AddChild(ball);

                _value = new Label
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                if (UoTheme.Font is Font font)
                    _value.AddThemeFontOverride("font", font);
                _value.AddThemeFontSizeOverride("font_size", UoTheme.FontSize * Math.Max(1, UoTheme.PixelScale));
                _value.AddThemeColorOverride("font_color", UoTheme.Cream);
                // The client's font is a bitmap one, which has no outline to draw.
                _value.AddThemeColorOverride("font_shadow_color", Colors.Black);
                _value.AddThemeConstantOverride("shadow_offset_x", Math.Max(1, UoTheme.PixelScale));
                _value.AddThemeConstantOverride("shadow_offset_y", Math.Max(1, UoTheme.PixelScale));
                _value.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                Root.AddChild(_value);
            }

            public void Show(OrbReading r)
            {
                _material.SetShaderParameter("fill", r.Fill);
                _material.SetShaderParameter("arc", r.Arc);
                if (_liquid != r.Liquid)
                {
                    _liquid = r.Liquid;
                    (Color deep, Color mid, Color light) = Palette(r.Liquid);
                    _material.SetShaderParameter("deep", deep);
                    _material.SetShaderParameter("mid", mid);
                    _material.SetShaderParameter("light", light);
                    _material.SetShaderParameter("flow", r.Liquid == OrbLiquid.Paralyzed ? 0f : 1f);
                    _material.SetShaderParameter("frost", r.Liquid == OrbLiquid.Paralyzed ? 1f : 0f);
                }
                _value.Text = r.Max > 0 ? $"{r.Value}" : "";
            }

            private static (Color, Color, Color) Palette(OrbLiquid liquid) => liquid switch
            {
                OrbLiquid.Poisoned => (new Color("1f5a17"), new Color("3f9a2e"), new Color("9be06a")),
                OrbLiquid.Paralyzed => (new Color("2c5a78"), new Color("7fb6d8"), new Color("e3f3ff")),
                OrbLiquid.Dead => (new Color("2a2a2a"), new Color("555555"), new Color("888888")),
                OrbLiquid.Spirit => (new Color("1a2a86"), new Color("3552d6"), new Color("8fa4ff")),
                _ => (new Color("7a0c12"), new Color("c01c22"), new Color("ff6a5a")),
            };
        }

        private static Shader _shared;
        private static Shader Shared => _shared ??= new Shader { Code = ShaderCode };

        /// <summary>
        /// The orb, in a unit square: liquid with a moving surface inside a dark glass ball, a
        /// bronze rim, a light from the top left, and the stamina arc outside the rim.
        /// </summary>
        private const string ShaderCode = @"
shader_type canvas_item;

uniform float fill : hint_range(0.0, 1.0) = 0.7;
uniform float arc = -1.0;
uniform vec4 deep : source_color = vec4(0.48, 0.05, 0.07, 1.0);
uniform vec4 mid : source_color = vec4(0.75, 0.11, 0.13, 1.0);
uniform vec4 light : source_color = vec4(1.0, 0.42, 0.35, 1.0);
uniform float flow = 1.0;
uniform float frost = 0.0;

vec4 over(vec4 top, vec4 bottom) {
    float a = top.a + bottom.a * (1.0 - top.a);
    vec3 c = a > 0.0 ? (top.rgb * top.a + bottom.rgb * bottom.a * (1.0 - top.a)) / a : vec3(0.0);
    return vec4(c, a);
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float r = length(p);
    float aa = max(fwidth(r) * 1.5, 0.002);
    const float glass = 0.74;
    const float rim_in = 0.77;
    const float rim_out = 0.86;
    const float arc_in = 0.90;
    const float arc_out = 0.97;
    float t = TIME * flow;

    // Liquid: from the bottom of the glass (y = +glass) up to the fill line, with a moving surface.
    float surface = glass - fill * 2.0 * glass;
    float wave = 0.035 * sin(p.x * 6.0 + t * 2.1) + 0.02 * sin(p.x * 11.0 - t * 3.3);
    float in_liquid = smoothstep(surface + wave - aa, surface + wave + aa, p.y);
    float depth = clamp((p.y - surface) / max(2.0 * glass, 0.001), 0.0, 1.0);
    vec3 liquid = mix(light.rgb, mid.rgb, smoothstep(0.0, 0.18, depth));
    liquid = mix(liquid, deep.rgb, smoothstep(0.3, 1.0, depth));
    // A lighter band right at the surface.
    liquid += light.rgb * 0.35 * (1.0 - smoothstep(0.0, 0.05, abs(p.y - surface - wave)));

    // Rising bubbles while the liquid flows.
    float bubbles = 0.0;
    for (int i = 0; i < 5; i++) {
        float fi = float(i);
        vec2 b = vec2(-0.42 + fi * 0.21, glass - fract(t * 0.23 + fi * 0.37) * 1.4);
        bubbles += (1.0 - smoothstep(0.025, 0.04, distance(p, b))) * 0.45;
    }
    liquid += vec3(bubbles) * in_liquid * flow;

    // Frost for paralysis: pale cracks over a still surface.
    float crack = abs(sin(p.x * 23.0 + p.y * 17.0) * sin(p.x * 9.0 - p.y * 29.0));
    liquid = mix(liquid, vec3(0.92, 0.97, 1.0), frost * (1.0 - smoothstep(0.0, 0.08, crack)) * 0.6);

    vec3 empty = deep.rgb * 0.18 + vec3(0.03, 0.02, 0.02);
    vec3 ball = mix(empty, liquid, in_liquid);
    // The glass darkens toward its edge, and takes a highlight from the top left.
    ball *= 1.0 - 0.6 * smoothstep(0.35, glass, r);
    float spot = 1.0 - smoothstep(0.0, 0.32, length((p - vec2(-0.28, -0.4)) * vec2(1.0, 1.9)));
    ball += vec3(0.55) * spot * 0.6;
    vec4 col = vec4(ball, 1.0 - smoothstep(glass - aa, glass, r));

    // The dark seat between the glass and the rim.
    col = over(col, vec4(0.04, 0.03, 0.02, 1.0 - smoothstep(rim_in - aa, rim_in, r)));

    // A bronze rim, lit from the top left.
    float lit = 0.5 + 0.5 * dot(normalize(p + vec2(0.0001)), normalize(vec2(-0.6, -0.8)));
    vec3 bronze = mix(vec3(0.27, 0.18, 0.08), vec3(0.95, 0.83, 0.56), lit);
    bronze *= 0.85 + 0.15 * sin(atan(p.y, p.x) * 24.0);
    float rim = smoothstep(rim_in - aa, rim_in, r) * (1.0 - smoothstep(rim_out - aa, rim_out, r));
    col = over(vec4(bronze, rim), col);

    // Stamina: a gold arc that grows from the bottom up both sides.
    if (arc >= 0.0) {
        float band = smoothstep(arc_in - aa, arc_in, r) * (1.0 - smoothstep(arc_out - aa, arc_out, r));
        float a = abs(atan(p.x, p.y)) / 3.14159265;
        float on = 1.0 - smoothstep(arc - 0.004, arc + 0.004, a);
        vec3 gold = mix(vec3(0.77, 0.54, 0.13), vec3(1.0, 0.88, 0.54), 0.5 + 0.5 * p.x);
        vec3 track = vec3(0.16, 0.12, 0.08);
        col = over(vec4(mix(track, gold, on), band), col);
    }

    COLOR = col;
}
";
    }
}
