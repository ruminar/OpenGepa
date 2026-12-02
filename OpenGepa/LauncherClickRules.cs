using System.Windows.Input;
using OpenGepa.Models;

namespace OpenGepa;

/// <summary>ランチャー項目のマウス操作を判定します。</summary>
public static class LauncherClickRules
{
    public static bool BlocksMouseAction(ModifierKeys modifiers) => (modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != ModifierKeys.None;

    public static bool ShouldLaunch(LauncherNode item, ItemLaunchSettings settings, int clickCount)
    {
        var target = item is UsageDisplayItem usage ? usage.IsAvailable ? usage.CurrentItem : null : item;
        return clickCount > 0 && target is not null &&
            clickCount == (target is WindowsMenuShortcutItem or StoreAppItem or PresetItem ? 1 : settings.GetClickCount(target));
    }
}

/// <summary>Windowsが判定した連続クリックを、完了した同じ項目へのクリックだけで数えます。</summary>
public sealed class LauncherClickSequence
{
    private (string? TabId, string ItemId, int WindowsCount, int ItemCount)? _previous;

    public int Complete(string? tabId, string itemId, int windowsCount)
    {
        var itemCount = 1;
        // Windows can continue counting across adjacent rows, or count input the tree never handled.
        if (windowsCount > 1 && _previous is { } last &&
            last.WindowsCount == windowsCount - 1 && last.TabId == tabId && last.ItemId == itemId)
            itemCount = last.ItemCount + 1;

        _previous = (tabId, itemId, windowsCount, itemCount);
        return itemCount;
    }

    public void Reset() => _previous = null;
}
