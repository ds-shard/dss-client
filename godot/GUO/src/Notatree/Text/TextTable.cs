// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// The interface's texts in the shard's language, from <c>pt-BR.json</c>. A text the client keeps
    /// by name stands beside the English it was written from, so that <c>tools/notatree_tests</c>
    /// finds the ones GUO has changed since. A text of the client's data files is known by its
    /// number alone: its English is not ours to publish. Pure: no engine.
    /// </summary>
    internal sealed class TextTable
    {
        internal readonly record struct Entry(string English, string Portuguese);

        private const string Numbered = "Cliloc";

        /// <summary>Texts by name, in the resource set each belongs to.</summary>
        public Dictionary<string, Dictionary<string, Entry>> Sets { get; } = new();

        /// <summary>Texts of the client's data files, by number.</summary>
        public Dictionary<int, string> Clilocs { get; } = new();

        public static TextTable Read(Stream json)
        {
            TextTable table = new();
            using JsonDocument document = JsonDocument.Parse(json);
            foreach (JsonProperty set in document.RootElement.EnumerateObject())
            {
                if (set.Name == Numbered)
                {
                    foreach (JsonProperty text in set.Value.EnumerateObject())
                        table.Clilocs.Add(int.Parse(text.Name), text.Value.GetString());
                    continue;
                }

                Dictionary<string, Entry> entries = new();
                foreach (JsonProperty text in set.Value.EnumerateObject())
                    entries.Add(text.Name, new(text.Value.GetProperty("en").GetString(), text.Value.GetProperty("pt").GetString()));
                table.Sets.Add(set.Name, entries);
            }
            return table;
        }
    }
}
