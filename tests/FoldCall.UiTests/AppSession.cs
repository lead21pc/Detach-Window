using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows.Automation;

namespace FoldCall.UiTests;

/// <summary>One run of the app with its own temporary data folder, plus temporary folders to work in.</summary>
public sealed class AppSession : IDisposable
{
    private const string DataDirectoryVariable = "FOLDCALL_DATA_DIR";

    private readonly string _exe;
    private readonly List<Action> _cleanup = new();
    private Process? _process;

    public AppSession(string exe)
    {
        _exe = exe;
        Root = Directory.CreateTempSubdirectory("fw_ui_").FullName;
        ProfileDirectory = Folder("profile");
    }

    public string Root { get; }
    public string ProfileDirectory { get; }
    public string StatePath => Path.Combine(ProfileDirectory, "state.json");

    public string Folder(string name, params string[] files)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Root, name)).FullName;
        foreach (var file in files)
            File.WriteAllText(Path.Combine(dir, file), file);
        return dir;
    }

    public void OnCleanup(Action action) => _cleanup.Add(action);

    /// <summary>Written the way versions before 0.3 did, so this also checks that their settings are taken over.</summary>
    public void SeedGroupHotkey(uint modifiers, uint virtualKey, params string[] directories) =>
        File.WriteAllText(StatePath, JsonSerializer.Serialize(new
        {
            Hotkeys = new[]
            {
                new
                {
                    Id = Guid.NewGuid(),
                    Name = "Test group",
                    Modifiers = modifiers,
                    VirtualKey = virtualKey,
                    Kind = "SummonGroup",
                    TargetDirectories = directories,
                    GroupLayout = "Horizontal"
                }
            }
        }));

    public void Start(params string[] args)
    {
        _process = Launch(null, args);
    }

    /// <summary>Ends the app without warning, as a crash or a power cut would, and starts it again.</summary>
    public void Restart(params string[] args)
    {
        _process!.Kill();
        _process.WaitForExit(5000);
        _process.Dispose();
        Start(args);
    }

    /// <summary>Starts a second instance, which must hand over to the first and exit.</summary>
    public void StartSecond(string? workingDirectory, params string[] args)
    {
        using var second = Launch(workingDirectory, args);
        if (!second.WaitForExit(15000))
        {
            second.Kill();
            throw new TestFailure("The second instance did not exit.");
        }
    }

    private Process Launch(string? workingDirectory, string[] args)
    {
        var info = new ProcessStartInfo(_exe) { UseShellExecute = false, WorkingDirectory = workingDirectory ?? Root };
        info.Environment[DataDirectoryVariable] = ProfileDirectory;
        info.Environment["FOLDCALL_TRACE"] = TracePath;
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    public List<IntPtr> Windows() => Native.TopLevelWindows(IsAppWindow, _process!.Id);

    private static bool IsAppWindow(string className) => className.StartsWith("Avalonia-", StringComparison.Ordinal);

    public int ProcessId => _process!.Id;

    public AppWindow WaitForWindow(string titleStart)
    {
        var hwnd = Wait.For(
            () => Windows().FirstOrDefault(h => Native.Title(h).StartsWith(titleStart, StringComparison.Ordinal) && Native.Title(h).EndsWith("FoldCall", StringComparison.Ordinal)),
            h => h != IntPtr.Zero,
            $"a window titled '{titleStart}...'",
            timeoutMs: 20000);
        return new AppWindow(hwnd, _process!.Id);
    }

    public AppWindow OpenFolder(string directory)
    {
        if (_process is null)
            Start(directory);
        else
            StartSecond(null, directory);
        return WaitForWindow(Path.GetFileName(directory));
    }

    private string TracePath => Path.Combine(ProfileDirectory, "trace.log");

    public string Describe()
    {
        if (_process is null)
            return "(app not started)";
        if (_process.HasExited)
            return $"(app exited with code 0x{_process.ExitCode:X8})";

        var text = new StringBuilder();
        if (File.Exists(TracePath))
            text.AppendLine("Trace of the app:").AppendLine(File.ReadAllText(TracePath).TrimEnd());
        foreach (var hwnd in Windows())
        {
            text.AppendLine($"Window '{Native.Title(hwnd)}' {Native.GetBounds(hwnd)}");
            AppWindow.Describe(AutomationElement.FromHandle(hwnd), text, 1);
        }
        return text.ToString();
    }

    public void Dispose()
    {
        foreach (var action in Enumerable.Reverse(_cleanup))
            Ignore(action);

        if (_process is not null)
        {
            Ignore(() =>
            {
                _process.Kill();
                _process.WaitForExit(5000);
            });
            _process.Dispose();
        }

        Ignore(() => Directory.Delete(Root, recursive: true));
    }

    private static void Ignore(Action action)
    {
        try
        {
            action();
        }
        catch
        {
            // Cleanup must not hide the result of the test.
        }
    }
}

public sealed class AppWindow(IntPtr hwnd, int processId)
{
    public IntPtr Hwnd { get; } = hwnd;

    private AutomationElement Element => AutomationElement.FromHandle(Hwnd);

