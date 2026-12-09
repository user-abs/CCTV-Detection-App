namespace CctvMonitor.App;

internal sealed class MotionAlertForm : Form
{
    private readonly PictureBox _picture = new()
    {
        Dock = DockStyle.Fill,
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(24, 28, 32)
    };
    private readonly Label _summary = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        Padding = new Padding(12, 8, 12, 8),
        Font = new Font(SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont, FontStyle.Bold)
    };

    public MotionAlertForm()
    {
        Text = "Motion alert";
        MinimumSize = new Size(500, 380);
        Size = new Size(720, 560);
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = false;

        var closeButton = new Button
        {
            Text = "Close",
            Dock = DockStyle.Bottom,
            Height = 34
        };
        closeButton.Click += (_, _) => Close();

        Controls.Add(_picture);
        Controls.Add(_summary);
        Controls.Add(closeButton);
        FormClosed += (_, _) => _picture.Image?.Dispose();
    }

    public void UpdateAlert(string regionName, float changedPercent, Bitmap image)
    {
        var previousImage = _picture.Image;
        _picture.Image = (Bitmap)image.Clone();
        previousImage?.Dispose();
        _summary.Text = $"{regionName}: motion detected ({changedPercent:F1}% of the sampled area changed).";
    }
}
