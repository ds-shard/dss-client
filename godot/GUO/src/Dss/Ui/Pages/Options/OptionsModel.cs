// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GUO.Dss.Keys;
using GUO.Dss.Text;
using GUO.Dss.Ui.Kit;

namespace GUO.Dss.Ui
{
    /// <summary>Sub-tabs of the Options page.</summary>
    internal enum OptionsTab
    {
        General,
        Keys,
    }

    /// <summary>Visual section for a curated option on the General tab.</summary>
    internal enum OptionGroup
    {
        Display,
        Audio,
        Gameplay,
        Uohd,
    }

    /// <summary>Control style for an option entry.</summary>
    internal enum OptionKind
    {
        Toggle,
        Slider,
        ReadOnly,
    }

    /// <summary>
    /// Curated options that genuinely take effect in GUO. Every entry maps directly to a live
    /// <c>Profile</c>, <c>Settings.GlobalSettings</c>, or startup <c>PlayerFont</c> value.
    /// </summary>
    internal enum OptionId
    {
        UiScale,
        Font,
        SpeechSize,
        ChatSize,
        Fps,
        ReduceFpsWhenInactive,
        ReduceMotion,
        EnableSound,
        SoundVolume,
        EnableMusic,
        MusicVolume,
        EnableFootstepsSound,
        EnableCombatMusic,
        ReproduceSoundsInBackground,
        LoginMusic,
        AlwaysRun,
        AutoOpenDoors,
        AutoOpenCorpses,
        UseTooltip,
        ShowSkillsChangedMessage,
        ShowStatsChangedMessage,
        HoldShiftToSplitStack,
        HoldShiftForContext,
        EnableBlackWhiteEffect,
        SaveJournalToFile,
        ShowOpponentFrame,
        ShowEffectsHud,
        UohdSubTileMovement,
        UohdRelativeArrows,
        UohdWorldModels,
        UohdProps,
        UohdMobileModels,
        UohdLighting,
        RoomAwareRoofPeeling,
        UohdFollowHeading,
    }

    /// <summary>Tone of the feedback message shown for keybinding changes.</summary>
    internal enum KeyFeedbackKind
    {
        Info,
        Pending,
        Success,
        Refused,
    }

    /// <summary>Metadata for a single option row.</summary>
    internal readonly record struct OptionDef(
        OptionId Id,
        OptionGroup Group,
        OptionKind Kind,
        string Name,
        string Description,
        int Min = 0,
        int Max = 100,
        int Step = 1,
        int ButtonStep = 10,
        string Suffix = "",
        string[] Steps = null);

    /// <summary>
    /// What the options and keys page shows and decides, without Godot or the world, so
    /// <c>tools/dss_tests</c> can check it: live search across options and keybindings, value clamping,
    /// Portuguese formatting, and the key rebind state machine.
    /// </summary>
    internal sealed class OptionsModel
    {
        public const int MinUiScale = 50, MaxUiScale = 200;
        public const int MinFps = 12, MaxFps = 250;

        public const string DefaultKeyFeedback = "Clique em uma tecla ou pressione Enter para trocá-la.";

