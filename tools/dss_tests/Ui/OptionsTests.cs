// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Keys;
using GUO.Dss.Text;
using GUO.Dss.Ui;

namespace DssTests.Ui;

/// <summary>The options and keys page's model: live search, clamping, Portuguese formatting, and key rebinding.</summary>
internal static class OptionsTests
{
    public static void Run(Action<bool, string> check)
    {
        var model = new OptionsModel();

        // Definitions cover all three groups and every enum value once.
        OptionId[] defined = OptionsModel.Definitions.Select(d => d.Id).ToArray();
        check(defined.Distinct().Count() == defined.Length
            && Enum.GetValues<OptionId>().All(id => defined.Contains(id)),
            "every OptionId is defined exactly once");
        check(OptionsModel.Definitions.All(d => !string.IsNullOrWhiteSpace(d.Name) && !string.IsNullOrWhiteSpace(d.Description)),
            "every option has a name and a description");
        check(OptionsModel.GroupName(OptionGroup.Display) == "Tela e fonte"
            && OptionsModel.GroupName(OptionGroup.Audio) == "Áudio"
            && OptionsModel.GroupName(OptionGroup.Gameplay) == "Jogo",
            "group names are in Portuguese");
        check(OptionsModel.TabName(OptionsTab.General) == "Geral"
            && OptionsModel.TabName(OptionsTab.Keys) == "Teclas",
            "tab names are in Portuguese");

        // Clamping and formatting.
        model.SetInt(OptionId.UiScale, 999);
        check(model.GetInt(OptionId.UiScale) == OptionsModel.MaxUiScale, "UI scale clamps at upper bound");
        model.SetInt(OptionId.UiScale, 10);
        check(model.GetInt(OptionId.UiScale) == OptionsModel.MinUiScale, "UI scale clamps at lower bound");
        model.SetInt(OptionId.UiScale, 125);
        check(model.FormatValue(OptionsModel.Def(OptionId.UiScale)) == "125%", "UI scale formats as percentage");

        model.SetInt(OptionId.Fps, 1);
        check(model.GetInt(OptionId.Fps) == OptionsModel.MinFps, "FPS clamps at minimum");
        model.SetInt(OptionId.Fps, 500);
        check(model.GetInt(OptionId.Fps) == OptionsModel.MaxFps, "FPS clamps at maximum");
        model.SetInt(OptionId.SoundVolume, -5);
        check(model.GetInt(OptionId.SoundVolume) == 0, "sound volume clamps at 0");
        model.SetInt(OptionId.MusicVolume, 150);
        check(model.GetInt(OptionId.MusicVolume) == 100, "music volume clamps at 100");

        // Speech and the chat each have three sizes, told by name.
        model.SetInt(OptionId.SpeechSize, 9);
        model.SetInt(OptionId.ChatSize, -1);
        check(model.FormatValue(OptionsModel.Def(OptionId.SpeechSize)) == "Grande"
            && model.FormatValue(OptionsModel.Def(OptionId.ChatSize)) == "Pequeno",
            "the sizes of speech and chat clamp and are told by name");
        int[] sizes = { TextSize.Small, TextSize.Medium, TextSize.Large };
        check(sizes.Select(TextSize.Speech).SequenceEqual(sizes.Select(TextSize.Speech).Order())
            && sizes.Select(TextSize.Chat).SequenceEqual(sizes.Select(TextSize.Chat).Order())
            && sizes.Select(TextSize.Page).Distinct().Count() == 3
            && TextSize.Known(7) == TextSize.Large && TextSize.Speech(-3) == TextSize.Speech(TextSize.Small),
            "a larger size is larger, and one nobody knows is the nearest");

        model.FontModeText = "Clássica (arquivos do jogo)";
        check(model.FormatValue(OptionsModel.Def(OptionId.Font)) == "Clássica (arquivos do jogo)",
            "font row shows the active mode");

        // Reduced motion option is one toggle under Display and searchable in Portuguese (#99).
        OptionDef reduceMotion = OptionsModel.Def(OptionId.ReduceMotion);
        check(reduceMotion.Group == OptionGroup.Display && reduceMotion.Kind == OptionKind.Toggle,
            "reduced motion is a toggle in the Display group");
        model.Search = "movimento";
        check(model.MatchingOptions().Any(d => d.Id == OptionId.ReduceMotion),
            "search finds reduced motion option in Portuguese");

        // Live search spans options (name, description, group) and keybindings (name, group, keycap).
        model.Search = "musica";
        IReadOnlyList<OptionDef> musicOpts = model.MatchingOptions();
        check(musicOpts.Any(d => d.Id == OptionId.EnableMusic)
            && musicOpts.Any(d => d.Id == OptionId.MusicVolume)
            && musicOpts.Any(d => d.Id == OptionId.EnableCombatMusic)
            && musicOpts.Any(d => d.Id == OptionId.LoginMusic),
            "accent-insensitive search finds music options");
        check(model.SummaryText(2, 1) == "2 opções · 1 tecla"
            && model.SummaryText(1, 0) == "1 opção · 0 teclas",
            "search summary uses Portuguese singular and plural");

        model.Search = "atacar";
        check(model.MatchingOptions().Count == 0
            && model.MatchingKeys().Select(e => e.Action).SequenceEqual(new[] { KeyAction.Attack }),
            "search finds keybindings by Portuguese action name");

        model.Search = "espaco";
        check(model.MatchingKeys().Any(e => e.Action == KeyAction.Windows),
            "search finds keybindings by displayed key cap without accents");

        model.Search = "inexistente";
        check(model.MatchingOptions().Count == 0 && model.MatchingKeys().Count == 0,
            "unmatched search returns empty for both options and keys");
        model.Search = "";
        check(model.MatchingOptions().Count == model.AvailableOptions().Count
            && model.MatchingKeys().Count == KeyMap.Defaults.Length
            && model.SummaryText(0, 0) == "",
            "clearing search restores all available options and keybindings");

        // UOHD options stay hidden when WorldView is off and appear in Portuguese when enabled (#116).
        check(OptionsModel.GroupName(OptionGroup.Uohd) == "Mundo 3D (UOHD)",
            "UOHD group name is in Portuguese");
        check(!model.UohdAvailable && model.MatchingOptions().All(d => d.Group != OptionGroup.Uohd),
            "UOHD options are hidden by default");
        model.Search = "uohd";
        check(model.MatchingOptions().Count == 0, "searching uohd returns nothing when disabled");
        model.UohdAvailable = true;
        model.Search = "";
        check(model.MatchingOptions().Count == OptionsModel.Definitions.Length
            && model.MatchingOptions().Any(d => d.Group == OptionGroup.Uohd),
            "UOHD options appear when enabled");
        model.Search = "teto";
        check(model.MatchingOptions().Any(d => d.Id == OptionId.RoomAwareRoofPeeling),
            "accent-insensitive Portuguese search finds UOHD options");
        model.Search = "";
        model.UohdAvailable = false;

        // Key rebind state machine: start, cancel, accept, refuse, restore.
        check(model.PendingKey == KeyAction.None && !model.CancelRebind(),
            "cancel does nothing when no rebind is pending");

        model.StartRebind(KeyAction.Attack);
        check(model.PendingKey == KeyAction.Attack
            && model.FeedbackKind == KeyFeedbackKind.Pending
            && model.Feedback.Contains("aperte a tecla nova")
            && model.KeyCapText(KeyAction.Attack) == "...",
            "starting a rebind prompts the player and shows ellipsis on the keycap");

        check(model.CancelRebind()
            && model.PendingKey == KeyAction.None
            && model.Feedback == "Nada mudou."
            && model.FeedbackKind == KeyFeedbackKind.Info,
            "cancelling a pending rebind reports nothing changed");

        // Accept a valid rebind.
        model.StartRebind(KeyAction.Attack);
        bool ok = model.Keys.Give(KeyAction.Attack, "Z");
        model.FinishRebind(KeyAction.Attack, "Z", ok);
        check(ok
            && model.PendingKey == KeyAction.None
            && model.FeedbackKind == KeyFeedbackKind.Success
            && model.Feedback == "Atacar: Z."
            && model.KeyCapText(KeyAction.Attack) == "Z",
            "accepted rebind updates keycap and shows success message");

        // Refuse stealing the only key of a required action.
        model.StartRebind(KeyAction.Attack);
        bool refused = model.Keys.Give(KeyAction.Attack, "Escape");
        model.FinishRebind(KeyAction.Attack, "Escape", refused);
        check(!refused
            && model.PendingKey == KeyAction.None
            && model.FeedbackKind == KeyFeedbackKind.Refused
            && model.Feedback.Contains("única tecla de outra ação"),
            "refused rebind warns that the key belongs solely to another action");

        // Unbound action displays an em-dash after its key is moved elsewhere.
        model.Keys.Give(KeyAction.Attack, "E");
        check(model.KeyCapText(KeyAction.Interact) == "—",
            "an action left with no key shows an em-dash");

        // Restore clears pending and reports success.
        model.StartRebind(KeyAction.Talk);
        model.Keys = new KeyMap();
        model.MarkKeysRestored();
        check(model.PendingKey == KeyAction.None
            && model.FeedbackKind == KeyFeedbackKind.Success
            && model.Feedback == "As teclas voltaram a ser as do começo."
            && model.KeyCapText(KeyAction.Attack) == "Q",
            "restoring keys resets bindings and feedback");

        // ClearPending drops pending silently without overwriting feedback.
        string prev = model.Feedback;
        model.StartRebind(KeyAction.Map);
        model.ClearPending();
        check(model.PendingKey == KeyAction.None && model.Feedback.Contains("aperte a tecla nova") && prev.Length > 0,
            "ClearPending clears state silently on panel close");

        // Sample data populates realistic options and customized keys.
        model.Sample();
        check(model.GetInt(OptionId.UiScale) == 125
            && model.GetInt(OptionId.SoundVolume) == 80
            && model.GetInt(OptionId.MusicVolume) == 65
            && model.GetBool(OptionId.AlwaysRun)
            && model.KeyCapText(KeyAction.Attack) == "Z",
            "sample data sets realistic display, audio, gameplay and key values");
    }
}
