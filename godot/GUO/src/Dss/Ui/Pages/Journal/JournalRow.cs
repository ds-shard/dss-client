// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Godot;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;
using GUO.Input.Touch;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// One journal line drawn on the parchment sheet: time on the left, wrapped message text on the right,
    /// optional translation underneath, and a subtle colour stripe by message kind. Keeps a single Godot node
    /// per line so hundreds of lines stay light and readable by <c>tools/dss_ui</c>.
    /// </summary>
    internal sealed partial class JournalRow : BaseButton, IReadOut
    {
        private const int PadX = 8, PadY = 4, StripeWidth = 3, TimeWidth = 44, Gap = 6, Small = 14, TranslationGap = 2;
        private const TextServer.LineBreakFlag WrapFlags = TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive;

        private static readonly Color SelectedBg = new("e0b050", 0.48f), HoverBg = new("e0b050", 0.22f), Rule = new("5c554a", 0.28f);
        private static readonly Color WhisperInk = new("3e3a34"), EmoteInk = new("4a2e52"), PartyInk = new("19486b"), GuildInk = new("1f542d");

        private JournalLine _line;
        private string _body = "";
        private string _translation = "";
        private bool _picked;
        private float _measuredWidth = -1f;
        private int _letters = TextSize.Page(WorldText.ChatSize);

        public JournalRow(Action<JournalRow> pressed)
        {
            FocusMode = FocusModeEnum.None;
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            MouseFilter = MouseFilterEnum.Stop;
            CustomMinimumSize = new Vector2(0, ListRow.Height);
            Pressed += () => pressed(this);
        }

        public long EntryId => _line.Id;

        public string ReadOut => string.IsNullOrWhiteSpace(_translation)
            ? $"{_line.Time} {_body}".Trim()
            : $"{_line.Time} {_body} | {_translation}".Trim();

        public void Fill(JournalLine line, bool picked)
        {
            int letters = TextSize.Page(WorldText.ChatSize);
            if (line == _line && picked == _picked && letters == _letters)
                return;
            bool textChanged = line != _line || letters != _letters;
            _letters = letters;
            _line = line;
            _picked = picked;
            if (textChanged)
            {
                _body = JournalModel.DisplayLine(line);
                _translation = string.IsNullOrWhiteSpace(line.Translation) ? "" : $"- {line.Translation.Trim()}";
                _measuredWidth = -1f;
                Measure(Size.X);
            }
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationResized && MathF.Abs(Size.X - _measuredWidth) > 0.5f)
                Measure(Size.X);
        }

        private float TextWidth(float totalWidth) => MathF.Max(80f, totalWidth - (PadX + StripeWidth + Gap + TimeWidth + Gap + PadX));

        private void Measure(float totalWidth)
        {
            if (totalWidth <= 1f)
                return;
            _measuredWidth = totalWidth;
            Font font = UoTheme.Font;
            float width = TextWidth(totalWidth);
            float bodyHeight = font.GetMultilineStringSize(_body, HorizontalAlignment.Left, width, _letters, -1, WrapFlags).Y;
            float height = PadY * 2 + MathF.Max(font.GetHeight(_letters), bodyHeight);
            if (_translation.Length > 0)
            {
                float transHeight = font.GetMultilineStringSize(_translation, HorizontalAlignment.Left, width - 8f, Small, -1, WrapFlags).Y;
                height += TranslationGap + MathF.Max(font.GetHeight(Small), transHeight);
            }
            float snapped = MathF.Ceiling(MathF.Max(ListRow.Height, height));
            if (MathF.Abs(CustomMinimumSize.Y - snapped) > 0.5f)
                CustomMinimumSize = new Vector2(0, snapped);
        }

        public override void _Draw()
        {
            if (_picked || GetDrawMode() != DrawMode.Normal)
                DrawRect(new Rect2(Vector2.Zero, Size), _picked ? SelectedBg : HoverBg);

            Color ink = InkFor(_line.Tone);
            if (StripeColor(_line.Tone) is Color stripe)
                DrawRect(new Rect2(2, 2, StripeWidth, MathF.Max(0, Size.Y - 4)), stripe);

            DrawRect(new Rect2(PadX, Size.Y - 1, MathF.Max(0, Size.X - PadX * 2), 1), Rule);

            Font font = UoTheme.Font;
            float timeX = PadX + StripeWidth + Gap;
            float textX = timeX + TimeWidth + Gap;
            float textWidth = TextWidth(Size.X);
            float baseY = MathF.Round(PadY + font.GetAscent(_letters));

            if (!string.IsNullOrEmpty(_line.Time))
                this.Write(font, new Vector2(timeX, baseY), _line.Time, HorizontalAlignment.Left, TimeWidth, Small, UoTheme.Muted);

            this.WriteLines(font, new Vector2(textX, baseY), _body, textWidth, _letters, ink, WrapFlags);

            if (_translation.Length > 0)
            {
                float bodyHeight = font.GetMultilineStringSize(_body, HorizontalAlignment.Left, textWidth, _letters, -1, WrapFlags).Y;
                float transY = MathF.Round(PadY + MathF.Max(font.GetHeight(_letters), bodyHeight) + TranslationGap + font.GetAscent(Small));
                this.WriteLines(font, new Vector2(textX + 8f, transY), _translation, textWidth - 8f, Small, UoTheme.Muted, WrapFlags);
            }
        }

        private static Color InkFor(JournalTone tone) => tone switch
        {
            JournalTone.Whisper => WhisperInk,
            JournalTone.Yell => UoTheme.Danger,
            JournalTone.Emote => EmoteInk,
            JournalTone.Party => PartyInk,
            JournalTone.Guild or JournalTone.Alliance => GuildInk,
            JournalTone.System => UoTheme.Heading,
            JournalTone.Label or JournalTone.Spell or JournalTone.Client => UoTheme.Muted,
            _ => UoTheme.Ink,
        };

        private static Color? StripeColor(JournalTone tone) => tone switch
        {
            JournalTone.Party => PartyInk,
            JournalTone.Guild or JournalTone.Alliance => GuildInk,
            JournalTone.Yell => UoTheme.Danger,
            JournalTone.Emote => EmoteInk,
            JournalTone.System => new Color(UoTheme.Heading, 0.55f),
            _ => null,
        };
    }
}
