// SPDX-License-Identifier: AGPL-3.0-or-later

namespace GUO.Dss.Ui.Kit
{
    /// <summary>
    /// A control that draws its words itself, and says here what they are: <c>guo_ui</c> lists them, so a
    /// scene of <c>tools/dss_ui</c> finds the control by what the player reads on it.
    /// </summary>
    internal interface IReadOut
    {
        string ReadOut { get; }
    }
}
