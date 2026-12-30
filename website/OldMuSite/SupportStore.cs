namespace OldMu.Site;

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;

/// <summary>A message between a visitor of the site and the staff.</summary>
public sealed class SupportMessage
{
    /// <summary>Gets or sets a value indicating whether the staff wrote it.</summary>
    public bool FromStaff { get; set; }

    /// <summary>Gets or sets the text; lines are kept. It can be empty if there is a <see cref="File"/>.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets the photo or video; <c>null</c> without one.</summary>
    public SupportFile? File { get; set; }

    /// <summary>Gets or sets when it was written (UTC).</summary>
    public DateTime SentUtc { get; set; }

    /// <summary>Gets or sets the number of the Telegram message with which the staff answered; <c>null</c> for all the others.</summary>
    public long? TelegramMessageId { get; set; }
}

/// <summary>What one visitor and the staff wrote to each other.</summary>
public sealed class SupportChat
{
    /// <summary>Gets or sets the secret identifier, which only the browser of the visitor has.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the short code with which the staff names the chat.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the account which was signed in on the site when the visitor wrote; <c>null</c> without one.</summary>
    public string? LoginName { get; set; }

    /// <summary>Gets or sets what the visitor entered as the name of the character; nobody checked it.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the language of the page, e.g. <c>ka</c>.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the staff closed the chat without an answer; the next message opens it again.</summary>
    public bool Closed { get; set; }

    /// <summary>Gets or sets the messages, the oldest first.</summary>
    public List<SupportMessage> Messages { get; set; } = [];
}

/// <summary>Keeps the messages to the staff in <c>support-chats.json</c> in the data folder.</summary>
/// <remarks>Like the <see cref="DonationStore"/>: one lock, small files which are written as a whole, and copies for the callers.</remarks>
public sealed class SupportStore
{
    /// <summary>A chat is deleted when nobody wrote for this long, as the privacy page says.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(90);

    /// <summary>The chats and the messages of one chat which are kept at most, so that nobody can fill the disk; the oldest go first.</summary>
    private const int MaximumChats = 2000;

    private const int MaximumMessages = 300;

    /// <summary>The characters of the codes, without the ones which are easy to confuse (0/O, 1/I).</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _path;
    private readonly SupportFiles _files;
    private readonly List<SupportChat> _chats;

    /// <summary>Initializes a new instance of the <see cref="SupportStore"/> class.</summary>
    /// <param name="options">The site options.</param>
    /// <param name="files">The photos and videos.</param>
    /// <param name="logger">The logger.</param>
    public SupportStore(IOptions<SiteOptions> options, SupportFiles files, ILogger<SupportStore> logger)
    {
        this._files = files;
        var directory = Path.GetFullPath(options.Value.DataDirectory);
        Directory.CreateDirectory(directory);
        this._path = Path.Combine(directory, "support-chats.json");
        try
        {
            this._chats = File.Exists(this._path) ? JsonSerializer.Deserialize<List<SupportChat>>(File.ReadAllText(this._path), JsonOptions) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            // The site has to start; the file stays for a look under another name, because the next message writes a new one.
            logger.LogError(ex, "Could not read {File}; starting without chats.", this._path);
            File.Move(this._path, this._path + ".broken", true);
            this._chats = [];
            return;
        }

        files.DeleteAllExcept(this._chats.SelectMany(c => c.Messages).Select(m => m.File?.Id).OfType<string>().ToHashSet());
    }

    /// <summary>Gets the chat of a visitor.</summary>
    /// <param name="id">The secret identifier.</param>
    /// <returns>A copy of the chat; <c>null</c> if there is none (anymore).</returns>
    public SupportChat? Get(string? id)
    {
        lock (this._lock)
        {
            return this._chats.FirstOrDefault(c => c.Id == id) is { } chat ? Clone(chat) : null;
        }
    }

    /// <summary>Finds a photo or video in all chats.</summary>
    /// <param name="id">The identifier of the file.</param>
    /// <returns>The file; <c>null</c> if no message has it (anymore).</returns>
    public SupportFile? FindFile(string id)
    {
        lock (this._lock)
        {
            return this._chats.SelectMany(c => c.Messages).FirstOrDefault(m => m.File?.Id == id)?.File;
        }
    }

    /// <summary>Gets all chats, the one with the newest message first.</summary>
    /// <returns>Copies of the chats.</returns>
    public List<SupportChat> GetAll()
    {
        lock (this._lock)
        {
            return this._chats.OrderByDescending(c => c.Messages[^1].SentUtc).Select(Clone).ToList();
        }
    }