        public static readonly OptionDef[] Definitions =
        {
            // Tela e fonte
            new(OptionId.UiScale, OptionGroup.Display, OptionKind.Slider,
                "Escala da interface",
                "Tamanho dos elementos da tela em porcentagem.",
                MinUiScale, MaxUiScale, Step: 5, ButtonStep: 25, Suffix: "%"),
            new(OptionId.Font, OptionGroup.Display, OptionKind.ReadOnly,
                "Fonte do texto",
                "Fonte usada nas janelas do jogo (pode ser escolhida nas opções de inicialização)."),
            new(OptionId.SpeechSize, OptionGroup.Display, OptionKind.Slider,
                "Tamanho das falas",
                "Letras do que se diz sobre as cabeças. Vale para a próxima fala.",
                TextSize.Small, TextSize.Large, ButtonStep: 1, Steps: TextSize.Called),
            new(OptionId.ChatSize, OptionGroup.Display, OptionKind.Slider,
                "Tamanho do chat",
                "Letras das mensagens no canto da tela e no Diário.",
                TextSize.Small, TextSize.Large, ButtonStep: 1, Steps: TextSize.Called),
            new(OptionId.Fps, OptionGroup.Display, OptionKind.Slider,
                "Limite de FPS",
                "Taxa máxima de quadros desenhados por segundo.",
                MinFps, MaxFps, Step: 1, ButtonStep: 15),
            new(OptionId.ReduceFpsWhenInactive, OptionGroup.Display, OptionKind.Toggle,
                "Reduzir FPS em segundo plano",
                "Diminui o consumo do computador quando a janela do jogo não está em foco."),
            new(OptionId.ReduceMotion, OptionGroup.Display, OptionKind.Toggle,
                "Reduzir movimento",
                "Desliga deslizes e esmaecimentos nas janelas e na barra de comandos."),

            // Áudio
            new(OptionId.EnableSound, OptionGroup.Audio, OptionKind.Toggle,
                "Sons",
                "Liga ou desliga os efeitos sonoros do jogo."),
            new(OptionId.SoundVolume, OptionGroup.Audio, OptionKind.Slider,
                "Volume dos sons",
                "Intensidade dos efeitos sonoros e golpes.",
                0, 100, Step: 1, ButtonStep: 10, Suffix: "%"),
            new(OptionId.EnableMusic, OptionGroup.Audio, OptionKind.Toggle,
                "Música",
                "Liga ou desliga a música de fundo do jogo."),
            new(OptionId.MusicVolume, OptionGroup.Audio, OptionKind.Slider,
                "Volume da música",
                "Intensidade da música de fundo durante a partida.",
                0, 100, Step: 1, ButtonStep: 10, Suffix: "%"),
            new(OptionId.EnableFootstepsSound, OptionGroup.Audio, OptionKind.Toggle,
                "Passos",
                "Toca o som dos passos ao caminhar pelo mapa."),
            new(OptionId.EnableCombatMusic, OptionGroup.Audio, OptionKind.Toggle,
                "Música de combate",
                "Troca a trilha sonora enquanto estiver em modo de combate."),
            new(OptionId.ReproduceSoundsInBackground, OptionGroup.Audio, OptionKind.Toggle,
                "Áudio em segundo plano",
                "Continua tocando sons e música mesmo com a janela sem foco."),
            new(OptionId.LoginMusic, OptionGroup.Audio, OptionKind.Toggle,
                "Música na tela inicial",
                "Toca a música tema antes de entrar no mundo."),

            // Jogo
            new(OptionId.AlwaysRun, OptionGroup.Gameplay, OptionKind.Toggle,
                "Correr sempre",
                "Corre sem segurar Shift; segurando Shift, você anda devagar."),
            new(OptionId.AutoOpenDoors, OptionGroup.Gameplay, OptionKind.Toggle,
                "Abrir portas automaticamente",
                "Abre portas fechadas ao caminhar até elas."),
            new(OptionId.AutoOpenCorpses, OptionGroup.Gameplay, OptionKind.Toggle,
                "Abrir corpos automaticamente",
                "Abre corpos próximos ao se aproximar para facilitar o saque."),
            new(OptionId.UseTooltip, OptionGroup.Gameplay, OptionKind.Toggle,
                "Dicas ao passar o mouse",
                "Mostra informações de itens e criaturas ao parar o ponteiro sobre eles."),
            new(OptionId.ShowSkillsChangedMessage, OptionGroup.Gameplay, OptionKind.Toggle,
                "Mensagens de mudança de skill",
                "Registra no diário quando uma skill sobe ou cai."),
            new(OptionId.ShowStatsChangedMessage, OptionGroup.Gameplay, OptionKind.Toggle,
                "Mensagens de atributos",
                "Registra no diário quando Força, Destreza ou Inteligência mudam."),
            new(OptionId.HoldShiftToSplitStack, OptionGroup.Gameplay, OptionKind.Toggle,
                "Segurar Shift para dividir pilhas",
                "Pede confirmação da quantidade apenas ao arrastar uma pilha com Shift pressionado."),
            new(OptionId.HoldShiftForContext, OptionGroup.Gameplay, OptionKind.Toggle,
                "Segurar Shift para menu de contexto",
                "Exige Shift ao clicar em personagens para abrir o menu de ações."),
            new(OptionId.EnableBlackWhiteEffect, OptionGroup.Gameplay, OptionKind.Toggle,
                "Mundo preto e branco ao morrer",
                "Aplica filtro cinza enquanto o personagem estiver morto."),
            new(OptionId.SaveJournalToFile, OptionGroup.Gameplay, OptionKind.Toggle,
                "Salvar diário em arquivo",
                "Grava o histórico do diário em um arquivo local no computador."),
            new(OptionId.ShowOpponentFrame, OptionGroup.Gameplay, OptionKind.Toggle,
                "Quadro do oponente",
                "Mostra o nome, a reputação e a barra de vida de quem você está enfrentando."),
            new(OptionId.ShowEffectsHud, OptionGroup.Gameplay, OptionKind.Toggle,
                "Efeitos ativos no HUD",
                "Mostra veneno, paralisia e peso no canto superior direito quando algo afeta o personagem."),

            // Mundo 3D (UOHD) — exibidas somente quando GUO_UOHD_WORLD está ativo
            new(OptionId.UohdSubTileMovement, OptionGroup.Uohd, OptionKind.Toggle,
                "Movimento suave (sub-tile)",
                "Usa movimento contínuo dentro do tile quando o servidor UOHD permitir."),
            new(OptionId.UohdRelativeArrows, OptionGroup.Uohd, OptionKind.Toggle,
                "Setas relativas à câmera",
                "Faz as teclas de direção acompanharem a rotação atual da câmera 3D."),
            new(OptionId.UohdWorldModels, OptionGroup.Uohd, OptionKind.Toggle,
                "Modelos 3D do mundo",
                "Desenha terreno e estruturas com modelos 3D do modo UOHD."),
            new(OptionId.UohdProps, OptionGroup.Uohd, OptionKind.Toggle,
                "Objetos 3D",
                "Exibe adereços e objetos de cenário em 3D no modo UOHD."),
            new(OptionId.UohdMobileModels, OptionGroup.Uohd, OptionKind.Toggle,
                "Personagens e criaturas 3D",
                "Usa modelos 3D para personagens e criaturas quando disponíveis."),
            new(OptionId.UohdLighting, OptionGroup.Uohd, OptionKind.Toggle,
                "Iluminação 3D",
                "Ativa a iluminação dinâmica do renderizador 3D UOHD."),
            new(OptionId.RoomAwareRoofPeeling, OptionGroup.Uohd, OptionKind.Toggle,
                "Recorte de teto por cômodo",
                "Esconde apenas o teto do cômodo em que o personagem está."),
            new(OptionId.UohdFollowHeading, OptionGroup.Uohd, OptionKind.Toggle,
                "Câmera acompanha direção",
                "Gira a câmera 3D suavemente para acompanhar o rumo do personagem."),
        };

