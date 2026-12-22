// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Compat;
using GUO.Renderer;
using GUO.Renderer.DepthWorld;
using GUO.Renderer.SpeedMode;
using Color = Godot.Color;

namespace GUO.Notatree.Body;

/// <summary>
/// Draws a small synthetic sprite at several body scales through the canvas batcher and through
/// the Depth World programs, and compares every pixel with the same sampling worked out here in
/// C#. No client data, no shard. It needs a real renderer, so CI does not run it:
/// <code>godot-console --path godot/GUO res://src/Notatree/Body/BodyScaleProbe.tscn</code>
/// </summary>
public partial class BodyScaleProbe : Node
{
    private const int Side = 48, Page = 32, Hue = 3;
    private const int Tolerance = 2; // of 255: two 8-bit roundings
    private static readonly Rectangle Sprite = new(4, 5, 9, 12);

    private readonly Color[,] _page = new Color[Page, Page];
    private int _pixels, _mixed;

    public override async void _Ready()
    {
        int exit = 1;
        var device = new OrderedWorldDevice();
        try
        {
            if (DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("run it with a real renderer, without --headless");

            using var page = MakePage();
            using var hues = MakeHues();
            var viewport = new SubViewport
            {
                Size = new Vector2I(Side, Side), TransparentBg = true, Disable3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            };
            var host = new Node2D();
            viewport.AddChild(host);
            AddChild(viewport);
            var batcher = new UltimaBatcher2D(host.GetCanvasItem()) { HueTexture = hues, LightTexture = hues };

            foreach (ushort percent in new ushort[] { 50, 75, 100, 135, 150, 200, 250 })
            foreach (byte mode in new[] { ShaderHueTranslator.SHADER_NONE, ShaderHueTranslator.SHADER_HUED, ShaderHueTranslator.SHADER_PARTIAL_HUED })
            foreach (bool mirror in new[] { false, true })
            {
                string name = $"{percent}% mode {mode}{(mirror ? " mirrored" : "")}";
                float scale = percent / 100f;
                var at = new Vector2(7.3f, 5.6f);
                var hue = new Vector3(Hue, mode, 1f);
                if (BodyScale.IsFractional(percent)) hue.Y += BodyScale.SharpModeBit;
                Color[,] want = Expected(at, scale, mode, mirror, BodyScale.IsFractional(percent));

                batcher.BeginFrame();
                batcher.Begin();
                batcher.Draw(page, at, Sprite, hue, 0f, Vector2.Zero, scale,
                    mirror ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 1f);
                batcher.End();
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using (Image canvas = viewport.GetTexture().GetImage())
                    Compare("canvas " + name, want, default, (x, y) => canvas.GetPixel(x, y));

                Exception failure = null;
                RenderingServer.CallOnRenderThread(Callable.From(() =>
                {
                    try { CheckDepthWorld(device, page, hues, "Depth World " + name, want, at, scale, hue, mirror); }
                    catch (Exception e) { failure = e; }
                }));
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (failure != null) throw failure;
            }

            if (_mixed == 0) throw new InvalidOperationException("no pixel mixed two texels: the sharp path never ran");
            GD.Print($"[body-scale-probe] PASS {_pixels} pixels match, {_mixed} of them mixed texels");
            exit = 0;
        }
        catch (Exception e) { GD.PrintErr("[body-scale-probe] FAIL " + e); }
        finally
        {
            RenderingServer.CallOnRenderThread(Callable.From(() => device.DisposeRT()));
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetTree().Quit(exit);
        }
    }

    // Opaque texels in three kinds a partial hue tells apart, holes inside and along the edge.
    private ImageTexture MakePage()
    {
        var random = new Random(20);
        using Image image = Image.CreateEmpty(Page, Page, false, Image.Format.Rgba8);
        for (int y = Sprite.Y; y < Sprite.Y + Sprite.Height; y++)
        for (int x = Sprite.X; x < Sprite.X + Sprite.Width; x++)
        {
            int kind = random.Next(5);
            if (kind == 0) continue;
            byte grey = (byte)random.Next(1, 256);
            Color c = kind < 3 ? Color.Color8(grey, grey, grey)
                : Color.Color8(grey, (byte)random.Next(256), (byte)random.Next(256));
            image.SetPixel(x, y, c);
            _page[x, y] = c;
        }
        return ImageTexture.CreateFromImage(image);
    }

    // hues.mul's layout, with one palette: hue 3 is the fourth block of the first row.
    private static ImageTexture MakeHues()
    {
        using Image image = Image.CreateEmpty(512, 1024, false, Image.Format.Rgba8);
        for (int i = 0; i < 32; i++) image.SetPixel(Hue * 32 + i, 0, Palette(i));
        return ImageTexture.CreateFromImage(image);
    }

    private static Color Palette(int i) => Color.Color8((byte)(i * 8), (byte)(255 - i * 7), (byte)(40 + i * 3));

    private Color Tap(int x, int y, int mode)
    {
        Color c = x < 0 || y < 0 || x >= Page || y >= Page ? default : _page[x, y];
        if (c.A == 0f) return default;
        bool hued = mode == ShaderHueTranslator.SHADER_HUED
            || mode == ShaderHueTranslator.SHADER_PARTIAL_HUED && c.R == c.G && c.R == c.B;
        return hued ? Palette(Math.Clamp((int)(c.R * 32f), 0, 31)) : c;
    }

    private Color[,] Expected(Vector2 at, float scale, int mode, bool mirror, bool sharp)
    {
        var want = new Color[Side, Side];
        for (int py = 0; py < Side; py++)
        for (int px = 0; px < Side; px++)
        {
            float x = (px + 0.5f - at.X) / scale, y = (py + 0.5f - at.Y) / scale;
            if (x < 0 || y < 0 || x >= Sprite.Width || y >= Sprite.Height) continue;
            x = Sprite.X + (mirror ? Sprite.Width - x : x);
            y += Sprite.Y;
            if (!sharp) { want[px, py] = Tap((int)MathF.Floor(x), (int)MathF.Floor(y), mode); continue; }

            (int x0, float wx) = Axis(x, scale);
            (int y0, float wy) = Axis(y, scale);
            float a = 0, r = 0, g = 0, b = 0;
            for (int j = 0; j < 2; j++)
            for (int i = 0; i < 2; i++)
            {
                float w = (i == 0 ? 1 - wx : wx) * (j == 0 ? 1 - wy : wy);
                Color c = Tap(x0 + i, y0 + j, mode);
                a += w * c.A; r += w * c.A * c.R; g += w * c.A * c.G; b += w * c.A * c.B;
            }
            // Too near the coverage test for two float paths to agree: marked, not compared.
            if (MathF.Abs(a - 0.5f) < 0.002f) { want[px, py] = new Color(0, 0, 0, -1); continue; }
            if (a < 0.5f) continue;
            want[px, py] = new Color(r / a, g / a, b / a);
            if (wx is > 0.02f and < 0.98f || wy is > 0.02f and < 0.98f) _mixed++;
        }
        return want;
    }

    // One axis of the sampling: the first texel and the share of the next one.
    private static (int, float) Axis(float texel, float scale)
    {
        float width = Math.Min(1f / scale, 1f); // of the band around a texel edge, in texels
        float edge = MathF.Floor(texel + 0.5f);
        float share = Math.Clamp((texel - edge) / width, -0.5f, 0.5f) + 0.5f;
        return share >= 1f ? ((int)edge, 0f) : ((int)edge - 1, share);
    }

    private void Compare(string name, Color[,] want, Color empty, Func<int, int, Color> pixel)
    {
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            Color w = want[x, y], g = pixel(x, y);
            if (w.A < 0f) continue;
            _pixels++;
            if (w.A == 0f ? g != empty : g.A8 != 255 || Math.Abs(w.R8 - g.R8) > Tolerance
                || Math.Abs(w.G8 - g.G8) > Tolerance || Math.Abs(w.B8 - g.B8) > Tolerance)
                throw new InvalidOperationException($"{name}: pixel {x},{y} is {g.ToHtml()}, expected {w.ToHtml()}");
        }
    }

