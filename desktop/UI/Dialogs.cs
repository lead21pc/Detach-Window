using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static FoldCall.Core.Texts;

namespace FoldCall.UI;

/// <summary>Small questions that block their own window only.</summary>
public static class Dialogs
{
    /// <summary>Null when cancelled.</summary>
    public static async Task<string?> AskTextAsync(Window owner, string title, string text, int selectionLength, string accept)
    {
        var box = new TextBox { Name = "AnswerBox", Text = text, SelectionStart = 0, SelectionEnd = selectionLength };
        return await ShowAsync(owner, title, box, accept, box) ? box.Text : null;
    }

    public static Task<bool> ConfirmAsync(Window owner, string title, string message, string accept) =>
        ShowAsync(owner, title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, accept, null);

    private static async Task<bool> ShowAsync(Window owner, string title, Control content, string accept, Control? focus)
    {
        var acceptButton = new Button { Name = "AcceptButton", Content = accept, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancelButton = new Button { Name = "CancelButton", Content = Tr("Cancel"), MinWidth = 90, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (focus is not null)
            acceptButton.Classes.Add("accent");

        var dialog = new Window
        {
            Title = title,
            Width = 420,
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
                Spacing = 16,
                Children =
                {
                    content,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { acceptButton, cancelButton }
                    }
                }
            }
        };
        acceptButton.Click += (_, _) => dialog.Close(true);
        cancelButton.Click += (_, _) => dialog.Close(false);
        // Text is accepted when Enter comes up again: closing on the way down would leave the rest of that key press to
        // the file list, which opens the selected file on Enter.
        var enterDown = false;
        if (focus is not null)
        {
            focus.KeyDown += (_, e) => enterDown |= e.Key == Key.Enter;
            focus.KeyUp += (_, e) =>
            {
                if (e.Key == Key.Enter && enterDown)
                    dialog.Close(true);
            };
        }

        dialog.Opened += (_, _) => (focus ?? cancelButton).Focus();
        return await dialog.ShowDialog<bool?>(owner) == true;
    }
}
