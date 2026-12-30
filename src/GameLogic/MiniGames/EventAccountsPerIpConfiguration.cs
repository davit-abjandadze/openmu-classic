// <copyright file="EventAccountsPerIpConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

/// <summary>
/// The configuration of the <see cref="EventAccountsPerIpPlugIn"/>.
/// </summary>
public class EventAccountsPerIpConfiguration
{
    /// <summary>
    /// The value of <see cref="MaximumEntriesPerIpAndDay"/> which lets everyone enter as often as wanted.
    /// </summary>
    public const int UnlimitedEntries = -1;

    /// <summary>
    /// Gets or sets the maximum number of accounts of one IP address which take part in the same event.
    /// Values below 1 count as 1.
    /// </summary>
    /// <remarks>
    /// It doesn't apply to the mini games which are limited by <see cref="MaximumEntriesPerIpAndDay"/>, or which are unlimited by it.
    /// </remarks>
    [Display(Name = nameof(Properties.PlugInResources.EventAccountsPerIpConfiguration_MaximumAccountsPerIp_Caption), ResourceType = typeof(Properties.PlugInResources))]
    public int MaximumAccountsPerIp { get; set; } = 1;

    /// <summary>
    /// Gets or sets the number of entries per day which one IP address has into each of the Devil Square, the Blood Castle
    /// and the Chaos Castle, no matter with which of its accounts. One account may use all of them.
    /// </summary>
    /// <remarks>
    /// If it's 0, these events are limited like before: by <see cref="MaximumAccountsPerIp"/>, and to one entry per day and account.
    /// If it's negative (see <see cref="UnlimitedEntries"/>), these events aren't limited at all: every account enters them
    /// as often as it wants, also together with other accounts of the same IP address.
    /// </remarks>
    [Display(Name = nameof(Properties.PlugInResources.EventAccountsPerIpConfiguration_MaximumEntriesPerIpAndDay_Caption), Description = nameof(Properties.PlugInResources.EventAccountsPerIpConfiguration_MaximumEntriesPerIpAndDay_Description), ResourceType = typeof(Properties.PlugInResources))]
    public int MaximumEntriesPerIpAndDay { get; set; }

    /// <summary>
    /// Gets or sets the path of the directory where the entries of the day are saved.
    /// </summary>
    /// <remarks>
    /// It's next to the files of the Olympiad by default, because this folder is kept over updates and backed up.
    /// </remarks>
    [Display(Name = nameof(Properties.PlugInResources.EventAccountsPerIpConfiguration_EntriesDirectoryPath_Caption), Description = nameof(Properties.PlugInResources.EventAccountsPerIpConfiguration_EntriesDirectoryPath_Description), ResourceType = typeof(Properties.PlugInResources))]
    public string EntriesDirectoryPath { get; set; } = "Olympiad";
}