    private void CheckDepthWorld(OrderedWorldDevice device, Texture2D page, Texture2D hues, string name,
        Color[,] want, Vector2 at, float scale, Vector3 hue, bool mirror)
    {
        if (device.Size == default)
            device.InitializeRT(new Vector2I(Side, Side), OrderedWorldCapture.ShaderSource("resident_world_vertex.glsl.txt"),
                OrderedWorldCapture.ShaderSource("ordered_world_fragment.glsl.txt"),
                OrderedWorldCapture.ShaderSource("depth_world_resident_vertex.glsl.txt"));

        if (!OrderedWorldCapture.SupportedMode(hue)) throw new InvalidOperationException(name + ": the capture rejects the mode");
        Color packed = UltimaBatcher2D.Encode(hue);
        Vector3 normal = BodyScale.IsSharp((int)hue.Y) ? new Vector3(1f / Page, 1f / Page, 1f) : new Vector3(0, 0, 1);
        float left = Sprite.X / (float)Page, right = (Sprite.X + Sprite.Width) / (float)Page;
        float top = Sprite.Y / (float)Page, bottom = (Sprite.Y + Sprite.Height) / (float)Page;
        if (mirror) (left, right) = (right, left);
        float x1 = at.X + Sprite.Width * scale, y1 = at.Y + Sprite.Height * scale;
        OrderedWorldDevice.Vertex V(float x, float y, float u, float v) =>
            OrderedWorldCapture.PackVertex(new Vector2(x, y), new Vector2(u, v), packed, normal, false, true);
        var quad = new OrderedWorldResidency.Quad {
            A = V(at.X, at.Y, left, top), B = V(x1, at.Y, right, top), C = V(at.X, y1, left, bottom), D = V(x1, y1, right, bottom) };

        var textures = new OrderedWorldDevice.TextureSet(new OrderedWorldDevice.Textures(page.GetRid(), hues.GetRid(), hues.GetRid()));
        var occurrences = new[] { new OrderedWorldResidency.Occurrence(0) };
        var states = new[] { new OrderedWorldDevice.State { Xx = 1, Yy = 1, Pad1 = 100 } };
        var segments = new[] { new OrderedWorldDevice.Segment(0, 6, textures) };
        var push = new OrderedWorldDevice.Push {
            Row0 = new Vector4(1, 0, 0, 1), Row1 = new Vector4(0, 1, 0, 0), Screen = new Vector4(Side, Side, 0, 0) };
        var resident = new DepthWorldResident();
        device.RenderRT(occurrences, new[] { quad }, states, segments, 1, push, true, resident, 0, 0);
        byte[] color = device.ReadColorRT();
        Compare(name, want, Colors.Black, (x, y) => // the world target clears to black
        {
            int i = (y * Side + x) * 4;
            return Color.Color8(color[i], color[i + 1], color[i + 2], color[i + 3]);
        });

        // The lighting pass has to cover the same pixels.
        device.RenderSurfaceRT(new[] { new SurfaceRow(1, 1, 0, 20, 4) }, segments, push, resident, 0, 0, 127, 0, default);
        byte[] surface = device.ReadSurfaceRT();
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            bool covered = (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(surface, (y * Side + x) * 8 + 6)) != 0f;
            if (want[x, y].A >= 0f && covered != (want[x, y].A > 0f))
                throw new InvalidOperationException($"{name}: the surface pass {(covered ? "covers" : "misses")} pixel {x},{y}");
        }
    }
}
