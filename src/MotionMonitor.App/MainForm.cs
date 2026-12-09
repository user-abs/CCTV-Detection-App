using System.Diagnostics;

namespace CctvMonitor.App;

internal sealed class MainForm : Form
{
    private readonly ComboBox _windowSelector = new();
    private readonly Button _refreshButton = new();
    private readonly Button _captureFullButton = new();
    private readonly Button _addRegionButton = new();
    private readonly Button _captureRegionButton = new();
    private readonly Button _captureAllButton = new();
    private readonly Button _removeRegionButton = new();
    private readonly Button _clearRegionsButton = new();
    private readonly Button _saveButton = new();
    private readonly Button _monitorButton = new();
    private readonly Button _openEventsButton = new();
    private readonly CheckBox _alertsEnabled = new()
    {
        Text = "Enable on-screen alerts",
        AutoSize = true,
        Margin = new Padding(6, 7, 8, 0)
    };
    private readonly NumericUpDown _sensitivity = new();
    private readonly NumericUpDown _alertCooldown = new();
    private readonly NumericUpDown _scanInterval = new();
    private readonly ListBox _regionList = new();
    private readonly RegionSelectionPictureBox _preview = new();
    private readonly Label _status = new();
    private readonly WindowsGraphicsCaptureService _captureService = new();
    private readonly MotionEventStore _eventStore = new();
    private readonly MotionDetector _motionDetector = new();
    private List<CameraRegion> _cameraRegions = [];
    private MotionAlertForm? _alertForm;
    private bool _previewShowsRegion;
    private bool _loadingSettings;
    private CancellationTokenSource? _monitorCancellation;
    private Task? _monitorTask;
    private bool _isClosing;

    public MainForm()
    {
        Text = "Motion Monitor - On-screen Alerts";
        MinimumSize = new Size(900, 600);
        Size = new Size(1200, 800);
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        Load += async (_, _) => await InitializeApplicationAsync();
        FormClosing += (_, _) =>
        {
            _isClosing = true;
            _monitorCancellation?.Cancel();
        };
        FormClosed += (_, _) =>
        {
            _preview.Image?.Dispose();
            _alertForm?.Close();
        };
    }

    private void BuildLayout()
    {
        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(12),
            BackColor = SystemColors.Control
        };

        controls.Controls.Add(new Label
        {
            Text = "Window:",
            AutoSize = true,
            Margin = new Padding(0, 8, 8, 0)
        });

        _windowSelector.DropDownStyle = ComboBoxStyle.DropDownList;
        _windowSelector.Width = 380;
        _windowSelector.Margin = new Padding(0, 3, 10, 0);
        _windowSelector.SelectedIndexChanged += (_, _) => UpdateControls();
        controls.Controls.Add(_windowSelector);

        ConfigureButton(_refreshButton, "Refresh windows", (_, _) => RefreshWindows());
        controls.Controls.Add(_refreshButton);

        ConfigureButton(_captureFullButton, "Capture full window", async (_, _) => await CaptureFullWindowAsync());
        controls.Controls.Add(_captureFullButton);

        ConfigureButton(_addRegionButton, "Add camera region", (_, _) => ToggleRegionSelection());
        controls.Controls.Add(_addRegionButton);

        ConfigureButton(_captureRegionButton, "Capture selected region", async (_, _) => await CaptureSelectedRegionAsync());
        controls.Controls.Add(_captureRegionButton);

        ConfigureButton(_captureAllButton, "Capture all regions", async (_, _) => await CaptureAllRegionsAsync());
        controls.Controls.Add(_captureAllButton);

        ConfigureButton(_monitorButton, "Start monitoring", async (_, _) => await ToggleMonitoringAsync());
        controls.Controls.Add(_monitorButton);

        controls.Controls.Add(new Label
        {
            Text = "Scan interval (seconds):",
            AutoSize = true,
            Margin = new Padding(6, 8, 4, 0)
        });
        _scanInterval.Minimum = 2;
        _scanInterval.Maximum = 60;
        _scanInterval.Value = 5;
        _scanInterval.Width = 55;
        controls.Controls.Add(_scanInterval);

