// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using Godot;
using GUO.Resources;
using GUO.Utility.Logging;

namespace GUO.Notatree.Text
{
    /// <summary>
    /// The client's interface in Brazilian Portuguese, the shard's language. On unless the player
    /// says no: <c>--no-portuguese</c> after <c>--</c>, or <c>NOTATREE_PORTUGUESE=0</c>.
    /// </summary>
    /// <remarks>
    /// GUO keeps its texts in three resource sets and reads others by number from the client's data
    /// files. Both stay as they are; what <see cref="TextTable"/> has is read before them, and what
    /// it lacks still shows, in English.
    /// </remarks>
    internal static class Portuguese
    {
        private static TextTable _table;

        /// <summary>Before anything asks for a text.</summary>
        public static void Start()
        {
            string environment = System.Environment.GetEnvironmentVariable("NOTATREE_PORTUGUESE");
            if (!PlayerOption.Read(OS.GetCmdlineUserArgs(), "portuguese", environment, byDefault: true))
                return;

            try
            {
                using Stream json = typeof(Portuguese).Assembly.GetManifestResourceStream("notatree/pt-BR.json");
                _table = TextTable.Read(json);
                bool ok = Lay(typeof(ResGumps)) & Lay(typeof(ResGeneral)) & Lay(typeof(ResErrorMessages));
                GD.Print(ok ? "[NOTATREE] interface in Portuguese" : "[NOTATREE] interface partly in English: a resource set changed its shape");
            }
            catch (Exception ex)
            {
                // The game plays in English too: this is the first thing the client does, and must not be its last.
                Log.Error($"no Portuguese: {ex}");
            }
        }

        /// <summary>The numbered texts, over those of the client's files and under the player's own.</summary>
        public static void Into(Dictionary<int, string> clilocs)
        {
            if (_table == null)
                return;
            foreach ((int number, string text) in _table.Clilocs)
                clilocs[number] = text;
        }

        /// <summary>
        /// Puts our texts in front of a resource set. The generated class makes its manager only when
        /// it has none, in this private field; writing it spares three generated files a change.
        /// </summary>
        private static bool Lay(Type set)
        {
            FieldInfo manager = set.GetField("resourceMan", BindingFlags.NonPublic | BindingFlags.Static);
            if (manager == null || !_table.Sets.TryGetValue(set.Name, out Dictionary<string, TextTable.Entry> texts))
            {
                Log.Error($"no Portuguese for {set.Name}");
                return false;
            }
            manager.SetValue(null, new Texts("ClassicUO.Resources." + set.Name, set.Assembly, texts));
            return true;
        }

        private sealed class Texts : ResourceManager
        {
            private readonly Dictionary<string, TextTable.Entry> _texts;

            public Texts(string name, Assembly assembly, Dictionary<string, TextTable.Entry> texts) : base(name, assembly) =>
                _texts = texts;

            public override string GetString(string name) => GetString(name, null);

            public override string GetString(string name, CultureInfo culture) =>
                _texts.TryGetValue(name, out TextTable.Entry text) ? text.Portuguese : base.GetString(name, culture);
        }
    }
}