        public static readonly (string What, string Key)[] FixedKeys =
        {
            ("Escolher", "Setas"),
            ("Clicar ou usar", "Enter"),
            ("Rolar", "PgUp PgDn"),
            ("Correr", "Shift"),
        };

        private static readonly Dictionary<OptionId, OptionDef> ById = Definitions.ToDictionary(d => d.Id);

        private readonly Dictionary<OptionId, bool> _bools = new();
        private readonly Dictionary<OptionId, int> _ints = new();

        public OptionsTab Tab { get; set; } = OptionsTab.General;
        public string Search { get; set; } = "";
        public bool Searching => !string.IsNullOrWhiteSpace(Search);

        public string FontModeText { get; set; } = "Fonte do servidor (padrão)";
        public bool UohdAvailable { get; set; }

        public KeyMap Keys { get; set; } = new();
        public KeyAction PendingKey { get; private set; } = KeyAction.None;
        public string Feedback { get; set; } = DefaultKeyFeedback;
        public KeyFeedbackKind FeedbackKind { get; set; } = KeyFeedbackKind.Info;

        public static OptionDef Def(OptionId id) => ById[id];

        public static string GroupName(OptionGroup group) => group switch
        {
            OptionGroup.Display => "Tela e fonte",
            OptionGroup.Audio => "Áudio",
            OptionGroup.Gameplay => "Jogo",
            OptionGroup.Uohd => "Mundo 3D (UOHD)",
            _ => "",
        };

