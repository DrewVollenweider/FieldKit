using FieldKit.Core;
using QRCoder;

namespace FieldKit;

/// <summary>
/// "FieldKit Mobile": turn the phone link on or off, and show the QR code a phone scans to
/// pair. The code holds this PC's home-network addresses and the pairing key.
/// </summary>
sealed class PhoneWindow : Form
{
    private readonly FieldKitApp app;
    private readonly CheckBox allow = new() { Text = "Let FieldKit Mobile sync on this Wi-Fi", AutoSize = true, ForeColor = Theme.Ink, Font = Theme.Strong, Margin = new Padding(0, 0, 0, 6) };
    private readonly PictureBox code = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Margin = new Padding(0, 8, 0, 8) };
    private readonly Label state = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body, Margin = new Padding(0, 0, 0, 6) };
    private readonly Label addresses = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 0, 0, 10) };
    private readonly Button newCode = Buttons.Make("Make a new code");
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 5000 };

    public PhoneWindow(FieldKitApp app)
    {
        this.app = app;
        Text = "FieldKit Mobile";
        using (var icon = typeof(PhoneWindow).Assembly.GetManifestResourceStream("fieldkit.ico")!) Icon = new Icon(icon);
        BackColor = Theme.Surface; ForeColor = Theme.Ink; Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(this.S(20));

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Theme.Surface };
        stack.Controls.Add(new FontText("FIELDKIT MOBILE", Theme.Dot, 22, Theme.Ink) { Margin = new Padding(0, 0, 0, 10) });
        stack.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(this.S(360), 0), ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 12),
            Text = "See your stockpiles on your phone. Your phone and this PC need to be on the same Wi-Fi. " +
                   "Stockpiles go straight from this PC to the phone, encrypted with the code below; nothing goes through the internet."
        });
        stack.Controls.Add(allow);
        code.Size = new Size(this.S(260), this.S(260));
        stack.Controls.Add(code);
        stack.Controls.Add(state);
        stack.Controls.Add(addresses);
        stack.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(this.S(360), 0), ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 0, 0, 12),
            Text = "If Windows asks whether FieldKit may use the network, allow it on private networks. " +
                   "Anyone who scans this code can see your stockpiles: make a new code to unpair every phone."
        });
        stack.Controls.Add(newCode);
        Controls.Add(stack);

        allow.Checked = app.Settings.Mobile;
        allow.CheckedChanged += (_, _) => { app.SetMobile(allow.Checked); Render(); };
        newCode.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Make a new pairing code? Phones paired with the old one stop syncing until they scan the new code.", "FieldKit Mobile",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            app.NewMobileKey(); Render();
        };
        tick.Tick += (_, _) => ShowState();
        Shown += (_, _) => { Render(); tick.Start(); };
        FormClosed += (_, _) => tick.Dispose();
    }

    /// <summary>For the self-test: the pairing link the QR code shows, or null when the link is off.</summary>
    internal string? PairingLink { get; private set; }

    private void Render()
    {
        var on = app.Mobile is not null;
        var hosts = MobilePairing.LocalAddresses();
        PairingLink = on && hosts.Count > 0 ? MobilePairing.Uri(app.MobileKey(), hosts, app.Mobile!.Port, Environment.MachineName) : null;
        code.Image?.Dispose();
        code.Image = PairingLink is null ? null : Qr(PairingLink);
        code.Visible = PairingLink is not null;
        newCode.Enabled = on;
        addresses.Text = on ? (hosts.Count > 0 ? $"This PC: {string.Join(", ", hosts)} · port {app.Mobile!.Port}" : "") : "";
        ShowState();
    }

    private void ShowState()
    {
        if (app.MobileError is { } error) { state.Text = error; state.ForeColor = Theme.SignalInk; return; }
        if (app.Mobile is null) { state.Text = "Off. Turn it on to show the pairing code."; state.ForeColor = Theme.Muted; return; }
        if (MobilePairing.LocalAddresses().Count == 0) { state.Text = "This PC isn't on a home network right now."; state.ForeColor = Theme.Aging; return; }
        var last = app.Mobile.LastSync;
        state.Text = last is null ? "Scan this code in FieldKit Mobile." : $"Phone synced {Age.Ago(DateTimeOffset.Now - last.Value)}.";
        state.ForeColor = last is null ? Theme.Ink : Theme.Fresh;
    }

    internal static Bitmap Qr(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8, [0, 0, 0], [255, 255, 255], drawQuietZones: true);
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }
}
