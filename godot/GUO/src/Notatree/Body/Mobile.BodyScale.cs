// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Compat;
using GUO.Notatree.Body;
using GUO.Renderer;

namespace GUO.Game.GameObjects
{
    /// <summary>
    /// Drawing a mobile at its body scale (notatree-guo #20). <c>MobileView</c> computes every
    /// sprite where upstream does and passes the corner through <see cref="ScaledCorner"/>; at
    /// 100% each helper returns its input, so plain GUO draws exactly as before.
    /// </summary>
    internal partial class Mobile
    {
        /// <summary>The server's body scale, in percent.</summary>
        internal ushort BodyScalePercent = BodyScale.Default;

        // Where this draw puts the feet: the point every sprite is anchored to.
        private int _feetX, _feetY;

        private float BodyScaleFactor => BodyScalePercent / (float) BodyScale.Default;

        private Vector2 ScaledCorner(int x, int y) => new Vector2(
            BodyScale.FromFeet(x, _feetX, BodyScalePercent),
            BodyScale.FromFeet(y, _feetY, BodyScalePercent));

        /// <summary>
        /// Asks the hue shader for sharp bilinear sampling at a fractional scale. A spectral body
        /// keeps nearest: its shade comes from the texel's own red, not from a colour to blend.
        /// </summary>
        private Vector3 ScaledHue(Vector3 hue)
        {
            if (BodyScale.IsFractional(BodyScalePercent) && hue.Y != ShaderHueTranslator.SHADER_SPECTRAL)
            {
                hue.Y += BodyScale.SharpModeBit;
            }

            return hue;
        }

        /// <summary>The mouse in the unscaled drawing's pixels, where the picking masks are.</summary>
        private Point UnscaledMouse(Point feet)
        {
            Point mouse = SelectedObject.TranslatedMousePositionByViewport;

            return new Point(
                BodyScale.ToUnscaled(mouse.X, feet.X, BodyScalePercent),
                BodyScale.ToUnscaled(mouse.Y, feet.Y, BodyScalePercent));
        }
    }
}