        controls.Controls.Add(new Label
        {
            Text = "Sensitivity:",
            AutoSize = true,
            Margin = new Padding(6, 8, 4, 0)
        });
        _sensitivity.Minimum = 1;
        _sensitivity.Maximum = 100;
        _sensitivity.Value = 50;
        _sensitivity.Width = 55;
        _sensitivity.ValueChanged += (_, _) => SaveSettings();
        controls.Controls.Add(_sensitivity);

        _alertsEnabled.Checked = true;
        _alertsEnabled.CheckedChanged += (_, _) => SaveSettings();
        controls.Controls.Add(_alertsEnabled);

        controls.Controls.Add(new Label
        {
            Text = "Alert cooldown (seconds):",
            AutoSize = true,
            Margin = new Padding(6, 8, 4, 0)
        });
        _alertCooldown.Minimum = 5;
        _alertCooldown.Maximum = 60;
        _alertCooldown.Value = 10;
        _alertCooldown.Width = 55;
        _alertCooldown.ValueChanged += (_, _) => SaveSettings();
        controls.Controls.Add(_alertCooldown);

        ConfigureButton(_saveButton, "Save preview PNG", (_, _) => SavePreview());
        controls.Controls.Add(_saveButton);

        ConfigureButton(_openEventsButton, "Open evidence folder", (_, _) => OpenEvidenceFolder());
        controls.Controls.Add(_openEventsButton);

        _regionList.Dock = DockStyle.Fill;
        _regionList.IntegralHeight = false;
        _regionList.SelectedIndexChanged += (_, _) =>
        {
            UpdateRegionOverlays();
            UpdateControls();
        };

