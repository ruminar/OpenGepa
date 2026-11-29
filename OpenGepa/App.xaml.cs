using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using OpenGepa.Services;

namespace OpenGepa;

public partial class App : System.Windows.Application
{
    public static bool IsExiting { get; private set; }
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private EventWaitHandle? _mcpShutdownEvent;
    private RegisteredWaitHandle? _showRegistration;
    private TrayService? _tray;
    private HwndSource? _hotKeyWindow;
    private McpPipeServer? _mcpPipeServer;
    private int _automaticUpdateCheckStarted;
    private const int WmHotKey = 0x0312;

    public static AppService Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string? portableRoot = null;
        if (ElevatedWindowsMenuHelper.TryRun(e.Args, out var helperExitCode))
        {
            Shutdown(helperExitCode);
            return;
        }
        var hostedTray = e.Args is ["--portable-tray-host", _] && Console.IsInputRedirected;
        if (e.Args is ["--portable", _] || hostedTray)
        {
            portableRoot = Path.GetFullPath(e.Args[1]);
            InstanceIdentity.ConfigureRoot(portableRoot);
        }
        else if (e.Args.Length != 0) { Shutdown(1); return; }
        var dataDirectory = portableRoot is null ? AppContext.BaseDirectory : Path.Combine(portableRoot, "data");
        UiText.LoadPreference(dataDirectory);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceIdentity.ShowEventName);
        _mutex = new Mutex(true, InstanceIdentity.MutexName, out var first);
        if (!first)
        {
            _showEvent.Set();
            Shutdown();
            return;
        }

        try
        {
            _mcpShutdownEvent = new EventWaitHandle(false, EventResetMode.ManualReset, InstanceIdentity.McpShutdownEventName);
            _mcpShutdownEvent.Reset();
            Services = AppService.Create(dataDirectory, AppContext.BaseDirectory);
            Services.Initialize();
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) => ThemePalette.ApplyWindowChrome((Window)sender, Services.Data.Appearance)));
            Services.PrepareLauncher();
            _mcpPipeServer = new McpPipeServer(new McpCoordinator(Services), Dispatcher);
            RegisterShowHotKey();
            _showRegistration = ThreadPool.RegisterWaitForSingleObject(
                _showEvent, (_, _) => Dispatcher.BeginInvoke(Services.ShowLauncher), null, Timeout.Infinite, false);
            Services.StartupService.RepairShortcutIfEnabled();
            Services.Store.MarkLastGood(Services.Data);
            if (hostedTray)
            {
                _ = Task.Run(ListenForTrayCommandsAsync);
            }
            else
            {
                _tray = new TrayService(Services);
                _tray.Show();
            }
            Dispatcher.BeginInvoke(CheckForUpdateOnStartupAsync, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        catch (Exception ex)
        {
            MessageBox.Show(UiText.Format("OpenGepaを開始できませんでした。\n\n{0}", ex.Message), "OpenGepa",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public void ExitApplication()
        => ExitCore(0);

    public void ExitForUpdate()
        => ExitCore(OpenGepa.Update.UpdateLayout.ApplyExitCode);

    private async Task ListenForTrayCommandsAsync()
    {
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput());
            while (await input.ReadLineAsync().ConfigureAwait(false) is { } command)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (IsExiting) return;
                    switch (command)
                    {
                        case "toggle": Services.ShowLauncherFromTray(); break;
                        case "settings": Services.ShowSettings(); break;
                        case "exit": ExitApplication(); break;
                    }
                });
                if (command == "exit") return;
            }
        }
        catch (IOException) { }
        catch (OperationCanceledException) { return; }

        // The fixed launcher closed its private pipe.
        _ = Dispatcher.BeginInvoke(new Action(() => { if (!IsExiting) ExitApplication(); }));
    }

    private async void CheckForUpdateOnStartupAsync()
    {
        if (Interlocked.Exchange(ref _automaticUpdateCheckStarted, 1) != 0) return;
        var profile = UpdateProfile.Load(typeof(App).Assembly); var layout = new UpdateLayout(InstanceIdentity.RootDirectory);
        if (profile is null || !UpdateLayout.Exists(layout.StatePath)) return;
        try
        {
            using var updates = new GitHubUpdates(profile); var current = typeof(App).Assembly.GetName().Version!;
            var candidate = await updates.CheckAsync(new Version(current.Major, current.Minor, current.Build), CancellationToken.None);
            if (candidate is null || MessageBox.Show(UiText.Format("OpenGepa {0} へ更新しますか？\n\n{1}", candidate.Version, candidate.Notes), UiText.Get("アプリの更新"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await updates.StageAsync(candidate, layout, CancellationToken.None);
            ExitForUpdate();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            // 起動時の確認失敗では常駐開始を妨げない。利用者は設定画面から再試行できる。
        }
    }

    private void ExitCore(int exitCode)
    {
        if (IsExiting) return;
        IsExiting = true;
        _mcpShutdownEvent?.Set();
        foreach (var window in Windows.Cast<Window>().ToArray()) window.Close();
        _tray?.Dispose();
        var mcpPipeServer = _mcpPipeServer; _mcpPipeServer = null; mcpPipeServer?.Dispose();
        try { Services.FlushPersistence(); } catch (Exception ex) { MessageBox.Show(UiText.Format("設定の保存に失敗しました。\n\n{0}", ex.Message), "OpenGepa", MessageBoxButton.OK, MessageBoxImage.Error); }
        Shutdown(exitCode);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_hotKeyWindow is not null) { UnregisterHotKey(_hotKeyWindow.Handle, 1); _hotKeyWindow.Dispose(); }
        _showRegistration?.Unregister(null);
        _mcpPipeServer?.Dispose();
        _mcpPipeServer = null;
        _mcpShutdownEvent?.Dispose();
        _showEvent?.Dispose();
        if (_mutex is not null) { try { _mutex.ReleaseMutex(); } catch (ApplicationException) { } _mutex.Dispose(); }
        base.OnExit(e);
    }
    private void RegisterShowHotKey()
    {
        _hotKeyWindow = new HwndSource(new HwndSourceParameters("OpenGepaHotKey") { Width = 0, Height = 0, WindowStyle = 0 });
        _hotKeyWindow.AddHook(HotKeyHook);
        RegisterHotKey(_hotKeyWindow.Handle, 1, 0x0002 | 0x0001, 0x47);
    }
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle, int id);
    private IntPtr HotKeyHook(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled) { if (message == WmHotKey) { Dispatcher.BeginInvoke(Services.ShowLauncher); handled = true; } return IntPtr.Zero; }
}
