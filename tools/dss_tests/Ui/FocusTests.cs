// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Focus;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>What the card of the thing in focus and the list of its deeds say, how the shard's lines read, and where a card goes.</summary>
internal static class FocusTests
{
    private static readonly FocusKeys Keys = new("E", "F", "X", "Espaço", "Esc");

    public static void Run(Action<bool, string> check)
    {
        Lines(check);
        Hints(check);
        Words(check);
        Places(check);
    }

    private static void Lines(Action<bool, string> check)
    {
        Deed open = new(1, 2, DeedKind.First, "Abrir"), shove = new(2, 1, DeedKind.Hostile | DeedKind.Waits, "Empurrar"),
            attack = new(3, Deed.Anywhere, DeedKind.Hostile, "Atacar"), ride = new(4, Deed.Anywhere, DeedKind.Waits, "Montar"),
            look = new(5, 12, DeedKind.Look, "Examinar"), again = new(6, Deed.Anywhere, DeedKind.Look, "Olhar");

        List<DeedLine> near = FocusModel.Lines(new[] { open, shove, attack, ride, look, again }, 1, Keys);
        check(near.Select(line => line.Number).SequenceEqual(new[] { "1", "2", "3", "4", "5", "6" }), "the deeds are numbered in the shard's order");
        check(near[0] is { Note: "", Key: "E", Ready: true }, "the first deed tells its key");
        check(near[3] is { Note: FocusModel.NotNow, Key: "", Ready: false }, "a grey deed says in words that it cannot be done now");
        check(near[1] is { Note: FocusModel.NotNow, Ready: false }, "so does one that waits for something else than to come nearer");
        check(near[2].Note == "", "an attack that is called one needs no other word");
        check(near[4].Key == "X" && near[5].Key == "", "one deed only is what the key to examine does");

        List<DeedLine> far = FocusModel.Lines(new[] { open, shove, attack, ride, look }, 6, Keys);
        check(far[0] is { Note: FocusModel.Walks, Ready: true }, "a deed out of reach says that the character walks there first");
        check(far[1] is { Note: FocusModel.IsAttack + ", " + FocusModel.Walks, Ready: true }, "an attack by another name says that it is one, and that one walks there");
        check(!far[3].Ready, "no walk helps a deed that waits for something else");
        check(far[4].Note == "", "what reaches that far needs no walk");
        check(FocusModel.NoteOf(new Deed(9, Deed.Anywhere, DeedKind.Hostile, "Provocar"), 99) == FocusModel.IsAttack, "a deed that is done from anywhere needs none either");

        Deed[] many = Enumerable.Range(1, 12).Select(i => new Deed((ushort) i, Deed.Anywhere, DeedKind.None, "Ação " + i)).ToArray();
        List<DeedLine> numbered = FocusModel.Lines(many, 0, Keys);
        check(numbered[8].Number == "9" && numbered[9].Number == "0" && numbered[10].Number == "", "ten deeds have a number key, and the others none");
        check(FocusModel.Lines(null, 0, Keys).Count == 0 && FocusModel.Lines(Array.Empty<Deed>(), 0, Keys).Count == 0, "no answer and no deeds make no lines");
        check(FocusModel.Lines(new[] { open }, 0, default)[0].Key == "", "with the keyboard off no key is told");
    }

    private static void Hints(Action<bool, string> check)
    {
        Deed open = new(1, 2, DeedKind.First, "Abrir"), take = new(2, 2, DeedKind.None, "Pegar"), taunt = new(3, 8, DeedKind.First | DeedKind.Hostile, "Provocar");
        string Said(IReadOnlyList<Deed> deeds, int distance = 0, bool targets = false, FocusKeys? keys = null) =>
            string.Join(" / ", FocusModel.Hints(deeds, distance, targets, keys ?? Keys).Select(hint => $"{hint.Key} {hint.Does}"));

        check(Said(new[] { open, take }) == "E Abrir / F mais 1", "the card says what one key does and how many deeds there are besides");
        check(Said(new[] { open }) == "E Abrir", "with one deed there is nothing more to list");
        check(Said(new[] { open }, 7) == "E Abrir (anda até lá)", "a far thing says that the character goes there");
        check(Said(new[] { taunt }) == "E Provocar (é um ataque)", "an attack is told before the key is pressed");
        check(Said(new[] { take }) == "E 1 ação" && Said(new[] { take, take }) == "E 2 ações", "where the shard names no first deed the key lists them");
        check(Said(null) == "" && Said(Array.Empty<Deed>()) == "", "nothing is said before the shard answers, or when nothing can be done");
        check(Said(new[] { open }, targets: true) == "E Escolher / Espaço Você / Esc Cancelar", "with a target cursor the keys choose");
        check(Said(new[] { open, take }, keys: Keys with { Actions = "" }) == "E Abrir", "an action without a key is not told");
        check(Said(new[] { take, take }, keys: Keys with { Interact = "" }) == "F 2 ações", "and the list is told by the key that is left");
    }