        ConfigureButton(_removeRegionButton, "Remove selected", (_, _) => RemoveSelectedRegion());
        ConfigureButton(_clearRegionsButton, "Clear all regions", (_, _) => ClearCameraRegions());
        var regionButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(6)
        };
        regionButtons.Controls.Add(_removeRegionButton);
        regionButtons.Controls.Add(_clearRegionsButton);

        var regionPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        regionPanel.Controls.Add(_regionList);
        regionPanel.Controls.Add(regionButtons);
        regionPanel.Controls.Add(new Label
        {
            Text = "Camera regions",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(4, 4, 4, 8),
            Font = new Font(Font, FontStyle.Bold)
        });

        _preview.Dock = DockStyle.Fill;
        _preview.BackColor = Color.FromArgb(24, 28, 32);
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.SelectionCompleted += OnRegionSelectionCompleted;

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Size = new Size(1000, 600),
            FixedPanel = FixedPanel.Panel1,
            Panel1MinSize = 150,
            Panel2MinSize = 300,
            SplitterDistance = 205
        };
        split.Panel1.Controls.Add(regionPanel);
        split.Panel2.Controls.Add(_preview);

        _status.Dock = DockStyle.Bottom;
        _status.AutoSize = true;
        _status.Padding = new Padding(12, 8, 12, 8);
        _status.Text = "Select the iVMS-4200 window and capture it to configure camera regions.";

        Controls.Add(split);
        Controls.Add(_status);
        Controls.Add(controls);
        UpdateControls();
    }

    private static void ConfigureButton(Button button, string text, EventHandler handler)
    {
        button.Text = text;
        button.AutoSize = true;
        button.Click += handler;
    }

    private async Task InitializeApplicationAsync()
    {
        try
        {
            _cameraRegions = CameraRegionStore.Load();
        }
        catch (Exception exception)
        {
            _cameraRegions = [];
            MessageBox.Show(
                this,
                $"Saved camera regions could not be loaded: {exception.Message}",
                "Camera region settings",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        try
        {
            var settings = MotionSettingsStore.Load();
            _loadingSettings = true;
            _alertsEnabled.Checked = settings.AlertsEnabled;
            _sensitivity.Value = settings.Sensitivity;
            _alertCooldown.Value = settings.AlertCooldownSeconds;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                $"Saved motion alert settings could not be loaded: {exception.Message}",
                "Motion alert settings",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            _loadingSettings = false;
        }

        RefreshRegionList();
        RefreshWindows();
        _status.Text = _cameraRegions.Count == 0
            ? "Capture the full window, then add a region for each camera tile."
            : $"Loaded {_cameraRegions.Count} camera region(s). Select a region or start motion monitoring.";
        UpdateControls();
    }

    private void RefreshWindows()
    {
        var selectedHandle = (_windowSelector.SelectedItem as WindowTarget)?.Handle;
        var windows = WindowCatalog.GetVisibleWindows();
        _windowSelector.DataSource = windows.ToList();
        _windowSelector.DisplayMember = "DisplayName";

        if (selectedHandle != IntPtr.Zero)
        {
            _windowSelector.SelectedItem = windows.FirstOrDefault(window => window.Handle == selectedHandle);
        }

        _status.Text = windows.Count == 0
            ? "No other visible windows with titles were found."
            : $"Found {windows.Count} visible windows. Choose iVMS-4200.";
        UpdateControls();
    }

    private async Task CaptureFullWindowAsync()
    {
        if (_windowSelector.SelectedItem is not WindowTarget target)
        {
            _status.Text = "Select a window before capturing.";
            return;
        }

        SetCaptureControlsEnabled(false);
        _status.Text = $"Capturing the full window \"{target.Title}\"...";
        try
        {
            var image = await _captureService.CaptureWindowAsync(target, CancellationToken.None);
            SetPreviewImage(image, showsRegion: false);
            UpdateRegionOverlays();
            _status.Text = $"Captured {image.Width} x {image.Height}. Add or verify camera regions.";
        }
        catch (Exception exception)
        {
            ShowOperationError("Capture failed", exception);
        }
        finally
        {
            SetCaptureControlsEnabled(true);
        }
    }

    private async Task CaptureSelectedRegionAsync()
    {
        if (_regionList.SelectedItem is not CameraRegion region)
        {
            _status.Text = "Select a camera region first.";
            return;
        }

        if (_windowSelector.SelectedItem is not WindowTarget target)
        {
            _status.Text = "Select a window before capturing.";
            return;
        }

        SetCaptureControlsEnabled(false);
        _status.Text = $"Capturing {region.Name} from \"{target.Title}\"...";
        try
        {
            using var fullImage = await _captureService.CaptureWindowAsync(target, CancellationToken.None);
            var croppedImage = region.Crop(fullImage);
            SetPreviewImage(croppedImage, showsRegion: true);
            _status.Text = $"Captured {region.Name}: {croppedImage.Width} x {croppedImage.Height} pixels.";
        }
        catch (Exception exception)
        {
            ShowOperationError("Capture failed", exception);
        }
        finally
        {
            SetCaptureControlsEnabled(true);
        }
    }

    private async Task CaptureAllRegionsAsync()
    {
        if (_cameraRegions.Count == 0)
        {
            _status.Text = "Add at least one camera region before capturing all.";
            return;
        }

        if (_windowSelector.SelectedItem is not WindowTarget target)
        {
            _status.Text = "Select a window before capturing.";
            return;
        }

        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose where to save one PNG snapshot per camera region.",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SetCaptureControlsEnabled(false);
        try
        {
            _status.Text = $"Capturing {_cameraRegions.Count} camera regions...";
            using var fullImage = await _captureService.CaptureWindowAsync(target, CancellationToken.None);
            var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            foreach (var region in _cameraRegions)
            {
                using var crop = region.Crop(fullImage);
                var fileName = $"{MakeSafeFileName(region.Name)}-{timestamp}.png";
                crop.Save(Path.Combine(dialog.SelectedPath, fileName), System.Drawing.Imaging.ImageFormat.Png);
            }

            var selectedRegion = _regionList.SelectedItem as CameraRegion;
            if (selectedRegion is not null)
            {
                using var preview = selectedRegion.Crop(fullImage);
                SetPreviewImage((Bitmap)preview.Clone(), showsRegion: true);
            }

            _status.Text = $"Saved {_cameraRegions.Count} region snapshots to {dialog.SelectedPath}.";
        }
        catch (Exception exception)
        {
            ShowOperationError("Capture all failed", exception);
        }
        finally
        {
            SetCaptureControlsEnabled(true);
        }
    }

    private async Task ToggleMonitoringAsync()
    {
        if (_monitorTask is { IsCompleted: false })
        {
            _monitorCancellation?.Cancel();
            _status.Text = "Stopping motion monitoring...";
            await _monitorTask;
            return;
        }

        if (_cameraRegions.Count == 0)
        {
            _status.Text = "Add at least one camera region before starting monitoring.";
            return;
        }

        if (_windowSelector.SelectedItem is not WindowTarget target)
        {
            _status.Text = "Select the iVMS window before starting monitoring.";
            return;
        }

        try
        {
            _eventStore.Initialize();
        }
        catch (Exception exception)
        {
            ShowOperationError("Could not initialize local motion event storage", exception);
            return;
        }

        _monitorCancellation?.Dispose();
        _monitorCancellation = new CancellationTokenSource();
        var interval = TimeSpan.FromSeconds((double)_scanInterval.Value);
        var regions = _cameraRegions.ToArray();
        var sensitivity = (int)_sensitivity.Value;
        var alertCooldown = TimeSpan.FromSeconds((double)_alertCooldown.Value);
        _motionDetector.Reset();
        _monitorTask = MonitorLoopAsync(
            target,
            regions,
            interval,
            sensitivity,
            alertCooldown,
            _monitorCancellation.Token);
        UpdateControls();
        _status.Text =
            $"Monitoring {regions.Length} camera region(s) every {interval.TotalSeconds:F0}s. " +
            $"Evidence folder: {_eventStore.EvidenceDirectory}";
        await _monitorTask;
    }

    private async Task MonitorLoopAsync(
        WindowTarget target,
        IReadOnlyList<CameraRegion> regions,
        TimeSpan interval,
        int sensitivity,
        TimeSpan alertCooldown,
        CancellationToken cancellationToken)
    {
        var savedEvents = 0;
        var alertsShown = 0;
        var lastAlertAt = DateTimeOffset.MinValue;
        var lastError = string.Empty;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var scanStarted = Stopwatch.StartNew();
                lastError = string.Empty;
                try
                {
                    using var fullImage = await _captureService.CaptureWindowAsync(target, cancellationToken);
                    var capturedAt = DateTimeOffset.UtcNow;
                    foreach (var region in regions)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            using var crop = region.Crop(fullImage);
                            var motion = await Task.Run(
                                () => _motionDetector.Update(region.Name, crop, sensitivity),
                                cancellationToken);
                            cancellationToken.ThrowIfCancellationRequested();
                            if (!motion.Detected)
                            {
                                continue;
                            }

                            using var annotated = MotionDetector.DrawMotionBounds(crop, motion.Bounds);
                            var shouldAlert = _alertsEnabled.Checked &&
                                (lastAlertAt == DateTimeOffset.MinValue ||
                                 capturedAt - lastAlertAt >= alertCooldown);
                            if (shouldAlert)
                            {
                                ShowAlert(region.Name, motion.ChangedPercent, annotated);
                                lastAlertAt = capturedAt;
                                alertsShown++;
                            }

                            var snapshotPath = _eventStore.SaveEvent(
                                capturedAt,
                                region.Name,
                                annotated,
                                motion.ChangedPercent,
                                motion.Bounds);
                            savedEvents++;
                            Trace.TraceInformation(
                                "Saved motion event for {0} ({1:F1}% changed) to {2}",
                                region.Name,
                                motion.ChangedPercent,
                                snapshotPath);
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            lastError = $"{region.Name}: {exception.Message}";
                            Trace.TraceError("Motion monitoring failed for {0}: {1}", region.Name, exception);
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    lastError = exception.Message;
                    Trace.TraceError("Motion monitoring scan failed: {0}", exception);
                }

                scanStarted.Stop();
                if (!_isClosing && !IsDisposed && !Disposing)
                {
                    _status.Text = string.IsNullOrEmpty(lastError)
                        ? $"Monitoring {regions.Count} region(s). Scans take {scanStarted.Elapsed.TotalSeconds:F1}s; " +
                          $"{savedEvents} motion event(s) saved and {alertsShown} alert(s) shown."
                        : $"Monitoring; last error: {lastError}. Will retry next scan.";
                }

                var delay = interval - scanStarted.Elapsed;
                if (delay > TimeSpan.Zero)
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                }
            }
        }
        finally
        {
            _motionDetector.Reset();
            if (!_isClosing && !IsDisposed && !Disposing)
            {
                _monitorTask = null;
                _monitorCancellation?.Dispose();
                _monitorCancellation = null;
                UpdateControls();
                _status.Text = $"Monitoring stopped. Saved {savedEvents} motion event(s) this session.";
            }
        }
    }

    private void ShowAlert(string regionName, float changedPercent, Bitmap image)
    {
        if (_alertForm is null || _alertForm.IsDisposed)
        {
            _alertForm = new MotionAlertForm();
            _alertForm.FormClosed += (_, _) => _alertForm = null;
        }

        _alertForm.UpdateAlert(regionName, changedPercent, image);
        if (!_alertForm.Visible)
        {
            _alertForm.Show(this);
        }
        else
        {
            _alertForm.BringToFront();
        }
    }

    private void OpenEvidenceFolder()
    {
        try
        {
            _eventStore.Initialize();
            Process.Start(new ProcessStartInfo
            {
                FileName = _eventStore.EvidenceDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            ShowOperationError("Could not open the evidence folder", exception);
        }
    }

    private void ToggleRegionSelection()
    {
        if (_preview.Image is null || _previewShowsRegion)
        {
            _status.Text = "Capture the full window before adding camera regions.";
            return;
        }

        _preview.SelectionMode = !_preview.SelectionMode;
        _addRegionButton.Text = _preview.SelectionMode ? "Cancel region selection" : "Add camera region";
        _status.Text = _preview.SelectionMode
            ? "Drag around one camera tile. The new region will be named and saved automatically."
            : "Region selection canceled.";
    }

    private void OnRegionSelectionCompleted(Rectangle rectangle)
    {
        if (_preview.Image is null)
        {
            return;
        }

        if (rectangle.Width < 8 || rectangle.Height < 8)
        {
            _status.Text = "The selected area is too small. Drag a region at least 8 x 8 pixels.";
            return;
        }

        var name = GetNextRegionName();
        _cameraRegions.Add(CameraRegion.FromPixels(name, rectangle, _preview.Image.Size));
        try
        {
            SaveCameraRegions();
            _preview.SelectionMode = false;
            _addRegionButton.Text = "Add camera region";
            RefreshRegionList(name);
            UpdateRegionOverlays();
            _status.Text = $"{name} saved ({rectangle.Width} x {rectangle.Height} pixels).";
        }
        catch (Exception exception)
        {
            _cameraRegions.RemoveAt(_cameraRegions.Count - 1);
            ShowOperationError("Camera region settings", exception);
        }

        UpdateControls();
    }

    private string GetNextRegionName()
    {
        var number = 1;
        while (_cameraRegions.Any(region => region.Name.Equals($"Camera {number}", StringComparison.OrdinalIgnoreCase)))
        {
            number++;
        }

        return $"Camera {number}";
    }

    private void RemoveSelectedRegion()
    {
        if (_regionList.SelectedItem is not CameraRegion region)
        {
            return;
        }

        var index = _regionList.SelectedIndex;
        _cameraRegions.Remove(region);
        try
        {
            SaveCameraRegions();
            RefreshRegionList();
            _regionList.SelectedIndex = _cameraRegions.Count == 0 ? -1 : Math.Min(index, _cameraRegions.Count - 1);
            UpdateRegionOverlays();
            _status.Text = $"{region.Name} removed.";
        }
        catch (Exception exception)
        {
            _cameraRegions.Insert(index, region);
            RefreshRegionList(region.Name);
            ShowOperationError("Camera region settings", exception);
        }

        UpdateControls();
    }

    private void ClearCameraRegions()
    {
        if (_cameraRegions.Count == 0)
        {
            return;
        }

        var previousRegions = _cameraRegions;
        _cameraRegions = [];
        try
        {
            SaveCameraRegions();
            RefreshRegionList();
            UpdateRegionOverlays();
            _status.Text = "All camera regions cleared.";
        }
        catch (Exception exception)
        {
            _cameraRegions = previousRegions;
            RefreshRegionList();
            UpdateRegionOverlays();
            ShowOperationError("Camera region settings", exception);
        }

        UpdateControls();
    }

    private void SaveCameraRegions() => CameraRegionStore.Save(_cameraRegions);

    private void RefreshRegionList(string? selectedName = null)
    {
        _regionList.DataSource = null;
        _regionList.DataSource = _cameraRegions.ToList();
        _regionList.DisplayMember = nameof(CameraRegion.DisplayName);
        if (selectedName is not null)
        {
            _regionList.SelectedItem = _cameraRegions.FirstOrDefault(region => region.Name == selectedName);
        }
    }

    private void UpdateRegionOverlays()
    {
        if (_preview.Image is null || _previewShowsRegion)
        {
            _preview.SetRegions([], Size.Empty, -1);
            return;
        }

        _preview.SetRegions(_cameraRegions, _preview.Image.Size, _regionList.SelectedIndex);
    }

    private void SetPreviewImage(Bitmap image, bool showsRegion)
    {
        var previousImage = _preview.Image;
        _preview.Image = image;
        previousImage?.Dispose();
        _previewShowsRegion = showsRegion;
        _preview.SetRegions([], Size.Empty, -1);
        _preview.SelectionMode = false;
        _addRegionButton.Text = "Add camera region";
        UpdateControls();
    }

    private void SavePreview()
    {
        if (_preview.Image is null)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = "png",
            FileName = $"motion-capture-{DateTime.Now:yyyyMMdd-HHmmss}.png",
            Filter = "PNG image (*.png)|*.png",
            Title = "Save captured image"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _preview.Image.Save(dialog.FileName, System.Drawing.Imaging.ImageFormat.Png);
            _status.Text = $"Saved captured image to {dialog.FileName}.";
        }
        catch (Exception exception)
        {
            ShowOperationError("Save failed", exception);
        }
    }

    private void SaveSettings()
    {
        if (_loadingSettings)
        {
            return;
        }

        try
        {
            MotionSettingsStore.Save(new MotionMonitorSettings(
                _alertsEnabled.Checked,
                (int)_sensitivity.Value,
                (int)_alertCooldown.Value));
        }
        catch (Exception exception)
        {
            ShowOperationError("Could not save motion alert settings", exception);
        }
    }

    private void ShowOperationError(string title, Exception exception)
    {
        _status.Text = $"{title}: {exception.Message}";
        MessageBox.Show(this, exception.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private static string MakeSafeFileName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = new string(name.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safeName) ? "Camera" : safeName;
    }

    private void SetCaptureControlsEnabled(bool enabled)
    {
        var hasWindow = _windowSelector.SelectedItem is WindowTarget;
        var hasRegions = _cameraRegions.Count > 0;
        var hasSelectedRegion = _regionList.SelectedItem is CameraRegion;
        var monitoring = _monitorTask is { IsCompleted: false };
        var canInteract = enabled && !monitoring;

        _windowSelector.Enabled = canInteract;
        _refreshButton.Enabled = canInteract;
        _captureFullButton.Enabled = canInteract && hasWindow;
        _addRegionButton.Enabled = canInteract && _preview.Image is not null && !_previewShowsRegion;
        _captureRegionButton.Enabled = canInteract && hasWindow && hasSelectedRegion;
        _captureAllButton.Enabled = canInteract && hasWindow && hasRegions;
        _scanInterval.Enabled = canInteract;
        _sensitivity.Enabled = canInteract;
        _alertsEnabled.Enabled = canInteract;
        _alertCooldown.Enabled = canInteract;
        _monitorButton.Text = monitoring ? "Stop monitoring" : "Start monitoring";
        _monitorButton.Enabled = enabled && (monitoring || (hasWindow && hasRegions));
        _removeRegionButton.Enabled = canInteract && hasSelectedRegion;
        _clearRegionsButton.Enabled = canInteract && hasRegions;
        _saveButton.Enabled = canInteract && _preview.Image is not null;
        _openEventsButton.Enabled = enabled;
        _regionList.Enabled = canInteract;
        _preview.Enabled = canInteract;
    }

    private void UpdateControls() => SetCaptureControlsEnabled(true);
}
