// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using Godot;

namespace GUO.Dss.Agent
{
    /// <summary>
    /// Runs the agent inside Godot's main loop. It takes the place of the old ClassicUO client's three
    /// <c>GameController</c> hooks (start, pump, stop): one line in <c>Bootstrap/Main._Ready</c>
    /// attaches it, and Godot calls <see cref="_Process"/> each frame on the main thread, which
    /// is GUO's game thread.
    /// </summary>
    internal sealed partial class AgentNode : Node
    {
        /// <summary>
        /// Attaches the agent under <paramref name="parent"/> when <c>--agent</c> (or one of the
        /// agent file options) was given. Otherwise it does nothing, and the client is plain GUO.
        /// </summary>
        public static void Attach(Node parent)
        {
            AgentOptions.Parse(OS.GetCmdlineUserArgs());

            if (!AgentOptions.Enabled)
            {
                return;
            }

            // Before the game's own nodes, so commands run before this frame's packets are read,
            // as they did in the old ClassicUO client's GameController.Update.
            parent.AddChild(new AgentNode { Name = "DssAgent", ProcessPriority = -100 });
            GD.Print("[dss] agent       : on (waiting for the client to start)");
        }

        public override void _Process(double delta)
        {
            // The dispatcher compares against the game thread to run inline rather than queue.
            CUOEnviroment.GameThread ??= Thread.CurrentThread;

            if (AgentHost.Instance == null)
            {
                // The world exists once GUO has loaded the client; start the agent then.
                if (GUO.Client.Game?.UO?.World == null)
                {
                    return;
                }

                AgentHost.Start();
            }

            AgentHost.Instance?.PumpGameThread();
        }

        public override void _ExitTree() => AgentHost.Instance?.Dispose();
    }
}
