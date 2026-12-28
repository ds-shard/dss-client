// SPDX-License-Identifier: AGPL-3.0-or-later

using Godot;

namespace GUO.Dss.Ui.Kit
{
    /// <summary>A control that is not all of its rectangle, as a sword on a person's body.</summary>
    internal interface IShaped
    {
        /// <summary>Whether it is there at a point, in its own pixels.</summary>
        bool Covers(Vector2 at);

        /// <summary>A point where it is, for the keyboard to press.</summary>
        Vector2 Inside { get; }
    }
}