    /// <summary>Adds a message of a visitor.</summary>
    /// <param name="id">The secret identifier of the chat; a new chat starts if there is none with it.</param>
    /// <param name="text">The text.</param>
    /// <param name="file">The photo or video, if any.</param>
    /// <param name="loginName">The account which is signed in on the site, if any.</param>
    /// <param name="name">The name which the visitor entered, if any.</param>
    /// <param name="language">The language of the page.</param>
    /// <returns>A copy of the chat.</returns>
    public SupportChat AddFromVisitor(string? id, string text, SupportFile? file, string? loginName, string? name, string language)
    {
        lock (this._lock)
        {
            var now = DateTime.UtcNow;
            foreach (var old in this._chats.Where(c => c.Messages[^1].SentUtc < now - KeepFor).ToList())
            {
                this.Remove(old);
            }

            if (this._chats.FirstOrDefault(c => c.Id == id) is not { } chat)
            {
                chat = new() { Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) };
                do
                {
                    chat.Code = "S-" + RandomNumberGenerator.GetString(CodeAlphabet, 5);
                }
                while (this._chats.Any(c => c.Code == chat.Code));

                if (this._chats.Count >= MaximumChats)
                {
                    this.Remove(this._chats.MinBy(c => c.Messages[^1].SentUtc)!);
                }

                this._chats.Add(chat);
            }

            chat.LoginName = loginName ?? chat.LoginName;
            chat.Name = name ?? chat.Name;
            chat.Language = language;
            chat.Closed = false;
            this.Add(chat, new() { Text = text, File = file, SentUtc = now });
            return Clone(chat);
        }
    }

    /// <summary>Adds an answer of the staff. If that isn't possible, its file is deleted.</summary>
    /// <param name="code">The code of the chat.</param>
    /// <param name="text">The text.</param>
    /// <param name="file">The photo or video, if any.</param>
    /// <param name="telegramMessageId">The Telegram message, if the answer came that way.</param>
    /// <returns><c>false</c> if there is no such chat (anymore).</returns>
    public bool AddAnswer(string code, string text, SupportFile? file = null, long? telegramMessageId = null)
    {
        lock (this._lock)
        {
            var chat = this._chats.FirstOrDefault(c => c.Code == code);

            // Telegram gives a message again if the site stopped before it could confirm it.
            if (chat is not null && (telegramMessageId is null || chat.Messages.All(m => m.TelegramMessageId != telegramMessageId)))
            {
                this.Add(chat, new() { FromStaff = true, Text = text, File = file, SentUtc = DateTime.UtcNow, TelegramMessageId = telegramMessageId });
            }
            else if (file is not null)
            {
                this._files.Delete(file.Id);
            }

            return chat is not null;
        }
    }

    /// <summary>Closes a chat which needs no answer.</summary>
    /// <param name="code">The code of the chat.</param>
    /// <returns><c>false</c> if there is no such chat (anymore).</returns>
    public bool Close(string code)
    {
        lock (this._lock)
        {
            if (this._chats.FirstOrDefault(c => c.Code == code) is not { } chat)
            {
                return false;
            }

            chat.Closed = true;
            this.Save();
            return true;
        }
    }

    /// <summary>Deletes a chat.</summary>
    /// <param name="code">The code of the chat.</param>
    /// <returns><c>false</c> if there was no such chat.</returns>
    public bool Delete(string code)
    {
        lock (this._lock)
        {
            if (this._chats.FirstOrDefault(c => c.Code == code) is not { } chat)
            {
                return false;
            }

            this.Remove(chat);
            this.Save();
            return true;
        }
    }

    private static SupportChat Clone(SupportChat chat) => JsonSerializer.Deserialize<SupportChat>(JsonSerializer.Serialize(chat, JsonOptions), JsonOptions)!;

    private void Add(SupportChat chat, SupportMessage message)
    {
        chat.Messages.Add(message);
        if (chat.Messages.Count > MaximumMessages)
        {
            var old = chat.Messages[..^MaximumMessages];
            chat.Messages.RemoveRange(0, old.Count);
            this.DeleteFiles(old);
        }

        this.Save();
    }

    private void Remove(SupportChat chat)
    {
        this._chats.Remove(chat);
        this.DeleteFiles(chat.Messages);
    }

    private void DeleteFiles(IEnumerable<SupportMessage> messages)
    {
        foreach (var id in messages.Select(m => m.File?.Id).OfType<string>())
        {
            this._files.Delete(id);
        }
    }

    private void Save()
    {
        var temp = this._path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this._chats, JsonOptions));
        File.Move(temp, this._path, true);
    }
}
