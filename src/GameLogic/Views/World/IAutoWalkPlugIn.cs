// <copyright file="IAutoWalkPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

using MUnique.OpenMU.Pathfinding;

/// <summary>
/// The view which lets the own character walk by itself.
/// </summary>
public interface IAutoWalkPlugIn : IViewPlugIn
{
    /// <summary>
    /// Lets the character walk to a place of its map. The game client does it, like after a click on its map: only it can
    /// show how its own character walks. It ends when the player moves the character.
    /// </summary>
    /// <param name="mapNumber">The number of the map.</param>
    /// <param name="target">The place.</param>
    ValueTask WalkToAsync(ushort mapNumber, Point target);
}
