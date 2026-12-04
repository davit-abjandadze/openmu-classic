// <copyright file="EditAccount.razor.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Pages;

using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Properties;
using MUnique.OpenMU.Web.Shared.Components.Form;

/// <summary>
/// The edit page for account data.
/// </summary>
[Route("/edit-account/{accountId:guid}/{typeString}/{id:guid}")]
[Authorize(Policy = AdminPolicies.Operator)]
public partial class EditAccount : EditBase
{
    /// <summary>
    /// Gets or sets the identifier of the account which should be edited.
    /// </summary>
    [Parameter]
    public Guid AccountId { get; set; }

    /// <summary>
    /// Gets or sets the data source for account data.
    /// </summary>
    [Inject]
    public IDataSource<Account> AccountData { get; set; } = null!;

    /// <inheritdoc />
    protected override IDataSource EditDataSource => this.AccountData;

    /// <inheritdoc />
    protected override string SavePolicy => AdminPolicies.Operator;

    /// <summary>
    /// Gets the closed <see cref="AutoForm{T}"/> type for the current <see cref="EditBase.Type"/>.
    /// </summary>
    protected Type? AutoFormType => this.Type is null ? null : typeof(AutoForm<>).MakeGenericType(this.Type);

    /// <summary>
    /// Gets the parameters for the <see cref="AutoForm{T}"/> component.
    /// </summary>
    protected Dictionary<string, object?> AutoFormParameters => new()
    {
        [nameof(AutoForm<object>.Model)] = this.Model,
        [nameof(AutoForm<object>.OnValidSubmit)] = EventCallback.Factory.Create(this, this.SaveChangesAsync),
        [nameof(AutoForm<object>.OnRefresh)] = EventCallback.Factory.Create(this, this.RefreshAsync),
    };

    /// <summary>
    /// Gets or sets the player operations, which disconnect a banned account which is still online.
    /// </summary>
    [Inject]
    public PlayerWriteOperations PlayerOperations { get; set; } = null!;

    /// <inheritdoc />
    protected override async ValueTask LoadOwnerAsync(CancellationToken cancellationToken)
    {
        await this.AccountData.GetOwnerAsync(this.AccountId, cancellationToken).ConfigureAwait(true);
    }

    /// <inheritdoc />
    protected override async ValueTask OnChangesSavedAsync()
    {
        if (this.Model is not Account { State: AccountState.Banned or AccountState.TemporarilyBanned } account)
        {
            return;
        }

        // A ban is checked at login only, so a player who is online (or leveling offline) has to be disconnected.
        try
        {
            var result = await this.PlayerOperations.DisconnectAsync(account.LoginName, default).ConfigureAwait(true);
            if (result["disconnected"]?.GetValue<bool>() is true)
            {
                this.ToastService.ShowSuccess(string.Format(Resources.BannedAccountDisconnected, account.LoginName));
            }
        }
        catch (AdminOperationException ex)
        {
            this.ToastService.ShowError(ex.Message);
        }
    }
}
