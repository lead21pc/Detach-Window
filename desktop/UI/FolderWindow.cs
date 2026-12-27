using Avalonia.Controls;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>One folder in a window of its own.</summary>
public sealed class FolderWindow : GlassWindow
{
    public FolderWindow(FolderPane pane, WorkspaceCoordinator coordinator, WindowHost host) : base(pane.WindowId, coordinator, host)
    {
        Pane = pane;
        pane.SetHost(this, slot: null);
        Body = pane;
        UpdateTitle();
    }

    public FolderPane Pane { get; }

    protected override IEnumerable<Button> ExtraTools
    {
        get
        {
            var add = Icons.Button("NewWindowButton", Tr("New window"), Icons.Add);
            add.Click += (_, _) => _ = Host.OpenNewWindowAsync(Coordinator.FindWindow(Id)?.Directory);
            yield return add;
        }
    }

    public void UpdateTitle()
    {
        if (Coordinator.FindWindow(Id) is not { } state)
            return;
        var name = PathResolver.NameOf(state.Directory);
        SetTitle(name, $"{name} — FoldCall", state.Directory);
    }

    /// <summary>Gives the pane up, because a control can only live in one window at a time.</summary>
    public void ReleasePane() => Body = null;

    protected override void RecordBounds(WindowBounds bounds, bool maximized)
    {
        if (Coordinator.FindWindow(Id) is { GroupId: null } state)
            Coordinator.UpdateDetachedBounds(Id, maximized ? state.DetachedBounds with { IsMaximized = true } : bounds);
    }

    protected override void OnClosedByUser() => Host.OnFolderWindowClosedByUser(this);
}
