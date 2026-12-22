// <copyright file="ComboResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// The way how performed skills ended up regarding the combo of a character.
/// </summary>
public enum ComboResult
{
    /// <summary>
    /// The skill was performed without a started combo and can't start one.
    /// </summary>
    None,

    /// <summary>
    /// The combo was completed.
    /// </summary>
    Completed,

    /// <summary>
    /// The combo was interrupted by a skill which doesn't continue it.
    /// </summary>
    WrongSkill,

    /// <summary>
    /// The combo was interrupted by a skill which would have been able to start a new combo.
    /// </summary>
    Restarted,

    /// <summary>
    /// The next skill came after the maximum completion time.
    /// </summary>
    TooLate,
}
