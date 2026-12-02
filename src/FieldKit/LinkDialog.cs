namespace FieldKit;

/// <summary>Enter the one-time code from /fieldkit link in the regiment's Discord.</summary>
sealed class LinkDialog : Form
{
    public LinkDialog(FieldKitApp app)
    {
        Text = "Link FieldKit to your regiment";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.FromArgb(14, 15, 15); ForeColor = Color.FromArgb(236, 236, 230); Font = new Font("Segoe UI", 9.5f);
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(18), WrapContents = false };
        stack.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(0, 0, 0, 10),
            Text = "1. In your regiment's Discord server, type /fieldkit link.\n2. Enter the code it shows you (only you can see it) below.\n\n" +
                   "FieldKit then sends stockpiles you copy to your regiment's list in Discord, with your name. You can be linked to one regiment at a time."
        });
        var code = new TextBox { Width = 200, CharacterCasing = CharacterCasing.Upper, MaxLength = 12, Font = new Font("Consolas", 14f), BackColor = Color.FromArgb(26, 28, 28), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "ABCD-EFGH" };
        var error = new Label { AutoSize = true, MaximumSize = new Size(380, 0), ForeColor = Color.FromArgb(240, 180, 80), Margin = new Padding(0, 8, 0, 0) };
        var link = new Button { Text = "Link", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 39, 38), Margin = new Padding(0, 10, 8, 0) };
        var cancel = new Button { Text = "Cancel", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(36, 39, 38), Margin = new Padding(0, 10, 0, 0), DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        buttons.Controls.AddRange([link, cancel]);
        stack.Controls.AddRange([code, error, buttons]);
        Controls.Add(stack);
        AcceptButton = link; CancelButton = cancel;
        link.Click += async (_, _) =>
        {
            if (code.Text.Trim().Length < 8) { error.Text = "Enter the 8-character code from /fieldkit link."; return; }
            link.Enabled = false; error.Text = "Linking…";
            var problem = await app.LinkRegiment(code.Text);
            if (problem is null) { DialogResult = DialogResult.OK; Close(); return; }
            error.Text = problem; link.Enabled = true;
        };
    }
}
