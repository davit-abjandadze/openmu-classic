namespace OldMu.Launcher;

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

/// <summary>
/// The borderless launcher window. Drawing and hit testing share the same design coordinates.
/// </summary>
public sealed class MainForm : Form
{
    private const int ArtWidth = 1160;
    private const int ArtHeight = 686;
    private const int PanelWidth = 398;
    private const int PanelLeft = ArtWidth - 66 - PanelWidth;
    private static readonly Rectangle KnightBounds = new(-83, 56, 1320, 550);
    private static readonly Color Ink = Color.FromArgb(220, 239, 255);
    private static readonly Color Ice = Color.FromArgb(92, 222, 255);
    private static readonly Color Muted = Color.FromArgb(156, 185, 210);
    private static readonly System.Resources.ResourceManager Labels = new("OldMu.Launcher.Labels", typeof(MainForm).Assembly);

    private static readonly Dictionary<Spot, Rectangle> Spots = new()
    {
        [Spot.Website] = new(24, 9, 136, 38),
        [Spot.Discord] = new(170, 9, 136, 38),
        [Spot.Facebook] = new(316, 9, 148, 38),
        [Spot.Settings] = new(875, 9, 136, 38),
        [Spot.Minimize] = new(1036, 5, 52, 46),
        [Spot.Close] = new(1094, 5, 52, 46),
        [Spot.Server] = new(PanelLeft, 362, PanelWidth, 60),
        [Spot.Start] = new(PanelLeft, 442, PanelWidth, 74),
        [Spot.Update] = new(982, 624, 154, 44),
    };

    private static readonly Rectangle FooterMessageArea = new(56, 620, 900, 52);