        public static string TabName(OptionsTab tab) => tab switch
        {
            OptionsTab.Keys => "Teclas",
            _ => "Geral",
        };

        public bool GetBool(OptionId id) => _bools.TryGetValue(id, out bool value) && value;

        public void SetBool(OptionId id, bool value) => _bools[id] = value;

        public int GetInt(OptionId id)
        {
            OptionDef def = ById[id];
            return _ints.TryGetValue(id, out int value) ? Math.Clamp(value, def.Min, def.Max) : def.Min;
        }

        public void SetInt(OptionId id, int value)
        {
            OptionDef def = ById[id];
            _ints[id] = Math.Clamp(value, def.Min, def.Max);
        }

        public string FormatValue(OptionDef def) => def.Kind switch
        {
            OptionKind.Slider when def.Steps != null => def.Steps[GetInt(def.Id) - def.Min],
            OptionKind.Slider => $"{GetInt(def.Id)}{def.Suffix}",
            OptionKind.ReadOnly when def.Id == OptionId.Font => FontModeText,
            _ => "",
        };

        /// <summary>Options currently exposed on this client (UOHD controls stay hidden unless enabled).</summary>
        public IReadOnlyList<OptionDef> AvailableOptions() =>
            UohdAvailable ? Definitions : Definitions.Where(d => d.Group != OptionGroup.Uohd).ToList();

        /// <summary>Options matching the current search text (accent- and case-insensitive).</summary>
        public IReadOnlyList<OptionDef> MatchingOptions()
        {
            IReadOnlyList<OptionDef> available = AvailableOptions();
            if (!Searching)
                return available;
            var matched = new List<OptionDef>();
            foreach (OptionDef def in available)
            {
                string haystack = def.Id == OptionId.Font
                    ? $"{GroupName(def.Group)} {def.Name} {def.Description} {FontModeText}"
                    : $"{GroupName(def.Group)} {def.Name} {def.Description}";
                if (Words.Has(haystack, Search))
                    matched.Add(def);
            }
            return matched;
        }

        /// <summary>Keybindings matching the current search text (accent- and case-insensitive).</summary>
        public IReadOnlyList<KeyMap.Entry> MatchingKeys()
        {
            if (!Searching)
                return KeyMap.Defaults;
            var matched = new List<KeyMap.Entry>();
            foreach (KeyMap.Entry entry in KeyMap.Defaults)
            {
                string assigned = string.Join(' ', Keys.KeysOf(entry.Action).Select(KeyMap.Shown));
                if (Words.Has($"{entry.Group} {entry.Name} {assigned}", Search))
                    matched.Add(entry);
            }
            return matched;
        }

        public string SummaryText(int optionsCount, int keysCount)
        {
            if (!Searching)
                return "";
            return $"{Words.Count(optionsCount, "opção", "opções")} · {Words.Count(keysCount, "tecla", "teclas")}";
        }

        // --- key rebind state machine --------------------------------------------------------------------

        public void StartRebind(KeyAction action)
        {
            if (action == KeyAction.None)
                return;
            PendingKey = action;
            string name = NameOf(action);
            Feedback = $"{name}: aperte a tecla nova, ou Esc para deixar como está.";
            FeedbackKind = KeyFeedbackKind.Pending;
        }

