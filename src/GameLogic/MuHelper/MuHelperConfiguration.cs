// <copyright file="MuHelperConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MuHelper;

using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Configuration for the <see cref="MuHelper"/>.
/// </summary>
public class MuHelperConfiguration
{
    /// <summary>
    /// Gets or sets the cost of the helper per stage. This value is applied per
    /// <see cref="PayInterval"/>, and multiplied with the total character level.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_CostPerStage_Name), Description = nameof(PlugInResources.MuHelperConfiguration_CostPerStage_Description))]
    public IList<int> CostPerStage { get; set; } = new List<int>
    {
        20, 50, 80, 100, 120,
    };

    /// <summary>
    /// Gets or sets the pay interval.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_PayInterval_Name))]
    public TimeSpan PayInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the stage interval.
    /// After each interval, the stage gets increased to the next level with
    /// usually increasing costs.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_StageInterval_Name), Description = nameof(PlugInResources.MuHelperConfiguration_StageInterval_Description))]
    public TimeSpan StageInterval { get; set; } = TimeSpan.FromMinutes(200);

    /// <summary>
    /// Gets or sets the minimum character level.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_MinLevel_Name))]
    public int MinLevel { get; set; } = 1;

    /// <summary>
    /// Gets or sets the maximum character level.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_MaxLevel_Name))]
    public int MaxLevel { get; set; } = 400;

    /// <summary>
    /// Gets or sets the maximum duration of an offline leveling session (<c>/offlevel</c>) of an account
    /// without VIP status. <see cref="TimeSpan.Zero"/> means unlimited.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_MaximumOfflineSessionDuration_Name), Description = nameof(PlugInResources.MuHelperConfiguration_MaximumOfflineSessionDuration_Description))]
    public TimeSpan MaximumOfflineSessionDuration { get; set; } = TimeSpan.FromHours(9);

    /// <summary>
    /// Gets or sets the maximum duration of an offline leveling session (<c>/offlevel</c>) of an account
    /// with VIP status. <see cref="TimeSpan.Zero"/> means unlimited.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_MaximumVipOfflineSessionDuration_Name), Description = nameof(PlugInResources.MuHelperConfiguration_MaximumVipOfflineSessionDuration_Description))]
    public TimeSpan MaximumVipOfflineSessionDuration { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets or sets a value indicating whether only accounts with VIP status pick up items in an offline leveling session (<c>/offlevel</c>).
    /// Zen is picked up for every account, because the session costs Zen and ends without it.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MuHelperConfiguration_OfflineItemPickupOnlyForVip_Name), Description = nameof(PlugInResources.MuHelperConfiguration_OfflineItemPickupOnlyForVip_Description))]
    public bool OfflineItemPickupOnlyForVip { get; set; } = true;

    /// <summary>
    /// Determines whether the character of the account picks up items in an offline leveling session which starts now.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns><c>true</c>, if it picks up items and Zen; <c>false</c>, if it only picks up Zen.</returns>
    internal bool PicksUpItemsOffline(Account account)
        => !this.OfflineItemPickupOnlyForVip
           || account.IsBot
           || account.GetAccountAttributeValue(Stats.IsVip, DateTime.UtcNow) > 0;

    /// <summary>
    /// Gets the maximum duration of an offline leveling session of the account which starts now.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns>The maximum duration; <see cref="TimeSpan.Zero"/> means unlimited.</returns>
    internal TimeSpan GetMaximumOfflineSessionDuration(Account account)
        => account.GetAccountAttributeValue(Stats.IsVip, DateTime.UtcNow) > 0
            ? this.MaximumVipOfflineSessionDuration
            : this.MaximumOfflineSessionDuration;
}