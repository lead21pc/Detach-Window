using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FoldCall.Core;
using FoldCall.Interop;
using FoldCall.Platform;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// A strip under an Open or Save dialog of another program, with the folders open in FoldCall: a click sends the dialog
/// there. It never takes the keyboard from the dialog. The key of a preset does the same while the dialog is in front.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DialogStrip : Window
{
    private readonly WindowHost _host;
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly TextBlock _label = new() { Text = Tr("Go to"), Foreground = Brushes.White, Opacity = 0.75, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _follow;
    private int _told;
    private FileDialogs.ForegroundWatch? _watch;
    private IntPtr _dialog;

    // A dialog box that came to the front may get its file name box only a moment later.
    private IntPtr _maybe;

    public DialogStrip(WindowHost host)
    {
        _host = host;
        Title = "FoldCall dialog strip";
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x24, 0x26, 0x2C)),
            CornerRadius = new CornerRadius(0, 0, 8, 8),
            Padding = new Thickness(8, 5),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    _label,
                    _buttons
                }
            }
        };

        _follow = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal, (_, _) => Follow());
        // Before it is ever shown: neither showing the strip nor a click on it may take the keyboard from the dialog.
        NoActivate();
        Opened += (_, _) => NoActivate();
    }

    /// <summary>The dialog that is in front now, if there is one.</summary>
    public IntPtr Dialog => _dialog != IntPtr.Zero && FileDialogs.IsAlive(_dialog) ? _dialog : IntPtr.Zero;

    public bool IsWatching => _watch?.IsWatching == true;

    public void SetEnabled(bool enabled)
    {
        if (enabled && _watch is null)
        {
            _watch = new FileDialogs.ForegroundWatch(window => Dispatcher.UIThread.Post(() => OnForeground(window)));
            OnForeground(FoldCall.Platform.Foreground.Current);
        }
        else if (!enabled && _watch is not null)
        {
            _watch.Dispose();
            _watch = null;
            Leave();
        }
    }

    /// <summary>Sends the dialog in front to the folder. False when there is none.</summary>
    public bool SendDialogTo(string folder)
    {
        var dialog = Dialog;
        if (dialog == IntPtr.Zero || PathResolver.IsThisPc(folder))
            return false;
        _ = GoAsync(dialog, folder);
        return true;
    }

    // Typed into the name box, a folder that is gone is only a file name to the dialog: a Save dialog then saves a file
    // named after it in the folder above, and closes. So the folder is looked for first, and the dialog is left alone,
    // with the name the user typed, when it is gone.
    private async Task GoAsync(IntPtr dialog, string folder)
    {
        if (!await Task.Run(() => Directory.Exists(folder)))
        {
            TraceLog.Line($"strip: {folder} is gone, the dialog stays");
            Tell(Tr("Not there any more: {0}", PathResolver.NameOf(folder)), folder);
            return;
        }

        await FileDialogs.NavigateAsync(dialog, folder);
    }

    /// <summary>Shows a message in place of "Go to" for a few seconds.</summary>
    private async void Tell(string message, string tip)
    {
        var told = ++_told;
        _label.Text = message;
        _label.Opacity = 1;
        _label.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB4, 0x5A));
        ToolTip.SetTip(_label, tip);
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (told == _told)
            ResetLabel();
    }

    private void ResetLabel()
    {
        _told++;
        _label.Text = Tr("Go to");
        _label.Opacity = 0.75;
        _label.Foreground = Brushes.White;
        ToolTip.SetTip(_label, null);
    }

    private void OnForeground(IntPtr window)
    {
        if (TraceLog.IsOn)
            TraceLog.Line($"strip: in front {window:X} dialog box {FileDialogs.IsDialogBox(window)}, file dialog {FileDialogs.IsFileDialog(window)}");
        if (window == IntPtr.Zero || window == TryGetPlatformHandle()?.Handle)
            return;
        _maybe = IntPtr.Zero;
        if (FileDialogs.IsFileDialog(window))
        {
            Take(window);
        }
        else
        {
            Leave();
            if (FileDialogs.IsDialogBox(window))
                WaitForNameBox(window);
        }
    }

    /// <summary>Looks again for a moment: some dialogs come to the front before their name box is made.</summary>
    private async void WaitForNameBox(IntPtr dialog)
    {
        _maybe = dialog;
        for (var i = 0; i < 30 && _maybe == dialog; i++)
        {
            await Task.Delay(100);
            if (_maybe != dialog || !FileDialogs.Exists(dialog))
                return;
            var isFileDialog = FileDialogs.IsFileDialog(dialog);
            if (TraceLog.IsOn && i % 5 == 0)
                TraceLog.Line($"strip: looking again at {dialog:X}: file dialog {isFileDialog}; {FileDialogs.Describe(dialog)}");
            if (isFileDialog)
            {
                Take(dialog);
                return;
            }
        }

        if (_maybe == dialog)
            _maybe = IntPtr.Zero;
    }

    private void Take(IntPtr dialog)
    {
        _maybe = IntPtr.Zero;
        if (dialog != _dialog)
            ResetLabel();
        _dialog = dialog;
        Fill();
        Follow();
        _follow.Start();
    }



    private void Leave()
    {
        _dialog = IntPtr.Zero;
        _maybe = IntPtr.Zero;
        _follow.Stop();
        if (IsVisible)
            Hide();
    }

    private void Fill()
    {
        if (TraceLog.IsOn)
            TraceLog.Line($"strip: folders {string.Join(" | ", _host.ShownFolders())}; presets {_host.Presets.Count}");
        _buttons.Children.Clear();
        foreach (var folder in _host.ShownFolders().Take(8))
            _buttons.Children.Add(Button(PathResolver.NameOf(folder), folder, folder));
        foreach (var (preset, target) in _host.Presets.Select(p => (p, p.DialogTarget())).Where(p => p.Item2 is { } target && !_host.ShownFolders().Contains(target, PathResolver.Comparer)).Take(6))
            _buttons.Children.Add(Button(preset.Key is { } key ? $"{preset.Name}  {key}" : preset.Name, target!, target!));
    }

    private Button Button(string text, string folder, string tip)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = text, FontSize = 12, Foreground = Brushes.White },
            Padding = new Thickness(8, 2),
            MinHeight = 0,
            Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(5),
            Focusable = false
        };
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, PathResolver.NameOf(folder));
        button.Click += (_, _) =>
        {
            var dialog = Dialog;
            SendDialogTo(folder);
            // Should the strip have got the keyboard all the same, it goes straight back.
            if (dialog != IntPtr.Zero && FoldCall.Platform.Foreground.Current == TryGetPlatformHandle()?.Handle)
                FoldCall.Platform.Foreground.TryReturnTo(dialog);
        };
        return button;
    }

    /// <summary>Stays under the dialog's lower edge, or above its upper edge where there is no room below.</summary>
    private void Follow()
    {
        if (_dialog == IntPtr.Zero || !FileDialogs.Exists(_dialog))
        {
            Leave();
            return;
        }

        // A dialog comes to the front a moment before it shows.
        if (!FileDialogs.IsAlive(_dialog) || FileDialogs.BoundsOf(_dialog) is not { } r)
        {
            if (IsVisible)
                Hide();
            return;
        }

        if (_buttons.Children.Count == 0)
        {
            if (TraceLog.IsOn && !IsVisible)
                TraceLog.Line("strip: nothing to offer");
            if (IsVisible)
                Hide();
            return;
        }

        if (!IsVisible)
        {
            TraceLog.Line($"strip: shown under {r}");
            Show();
        }
        var height = (int)Math.Ceiling(Bounds.Height * DesktopScaling);
        var screen = Screens.ScreenFromPoint(new PixelPoint(r.Left, r.Top));
        var bottom = screen?.WorkingArea.Bottom ?? int.MaxValue;
        // On the inner side of the dialog's frame, which is thicker than it looks.
        var y = r.Bottom - 8 + height <= bottom ? r.Bottom - 8 : r.Top - height;
        var place = new PixelPoint(r.Left + 16, y);
        if (Position != place)
            Position = place;
    }

    private void NoActivate()
    {
        if (TryGetPlatformHandle()?.Handle is { } handle && handle != IntPtr.Zero)
            SetWindowLongPtrW(handle, GWL_EXSTYLE, GetWindowLongPtrW(handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private const long WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")]
    private static extern long GetWindowLongPtrW(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern long SetWindowLongPtrW(IntPtr window, int index, long value);
}
