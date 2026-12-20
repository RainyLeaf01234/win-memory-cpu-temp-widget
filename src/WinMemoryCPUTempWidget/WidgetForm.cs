using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WinMemoryCPUTempWidget.Metrics;
using WinMemoryCPUTempWidget.Native;
using WinMemoryCPUTempWidget.Rendering;

namespace WinMemoryCPUTempWidget;

/// <summary>
/// Borderless, non-activating layered tool window that renders the 232x146 card at the primary
/// monitor's top-right corner. Bottom-most above the desktop by default; click toggles the 3 s
/// white mode; right-click opens the menu. No taskbar button, no tray icon.
/// </summary>
public sealed class WidgetForm : Form
{
    private const int WhiteModeDurationMs = 3000;
    private const float EdgeMarginLogical = 16f;
    private const float DragThresholdLogical = 4f;

    private readonly MetricsEngine _engine;
    private readonly CardRenderer _renderer = new();
    private readonly LayeredSurface _surface = new();
    private readonly System.Windows.Forms.Timer _whiteTimer;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _topMostItem;
    private readonly Action _applyPending;

    private MetricsSample[] _samples = Array.Empty<MetricsSample>();
    private MetricsSample[]? _pendingSamples;
    private int _updateQueued;
    private float _scale = 1f;
    private Size _cardSize = new((int)CardLayout.Width, (int)CardLayout.Height);
    private bool _whiteMode;
    private bool _topMost;
    private bool _paused;
    private bool _sessionLocked;
    private bool _systemSuspended;
    private bool _disposed;
    private bool _pointerDown;
    private bool _dragging;
    private bool _suppressClick;
    private Point _pointerDownPosition;
    private Rectangle _windowStartBounds;
    private bool _swallowMouseUp;
    private IntPtr _mouseHook;
    private NativeMethods.LowLevelMouseProc? _mouseHookProc;

    public WidgetForm(MetricsEngine engine, bool topMost = false, bool startWhite = false)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _topMost = topMost;
        _whiteMode = startWhite;
        _applyPending = ApplyPending;

        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        MinimizeBox = false;
        MaximizeBox = false;
        ControlBox = false;
        Text = "WinMemoryCPUTempWidget";

        _whiteTimer = new System.Windows.Forms.Timer { Interval = WhiteModeDurationMs };
        _whiteTimer.Tick += (_, _) => SetWhiteMode(false);

        (_menu, _topMostItem) = BuildMenu();
        _menu.Closed += (_, _) => DetachMenuHook();

        var placement = ComputePlacement();
        _scale = placement.Scale;
        _cardSize = placement.Bounds.Size;
        Bounds = placement.Bounds;