    public Bounds Bounds
    {
        get => Native.GetBounds(Hwnd);
        set
        {
            Native.SetBounds(Hwnd, value);
            Wait.Until(() => Native.GetBounds(Hwnd) == value, $"the window to move to {value}, it is at {Native.GetBounds(Hwnd)}");
            Thread.Sleep(300); // Let the app record the new position.
        }
    }

    public string Address => ((ValuePattern)Find("AddressBox").GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
    public string Status => Find("StatusText").Current.Name;

    /// <summary>Everything written in the pane's red error bar, or an empty string while it is closed.</summary>
    public string ErrorBarText
    {
        get
        {
            var bar = Element.FindFirst(TreeScope.Descendants, ById("ErrorBar"));
            return bar is null ? string.Empty : string.Join(" ", TextsIn(bar));
        }
    }

    public List<string> ItemNames => Items().Select(i => i.Current.Name).ToList();

    public List<string> SelectedNames => Items()
        .Where(i => ((SelectionItemPattern)i.GetCurrentPattern(SelectionItemPattern.Pattern)).Current.IsSelected)
        .Select(i => i.Current.Name)
        .ToList();

    public bool IsEnabled(string id) => Find(id).Current.IsEnabled;

    public void Navigate(string text)
    {
        Native.Activate(Hwnd);
        var box = Find("AddressBox");
        box.SetFocus();
        ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
        Native.Press(Native.VK_RETURN);
    }

    public void NavigateAndWait(string directory)
    {
        Navigate(directory);
        Wait.Until(() => Native.Title(Hwnd).StartsWith(Path.GetFileName(directory), StringComparison.Ordinal), $"navigation to {directory}");
    }

    public void Select(params string[] names)
    {
        Native.Activate(Hwnd);
        for (var i = 0; i < names.Length; i++)
        {
            var item = Item(names[i]);
            if (i == 0)
                item.SetFocus();
            var pattern = (SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern);
            if (i == 0)
                pattern.Select();
            else
                pattern.AddToSelection();
        }

        Wait.Until(() => SelectedNames.ToHashSet().SetEquals(names), $"selection of {string.Join(", ", names)}");
    }

    public void Press(params ushort[] chord)
    {
        Native.Activate(Hwnd);
        Native.Press(chord);
    }

    public void Click(string id)
    {
        var element = Find(id);
        Wait.Until(() => element.Current.IsEnabled, $"'{id}' to be enabled");
        ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }

    public void Toggle(string id) => ((TogglePattern)Find(id).GetCurrentPattern(TogglePattern.Pattern)).Toggle();

    public string TextOf(string id) => Find(id).Current.Name;

    public List<string> RowTexts(string name) => TextsIn(Item(name));

    public AutomationElement Item(string name) =>
        Wait.For(() => Items().FirstOrDefault(i => i.Current.Name == name), i => i is not null, $"list item '{name}'")!;

    public (int X, int Y) Center(string id) => CenterOf(Find(id));

    public static (int X, int Y) CenterOf(AutomationElement element)
    {
        var r = element.Current.BoundingRectangle;
        return ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
    }

    private List<AutomationElement> Items()
    {
        var list = Element.FindFirst(TreeScope.Descendants, ById("DetailsListView"));
        return list is null
            ? new()
            : list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
                .Cast<AutomationElement>().ToList();
    }

    /// <summary>Looks in this window first, then in the app's flyouts, which are windows of their own.</summary>
    private AutomationElement Find(string id) => Wait.For(
        () => Element.FindFirst(TreeScope.Descendants, ById(id)) ??
              AutomationElement.RootElement
                  .FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, processId))
                  .Cast<AutomationElement>()
                  .Select(w => w.FindFirst(TreeScope.Descendants, ById(id)))
                  .FirstOrDefault(e => e is not null),
        e => e is not null,
        $"control '{id}'")!;

    private static PropertyCondition ById(string id) => new(AutomationElement.AutomationIdProperty, id);

    private static List<string> TextsIn(AutomationElement element) => element
        .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
        .Cast<AutomationElement>()
        .Select(t => t.Current.Name)
        .Where(t => t.Length > 0)
        .ToList();

    public static void Describe(AutomationElement element, StringBuilder text, int depth)
    {
        if (depth > 14 || text.Length > 12000)
            return;
        foreach (AutomationElement child in element.FindAll(TreeScope.Children, Condition.TrueCondition))
        {
            var c = child.Current;
            text.AppendLine($"{new string(' ', depth * 2)}{c.ControlType.ProgrammaticName["ControlType.".Length..]} id='{c.AutomationId}' name='{c.Name}'");
            Describe(child, text, depth + 1);
        }
    }
}

public static class Wait
{
    public static void Until(Func<bool> condition, string what, int timeoutMs = 10000) =>
        For(condition, ok => ok, what, timeoutMs);

    /// <param name="describe">What to add to the failure, such as the window that did not have what was waited for.</param>
    public static T For<T>(Func<T> read, Func<T, bool> accept, string what, int timeoutMs = 10000, Func<string>? describe = null)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            try
            {
                var value = read();
                if (accept(value))
                    return value;
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                // The UI changed while it was being read; look again.
            }

            if (Environment.TickCount64 > deadline)
                throw new TestFailure($"Timed out waiting for {what}." + (describe is null ? "" : Environment.NewLine + describe()));
            Thread.Sleep(100);
        }
    }
}
