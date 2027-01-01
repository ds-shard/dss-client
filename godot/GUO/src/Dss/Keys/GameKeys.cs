// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.Data;
using GUO.Game.GameObjects;
using GUO.Game.Managers;
using GUO.Game.UI.Gumps;
using GUO.Input;
using GUO.Input.Touch;
using GUO.Network;
using GUO.Dss.Focus;
using GUO.Dss.Hud;
using GUO.Dss.ShardUi;
using GUO.Dss.Ui;
using GUO.Utility.Logging;

namespace GUO.Dss.Keys
{
    /// <summary>
    /// The game on the keyboard. The chat line is shut until the player opens it (Y or Enter), so every
    /// letter is free to do something: walk, act on what is near, open and close windows
    /// (<see cref="KeyMap"/>). On unless the player says no: <c>--no-keys</c> after <c>--</c>, or
    /// <c>DSS_KEYS=0</c>.
    /// </summary>
    /// <remarks>
    /// It stands before the game's own input. A key with Ctrl or Alt is the game's, and so is one the
    /// player made a macro of. While someone types, only Escape is taken.
    /// </remarks>
    internal sealed partial class GameKeys : Node
    {
        private const string FileName = "teclas.json";

        private static GameKeys _current;

        /// <summary>The keys as they stand, with the player's own.</summary>
        public static KeyMap Map { get; private set; } = new();

        /// <summary>The walking keys that are down, by the arrow each stands for.</summary>
        private static readonly Dictionary<Key, Key> Walking = new();

        private SystemChatControl _chat;

        public static void Attach(Node parent)
        {
            string environment = System.Environment.GetEnvironmentVariable("DSS_KEYS");
            if (PlayerOption.Read(OS.GetCmdlineUserArgs(), "keys", environment, byDefault: !TouchInput.Enabled))
                parent.AddChild(new GameKeys { Name = "DssKeys" });
        }

        public static bool On => _current != null;

        /// <summary>
        /// Whether a step asked by key is run: what the player set in the options, and the other of the
        /// two while Shift is down.
        /// </summary>
        public static bool Runs(bool always) => On ? always != Keyboard.Shift : always;

        public override void _Ready() => _current = this;

        public override void _ExitTree()
        {
            if (_current == this)
                _current = null;
        }

        /// <summary>The release of a key is never told to a window that lost the focus.</summary>
        public override void _Notification(int what)
        {
            if (what == NotificationApplicationFocusOut)
                Halt();
        }

        private static World World => GUO.Client.Game?.UO?.World;

        public override void _Process(double delta)
        {
            SystemChatControl chat = World is { InGame: true } ? UIManager.SystemChat : null;
            if (chat != _chat)
            {
                _chat = chat;
                if (chat != null)
                    Enter(chat);
                else
                    Out();
            }
            if (chat == null)
                return;

            // The shard asks for words: the line opens by itself, on the question.
            if (chat.Mode == ChatMode.Prompt && !chat.IsActive)
            {
                Talk();
                chat.Mode = ChatMode.Prompt;
            }
            WindowKeys.Update();
        }

        /// <summary>A character came into the world: its keys as the player left them, and the line shut.</summary>
        private static void Enter(SystemChatControl chat)
        {
            Map = KeyMap.Read(ReadFile());
            // The client's own way to have the line shut: Enter opens it, sends, and shuts it.
            ProfileManager.CurrentProfile.ActivateChatAfterEnter = true;
            chat.IsActive = false;
            GameActions.Print(World, $"{Map.Cap(KeyAction.Up)}{Map.Cap(KeyAction.Left)}{Map.Cap(KeyAction.Down)}{Map.Cap(KeyAction.Right)} anda, "
                + $"{Map.Cap(KeyAction.Interact)} interage, {Map.Cap(KeyAction.Actions)} mostra as ações, {Map.Cap(KeyAction.Talk)} conversa. "
                + $"{Map.Cap(KeyAction.Help)} mostra todas as teclas.");
        }

