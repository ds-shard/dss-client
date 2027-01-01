// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GUO.Dss.Hud;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Draws pages and windows with things made up, one picture of each, says what is wrong with them
    /// (<see cref="LayoutCheck"/>), and ends the client. It needs the client data and a screen, but no shard. <c>tools/dss_ui/run.py cards</c> is what calls it:
    /// <code>--dss-cards=DIR --dss-pages=bolsa,pecas --dss-scales=1,2 --dss-sizes=1280x720,1920x1080</code>
    /// </summary>
    internal sealed partial class Rehearsal : Node
    {
        public const string Flag = "--dss-cards=";

        /// <summary>Frames until a new pane has found its places, read its pictures and is drawn.</summary>
        private const int Settles = 12;

        /// <summary>What can be drawn that is no page of the panel.</summary>
        private static readonly Dictionary<string, Func<ShardPane>> Others = new()
        {
            ["pecas"] = Pieces.Open,
            ["recipiente"] = ContainerWindow.Sample,
            ["loja"] = ShopWindow.Sample,
            ["troca"] = TradeWindow.Sample,
            ["busca"] = PaletteWindow.Sample,
            ["compacta-menu"] = GamePanel.TightWithMenu,
            ["barra"] = HotbarView.Sample,
            ["foco"] = Focus.VerbMenu.Sample,
            ["quebrada"] = Broken.Open,
        };

        private const string Loose = "solta", Least = "menor", Small = "compacta";

        /// <summary>What is played on the whole screen, with a made-up hand, and says itself what went wrong.</summary>
        private static readonly Dictionary<string, Func<Func<Task>, Func<string, Task>, Task<List<string>>>> Drills = new()
        {
            ["janelas"] = WindowDrill.Run,
            ["anel"] = RingDrill.Run,
            ["controle"] = PadDrill.Run,
            ["andar"] = FloorDrill.Run,
            ["toque"] = TouchDrill.Run,
        };

        private readonly string _to;

        public Rehearsal(string to) => _to = to;

        public override async void _Ready()
        {
            int code = 1;
            try
            {
                code = await Play() ? 0 : 1;
            }
            catch (Exception e)
            {
                GD.PrintErr($"[cards] FAILED: {e}");
            }
            GetTree().Quit(code);
        }

        private async Task<bool> Play()
        {
            string[] args = OS.GetCmdlineUserArgs();
            string Said(string flag, string otherwise) => args.LastOrDefault(arg => arg.StartsWith(flag, StringComparison.Ordinal))?[flag.Length..] ?? otherwise;
            IEnumerable<string> every = PanelMap.All.Select(entry => PanelMap.Slug(entry.Id)).Concat(Others.Keys)
                .Concat(Drills.Keys)
                .Concat(PanelMap.All.SelectMany(entry => new[] { $"{Loose}-{PanelMap.Slug(entry.Id)}", $"{Least}-{PanelMap.Slug(entry.Id)}", $"{Small}-{PanelMap.Slug(entry.Id)}" }));
            string[] names = Said("--dss-pages=", "") is { Length: > 0 } some ? some.Split(',') : every.ToArray();
            float[] scales = Said("--dss-scales=", "1,2").Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            // The screen that goes with each scale.
            Vector2[] sizes = Said("--dss-sizes=", "1280x720").Split(',').Select(s => s.Split('x').Select(int.Parse).ToArray())
                .Select(s => new Vector2(s[0], s[1])).ToArray();

            for (int i = 0; i < 1200 && !UoTheme.Ready; i++)
                await Frame();
            if (!UoTheme.Ready)
            {
                GD.PrintErr("[cards] FAILED: the client data did not load");
                return false;
            }
            DirAccess.MakeDirRecursiveAbsolute(_to);
            bool good = true;
            for (int i = 0; i < scales.Length; i++)
            {
                float scale = scales[i];
                ShardPane.Staged = (sizes[Math.Min(i, sizes.Length - 1)], scale);
                foreach (string name in names)
                    good &= await Draw(name, scale);
            }
            return good;
        }

        private async Task<bool> Draw(string name, float scale)
        {
            if (Drills.TryGetValue(name, out var drill))
            {
                string at = $"@{scale.ToString(CultureInfo.InvariantCulture)}";
                async Task Picture(string called)
                {
                    await Frame();
                    using Image screen = GetViewport().GetTexture().GetImage();
                    screen.SavePng($"{_to}/{called}{at}.png");
                }
                List<string> wrong = await drill(Frame, Picture);
                foreach (string fault in wrong)
                    GD.PrintErr($"[cards] FAILED: {name}{at}: {fault}");
                Lettering.Forget();
                return wrong.Count == 0;
            }
            ShardPane pane;
            // A page in a window of its own, at its first size or at its least.
            string[] own = name.Split('-', 2);
            if (own.Length == 2 && own[0] is Loose or Least && PanelMap.Named(own[1]) is PageId single)
            {
                pane = GamePanel.Alone(single, least: own[0] == Least);
            }
            // The panel in its compact form.
            else if (own.Length == 2 && own[0] == Small && PanelMap.Named(own[1]) is PageId tight)
            {
                GamePanel.Tight(true);
                GamePanel.Open(tight);
                GamePanel.Tight(false);
                pane = ShardPane.Open.First();
            }
            else if (PanelMap.Named(name) is PageId id)
            {
                GamePanel.Open(id);
                pane = ShardPane.Open.First();
            }
            else if (Others.TryGetValue(name, out Func<ShardPane> open))
            {
                pane = open();
            }
            else
            {
                GD.PrintErr($"[cards] FAILED: nothing is called {name}");
                return false;
            }
            if (pane == null)
            {
                GD.Print($"[cards] {name}: still to be made");
                return true;
            }
            for (int i = 0; i < Settles; i++)
                await Frame();
            string path = $"{_to}/{name}@{scale.ToString(CultureInfo.InvariantCulture)}.png";
            using Image picture = pane.Portrait();
            Error saved = picture.SavePng(path);
            GD.Print($"[cards] {path} {picture.GetWidth()}x{picture.GetHeight()} {saved}");
            List<string> faults = LayoutCheck.Of(pane);
            if (pane is Broken)
                faults = Broken.Missed(faults);
            foreach (string fault in faults)
                GD.PrintErr($"[cards] FAILED: {name}@{scale.ToString(CultureInfo.InvariantCulture)}: {fault}");
            pane.Remove();
            Lettering.Forget();
            await Frame();
            return saved == Error.Ok && faults.Count == 0;
        }

        private async Task Frame() => await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }
}