        _engine.Updated += OnEngineUpdated;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    private (ContextMenuStrip Menu, ToolStripMenuItem TopMostItem) BuildMenu()
    {
        bool zh = UiLanguage.IsChinese;
        var topMostItem = new ToolStripMenuItem(zh ? "始终置顶" : "Always on Top")
        {
            Checked = _topMost,
        };
        topMostItem.Click += (_, _) => ToggleTopMost();

        var pinItem = new ToolStripMenuItem(zh ? "重新贴靠右上角" : "Snap to Top-Right");
        pinItem.Click += (_, _) => RepositionToTopRight();

        var exitItem = new ToolStripMenuItem(zh ? "退出" : "Quit");
        exitItem.Click += (_, _) =>
        {
            if (IsHandleCreated)
                BeginInvoke(new Action(Close));
        };

        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = true,
        };
        menu.Items.Add(topMostItem);
        menu.Items.Add(pinItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);
        return (menu, topMostItem);
    }

    private static (Rectangle Bounds, float Scale) ComputePlacement()
    {
        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        float scale = NativeMethods.GetScaleForPoint(work.Left + work.Width / 2, work.Top + work.Height / 2);
        if (!(scale > 0f) || float.IsNaN(scale) || float.IsInfinity(scale))
            scale = 1f;

        int width = Math.Max(1, (int)Math.Ceiling(CardLayout.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(CardLayout.Height * scale));
        int margin = (int)Math.Round(EdgeMarginLogical * scale);
        var bounds = new Rectangle(work.Right - width - margin, work.Top + margin, width, height);
        return (bounds, scale);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.WTSRegisterSessionNotification(Handle, NativeMethods.NOTIFY_FOR_THIS_SESSION);
        NativeMethods.SetAccent(Handle, _whiteMode ? NativeMethods.ACCENT_DISABLED : NativeMethods.ACCENT_ENABLE_BLURBEHIND);
        RepositionToTopRight();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (!RecreatingHandle)
            NativeMethods.WTSUnRegisterSessionNotification(Handle);
        base.OnHandleDestroyed(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyZOrder();
        if (_whiteMode)
            _whiteTimer.Start();
        _engine.Start();
        // A lock/suspend notification may have arrived between handle creation and Start().
        if (_paused)
            _engine.Pause();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Layered window content is presented through UpdateLayeredWindow; GDI painting is unused.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // See OnPaintBackground.
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _paused)
            return;
        _pointerDown = true;
        _dragging = false;
        // MouseUp always reports Clicks == 1; remember whether this press was a double-click.
        _suppressClick = e.Clicks != 1;
        _pointerDownPosition = Cursor.Position;
        _windowStartBounds = Bounds;
        // A non-activating layered window is not auto-captured on button-down; capture explicitly
        // so moves and the release keep arriving even when the cursor leaves the card.
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pointerDown || (e.Button & MouseButtons.Left) == 0)
            return;

        Point cursor = Cursor.Position;
        int dx = cursor.X - _pointerDownPosition.X;
        int dy = cursor.Y - _pointerDownPosition.Y;
        if (!_dragging)
        {
            int threshold = Math.Max(3, (int)Math.Round(DragThresholdLogical * _scale));
            if (Math.Abs(dx) < threshold && Math.Abs(dy) < threshold)
                return;
            _dragging = true;
        }

        if (!IsHandleCreated || IsDisposed)
            return;

        int newX = _windowStartBounds.X + dx;
        int newY = _windowStartBounds.Y + dy;
        ClampToWorkingArea(ref newX, ref newY, _windowStartBounds.Width, _windowStartBounds.Height);
        NativeMethods.SetWindowPos(Handle, IntPtr.Zero, newX, newY, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            if (AttachMenuHook())
                _menu.Show(Cursor.Position);
            return;
        }
        if (e.Button != MouseButtons.Left)
            return;

        bool wasDragging = _dragging;
        bool wasDown = _pointerDown;
        bool suppressClick = _suppressClick;
        _dragging = false;
        _pointerDown = false;
        _suppressClick = false;
        if (Capture)
            Capture = false;

        if (wasDragging || !wasDown || suppressClick || _paused)
            return;
        // Mirror the reference: only the first click of a single click toggles white mode.
        SetWhiteMode(!_whiteMode);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            _dragging = false;
            _pointerDown = false;
            _suppressClick = false;
        }
    }

    private static void ClampToWorkingArea(ref int x, ref int y, int width, int height)
    {
        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        int maxX = work.Right - width;
        if (maxX < work.Left)
            maxX = work.Left;
        int maxY = work.Bottom - height;
        if (maxY < work.Top)
            maxY = work.Top;
        if (x < work.Left) x = work.Left;
        else if (x > maxX) x = maxX;
        if (y < work.Top) y = work.Top;
        else if (y > maxY) y = maxY;
    }

    /// <summary>
    /// The owner window is non-activating, so a ToolStripDropDown never becomes foreground and
    /// does not dismiss itself on a click outside. A low-level mouse hook catches that first
    /// outside button-down, closes the menu and swallows the whole click (standard menu behavior).
    /// </summary>
    private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_disposed)
        {
            int msg = wParam.ToInt32();
            if (_swallowMouseUp)
            {
                if (IsMouseUpMessage(msg))
                {
                    // Swallow the matching button-up too, so the target app never sees a stray release.
                    _swallowMouseUp = false;
                    if (!_menu.Visible)
                    {
                        IntPtr hook = _mouseHook;
                        _mouseHook = IntPtr.Zero;
                        if (hook != IntPtr.Zero)
                            NativeMethods.UnhookWindowsHookEx(hook);
                    }
                    return (IntPtr)1;
                }
                if (IsMouseDownMessage(msg))
                {
                    _swallowMouseUp = false;
                    if (!_menu.Visible)
                    {
                        IntPtr hook = _mouseHook;
                        _mouseHook = IntPtr.Zero;
                        if (hook != IntPtr.Zero)
                            NativeMethods.UnhookWindowsHookEx(hook);
                        return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
                    }
                }
            }

            if (_menu.Visible && IsMouseDownMessage(msg))
            {
                var info = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                if (!_menu.Bounds.Contains(info.Pt.X, info.Pt.Y))
                {
                    _swallowMouseUp = true;
                    if (IsHandleCreated)
                        BeginInvoke(new Action(() => { if (_menu.Visible) _menu.Close(); }));
                    return (IntPtr)1;
                }
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private static bool IsMouseDownMessage(int msg) => msg is
        NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN or
        NativeMethods.WM_XBUTTONDOWN or NativeMethods.WM_NCLBUTTONDOWN or NativeMethods.WM_NCRBUTTONDOWN or
        NativeMethods.WM_NCMBUTTONDOWN or NativeMethods.WM_NCXBUTTONDOWN;

    private static bool IsMouseUpMessage(int msg) => msg is
        NativeMethods.WM_LBUTTONUP or NativeMethods.WM_RBUTTONUP or NativeMethods.WM_MBUTTONUP or
        NativeMethods.WM_XBUTTONUP or NativeMethods.WM_NCLBUTTONUP or NativeMethods.WM_NCRBUTTONUP or
        NativeMethods.WM_NCMBUTTONUP or NativeMethods.WM_NCXBUTTONUP;

    private bool AttachMenuHook()
    {
        // Always install a fresh hook: Windows silently removes a low-level hook whose callback
        // times out, and a stale non-zero handle would otherwise linger forever.
        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        _mouseHookProc ??= MouseHookProc;
        _mouseHook = NativeMethods.SetWindowsHookExW(
            NativeMethods.WH_MOUSE_LL, _mouseHookProc, NativeMethods.GetModuleHandleW(null), 0);
        // Without the hook an outside click could never dismiss the non-activating menu.
        return _mouseHook != IntPtr.Zero;
    }

    private void DetachMenuHook(bool force = false)
    {
        if (_mouseHook == IntPtr.Zero)
            return;
        // When the menu closed from an outside click, keep the hook until that click's button-up
        // has been swallowed; the hook unhooks itself at that point.
        if (_swallowMouseUp && !force)
            return;
        NativeMethods.UnhookWindowsHookEx(_mouseHook);
        _mouseHook = IntPtr.Zero;
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case NativeMethods.WM_MOUSEACTIVATE:
                m.Result = NativeMethods.MA_NOACTIVATE;
                return;

            case NativeMethods.WM_WINDOWPOSCHANGING:
                if (!_topMost && m.LParam != IntPtr.Zero)
                {
                    var pos = Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(m.LParam);
                    if ((pos.Flags & NativeMethods.SWP_NOZORDER) == 0 && pos.HwndInsertAfter != NativeMethods.HWND_BOTTOM)
                    {
                        pos.HwndInsertAfter = NativeMethods.HWND_BOTTOM;
                        Marshal.StructureToPtr(pos, m.LParam, false);
                    }
                }
                break;

            case NativeMethods.WM_DPICHANGED:
                base.WndProc(ref m);
                RepositionToTopRight();
                m.Result = IntPtr.Zero;
                return;

            case NativeMethods.WM_DISPLAYCHANGE:
                QueueReposition();
                break;

            case NativeMethods.WM_SETTINGCHANGE:
                if (m.WParam.ToInt64() == NativeMethods.SPI_SETWORKAREA)
                    QueueReposition();
                break;

            case NativeMethods.WM_WTSSESSION_CHANGE:
                switch (m.WParam.ToInt32())
                {
                    case NativeMethods.WTS_SESSION_LOCK:
                        _sessionLocked = true;
                        UpdatePausedState();
                        break;
                    case NativeMethods.WTS_SESSION_UNLOCK:
                        _sessionLocked = false;
                        UpdatePausedState();
                        break;
                }
                break;

            case NativeMethods.WM_POWERBROADCAST:
                switch (m.WParam.ToInt32())
                {
                    case NativeMethods.PBT_APMSUSPEND:
                        _systemSuspended = true;
                        UpdatePausedState();
                        break;
                    case NativeMethods.PBT_APMRESUMEAUTOMATIC:
                    case NativeMethods.PBT_APMRESUMESUSPEND:
                        _systemSuspended = false;
                        UpdatePausedState();
                        break;
                }
                break;
        }

        base.WndProc(ref m);
    }

    private void QueueReposition()
    {
        if (!IsHandleCreated || IsDisposed)
            return;
        try
        {
            BeginInvoke(new Action(RepositionToTopRight));
        }
        catch (InvalidOperationException)
        {
            // Also covers ObjectDisposedException; the form handle is gone.
        }
    }

    private void RepositionToTopRight()
    {
        var placement = ComputePlacement();
        _scale = placement.Scale;
        _cardSize = placement.Bounds.Size;

        if (!IsHandleCreated || IsDisposed)
        {
            Bounds = placement.Bounds;
            return;
        }

        Bounds = placement.Bounds;
        ApplyZOrder();
        Present();
    }

    private void ApplyZOrder()
    {
        if (!IsHandleCreated || IsDisposed)
            return;
        NativeMethods.SetWindowPos(
            Handle,
            _topMost ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_BOTTOM,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    private void ToggleTopMost()
    {
        _topMost = !_topMost;
        _topMostItem.Checked = _topMost;
        if (!IsHandleCreated || IsDisposed)
            return;

        if (_topMost)
        {
            ApplyZOrder();
        }
        else
        {
            NativeMethods.SetWindowPos(
                Handle, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            ApplyZOrder();
        }
    }

    private void SetWhiteMode(bool on)
    {
        _whiteTimer.Stop();
        if (_whiteMode == on)
        {
            if (on)
                _whiteTimer.Start();
            return;
        }

        _whiteMode = on;
        if (IsHandleCreated && !IsDisposed)
        {
            NativeMethods.SetAccent(Handle, on ? NativeMethods.ACCENT_DISABLED : NativeMethods.ACCENT_ENABLE_BLURBEHIND);
            Present();
        }

        if (on)
            _whiteTimer.Start();
    }

    private void UpdatePausedState()
    {
        // Lock and suspend are tracked separately: waking while still locked must stay paused
        // until the unlock, which then clears history and samples immediately.
        bool shouldPause = _sessionLocked || _systemSuspended;
        if (shouldPause == _paused)
            return;

        _paused = shouldPause;
        if (_paused)
        {
            if (_menu.Visible)
                _menu.Close();
            SetWhiteMode(false);
            _engine.Pause();
        }
        else
        {
            _engine.Resume();
        }
    }

    private void OnEngineUpdated(MetricsSample[] snapshot)
    {
        Volatile.Write(ref _pendingSamples, snapshot);
        if (_disposed || !IsHandleCreated)
            return;
        if (Interlocked.Exchange(ref _updateQueued, 1) != 0)
            return;

        try
        {
            BeginInvoke(_applyPending);
        }
        catch (InvalidOperationException)
        {
            // Also covers ObjectDisposedException; the form handle is gone.
            Interlocked.Exchange(ref _updateQueued, 0);
        }
    }

    private void ApplyPending()
    {
        Interlocked.Exchange(ref _updateQueued, 0);
        if (_disposed)
            return;

        MetricsSample[]? pending = Volatile.Read(ref _pendingSamples);
        if (pending is null)
            return;
        _samples = pending;
        Present();
    }

    private void Present()
    {
        if (_disposed || !IsHandleCreated)
            return;

        int width = _cardSize.Width;
        int height = _cardSize.Height;
        if (width <= 0 || height <= 0)
            return;

        try
        {
            Graphics g = _surface.BeginFrame(width, height);
            if (!_renderer.Render(g, _scale, _samples, _whiteMode))
                return;
            _surface.EndFrame(Handle, Left, Top);
        }
        catch (Exception ex) when (ex is not StackOverflowException)
        {
            // Skip this frame; the next tick retries, and a failed resize is rebuilt from scratch.
            Debug.WriteLine($"WidgetForm.Present failed: {ex}");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            base.Dispose(disposing);
            return;
        }

        if (disposing)
        {
            _disposed = true;
            _engine.Updated -= OnEngineUpdated;
            DetachMenuHook(force: true);
            _swallowMouseUp = false;
            _whiteTimer.Stop();
            _whiteTimer.Dispose();
            _menu.Dispose();
            _engine.Dispose();
            _surface.Dispose();
            _renderer.Dispose();
        }

        base.Dispose(disposing);
    }
}
