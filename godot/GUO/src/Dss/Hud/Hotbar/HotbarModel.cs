// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Hud
{
    /// <summary>What a place of the bar of keys is for.</summary>
    internal enum PlaceKind { Empty, Item, Skill, Macro }

    /// <summary>How it stands with what is in a place.</summary>
    internal enum PlaceState
    {
        /// <summary>There is nothing in it.</summary>
        Empty,
        /// <summary>Its key uses it.</summary>
        Ready,
        /// <summary>The shard has not told of it since the character came in: an item in a bag that was not opened yet.</summary>
        Unseen,
        /// <summary>All of it was used up.</summary>
        UsedUp,
        /// <summary>The character does not have it, or the player deleted it.</summary>
        Missing,
        /// <summary>A macro that says something: the bar does not speak.</summary>
        Speaks,
    }

    /// <summary>What the player put in a place. It is kept from one time to the next.</summary>
    /// <param name="Id">An item's serial, or a skill's number.</param>
    /// <param name="Name">What the player reads.</param>
    /// <param name="Shown">The picture it has, where that is another than its kind: many coins are a heap.</param>
    /// <param name="Said">What the shard itself calls the item, when it did: two potions can look the same.</param>
    /// <param name="Stacks">Whether it is one of many: then another pile of the same serves as well.</param>
    internal sealed record Place(PlaceKind Kind, uint Id = 0, string Name = "", ushort Graphic = 0, ushort Hue = 0,
        bool Partial = false, bool Stacks = false, string Said = "", ushort Shown = 0)
    {
        public static readonly Place None = new(PlaceKind.Empty);

        /// <summary>The picture to draw, 0 for what has none.</summary>
        public ushort Picture => Shown != 0 ? Shown : Graphic;
    }

    /// <summary>
    /// The ten places of the bar of keys, 1 to 0, and what each is worth just now. Pure: no engine and no
    /// <c>World</c>, so <c>tools/dss_tests</c> checks it.
    /// </summary>
    internal sealed class HotbarModel
    {
        public const int Count = 10;

        private readonly Place[] _places = Enumerable.Repeat(Place.None, Count).ToArray();
        private readonly PlaceState[] _states = new PlaceState[Count];
        private readonly int[] _amounts = new int[Count];
        private readonly bool[] _seen = new bool[Count];

        public Place this[int at] => _places[at];

        public PlaceState State(int at) => _states[at];

        /// <summary>How many of an item that stacks the shard told of; 0 when there is no number to show.</summary>
        public int Amount(int at) => _amounts[at];

        // --- the keys ------------------------------------------------------------------------------------

        /// <summary>The place of a key as Godot names it, <c>Key1</c> to <c>Key0</c>, or null.</summary>
        public static int? At(string key) =>
            key is { Length: 4 } && key.StartsWith("Key", StringComparison.Ordinal) && char.IsAsciiDigit(key[3]) ? (key[3] - '0' + 9) % 10 : null;

        /// <summary>What is written on the key of a place.</summary>
        public static string Cap(int at) => Caps[at];

        /// <summary>The key of a place as Godot names it.</summary>
        public static string KeyOf(int at) => Keys[at];

        private static readonly string[] Caps = Enumerable.Range(0, Count).Select(at => ((at + 1) % 10).ToString()).ToArray();
        private static readonly string[] Keys = Caps.Select(cap => "Key" + cap).ToArray();

        // --- what is in them -------------------------------------------------------------------------------

        /// <summary>Puts something in a place, over what was there.</summary>
        public void Put(int at, Place place)
        {
            _places[at] = place ?? Place.None;
            _states[at] = _places[at].Kind == PlaceKind.Empty ? PlaceState.Empty : PlaceState.Unseen;
            _amounts[at] = 0;
            _seen[at] = false;
        }

        public void Clear(int at) => Put(at, Place.None);

        /// <summary>Moves what is in a place to another; what was there comes back in exchange.</summary>
        public void Move(int from, int to)
        {
            (_places[from], _places[to]) = (_places[to], _places[from]);
            (_states[from], _states[to]) = (_states[to], _states[from]);
            (_amounts[from], _amounts[to]) = (_amounts[to], _amounts[from]);
            (_seen[from], _seen[to]) = (_seen[to], _seen[from]);
        }

        // --- an item of the character's --------------------------------------------------------------------

        /// <summary>
        /// Whether an item is what a place is for: 2 for that very one, 1 for another of the same, 0 for no.
        /// Only what stacks has another of the same: it looks the same, and the shard does not call it something else.
        /// </summary>
        public static int Fits(Place place, uint serial, ushort graphic, ushort hue, string said)
        {
            if (place.Kind != PlaceKind.Item)
                return 0;
            if (place.Id == serial)
                return 2;
            return place.Stacks && place.Graphic == graphic && place.Hue == hue && SameName(place.Said, said) ? 1 : 0;
        }

        /// <summary>Whether two names may be of the same thing. One that is not known says nothing against it.</summary>
        public static bool SameName(string a, string b) =>
            string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b) || a == b || Bare(a) == Bare(b);

        /// <summary>A name without how many there are: "10 bandages" is a "bandage".</summary>
        private static string Bare(string name) => string.Join(' ', new string(Words.Plain(name).Select(c => char.IsLetter(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word.TrimEnd('s')));

        /// <summary>
        /// Takes what was found of an item with the character. <paramref name="whole"/> is whether all the bags
        /// were opened: until then, one that was not seen yet may be in there. Gives whether anything changed.
        /// </summary>
        public bool Found(int at, bool there, int amount, bool whole)
        {
            Place place = _places[at];
            if (there)
                _seen[at] = true;
            PlaceState state = there ? PlaceState.Ready
                : !_seen[at] && !whole ? PlaceState.Unseen
                : place.Stacks ? PlaceState.UsedUp : PlaceState.Missing;
            return Is(at, state, there && place.Stacks ? amount : 0);
        }

        /// <summary>Another pile of the same stands for the one that is gone, now and the next time.</summary>
        public void Follow(int at, uint serial) => _places[at] = _places[at] with { Id = serial };

        /// <summary>Says how it stands with a place. Gives whether that is news.</summary>
        public bool Is(int at, PlaceState state, int amount = 0)
        {
            if (_states[at] == state && _amounts[at] == amount)
                return false;
            (_states[at], _amounts[at]) = (state, amount);
            return true;
        }

        // --- the words ---------------------------------------------------------------------------------------

        /// <summary>The sign over a place whose key would do nothing: a word, for a colour alone is not enough.</summary>
        public static string Sign(PlaceState state) => state switch
        {
            PlaceState.Unseen => "?",
            PlaceState.UsedUp => "acabou",
            PlaceState.Missing => "falta",
            PlaceState.Speaks => "fala",
            _ => "",
        };

        /// <summary>Why a place does nothing, or how many there are; empty when there is nothing to say.</summary>
        public static string Why(Place place, PlaceState state, int amount) => (place.Kind, state) switch
        {
            (PlaceKind.Item, PlaceState.Ready) when amount > 0 => $"{Words.Number(amount)} com você, nas bolsas já abertas.",
            (PlaceKind.Item, PlaceState.Unseen) => "Ainda não apareceu: abra a bolsa em que está para ver quanto há.",
            (PlaceKind.Item, PlaceState.UsedUp) => "Acabou. O lugar espera por mais do mesmo.",
            (PlaceKind.Item, PlaceState.Missing) => "Não está com você.",
            (PlaceKind.Skill, PlaceState.Unseen) => "As skills ainda estão chegando.",
            (PlaceKind.Skill, PlaceState.Missing) => "Neste servidor, esta skill não se usa por uma tecla.",
            (PlaceKind.Macro, PlaceState.Missing) => "Este macro não existe mais.",
            (PlaceKind.Macro, PlaceState.Speaks) => "Este macro fala, e a barra não fala por você. Use a tecla dele.",
            _ => "",
        };

        /// <summary>What comes up beside the pointer over a place.</summary>
        public static string Tip(int at, Place place, PlaceState state, int amount, bool taken)
        {
            string cap = Cap(at);
            string key = taken ? $"A tecla {cap} já é de outra coisa: use com um clique." : "";
            if (place.Kind == PlaceKind.Empty)
                return string.Join('\n', new[] { $"Lugar {cap}: vazio", "Arraste um item ou uma skill para cá, ou clique para escolher um macro.", key }.Where(line => line.Length > 0));
            string kind = place.Kind switch { PlaceKind.Skill => "Skill: ", PlaceKind.Macro => "Macro: ", _ => "" };
            return string.Join('\n', new[]
            {
                kind + place.Name, Why(place, state, amount), key,
                "Arraste para outro lugar, ou para fora da barra para esvaziar. O botão direito mostra mais.",
            }.Where(line => line.Length > 0));
        }

        /// <summary>One or two letters that stand for a name that has no picture: "Leitura de Runas" is LR.</summary>
        public static string Letters(string name)
        {
            string[] words = (name ?? "").Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length > 2 || char.IsUpper(word[0])).ToArray();
            return words.Length switch
            {
                0 => "?",
                1 => words[0].Length > 1 ? $"{char.ToUpperInvariant(words[0][0])}{char.ToLowerInvariant(words[0][1])}" : words[0].ToUpperInvariant(),
                _ => $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}",
            };
        }

        // --- from one time to the next --------------------------------------------------------------------------

        public string Write() => JsonSerializer.Serialize(_places);

        /// <summary>Fills the places with what <see cref="Write"/> wrote. What it does not understand stays empty.</summary>
        public void Read(string text)
        {
            Place[] kept = Array.Empty<Place>();
            try
            {
                if (!string.IsNullOrWhiteSpace(text))
                    kept = JsonSerializer.Deserialize<Place[]>(text) ?? kept;
            }
            catch (JsonException)
            {
                // A file that somebody wrote in: the bar starts empty, as it did the first time.
            }
            for (int at = 0; at < Count; at++)
            {
                Place place = at < kept.Length ? kept[at] : null;
                bool sound = place != null && place.Kind switch
                {
                    PlaceKind.Item => place.Id != 0 && place.Graphic != 0,
                    PlaceKind.Skill or PlaceKind.Macro => !string.IsNullOrWhiteSpace(place.Name),
                    _ => false,
                };
                Put(at, sound ? place with { Name = place.Name ?? "", Said = place.Said ?? "" } : Place.None);
            }
        }

        /// <summary>Fills it with the cases that look bad: long names, large numbers, and one of each that does nothing.</summary>
        public void Sample()
        {
            void Set(int at, Place place, PlaceState state, int amount = 0)
            {
                Put(at, place);
                Is(at, state, amount);
            }
            Set(0, new Place(PlaceKind.Item, 1, "Bandagens", 0x0E21, Stacks: true), PlaceState.Ready, 50);
            Set(1, new Place(PlaceKind.Item, 2, "Moedas de ouro", 0x0EEF, Stacks: true), PlaceState.Ready, 123_456);
            Set(2, new Place(PlaceKind.Item, 3, "Poção de cura", 0x0F0C, Stacks: true), PlaceState.UsedUp);
            Set(3, new Place(PlaceKind.Item, 4, "Alabarda", 0x143E), PlaceState.Missing);
            Set(4, new Place(PlaceKind.Skill, 8, "Sobrevivência nas Terras Áridas e Cavernas"), PlaceState.Ready);
            Set(5, new Place(PlaceKind.Skill, 9, "Anatomia"), PlaceState.Missing);
            Set(6, new Place(PlaceKind.Macro, 0, "Última ação"), PlaceState.Ready);
            Set(7, new Place(PlaceKind.Macro, 0, "Saudação"), PlaceState.Speaks);
            Set(8, new Place(PlaceKind.Item, 5, "Livro de runas", 0x22C5), PlaceState.Unseen);
            Clear(9);
        }
    }

    /// <summary>
    /// How big a place is, in art pixels, and where the bar stands, in client pixels: at the foot of the
    /// screen, over the line the player types on, between the messages at the left and the orb at the right.
    /// </summary>
    internal readonly record struct HotbarLayout(int Side, int X, int Y)
    {
        /// <summary>A place at its largest, and the smallest one can still be read in.</summary>
        public const int Largest = 44, Least = 34;

        /// <summary>Between two places, and around them all.</summary>
        public const int Gap = 1, Around = 3;

        /// <summary>The widest a message over the chat line is (<c>SystemChatControl</c>), and the air around it.</summary>
        private const int Message = 320, Air = 4;

        public static int Wide(int side) => HotbarModel.Count * side + (HotbarModel.Count - 1) * Gap + 2 * Around;

        public static int High(int side) => side + 2 * Around;

        /// <param name="width">The screen, in client pixels.</param>
        /// <param name="height">The screen, in client pixels.</param>
        /// <param name="orb">The room an orb takes in each corner; 0 without orbs.</param>
        /// <param name="foot">The height of the line the player types on.</param>
        /// <param name="art">How many art pixels a client pixel is.</param>
        public static HotbarLayout For(int width, int height, int orb, int foot, float art)
        {
            int left = orb + Message + Air, right = width - orb - Air;
            int side = Math.Min(Largest, (int) (((right - left) * art - Wide(0)) / HotbarModel.Count));
            if (side >= Least)
            {
                int wide = (int) MathF.Ceiling(Wide(side) / art), high = (int) MathF.Ceiling(High(side) / art);
                return new HotbarLayout(side, Math.Clamp((width - wide) / 2, left, Math.Max(left, right - wide)), height - foot - Air - high);
            }
            // A small screen has no room beside the messages: there it stands over the orb.
            int least = (int) MathF.Ceiling(Wide(Least) / art);
            return new HotbarLayout(Least, Math.Max(0, width - least - Air), Math.Max(0, height - foot - orb - Air - (int) MathF.Ceiling(High(Least) / art)));
        }
    }
}