    private readonly LauncherSettings settings;
    private bool updating;
    private bool updated;
    private readonly Image artwork;
    private readonly System.Windows.Forms.Timer statusTimer = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 33 };
    private readonly Stopwatch animation = new();
    private double hoverStart;
    private readonly CancellationTokenSource disposing = new();

    private Bitmap? background;
    private float scale = 1;
    private Spot hovered = Spot.None;
    private Spot pressed = Spot.None;
    private bool? online;
    private bool checking;
    private string? message;
    private bool messageIsError;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainForm"/> class.
    /// </summary>
    public MainForm(LauncherSettings settings)
    {
        this.settings = settings;
        using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("background.png")!)
        {
            this.artwork = Image.FromStream(stream);
        }

        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")!)
        {
            this.Icon = new Icon(iconStream);
        }

        this.Text = "Old MU";
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.Manual;
        this.AutoScaleMode = AutoScaleMode.None;
        this.DoubleBuffered = true;
        this.KeyPreview = true;
        this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

        this.FitToScreen(Screen.FromPoint(Cursor.Position));
        this.animationTimer.Tick += (_, _) => this.Invalidate();
        this.statusTimer.Tick += (_, _) => _ = this.RefreshStatusAsync();
        this.UpdateClientMessage();
    }

    private enum Spot
    {
        None,
        Minimize,
        Close,
        Settings,
        Website,
        Discord,
        Facebook,
        Update,
        Start,
        Server,
    }

    /// <inheritdoc />
    protected override CreateParams CreateParams
    {
        get
        {
            const int csDropShadow = 0x00020000;
            const int wsMinimizeBox = 0x00020000;
            var parameters = base.CreateParams;
            parameters.ClassStyle |= csDropShadow;
            parameters.Style |= wsMinimizeBox; // allows minimizing through the taskbar
            return parameters;
        }
    }

    /// <inheritdoc />
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        this.animation.Start();
        this.UpdateAnimation();
        this.statusTimer.Start();
        _ = this.RefreshStatusAsync();
        _ = this.UpdateGameAsync();
    }

    /// <inheritdoc />
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImageUnscaled(this.background!, 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        g.ScaleTransform(this.scale, this.scale);
        var seconds = this.animationTimer.Enabled ? this.animation.Elapsed.TotalSeconds : 0;
        FrostLight.PaintKnight(g, KnightBounds, ArtWidth, seconds);
        this.PaintControls(g, seconds);
    }

    /// <inheritdoc />
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (this.Visible)
        {
            this.UpdateAnimation();
        }
    }

    private void UpdateAnimation()
    {
        const uint getClientAreaAnimation = 0x1042;
        this.animationTimer.Enabled = this.WindowState != FormWindowState.Minimized
            && (!NativeMethods.SystemParametersInfo(getClientAreaAnimation, 0, out var enabled, 0) || enabled);
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var spot = this.HitTest(e.Location);
        if (spot != this.hovered)
        {
            this.hovered = spot;
            this.hoverStart = this.animationTimer.Enabled ? this.animation.Elapsed.TotalSeconds : 0;
            this.Cursor = spot == Spot.None ? Cursors.Default : Cursors.Hand;
            this.Invalidate();
        }
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        this.hovered = Spot.None;
        this.Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var spot = this.HitTest(e.Location);
        if (spot == Spot.None)
        {
            // Dragging the artwork moves the window.
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(this.Handle, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
            return;
        }

        this.pressed = spot;
        this.Invalidate();
    }

    /// <inheritdoc />
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var spot = this.pressed;
        this.pressed = Spot.None;
        this.Invalidate();
        if (spot != Spot.None && spot == this.HitTest(e.Location))
        {
            this.Activate(spot);
        }
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter)
        {
            this.Activate(Spot.Start);
        }
        else if (e.KeyCode == Keys.Escape)
        {
            this.Close();
        }
    }

    /// <inheritdoc />
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        this.FitToScreen(Screen.FromControl(this));
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.disposing.Cancel();
            this.statusTimer.Dispose();
            this.animationTimer.Dispose();
            this.background?.Dispose();
            this.artwork.Dispose();
            this.disposing.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void OpenUrl(string url)
    {
        // A link which isn't configured (e.g. no Discord yet) does nothing.
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show($"'{url}' could not be opened: {ex.Message}", "Old MU");
        }
    }

    private void FitToScreen(Screen screen)
    {
        var area = screen.WorkingArea;
        this.scale = Math.Min(1f, Math.Min(area.Width * 0.85f / ArtWidth, area.Height * 0.85f / ArtHeight));
        var size = new Size((int)Math.Round(ArtWidth * this.scale), (int)Math.Round(ArtHeight * this.scale));

        var scaled = new Bitmap(size.Width, size.Height);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(this.scale, this.scale);
            this.PaintBackdrop(g);
        }

        this.background?.Dispose();
        this.background = scaled;
        this.ClientSize = size;
        if (!this.Visible)
        {
            this.Location = new Point(area.Left + ((area.Width - size.Width) / 2), area.Top + ((area.Height - size.Height) / 2));
        }

        this.Invalidate();
    }

    private Rectangle ToClient(Rectangle art) => Rectangle.Round(new RectangleF(art.X * this.scale, art.Y * this.scale, art.Width * this.scale, art.Height * this.scale));

    private Spot HitTest(Point clientPoint)
    {
        var art = new Point((int)(clientPoint.X / this.scale), (int)(clientPoint.Y / this.scale));
        foreach (var (spot, rectangle) in Spots)
        {
            if (rectangle.Contains(art))
            {
                return spot;
            }
        }

        return Spot.None;
    }

    private static void Label(Graphics g, string text, Rectangle area, Color color, int size, StringAlignment align = StringAlignment.Center, string family = "Segoe UI")
    {
        using var font = new Font(family, size, family == "Segoe UI" ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = align,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        g.DrawString(text, font, brush, area, format);
    }

    private void PaintBackdrop(Graphics g)
    {
        g.Clear(Color.FromArgb(5, 13, 23));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var hero = new Rectangle(0, 56, ArtWidth, 550);
        var backdrop = g.Save();
        g.TranslateTransform(ArtWidth, 0);
        g.ScaleTransform(-1, 1);
        g.DrawImage(this.artwork, KnightBounds);
        using var shade = new LinearGradientBrush(hero, Color.FromArgb(6, 16, 29), Color.Transparent, 0f);
        shade.InterpolationColors = new ColorBlend
        {
            Positions = [0, 0.3f, 0.55f, 1],
            Colors = [Color.FromArgb(245, 3, 11, 21), Color.FromArgb(204, 3, 14, 28), Color.Transparent, Color.FromArgb(50, 1, 9, 20)],
        };
        g.FillRectangle(shade, hero);
        g.Restore(backdrop);
        using var fade = new LinearGradientBrush(new Rectangle(0, 427, ArtWidth, 181), Color.Transparent, Color.FromArgb(246, 4, 13, 23), 90f);
        g.FillRectangle(fade, 0, 428, ArtWidth, 178);
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("logo.png")!;
        using var logo = Image.FromStream(stream);
        g.DrawImage(logo, new Rectangle(PanelLeft + 45, 88, 308, 206));
        using var edge = new Pen(Color.FromArgb(55, 114, 151));
        g.DrawRectangle(edge, 1, 1, ArtWidth - 2, ArtHeight - 2);
        g.DrawLine(edge, 0, 56, ArtWidth, 56);
        g.DrawLine(edge, 0, 606, ArtWidth, 606);
        var season = new Rectangle(PanelLeft + 110, 310, PanelWidth - 220, 34);
        g.DrawLine(edge, PanelLeft, 327, season.Left, 327);
        g.DrawLine(edge, season.Right, 327, PanelLeft + PanelWidth, 327);
        Label(g, Labels.GetString("Season")!, season, Ink, 15);
        Label(g, "◆", new Rectangle(16, 620, 36, 52), Ice, 17);
    }

    private void PaintControls(Graphics g, double seconds)
    {
        foreach (var (spot, box) in Spots)
        {
            var active = this.pressed == Spot.None ? spot == this.hovered : spot == this.pressed;
            var accent = spot switch
            {
                Spot.Discord => Color.FromArgb(148, 162, 255),
                Spot.Facebook => Color.FromArgb(95, 166, 255),
                Spot.Close => Color.Salmon,
                _ => Ice,
            };
            if (spot is Spot.Minimize or Spot.Close)
            {
                Label(g, spot == Spot.Close ? "×" : "−", box, active ? accent : Ink, 25);
                continue;
            }

            var phase = active ? seconds - this.hoverStart : seconds + (box.X * 0.003) + (box.Y * 0.005);
            PaintFrame(g, box, accent, spot == Spot.Start, active, spot == this.pressed, phase);
            if (spot == Spot.Server)
            {
                this.PaintServer(g, box);
                continue;
            }

            var title = Labels.GetString(spot.ToString())!;
            if (spot == Spot.Start)
            {
                Label(g, title, box, this.updating ? Muted : Color.White, 26);
                continue;
            }

            var icon = spot switch
            {
                Spot.Settings => "\uE713",
                Spot.Website => "\uE774",
                Spot.Update => "\uE72C",
                _ => string.Empty,
            };
            var x = box.X + 22;
            if (spot == Spot.Facebook)
            {
                using var blue = new SolidBrush(Color.FromArgb(35, 125, 255));
                g.FillEllipse(blue, x, box.Y + 8, 22, 22);
                Label(g, "f", new Rectangle(x, box.Y + 5, 23, 29), Color.White, 21);
            }
            else if (spot == Spot.Discord)
            {
                using var body = new SolidBrush(accent);
                using var eye = new SolidBrush(Color.FromArgb(19, 33, 64));
                var y = box.Y + 10;
                g.FillPolygon(body, new Point[] { new(x, y + 14), new(x + 4, y + 2), new(x + 9, y), new(x + 10, y + 2), new(x + 14, y + 2), new(x + 15, y), new(x + 20, y + 2), new(x + 24, y + 14), new(x + 18, y + 18), new(x + 16, y + 15), new(x + 8, y + 15), new(x + 6, y + 18) });
                g.FillEllipse(eye, x + 6, y + 7, 4, 5);
                g.FillEllipse(eye, x + 14, y + 7, 4, 5);
            }
            else
            {
                Label(g, icon, new Rectangle(x, box.Y, 24, box.Height), accent, 18, StringAlignment.Center, "Segoe MDL2 Assets");
            }

            Label(g, title, new Rectangle(x + 29, box.Y, box.Width - 56, box.Height), Ink, 16, StringAlignment.Near);
        }

        if (!string.IsNullOrEmpty(this.message))
        {
            Label(g, this.message, FooterMessageArea, this.messageIsError ? Color.Salmon : Muted, 16, StringAlignment.Near);
        }
    }

    private static void PaintFrame(Graphics g, Rectangle box, Color accent, bool primary, bool active, bool pressed, double phase)
    {
        var (x, y, r, b) = (box.Left, box.Top, box.Right, box.Bottom);
        Point[] outline = primary
            ? [new(x, b - 10), new(x + 22, y), new(r - 22, y), new(r, b - 10), new(r - 46, b), new(x + 46, b)]
            : [new(x, y + 8), new(x + 8, y), new(r, y), new(r, b - 8), new(r - 8, b), new(x, b)];
        using var fill = new LinearGradientBrush(box, Color.FromArgb(16, 45, 68), Color.FromArgb(4, 15, 29), 90f);
        if (primary)
        {
            fill.InterpolationColors = new ColorBlend
            {
                Positions = [0, 0.55f, 1],
                Colors = [Color.FromArgb(8, 110, 139), Color.FromArgb(2, 30, 48), Color.FromArgb(0, 156, 177)],
            };
            for (var width = 24; width > 2; width -= 4)
            {
                using var glow = new Pen(Color.FromArgb(18 + (int)(9 * Math.Cos(phase * Math.PI / 2.4)), Ice), width);
                g.DrawPolygon(glow, outline);
            }
        }

        g.FillPolygon(fill, outline);
        using var shine = new SolidBrush(Color.FromArgb(primary ? 45 : 22, accent));
        g.FillPolygon(shine, new Point[] { outline[0], outline[1], new(x + (primary ? 62 : 25), y), new(x + (primary ? 29 : 5), b - (primary ? 4 : 0)), outline[^1] });
        if (active)
        {
            using var tint = new SolidBrush(pressed ? Color.FromArgb(80, Color.Black) : Color.FromArgb(46, accent));
            g.FillPolygon(tint, outline);
        }

        if (!pressed)
        {
            FrostLight.PaintReflection(g, box, outline, accent, phase, active);
        }

        using var edge = new Pen(Color.FromArgb(active || primary ? 255 : 146, accent), primary ? 2 : 1);
        g.DrawPolygon(edge, outline);
    }

    private void PaintServer(Graphics g, Rectangle box)
    {
        var (status, color) = this.online switch
        {
            true => ("Online", Color.FromArgb(87, 235, 176)),
            false => ("Offline", Color.Salmon),
            null => ("Checking", Muted),
        };
        Label(g, "\uE839", new Rectangle(box.X + 15, box.Y, 32, box.Height), Ice, 21, StringAlignment.Center, "Segoe MDL2 Assets");
        Label(g, this.settings.Server.Name, new Rectangle(box.X + 53, box.Y, 183, box.Height), Ink, 18, StringAlignment.Near);
        using var dot = new SolidBrush(color);
        g.FillEllipse(dot, box.X + 247, box.Y + 26, 8, 8);
        Label(g, Labels.GetString(status)!, new Rectangle(box.X + 262, box.Y, 94, box.Height), color, 16, StringAlignment.Near);
        Label(g, "\uE70D", new Rectangle(box.Right - 43, box.Y, 32, box.Height), Ice, 16, StringAlignment.Center, "Segoe MDL2 Assets");
    }

    private void ShowMessage(string? text, bool isError)
    {
        this.message = text;
        this.messageIsError = isError;
        this.Invalidate();
    }

    private void UpdateClientMessage()
    {
        if (File.Exists(this.settings.ClientFullPath))
        {
            this.ShowMessage(null, false);
        }
        else
        {
            this.ShowMessage($"Client not found: {this.settings.ClientFullPath}", true);
        }
    }

    private async Task RefreshStatusAsync()
    {
        if (this.checking)
        {
            return;
        }

        this.checking = true;
        try
        {
            var server = this.settings.Server;
            var result = await GameStarter.IsOnlineAsync(server, this.disposing.Token).ConfigureAwait(true);
            if (!this.IsDisposed && ReferenceEquals(server, this.settings.Server) && result != this.online)
            {
                this.online = result;
                this.Invalidate();
            }
        }
        finally
        {
            this.checking = false;
        }
    }

    private void Activate(Spot spot)
    {
        if (this.updating && spot is not (Spot.Minimize or Spot.Website or Spot.Discord or Spot.Facebook))
        {
            return;
        }

        switch (spot)
        {
            case Spot.Minimize:
                this.WindowState = FormWindowState.Minimized;
                break;
            case Spot.Close:
                this.Close();
                break;
            case Spot.Update:
                _ = this.UpdateGameAsync();
                break;
            case Spot.Website:
                OpenUrl(this.settings.WebsiteUrl);
                break;
            case Spot.Discord:
                OpenUrl(this.settings.DiscordUrl);
                break;
            case Spot.Facebook:
                OpenUrl("https://www.facebook.com/profile.php?id=61596894644434");
                break;
            case Spot.Settings:
                this.OpenSettings();
                break;
            case Spot.Server:
                this.ShowServerMenu();
                break;
            case Spot.Start:
                this.StartGame();
                break;
        }
    }

    private void StartGame()
    {
        // Players must not join with an outdated client, so the game starts only after a successful update check.
        if (!this.updated)
        {
            this.ShowMessage("The client is not up to date. Press Update to retry.", true);
            return;
        }

        if (GameStarter.Start(this.settings) is { } error)
        {
            this.ShowMessage(error, true);
            return;
        }

        this.ShowMessage("Starting the game...", false);
        if (this.settings.CloseAfterStart)
        {
            this.Close();
        }
        else
        {
            this.WindowState = FormWindowState.Minimized;
        }
    }

    private async Task UpdateGameAsync()
    {
        if (this.updating)
        {
            return;
        }

        this.updating = true;
        this.updated = false;
        var restarting = false;
        try
        {
            this.ShowMessage("Checking for updates...", false);
            var progress = new Progress<string>(text => this.ShowMessage(text, false));
            restarting = await this.UpdateLauncherAsync(progress);
            if (!restarting)
            {
                await this.UpdateClientAsync(progress);
            }
        }
        catch (Exception ex)
        {
            this.ShowMessage(ex.Message, true);
        }
        finally
        {
            this.updating = false;
        }

        if (restarting)
        {
            this.Close();
        }
    }

    private async Task<bool> UpdateLauncherAsync(IProgress<string> progress)
    {
        _ = Task.Run(LauncherUpdater.CleanUpAsync);
        try
        {
            return await Task.Run(() => LauncherUpdater.TryUpdateAsync(this.settings.WebsiteUrl, progress));
        }
        catch (Exception)
        {
            // This launcher still works, so a failed launcher update must not keep the player from the game.
            // It's tried again at the next start.
            return false;
        }
    }

    private async Task UpdateClientAsync(IProgress<string> progress)
    {
        var root = Path.GetDirectoryName(this.settings.ClientFullPath)!;
        if (GameStarter.IsRunning(this.settings.ClientFullPath))
        {
            // The files of a running game can't be replaced, but another window may start when they are current.
            this.ShowMessage("Checking for updates...", false);
            if (!await Task.Run(() => ClientUpdater.IsCurrentAsync(this.settings.WebsiteUrl, root)))
            {
                this.ShowMessage("An update is ready. Close the game, then press Update.", true);
                return;
            }

            this.updated = true;
            this.ShowMessage("Your client is up to date.", false);
            return;
        }

        var count = await Task.Run(() => ClientUpdater.ApplyAsync(this.settings.WebsiteUrl, root, progress));
        this.updated = true;
        this.ShowMessage(count == 0 ? "Your client is up to date." : $"Updated {count} files. Ready to play.", false);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (this.updating && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    private void OpenSettings()
    {
        var (config, error) = ClientConfig.Load(this.settings.ClientFullPath);
        if (config is null)
        {
            MessageBox.Show(this, error, "Old MU");
            return;
        }

        using var dialog = new SettingsForm(config);
        dialog.ShowDialog(this);
    }

    private void ShowServerMenu()
    {
        var menu = new ContextMenuStrip
        {
            BackColor = Color.FromArgb(7, 20, 34),
            ForeColor = Ink,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 11f),
            Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
        };

        for (var i = 0; i < this.settings.Servers.Count; i++)
        {
            var index = i;
            var server = this.settings.Servers[i];
            var item = new ToolStripMenuItem($"{server.Name}   ({server.Host}:{server.Port})")
            {
                Checked = index == this.settings.SelectedServer,
                ForeColor = Ink,
            };
            item.Click += (_, _) =>
            {
                this.settings.SelectedServer = index;
                this.settings.Save();
                this.online = null;
                this.Invalidate();
                _ = this.RefreshStatusAsync();
            };
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => this.BeginInvoke(menu.Dispose);

        var box = this.ToClient(Spots[Spot.Server]);
        menu.Show(this, new Point(box.Left, box.Bottom));
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Color.FromArgb(15, 62, 89);

        public override Color MenuItemBorder => Color.FromArgb(76, 200, 241);

        public override Color MenuBorder => Color.FromArgb(42, 109, 146);

        public override Color ToolStripDropDownBackground => Color.FromArgb(7, 20, 34);

        public override Color SeparatorDark => Color.FromArgb(35, 72, 98);

        public override Color CheckBackground => Color.FromArgb(15, 62, 89);

        public override Color CheckSelectedBackground => Color.FromArgb(21, 80, 112);
    }

    private static class NativeMethods
    {
        public const int WmNcLButtonDown = 0xA1;
        public const int HtCaption = 0x2;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfo(uint action, uint parameter, out bool value, uint flags);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    }
}
