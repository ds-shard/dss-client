// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Keys;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>The pages of the panel, in the order they stand in it.</summary>
    internal enum PageId
    {
        Character, Bag, Skills, Journal, Party, Map, Labyrinth, Options,
    }

    /// <summary>
    /// Which pages the panel has, what they are called, and which key goes to which. Pure: no engine, so
    /// <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal static class PanelMap
    {
        /// <summary>A page: its name on the rail, and the key that is shown beside it.</summary>
        internal readonly record struct Entry(PageId Id, string Name, KeyAction Key);

        public static readonly IReadOnlyList<Entry> All = new Entry[]
        {
            new(PageId.Character, "Personagem", KeyAction.Character),
            new(PageId.Bag, "Bolsa", KeyAction.Backpack),
            new(PageId.Skills, "Skills", KeyAction.Skills),
            new(PageId.Journal, "Diário", KeyAction.Journal),
            new(PageId.Party, "Grupo", KeyAction.Party),
            new(PageId.Map, "Mapa", KeyAction.Map),
            new(PageId.Labyrinth, "Labirinto", KeyAction.Labyrinth),
            new(PageId.Options, "Opções", KeyAction.Options),
        };

        public static string Name(PageId id) => All.First(entry => entry.Id == id).Name;

        public static KeyAction Key(PageId id) => All.First(entry => entry.Id == id).Key;

        /// <summary>A page's name for a command line and a file: small letters, no accents.</summary>
        public static string Slug(PageId id) => Words.Plain(Name(id));

        /// <summary>The page of a <see cref="Slug"/>, or null.</summary>
        public static PageId? Named(string slug) =>
            All.Where(entry => Slug(entry.Id) == Words.Plain(slug)).Select(entry => (PageId?) entry.Id).FirstOrDefault();

        /// <summary>The page an action of the keyboard is about, or null when it is about none.</summary>
        public static PageId? Of(KeyAction action) => action switch
        {
            KeyAction.Status => PageId.Character,
            KeyAction.Essences or KeyAction.Rumours or KeyAction.Progress => PageId.Labyrinth,
            _ => All.Where(entry => entry.Key == action).Select(entry => (PageId?) entry.Id).FirstOrDefault(),
        };

        /// <summary>The page so many places on from another, round the end, among those there are.</summary>
        public static PageId Next(PageId from, int by, IReadOnlyCollection<PageId> open)
        {
            List<PageId> all = All.Select(entry => entry.Id).Where(open.Contains).ToList();
            if (all.Count == 0)
                return from;
            int at = all.IndexOf(from);
            // From a page that is not among them, one step on is the first of them that comes after it.
            if (at < 0)
                at = by > 0 ? all.FindLastIndex(id => id < from) : all.FindIndex(id => id > from) is var after and >= 0 ? after : all.Count;
            return all[((at + by) % all.Count + all.Count) % all.Count];
        }
    }
}
