using System.Windows;
using Microsoft.Win32;
using OpenGepa.Models;
using OpenGepa.Services;

namespace OpenGepa;

public sealed class PresetVisibilityRow
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public bool IsVisible { get; set; }
}

public partial class SettingsWindow : Window
{
    private readonly AppService _app; private bool _refreshing;
    public SettingsWindow(AppService app)
    {
        InitializeComponent();
        _app = app;
        DisplayLanguageCombo.ItemsSource = UiText.SupportedLanguages.Prepend(
            new UiText.LanguageOption(UiText.SystemLanguage, UiText.Get("Windowsの表示言語に従う"))).ToArray();
        _app.UsageDataChanged += (_, _) => Dispatcher.BeginInvoke(() => RefreshData());
    }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { if (!App.IsExiting) { e.Cancel = true; Hide(); } }
    private void Window_StateChanged(object? sender, EventArgs e) { if (WindowState == WindowState.Minimized) { WindowState = WindowState.Normal; Hide(); } }
    public void RefreshData(string? selectedTabId = null, bool restoreFocus = false)
    {
        Icon = WindowIconService.Load(_app);
        selectedTabId ??= (TabsList.SelectedItem as LauncherTab)?.Id;
        _refreshing = true; StartupCheck.IsChecked = _app.StartupService.IsEnabled; var tabs = _app.Data.Tabs.OrderBy(t => t.Order).ToList(); TabsList.ItemsSource = tabs;
        TabsList.SelectedItem = tabs.FirstOrDefault(tab => tab.Id == selectedTabId);
        DisplayLanguageCombo.SelectedValue = UiText.ReadPreference(_app.Paths.BaseDirectory);
        var appearance = _app.Data.Appearance; ThemeCombo.SelectedValue = appearance.Theme; GroupBackgroundText.Text = appearance.GroupBackgroundColor; GroupForegroundText.Text = appearance.GroupForegroundColor; ItemBackgroundText.Text = appearance.LauncherItemBackgroundColor; ItemForegroundText.Text = appearance.LauncherItemForegroundColor; var custom = appearance.Theme == "custom"; GroupBackgroundText.IsEnabled = custom; GroupForegroundText.IsEnabled = custom; ItemBackgroundText.IsEnabled = custom; ItemForegroundText.IsEnabled = custom; CustomAppearancePanel.IsEnabled = custom;
        GroupIconPath.Text = _app.IconSetService.GetDefaultIcon("group") ?? _app.Data.DefaultIcons.GroupIcon ?? UiText.Get("標準");
        DirectoryIconPath.Text = _app.IconSetService.GetDefaultIcon("directory") ?? _app.Data.DefaultIcons.DirectoryIcon ?? UiText.Get("標準");
        UrlIconPath.Text = _app.IconSetService.GetDefaultIcon("url") ?? _app.Data.DefaultIcons.UrlIcon ?? UiText.Get("標準");
        TrayIconPath.Text = _app.IconSetService.GetOpenGepaIcon() ?? _app.Data.DefaultIcons.TrayIcon ?? UiText.Get("アプリ標準");
        GroupIconDelete.IsEnabled = _app.IconSetService.HasDefaultIcon("group"); DirectoryIconDelete.IsEnabled = _app.IconSetService.HasDefaultIcon("directory"); UrlIconDelete.IsEnabled = _app.IconSetService.HasDefaultIcon("url"); TrayIconDelete.IsEnabled = _app.IconSetService.HasOpenGepaIcon;
        PositionModeCombo.SelectedValue = _app.Data.LauncherWindow.PositionMode;
        FileItemClickCombo.SelectedValue = _app.Data.ItemLaunch.FileItemClickCount.ToString(); DirectoryItemClickCombo.SelectedValue = _app.Data.ItemLaunch.DirectoryItemClickCount.ToString(); UrlItemClickCombo.SelectedValue = _app.Data.ItemLaunch.UrlItemClickCount.ToString();
        WindowsMenuCurrentEditCheck.IsChecked = _app.Data.WindowsMenu.AllowCurrentUserEdit; WindowsMenuAllUsersEditCheck.IsChecked = _app.Data.WindowsMenu.AllowAllUsersEdit;
        FoldersFirstRadio.IsChecked = _app.Data.WindowsMenu.FoldersFirst; ShortcutsFirstRadio.IsChecked = !_app.Data.WindowsMenu.FoldersFirst;
        PresetItemsList.ItemsSource = _app.PresetService.AvailableDefinitions().Select(item => new PresetVisibilityRow { Id = item.Id, Name = $"{string.Join(" / ", item.Group.Split('/').Select(UiText.Get))} / {UiText.Get(item.Name)}", IsVisible = !_app.Data.Presets.HiddenItemIds.Contains(item.Id) }).ToList();
        McpEnabledCheck.IsChecked = _app.Data.Mcp.Enabled; McpLaunchCheck.IsChecked = _app.Data.Mcp.AllowLaunch; McpDescriptionEditCheck.IsChecked = _app.Data.Mcp.AllowDescriptionEdit; McpPermissionsPanel.IsEnabled = _app.Data.Mcp.Enabled;
        McpExecutablePathText.Text = Path.GetFullPath(Path.Combine(InstanceIdentity.RootDirectory, "OpenGepa.Mcp.exe"));
        UsageExclusionsList.ItemsSource = _app.UsageService.GetExclusions();
        _refreshing = false; UpdateMoveButtons();
        if (restoreFocus && TabsList.SelectedItem is LauncherTab selected)
            Dispatcher.BeginInvoke(() => { if (TabsList.ItemContainerGenerator.ContainerFromItem(selected) is System.Windows.Controls.ListBoxItem item) item.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
    }
    private void StartupCheck_Changed(object sender, RoutedEventArgs e) { if (_refreshing) return; try { _app.StartupService.SetEnabled(StartupCheck.IsChecked == true); } catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); RefreshData(); } }
    private void DisplayLanguageCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_refreshing || !IsLoaded || DisplayLanguageCombo.SelectedValue is not string language) return;
        try { UiText.SavePreference(_app.Paths.BaseDirectory, language); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error);
            RefreshData();
        }
    }

    private async void CheckForUpdate_Click(object sender, RoutedEventArgs e)
    {
        var profile = UpdateProfile.Load(typeof(App).Assembly); var layout = new OpenGepa.Update.UpdateLayout(InstanceIdentity.RootDirectory);
        if (profile is null || !OpenGepa.Update.UpdateLayout.Exists(layout.StatePath)) { MessageBox.Show(UiText.Get("署名済みポータブル版でのみ自動更新を利用できます。初回はOpenGepa 0.5.0以降の配布ZIPを手動で展開してください。"), UiText.Get("アプリの更新"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        UpdateCheckButton.IsEnabled = false;
        try
        {
            using var updates = new GitHubUpdates(profile); var current = typeof(App).Assembly.GetName().Version!; var candidate = await updates.CheckAsync(new Version(current.Major, current.Minor, current.Build), CancellationToken.None);
            if (candidate is null) { MessageBox.Show(UiText.Format("現在の版 {0}.{1}.{2} は最新版です。", current.Major, current.Minor, current.Build), UiText.Get("アプリの更新"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (MessageBox.Show(UiText.Format("OpenGepa {0} へ更新しますか？\n\n{1}", candidate.Version, candidate.Notes), UiText.Get("アプリの更新"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            UpdateCheckButton.Content = UiText.Get("更新を準備中…"); await updates.StageAsync(candidate, layout, CancellationToken.None); ((App)System.Windows.Application.Current).ExitForUpdate();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException or OperationCanceledException)
        { MessageBox.Show(ex.Message, UiText.Get("アプリの更新を完了できません"), MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { if (IsLoaded) { UpdateCheckButton.Content = UiText.Get("アプリの更新を確認"); UpdateCheckButton.IsEnabled = true; } }
    }
    private void ThemeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_refreshing || ThemeCombo.SelectedValue is not string theme) return;
        Commit(data => data.Appearance.Theme = theme);
    }
    private void ApplyAppearance_Click(object sender, RoutedEventArgs e)
    {
        Commit(data =>
        {
            data.Appearance.GroupBackgroundColor = GroupBackgroundText.Text; data.Appearance.GroupForegroundColor = GroupForegroundText.Text;
            data.Appearance.LauncherItemBackgroundColor = ItemBackgroundText.Text; data.Appearance.LauncherItemForegroundColor = ItemForegroundText.Text;
        });
    }
    private void ItemClickCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_refreshing || sender is not System.Windows.Controls.ComboBox combo || !int.TryParse(combo.SelectedValue?.ToString(), out var count)) return;
        Commit(data => { if (combo == FileItemClickCombo) data.ItemLaunch.FileItemClickCount = count; else if (combo == DirectoryItemClickCombo) data.ItemLaunch.DirectoryItemClickCount = count; else data.ItemLaunch.UrlItemClickCount = count; });
    }
    private void DefaultIcon_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string kind) return;
        var dialog = new OpenFileDialog { Title = UiText.Get("既定アイコン"), Filter = UiText.Get("画像|*.png;*.jpg;*.jpeg;*.bmp;*.ico") };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (kind == "tray")
            {
                if (_app.IconSetService.HasOpenGepaIcon && MessageBox.Show(UiText.Get("iconSet/OpenGepa.ico は既にあります。置き換えますか？"), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _app.IconSetService.SetOpenGepaIcon(dialog.FileName); Commit(data => data.DefaultIcons.TrayIcon = null); return;
            }
            if (_app.IconSetService.HasDefaultIcon(kind) && MessageBox.Show(UiText.Format("iconSet/{0}_default.png は既にあります。置き換えますか？", kind), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _app.IconSetService.SetDefaultIcon(kind, dialog.FileName);
            Commit(data => { if (kind == "group") data.DefaultIcons.GroupIcon = null; else if (kind == "directory") data.DefaultIcons.DirectoryIcon = null; else if (kind == "url") data.DefaultIcons.UrlIcon = null; });
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void DefaultIcon_Delete(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string kind) return;
        var relative = kind == "tray" ? "iconSet/OpenGepa.ico" : $"iconSet/{kind}_default.png";
        if (MessageBox.Show(UiText.Format("既存のアイコンファイル「{0}」を削除し、標準アイコンへ戻しますか？", relative), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            if (kind == "tray") { _app.IconSetService.DeleteOpenGepaIcon(); Commit(data => data.DefaultIcons.TrayIcon = null); }
            else { _app.IconSetService.DeleteDefaultIcon(kind); Commit(data => { if (kind == "group") data.DefaultIcons.GroupIcon = null; else if (kind == "directory") data.DefaultIcons.DirectoryIcon = null; else if (kind == "url") data.DefaultIcons.UrlIcon = null; }); }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void Visibility_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LauncherTab tab) return; var visible = ((System.Windows.Controls.CheckBox)sender).IsChecked == true;
        Commit(data =>
        {
            data.Tabs.First(t => t.Id == tab.Id).IsVisible = visible;
            if (!visible && data.SelectedTabId == tab.Id) data.SelectedTabId = data.Tabs.Where(t => t.IsVisible).OrderBy(t => t.Order).FirstOrDefault()?.Id;
        });
    }
    private void PositionModeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_refreshing || PositionModeCombo.SelectedValue is not string mode) return;
        Commit(data => data.LauncherWindow.PositionMode = mode);
    }
    private void WindowsMenuEdit_Changed(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        Commit(data => { data.WindowsMenu.AllowCurrentUserEdit = WindowsMenuCurrentEditCheck.IsChecked == true; data.WindowsMenu.AllowAllUsersEdit = WindowsMenuAllUsersEditCheck.IsChecked == true; });
    }
    private void WindowsMenuSort_Changed(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        Commit(data => data.WindowsMenu.FoldersFirst = FoldersFirstRadio.IsChecked == true);
    }
    private void PresetVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (_refreshing || (sender as FrameworkElement)?.DataContext is not PresetVisibilityRow row) return;
        var visible = ((System.Windows.Controls.CheckBox)sender).IsChecked == true;
        Commit(data => { if (visible) data.Presets.HiddenItemIds.Remove(row.Id); else data.Presets.HiddenItemIds.Add(row.Id); });
    }
    private void RestorePresets_Click(object sender, RoutedEventArgs e) => Commit(data => data.Presets.HiddenItemIds.Clear());
    private void McpSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_refreshing) return;
        Commit(data => { data.Mcp.Enabled = McpEnabledCheck.IsChecked == true; data.Mcp.AllowLaunch = McpLaunchCheck.IsChecked == true; data.Mcp.AllowDescriptionEdit = McpDescriptionEditCheck.IsChecked == true; });
    }
    private void CopyMcpPath_Click(object sender, RoutedEventArgs e)
    {
        try { System.Windows.Clipboard.SetText(McpExecutablePathText.Text); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void Up_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void Down_Click(object sender, RoutedEventArgs e) => Move(1);
    private void Move(int delta) { if (TabsList.SelectedItem is not LauncherTab tab) return; var ordered = _app.Data.Tabs.OrderBy(x => x.Order).ToList(); var i = ordered.FindIndex(x => x.Id == tab.Id); var j = i + delta; if (j < 0 || j >= ordered.Count) return; var other = ordered[j]; Commit(data => { var a = data.Tabs.First(x => x.Id == tab.Id); var b = data.Tabs.First(x => x.Id == other.Id); (a.Order, b.Order) = (b.Order, a.Order); }, tab.Id, true); }
    private void DeleteTab_Click(object sender, RoutedEventArgs e)
    {
        if (TabsList.SelectedItem is not LauncherTab tab || !LauncherTabDeletionRules.CanDelete(tab)) return;
        if (MessageBox.Show(LauncherTabDeletionRules.ConfirmationMessage(tab), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Commit(data => LauncherTabDeletionRules.TryDelete(data, tab.Id));
    }
    private void TabsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) { if (!_refreshing) UpdateMoveButtons(); }
    private void UpdateMoveButtons()
    {
        var ordered = _app.Data.Tabs.OrderBy(tab => tab.Order).ToList(); var selected = TabsList.SelectedItem as LauncherTab; var index = selected is null ? -1 : ordered.FindIndex(tab => tab.Id == selected.Id);
        UpButton.IsEnabled = index > 0; DownButton.IsEnabled = index >= 0 && index < ordered.Count - 1; DeleteTabButton.IsEnabled = selected is not null && LauncherTabDeletionRules.CanDelete(selected);
    }
    private void Save_Click(object sender, RoutedEventArgs e) { var d = new SaveFileDialog { Filter = "OpenGepa Profile|*.ogp", FileName = $"OpenGepaProfile_{DateTime.Now:yyyyMMdd_HHmmssff}.ogp" }; if (d.ShowDialog(this) == true) try { _app.ProfileService.Save(d.FileName); MessageBox.Show(UiText.Get("Profileを保存しました。"), "OpenGepa"); } catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); } }
    private void Load_Click(object sender, RoutedEventArgs e) { var d = new OpenFileDialog { Filter = "OpenGepa Profile|*.ogp" }; if (d.ShowDialog(this) != true || MessageBox.Show(UiText.Get("現在の設定をProfileで置き換えますか？\n\nProfileには実行ファイル、スクリプト、ショートカットへの参照が含まれることがあります。信頼できるProfileだけを読み込んでください。"), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return; try { _app.ReplaceData(_app.ProfileService.Load(d.FileName)); RefreshData(); } catch (Exception ex) { MessageBox.Show(ex.Message, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); } }
    private void ClearHistory_Click(object sender, RoutedEventArgs e) { if (MessageBox.Show(UiText.Get("起動履歴をすべて削除しますか？\nこの操作は元に戻せません。"), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) ApplyUsageChange(_app.UsageService.TryClearHistory); }
    private void ClearFrequency_Click(object sender, RoutedEventArgs e) { if (MessageBox.Show(UiText.Get("使用頻度をすべてリセットしますか？\nこの操作は元に戻せません。"), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) ApplyUsageChange(_app.UsageService.TryClearFrequency); }
    private void ClearUsage_Click(object sender, RoutedEventArgs e) { if (MessageBox.Show(UiText.Get("起動履歴と使用頻度をすべて削除しますか？\nこの操作は元に戻せません。"), "OpenGepa", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) ApplyUsageChange(_app.UsageService.TryClearAll); }
    private void RemoveExclusion_Click(object sender, RoutedEventArgs e) { if (UsageExclusionsList.SelectedItem is UsageExclusionView row) ApplyUsageChange((out string error) => _app.UsageService.TryRemoveExclusion(row.Key, out error)); }
    private void ApplyUsageChange(TryUsageChange change) { if (!change(out var error)) MessageBox.Show(error, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); RefreshData(); }
    private delegate bool TryUsageChange(out string error);
    private void Ok_Click(object sender, RoutedEventArgs e) => Hide();
    private void Commit(Action<OpenGepaData> action, string? selectedTabId = null, bool restoreFocus = false) { if (!_app.TryCommit(action, out var error)) MessageBox.Show(error, "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); RefreshData(selectedTabId, restoreFocus); }
}
