using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using FoldCall.Core;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>
/// The programs that hold one file or folder open, asked for by the user rather than learned from a refused rename. It
/// only looks: it never closes a program or a handle, and finding nobody does not prove that nobody holds it.
/// </summary>
public static class ItemUsersDialog
{
    public static async Task ShowAsync(Window owner, string path, Func<string, Task<IReadOnlyList<ItemUser>>> find)
    {
        var name = PathResolver.NameOf(path);
        var result = new StackPanel { Name = "UsersList", Spacing = 6 };
        var check = new Button { Name = "CheckAgainButton", Content = Tr("Check again"), MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var close = new Button { Name = "CancelButton", Content = Tr("Close"), MinWidth = 90, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        var dialog = new Window
        {
            Title = Tr("Who is using '{0}'", name),
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = owner.Icon,
            Topmost = owner.Topmost,
            Content = new StackPanel
            {
                Margin = new Thickness(18),
                Spacing = 12,
                Children =
                {
                    new SelectableTextBlock { Text = path, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold },
                    new ScrollViewer { MaxHeight = 320, Content = result },
                    new TextBlock { Text = Tr("Programs of another user, or running as administrator, cannot be seen. FoldCall only looks; closing them is up to you."), TextWrapping = TextWrapping.Wrap, Classes = { "subtle" } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { check, close } }
                }
            }
        };

        // Only the latest check is shown, as with a search.
        var round = 0;
        async Task Check()
        {
            var mine = ++round;
            check.IsEnabled = false;
            result.Children.Clear();
            result.Children.Add(new TextBlock { Name = "UsersStatus", Text = Tr("Looking..."), Classes = { "subtle" } });
            var users = await find(path);
            if (mine != round)
                return;
            result.Children.Clear();
            if (users.Count == 0)
                result.Children.Add(new TextBlock { Name = "UsersStatus", Text = Tr("No program was found in this check."), TextWrapping = TextWrapping.Wrap });
            foreach (var user in users)
            {
                var lines = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = $"{user.Program} ({user.ProcessId})", FontWeight = FontWeight.SemiBold } } };
                // For a folder, what the program holds inside it, from the folder on.
                foreach (var inside in user.Paths.Select(p => Path.GetRelativePath(path, p)).Where(p => p != ".").Take(10))
                    lines.Children.Add(new TextBlock { Text = inside, TextTrimming = TextTrimming.PrefixCharacterEllipsis, Classes = { "subtle" } });
                if (user.Paths.Count(p => Path.GetRelativePath(path, p) != ".") is > 10 and var more)
                    lines.Children.Add(new TextBlock { Text = Tr("and {0} more", more - 10), Classes = { "subtle" } });
                result.Children.Add(lines);
            }

            check.IsEnabled = true;
        }

        check.Click += async (_, _) => await Check();
        close.Click += (_, _) => dialog.Close();
        dialog.Opened += async (_, _) => await Check();
        await dialog.ShowDialog(owner);
    }
}
