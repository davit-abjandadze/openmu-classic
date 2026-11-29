// <copyright file="BossAndBoxAnnouncementsConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using MUnique.OpenMU.DataModel.Composition;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// The configuration of the <see cref="BossAndBoxAnnouncementsPlugIn"/>.
/// </summary>
public class BossAndBoxAnnouncementsConfiguration
{
    /// <summary>
    /// Gets or sets how the announcements are shown.
    /// </summary>
    [Display(Name = "Message type", Description = "How the announcements are shown, e.g. golden in the center of the screen.")]
    public MessageType MessageType { get; set; } = MessageType.GoldenCenter;

    /// <summary>
    /// Gets or sets the numbers of the monster definitions whose death is announced.
    /// </summary>
    [Display(Name = "Boss monster numbers", Description = "The numbers of the monsters whose death is announced.")]
    public IList<short> BossMonsterNumbers { get; set; } =
    [
        38, // Balrog
        49, // Hydra
        59, // Zaikan
        63, // Death Beam Knight
        77, // Dark Phoenix
        309, // Hell Maine
    ];

    /// <summary>
    /// Gets or sets the message of a killed boss. {0} is the name of the killer, {1} the name of the boss.
    /// </summary>
    [Display(Name = "Boss killed message", Description = "{0} is the name of the killer, {1} the name of the boss.")]
    public LocalizedString BossKilledMessage { get; set; } = new("{0} killed {1}!");

    /// <summary>
    /// Gets or sets the message of an opened box. {0} is the name of the player, {1} the name of the box, {2} the dropped item.
    /// </summary>
    [Display(Name = "Box opened message", Description = "{0} is the name of the player, {1} the name of the box, {2} the dropped item.")]
    public LocalizedString BoxOpenedMessage { get; set; } = new("{0} opened {1}: {2}");

    /// <summary>
    /// Gets or sets the boxes whose opening is announced, when an item dropped from it.
    /// </summary>
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    [Display(Name = "Boxes", Description = "The boxes whose opening is announced, when an item dropped from it.")]
    public ICollection<AnnouncedBox> Boxes { get; set; } = new List<AnnouncedBox>
    {
        new() { ItemGroup = 14, ItemNumber = 11, ItemLevel = 11, Name = new("Kundun +4") },
        new() { ItemGroup = 14, ItemNumber = 11, ItemLevel = 12, Name = new("Kundun +5") },
    };

    /// <summary>
    /// A box whose opening is announced.
    /// </summary>
    public class AnnouncedBox
    {
        /// <summary>
        /// Gets or sets the group of the box item.
        /// </summary>
        [Display(Name = "Item group")]
        public byte ItemGroup { get; set; }

        /// <summary>
        /// Gets or sets the number of the box item.
        /// </summary>
        [Display(Name = "Item number")]
        public short ItemNumber { get; set; }

        /// <summary>
        /// Gets or sets the level of the box item, e.g. 12 for the Box of Kundun +5 (Box of Luck +12).
        /// </summary>
        [Display(Name = "Item level")]
        public byte ItemLevel { get; set; }

        /// <summary>
        /// Gets or sets the name of the box in the announcement.
        /// </summary>
        [Display(Name = "Name")]
        public LocalizedString Name { get; set; }

        /// <inheritdoc />
        public override string ToString() => this.Name.ToString() ?? string.Empty;
    }
}
