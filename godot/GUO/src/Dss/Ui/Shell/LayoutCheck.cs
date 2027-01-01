// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// Says what is wrong with a window that is drawn, for <c>tools/dss_ui/run.py cards</c>: it measures the
    /// controls for <see cref="LayoutModel"/>, walks through them as the keyboard does for
    /// <see cref="WalkModel"/>, and presses Escape until the window is gone. It changes the window, so the
    /// picture is taken first.
    /// </summary>
    internal static class LayoutCheck
    {
        /// <summary>More steps back than any page has.</summary>
        private const int MostBack = 12;

        private static readonly (int X, int Y)[] Ways = { (0, -1), (0, 1), (-1, 0), (1, 0) };

        /// <summary>All that is wrong. The window is closed after it.</summary>
        public static List<string> Of(ShardPane pane)
        {
            List<string> faults = Placing(pane).ToList();
            faults.AddRange(Walking(pane));
            faults.AddRange(Leaving(pane));
            return faults;
        }

        // --- where things are ----------------------------------------------------------------------------

        private static IEnumerable<string> Placing(ShardPane pane)
        {
            (Control root, Vector2I size, int scale) = pane.Made;
            var named = pane.Named.Where(control => control != null).ToHashSet();
            var all = new List<Placed>();
            var faults = new List<string>();
            Look(root, -1);
            if (Past(root) is { } wide)
                faults.Add($"its paper ends at {wide.End.X:0.#}x{wide.End.Y:0.#} and the window at {size.X}x{size.Y}, so it is cut off");
            GD.Print($"[cards] {pane.Name}: {all.Count} things looked at, {pane.Spots.Count()} for the keyboard");
            return LayoutModel.Faults(Box.Of(0, 0, size.X, size.Y), all, Parts.Smallest).Concat(faults);

            // The first thing that lies on paper of its own and is larger than the window. What scrolls may be.
            Rect2? Past(Control on)
            {
                Rect2 at = on.GetGlobalRect();
                at = new Rect2(at.Position / scale, at.Size / scale);
                if (on is PanelContainer && (at.Position.X < -0.5f || at.Position.Y < -0.5f || at.End.X > size.X + 0.5f || at.End.Y > size.Y + 0.5f))
                    return at;
                return on is ScrollContainer ? null
                    : on.GetChildren().OfType<Control>().Where(child => child.Visible).Select(Past).FirstOrDefault(found => found != null);
            }

            void Look(Node node, int parent)
            {
                if (node is Control { Visible: false })
                    return;
                if (node is Control control)
                {
                    bool answers = named.Contains(control), says = Words(control).Count > 0;
                    if (!answers && Answers(control))
                        faults.Add($"{NameOf(control)}: it answers to the mouse and is not among the window's Controls, so a press on it drags the window and the keyboard cannot reach it");
                    if (answers || says)
                    {
                        Box? through = control is ScrollBar ? null : WindowKeys.Scrolls(control).Select(scroll => (Box?) Place(scroll, scale)).FirstOrDefault();
                        all.Add(new Placed(NameOf(control), Place(control, scale), through, control is BaseButton or LineEdit, parent, Words(control), control is IShaped));
                        parent = all.Count - 1;
                    }
                }
                foreach (Node child in node.GetChildren(includeInternal: true))
                    Look(child, parent);
            }
        }

        private static Box Place(Control control, int scale)
        {
            Rect2 place = control.GetGlobalRect();
            return WindowKeys.Box(new Rect2(place.Position / scale, place.Size / scale));
        }

        private static bool Answers(Control control) => control.MouseFilter != Control.MouseFilterEnum.Ignore
            && control is LineEdit or BaseButton { Disabled: false } or Slider or ScrollBar;

        // --- what they say -------------------------------------------------------------------------------

        private static IReadOnlyList<Written> Words(Control control) => control switch
        {
            IReadOut said => Lettering.Of(control).Select(words => Whole(said.ReadOut, words)).ToList(),
            Label { Text.Length: > 0 } label => new[] { Lines(label) },
            Button { Text.Length: > 0 } button => new[] { Line(button, button.Text, button.GetThemeStylebox("normal"), button.TextOverrunBehavior) },
            LineEdit { Text.Length: 0, PlaceholderText.Length: > 0 } field =>
                new[] { Line(field, field.PlaceholderText, field.GetThemeStylebox("normal"), TextServer.OverrunBehavior.NoTrimming) },
            _ => Array.Empty<Written>(),
        };

        /// <summary>
        /// A control that cut its words before it wrote them says in <see cref="IReadOut"/> what they were: they
        /// end inside a word there, with no dots.
        /// </summary>
        private static Written Whole(string said, Written words)
        {
            int at = words.Says.Length < 3 ? -1 : (said ?? "").IndexOf(words.Says, StringComparison.Ordinal);
            int end = at + words.Says.Length;
            return at < 0 || end >= said.Length || !char.IsLetter(said[end]) || !char.IsLetter(said[end - 1]) ? words
                : words with { Needs = words.Needs + 2, Room = words.Needs };
        }

        private static Written Line(Control on, string text, StyleBox around, TextServer.OverrunBehavior cut)
        {
            Font font = on.GetThemeFont("font");
            float needs = font.GetStringSize(text, HorizontalAlignment.Left, -1, on.GetThemeFontSize("font_size")).X;
            float icon = on is Button { Icon: { } picture } button ? picture.GetWidth() + button.GetThemeConstant("h_separation") : 0;
            if (on is CheckBox box)
                icon += box.GetThemeIcon("unchecked").GetWidth() + box.GetThemeConstant("h_separation");
            return new Written(text, needs + icon, on.Size.X - around.GetMinimumSize().X, Dots(cut));
        }

        /// <summary>A label: a line has to fit in its width, and lines that go on under each other in its height.</summary>
        private static Written Lines(Label label)
        {
            bool dots = Dots(label.TextOverrunBehavior);
            if (label.AutowrapMode == TextServer.AutowrapMode.Off)
            {
                float widest = label.Text.Split('\n').Max(text =>
                    label.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, label.GetThemeFontSize("font_size")).X);
                return new Written(label.Text, widest, label.Size.X, dots);
            }
            int lines = label.GetLineCount(), high = label.GetLineHeight();
            int seen = label.MaxLinesVisible >= 0 ? Math.Min(lines, label.MaxLinesVisible) : lines;
            int between = label.GetThemeConstant("line_spacing");
            float High(int count) => count * high + (count - 1) * between;
            return new Written(label.Text, High(lines), seen < lines ? High(seen) : label.Size.Y, dots);
        }

        private static bool Dots(TextServer.OverrunBehavior cut) => cut is TextServer.OverrunBehavior.TrimEllipsis
            or TextServer.OverrunBehavior.TrimWordEllipsis or TextServer.OverrunBehavior.TrimEllipsisForce or TextServer.OverrunBehavior.TrimWordEllipsisForce;

        /// <summary>What the player reads on a control, and what kind it is.</summary>
        private static string NameOf(Control control)
        {
            string said = control switch
            {
                IReadOut own => own.ReadOut,
                Label label => label.Text,
                Button button => button.Text,
                LineEdit field => field.PlaceholderText,
                _ => "",
            };
            if (string.IsNullOrWhiteSpace(said))
                said = Parts.TipOf(control);
            if (string.IsNullOrWhiteSpace(said))
                said = $"{control.GetParent()?.Name}/{control.Name}";
            said = said.Replace('\n', ' ');
            return $"{control.GetType().Name} \"{(said.Length > 48 ? said[..48] + "..." : said)}\"";
        }

        // --- the keyboard ----------------------------------------------------------------------------------

        private static IEnumerable<string> Walking(ShardPane pane)
        {
            Control start = pane.Start ?? InOrder(pane).FirstOrDefault();
            if (start == null)
                return Array.Empty<string>();
            var spots = new List<Control> { start };
            var from = new List<int> { 0 };
            var fleeting = new HashSet<Control>();
            List<Control> first = null;
            var next = new List<int>();
            var arrows = new List<IReadOnlyList<int>>();
            var also = new List<(Control From, Control To)>();
            for (int at = 0; at < spots.Count; at++)
            {
                Control spot = spots[at];
                // The way the keyboard came: what a window shows can hang on what one stood on before.
                foreach (int step in Way(at))
                    Stand(pane, spots[step]);
                List<Control> order = InOrder(pane);
                fleeting.UnionWith(spots.Except(order));
                first ??= order;
                int here = order.IndexOf(spot);
                next.Add(here < 0 ? WalkModel.Lost : Number(order[(here + 1) % order.Count], at));
                List<Box> places = Places(pane, order);
                arrows.Add(Ways.Select(way =>
                {
                    if (here < 0)
                        return WalkModel.Lost;
                    if (pane.Toward(spot, way.X, way.Y) is { } told)
                        return told == spot ? WalkModel.Stays : pane.Spots.Contains(told) ? Number(told, at) : WalkModel.Lost;
                    int nearest = WalkModel.Nearest(places, here, way.X, way.Y);
                    return nearest < 0 ? WalkModel.Stays : Number(order[nearest], at);
                }).ToList());
                // A button that is there for this one only is reached from its neighbours, which the walk may have
                // come to by another way: with something else picked, when the button was not there.
                foreach (Control rare in order.Except(first).Where(rare => also.All(step => step.To != rare)).ToList())
                {
                    Control beside = order.Find(other => other != rare && Ways.Any(way => pane.Toward(other, way.X, way.Y) is { } told ? told == rare
                        : WalkModel.Nearest(places, order.IndexOf(other), way.X, way.Y) == order.IndexOf(rare)));
                    if (beside == null)
                        continue;
                    Stand(pane, beside);
                    if (InOrder(pane).Contains(rare))
                        also.Add((beside, rare));
                    Stand(pane, spot);
                }
                // Those the walk does not come to are asked too, for they may be what the keyboard misses.
                if (at == spots.Count - 1)
                    foreach (Control missed in order)
                        Number(missed, at);
            }
            // What was not there from the start hangs on what is picked, as a pile's button to split it.
            fleeting.UnionWith(spots.Except(first));
            foreach ((Control beside, Control rare) in also)
                if (spots.IndexOf(beside) is >= 0 and var by && spots.IndexOf(rare) is >= 0 and var to)
                    arrows[by] = arrows[by].Append(to).ToList();
            return WalkModel.Faults(spots.ConvertAll(NameOf), spots.ConvertAll(spot => !fleeting.Contains(spot)), 0, next, arrows);

            IEnumerable<int> Way(int to)
            {
                var way = new Stack<int>();
                for (way.Push(to); way.Peek() != 0;)
                    way.Push(from[way.Peek()]);
                return way;
            }

            int Number(Control spot, int came)
            {
                int at = spots.IndexOf(spot);
                if (at < 0)
                {
                    at = spots.Count;
                    spots.Add(spot);
                    from.Add(came);
                }
                return at;
            }
        }

        private static List<Control> InOrder(ShardPane pane)
        {
            List<Control> spots = pane.Spots.ToList();
            return WalkModel.InOrder(Places(pane, spots), spots.ConvertAll(spot => WindowKeys.Opening(pane, spot)), pane.Made.Scale).ConvertAll(i => spots[i]);
        }

        private static List<Box> Places(ShardPane pane, List<Control> spots) => spots.ConvertAll(spot => WindowKeys.Box(pane.Where(spot)));

        /// <summary>As <see cref="WindowKeys"/> does, but the list scrolls now and not in the next frame.</summary>
        private static void Stand(ShardPane pane, Control spot)
        {
            foreach (ScrollContainer scroll in WindowKeys.Scrolls(spot))
            {
                scroll.EnsureControlVisible(spot);
                scroll.Notification((int) Container.NotificationSortChildren);
            }
            pane.Stood(spot);
        }

        // --- Escape ------------------------------------------------------------------------------------------

        /// <summary>Escape undoes one step at a time, a search before the window, and in the end the window is gone.</summary>
        private static IEnumerable<string> Leaving(ShardPane pane)
        {
            if (pane.Stays)
                yield break;
            if (pane.Finder is { } field && field.IsVisibleInTree())
            {
                field.Text = "zz";
                field.EmitSignal(LineEdit.SignalName.TextChanged, field.Text);
                pane.Dismiss();
                if (!ShardPane.Open.Contains(pane))
                    yield return $"{NameOf(field)}: Escape closes the window and leaves the search as it is";
                else if (field.Text.Length > 0)
                    yield return $"{NameOf(field)}: Escape does not empty the search";
            }
            for (int i = 0; i < MostBack && ShardPane.Open.Contains(pane); i++)
                pane.Dismiss();
            if (ShardPane.Open.Contains(pane))
                yield return $"{pane.Name}: Escape does not close the window";
        }
    }
}
