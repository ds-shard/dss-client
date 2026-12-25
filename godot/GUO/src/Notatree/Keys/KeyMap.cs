// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GUO.Notatree.Keys
{
    /// <summary>What a key can ask of the game while nobody is typing.</summary>
    internal enum KeyAction
    {
        None,
        Up, Left, Down, Right,
        Interact, Actions, Examine, Attack, WarMode, Next, Previous,
        Talk, Backpack, Character, Status, Skills, Journal, Map, Party,
        Essences, Rumours, Labyrinth, Progress,
        Windows, Close, Options, Help,
    }

    /// <summary>
    /// Which key does what. A key is named as Godot names it (<c>Y</c>, <c>Tab</c>, <c>Escape</c>), with
    /// <c>Shift+</c> before it when the player holds that too. An action may have several keys and a key has
    /// one action. The player's own choices are a file beside the settings and hold only what differs.
    /// Pure: no engine, so <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal sealed class KeyMap
    {
        /// <summary>An action in the help window: the group it stands in, its name, and its keys.</summary>
        public readonly record struct Entry(KeyAction Action, string Group, string Name, string[] Keys);

        private const string Moving = "Andar", World = "O mundo à volta", Open = "Abrir e fechar";

        /// <summary>Every action, in the order the help window shows them, with the keys it starts with.</summary>
        public static readonly Entry[] Defaults =
        {
            new(KeyAction.Up, Moving, "Para cima", new[] { "W" }),
            new(KeyAction.Left, Moving, "Para a esquerda", new[] { "A" }),
            new(KeyAction.Down, Moving, "Para baixo", new[] { "S" }),
            new(KeyAction.Right, Moving, "Para a direita", new[] { "D" }),
            new(KeyAction.Interact, World, "Interagir com o que está em foco", new[] { "E" }),
            new(KeyAction.Actions, World, "Todas as ações possíveis", new[] { "F" }),
            new(KeyAction.Next, World, "Próximo ao redor", new[] { "Tab" }),
            new(KeyAction.Previous, World, "Anterior ao redor", new[] { "Shift+Tab" }),
            new(KeyAction.Examine, World, "Examinar", new[] { "X" }),
            new(KeyAction.Attack, World, "Atacar", new[] { "Q" }),
            new(KeyAction.WarMode, World, "Modo de combate", new[] { "R" }),
            new(KeyAction.Talk, Open, "Conversar", new[] { "Y", "Enter", "KpEnter" }),
            new(KeyAction.Backpack, Open, "Mochila", new[] { "I", "B" }),
            new(KeyAction.Character, Open, "Personagem", new[] { "C" }),
            new(KeyAction.Status, Open, "Atributos", new[] { "T" }),
            new(KeyAction.Skills, Open, "Habilidades", new[] { "K" }),
            new(KeyAction.Journal, Open, "Diário", new[] { "J" }),
            new(KeyAction.Map, Open, "Mapa", new[] { "M" }),
            new(KeyAction.Party, Open, "Grupo", new[] { "P" }),
            new(KeyAction.Essences, Open, "Essências", new[] { "V" }),
            new(KeyAction.Rumours, Open, "Boatos que você ouviu", new[] { "N" }),
            new(KeyAction.Labyrinth, Open, "A hora do Labirinto", new[] { "L" }),
            new(KeyAction.Progress, Open, "Seu progresso", new[] { "U" }),
            new(KeyAction.Windows, Open, "Ir para a próxima janela", new[] { "Space" }),
            new(KeyAction.Options, Open, "Opções", new[] { "O" }),
            new(KeyAction.Close, Open, "Fechar ou cancelar", new[] { "Escape" }),
            new(KeyAction.Help, Open, "Estas teclas", new[] { "H", "F1" }),
        };

        private readonly SortedDictionary<KeyAction, string[]> _keys = new();

        public KeyMap()
        {
            foreach (Entry entry in Defaults)
                _keys[entry.Action] = entry.Keys;
        }

        /// <summary>The keys of an action; none when the player gave them all to others.</summary>
        public IReadOnlyList<string> KeysOf(KeyAction action) => _keys.TryGetValue(action, out string[] keys) ? keys : Array.Empty<string>();

        /// <summary>
        /// What a key does. With Shift held, a key that has no action of its own under it does what it
        /// does alone: Shift is what the player runs with.
        /// </summary>
        public KeyAction ActionOf(string key, bool shift)
        {
            KeyAction alone = KeyAction.None;
            foreach ((KeyAction action, string[] keys) in _keys)
            {
                if (shift && keys.Contains("Shift+" + key))
                    return action;
                if (keys.Contains(key))
                    alone = action;
            }
            return alone;
        }

        /// <summary>
        /// Gives a key to an action, in the place of the keys it had, and takes it from any other. An
        /// action the player needs to get out of a window, or back to this list, never ends without one.
        /// </summary>
        public bool Give(KeyAction action, string key)
        {
            if (action == KeyAction.None || !_keys.ContainsKey(action))
                return false;
            foreach (KeyAction other in _keys.Keys.ToArray())
            {
                if (other == action || !_keys[other].Contains(key))
                    continue;
                string[] left = _keys[other].Where(k => k != key).ToArray();
                if (left.Length == 0 && Needed(other))
                    return false;
                _keys[other] = left;
            }
            _keys[action] = new[] { key };
            return true;
        }

        private static bool Needed(KeyAction action) => action is KeyAction.Close or KeyAction.Help;

        /// <summary>The player's choices, only where they differ from the keys an action starts with.</summary>
        public string Write()
        {
            var own = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
            foreach (Entry entry in Defaults)
                if (!_keys[entry.Action].SequenceEqual(entry.Keys))
                    own[entry.Action.ToString()] = _keys[entry.Action];
            return JsonSerializer.Serialize(own, new JsonSerializerOptions { WriteIndented = true });
        }

        /// <summary>Reads what <see cref="Write"/> wrote. What it does not understand it leaves as it starts.</summary>
        public static KeyMap Read(string text)
        {
            var map = new KeyMap();
            Dictionary<string, string[]> own;
            try
            {
                own = JsonSerializer.Deserialize<Dictionary<string, string[]>>(text ?? "");
            }
            catch (JsonException)
            {
                return map;
            }
            foreach ((string name, string[] keys) in own ?? new())
            {
                if (keys == null || !Enum.TryParse(name, out KeyAction action) || !map._keys.ContainsKey(action))
                    continue;
                string[] said = keys.Where(k => !string.IsNullOrWhiteSpace(k)).ToArray();
                if (said.Length > 0 || !Needed(action))
                    map._keys[action] = said;
            }
            return map;
        }

        /// <summary>A key as the player reads it on the keyboard: <c>Key1</c> is 1, <c>Space</c> is Espaço.</summary>
        public static string Shown(string key)
        {
            if (key.StartsWith("Shift+", StringComparison.Ordinal))
                return "Shift+" + Shown(key[6..]);
            return key switch
            {
                "Escape" => "Esc",
                "Space" => "Espaço",
                "KpEnter" => "Enter (numérico)",
                "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→",
                "Backspace" => "Apagar",
                "Delete" => "Del",
                "Pageup" => "PgUp",
                "Pagedown" => "PgDn",
                _ when key.Length == 4 && key.StartsWith("Key", StringComparison.Ordinal) => key[3..],
                _ => key,
            };
        }

        /// <summary>The key to write beside an action on the screen: its first one, or nothing.</summary>
        public string Cap(KeyAction action) => KeysOf(action) is { Count: > 0 } keys ? Shown(keys[0]) : "";
    }
}
