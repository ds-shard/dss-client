// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;
using GUO.IO;
using GUO.Notatree.Capabilities;
using GUO.Renderer.PostFx;
using GUO.Utility.Logging;

namespace GUO.Notatree.Miasma
{
    internal static partial class MiasmaFilter
    {
        private static readonly PostFxPass _pass = new() { Shader = "lut" };
        private static ImageTexture _lut;

        /// <summary>
        /// The pass GUO's post-processing stack runs after the player's own look, or null when
        /// the world has its colours. It works on the world alone, so the interface stays as is.
        /// </summary>
        public static PostFxPass Pass => Active ? _pass : null;

        /// <summary>Gives the pass its table, from the hook in <c>PostFxStack.Build</c>.</summary>
        public static void Bind(PostFxPass pass, ShaderMaterial material)
        {
            if (!ReferenceEquals(pass, _pass))
            {
                return;
            }

            if (!GodotObject.IsInstanceValid(_lut))
            {
                using Image image = Image.CreateFromData(LutSize * LutSize, LutSize, false, Image.Format.Rgb8, BuildLut());
                _lut = ImageTexture.CreateFromImage(image);
            }

            material.SetShaderParameter("lut_tex", _lut);
            material.SetShaderParameter("lut_size", (float) LutSize);
        }

        /// <summary>Handles an update, from the hook in <c>PacketHandlers</c>.</summary>
        public static void OnUpdate(ref StackDataReader p)
        {
            if (!CapabilityHandshake.Has(Capability.MiasmaGrey))
            {
                Log.Warn("Ignored a miasma update: the server never accepted miasma_grey");

                return;
            }

            if (!TryRead(ref p, out bool grey))
            {
                Log.Warn("Ignored a malformed miasma update");

                return;
            }

            Set(grey);
        }
    }
}