    private static void Words(Action<bool, string> check)
    {
        check(Enum.GetValues<Standing>().All(standing => standing == Standing.Unknown == (FocusModel.Said(standing) == "")), "every colour of a name is a word too");
        check((byte) Standing.Gray == 3 && (byte) Standing.Murderer == 6 && (byte) Standing.Invulnerable == 7, "in the order of the packets");
        check(FocusModel.Said((Standing) 99) == "", "one the client does not know says nothing");

        check(FocusModel.Life(25, 25) == null && FocusModel.Life(0, 0) == null, "who is whole, or whose life was not sent, shows none");
        check(FocusModel.Life(16, 25) == 64 && FocusModel.Life(1, 1000) == 1 && FocusModel.Life(999, 1000) == 99 && FocusModel.Life(0, 25) == 0,
            "a life is a part of a hundred, and neither nothing nor whole before it is so");

        check(TipModel.Plain("Peso: 3 pedras\nMuito gasta") == "Peso: 3 pedras\nMuito gasta", "the shard's lines stay as they are");
        check(TipModel.Plain("<basefont color=#FF0000>Força 95</basefont><br>Gasta\r\n\n  <CENTER>Azul</CENTER> ") == "Força 95\nGasta\nAzul", "marks of colour and empty lines are left out");
        check(TipModel.Plain("Ela <3 você, e 4 > 2 <vazio>") == "Ela <3 você, e 4 > 2 <vazio>", "and what only looks like a mark is not");
        check(TipModel.Plain(null) == "" && TipModel.Plain(" \n ") == "", "no lines are an empty text");
    }

    private static void Places(Action<bool, string> check)
    {
        (float X, float Y) screen = (960, 540);
        (float Left, float Top, float Right, float Bottom) At(float x, float y) => (x - 8, y - 8, x + 18, y + 14);

        check(TipModel.Beside(At(100, 100), (200, 80), screen) == (118, 92), "a tip stands at the right of the pointer");
        check(TipModel.Beside(At(900, 100), (200, 80), screen) == (692, 92), "at its left where the screen ends");
        check(TipModel.Beside(At(100, 530), (200, 80), screen) == (118, 460), "and higher at the foot of the screen");
        bool whole = true, off = true;
        for (int x = 0; x <= 960; x += 40)
            for (int y = 0; y <= 540; y += 30)
                foreach ((float X, float Y) size in new[] { (120f, 40f), (460f, 300f), (520f, 200f), (900f, 100f) })
                {
                    (float left, float top) = TipModel.Beside(At(x, y), size, screen);
                    whole &= left >= 0 && top >= 0 && left + size.X <= 960 && top + size.Y <= 540;
                    off &= !(x > left && x < left + size.X && y > top && y < top + size.Y);
                }
        check(whole, "it is whole on the screen wherever the pointer is");
        check(off, "and never under the pointer");
        check(TipModel.Beside(At(500, 300), (2000, 2000), screen) == (0, 0), "one larger than the screen shows its beginning");

        (float Left, float Top, float Right, float Bottom) Body(float x, float head) => (x - 20, head, x + 20, head + 80);
        check(TipModel.Over(Body(480, 300), (200, 80), screen, 28) == (380, 220), "the card stands over the thing's head");
        check(TipModel.Over(Body(480, 90), (200, 80), screen, 28) == (500, 90), "beside it where there is no room above");
        check(TipModel.Over(Body(900, 10), (200, 80), screen, 28) == (680, 28), "on the side that has room, and under the top bar");
        check(TipModel.Over(Body(10, 300), (200, 80), screen, 28).X == 0 && TipModel.Over(Body(955, 300), (200, 80), screen, 28).X == 760, "and whole at the sides");
    }
}
