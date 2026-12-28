// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Stat lock state, matching <c>GUO.Game.Data.Lock</c> byte values.</summary>
    internal enum StatLockState : byte
    {
        Up = 0,
        Down = 1,
        Locked = 2,
    }

    /// <summary>Primary character attributes, matching classic stat-lock packet IDs (0, 1, 2).</summary>
    internal enum StatKind : byte
    {
        Strength = 0,
        Dexterity = 1,
        Intelligence = 2,
    }

    /// <summary>Wearable equipment layers, matching <c>GUO.Game.Data.Layer</c> byte values.</summary>
    internal enum EquipLayer : byte
    {
        Invalid = 0x00,
        OneHanded = 0x01,
        TwoHanded = 0x02,
        Shoes = 0x03,
        Pants = 0x04,
        Shirt = 0x05,
        Helmet = 0x06,
        Gloves = 0x07,
        Ring = 0x08,
        Talisman = 0x09,
        Necklace = 0x0A,
        Waist = 0x0C,
        Torso = 0x0D,
        Bracelet = 0x0E,
        Tunic = 0x11,
        Earrings = 0x12,
        Arms = 0x13,
        Cloak = 0x14,
        Backpack = 0x15,
        Robe = 0x16,
        Skirt = 0x17,
        Legs = 0x18,
    }

    /// <summary>Definition of one slot in the equipment grid.</summary>
    internal readonly record struct EquipSlotDef(EquipLayer Layer, string Label);

    /// <summary>One worn item read from the character or from sample data.</summary>
    internal readonly record struct EquipItem(EquipLayer Layer, ItemLook Look, string Details = "", bool IsContainer = false);

    /// <summary>One active buff or debuff icon. <paramref name="RemainingMs"/> is negative when untimed.</summary>
    internal readonly record struct CharacterBuff(short TypeId, ushort Graphic, string Name, string Details = "", long RemainingMs = -1)
    {
        public bool HasDuration => RemainingMs >= 0;
    }

    /// <summary>
    /// What the Character page shows and decides, without Godot or the world, so <c>tools/dss_tests</c> can
    /// verify it: equipment slots, attributes, stat locks, resistances, combat summary and active buffs.
    /// </summary>
    internal sealed class CharacterModel
    {
        /// <summary>The twenty places on the body, from the head down.</summary>
        public static readonly IReadOnlyList<EquipSlotDef> Slots = new EquipSlotDef[]
        {
            new(EquipLayer.Helmet, "Cabeça"),
            new(EquipLayer.Earrings, "Orelhas"),
            new(EquipLayer.Necklace, "Pescoço"),
            new(EquipLayer.Ring, "Anel"),
            new(EquipLayer.Bracelet, "Pulseira"),

            new(EquipLayer.Shirt, "Camisa"),
            new(EquipLayer.Tunic, "Túnica"),
            new(EquipLayer.Torso, "Peitoral"),
            new(EquipLayer.Robe, "Manto"),
            new(EquipLayer.Cloak, "Capa"),

            new(EquipLayer.Arms, "Braços"),
            new(EquipLayer.Gloves, "Luvas"),
            new(EquipLayer.OneHanded, "Mão dir."),
            new(EquipLayer.TwoHanded, "Mão esq."),
            new(EquipLayer.Talisman, "Talismã"),

            new(EquipLayer.Waist, "Cintura"),
            new(EquipLayer.Skirt, "Saia"),
            new(EquipLayer.Pants, "Calças"),
            new(EquipLayer.Legs, "Pernas"),
            new(EquipLayer.Shoes, "Calçado"),
        };

        private static readonly HashSet<EquipLayer> KnownLayers = Slots.Select(slot => slot.Layer).Append(EquipLayer.Backpack).ToHashSet();
        private static readonly Regex HtmlBreak = new(@"<\s*br\s*/?\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex HtmlTag = new(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Spaces = new(@"[ \t]+", RegexOptions.Compiled);

        // Identity & mode.
        public string Name { get; set; } = "";
        public string Title { get; set; } = "";
        public bool IsFemale { get; set; }
        public bool InWarMode { get; set; }

        // Vitals.
        public int Hits { get; set; }
        public int HitsMax { get; set; }
        public int Stamina { get; set; }
        public int StaminaMax { get; set; }
        public int Mana { get; set; }
        public int ManaMax { get; set; }

        // Primary attributes & locks.
        public int Strength { get; set; }
        public StatLockState StrLock { get; set; }
        public int Dexterity { get; set; }
        public StatLockState DexLock { get; set; }
        public int Intelligence { get; set; }
        public StatLockState IntLock { get; set; }
        public int StatsCap { get; set; }

        // Resistances (0 when classic shard omits max values).
        public int PhysicalResistance { get; set; }
        public int MaxPhysicalResistance { get; set; }
        public int FireResistance { get; set; }
        public int MaxFireResistance { get; set; }
        public int ColdResistance { get; set; }
        public int MaxColdResistance { get; set; }
        public int PoisonResistance { get; set; }
        public int MaxPoisonResistance { get; set; }
        public int EnergyResistance { get; set; }
        public int MaxEnergyResistance { get; set; }

        // Combat, cargo & resources.
        public int DamageMin { get; set; }
        public int DamageMax { get; set; }
        public int Weight { get; set; }
        public int WeightMax { get; set; }
        public long Gold { get; set; }
        public int Luck { get; set; }
        public int Followers { get; set; }
        public int FollowersMax { get; set; }
        public long TithingPoints { get; set; }

        // Optional combat & casting bonuses (shown only when non-zero).
        public int HitChanceIncrease { get; set; }
        public int DefenseChanceIncrease { get; set; }
        public int MaxDefenseChanceIncrease { get; set; }
        public int DamageIncrease { get; set; }
        public int SwingSpeedIncrease { get; set; }
        public int LowerManaCost { get; set; }
        public int LowerReagentCost { get; set; }
        public int SpellDamageIncrease { get; set; }
        public int FasterCasting { get; set; }
        public int FasterCastRecovery { get; set; }

        // Backpack & hand state.
        public uint BackpackSerial { get; set; }
        public uint Held { get; set; }
        public string HeldName { get; set; } = "";
        public bool HeldWearable { get; set; }
        public EquipLayer HeldLayer { get; set; }

        // Selection & collections.
        public EquipLayer SelectedLayer { get; set; } = EquipLayer.OneHanded;
        public Dictionary<EquipLayer, EquipItem> Equipped { get; } = new();
        public List<CharacterBuff> Buffs { get; } = new();

        public int StatTotal => Strength + Dexterity + Intelligence;
        public bool Overweight => WeightMax > 0 && Weight > WeightMax;

        public void Reset()
        {
            Name = "";
            Title = "";
            IsFemale = false;
            InWarMode = false;
            Hits = HitsMax = Stamina = StaminaMax = Mana = ManaMax = 0;
            Strength = Dexterity = Intelligence = StatsCap = 0;
            StrLock = DexLock = IntLock = StatLockState.Up;
            PhysicalResistance = MaxPhysicalResistance = 0;
            FireResistance = MaxFireResistance = 0;
            ColdResistance = MaxColdResistance = 0;
            PoisonResistance = MaxPoisonResistance = 0;
            EnergyResistance = MaxEnergyResistance = 0;
            DamageMin = DamageMax = Weight = WeightMax = Luck = Followers = FollowersMax = 0;
            Gold = TithingPoints = 0;
            HitChanceIncrease = DefenseChanceIncrease = MaxDefenseChanceIncrease = 0;
            DamageIncrease = SwingSpeedIncrease = LowerManaCost = LowerReagentCost = 0;
            SpellDamageIncrease = FasterCasting = FasterCastRecovery = 0;
            BackpackSerial = 0;
            Held = 0;
            HeldName = "";
            HeldWearable = false;
            HeldLayer = EquipLayer.Invalid;
            Equipped.Clear();
            Buffs.Clear();
        }

        public static EquipLayer ParseLayer(byte raw)
        {
            var layer = (EquipLayer) raw;
            return KnownLayers.Contains(layer) ? layer : EquipLayer.Invalid;
        }

        public static StatLockState NextLock(StatLockState current) => current switch
        {
            StatLockState.Up => StatLockState.Down,
            StatLockState.Down => StatLockState.Locked,
            _ => StatLockState.Up,
        };

        public static string LockLabel(StatLockState state) => state switch
        {
            StatLockState.Up => "+ Sobe",
            StatLockState.Down => "- Desce",
            _ => "= Parada",
        };

        public static string LockName(StatLockState state) => state switch
        {
            StatLockState.Up => "sobe",
            StatLockState.Down => "desce",
            _ => "parada",
        };

        public static string LockTip(string statName, StatLockState current) =>
            $"{statName}: {LockName(current)}. Aperte para mudar para: {LockName(NextLock(current))}.";

        public StatLockState LockOf(StatKind stat) => stat switch
        {
            StatKind.Strength => StrLock,
            StatKind.Dexterity => DexLock,
            _ => IntLock,
        };

        public static string StatName(StatKind stat) => stat switch
        {
            StatKind.Strength => "Força",
            StatKind.Dexterity => "Destreza",
            _ => "Inteligência",
        };

        public static string LayerName(EquipLayer layer) => layer switch
        {
            EquipLayer.Helmet => "Cabeça",
            EquipLayer.Earrings => "Orelhas",
            EquipLayer.Necklace => "Pescoço",
            EquipLayer.Ring => "Anel",
            EquipLayer.Bracelet => "Pulseira",
            EquipLayer.Shirt => "Camisa",
            EquipLayer.Tunic => "Túnica",
            EquipLayer.Torso => "Peitoral",
            EquipLayer.Robe => "Manto",
            EquipLayer.Cloak => "Capa",
            EquipLayer.Arms => "Braços",
            EquipLayer.Gloves => "Luvas",
            EquipLayer.OneHanded => "Mão direita",
            EquipLayer.TwoHanded => "Mão esquerda",
            EquipLayer.Talisman => "Talismã",
            EquipLayer.Waist => "Cintura",
            EquipLayer.Skirt => "Saia",
            EquipLayer.Pants => "Calças",
            EquipLayer.Legs => "Pernas",
            EquipLayer.Shoes => "Calçado",
            EquipLayer.Backpack => "Mochila",
            _ => "Espaço",
        };

        public string NameText() => string.IsNullOrWhiteSpace(Name) ? "Sem nome" : Name.Trim();

        /// <summary>The title without the name before it, for it stands under the name.</summary>
        public string TitleText()
        {
            string title = Title?.Trim() ?? "", name = NameText();
            if (title.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                title = title[name.Length..].TrimStart(' ', ',', ':', '-', '—');
            return title;
        }

        /// <summary>What nothing is worn on, in one line.</summary>
        public string FreeText()
        {
            string free = string.Join(", ", Slots.Where(slot => !Equipped.ContainsKey(slot.Layer)).Select(slot => LayerName(slot.Layer).ToLowerInvariant()));
            return free.Length == 0 ? "" : char.ToUpperInvariant(free[0]) + free[1..] + ".";
        }

        /// <summary>Picks the first thing worn when nothing is worn any more where the player picked.</summary>
        public void Settle()
        {
            if (!Equipped.ContainsKey(SelectedLayer) && Slots.FirstOrDefault(slot => Equipped.ContainsKey(slot.Layer)) is { Layer: not EquipLayer.Invalid } worn)
                SelectedLayer = worn.Layer;
        }

        public string StatsCapText() => StatsCap > 0
            ? $"{Words.Number(StatTotal)} / {Words.Number(StatsCap)}"
            : Words.Number(StatTotal);

        public string WeightText() => WeightMax > 0
            ? $"{Words.Number(Weight)} / {Words.Number(WeightMax)} pedras"
            : $"{Words.Number(Weight)} pedras";

        public string DamageText() => DamageMin == 0 && DamageMax == 0
            ? "—"
            : DamageMin == DamageMax
                ? Words.Number(DamageMin)
                : $"{Words.Number(DamageMin)}–{Words.Number(DamageMax)}";

        public string FollowersText() => FollowersMax > 0
            ? $"{Followers} / {FollowersMax}"
            : $"{Followers}";

        public static string ResistText(int value, int max) => max > 0 ? $"{value}/{max}" : $"{value}";

        public string BonusLine()
        {
            var parts = new List<string>();
            if (HitChanceIncrease != 0) parts.Add($"Acerto {Signed(HitChanceIncrease)}%");
            if (DefenseChanceIncrease != 0 || MaxDefenseChanceIncrease != 0)
                parts.Add(MaxDefenseChanceIncrease > 0
                    ? $"Defesa {DefenseChanceIncrease}/{MaxDefenseChanceIncrease}%"
                    : $"Defesa {Signed(DefenseChanceIncrease)}%");
            if (DamageIncrease != 0) parts.Add($"Dano arma {Signed(DamageIncrease)}%");
            if (SwingSpeedIncrease != 0) parts.Add($"Vel. golpe {Signed(SwingSpeedIncrease)}%");
            if (SpellDamageIncrease != 0) parts.Add($"Dano mág. {Signed(SpellDamageIncrease)}%");
            if (LowerManaCost != 0) parts.Add($"Custo mana -{LowerManaCost}%");
            if (LowerReagentCost != 0) parts.Add($"Reagentes -{LowerReagentCost}%");
            if (FasterCasting != 0) parts.Add($"Conj. {Signed(FasterCasting)}");
            if (FasterCastRecovery != 0) parts.Add($"Recup. {Signed(FasterCastRecovery)}");
            return string.Join(" · ", parts);
        }

        private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString();

        public EquipItem? SelectedItem() =>
            Equipped.TryGetValue(SelectedLayer, out EquipItem item) ? item : null;

        public bool CanEquipLayer(EquipLayer layer) =>
            layer != EquipLayer.Invalid && layer != EquipLayer.Backpack && !Equipped.ContainsKey(layer);

        public bool CanWearHeld() =>
            Held != 0 && HeldWearable && HeldLayer != EquipLayer.Invalid && CanEquipLayer(HeldLayer);

        public string EquipBlockedReason()
        {
            if (Held == 0)
                return "";
            if (!HeldWearable || HeldLayer == EquipLayer.Invalid)
                return "Este item não pode ser vestido.";
            if (Equipped.ContainsKey(HeldLayer))
                return $"Espaço ocupado: tire o item de {LayerName(HeldLayer)} antes de vestir.";
            return "";
        }

        public string BuffCountText() => Buffs.Count == 0
            ? "Nenhum"
            : Words.Count(Buffs.Count, "ativo", "ativos");

        /// <summary>Formats a remaining duration in milliseconds, rounding up to the whole second begun.</summary>
        public static string FormatDuration(long remainingMs)
        {
            if (remainingMs < 0)
                return "";
            if (remainingMs == 0)
                return "0s";
            long totalSeconds = (remainingMs + 999) / 1000;
            if (totalSeconds < 60)
                return $"{totalSeconds}s";
            long minutes = totalSeconds / 60;
            long seconds = totalSeconds % 60;
            if (minutes < 60)
                return $"{minutes}:{seconds:00}";
            long hours = minutes / 60;
            long remMinutes = minutes % 60;
            return $"{hours}h {remMinutes:00}m";
        }

        /// <summary>Splits raw shard buff text into a clean single-line name and optional extra detail lines.</summary>
        public static (string Name, string Details) ParseBuffText(string raw, string fallback)
        {
            string cleaned = WebUtility.HtmlDecode(raw ?? "");
            cleaned = HtmlBreak.Replace(cleaned, "\n");
            cleaned = HtmlTag.Replace(cleaned, " ");
            cleaned = cleaned.Replace('\t', ' ').Replace("\r", "");

            string[] lines = cleaned.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => Spaces.Replace(line, " ").Trim())
                .Where(line => line.Length > 0)
                .ToArray();

            if (lines.Length == 0)
                return (string.IsNullOrWhiteSpace(fallback) ? "Efeito ativo" : fallback.Trim(), "");
            if (lines.Length == 1)
                return (lines[0], "");
            return (lines[0], string.Join("\n", lines.Skip(1)));
        }

        /// <summary>
        /// Sample data for <c>tools/dss_ui cards</c>: long accented names, mix of filled and empty slots,
        /// all three stat lock states, high numbers, optional combat bonuses and varied active buffs.
        /// </summary>
        public void Sample()
        {
            Reset();
            Name = "Aldric de Valença";
            Title = "Aldric de Valença, Guardião da Aurora Quebrada";
            IsFemale = false;
            InWarMode = true;

            Hits = 94;
            HitsMax = 120;
            Stamina = 78;
            StaminaMax = 100;
            Mana = 42;
            ManaMax = 80;

            Strength = 100;
            StrLock = StatLockState.Up;
            Dexterity = 80;
            DexLock = StatLockState.Down;
            Intelligence = 45;
            IntLock = StatLockState.Locked;
            StatsCap = 225;

            PhysicalResistance = 64;
            MaxPhysicalResistance = 70;
            FireResistance = 52;
            MaxFireResistance = 70;
            ColdResistance = 48;
            MaxColdResistance = 70;
            PoisonResistance = 60;
            MaxPoisonResistance = 70;
            EnergyResistance = 41;
            MaxEnergyResistance = 70;

            DamageMin = 15;
            DamageMax = 21;
            Weight = 385;
            WeightMax = 420;
            Gold = 1_234_567;
            Luck = 1_250;
            Followers = 2;
            FollowersMax = 5;
            TithingPoints = 45_600;

            HitChanceIncrease = 15;
            DefenseChanceIncrease = 10;
            MaxDefenseChanceIncrease = 45;
            DamageIncrease = 25;
            SwingSpeedIncrease = 10;
            SpellDamageIncrease = 12;
            LowerManaCost = 8;
            LowerReagentCost = 20;
            FasterCasting = 1;
            FasterCastRecovery = 2;

            BackpackSerial = 900;
            SelectedLayer = EquipLayer.OneHanded;

            // Nothing on some places, and no robe, which would hide the rest of the person.
            Equipped[EquipLayer.Helmet] = new EquipItem(EquipLayer.Helmet, new ItemLook(1001, 0x1412, 0x0000, false, 1, "Elmo de placas do guardião"), "Peso: 5 pedras\nDurabilidade: 78 / 85\nResistência física +8%");
            Equipped[EquipLayer.Earrings] = new EquipItem(EquipLayer.Earrings, new ItemLook(1002, 0x1087, 0x0035, false, 1, "Brincos de ouro"), "Peso: 1 pedra");
            Equipped[EquipLayer.Necklace] = new EquipItem(EquipLayer.Necklace, new ItemLook(1003, 0x1413, 0x0000, false, 1, "Gorgel de placas reforçado"), "Peso: 2 pedras\nResistência ao fogo +6%");
            Equipped[EquipLayer.Ring] = new EquipItem(EquipLayer.Ring, new ItemLook(1004, 0x108A, 0x0492, false, 1, "Anel da alvorada"), "Chance de acerto +10%\nRecuperação rápida +2");
            Equipped[EquipLayer.Bracelet] = new EquipItem(EquipLayer.Bracelet, new ItemLook(1005, 0x1086, 0x0492, false, 1, "Pulseira de prata antiga"), "Sorte +150\nCusto de mana -8%");
            Equipped[EquipLayer.Tunic] = new EquipItem(EquipLayer.Tunic, new ItemLook(1006, 0x1FA1, 0x0026, false, 1, "Túnica de lã carmesim"), "Peso: 2 pedras");
            Equipped[EquipLayer.Torso] = new EquipItem(EquipLayer.Torso, new ItemLook(1007, 0x1415, 0x0000, false, 1, "Peitoral de placas excepcional"), "Peso: 10 pedras\nDurabilidade: 92 / 100\nResistência física +15%");
            Equipped[EquipLayer.Cloak] = new EquipItem(EquipLayer.Cloak, new ItemLook(1009, 0x1515, 0x0026, false, 1, "Capa do viajante de Valença"), "Peso: 4 pedras");
            Equipped[EquipLayer.Arms] = new EquipItem(EquipLayer.Arms, new ItemLook(1010, 0x1410, 0x0000, false, 1, "Braçadeiras de placas"), "Peso: 5 pedras");
            Equipped[EquipLayer.Gloves] = new EquipItem(EquipLayer.Gloves, new ItemLook(1011, 0x1414, 0x0000, false, 1, "Manoplas de aço"), "Peso: 2 pedras");
            Equipped[EquipLayer.OneHanded] = new EquipItem(EquipLayer.OneHanded, new ItemLook(1012, 0x0F5E, 0x0000, false, 1, "Espada longa excepcional de aço temperado"), "Peso: 7 pedras\nDano: 15–21\nVelocidade de golpe +10%\nDurabilidade: 84 / 90\nAbençoada");
            Equipped[EquipLayer.TwoHanded] = new EquipItem(EquipLayer.TwoHanded, new ItemLook(1013, 0x1B76, 0x0000, false, 1, "Escudo pesado do baluarte"), "Peso: 8 pedras\nDefesa +10%");
            Equipped[EquipLayer.Waist] = new EquipItem(EquipLayer.Waist, new ItemLook(1014, 0x153B, 0x0026, false, 1, "Avental de couro"), "Peso: 2 pedras");
            Equipped[EquipLayer.Pants] = new EquipItem(EquipLayer.Pants, new ItemLook(1015, 0x1411, 0x0000, false, 1, "Grevas de placas"), "Peso: 7 pedras");
            Equipped[EquipLayer.Shoes] = new EquipItem(EquipLayer.Shoes, new ItemLook(1016, 0x170B, 0x0455, false, 1, "Botas reforçadas de couro"), "Peso: 3 pedras");

            Buffs.Add(new CharacterBuff(1058, 0x7545, "Bênção da aurora", "Força +11, Destreza +11 e Inteligência +11", 4_500_000));
            Buffs.Add(new CharacterBuff(1026, 0x7559, "Proteção arcana reforçada contra golpes pesados", "Conjuração mais lenta em troca de estabilidade", 275_000));
            Buffs.Add(new CharacterBuff(1010, 0x7543, "Visão noturna", "Permite enxergar no escuro", -1));
            Buffs.Add(new CharacterBuff(1011, 0x7564, "Meditação ativa", "Regeneração acelerada de mana", 11_400));
            Buffs.Add(new CharacterBuff(1038, 0x7555, "Envenenamento leve", "Dano periódico até usar antídoto", 38_000));
            Buffs.Add(new CharacterBuff(1062, 0x7547, "Reflexo mágico", "Devolve o próximo feitiço direcionado", 640_000));
        }
    }
}
