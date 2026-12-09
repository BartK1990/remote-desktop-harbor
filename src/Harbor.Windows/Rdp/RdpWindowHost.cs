using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;
using Harbor.Core.Rdp;

namespace Harbor.Windows.Rdp;

/// <summary>
/// Harbor's own Remote Desktop window for ordinary connections (SPEC FR-67, ADR-0045): the Remote Desktop ActiveX control
/// of Windows in a normal window that can be resized and maximized without going full screen. While signed in, the remote
/// desktop is resized to the window (as mstsc's dynamic resolution does), so a maximized window gets a desktop of exactly
/// its size. Runs on its own UI thread like the transfer window (FR-65, FR-66).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RdpWindowHost : IRdpWindowHost
{
    private readonly Lazy<string?> _clsid = new(RdpControl.FindClass);

    public bool IsAvailable => _clsid.Value is not null;

    public IRdpSession Open(RdpWindowSettings settings, string? password)
    {
        var clsid = _clsid.Value ?? throw new InvalidOperationException("The Remote Desktop control is not installed on this PC.");
        return RdpControl.OpenWindow("Remote Desktop window",
            closed => new RdpWindowForm(clsid, settings, password, closed), form => form.Session);
    }
}

/// <summary>
/// The connection window: the remote desktop, with a status bar while connecting or disconnected. Once signed in it can go
/// full screen and back (SPEC FR-74, ADR-0053): the window menu's <b>Full screen</b> or Ctrl+Alt+Break; the control's
/// connection bar at the top of the screen (or Ctrl+Alt+Break again) brings the window back.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class RdpWindowForm : Form, IRdpControlEvents
{
    private const int WmSysCommand = 0x0112;
    private const int WmInitMenuPopup = 0x0117;
    private const uint MfString = 0x0, MfGrayed = 0x1, MfSeparator = 0x800;
    private const int FullScreenCommand = 0x0F10; // a window menu command of our own: below 0xF000, low four bits zero

    // Resizing a session is not free (the server redraws the desktop and moves its windows): nothing changes while the
    // border is dragged, and the window has to keep its new size for a while first (SPEC FR-67, ADR-0045).
    private static readonly TimeSpan ResizeDelay = RdpWindowSettings.ResizeDelay;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    // The control takes a resize request without saying whether the session will follow it: a request made before the
    // session is ready for it, or while it still applies the one before, is dropped. Its desktop size event confirms a
    // request; one not confirmed in time is sent again (ADR-0057).
    private static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(4);
    private const int MaxResizeFailures = 6;
    private static readonly Size StartSize = new(1280, 800);

    private readonly RdpWindowSettings _settings;
    private readonly string? _password;
    private readonly RdpControlHost _rdp;
    private readonly Panel _bar = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 6, 10, 6) };
    private readonly Label _status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Button _reconnect = new() { Text = "Reconnect", AutoSize = true, Dock = DockStyle.Right, Visible = false };
    private readonly System.Windows.Forms.Timer _resizeTimer = new() { Interval = (int)ResizeDelay.TotalMilliseconds };
    private readonly System.Windows.Forms.Timer _confirmTimer = new() { Interval = (int)ConfirmTimeout.TotalMilliseconds };
    private bool _signedIn;
    private bool _canResizeSession = true; // false only for a control without the resize method
    private int _resizeFailures; // for the size in _target: a new size starts again from zero
    private bool _forceResize;
    private bool _dragging;
    private bool _scaledToWindow; // smart sizing turned on as a fallback, not by the entry
    private Size _sessionSize; // the remote desktop's size, as the control last reported it
    private Size? _pendingSize; // asked for and not confirmed yet
    private Size _target; // the size the failures count for
    private int _sessionDpi;
    private bool _closing;
    private bool _fullScreen;

    public RdpWindowForm(string clsid, RdpWindowSettings settings, string? password, Task closed)
    {
        _settings = settings;
        _password = password;
        Session = new RdpWindowSession(closed);

        Text = $"{settings.Title} - Remote Desktop Harbor";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(480, 360);
        ShowIcon = false;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = InitialSize(settings);

        _bar.Controls.Add(_status);
        _bar.Controls.Add(_reconnect);
        _reconnect.Click += (_, _) => Connect();
        _resizeTimer.Tick += (_, _) =>
        {
            _resizeTimer.Stop();
            if (_dragging) return; // OnResizeEnd starts it again
            _resizeTimer.Interval = (int)ResizeDelay.TotalMilliseconds;
            ResizeSession(force: _forceResize);
        };
        _confirmTimer.Tick += (_, _) => OnResizeNotConfirmed();

        _rdp = new RdpControlHost(clsid, this) { Dock = DockStyle.Fill };
        ((ISupportInitialize)_rdp).BeginInit();
        Controls.Add(_rdp);
        Controls.Add(_bar);
        ((ISupportInitialize)_rdp).EndInit();
    }

    public RdpWindowSession Session { get; }

    /// <summary>The entry's fixed size when it has one, else a large window; never larger than the screen's work area.</summary>
    private static Size InitialSize(RdpWindowSettings settings)
    {
        var area = Screen.PrimaryScreen?.WorkingArea.Size ?? StartSize;
        var wanted = settings.Resolution is { } r ? new Size(r.Width, r.Height) : StartSize;
        return new Size(Math.Min(wanted.Width, area.Width * 9 / 10), Math.Min(wanted.Height, area.Height * 9 / 10));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            Configure();
            Connect();
        }
        catch (Exception ex)
        {
            ShowBar($"Cannot connect: {ex.Message}", reconnect: true);
        }
    }

    /// <summary>The entry's address, account and redirections; the window's own size (SPEC FR-67).</summary>
    private void Configure()
    {
        var rdp = _rdp.Control;
        rdp.Server = _settings.Host;
        if (_settings.UserName is { } user) rdp.UserName = user;
        if (_settings.Domain is { } domain) rdp.Domain = domain;
        RdpControl.Try(() => rdp.ColorDepth = _settings.ColorDepth);
        RdpControl.Try(() => rdp.FullScreen = false);

        // SPEC FR-74: the control's own full screen, as mstsc's, with its connection bar to minimize or restore the window.
        RdpControl.Try(() => rdp.FullScreenTitle = Text);

        var advanced = RdpControl.Advanced(rdp);
        advanced.RDPPort = _settings.Port;
        RdpControl.Try(() => advanced.RedirectClipboard = _settings.RedirectClipboard);
        RdpControl.Try(() => advanced.RedirectPrinters = _settings.RedirectPrinters);
        RdpControl.Try(() => advanced.RedirectSmartCards = _settings.RedirectSmartCards);
        RdpControl.Try(() => advanced.RedirectDrives = _settings.RedirectDrives);
        RdpControl.Try(() => advanced.EnableCredSspSupport = true);
        RdpControl.Try(() => advanced.AuthenticationLevel = (uint)_settings.AuthenticationLevel);
        RdpControl.Try(() => advanced.EnableAutoReconnect = _settings.AutoReconnect);
        RdpControl.Try(() => advanced.ConnectToAdministerServer = _settings.AdministrativeSession);
        RdpControl.Try(() => advanced.AudioCaptureRedirectionMode = _settings.RecordAudio);
        RdpControl.Try(() => advanced.SmartSizing = _settings.SmartSizing);
        RdpControl.Try(() => advanced.ContainerHandledFullScreen = 0);
        RdpControl.Try(() => advanced.DisplayConnectionBar = true);
        RdpControl.Try(() => advanced.ConnectionBarShowRestoreButton = true);
        RdpControl.Try(() => advanced.ConnectionBarShowMinimizeButton = true);
        RdpControl.Try(() => rdp.SecuredSettings2.KeyboardHookMode = _settings.KeyboardHook);
        RdpControl.Try(() => rdp.SecuredSettings2.AudioRedirectionMode = _settings.Audio);
    }

    private void Connect()
    {
        _reconnect.Visible = false;
        _signedIn = false;
        ShowBar($"Connecting to {_settings.Host}…", reconnect: false);
        var rdp = _rdp.Control;

        // The desktop starts at the window's size (or the entry's fixed size) and follows the window once signed in.
        var size = _settings.DynamicResolution || _settings.Resolution is null
            ? RdpWindowSettings.DesktopSizeFor(_rdp.ClientSize.Width, _rdp.ClientSize.Height + _bar.Height)
            : (_settings.Resolution.Width, _settings.Resolution.Height);
        rdp.DesktopWidth = size.Width;
        rdp.DesktopHeight = size.Height;
        _sessionSize = new Size(size.Width, size.Height);
        _sessionDpi = 0;
        _resizeFailures = 0;
        _pendingSize = null;
        _confirmTimer.Stop();
        RestoreSmartSizing();

        if (!string.IsNullOrEmpty(_password))
        {
            // In memory only, never in a file or on a command line (NFR-12). Set for every attempt: Reconnect needs it too.
            RdpControl.Advanced(rdp).ClearTextPassword = _password;
        }

        rdp.Connect();
        if (!_rdp.HasEvents) HideBar(); // no events from this control: show the desktop as it comes
    }

    public void OnControlConnecting() => ShowBar($"Connecting to {_settings.Host}…", reconnect: false);

    public void OnControlLoginComplete()
    {
        _signedIn = true;
        HideBar();
        _rdp.Focus();
        // Hiding the bar gave the desktop more room, and the server now knows this PC's scale: fit the session once.
        ResizeSession(force: true);
    }

    public void OnControlDisconnected(int reason)
    {
        _resizeTimer.Stop();
        _confirmTimer.Stop();
        _pendingSize = null;
        _signedIn = false;
        _fullScreen = false; // the control leaves full screen when the connection ends
        if (_closing) return;

        // 1 = closed here, 2 = signed out or disconnected in the session: the window closes, as mstsc's does.
        if (reason is 1 or 2)
        {
            BeginInvoke(Close);
            return;
        }

        var error = reason < 0 ? $"The Remote Desktop control failed (error {-reason})." : RdpControl.Describe(_rdp, reason);
        ShowBar($"Disconnected: {error}", reconnect: true);
    }

    // ------------------------------------------------------------------ full screen (SPEC FR-74, ADR-0053)

    /// <summary>Adds <b>Full screen</b> to the window menu (Alt+Space, or right-click the title bar).</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var menu = GetSystemMenu(Handle, false);
        if (menu == IntPtr.Zero) return;
        _ = AppendMenu(menu, MfSeparator, 0, null);
        _ = AppendMenu(menu, MfString, FullScreenCommand, "Full screen\tCtrl+Alt+Break");
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmSysCommand && ((int)m.WParam & 0xFFF0) == FullScreenCommand)
        {
            EnterFullScreen();
            return;
        }

        if (m.Msg == WmInitMenuPopup && GetSystemMenu(Handle, false) is var menu && menu == m.WParam)
        {
            _ = EnableMenuItem(menu, FullScreenCommand, _signedIn ? MfString : MfGrayed); // only once signed in
        }

        base.WndProc(ref m);
    }

    private void EnterFullScreen()
    {
        if (!_signedIn || _fullScreen) return;
        RdpControl.Try(() => _rdp.Control.FullScreen = true);
    }

    public void OnControlFullScreenChanged(bool fullScreen)
    {
        _fullScreen = fullScreen;
        if (!fullScreen)
        {
            Activate();
            _rdp.Focus();
        }

        // The remote desktop takes the size of the screen, or of the window again, once the switch has settled.
        if (!_signedIn) return;
        _forceResize = true;
        ScheduleResize(RetryDelay);
    }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetSystemMenu(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bRevert);

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(IntPtr hMenu, uint uFlags, nint uIDNewItem, string? lpNewItem);

    [LibraryImport("user32.dll")]
    private static partial int EnableMenuItem(IntPtr hMenu, uint uIDEnableItem, uint uEnable);

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (_signedIn) _rdp.Focus(); // keys typed in the window go to the session
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_signedIn || WindowState == FormWindowState.Minimized || _dragging || _fullScreen) return;
        RestartResizeTimer(); // maximized, restored, snapped: wait until it stays that size
    }

    // While the border (or the title bar) is dragged, pausing does not resize the session: only letting go does.
    protected override void OnResizeBegin(EventArgs e)
    {
        base.OnResizeBegin(e);
        _dragging = true;
        if (!_forceResize) _resizeTimer.Stop();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        _dragging = false;
        if (_signedIn && WindowState != FormWindowState.Minimized) RestartResizeTimer();
    }

    private void RestartResizeTimer() => ScheduleResize(ResizeDelay);

    private void ScheduleResize(TimeSpan delay)
    {
        _resizeTimer.Stop();
        _resizeTimer.Interval = (int)delay.TotalMilliseconds;
        _resizeTimer.Start();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (_signedIn) ResizeSession(force: true); // moved to a screen with another scale
    }

    /// <summary>The desktop size for the window (or the screen, in full screen) as it is now.</summary>
    private Size WantedSize()
    {
        var area = _fullScreen ? Screen.FromHandle(Handle).Bounds.Size : _rdp.ClientSize;
        var (width, height) = RdpWindowSettings.DesktopSizeFor(area.Width, area.Height);
        return new Size(width, height);
    }

    /// <summary>
    /// Gives the session a desktop of the window's size (SPEC FR-67). Needs a server that supports resizing (Windows 8.1 /
    /// Server 2012 R2 and later); while it does not take the new size the picture is scaled to the window instead (smart
    /// sizing). An entry with dynamic resolution off keeps its size and its own smart sizing.
    /// </summary>
    private void ResizeSession(bool force)
    {
        if (!_signedIn || _closing || (!_fullScreen && (WindowState == FormWindowState.Minimized || _rdp.ClientSize.Width <= 0))) return;
        if (!_settings.DynamicResolution || !_canResizeSession)
        {
            ScaleToWindow();
            return;
        }

        // One request at a time: its answer (or its time-out) looks at the window again and sends what is still needed.
        if (_pendingSize is not null)
        {
            _forceResize |= force;
            return;
        }

        var size = WantedSize();
        var dpi = DeviceDpi > 0 ? DeviceDpi : 96;
        if (size != _target)
        {
            _target = size;
            _resizeFailures = 0;
        }

        if (!force && _sessionSize == size && _sessionDpi == dpi) return;

        try
        {
            // Physical size in millimetres and the scale of this screen, so text keeps the size it has on this PC.
            var desktopScale = (uint)Math.Clamp(dpi * 100 / 96, 100, 500);
            var deviceScale = desktopScale < 120 ? 100u : desktopScale < 160 ? 140u : 180u;
            _rdp.Control.UpdateSessionDisplaySettings((uint)size.Width, (uint)size.Height, (uint)(size.Width * 254 / (dpi * 10)),
                (uint)(size.Height * 254 / (dpi * 10)), 0u, desktopScale, deviceScale);
            _sessionDpi = dpi;
            _forceResize = false;
            if (_rdp.HasEvents && size != _sessionSize)
            {
                // Wait for the control to report the new size (OnControlDesktopSizeChanged) before believing it.
                _pendingSize = size;
                _confirmTimer.Stop();
                _confirmTimer.Start();
            }
            else
            {
                // Same size (only the scale changed: no size event comes), or a control without events: take its word.
                _sessionSize = size;
                _resizeFailures = 0;
                RestoreSmartSizing();
            }
        }
        catch (COMException) when (++_resizeFailures < MaxResizeFailures)
        {
            // Right after sign-in the session may not take a new size yet: try again, waiting longer each time.
            _forceResize = true;
            ScheduleResize(RetryDelay * (1 << Math.Min(_resizeFailures - 1, 3)));
        }
        catch (COMException)
        {
            // Still refused: scale the picture for now. The next change of the window's size tries again.
            ScaleToWindow();
        }
        catch (Exception ex) when (ex is Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentException)
        {
            // An older control without the method: scale the picture instead; the next connection starts at the window's size.
            _canResizeSession = false;
            ScaleToWindow();
        }
    }

    /// <summary>
    /// The control reports the remote desktop's size: after a resize request, and when the session (re)connects with a
    /// size of its own. A size other than the window's is asked for again, a limited number of times for one size.
    /// </summary>
    public void OnControlDesktopSizeChanged(int width, int height)
    {
        var size = new Size(width, height);
        var asked = _pendingSize;
        _pendingSize = null;
        _confirmTimer.Stop();
        _sessionSize = size;
        if (!_signedIn || _closing || !_settings.DynamicResolution || !_canResizeSession) return;

        if (asked == size)
        {
            _resizeFailures = 0;
            RestoreSmartSizing();
        }
        else if (asked is not null)
        {
            _resizeFailures++; // the server answered with another size: it may not take this one
        }

        FollowUp();
    }

    /// <summary>No answer to a resize request: it was most likely dropped, so it is sent again (a few times).</summary>
    private void OnResizeNotConfirmed()
    {
        _confirmTimer.Stop();
        if (_pendingSize is null) return;
        _pendingSize = null;
        _resizeFailures++;
        FollowUp();
    }

    /// <summary>After an answer or a time-out: resize again if the window (or the scale) wants it and tries are left.</summary>
    private void FollowUp()
    {
        if (!_signedIn || _closing || _dragging) return; // OnResizeEnd looks again
        if (!_fullScreen && (WindowState == FormWindowState.Minimized || _rdp.ClientSize.Width <= 0)) return;

        var size = WantedSize();
        if (size == _sessionSize && !_forceResize) return;
        if (size == _target && _resizeFailures >= MaxResizeFailures)
        {
            ScaleToWindow(); // the session keeps another size: fit its picture; a new window size tries again
            return;
        }

        ScheduleResize(size == _target && _resizeFailures > 0 ? RetryDelay : TimeSpan.FromMilliseconds(200));
    }

    /// <summary>Fallback while the session does not take the window's size: smart sizing fits the desktop into the window.</summary>
    private void ScaleToWindow()
    {
        if (!_settings.DynamicResolution || _settings.SmartSizing || _scaledToWindow) return; // the entry's own choice applies
        _scaledToWindow = true;
        RdpControl.Try(() => RdpControl.Advanced(_rdp.Control).SmartSizing = true);
    }

    /// <summary>The session has the window's size again: the entry's own smart sizing applies.</summary>
    private void RestoreSmartSizing()
    {
        if (!_scaledToWindow) return;
        _scaledToWindow = false;
        RdpControl.Try(() => RdpControl.Advanced(_rdp.Control).SmartSizing = _settings.SmartSizing);
    }

    private void ShowBar(string text, bool reconnect)
    {
        _status.Text = text;
        _reconnect.Visible = reconnect;
        _bar.Visible = true;
    }

    private void HideBar() => _bar.Visible = false;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Disconnects; the session stays on the server, as when mstsc's window is closed.
        _closing = true;
        _resizeTimer.Stop();
        _confirmTimer.Stop();
        try
        {
            if ((int)_rdp.Control.Connected != 0) _rdp.Control.Disconnect();
        }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidOperationException)
        {
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _resizeTimer.Dispose();
            _confirmTimer.Dispose();
            _rdp.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>What the app holds of the connection window: completes when it closes (presence, SPEC FR-33).</summary>
internal sealed class RdpWindowSession(Task closed) : IRdpSession
{
    public Task WaitForExitAsync(CancellationToken cancellationToken = default) => closed.WaitAsync(cancellationToken);
}
