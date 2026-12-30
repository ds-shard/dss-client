// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using GUO.Configuration;
using GUO.Game;
using GUO.Game.GameObjects;

namespace GUO.Dss.Sight
{
    /// <summary>
    /// Whoever goes out of the player's sight lingers a moment and fades instead of vanishing (dss
    /// RFC-0066 §1). The server has already taken them away and tells nothing more of them: what
    /// is drawn is where they were last seen, a memory that stands in nobody's way and that nobody
    /// can act on by key. Whoever comes into sight fades in as GUO draws anything new.
    /// </summary>
    internal static class SightFades
    {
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

        /// <summary>Whether <paramref name="serial"/> is out of sight, and only its memory is drawn.</summary>
        public static bool Lost(uint serial) => _since.Count != 0 && _since.ContainsKey(serial);

        /// <summary>
        /// The server shows <paramref name="serial"/> again, at <paramref name="x"/>,
        /// <paramref name="y"/>. Who has walked on unseen meanwhile is drawn anew there, and does
        /// not slide over from where they were last seen.
        /// </summary>
        public static void Back(World world, uint serial, int x, int y)
        {
            if (_since.Remove(serial) && world.Mobiles.Get(serial) is { } mobile)
            {
                mobile.GetEndPosition(out int lastX, out int lastY, out _, out _);

                if (Math.Max(Math.Abs(x - lastX), Math.Abs(y - lastY)) > 1)
                {
                    world.RemoveMobile(serial, true);
                }
            }
        }

        /// <summary>Draws <paramref name="mobile"/> as faint as it has become.</summary>
        public static void Dim(Mobile mobile)
        {
            if (_since.Count != 0 && _since.TryGetValue(mobile.Serial, out uint since))
            {
                mobile.AlphaHue = Math.Min(mobile.AlphaHue, FieldOfView.Opacity(Time.Ticks - since));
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
                if (FieldOfView.Opacity(Time.Ticks - since) == 0)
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
