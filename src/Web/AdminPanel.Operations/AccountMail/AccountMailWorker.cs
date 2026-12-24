// <copyright file="AccountMailWorker.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>Sends the letters of the <see cref="AccountMailQueue"/>.</summary>
/// <param name="queue">The queue.</param>
/// <param name="settings">The settings.</param>
/// <param name="logger">The logger.</param>
public sealed class AccountMailWorker(AccountMailQueue queue, AccountMailSettings settings, ILogger<AccountMailWorker> logger) : BackgroundService
{
    private const int Attempts = 3;

    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(20);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var letter in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            for (var attempt = 1; !await this.TrySendAsync(letter, attempt, stoppingToken).ConfigureAwait(false) && attempt < Attempts; attempt++)
            {
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Sends a letter.</summary>
    /// <returns><c>true</c>, if it doesn't need another attempt.</returns>
    private async Task<bool> TrySendAsync(AccountLetter letter, int attempt, CancellationToken stoppingToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(SendTimeout);
            using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.UseTls };
            if (!string.IsNullOrEmpty(settings.UserName))
            {
                client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
            }

            using var message = new MailMessage(new MailAddress(settings.From, settings.ServerName, Encoding.UTF8), new MailAddress(letter.To))
            {
                Subject = letter.Subject,
                SubjectEncoding = Encoding.UTF8,
                Body = letter.Text,
                BodyEncoding = Encoding.UTF8,
            };
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(letter.Html, Encoding.UTF8, "text/html"));

            // Out-of-office replies and the like shouldn't answer it.
            message.Headers.Add("Auto-Submitted", "auto-generated");
            await client.SendMailAsync(message, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (SmtpFailedRecipientException ex)
        {
            // The message of the exception has the address in it, which doesn't belong into a log.
            logger.LogWarning("The mail server refused the recipient of a letter to a player: {Status}.", ex.StatusCode);
            return true;
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "A letter to a player couldn't be sent, attempt {Attempt} of {Attempts}. Check the {Section} settings.", attempt, Attempts, AccountMailSettings.SectionName);
            return false;
        }
    }
}