        /// <summary>The character left the world: nothing of the keyboard stays on the login screen.</summary>
        private static void Out()
        {
            Walking.Clear();
            WindowKeys.Leave();
            KeysWindow.Shut();
        }

        /// <summary>Where the player's own keys are kept: beside the client's settings.</summary>
        private static string FilePath => Path.Combine(Path.GetDirectoryName(Settings.GetSettingsFilepath()) ?? ".", FileName);

        private static string ReadFile()
        {
            try
            {
                return File.Exists(FilePath) ? File.ReadAllText(FilePath) : "";
            }
            catch (IOException e)
            {
                Log.Warn($"keys: cannot read {FilePath}: {e.Message}");
                return "";
            }
        }

        /// <summary>Gives a key to an action and keeps it for the next time. False when it may not.</summary>
        public static bool Give(KeyAction action, string key)
        {
            if (!Map.Give(action, key))
                return false;
            Save();
            return true;
        }

        /// <summary>Puts every key back where it started.</summary>
        public static void Restore()
        {
            Map = new KeyMap();
            Save();
        }

        private static void Save()
        {
            try
            {
                File.WriteAllText(FilePath, Map.Write());
            }
            catch (IOException e)
            {
                Log.Warn($"keys: cannot write {FilePath}: {e.Message}");
            }
        }

        // --- a key ---------------------------------------------------------------------------

