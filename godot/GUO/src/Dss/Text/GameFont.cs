// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using Godot;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Text
{
    /// <summary>
    /// The fonts that come with the client, each named for what it writes. Every one of them writes
    /// Portuguese whole. <c>tools/dss_fonts/build.py</c> makes them; whose they are is in
    /// <c>fonts/OFL.txt</c>, which goes into every build with them.
    /// </summary>
    internal sealed class GameFont
    {
        /// <summary>Running text.</summary>
        public static readonly GameFont Text = new("text");
        /// <summary>Running text in bold.</summary>
        public static readonly GameFont Bold = new("bold");
        /// <summary>Headings: gothic letters, with the capitals of a manuscript.</summary>
        public static readonly GameFont Title = new("title");
        /// <summary>A name in large: the same letters, heavier.</summary>
        public static readonly GameFont Display = new("display");
        /// <summary>What is said and what is called over the world: broad letters that hold an outline on any ground.</summary>
        public static readonly GameFont Speech = new("speech");

        private readonly string _file;
        private FontFile _font;
        private byte[] _bytes;

        private GameFont(string file) => _file = file;

        public byte[] Bytes => _bytes ??= Read(_file + ".ttf");

        /// <summary>The font for Godot's own text, made once.</summary>
        public FontFile Open() => _font ??= new FontFile
        {
            Data = Bytes, SubpixelPositioning = TextServer.SubpixelPositioning.OneHalf, Hinting = TextServer.Hinting.Light,
        };

        /// <summary>A window's name in the theme, at the top of its card.</summary>
        public static Label Name(string text)
        {
            Label label = Write(text, Title, 22);
            label.AddThemeColorOverride("font_shadow_color", new Color(0.96f, 0.93f, 0.86f, 0.72f));
            label.AddThemeConstantOverride("shadow_offset_x", 1);
            label.AddThemeConstantOverride("shadow_offset_y", 1);
            return label;
        }

        /// <summary>A heading in the theme, over a part of a window.</summary>
        public static Label Heading(string text) => Write(text, Title, 18);

        private static Label Write(string text, GameFont font, int size)
        {
            Label label = UoTheme.Label(text, Guise.Rubric);
            if (PlayerFont.Classic)
                return label;
            label.AddThemeFontOverride("font", font.Open());
            label.AddThemeFontSizeOverride("font_size", size);
            return label;
        }

        private static byte[] Read(string name)
        {
            using Stream stream = typeof(GameFont).Assembly.GetManifestResourceStream("dss/fonts/" + name)
                ?? throw new FileNotFoundException("not in this build: " + name);
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }
}
