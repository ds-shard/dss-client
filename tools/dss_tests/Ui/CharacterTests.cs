// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Ui;
using GUO.Dss.Ui.Kit;

namespace DssTests.Ui;

/// <summary>The character page's model: slots, stat locks, formatting, buffs and equip guards.</summary>
internal static class CharacterTests
{
    public static void Run(Action<bool, string> check)
    {
        var model = new CharacterModel();

        // Equipment slot definitions cover all 20 wearable layers without duplicates.
        check(CharacterModel.Slots.Count == 20, "there are twenty places on the body");
        check(CharacterModel.Slots.Select(s => s.Layer).Distinct().Count() == 20, "every slot layer appears once");
        check(CharacterModel.ParseLayer((byte) EquipLayer.Helmet) == EquipLayer.Helmet
            && CharacterModel.ParseLayer((byte) EquipLayer.Backpack) == EquipLayer.Backpack
            && CharacterModel.ParseLayer(0xFE) == EquipLayer.Invalid, "layer parsing accepts known layers and rejects unknown ones");

        // Stat lock cycling and labels (non-color text cues).
        check(CharacterModel.NextLock(StatLockState.Up) == StatLockState.Down
            && CharacterModel.NextLock(StatLockState.Down) == StatLockState.Locked
            && CharacterModel.NextLock(StatLockState.Locked) == StatLockState.Up, "stat locks cycle Up -> Down -> Locked -> Up");
        check(CharacterModel.LockLabel(StatLockState.Up) == "+ Sobe"
            && CharacterModel.LockLabel(StatLockState.Down) == "- Desce"
            && CharacterModel.LockLabel(StatLockState.Locked) == "= Parada", "a lock says what the attribute does now, in a sign and a word");
        check(CharacterModel.LockTip("Força", StatLockState.Up).Contains("Força")
            && CharacterModel.LockTip("Força", StatLockState.Up).Contains("desce"), "stat lock tip names the attribute and next state");

        // Identity, sex, stat total, damage, weight, followers and resistances.
        model.Reset();
        model.Name = "Aldric";
        model.Title = "Aldric, o Bravo";
        check(model.NameText() == "Aldric" && model.TitleText() == "o Bravo", "a title does not say the name again");
        model.Title = "Ferreiro";
        check(model.TitleText() == "Ferreiro", "a title without the name stays whole");
        model.Name = model.Title = "";
        check(model.NameText() == "Sem nome" && model.TitleText() == "", "one without a name says so");

        model.Strength = 100;
        model.Dexterity = 75;
        model.Intelligence = 35;
        model.StatsCap = 225;
        check(model.StatTotal == 210 && model.StatsCapText() == "210 / 225", "stat cap formats sum and limit");
        model.StatsCap = 0;
        check(model.StatsCapText() == "210", "stat total works without a cap");

        check(model.DamageText() == "—", "zero damage displays dash");
        model.DamageMin = 12;
        model.DamageMax = 12;
        check(model.DamageText() == "12", "equal min and max damage collapses to one number");
        model.DamageMax = 18;
        check(model.DamageText() == "12–18", "damage range formats min and max");

        model.Weight = 300;
        model.WeightMax = 400;
        check(!model.Overweight && model.WeightText() == "300 / 400 pedras", "normal weight stays clear");
        model.Weight = 401;
        check(model.Overweight, "overweight flags when weight exceeds maximum");

        check(CharacterModel.ResistText(50, 70) == "50/70" && CharacterModel.ResistText(50, 0) == "50", "resistance omits max when zero");
        model.Followers = 2;
        model.FollowersMax = 5;
        check(model.FollowersText() == "2 / 5", "followers show current and limit");
        check(model.BonusLine() == "", "bonus line stays empty on classic stats");
        model.HitChanceIncrease = 15;
        model.LowerManaCost = 8;
        check(model.BonusLine().Contains("Acerto +15%") && model.BonusLine().Contains("Custo mana -8%"), "bonus line includes only non-zero entries");

        // Equip guards never allow wearing into an occupied slot.
        model.Held = 55;
        model.HeldWearable = true;
        model.HeldLayer = EquipLayer.Helmet;
        check(model.CanWearHeld() && model.EquipBlockedReason() == "", "wearable held item fits in empty slot");
        model.Equipped[EquipLayer.Helmet] = new EquipItem(EquipLayer.Helmet, new ItemLook(77, 0x1412, 0, false, 1, "Elmo"));
        check(!model.CanWearHeld() && model.EquipBlockedReason().Contains("Cabeça"), "occupied slot blocks equipping with Portuguese reason");
        model.HeldWearable = false;
        check(!model.CanWearHeld() && model.EquipBlockedReason().Contains("não pode"), "non-wearable held item is rejected");

        // What is picked, and what is free.
        model.SelectedLayer = EquipLayer.Shoes;
        model.Settle();
        check(model.SelectedLayer == EquipLayer.Helmet, "with nothing on where the player picked, the first thing worn is picked");
        check(model.FreeText().StartsWith("Orelhas, pescoço, ") && model.FreeText().EndsWith("calçado.") && !model.FreeText().Contains("cabeça"), "what nothing is worn on, in one line");
        model.Equipped.Clear();
        model.Settle();
        check(model.SelectedLayer == EquipLayer.Helmet && model.SelectedItem() == null, "with nothing on, nothing is picked");

        Facts(check);

        // Buff duration and HTML text cleanup.
        check(CharacterModel.FormatDuration(-1) == "", "untimed buff has no duration text");
        check(CharacterModel.FormatDuration(0) == "0s", "expired buff shows zero seconds");
        check(CharacterModel.FormatDuration(10_100) == "11s", "short duration rounds up to whole second begun");
        check(CharacterModel.FormatDuration(275_000) == "4:35", "minute duration formats mm:ss");
        check(CharacterModel.FormatDuration(4_500_000) == "1h 15m", "hour duration formats hours and minutes");

        (string buffName, string buffDetails) = CharacterModel.ParseBuffText("<BASEFONT COLOR=#FFFFFF>Bênção<br>&nbsp;Força +11</BASEFONT>", "Fallback");
        check(buffName == "Bênção" && buffDetails.Contains("Força +11"), "buff text strips tags and keeps details");
        (string emptyName, string emptyDetails) = CharacterModel.ParseBuffText("  <br>  ", "Visão noturna");
        check(emptyName == "Visão noturna" && emptyDetails == "", "blank buff text uses fallback name");

        // Sample covers empty slots, filled slots, all 3 lock states, high numbers and active buffs.
        model.Sample();
        check(model.Equipped.Count >= 12 && model.Equipped.Count < CharacterModel.Slots.Count, "sample has both filled and empty slots");
        check(model.StrLock == StatLockState.Up && model.DexLock == StatLockState.Down && model.IntLock == StatLockState.Locked, "sample shows all 3 stat lock states");
        check(model.Gold >= 1_000_000, "sample includes high gold value");
        check(model.Buffs.Count >= 5 && model.Buffs.Any(b => !b.HasDuration) && model.Buffs.Any(b => b.HasDuration), "sample covers timed and untimed buffs");
        check(model.SelectedItem() != null, "sample selects an equipped item for the detail pane");
    }
    /// <summary>The shard's lines, taken apart for the card of a thing.</summary>
    private static void Facts(Action<bool, string> check)
    {
        ItemFactsModel facts = ItemFactsModel.Read("Peso: 7 pedras\nDano: 15–21\nVelocidade de golpe +10%\nDurabilidade: 84 / 90\nAbençoada");
        check(facts.Figures.SequenceEqual(new ItemFigure[] { new("Dano", "15–21"), new("Velocidade de golpe", "+10%"), new("Durabilidade", "84 / 90"), new("Peso", "7 pedras") }),
            "each number with what it is of, and the weight last");
        check(facts.Words.SequenceEqual(new[] { "Abençoada" }), "what is no number stays a word");

        facts = ItemFactsModel.Read("<basefont color=#FF0000>Força 95</basefont>\nFeita por: Aldric de Valença, o Bravo\nNível 3 de 5\n-8% de custo de mana");
        check(facts.Figures.SequenceEqual(new ItemFigure[] { new("Força", "95") }), "a line without marks of colour");
        check(facts.Words.SequenceEqual(new[] { "Feita por: Aldric de Valença, o Bravo", "Nível 3 de 5", "-8% de custo de mana" }), "what does not end in its number stays as the shard wrote it");
        check(ItemFactsModel.Read(null) is { Figures.Count: 0, Words.Count: 0 }, "nothing told is nothing shown");
    }
}
