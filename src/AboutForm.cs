using System.Diagnostics;
using System.Reflection;

namespace KeySwitcher;

/// <summary>Version, project link and the full MIT license (embedded in the exe).</summary>
internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = "About Key Switcher";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Font = new Font("Segoe UI", 9F);
        ClientSize = new Size(560, 520);
        MinimumSize = new Size(420, 360);
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = true;
        Padding = new Padding(14);

        var title = new Label
        {
            Text = $"Key Switcher  v{AppInfo.VersionText}",
            Font = new Font("Segoe UI Semibold", 13F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2),
        };

        var tagline = new Label
        {
            Text = "Switch keyboard language with Left Shift + Right Shift.\n" +
                   "Free and open source under the MIT License. Provided \"as is\", without warranty of any kind.",
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
        };

        var link = new LinkLabel { Text = AppInfo.RepoUrl, AutoSize = true, Margin = new Padding(0, 0, 0, 10) };
        link.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(AppInfo.RepoUrl) { UseShellExecute = true });

        var license = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 9F),
            BackColor = SystemColors.Window,
            Text = ReadLicense(),
            TabStop = false,
        };

        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 10, 0, 0) };
        close.Click += (_, _) => Close();
        AcceptButton = close;
        CancelButton = close;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(tagline, 0, 1);
        layout.Controls.Add(link, 0, 2);
        layout.Controls.Add(license, 0, 3);
        layout.Controls.Add(close, 0, 4);
        Controls.Add(layout);

        Shown += (_, _) => { close.Focus(); license.SelectionLength = 0; };
    }

    static string ReadLicense()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE.txt");
        if (stream == null) return $"MIT License. See {AppInfo.RepoUrl}/blob/main/LICENSE";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}
