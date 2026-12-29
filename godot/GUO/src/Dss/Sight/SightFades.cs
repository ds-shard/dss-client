// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.GameObjects;

namespace GUO.Dss.Sight
{
    /// <summary>
    /// Whoever goes out of the player's sight fades instead of vanishing (dss RFC-0066 §1). The
    /// server has already taken them away and tells nothing more of them: what fades is where they
    /// were last seen. Whoever comes into sight fades in as GUO draws anything new.
    /// </summary>
    internal static class SightFades
    {
        /// <summary>How long one fades, in milliseconds.</summary>
        private const uint Span = 300;

        private static readonly Dictionary<uint, uint> _since = new();
        private static readonly List<uint> _over = new();

        /// <summary>
        /// Keeps <paramref name="mobile"/>, which the server takes away, until it has faded.
        /// Returns false when it is to go at once.
        /// </summary>
        public static bool Keep(Mobile mobile)
        {
            if (!FieldOfView.Active || ProfileManager.CurrentProfile is not { UseObjectsFading: true, TouchReduceMotion: false })
            {
                return false;
            }

            _since.TryAdd(mobile.Serial, Time.Ticks);

            return true;
        }

        /// <summary>The server shows <paramref name="serial"/> again.</summary>
        public static void Back(uint serial) => _since.Remove(serial);

        /// <summary>Draws <paramref name="mobile"/> as faint as it has become.</summary>
        public static void Dim(Mobile mobile)
        {
            if (_since.Count != 0 && _since.TryGetValue(mobile.Serial, out uint since))
            {
                uint passed = Math.Min(Time.Ticks - since, Span);
                mobile.AlphaHue = Math.Min(mobile.AlphaHue, (byte) (255 * (Span - passed) / Span));
            }
        }

        /// <summary>Whether <paramref name="mobile"/> is too faint to cast GUO's shadow, which does not fade.</summary>
        public static bool Shadowless(Mobile mobile) => FieldOfView.Active && mobile.AlphaHue < 128;

        /// <summary>Takes those who have faded out of <paramref name="world"/>.</summary>
        public static void Expire(World world)
        {
            if (_since.Count == 0)
            {
                return;
            }

            foreach ((uint serial, uint since) in _since)
            {
                if (Time.Ticks - since >= Span)
                {
                    _over.Add(serial);
                }
            }

            foreach (uint serial in _over)
            {
                _since.Remove(serial);
                world.RemoveMobile(serial, true);
            }

            _over.Clear();
        }
    }
}
