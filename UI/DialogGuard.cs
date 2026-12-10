using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FolderWorkspace.UI;

public static class DialogGuard
{
    private static readonly HashSet<XamlRoot> ActiveDialogRoots = new();

    public static async Task<ContentDialogResult?> TryShowAsync(XamlRoot? root, ContentDialog dialog)
    {
        if (root is null || !ActiveDialogRoots.Add(root))
            return null;

        try
        {
            dialog.XamlRoot = root;
            return await dialog.ShowAsync();
        }
        finally
        {
            ActiveDialogRoots.Remove(root);
        }
    }
}