        /// <summary>Cancels a pending rebind, reporting that nothing changed.</summary>
        public bool CancelRebind()
        {
            if (PendingKey == KeyAction.None)
                return false;
            PendingKey = KeyAction.None;
            Feedback = "Nada mudou.";
            FeedbackKind = KeyFeedbackKind.Info;
            return true;
        }

        /// <summary>Clears any pending rebind without changing feedback (used when closing the panel).</summary>
        public void ClearPending()
        {
            PendingKey = KeyAction.None;
        }

        /// <summary>Records the result of applying a pressed key to an action.</summary>
        public void FinishRebind(KeyAction action, string given, bool accepted)
        {
            PendingKey = KeyAction.None;
            string name = NameOf(action);
            string shown = KeyMap.Shown(given);
            if (accepted)
            {
                Feedback = $"{name}: {shown}.";
                FeedbackKind = KeyFeedbackKind.Success;
            }
            else
            {
                Feedback = $"{shown} é a única tecla de outra ação, e não pode sair dela.";
                FeedbackKind = KeyFeedbackKind.Refused;
            }
        }

        public void MarkKeysRestored()
        {
            PendingKey = KeyAction.None;
            Feedback = "As teclas voltaram a ser as do começo.";
            FeedbackKind = KeyFeedbackKind.Success;
        }

        public string KeyCapText(KeyAction action)
        {
            if (action == PendingKey)
                return "...";
            IReadOnlyList<string> keys = Keys.KeysOf(action);
            return keys.Count == 0 ? "—" : string.Join(" ", keys.Take(2).Select(KeyMap.Shown));
        }

        private static string NameOf(KeyAction action) =>
            KeyMap.Defaults.FirstOrDefault(e => e.Action == action).Name ?? action.ToString();

        /// <summary>
        /// Sample data for <c>tools/dss_ui cards</c>: realistic values across display, audio and
        /// gameplay, a customized keybind, and a clear status message.
        /// </summary>
        public void Sample()
        {
            SetInt(OptionId.UiScale, 125);
            SetInt(OptionId.SpeechSize, TextSize.Medium);
            SetInt(OptionId.ChatSize, TextSize.Large);
            SetInt(OptionId.Fps, 60);
            SetBool(OptionId.ReduceFpsWhenInactive, true);
            FontModeText = "Fonte do servidor (padrão)";

            SetBool(OptionId.EnableSound, true);
            SetInt(OptionId.SoundVolume, 80);
            SetBool(OptionId.EnableMusic, true);
            SetInt(OptionId.MusicVolume, 65);
            SetBool(OptionId.EnableFootstepsSound, true);
            SetBool(OptionId.EnableCombatMusic, false);
            SetBool(OptionId.ReproduceSoundsInBackground, false);
            SetBool(OptionId.LoginMusic, true);

            SetBool(OptionId.AlwaysRun, true);
            SetBool(OptionId.AutoOpenDoors, true);
            SetBool(OptionId.AutoOpenCorpses, false);
            SetBool(OptionId.UseTooltip, true);
            SetBool(OptionId.ShowSkillsChangedMessage, true);
            SetBool(OptionId.ShowStatsChangedMessage, true);
            SetBool(OptionId.HoldShiftToSplitStack, false);
            SetBool(OptionId.HoldShiftForContext, false);
            SetBool(OptionId.EnableBlackWhiteEffect, true);
            SetBool(OptionId.SaveJournalToFile, true);
            SetBool(OptionId.ShowOpponentFrame, true);
            SetBool(OptionId.ShowEffectsHud, true);
            SetBool(OptionId.UohdSubTileMovement, true);
            SetBool(OptionId.UohdRelativeArrows, true);
            SetBool(OptionId.UohdWorldModels, true);
            SetBool(OptionId.UohdProps, true);
            SetBool(OptionId.UohdMobileModels, true);
            SetBool(OptionId.UohdLighting, true);
            SetBool(OptionId.RoomAwareRoofPeeling, false);
            SetBool(OptionId.UohdFollowHeading, false);

            Keys = new KeyMap();
            Keys.Give(KeyAction.Attack, "Z");
        }
    }
}
