// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// What the shard has to tell of the Labyrinth. The words are the shard's, in windows of its own
    /// (<c>Dss/ShardUi/</c>); the page is the door to them.
    /// </summary>
    internal sealed class LabyrinthPage : PanelPage
    {
        /// <summary>A window of the shard's: what it is about, the word that asks for it, and the key that does the same.</summary>
        private static readonly (string Name, string About, string Word, KeyAction Key)[] Windows =
        {
            ("A hora do Labirinto", "As marés, os portais e o que muda com a hora.", "[labirinto", KeyAction.Labyrinth),
            ("Seu progresso", "Como você está, e as essências que juntou.", "[progresso", KeyAction.Progress),
            ("Bestiário", "O que você já sabe das criaturas que encontrou.", "[bestiario", KeyAction.None),
            ("Epitáfios", "Quem ficou lá dentro, e como.", "[epitafios", KeyAction.None),
            ("Boatos", "O que você ouviu por aí.", "[boatos", KeyAction.Rumours),
        };

        private readonly List<ListRow> _rows = new();

        public LabyrinthPage() : base(PageId.Labyrinth) { }

        // The keys of single windows still open them; the essences have none of their own.
        public override bool Answers(KeyAction action) => action == KeyAction.Essences;

        public override IEnumerable<Control> Controls => _rows;

        public override Control Start => _rows.FirstOrDefault();

        public override Control Build()
        {
            _rows.Clear();
            VBoxContainer list = Parts.Column(0);
            foreach ((string name, string about, string word, KeyAction key) in Windows)
            {
                var row = new ListRow(() => GameKeys.Ask(word));
                row.Fill(new RowText(name, key == KeyAction.None ? "" : GameKeys.Map.Cap(key), about));
                _rows.Add(row);
                list.AddChild(row);
            }
            return Parts.Sheet(Parts.Scroll(list));
        }

        public override void Fill() { }
    }
}