        /// <summary>
        /// All of our own input, before the game's: the windows over it, then this layer. True when it is
        /// taken. What the keyboard does to a window does not come through here (<see cref="WindowKeys"/>).
        /// </summary>
        public static bool HandleInput(InputEvent e)
        {
            if (PadWizardExit.HandleInput(e))
                return true;
            WindowKeys.Note(e);
            // Whoever clicks has left the keyboard's place in a window: Enter is for the chat again.
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right })
                WindowKeys.Leave();
            if (e is InputEventKey { Pressed: true, Echo: false } pressed && Shortcut(pressed))
                return true;
            // The end of a step is told whatever is open by now, or the character would walk on.
            if (e is InputEventKey { Pressed: false } up && Walking.Remove(up.Keycode, out Key arrow))
                return Arrow(arrow, pressed: false);
            return PaletteWindow.Swallows(e) || ShardPane.HandleInput(e) || Handle(e);
        }

        /// <summary>
        /// The keys with Ctrl that go from window to window. They work while one types too, so nobody has to
        /// let go of a search first. A macro of the player's on the same keys comes before them.
        /// </summary>
        private static bool Shortcut(InputEventKey key)
        {
            if (!key.CtrlPressed || key.AltPressed || key.MetaPressed || !GamePanel.On || World is not { InGame: true } world
                || world.Macros.FindMacro(GodotInput.ToKeycode(key.Keycode), false, true, key.ShiftPressed) != null)
                return false;
            return key.Keycode switch
            {
                Key.Tab => GamePanel.Step(key.ShiftPressed ? -1 : 1),
                Key.F => GamePanel.Look(),
                Key.M => GamePanel.ToggleCompact(),
                Key.K => PaletteWindow.Toggle(),
                _ => false,
            };
        }

        /// <summary>Takes a key that is this layer's. False when it is the game's.</summary>
        private static bool Handle(InputEvent e)
        {
            if (_current == null || _current._chat == null || e is not InputEventKey { Pressed: true } key || World is not { InGame: true } world)
                return false;

            SystemChatControl chat = _current._chat;
            if (chat.IsActive)
                return key.Keycode == Key.Escape && Shut(world, chat);
            if (TypesInWindow(chat))
            {
                if (key.Keycode != Key.Escape)
                    return false;
                chat.SetFocus();
                return true;
            }
            if (key.CtrlPressed || key.AltPressed || key.MetaPressed || HasMacro(world, key))
                return false;

            string name = key.Keycode.ToString();
            if (KeysWindow.Take(name, key.ShiftPressed, key.Echo) || VerbMenu.Take(name) || GamePanel.Take(name, key.ShiftPressed, key.Echo)
                || WindowKeys.Take(name, key.Echo) || HotbarView.Take(name, key.ShiftPressed, key.Echo))
                return true;

            KeyAction action = Map.ActionOf(name, key.ShiftPressed);
            if (action == KeyAction.None)
                return false;
            if (key.Keycode == Key.Space && JumpKeyModel.ShouldPassSpaceToJump(
                    usesUohdProtocol: NetClient.Socket?.PacketsTable?.UsesUohdProtocol == true,
                    uohdWorldAvailable: GUO.Renderer.Uohd.WorldView.Available,
                    inGame: world.InGame,
                    flightActive: world.Player?.Flight.Active == true,
                    isTargeting: world.TargetManager.IsTargeting,
                    isModalOpen: UIManager.IsModalOpen,
                    chatActive: chat.IsActive,
                    typingInWindow: TypesInWindow(chat),
                    hasModifiers: key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed,
                    hasMacro: HasMacro(world, key),
                    windowKeysActive: WindowKeys.Active,
                    mappedAction: action))
                return false;
            if (ArrowOf(action) is Key to)
            {
                if (Walking.TryAdd(key.Keycode, to))
                {
                    WorldFocus.Walked();
                    Arrow(to, pressed: true);
                }
                return true;
            }
            if (!key.Echo || action is KeyAction.Next or KeyAction.Previous)
                return Do(world, action);
            return true;
        }

        private static bool TypesInWindow(SystemChatControl chat) =>
            UIManager.KeyboardFocusControl is { IsDisposed: false, AcceptKeyboardInput: true } typed && typed != chat.TextBoxControl;

        private static bool HasMacro(World world, InputEventKey key) =>
            world.Macros.FindMacro(GodotInput.ToKeycode(key.Keycode), false, false, key.ShiftPressed) != null;

        private static Key? ArrowOf(KeyAction action) => action switch
        {
            KeyAction.Up => Key.Up,
            KeyAction.Left => Key.Left,
            KeyAction.Down => Key.Down,
            KeyAction.Right => Key.Right,
            _ => null,
        };

        /// <summary>The game walks with its arrows, so a walking key goes on to it as one.</summary>
        private static bool Arrow(Key arrow, bool pressed)
        {
            using var key = new InputEventKey { Keycode = arrow, Pressed = pressed, ShiftPressed = Keyboard.Shift };
            GodotInput.Handle(key);
            return true;
        }

        private static void Halt()
        {
            foreach (Key arrow in Walking.Values)
                Arrow(arrow, pressed: false);
            Walking.Clear();
        }

        /// <summary>Opens the chat line.</summary>
        public static bool Talk()
        {
            Halt();
            WindowKeys.Leave();
            _current._chat.IsActive = true;
            return true;
        }

        /// <summary>
        /// Does what a key would, for who found the action by its name (<see cref="PaletteWindow"/>). A chat
        /// line that is open stays as it is, with the words in it.
        /// </summary>
        public static bool Perform(KeyAction action)
        {
            if (_current?._chat is not { } chat || World is not { InGame: true } world)
                return false;
            return action == KeyAction.Talk && chat.IsActive || Do(world, action);
        }

        /// <summary>Escape on the chat line shuts it, unless there is a target cursor to put away first.</summary>
        private static bool Shut(World world, SystemChatControl chat)
        {
            if (world.TargetManager.IsTargeting)
                return false;
            if (chat.Mode != ChatMode.Default)
                chat.Mode = ChatMode.Default;
            chat.IsActive = false;
            return true;
        }

        /// <summary>Does what a key asks. False leaves the key to the game.</summary>
        private static bool Do(World world, KeyAction action)
        {
            if (GamePanel.Press(action))
                return true;
            switch (action)
            {
                case KeyAction.Talk:
                    return Talk();
                case KeyAction.Interact:
                    return WorldFocus.Interact();
                case KeyAction.Actions:
                    return WorldFocus.Actions();
                case KeyAction.Examine:
                    return WorldFocus.Examine();
                case KeyAction.Attack:
                    return WorldFocus.Attack();
                case KeyAction.Next:
                    return WorldFocus.Step(1);
                case KeyAction.Previous:
                    return WorldFocus.Step(-1);
                case KeyAction.WarMode:
                    GameActions.ToggleWarMode(world.Player);
                    return true;
                case KeyAction.Windows:
                    if (world.TargetManager.IsTargeting)
                        world.TargetManager.Target(world.Player);
                    else
                        WindowKeys.Next();
                    return true;
                case KeyAction.Close:
                    return Close(world);
                case KeyAction.Help:
                    KeysWindow.Toggle();
                    return true;
                case KeyAction.Essences: // they are told of with the rest of the progress
                case KeyAction.Progress:
                    return Ask("[progresso");
                case KeyAction.Rumours:
                    return Ask("[boatos");
                case KeyAction.Labyrinth:
                    return Ask("[labirinto");
                case KeyAction.Skills when Skills.SkillsWindow.Shut():
                    return true;
                default:
                    return Window(world, action);
            }
        }

        /// <summary>Asks the shard for one of its windows, with the word it listens for.</summary>
        public static bool Ask(string word)
        {
            WindowKeys.Expect();
            GameActions.Say(word, ProfileManager.CurrentProfile.SpeechHue);
            return true;
        }

        /// <summary>Opens a window of the client's, or closes it when it is open.</summary>
        private static bool Window(World world, KeyAction action)
        {
            Gump open = action switch
            {
                KeyAction.Backpack when world.Player.FindItemByLayer(Layer.Backpack) is { } pack =>
                    UIManager.GetGump<ContainerGump>(pack) ?? (Gump) UIManager.GetGump<GridContainerGump>(pack),
                KeyAction.Character => UIManager.GetGump<PaperDollGump>(world.Player.Serial),
                KeyAction.Status => StatusGumpBase.GetStatusGump(),
                KeyAction.Skills => UIManager.GetGump<StandardSkillsGump>() ?? (Gump) UIManager.GetGump<SkillGumpAdvanced>(),
                KeyAction.Journal => UIManager.GetGump<JournalGump>() ?? (Gump) UIManager.GetGump<ResizableJournal>(),
                KeyAction.Map => UIManager.GetGump<WorldMapGump>(),
                KeyAction.Party => UIManager.GetGump<PartyGump>(),
                KeyAction.Options => UIManager.GetGump<OptionsGump>(),
                _ => null,
            };
            if (open != null)
            {
                open.Dispose();
                return true;
            }

            WindowKeys.Expect();
            switch (action)
            {
                case KeyAction.Backpack:
                    GameActions.OpenBackpack(world);
                    break;
                case KeyAction.Character:
                    GameActions.OpenPaperdoll(world, world.Player);
                    break;
                case KeyAction.Status:
                    GameActions.OpenStatusBar(world);
                    break;
                case KeyAction.Skills:
                    GameActions.OpenSkills(world);
                    break;
                case KeyAction.Journal:
                    GameActions.OpenJournal(world);
                    break;
                case KeyAction.Map:
                    GameActions.OpenWorldMap(world);
                    break;
                case KeyAction.Party:
                    Compat.Rectangle screen = GUO.Client.Game.ClientBounds;
                    UIManager.Add(new PartyGump(world, screen.Width / 2 - 272, screen.Height / 2 - 240, world.Party.CanLoot));
                    break;
                case KeyAction.Options:
                    GameActions.OpenSettings(world);
                    break;
                default:
                    return false;
            }
            return true;
        }

        /// <summary>Escape: the nearest thing to put away. The game sees to a target cursor and to a walk of its own.</summary>
        private static bool Close(World world)
        {
            if (world.TargetManager.IsTargeting || world.Player.Pathfinder.AutoWalking)
                return false;
            if (!WindowKeys.CloseFront())
                WorldFocus.Clear();
            return true;
        }
    }
}
