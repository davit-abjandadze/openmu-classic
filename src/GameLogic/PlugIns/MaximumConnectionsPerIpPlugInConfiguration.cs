// <copyright file="MaximumConnectionsPerIpPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Configuration for the <see cref="MaximumConnectionsPerIpPlugIn"/>.
/// </summary>
public class MaximumConnectionsPerIpPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the maximum number of concurrent connections per IP address.
    /// </summary>
    [System.ComponentModel.DataAnnotations.Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_MaximumConnectionsPerIp_Caption), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    public int MaximumConnectionsPerIp { get; set; } = 3;

    /// <summary>
    /// Gets or sets the login names of the accounts which are exempt from the limit, separated by commas.
    /// </summary>
    /// <remarks>
    /// An exempt account can always log in, and its sessions don't count toward the limit of its IP address.
    /// The login names are compared case-insensitively.
    /// It's a text instead of a list, because the admin panel can only edit lists of value types.
    /// </remarks>
    [System.ComponentModel.DataAnnotations.Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_ExemptAccounts_Caption), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.MaximumConnectionsPerIpPlugInConfiguration_ExemptAccounts_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    public string? ExemptAccounts { get; set; }
}
