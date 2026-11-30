// <copyright file="VipStatus.razor.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Pages;

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Properties;
using MUnique.OpenMU.Web.Shared.Components.Toast;

/// <summary>
/// The page which shows, gives, extends and ends the VIP status of an account.
/// </summary>
/// <remarks>
/// The changes are validated, audited and saved by the shared <see cref="AccountWriteOperations"/>, which the agents use, too.
/// </remarks>
public partial class VipStatus : ComponentBase
{
    private static readonly int[] QuickDays = [7, 30, 90];

    private readonly VipInput _input = new();
    private bool _isLoading = true;
    private bool _isSaving;
    private bool _accountExists;
    private bool _isPermanent;
    private DateTime? _validUntil;

    /// <summary>
    /// Gets or sets the login name of the account.
    /// </summary>
    [Parameter]
    public string LoginName { get; set; } = string.Empty;

    [Inject]
    private IPersistenceContextProvider PersistenceContextProvider { get; set; } = null!;

    [Inject]
    private IDataSource<GameConfiguration> GameConfigurationSource { get; set; } = null!;

    [Inject]
    private AccountWriteOperations Operations { get; set; } = null!;

    [Inject]
    private IToastService ToastService { get; set; } = null!;

    [Inject]
    private ILogger<VipStatus> Logger { get; set; } = null!;

    private bool IsVip => this._isPermanent || this._validUntil > DateTime.UtcNow;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        await this.LoadAsync().ConfigureAwait(true);
        await base.OnParametersSetAsync().ConfigureAwait(true);
    }

    private async Task LoadAsync()
    {
        this._isLoading = true;
        try
        {
            var config = await this.GameConfigurationSource.GetOwnerAsync().ConfigureAwait(true);
            using var context = this.PersistenceContextProvider.CreateNewPlayerContext(config);
            var account = await context.GetAccountByLoginNameAsync(this.LoginName).ConfigureAwait(true);
            this._accountExists = account is not null;
            var now = DateTime.UtcNow;
            var validGrants = account?.AttributeGrants.Where(g => g.Attribute == Stats.IsVip && g.IsValidAt(now)).ToList() ?? [];
            this._isPermanent = validGrants.Any(g => g.ValidUntil is null);
            this._validUntil = validGrants.Max(g => g.ValidUntil);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Error loading the VIP status of account {LoginName}.", this.LoginName);
            this.ToastService.ShowError(string.Format(Resources.UnexpectedErrorOccurred, ex.Message));
        }
        finally
        {
            this._isLoading = false;
        }
    }

    private Task OnGrantAsync()
    {
        return this.SaveAsync(() => this.Operations.GrantVipAsync(this.LoginName, this._input.Days, this._input.Reason ?? string.Empty, default), Resources.VipGranted);
    }

    private Task OnRevokeAsync()
    {
        return this.SaveAsync(() => this.Operations.RevokeVipAsync(this.LoginName, this._input.Reason ?? string.Empty, default), Resources.VipRevoked);
    }

    private async Task SaveAsync(Func<ValueTask<JsonObject>> action, string successMessage)
    {
        this._isSaving = true;
        try
        {
            await action().ConfigureAwait(true);
            this.ToastService.ShowSuccess(successMessage);
            this._input.Reason = null;
            await this.LoadAsync().ConfigureAwait(true);
        }
        catch (AdminOperationException ex)
        {
            this.ToastService.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, "Error changing the VIP status of account {LoginName}.", this.LoginName);
            this.ToastService.ShowError(string.Format(Resources.UnexpectedErrorOccurred, ex.Message));
        }
        finally
        {
            this._isSaving = false;
        }
    }

    /// <summary>
    /// The input of a VIP change.
    /// </summary>
    private sealed class VipInput
    {
        /// <summary>
        /// Gets or sets the number of days.
        /// </summary>
        [Range(1, AccountWriteOperations.MaximumVipDays)]
        public int Days { get; set; } = 30;

        /// <summary>
        /// Gets or sets the reason, which is recorded in the audit history.
        /// </summary>
        [Required]
        [MaxLength(1000)]
        public string? Reason { get; set; }
    }
}
