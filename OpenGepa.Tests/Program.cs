using System.Collections.ObjectModel;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenGepa;
using OpenGepa.McpProtocol;
using OpenGepa.Models;
using OpenGepa.Services;
using OpenGepa.Update;

WithStore((paths, _) =>
{
    UiText.SavePreference(paths.BaseDirectory, UiText.Japanese);
    UiText.LoadPreference(paths.BaseDirectory);
});

var tests = new (string Name, Action Run)[]
{
    ("Name normalization", TestNameNormalization),
    ("Application version display", TestApplicationVersionDisplay),
    ("Display language preference, translations and placeholders", TestDisplayLanguage),
    ("Sibling duplicate rejection", TestDuplicateNames),
    ("Empty launcher state", TestEmptyLauncherState),
    ("Icon-set app icon cycle", TestIconSetAppIconCycle),
    ("Tray icon set uses ICO", TestTrayIconSetUsesIco),
    ("Window icon follows tray icon set", TestWindowIconSet),
    ("Default node icons use iconSet", TestDefaultNodeIconsUseIconSet),
    ("Icon paths resolve from portable data", TestIconPathResolution),
    ("Polymorphic round trip", TestRoundTrip),
    ("DirectoryItem has no name field", TestDirectoryItemHasNoNameField),
    ("Descriptions normalize, persist, and migrate", TestDescriptions),
    ("Instance identity is placement scoped", TestInstanceIdentity),
    ("Backup recovery", TestBackupRecovery),
    ("Last-good recovery", TestLastGoodRecovery),
    ("Profile round trip and icon collision", TestProfileRoundTrip),
    ("v0.2 profile format remains readable", TestV02ProfileCompatibility),
    ("Profile excludes system tabs and carries managed shortcuts", TestProfileSpecialTabExclusion),
    ("Managed shortcut creation leaves no duplicate orphan", TestManagedShortcutCreation),
    ("Shortcut conversion warns only for lost settings", TestShortcutConversionRules),
    ("FileItem converts between direct target and managed shortcut", TestFileItemShortcutConversion),
    ("Directory candidate defaults", TestDirectoryCandidateDefaults),
    ("File dialog filter", TestFileDialogFilter),
    ("Appearance settings", TestAppearanceSettings),
    ("Item launch click defaults", TestItemLaunchClickDefaults),
    ("Launcher position mode stays local", TestLauncherPositionMode),
    ("Modified clicks do not launch items", TestModifiedClickRules),
    ("Launcher mouse click sequences launch each item once", TestLauncherMouseClickSequences),
    ("Launcher separator interaction requires Ctrl", TestSeparatorInteractionRules),
    ("Tab strip widens only for vertical scrolling", TestTabStripLayoutRules),
    ("Launcher reorder keeps scope", TestLauncherReorderRules),
    ("Launcher tab duplication", TestLauncherTabDuplication),
    ("Launcher tab deletion removes data and selects replacement", TestLauncherTabDeletion),
    ("Cross-launcher move", TestCrossLauncherMove),
    ("Ctrl-copy keeps source launcher items independent", TestCrossLauncherCopy),
    ("Scoped data change leaves unrelated launcher views alone", TestScopedDataChanged),
    ("Small icon size is preserved", TestSmallIconSizeIsPreserved),
    ("Directory scan root group", TestDirectoryScanRootGroup),
    ("Destination choices", TestDestinationChoices),
    ("Editor expansion persistence", TestEditorExpansionPersistence),
    ("Tree visual parent supports text runs", TestTreeVisualParent),
    ("Tree range selection", TestTreeRangeSelection),
    ("Browser URL drop text", TestBrowserUrlDropText),
    ("Browser URL data transfer", TestBrowserUrlDataTransfer),
    ("URL registration names", TestUrlRegistrationNames),
    ("System-tab drag registers independent launcher items", TestLauncherRegistration),
    ("Store app drag creates an independent managed shortcut", TestStoreAppShortcutRegistration),
    ("Site icon HTML candidates", TestSiteIconHtmlCandidates),
    ("Specified bookmark icon URL resolves relative paths", TestSpecifiedBookmarkIconUrl),
    ("v0.1 data migrates to built-in tabs", TestV01Migration),
    ("v0.2 data appends visible usage tabs", TestV02UsageTabMigration),
    ("Usage tabs rebuild after the local date changes", TestUsageTabDateRefresh),
    ("Built-in tab visibility and order are preserved", TestBuiltInTabPresentation),
    ("Web launcher accepts only URLs", TestWebLauncherRestriction),
    ("Store app grouping keeps same initial together", TestStoreAppGrouping),
    ("GPU store app detection supports multiple vendors", TestGpuStoreAppDetection),
    ("Media key presets use global media virtual keys", TestMediaKeyPresets),
    ("Media presets create a nested volume group", TestMediaPresetHierarchy),
    ("MCP preset policy is explicit", TestMcpPresetPolicy),
    ("Store app refresh is cached and single-flight", TestStoreAppRefreshCache),
    ("Tray toggle uses pre-click window state", TestTrayToggleRules),
    ("Windows Menu merges current-user shortcuts first", TestWindowsMenuMerge),
    ("Windows Menu cache survives unrelated commit", TestWindowsMenuRuntimeCacheSurvivesUnrelatedCommit),
    ("Bookmark HTML imports atomically into timestamp root", TestBookmarkImport),
    ("Bookmark separators round trip as HR", TestBookmarkSeparatorRoundTrip),
    ("Separator persists and is allowed in Web launchers", TestSeparatorPersistence),
    ("Usage history frequency and exclusion share one record", TestUsageRecording),
    ("Usage icon snapshot survives source removal", TestUsageIconSnapshot),
    ("Usage periods retain totals and prune old days", TestUsagePeriods),
    ("Unreadable usage data starts empty", TestUnreadableUsageData),
    ("Default data seeds only an absent configuration", TestDefaultDataSeeding),
    ("Deferred persistence is serialized and does not overwrite newer data", TestDeferredPersistence),
    ("MCP refs, cursors, search, and atomic description updates", TestMcpCoordinator),
    ("Gemini array schema avoids union types", TestGeminiSchemaCompatibility),
    ("Signed update package validates and preserves user data", TestSignedUpdatePackage),
};

var failed = 0;
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine($"PASS {test.Name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL {test.Name}: {ex.Message}"); }
}

Console.WriteLine($"{tests.Length - failed}/{tests.Length} tests passed");
return failed == 0 ? 0 : 1;

static void TestNameNormalization()
{
    Equal("Éclair", NameRules.Normalize("  E\u0301clair  "));
    True(NameRules.IsValid("テスト", out _));
    True(!NameRules.IsValid(" \r\n ", out _));
}

static void TestDuplicateNames()
{
    var tab = new LauncherTab { Name = "Tools" };
    tab.Children.Add(new GroupNode { Name = " Chrome " });
    tab.Children.Add(new FileItem { Name = "chrome", Target = "C:\\Apps\\Chrome.exe" });
    Throws<InvalidDataException>(() => new DataValidator().Validate(Data(tab)));
}

static void TestDescriptions()
{
    WithStore((_, store) =>
    {
        var group = new GroupNode { Name = "Tools", Description = "  よく使う\r\n道具  ", Order = 0 };
        group.Children.Add(new FileItem { Name = "Tool", Target = "C:\\Tools\\Tool.exe", Description = "実行用", Order = 0 });
        var tab = new LauncherTab { Name = "Main", Description = " 主ランチャー ", Children = new ObservableCollection<LauncherNode> { group } };
        var restored = store.Deserialize(store.Serialize(Data(tab)));
        Equal("主ランチャー", restored.Tabs.First(item => !item.IsSystemTab).Description);
        Equal("よく使う\r\n道具", ((GroupNode)restored.Tabs.First(item => !item.IsSystemTab).Children[0]).Description);
        var legacy = store.Serialize(Data(new LauncherTab { Name = "Legacy" })).Replace("\"formatVersion\": 4", "\"formatVersion\": 3", StringComparison.Ordinal);
        Equal(4, store.Deserialize(legacy).FormatVersion);
        var existing = new LauncherTab { Name = "Existing", Children = new ObservableCollection<LauncherNode> { new FileItem { Name = "WBS.xls", Target = "C:\\Work\\WBS.xls" } } };
        Equal("WBS.xls", ((FileItem)store.Deserialize(store.Serialize(Data(existing))).Tabs.First(item => !item.IsSystemTab).Children.Single()).Name);
        Throws<InvalidDataException>(() => new DataValidator().Validate(Data(new LauncherTab { Name = "Too long", Description = new string('x', 4_001) })));
        Throws<InvalidDataException>(() => new DataValidator().Validate(Data(new LauncherTab { Name = "Separator", Children = new ObservableCollection<LauncherNode> { new SeparatorItem { Description = "不可" } } })));
    });
}

static void TestInstanceIdentity()
{
    Equal(InstanceIdentity.FromDirectory("C:\\Apps\\OpenGepa"), InstanceIdentity.FromDirectory("c:\\apps\\opengepa\\"));
    True(InstanceIdentity.FromDirectory("C:\\Apps\\OpenGepa") != InstanceIdentity.FromDirectory("C:\\Apps\\OpenGepa-Copy"));
    True(InstanceIdentity.McpShutdownEventName.EndsWith(InstanceIdentity.CurrentId, StringComparison.Ordinal));
}

static void TestEmptyLauncherState()
{
    new DataValidator().Validate(new OpenGepaData());
    var hidden = new LauncherTab { Name = "Hidden", IsVisible = false };
    new DataValidator().Validate(new OpenGepaData { Tabs = new ObservableCollection<LauncherTab> { hidden } });
    var data = Data(new LauncherTab { Name = "Pinned" }); data.IsLauncherPinned = true;
    var restored = new DataStore(new AppPaths(Path.GetTempPath()), new DataValidator()).Deserialize(new DataStore(new AppPaths(Path.GetTempPath()), new DataValidator()).Serialize(data));
    True(restored.IsLauncherPinned);
}

static void TestIconSetAppIconCycle()
{
    WithStore((paths, _) =>
    {
        File.WriteAllText(Path.Combine(paths.IconSetDirectory, "appIcon4.png"), "x");
        File.WriteAllText(Path.Combine(paths.IconSetDirectory, "appIcon1.png"), "x");
        File.WriteAllText(Path.Combine(paths.IconSetDirectory, "appIcon2.png"), "x");
        var tabs = new[] { new LauncherTab { Name = "A", Order = 0 }, new LauncherTab { Name = "B", Order = 1 }, new LauncherTab { Name = "C", Order = 2 }, new LauncherTab { Name = "D", Order = 3 } };
        var icons = new IconSetService(paths, new IconService(paths));
        Equal("iconSet/appIcon1.png", icons.GetAppIcon(tabs[0], tabs));
        Equal("iconSet/appIcon2.png", icons.GetAppIcon(tabs[1], tabs));
        Equal("iconSet/appIcon4.png", icons.GetAppIcon(tabs[2], tabs));
        Equal("iconSet/appIcon1.png", icons.GetAppIcon(tabs[3], tabs));
        File.WriteAllText(Path.Combine(paths.IconSetDirectory, "urlIcon1.png"), "x"); File.WriteAllText(Path.Combine(paths.IconSetDirectory, "winStore.png"), "x");
        var web = new LauncherTab { Name = "Web", Kind = LauncherTabKinds.Web, Order = 4 }; var store = new LauncherTab { Name = "Store", Kind = LauncherTabKinds.StoreApps, Order = 5 };
        Equal("iconSet/urlIcon1.png", icons.GetAppIcon(web, tabs.Append(web).Append(store)));
        Equal("iconSet/winStore.png", icons.GetAppIcon(store, tabs.Append(web).Append(store)));
    });
}

static void TestTrayIconSetUsesIco()
{
    WithStore((paths, _) =>
    {
        var source = Path.Combine(paths.BaseDirectory, "source.png");
        using (var image = new System.Drawing.Bitmap(48, 48)) { using var graphics = System.Drawing.Graphics.FromImage(image); graphics.Clear(System.Drawing.Color.CornflowerBlue); image.Save(source, System.Drawing.Imaging.ImageFormat.Png); }
        var iconService = new IconService(paths); var iconSet = new IconSetService(paths, iconService); iconSet.SetOpenGepaIcon(source);
        True(File.Exists(Path.Combine(paths.IconSetDirectory, "OpenGepa.ico"))); Equal("iconSet/OpenGepa.ico", iconSet.GetOpenGepaIcon());
        using var icon = iconService.TryLoadIcon(iconSet.GetOpenGepaIcon(), 16); True(icon is not null); Equal(16, icon!.Size.Width); Equal(16, icon.Size.Height);
    });
}

static void TestDefaultNodeIconsUseIconSet()
{
    WithStore((paths, _) =>
    {
        var source = Path.Combine(paths.BaseDirectory, "source.png"); WritePng(source, System.Drawing.Color.Goldenrod);
        var iconSet = new IconSetService(paths, new IconService(paths)); iconSet.SetDefaultIcon("group", source);
        Equal("iconSet/group_default.png", iconSet.GetDefaultIcon("group"));
        iconSet.DeleteDefaultIcon("group"); True(iconSet.GetDefaultIcon("group") is null);
    });
}

static void TestIconPathResolution()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var paths = new AppPaths(root); paths.EnsureWritable(); var icon = Path.Combine(paths.IconSetDirectory, "appIcon1.png"); File.WriteAllText(icon, "x");
        Equal(icon, IconPathConverter.ResolvePath("iconSet/appIcon1.png", paths));
        True(IconPathConverter.ResolvePath("../appIcon1.png", paths) is null);
    }
    finally { Directory.Delete(root, true); }
}

static void TestRoundTrip()
{
    WithStore((_, store) =>
    {
        var group = new GroupNode { Name = "Group" };
        group.Children.Add(new UrlItem { Name = "Web", Target = "https://example.com" });
        var restored = store.Deserialize(store.Serialize(Data(new LauncherTab { Name = "Main", Children = new ObservableCollection<LauncherNode> { group } })));
        True(restored.Tabs[0].Children[0] is GroupNode { Children.Count: 1 });
        True(((GroupNode)restored.Tabs[0].Children[0]).Children[0] is UrlItem);
    });
}

static void TestDirectoryItemHasNoNameField()
{
    WithStore((_, store) =>
    {
        var data = Data(new LauncherTab { Name = "Main", Children = new ObservableCollection<LauncherNode> { new DirectoryItem { Target = "C:\\Tools" } } });
        var json = store.Serialize(data);
        True(!json.Contains("\"name\": \"C:\\\\Tools\"", StringComparison.Ordinal));
        var restored = store.Deserialize(json);
        Equal("C:\\Tools", ((DirectoryItem)restored.Tabs[0].Children[0]).Target);
    });
}

static void TestBackupRecovery()
{
    WithStore((paths, store) =>
    {
        store.Save(Data(new LauncherTab { Name = "First" }));
        store.Save(Data(new LauncherTab { Name = "Second" }));
        File.WriteAllText(paths.DataFile, "broken");
        var loaded = store.Load();
        Equal(DataSource.Backup, loaded.Source); Equal("First", loaded.Data.Tabs[0].Name);
    });
}

static void TestLastGoodRecovery()
{
    WithStore((paths, store) =>
    {
        var stable = Data(new LauncherTab { Name = "Stable" }); store.Save(stable); store.MarkLastGood(stable);
        store.Save(Data(new LauncherTab { Name = "Later" }));
        File.WriteAllText(paths.DataFile, "broken"); File.WriteAllText(paths.BackupFile, "broken too");
        var loaded = store.Load();
        Equal(DataSource.LastGood, loaded.Source); Equal("Stable", loaded.Data.Tabs[0].Name);
    });
}

static void TestProfileRoundTrip()
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
    try
    {
        var app = AppService.Create(path); app.Initialize();
        var iconPath = Path.Combine(app.Paths.IconDirectory, "sample.png"); WritePng(iconPath, System.Drawing.Color.Red);
        var tab = new LauncherTab { Name = "Profile", Description = "持ち運ぶ説明" }; tab.Children.Add(new FileItem { Name = "Tool", Target = "C:\\Tools\\Tool.exe", Icon = "icon/sample.png", Description = "項目説明", Order = 0 }); tab.Children.Add(new SeparatorItem { Order = 1 }); var data = Data(tab); data.Appearance = new AppearanceSettings { Theme = "custom", GroupBackgroundColor = "#112233", GroupForegroundColor = "#445566", LauncherItemBackgroundColor = "#778899", LauncherItemForegroundColor = "#AABBCC" }; data.Mcp.Enabled = true; app.ReplaceData(data);
        WritePng(Path.Combine(app.Paths.IconSetDirectory, "group_default.png"), System.Drawing.Color.Goldenrod);
        var profile = Path.Combine(path, "profile.ogp"); app.ProfileService.Save(profile);
        using (var archive = System.IO.Compression.ZipFile.OpenRead(profile))
        {
            True(archive.GetEntry("manifest.json") is not null); True(archive.GetEntry($"menus/{tab.Id}.json") is not null); True(archive.GetEntry("icons/sample.png") is not null); True(archive.GetEntry("iconSet/group_default.png") is not null);
            using (var manifest = System.Text.Json.JsonDocument.Parse(archive.GetEntry("manifest.json")!.Open())) Equal(3, manifest.RootElement.GetProperty("formatVersion").GetInt32());
            using var reader = new StreamReader(archive.GetEntry($"menus/{tab.Id}.json")!.Open()); True(reader.ReadToEnd().Contains("icons/sample.png", StringComparison.Ordinal));
        }
        WritePng(iconPath, System.Drawing.Color.Blue);
        File.Delete(Path.Combine(app.Paths.IconSetDirectory, "group_default.png"));
        True(app.TryCommit(value => value.Mcp.Enabled = false, out var mcpError), mcpError);
        var loaded = app.ProfileService.Load(profile); var item = (FileItem)loaded.Tabs[0].Children[0];
        Equal("icon/sample_2.png", item.Icon); True(loaded.Tabs[0].Children[1] is SeparatorItem); True(File.Exists(Path.Combine(path, "icon", "sample_2.png"))); True(File.Exists(Path.Combine(app.Paths.IconSetDirectory, "group_default.png"))); Equal("custom", loaded.Appearance.Theme); Equal("#112233", loaded.Appearance.GroupBackgroundColor); Equal("持ち運ぶ説明", loaded.Tabs[0].Description); Equal("項目説明", item.Description); True(!loaded.Mcp.Enabled);
    }
    finally { Directory.Delete(path, true); }
}

static void TestDirectoryCandidateDefaults()
{
    True(!DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\setup.exe"));
    True(!DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\DiskSpd32.exe"));
    True(!DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\DiskSpd32L.exe"));
    True(!DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\x86\\Tool.exe"));
    True(!DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\helper.ps1"));
    True(DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\DiskSpd64.exe"));
    True(DirectoryCandidateRules.IsInitiallySelected("C:\\Tools\\Tool.lnk"));
    Equal("Tool.exe", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\Tool.exe"));
    Equal("Tool.lnk", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\Tool.lnk"));
    Equal("build.bat", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\build.bat"));
    Equal("build.cmd", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\build.cmd"));
    Equal("build.ps1", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\build.ps1"));
    Equal("Tool.EXE", DirectoryCandidateRules.DefaultDisplayName("C:\\Tools\\Tool.EXE"));
    Equal(">WBS.xls", DirectoryCandidateRules.DefaultDisplayName("C:\\Work\\WBS.xls"));
    Equal(">議事録.doc", DirectoryCandidateRules.DefaultDisplayName("C:\\Work\\議事録.doc"));
    Equal(">設計書.pdf", DirectoryCandidateRules.DefaultDisplayName("C:\\Work\\設計書.pdf"));
    Equal(">image.png", DirectoryCandidateRules.DefaultDisplayName("C:\\Work\\image.png"));
    Equal("Shortcut.lnk", DirectoryCandidateRules.DefaultShortcutDisplayName("C:\\Work\\Shortcut.lnk"));
    Equal("WBS.xls", DirectoryCandidateRules.DefaultShortcutDisplayName("C:\\Work\\WBS.xls"));
}

static void TestFileDialogFilter()
{
    True(DirectoryCandidateRules.FileItemDialogFilter.Contains("*.exe", StringComparison.Ordinal));
    True(DirectoryCandidateRules.FileItemDialogFilter.Contains("*.lnk", StringComparison.Ordinal));
    True(DirectoryCandidateRules.FileItemDialogFilter.Contains("*.pdf", StringComparison.Ordinal));
    True(!DirectoryCandidateRules.FileItemDialogFilter.Contains("*.*", StringComparison.Ordinal));
}

static void TestAppearanceSettings()
{
    var custom = new AppearanceSettings { Theme = "CUSTOM", GroupBackgroundColor = "#112233", GroupForegroundColor = "#aabbcc", LauncherItemBackgroundColor = "#445566", LauncherItemForegroundColor = "#778899" };
    AppearanceRules.Validate(custom); Equal("custom", custom.Theme); Equal("#AABBCC", custom.GroupForegroundColor);
    var colors = ThemePalette.Resolve(custom); Equal("#112233", colors.GroupBackground); Equal("#778899", colors.ItemForeground);
    Throws<InvalidDataException>(() => AppearanceRules.Validate(new AppearanceSettings { GroupBackgroundColor = "blue" }));
}

static void TestItemLaunchClickDefaults()
{
    var settings = new ItemLaunchSettings(); Equal(1, settings.FileItemClickCount); Equal(2, settings.DirectoryItemClickCount); Equal(2, settings.UrlItemClickCount);
    Throws<InvalidDataException>(() => new DataValidator().Validate(new OpenGepaData { ItemLaunch = new ItemLaunchSettings { UrlItemClickCount = 3 } }));
    WithStore((_, store) =>
    {
        var data = Data(new LauncherTab { Name = "Main" }); data.ItemLaunch.DirectoryItemClickCount = 1;
        Equal(1, store.Deserialize(store.Serialize(data)).ItemLaunch.DirectoryItemClickCount);
    });
}

static void TestLauncherTabDuplication()
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
    try
    {
        var app = AppService.Create(path); app.Initialize();
        var group = new GroupNode { Name = "Tools", Icon = "icon/tools.png" };
        var file = new FileItem { Name = "Tool.exe", Target = "C:\\Tools\\Tool.exe", Icon = "icon/tool.png" }; group.Children.Add(file);
        var tab = new LauncherTab { Name = "Launcher", Icon = "icon/tab.png", Children = new ObservableCollection<LauncherNode> { group } };
        app.ReplaceData(Data(tab));
        True(app.TryDuplicateTab(tab.Id, out var newId, out var error), error);
        var clone = app.Data.Tabs.Single(x => x.Id == newId); Equal("Launcher (2)", clone.Name); Equal(tab.Icon, clone.Icon);
        var cloneGroup = (GroupNode)clone.Children[0]; var cloneFile = (FileItem)cloneGroup.Children[0]; Equal(group.Icon, cloneGroup.Icon); Equal(file.Icon, cloneFile.Icon); Equal(file.Target, cloneFile.Target);
        True(clone.Id != tab.Id && cloneGroup.Id != group.Id && cloneFile.Id != file.Id);
        True(app.TryDuplicateTab(clone.Id, out var thirdId, out error), error);
        Equal("Launcher (3)", app.Data.Tabs.Single(x => x.Id == thirdId).Name);
    }
    finally { Directory.Delete(path, true); }
}

static void TestCrossLauncherMove()
{
    var sourceItem = new FileItem { Name = "Tool.exe", Target = "C:\\Tools\\Tool.exe", Order = 0 };
    var source = new LauncherTab { Name = "Source", Order = 0, Children = new ObservableCollection<LauncherNode> { sourceItem } };
    var destinationGroup = new GroupNode { Name = "Destination", Order = 0 };
    var destination = new LauncherTab { Name = "Target", Order = 1, Children = new ObservableCollection<LauncherNode> { destinationGroup } };
    var data = new OpenGepaData { SelectedTabId = source.Id, Tabs = new ObservableCollection<LauncherTab> { source, destination } };
    EditorWindow.MoveNodes(data, source.Id, destination.Id, [sourceItem.Id], destinationGroup.Id, null, false);
    Equal(0, source.Children.Count); Equal(1, destinationGroup.Children.Count); True(ReferenceEquals(sourceItem, destinationGroup.Children[0])); Equal(0, destinationGroup.Children[0].Order);
    new DataValidator().Validate(data);
}

static void TestApplicationVersionDisplay()
{
    Equal("0.4.2", ApplicationVersionRules.Display(new Version(0, 4, 2, 9)));
    Equal("不明", ApplicationVersionRules.Display(null));
}

static void TestDisplayLanguage()
{
    string[] languages = ["ja", "en", "zh-Hans", "zh-Hant", "ko", "de", "fr", "es", "pt-BR", "ru"];
    True(languages.SequenceEqual(UiText.SupportedLanguages.Select(option => option.Code)));
    foreach (var language in languages)
    {
        var date = new DateOnly(2024, 12, 27).ToString(
            UiText.Get("yyyy年M月d日", language), CultureInfo.GetCultureInfo(language));
        True(date.Contains("2024", StringComparison.Ordinal) && date.Contains("27", StringComparison.Ordinal), $"{language}: {date}");
    }
    foreach (var (culture, expected) in new[]
    {
        ("ja-JP", "ja"), ("en-GB", "en"), ("zh-CN", "zh-Hans"), ("zh-SG", "zh-Hans"),
        ("zh-TW", "zh-Hant"), ("zh-HK", "zh-Hant"), ("ko-KR", "ko"), ("de-AT", "de"),
        ("fr-CA", "fr"), ("es-MX", "es"), ("pt-BR", "pt-BR"), ("ru-RU", "ru"),
        ("pt-PT", "en"), ("it-IT", "en")
    })
        Equal(expected, UiText.ResolveLanguage(null, CultureInfo.GetCultureInfo(culture)));
    Equal(UiText.SimplifiedChinese, UiText.ResolveLanguage("zh-Hans", CultureInfo.GetCultureInfo("ja-JP")));
    Equal("pt-BR", UiText.NormalizePreference("pt-br"));
    Equal(UiText.SystemLanguage, UiText.NormalizePreference("invalid"));
    Equal("Settings", UiText.Get("設定", "it"));
    Equal("キーがない場合の日本語", UiText.Get("キーがない場合の日本語", "ru"));
    Equal("Volume mixer", UiText.Get("音量ミキサー", UiText.English));
    Equal("Sound settings", UiText.Get("サウンド設定", UiText.English));
    Equal("音量混音器", UiText.Get("音量ミキサー", UiText.SimplifiedChinese));
    Equal("声音设置", UiText.Get("サウンド設定", UiText.SimplifiedChinese));
    WithStore((paths, store) =>
    {
        var tab = new LauncherTab { Name = "起動履歴" };
        store.Save(Data(tab));
        var original = File.ReadAllBytes(paths.DataFile);
        Equal(UiText.SystemLanguage, UiText.ReadPreference(paths.BaseDirectory));
        try
        {
            UiText.SavePreference(paths.BaseDirectory, UiText.English);
            UiText.LoadPreference(paths.BaseDirectory);
            Equal(UiText.English, UiText.Language);
            Equal("Settings", UiText.Get("設定"));
            Equal("Exit", UiText.Get("終了"));
            var loaded = store.Load().Data;
            Equal("起動履歴", loaded.Tabs.Single(item => item.Id == tab.Id).DisplayName);
            var history = loaded.Tabs.Single(item => item.Id == BuiltInTabs.HistoryId);
            Equal("Launch history", history.DisplayName);
            Equal("起動履歴", history.Name);

            UiText.SavePreference(paths.BaseDirectory, UiText.SimplifiedChinese);
            Equal(UiText.English, UiText.Language);
            UiText.LoadPreference(paths.BaseDirectory);
            Equal("设置", UiText.Get("設定"));
            Equal("退出", UiText.Get("終了"));
            Equal("启动历史", history.DisplayName);
            foreach (var language in languages)
            {
                UiText.SavePreference(paths.BaseDirectory, language);
                Equal(language, UiText.ReadPreference(paths.BaseDirectory));
                UiText.LoadPreference(paths.BaseDirectory);
                Equal(language, UiText.Language);
                Equal("起動履歴", history.Name);
            }
            True(File.ReadAllBytes(paths.DataFile).SequenceEqual(original));
        }
        finally
        {
            UiText.SavePreference(paths.BaseDirectory, UiText.Japanese);
            UiText.LoadPreference(paths.BaseDirectory);
        }
    });

    var catalogLanguages = languages.Where(language => language != UiText.Japanese).ToArray();
    var resources = typeof(UiText).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("OpenGepa.Locales.", StringComparison.Ordinal));
    True(catalogLanguages.Select(language => $"OpenGepa.Locales.{language}.json").ToHashSet(StringComparer.Ordinal).SetEquals(resources));
    var englishKeys = new HashSet<string>(StringComparer.Ordinal);
    foreach (var language in catalogLanguages)
    {
        using var resource = typeof(UiText).Assembly.GetManifestResourceStream($"OpenGepa.Locales.{language}.json");
        using var catalog = System.Text.Json.JsonDocument.Parse(resource!);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in catalog.RootElement.EnumerateObject())
        {
            var label = $"{language}: {entry.Name}";
            var value = entry.Value.GetString()!;
            True(keys.Add(entry.Name), label);
            True(!string.IsNullOrWhiteSpace(value), label);
            True(Arguments(entry.Name).SequenceEqual(Arguments(value)), label);
            if (entry.Name.Contains('|'))
            {
                var patterns = entry.Name.Split('|').Where((_, index) => index % 2 != 0);
                True(patterns.SequenceEqual(value.Split('|').Where((_, index) => index % 2 != 0)), label);
            }
        }
        if (language == UiText.English) englishKeys = keys;
        else True(englishKeys.SetEquals(keys), language);
    }
    True(englishKeys.Count > 350);

    static IEnumerable<string> Arguments(string value) =>
        Regex.Matches(value, @"\{\d+(?:,-?\d+)?(?::[^{}]+)?\}")
            .Select(match => match.Value).Order(StringComparer.Ordinal);
}

static void TestCrossLauncherCopy()
{
    var sourceFile = new FileItem { Name = "Tool.exe", Target = "C:\\Tools\\Tool.exe", Icon = "icon/tool.png", Description = "source" };
    var sourceGroup = new GroupNode { Name = "Tools", Icon = "icon/group.png", Description = "group" }; sourceGroup.Children.Add(sourceFile);
    var source = new LauncherTab { Name = "Source", Order = 0, Children = new ObservableCollection<LauncherNode> { sourceGroup } };
    var existing = new GroupNode { Name = "Tools", Order = 0 };
    var destination = new LauncherTab { Name = "Target", Order = 1, Children = new ObservableCollection<LauncherNode> { existing } };
    var data = new OpenGepaData { SelectedTabId = source.Id, Tabs = new ObservableCollection<LauncherTab> { source, destination } };

    EditorWindow.CopyNodes(data, source.Id, destination.Id, [sourceGroup.Id], null, null, false);

    Equal(1, source.Children.Count); True(ReferenceEquals(sourceGroup, source.Children[0]));
    Equal(2, destination.Children.Count);
    var copy = (GroupNode)destination.Children[1]; Equal("Tools_1", copy.Name); True(copy.Id != sourceGroup.Id); Equal("group", copy.Description);
    var copiedFile = (FileItem)copy.Children.Single(); True(copiedFile.Id != sourceFile.Id); Equal(sourceFile.Target, copiedFile.Target); Equal(sourceFile.Icon, copiedFile.Icon); Equal("source", copiedFile.Description);
    new DataValidator().Validate(data);
}

static void TestScopedDataChanged()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize();
        var sourceId = app.Data.Tabs.First(tab => !tab.IsSystemTab).Id;
        True(app.TryDuplicateTab(sourceId, out var targetId, out var duplicateError), duplicateError);
        DataChangedEventArgs? received = null; app.DataChanged += (_, args) => received = args;
        True(app.TryCommit(data => data.Tabs.Single(tab => tab.Id == targetId).Name = "Changed", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { targetId }, out var error), error);
        True(received is not null); True(!received!.AffectsTab(sourceId)); True(received.AffectsTab(targetId));
    }
    finally { Directory.Delete(root, true); }
}

static void TestSmallIconSizeIsPreserved()
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
    try
    {
        var source = Path.Combine(path, "small.png"); WritePng(source, System.Drawing.Color.Red);
        var paths = new AppPaths(path); paths.EnsureWritable(); var icon = new IconService(paths).ImportImage(source, "small");
        using var image = new System.Drawing.Bitmap(Path.Combine(path, icon.Replace('/', Path.DirectorySeparatorChar))); Equal(2, image.Width); Equal(2, image.Height);
    }
    finally { Directory.Delete(path, true); }
}

static void TestDirectoryScanRootGroup()
{
    var destination = new ObservableCollection<LauncherNode>();
    var first = DirectoryScanRootRules.GetOrCreateRootGroup(destination, "D:\\wintools\\");
    Equal(1, destination.Count); True(destination[0] is GroupNode { Name: "wintools" });
    first.Add(new FileItem { Name = "tool.exe", Target = "D:\\wintools\\tool.exe" });
    var merged = DirectoryScanRootRules.GetOrCreateRootGroup(destination, "D:\\WINTOOLS");
    True(ReferenceEquals(first, merged)); Equal(1, merged.Count);
    destination.Add(new FileItem { Name = "other", Target = "D:\\other.exe" });
    Throws<InvalidDataException>(() => DirectoryScanRootRules.GetOrCreateRootGroup(destination, "D:\\other"));
}

static void TestDestinationChoices()
{
    var child = new GroupNode { Name = "Child", Order = 0 };
    var parent = new GroupNode { Name = "Parent", Order = 1, Children = new ObservableCollection<LauncherNode> { child } };
    var other = new GroupNode { Name = "Other", Order = 0 };
    var tab = new LauncherTab { Name = "Main", Children = new ObservableCollection<LauncherNode> { parent, other } };
    var choices = DestinationOptions.Build(tab);
    Equal(4, choices.Count);
    Equal("root", choices[0].DisplayPath); Equal(null, choices[0].GroupId);
    Equal(other.Id, choices[1].GroupId); Equal("root / Other", choices[1].DisplayPath);
    Equal(parent.Id, choices[2].GroupId); Equal("root / Parent", choices[2].DisplayPath);
    Equal(child.Id, choices[3].GroupId); Equal("root / Parent / Child", choices[3].DisplayPath);
}

static void TestEditorExpansionPersistence()
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
        try
        {
            var application = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            var app = AppService.Create(path); app.Initialize();
            var group = new GroupNode { Name = "Open" }; group.Children.Add(new FileItem { Name = "Tool.exe", Target = "C:\\Tools\\Tool.exe" });
            var tab = new LauncherTab { Name = "Editor", Children = new ObservableCollection<LauncherNode> { group } }; app.ReplaceData(Data(tab));
            var settings = new SettingsWindow(app) { ShowInTaskbar = false, Left = -10000, Top = -10000, Opacity = 0 }; settings.Show(); settings.RefreshData(); settings.UpdateLayout(); True(settings.FindName("PresetItemsList") is System.Windows.Controls.ListBox); True(settings.FindName("PositionModeCombo") is System.Windows.Controls.ComboBox { SelectedValue: "cursor" }); settings.Hide();
            True(app.TryCommit(_ => { }, out var setupError), setupError);
            var launcher = new MainWindow(app) { ShowInTaskbar = false, Left = -10000, Top = -10000, Opacity = 0 }; launcher.Show(); launcher.RefreshData(true); launcher.UpdateLayout(); Equal("OpenGepa - Editor", launcher.Title);
            True(app.TryCommit(data => data.Mcp.Enabled = true, out var mcpError), mcpError); PumpDispatcher(); launcher.RefreshData(); Equal("🟢 OpenGepa - Editor", launcher.Title);
            var pin = (System.Windows.Controls.Primitives.ToggleButton)launcher.FindName("PinToggle"); pin.IsChecked = true; PumpDispatcher(); True(app.Data.IsLauncherPinned);
            app.SelectTab(BuiltInTabs.PresetsId); PumpDispatcher(); launcher.RefreshData(true); True(app.SelectedTab?.Kind == LauncherTabKinds.Presets); launcher.Hide();
            var window = new EditorWindow(app, tab.Id) { ShowInTaskbar = false, Left = -10000, Top = -10000, Opacity = 0 }; window.Show(); window.RefreshData(); window.UpdateLayout();
            var tree = (System.Windows.Controls.TreeView)window.FindName("EditorTree"); tree.UpdateLayout();
            var root = (System.Windows.Controls.TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(tree.Items[0]); True(root.DataContext is EditorRootNode); root.IsExpanded = true; tree.UpdateLayout();
            var before = (System.Windows.Controls.TreeViewItem)root.ItemContainerGenerator.ContainerFromItem(root.Items[0]); before.IsExpanded = true; tree.UpdateLayout();
            True(app.TryCommit(data => ((FileItem)((GroupNode)data.Tabs[0].Children[0]).Children[0]).Name = "Renamed.exe", out var error), error);
            tree.UpdateLayout(); var refreshedRoot = (System.Windows.Controls.TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(tree.Items[0]); var after = (System.Windows.Controls.TreeViewItem)refreshedRoot.ItemContainerGenerator.ContainerFromItem(refreshedRoot.Items[0]); True(refreshedRoot.IsExpanded); True(after.IsExpanded);
            window.Hide();
            try
            {
                foreach (var option in UiText.SupportedLanguages)
                {
                    var language = option.Code;
                    UiText.SavePreference(path, language);
                    UiText.LoadPreference(path);
                    var localized = new SettingsWindow(app) { ShowInTaskbar = false, Left = -10000, Top = -10000, Opacity = 0 };
                    localized.Show();
                    localized.RefreshData();
                    localized.UpdateLayout();
                    Equal(UiText.Get("OpenGepa - 設定"), localized.Title);
                    var picker = (System.Windows.Controls.ComboBox)localized.FindName("DisplayLanguageCombo");
                    Equal(language, picker.SelectedValue);
                    Equal(11, picker.Items.Count);
                    Equal(option.DisplayName, ((UiText.LanguageOption)picker.SelectedItem).DisplayName);
                    var button = (System.Windows.Controls.Button)localized.FindName("UpdateCheckButton");
                    Equal(UiText.Get("アプリの更新を確認"), button.Content);
                    if (language != UiText.Japanese) True((string)button.Content != "アプリの更新を確認");
                    True(button.ActualWidth >= 150);
                    var localizedLauncher = new MainWindow(app);
                    var emptyText = (System.Windows.Controls.TextBlock)localizedLauncher.FindName("EmptyText");
                    Equal(UiText.Get("表示されているランチャーがありません。\nトレイの［設定］から表示してください。"), emptyText.Text);
                    True(emptyText.TextWrapping == System.Windows.TextWrapping.Wrap);
                    picker.SelectedValue = "system";
                    Equal("system", UiText.ReadPreference(path));
                    Equal(language, UiText.Language);
                    localized.Hide();
                }
            }
            finally
            {
                UiText.SavePreference(path, UiText.Japanese);
                UiText.LoadPreference(path);
                application.Shutdown();
            }
        }
        catch (Exception ex) { failure = ex; }
        finally { try { Directory.Delete(path, true); } catch { } }
    });
    thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); if (failure is not null) throw failure;
}

static void TestTreeVisualParent()
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var text = new System.Windows.Controls.TextBlock(); var run = new System.Windows.Documents.Run("利用不可"); text.Inlines.Add(run);
            True(ReferenceEquals(text, TreeVisualRules.FindAncestor<System.Windows.Controls.TextBlock>(run)));
        }
        catch (Exception ex) { failure = ex; }
    });
    thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); if (failure is not null) throw failure;
}

static void TestTreeRangeSelection()
{
    var visible = new[] { "a", "b", "c", "d" };
    var first = TreeSelectionLogic.Apply([], visible, null, "b", false, false); Equal("b", first.AnchorId); Equal(1, first.Selected.Count);
    var range = TreeSelectionLogic.Apply(first.Selected, visible, first.AnchorId, "d", true, false); True(range.Selected.SetEquals(["b", "c", "d"])); Equal("b", range.AnchorId); Equal("d", range.PrimaryId);
    var toggled = TreeSelectionLogic.Apply(range.Selected, visible, range.AnchorId, "c", false, true); True(toggled.Selected.SetEquals(["b", "d"]));
}

static void TestBrowserUrlDropText()
{
    Equal("https://example.com/path?q=1", ExternalDropRules.ExtractUrlFromText("# browser URL\r\nhttps://example.com/path?q=1\r\n")!);
    Equal("http://example.com/", ExternalDropRules.ExtractUrlFromText("not a URL\nhttp://example.com")!);
    True(ExternalDropRules.ExtractUrlFromText("file:///C:/tool.exe") is null);
    True(ExternalDropRules.ExtractUrlFromText("javascript:alert(1)") is null);
}

static void TestLauncherPositionMode()
{
    var settings = new LauncherWindowSettings(); Equal(LauncherWindowSettings.Cursor, settings.PositionMode); True(!settings.UsesSessionPosition);
    WithStore((_, store) =>
    {
        var data = Data(new LauncherTab { Name = "Main" }); data.LauncherWindow.PositionMode = "SESSION";
        var restored = store.Deserialize(store.Serialize(data)); Equal(LauncherWindowSettings.Session, restored.LauncherWindow.PositionMode); True(restored.LauncherWindow.UsesSessionPosition);
        Throws<InvalidDataException>(() => new DataValidator().Validate(new OpenGepaData { LauncherWindow = new LauncherWindowSettings { PositionMode = "saved-coordinate" } }));
    });
}
static void TestBrowserUrlDataTransfer()
{
    var data = new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, "https://example.com/from-browser");
    True(ExternalDropRules.TryGetUrl(data, out var url));
    Equal("https://example.com/from-browser", url);
}
static void TestUrlRegistrationNames()
{
    var nodes = new[] { new UrlItem { Name = "example.com" } }; var uri = new Uri("https://example.com/docs?a=1");
    Equal("example.com/docs", UrlRegistrationRules.UniqueDroppedName(uri, nodes));
    Equal("Title_2", UrlRegistrationRules.UniqueName("Title", new LauncherNode[] { new UrlItem { Name = "Title" }, new UrlItem { Name = "Title_1" } }));
}
static void TestLauncherRegistration()
{
    var siblings = new LauncherNode[] { new FileItem { Name = "Tool", Target = "C:\\Existing\\Tool.lnk" } };
    var windowsMenu = new WindowsMenuShortcutItem { Name = "Tool", Target = "C:\\Users\\ana\\AppData\\Roaming\\Microsoft\\Windows\\Start Menu\\Programs\\Tool.lnk" };
    True(LauncherRegistrationRules.TryCreateDragInfo(windowsMenu, out var source));
    True(LauncherRegistrationRules.TryCreateNode(source, siblings, out var item));
    True(item is FileItem and not WindowsMenuShortcutItem); Equal("Tool_1", ((FileItem)item!).Name); Equal(windowsMenu.Target, ((FileItem)item).Target);
    var history = new UsageDisplayItem { IsAvailable = true, CurrentItem = new UrlItem { Name = "Site", Target = "https://example.com" } };
    True(LauncherRegistrationRules.TryCreateDragInfo(history, out var historySource)); True(historySource?.Kind == LauncherRegistrationKind.Url);
    True(LauncherRegistrationRules.TryCreateNode(historySource, siblings, out var historyItem)); True(historyItem is UrlItem { Target: "https://example.com" });
    var frequency = new UsageDisplayItem { IsAvailable = true, CurrentItem = new StoreAppItem { Name = "Store", Aumid = "Example.Package!App" } };
    True(LauncherRegistrationRules.TryCreateDragInfo(frequency, out var storeSource)); True(storeSource?.Kind == LauncherRegistrationKind.StoreApp);
    var unavailable = new UsageDisplayItem { IsAvailable = false }; True(!LauncherRegistrationRules.TryCreateDragInfo(unavailable, out _));
    True(!LauncherRegistrationRules.IsValidSource(new LauncherRegistrationDragInfo(LauncherRegistrationKind.File, "Tool", "relative\\Tool.lnk", null)));
}
static void TestStoreAppShortcutRegistration()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize(); var tab = app.Data.Tabs.First(item => !item.IsSystemTab);
        True(app.TryCreateStoreAppShortcut(tab.Id, null, null, false, "Store App", "Example.Package!App", null, out var item, out var error), error);
        True(item is not null && File.Exists(item.Target));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; dynamic link = shell.CreateShortcut(item!.Target);
        True(((string)link.TargetPath).EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)); Equal("shell:AppsFolder\\Example.Package!App", (string)link.Arguments);
        True(app.UsageService.TryClearAll(out error), error);
        var registered = (FileItem)app.Data.Tabs.Single(current => current.Id == tab.Id).Children.Single(); Equal(item.Target, registered.Target); True(File.Exists(registered.Target));
    }
    finally { Directory.Delete(root, true); }
}
static void TestSiteIconHtmlCandidates()
{
    const string html = """
        <html><head>
        <base href="https://www.amiami.jp/">
        <link rel="icon" sizes="32x32" href="https://www.amiami.jp/images/favicon.png">
        <link href='/images/apple-touch-icon.png' rel='shortcut icon'>
        </head></html>
        """;
    var candidates = SiteIconService.ExtractIconCandidates(html, new Uri("https://www.amiami.jp/top/page/c/ranking.html"));
    Equal(2, candidates.Count);
    Equal("https://www.amiami.jp/images/favicon.png", candidates[0].AbsoluteUri);
    Equal("https://www.amiami.jp/images/apple-touch-icon.png", candidates[1].AbsoluteUri);
}
static void TestManagedShortcutCreation()
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
    try
    {
        var app = AppService.Create(path); app.Initialize(); var tab = app.Data.Tabs.Single(item => !item.IsSystemTab);
        True(app.TryCreateManagedShortcut(tab.Id, null, Environment.ProcessPath!, "Same", out var first, out var error), error);
        True(first is not null && File.Exists(first.Target));
        True(!app.TryCreateManagedShortcut(tab.Id, null, Environment.ProcessPath!, "Same", out _, out error));
        True(error.Contains("同じGroup内", StringComparison.Ordinal));
        Equal(1, Directory.EnumerateFiles(app.Paths.ShortcutDirectory, "*.lnk").Count());
        Equal(1, app.Data.Tabs.Single(item => item.Id == tab.Id).Children.Count);
    }
    finally { Directory.Delete(path, true); }
}

static void TestShortcutConversionRules()
{
    Equal(null, ShortcutConversionRules.DescribeLostSettings(new ShortcutTargetDetails("C:\\Tools\\Tool.exe", "", "C:\\Tools")));
    var lost = ShortcutConversionRules.DescribeLostSettings(new ShortcutTargetDetails("C:\\Tools\\Tool.exe", "--safe", "C:\\Other"));
    True(lost is not null && lost.Contains("起動引数", StringComparison.Ordinal) && lost.Contains("作業フォルダ", StringComparison.Ordinal));
}

static void TestFileItemShortcutConversion()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize(); var tab = app.Data.Tabs.Single(item => !item.IsSystemTab); var item = new FileItem { Name = "OpenGepa", Target = Environment.ProcessPath! };
        True(app.TryCommit(data => data.Tabs.Single(value => value.Id == tab.Id).Children.Add(item), out var error), error);
        True(app.TryConvertFileItemToManagedShortcut(tab.Id, item.Id, out error), error);
        var converted = (FileItem)app.Data.Tabs.Single(value => value.Id == tab.Id).Children.Single(); var shortcut = converted.Target;
        True(shortcut.StartsWith(app.Paths.ShortcutDirectory, StringComparison.OrdinalIgnoreCase) && File.Exists(shortcut));
        True(converted.Icon is not null && File.Exists(Path.Combine(root, converted.Icon.Replace('/', Path.DirectorySeparatorChar))));
        True(app.ManagedShortcutService.TryReadTarget(shortcut, out var details, out error), error); Equal(Environment.ProcessPath!, details!.Target);
        True(app.TryResolveShortcutFileItem(tab.Id, item.Id, shortcut, details.Target, out error), error);
        var resolved = (FileItem)app.Data.Tabs.Single(value => value.Id == tab.Id).Children.Single(); Equal(Environment.ProcessPath!, resolved.Target);
        True(resolved.Icon is not null && File.Exists(Path.Combine(root, resolved.Icon.Replace('/', Path.DirectorySeparatorChar))));
    }
    finally { Directory.Delete(root, true); }
}
static void TestWindowIconSet()
{
    WithStore((paths, _) =>
    {
        var source = Path.Combine(paths.BaseDirectory, "source.ico"); using (var stream = new FileStream(source, FileMode.Create, FileAccess.Write)) System.Drawing.SystemIcons.Application.Save(stream);
        var icons = new IconSetService(paths, new IconService(paths)); icons.SetOpenGepaIcon(source);
        Equal("iconSet/OpenGepa.ico", icons.GetOpenGepaIcon());
        var app = AppService.Create(paths.BaseDirectory); app.Initialize();
        var image = WindowIconService.Load(app) as System.Windows.Media.Imaging.BitmapImage;
        True(image?.UriSource?.LocalPath.EndsWith("iconSet\\OpenGepa.ico", StringComparison.OrdinalIgnoreCase) == true);
    });
}
static void TestModifiedClickRules()
{
    True(LauncherClickRules.BlocksMouseAction(System.Windows.Input.ModifierKeys.Shift));
    True(LauncherClickRules.BlocksMouseAction(System.Windows.Input.ModifierKeys.Control));
    True(LauncherClickRules.BlocksMouseAction(System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift));
    True(!LauncherClickRules.BlocksMouseAction(System.Windows.Input.ModifierKeys.None));
    True(!LauncherClickRules.BlocksMouseAction(System.Windows.Input.ModifierKeys.Alt));
}
static void TestLauncherMouseClickSequences()
{
    var settings = new ItemLaunchSettings();
    var file = new FileItem();
    var directory = new DirectoryItem();
    var url = new UrlItem();
    var shortcut = new WindowsMenuShortcutItem();
    var store = new StoreAppItem();
    var preset = new PresetItem();
    var history = new UsageDisplayItem { IsAvailable = true, CurrentItem = directory };
    var unavailable = new UsageDisplayItem { IsAvailable = false, CurrentItem = file };

    Check(file, settings, 1);
    Check(directory, settings, 2);
    Check(url, settings, 2);
    Check(history, settings, 2);
    Check(unavailable, settings);
    Check(new SeparatorItem(), settings);
    Check(new GroupNode(), settings);

    var doubleClickFiles = new ItemLaunchSettings { FileItemClickCount = 2 };
    Check(file, doubleClickFiles, 2);
    foreach (var special in new LauncherNode[] { shortcut, store, preset })
        Check(special, doubleClickFiles, 1);

    var sequence = new LauncherClickSequence();
    Equal(1, sequence.Complete("tab", "file-a", 1));
    Equal(1, sequence.Complete("tab", "file-b", 2));
    Equal(2, sequence.Complete("tab", "file-b", 3));
    Equal(1, sequence.Complete("other-tab", "file-b", 4));
    Equal(1, sequence.Complete("other-tab", "file-b", 1));
    Equal(1, sequence.Complete("other-tab", "file-b", 3));
    sequence.Reset();
    Equal(1, sequence.Complete("other-tab", "file-b", 4));

    static void Check(LauncherNode item, ItemLaunchSettings settings, params int[] expected)
    {
        var sequence = new LauncherClickSequence();
        var launches = Enumerable.Range(1, 4).Where(count =>
            LauncherClickRules.ShouldLaunch(item, settings, sequence.Complete("tab", item.Id, count))).ToArray();
        True(launches.SequenceEqual(expected), $"Unexpected launch clicks for {item.GetType().Name}: {string.Join(", ", launches)}");
    }
}

static void TestLauncherReorderRules()
{
    var nodes = new ObservableCollection<LauncherNode> { new FileItem { Name = "A", Order = 0 }, new FileItem { Name = "B", Order = 1 }, new FileItem { Name = "C", Order = 2 } };
    True(LauncherReorderRules.MoveSibling(nodes, nodes[0].Id, nodes[2].Id, true)); Equal("B", ((FileItem)nodes[0]).Name); Equal("C", ((FileItem)nodes[1]).Name); Equal("A", ((FileItem)nodes[2]).Name);
    var first = new LauncherTab { Name = "First", Order = 0 }; var second = new LauncherTab { Name = "Second", Order = 1 }; var third = new LauncherTab { Name = "Third", Order = 2 };
    var data = new OpenGepaData { Tabs = new ObservableCollection<LauncherTab> { first, second, third } };
    True(LauncherReorderRules.MoveTab(data, first.Id, third.Id, true)); Equal(2, first.Order); Equal(0, second.Order); Equal(1, third.Order);
    Equal(2, LauncherReorderRules.CircularIndex(0, -1, 3)); Equal(0, LauncherReorderRules.CircularIndex(2, 1, 3));
    Equal(0, LauncherReorderRules.CircularIndex(-1, 1, 3)); Equal(2, LauncherReorderRules.CircularIndex(-1, -1, 3));
}
static void TestSpecifiedBookmarkIconUrl()
{
    True(AppService.TryResolveBookmarkIconUrl("https://opnsense/?url=/ui/core/dashboard", "/ui/themes/opnsense/build/images/favicon.png?v=77bee956c7aefc5e", out var icon));
    Equal("https://opnsense/ui/themes/opnsense/build/images/favicon.png?v=77bee956c7aefc5e", icon);
    True(AppService.TryResolveBookmarkIconUrl("https://example.com/a/page", "icons/favicon.png", out icon));
    Equal("https://example.com/a/icons/favicon.png", icon);
    True(!AppService.TryResolveBookmarkIconUrl("https://example.com", "file:///C:/favicon.ico", out _));
}

static void TestV01Migration()
{
    WithStore((_, store) =>
    {
        var legacy = store.Serialize(Data(new LauncherTab { Name = "Legacy" }))
            .Replace("\"formatVersion\": 3", "\"formatVersion\": 1", StringComparison.Ordinal)
            .Replace("\"kind\": \"launcher\",", string.Empty, StringComparison.Ordinal);
        var migrated = store.Deserialize(legacy);
        Equal(4, migrated.FormatVersion); Equal(LauncherTabKinds.Launcher, migrated.Tabs.Single(tab => tab.Name == "Legacy").Kind);
        True(migrated.Tabs.Any(tab => tab.Kind == LauncherTabKinds.WindowsMenu));
        True(migrated.Tabs.Any(tab => tab.Kind == LauncherTabKinds.StoreApps));
        True(migrated.Tabs.Any(tab => tab.Kind == LauncherTabKinds.Presets));
        True(migrated.Tabs.Any(tab => tab.Kind == LauncherTabKinds.History));
        True(migrated.Tabs.Any(tab => tab.Kind == LauncherTabKinds.Frequency));
    });
}

static void TestBuiltInTabPresentation()
{
    var data = Data(new LauncherTab { Name = "Launcher", Order = 0 });
    BuiltInTabs.Ensure(data);
    var store = data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.StoreApps);
    store.IsVisible = false; store.Order = 1;
    var windowsMenu = data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.WindowsMenu);
    windowsMenu.Order = 3;
    data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.Presets).Order = 2;
    BuiltInTabs.Ensure(data);
    Equal(false, data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.StoreApps).IsVisible);
    Equal(1, data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.StoreApps).Order);
    Equal(3, data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.WindowsMenu).Order);
}

static void TestWebLauncherRestriction()
{
    var web = new LauncherTab { Name = "Web", Kind = LauncherTabKinds.Web };
    web.Children.Add(new FileItem { Name = "Tool", Target = "C:\\Tool.exe" });
    Throws<InvalidDataException>(() => new DataValidator().Validate(Data(web)));
    web.Children.Clear(); web.Children.Add(new UrlItem { Name = "OpenGepa", Target = "https://example.com" });
    new DataValidator().Validate(Data(web));
}

static void TestStoreAppGrouping()
{
    var sameInitial = Enumerable.Range(1, 21).Select(index => new StoreAppEntry($"A{index:D2}", $"Package{index}!App"));
    var groups = StoreAppsService.BuildGroups(sameInitial);
    Equal(1, groups.Count); True(groups[0] is GroupNode { Name: "A", Children.Count: 21 });
    var split = StoreAppsService.BuildGroups(Enumerable.Range(1, 15).Select(index => new StoreAppEntry($"A{index:D2}", $"A{index}!App")).Append(new StoreAppEntry("B01", "B!App")));
    Equal(2, split.Count); True(split[0] is GroupNode { Name: "A", Children.Count: 15 }); True(split[1] is GroupNode { Name: "B", Children.Count: 1 });
}
static void TestGpuStoreAppDetection()
{
    var apps = new[]
    {
        new StoreAppEntry("NVIDIA Control Panel", "Nvidia!ControlPanel"),
        new StoreAppEntry("Intel Graphics Command Center", "Intel!Graphics"),
        new StoreAppEntry("Intel Arc Control", "Intel!Arc")
    };
    Equal("Nvidia!ControlPanel", StoreAppsService.FindAumid(apps, "NVIDIA Control Panel")!);
    Equal("Intel!Graphics", StoreAppsService.FindAumid(apps, "Intel Graphics Command Center")!);
    Equal("Intel!Arc", StoreAppsService.FindAumid(apps, "Intel Arc Control")!);
}
static void TestMediaKeyPresets()
{
    True(MediaKeyService.TryGetVirtualKey("media-previous", out var previous)); Equal((byte)0xB1, previous);
    True(MediaKeyService.TryGetVirtualKey("media-play-pause", out var playPause)); Equal((byte)0xB3, playPause);
    True(MediaKeyService.TryGetVirtualKey("media-next", out var next)); Equal((byte)0xB0, next);
    True(MediaKeyService.TryGetVirtualKey("media-stop", out var stop)); Equal((byte)0xB2, stop);
    True(MediaKeyService.TryGetVirtualKey("media-volume-down", out var down)); Equal((byte)0xAE, down);
    True(MediaKeyService.TryGetVirtualKey("media-volume-up", out var up)); Equal((byte)0xAF, up);
    True(MediaKeyService.TryGetVirtualKey("media-volume-mute", out var mute)); Equal((byte)0xAD, mute);
    True(!MediaKeyService.TryGetVirtualKey("unknown", out _));
}
static void TestMediaPresetHierarchy()
{
    var service = new PresetService(new StoreAppsService([new StoreAppEntry("Placeholder", "Placeholder!App")]));
    var unrecorded = service.AvailableDefinitions().Where(item => !item.RecordLaunch).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
    True(unrecorded.SetEquals(["desktop", "show-desktop", "lock", "sign-out", "sleep", "shutdown", "restart", "media-previous", "media-play-pause", "media-next", "media-stop", "media-volume-down", "media-volume-up", "media-volume-mute"]));
    var display = service.Load(new PresetSettings()).OfType<GroupNode>().Single(group => group.Name == "ディスプレイ");
    True(display.Children.OfType<PresetItem>().Select(item => item.PresetId).Take(3).SequenceEqual(["display-settings", "display-switch", "show-desktop"]));
    var system = service.Load(new PresetSettings()).OfType<GroupNode>().Single(group => group.Name == "システムとデバイス");
    Equal("all-control-panel-items", ((PresetItem)system.Children[0]).PresetId);
    var media = service.Load(new PresetSettings()).OfType<GroupNode>().Single(group => group.Name == "メディア コントロール");
    True(media.Children.OfType<PresetItem>().Select(item => item.PresetId).SequenceEqual(["media-previous", "media-play-pause", "media-next", "media-stop"]));
    True(media.Children.OfType<PresetItem>().Select(item => item.Icon).SequenceEqual(["iconSet/mediaPrevious.png", "iconSet/mediaPlayPause.png", "iconSet/mediaNext.png", "iconSet/mediaStop.png"]));
    True(media.Children.OfType<PresetItem>().Select(item => item.DisplayGlyph).SequenceEqual(["⏮", "⏯", "⏭", "⏹"]));
    var volume = media.Children.OfType<GroupNode>().Single(group => group.Name == "音量");
    var volumeItems = volume.Children.OfType<PresetItem>().ToArray();
    True(volumeItems.Select(item => item.PresetId).SequenceEqual(["media-volume-down", "media-volume-up", "media-volume-mute", "volume-mixer", "sound-settings"]));
    True(volumeItems.Select(item => item.Icon).SequenceEqual(["iconSet/volumeDown.png", "iconSet/volumeUp.png", "iconSet/volumeMute.png", null, null]));
    True(volumeItems.Select(item => item.DisplayGlyph).SequenceEqual(["🔈", "🔊", "🔇", "⚙", "⚙"]));
    var definitions = service.AvailableDefinitions();
    var mixer = definitions.Single(item => item.Id == "volume-mixer");
    var sound = definitions.Single(item => item.Id == "sound-settings");
    True(mixer is { Name: "音量ミキサー", FileName: "ms-settings:apps-volume", Arguments: "", RunAsAdmin: false, RequiresConfirmation: false });
    True(sound is { Name: "サウンド設定", FileName: "ms-settings:sound", Arguments: "", RunAsAdmin: false, RequiresConfirmation: false });
    Equal("⚙", new PresetItem { PresetId = "settings" }.DisplayGlyph);
}
static void TestStoreAppRefreshCache()
{
    var calls = 0;
    using var release = new ManualResetEventSlim();
    var service = new StoreAppsService(() =>
    {
        Interlocked.Increment(ref calls); release.Wait();
        return [new StoreAppEntry("Cached App", "Cached!App")];
    });
    Equal(0, service.Load().Count); True(service.FindAumid("Cached App") is null); Equal(0, calls);
    var first = service.RefreshAsync(); var second = service.RefreshAsync();
    True(ReferenceEquals(first, second));
    SpinWait.SpinUntil(() => Volatile.Read(ref calls) == 1, 2_000); Equal(1, calls);
    release.Set(); Task.WhenAll(first, second).GetAwaiter().GetResult();
    True(service.HasLoaded); Equal(1, calls);
    var group = service.Load().Single() as GroupNode; True(group is not null);
    Equal("Cached App", group!.Children.Single() is StoreAppItem item ? item.Name : "");
}
static void TestTrayToggleRules()
{
    Equal(LauncherToggleAction.Show, LauncherToggleRules.Decide(false, false));
    Equal(LauncherToggleAction.Show, LauncherToggleRules.Decide(false, true));
    Equal(LauncherToggleAction.Activate, LauncherToggleRules.Decide(true, false));
    Equal(LauncherToggleAction.Hide, LauncherToggleRules.Decide(true, true));
}

static void TestWindowsMenuMerge()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); var current = Path.Combine(root, "current"); var allUsers = Path.Combine(root, "all");
    try
    {
        Directory.CreateDirectory(Path.Combine(current, "Tools")); Directory.CreateDirectory(Path.Combine(allUsers, "Tools"));
        File.WriteAllText(Path.Combine(current, "Tools", "Same.lnk"), "current"); File.WriteAllText(Path.Combine(allUsers, "Tools", "Same.lnk"), "all"); File.WriteAllText(Path.Combine(allUsers, "Tools", "AllOnly.lnk"), "all");
        var service = new WindowsMenuService(current, allUsers); var group = (WindowsMenuGroupNode)service.Load(new WindowsMenuSettings()).Single();
        Equal(2, group.Children.Count); var same = group.Children.OfType<WindowsMenuShortcutItem>().Single(item => item.Name == "Same"); Equal(WindowsMenuSource.CurrentUser, same.Source);
        var refreshed = (WindowsMenuGroupNode)service.Load(new WindowsMenuSettings()).Single(); Equal(group.Id, refreshed.Id); Equal(same.Id, refreshed.Children.OfType<WindowsMenuShortcutItem>().Single(item => item.Name == "Same").Id);
    }
    finally { Directory.Delete(root, true); }
}

static void TestWindowsMenuRuntimeCacheSurvivesUnrelatedCommit()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize();
        var windowsMenu = app.Data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.WindowsMenu);
        var cached = new ObservableCollection<LauncherNode> { new WindowsMenuGroupNode { Id = "windows-menu-group", Name = "Tools" } };
        windowsMenu.RuntimeChildren = cached;

        var launcherId = app.Data.Tabs.First(tab => !tab.IsSystemTab).Id;
        True(app.TryCommit(data => data.Tabs.Single(tab => tab.Id == launcherId).Children.Add(new FileItem { Name = "Tool", Target = "C:\\Tools\\Tool.exe" }), out var error), error);
        var afterUnrelatedCommit = app.Data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.WindowsMenu);
        True(ReferenceEquals(cached, afterUnrelatedCommit.RuntimeChildren));
        True(RuntimeTabCacheRules.CanReuse(afterUnrelatedCommit, DateOnly.FromDateTime(DateTime.Now)));

        True(app.TryCommit(data => data.WindowsMenu.FoldersFirst = !data.WindowsMenu.FoldersFirst, out error), error);
        var afterSettingsChange = app.Data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.WindowsMenu);
        True(afterSettingsChange.RuntimeChildren is null);
    }
    finally { Directory.Delete(root, true); }
}

static void TestBookmarkImport()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var file = Path.Combine(root, "bookmarks.html");
        File.WriteAllText(file, "<DL><p><DT><H3>ブックマーク バー</H3><DL><p><DT><A HREF=\"https://example.com\" ICON=\"data:image/png;base64,AA==\">Example</A><DT><A HREF=\"https://example.org\">Example</A></DL><p></DL><p>");
        var result = new WebBookmarkService().Import(file, []); var imported = result.Root!; Equal(1, imported.Children.Count);
        var source = (GroupNode)imported.Children[0]; Equal("ブックマーク バー", source.Name); Equal("Example_1", ((UrlItem)source.Children[1]).Name);
        Equal("data:image/png;base64,AA==", result.IconCandidates.Single(candidate => candidate.Url == "https://example.com/").EmbeddedIcon);
        var tab = new LauncherTab { Name = "Web", Kind = LauncherTabKinds.Web }; imported.Order = 0; tab.Children.Add(imported); new DataValidator().Validate(Data(tab));
        File.WriteAllText(file, "<DL><p><DT><A HREF=\"https://example.com\">good</A><DT><A HREF=\"place:sort=8\">bad</A></DL><p>");
        var skipped = new WebBookmarkService().Import(file, []); Equal(1, skipped.ImportedCount); Equal(1, skipped.Skipped.Count); Equal("place:sort=8", skipped.Skipped[0].Url);
    }
    finally { Directory.Delete(root, true); }
}

static void TestV02ProfileCompatibility()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize();
        var tab = new LauncherTab
        {
            Name = "v0.2 Web",
            Kind = LauncherTabKinds.Web,
            Order = 0,
            Children = new ObservableCollection<LauncherNode> { new UrlItem { Name = "Example", Target = "https://example.com", Order = 0 } }
        };
        var profile = Path.Combine(root, "v0.2-profile.ogp");
        using (var archive = System.IO.Compression.ZipFile.Open(profile, System.IO.Compression.ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "manifest.json", System.Text.Json.JsonSerializer.Serialize(new { format = "OpenGepaProfile", formatVersion = 1, createdAt = "2026-09-05T00:00:00+09:00", createdBy = "OpenGepa", appVersion = "0.2.0" }, app.Store.JsonOptions));
            WriteZipEntry(archive, "settings.json", System.Text.Json.JsonSerializer.Serialize(new { selectedTabId = tab.Id, appearance = new AppearanceSettings(), itemLaunch = new ItemLaunchSettings(), defaultIcons = new DefaultIconSettings(), tabs = new[] { new { tab.Id, tab.IsVisible, tab.Order } } }, app.Store.JsonOptions));
            WriteZipEntry(archive, $"menus/{tab.Id}.json", System.Text.Json.JsonSerializer.Serialize(tab, app.Store.JsonOptions));
        }
        var loaded = app.ProfileService.Load(profile);
        var restored = loaded.Tabs.Single(item => item.Id == tab.Id);
        Equal("v0.2 Web", restored.Name); Equal("Example", ((UrlItem)restored.Children.Single()).Name);
        True(loaded.Tabs.Any(item => item.Kind == LauncherTabKinds.History));
        True(loaded.Tabs.Any(item => item.Kind == LauncherTabKinds.Frequency));
    }
    finally { Directory.Delete(root, true); }
}

static void TestLauncherTabDeletion()
{
    var launcher = new LauncherTab { Name = "Launcher", Order = 0, Children = new ObservableCollection<LauncherNode> { new FileItem { Name = "Tool", Target = "C:\\Tool.exe" } } };
    var history = new LauncherTab { Name = "起動履歴", Kind = LauncherTabKinds.History, Order = 1 };
    var data = new OpenGepaData { SelectedTabId = launcher.Id, Tabs = new ObservableCollection<LauncherTab> { launcher, history } };
    True(LauncherTabDeletionRules.TryDelete(data, launcher.Id));
    Equal(1, data.Tabs.Count); Equal(history.Id, data.SelectedTabId); Equal(0, history.Order);
    True(!LauncherTabDeletionRules.TryDelete(data, history.Id));
    True(LauncherTabDeletionRules.ConfirmationMessage(launcher).Contains("すべてのGroup、項目、区切り線"));
    True(LauncherTabDeletionRules.ConfirmationMessage(launcher).Contains("元に戻せません"));
}

static void TestSeparatorInteractionRules()
{
    True(!SeparatorInteractionRules.AllowsLauncherSelection(System.Windows.Input.ModifierKeys.None));
    True(!SeparatorInteractionRules.AllowsLauncherSelection(System.Windows.Input.ModifierKeys.Shift));
    True(SeparatorInteractionRules.AllowsLauncherSelection(System.Windows.Input.ModifierKeys.Control));
    True(SeparatorInteractionRules.AllowsLauncherSelection(System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift));
}

static void TestTabStripLayoutRules()
{
    Equal(88d, TabStripLayoutRules.GetColumnWidth(false));
    Equal(98d, TabStripLayoutRules.GetColumnWidth(true));
}

static void TestV02UsageTabMigration()
{
    WithStore((_, store) =>
    {
        var data = Data(new LauncherTab { Name = "Launcher", Order = 0 }); BuiltInTabs.Ensure(data);
        data.Tabs.Remove(data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.History));
        data.Tabs.Remove(data.Tabs.Single(tab => tab.Kind == LauncherTabKinds.Frequency));
        var legacy = store.Serialize(data).Replace("\"formatVersion\": 3", "\"formatVersion\": 2", StringComparison.Ordinal);
        var migrated = store.Deserialize(legacy); var ordered = migrated.Tabs.OrderBy(tab => tab.Order).ToList();
        Equal(LauncherTabKinds.History, ordered[^2].Kind); Equal(LauncherTabKinds.Frequency, ordered[^1].Kind);
        True(ordered[^2].IsVisible); True(ordered[^1].IsVisible);
    });
}

static void TestUsageTabDateRefresh()
{
    var today = new DateOnly(2026, 9, 7);
    var history = new LauncherTab { Kind = LauncherTabKinds.History, RuntimeChildren = [], RuntimeChildrenLocalDate = today.AddDays(-1) };
    True(!RuntimeTabCacheRules.CanReuse(history, today));
    history.RuntimeChildrenLocalDate = today;
    True(RuntimeTabCacheRules.CanReuse(history, today));

    var frequency = new LauncherTab { Kind = LauncherTabKinds.Frequency, RuntimeChildren = [], RuntimeChildrenLocalDate = today.AddDays(-1) };
    True(!RuntimeTabCacheRules.CanReuse(frequency, today));
    var windowsMenu = new LauncherTab { Kind = LauncherTabKinds.WindowsMenu, RuntimeChildren = [] };
    True(RuntimeTabCacheRules.CanReuse(windowsMenu, today));
}

static void TestBookmarkSeparatorRoundTrip()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var source = Path.Combine(root, "source.html"); var exported = Path.Combine(root, "exported.html");
        File.WriteAllText(source, "<DL><p><DT><H3>Folder</H3><DL><p><DT><A HREF=\"https://example.com\">Before</A><DT><HR><DT><A HREF=\"https://example.org\">After</A></DL><p></DL><p>");
        var imported = new WebBookmarkService().Import(source, []).Root!;
        var folder = (GroupNode)imported.Children.Single(); True(folder.Children[1] is SeparatorItem);
        var tab = new LauncherTab { Name = "Web", Kind = LauncherTabKinds.Web, Children = imported.Children };
        new WebBookmarkService().Export(exported, tab); var html = File.ReadAllText(exported); True(html.Contains("<DT><HR>", StringComparison.Ordinal));
        File.WriteAllText(source, "<DL><p><DT><HR></DL><p>");
        var separatorOnly = new WebBookmarkService().Import(source, []);
        True(separatorOnly.Root!.Children.Single() is SeparatorItem);
        Equal(0, separatorOnly.ImportedCount); Equal(1, separatorOnly.ImportedSeparatorCount);
        Equal("0件のブックマークと1件の区切り線を取り込みました。", separatorOnly.Summary);
    }
    finally { Directory.Delete(root, true); }
}

static void TestSeparatorPersistence()
{
    WithStore((_, store) =>
    {
        var web = new LauncherTab { Name = "Web", Kind = LauncherTabKinds.Web };
        web.Children.Add(new UrlItem { Name = "Before", Target = "https://example.com", Order = 0 });
        web.Children.Add(new SeparatorItem { Order = 1 });
        web.Children.Add(new UrlItem { Name = "After", Target = "https://example.org", Order = 2 });
        var restored = store.Deserialize(store.Serialize(Data(web))); new DataValidator().Validate(restored);
        True(restored.Tabs.Single(tab => !tab.IsSystemTab).Children[1] is SeparatorItem);
    });
}

static void TestUsageRecording()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var paths = new AppPaths(root); paths.EnsureWritable(); var node = new FileItem { Name = ">WBS.xls", Target = "C:\\WBS.xls" };
        using var usage = new UsageService(paths, identity => identity.Kind == UsageIdentity.Node && identity.Id == node.Id ? node : null, (_, _) => "icon/last-recorded.png");
        usage.RecordSuccessfulLaunch(node); usage.RecordSuccessfulLaunch(node); usage.Flush();
        Equal(2, usage.Data.History.Count); Equal(2L, usage.Data.Frequencies.Single().TotalCount);
        Equal("icon/last-recorded.png", usage.Data.History[0].Icon);
        var historyItem = (UsageDisplayItem)((GroupNode)usage.BuildHistory().Single()).Children.Single(); Equal(">WBS.xls", historyItem.Name); Equal("2回", historyItem.CountDetail); True(historyItem.TimeDetail!.StartsWith("最終 ", StringComparison.Ordinal));
        var frequencyItem = (UsageDisplayItem)usage.BuildFrequency(UsagePeriods.Recent30Days).Single(); Equal(">WBS.xls", frequencyItem.Name); Equal("2回", frequencyItem.Detail);
        True(usage.TryRemoveHistoryTarget(historyItem.UsageKey, out var error), error); Equal(0, usage.Data.History.Count); Equal(2L, usage.Data.Frequencies.Single().TotalCount);
        usage.RecordSuccessfulLaunch(node); Equal(1, usage.Data.History.Count); Equal(3L, usage.Data.Frequencies.Single().TotalCount);
        True(usage.TryExclude(node, out error), error); Equal(0, usage.Data.History.Count); Equal(0, usage.Data.Frequencies.Count); Equal(1, usage.GetExclusions().Count);
        usage.RecordSuccessfulLaunch(node); Equal(0, usage.Data.History.Count);
        True(usage.TryRemoveExclusion(UsageIdentity.FromNode(node)!.Key, out error), error); usage.RecordSuccessfulLaunch(node); Equal(1, usage.Data.History.Count);
    }
    finally { Directory.Delete(root, true); }
}

static void TestUsageIconSnapshot()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var paths = new AppPaths(root); paths.EnsureWritable();
        var source = Path.Combine(paths.IconDirectory, "source.png"); WritePng(source, System.Drawing.Color.Purple);
        var captured = new IconService(paths).TryCaptureUsageIcon(new UrlItem { Name = "Site", Target = "https://example.com" }, "icon/source.png", "node:test");
        True(captured is not null && captured.StartsWith("icon/usage_", StringComparison.Ordinal));
        var capturedPath = Path.Combine(root, captured!.Replace('/', Path.DirectorySeparatorChar));
        True(File.Exists(capturedPath)); File.Delete(source); True(File.Exists(capturedPath));
        using var image = System.Drawing.Image.FromFile(capturedPath); Equal(System.Drawing.Imaging.ImageFormat.Png.Guid, image.RawFormat.Guid);
    }
    finally { Directory.Delete(root, true); }
}

static void TestUsagePeriods()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var paths = new AppPaths(root); paths.EnsureWritable(); var node = new UrlItem { Name = "Site", Target = "https://example.com" }; var identity = UsageIdentity.FromNode(node)!; var today = DateOnly.FromDateTime(DateTime.Now);
        new UsageStore(paths).Save(new UsageData { Frequencies = [new UsageAggregate { Target = identity, TotalCount = 6, LastLaunchedAtUtc = DateTimeOffset.UtcNow, DailyCounts = [new DailyUsageCount { Date = today.AddDays(-30), Count = 4 }, new DailyUsageCount { Date = today, Count = 2 }] }] });
        using var usage = new UsageService(paths, value => value.Key == identity.Key ? node : null);
        Equal("2回", ((UsageDisplayItem)usage.BuildFrequency(UsagePeriods.Recent30Days).Single()).Detail);
        Equal("6回", ((UsageDisplayItem)usage.BuildFrequency(UsagePeriods.AllTime).Single()).Detail); usage.Flush();
        Equal(1, new UsageStore(paths).Load().Frequencies.Single().DailyCounts.Count);
    }
    finally { Directory.Delete(root, true); }
}

static void TestUnreadableUsageData()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var paths = new AppPaths(root); paths.EnsureWritable(); File.WriteAllText(paths.UsageFile, "not json");
        using var usage = new UsageService(paths, _ => null); Equal(0, usage.Data.History.Count); Equal(0, usage.Data.Frequencies.Count); Equal(0, usage.Data.Excluded.Count);
    }
    finally { Directory.Delete(root, true); }
}

static void TestProfileSpecialTabExclusion()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
    try
    {
        var app = AppService.Create(root); app.Initialize(); var link = Path.Combine(app.Paths.ShortcutDirectory, "portable.lnk"); File.WriteAllText(link, "test");
        var tab = new LauncherTab { Name = "Portable", Children = new ObservableCollection<LauncherNode> { new FileItem { Name = "Portable", Target = link } } }; var local = Data(tab); local.LauncherWindow.PositionMode = LauncherWindowSettings.Session; local.Usage.FrequencyPeriod = UsagePeriods.AllTime; app.ReplaceData(local);
        var profile = Path.Combine(root, "profile.ogp"); app.ProfileService.Save(profile);
        using (var archive = System.IO.Compression.ZipFile.OpenRead(profile))
        {
            True(archive.Entries.All(entry => !entry.FullName.Contains(BuiltInTabs.WindowsMenuId, StringComparison.OrdinalIgnoreCase)));
            True(archive.GetEntry("shortcuts/portable.lnk") is not null);
            using var reader = new StreamReader(archive.GetEntry("settings.json")!.Open()); True(!reader.ReadToEnd().Contains("launcherWindow", StringComparison.OrdinalIgnoreCase));
        }
        var loaded = app.ProfileService.Load(profile); True(loaded.Tabs.Any(item => item.Kind == LauncherTabKinds.WindowsMenu));
        Equal(LauncherWindowSettings.Cursor, loaded.LauncherWindow.PositionMode); Equal(UsagePeriods.AllTime, loaded.Usage.FrequencyPeriod);
        Equal(link, ((FileItem)loaded.Tabs.Single(item => item.Name == "Portable").Children.Single()).Target);
    }
    finally { Directory.Delete(root, true); }
}

static void TestDefaultDataSeeding()
{
    WithStore((paths, store) =>
    {
        var template = new LauncherTab { Name = "From default" };
        File.WriteAllText(paths.DefaultDataFile, store.Serialize(Data(template)));
        var first = store.Load(); Equal(DataSource.New, first.Source); Equal("From default", first.Data.Tabs.First(tab => !tab.IsSystemTab).Name); True(File.Exists(paths.DataFile));
        first.Data.Tabs.First(tab => !tab.IsSystemTab).Name = "Current"; store.Save(first.Data);
        var second = store.Load(); Equal(DataSource.Current, second.Source); Equal("Current", second.Data.Tabs.First(tab => !tab.IsSystemTab).Name);
    });
}

static void TestDeferredPersistence()
{
    WithStore((_, store) =>
    {
        var first = Data(new LauncherTab { Name = "First", Order = 0 });
        var second = store.Clone(first); second.Tabs[0].Name = "Second";
        using var queue = new DataSaveQueue(store, TimeSpan.FromSeconds(10));
        queue.RequestDeferredSave(first, 1);
        queue.SaveNowAsync(second, 2).GetAwaiter().GetResult();
        queue.Flush();
        Equal("Second", store.Load().Data.Tabs.Single(tab => !tab.IsSystemTab).Name);
    });
}

static void TestMcpPresetPolicy()
{
    var service = new PresetService(new StoreAppsService([new StoreAppEntry("Placeholder", "Placeholder!App")]));
    var definitions = service.AllDefinitions(); Equal(70, definitions.Count); Equal(70, definitions.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count());
    var allControlPanelItems = definitions.Single(item => item.Id == "all-control-panel-items");
    Equal("システムとデバイス", allControlPanelItems.Group); Equal("explorer.exe", allControlPanelItems.FileName); Equal("shell:::{ED7BA470-8E54-465E-825C-99712043E01C}", allControlPanelItems.Arguments); True(!allControlPanelItems.AllowMcp);
    var expectedAllowed = new[]
    {
        "settings", "search", "explorer", "desktop", "documents", "pictures", "music", "recent", "this-pc", "recycle-bin",
        "installed-apps", "default-apps", "microsoft-store", "nvidia-control-panel", "amd-software", "intel-graphics-command-center", "intel-arc-control",
        "system", "mouse-settings", "display-settings", "bluetooth-settings", "printers-settings", "event-viewer", "task-manager", "resource-monitor", "performance-monitor",
        "windows-security", "windows-update", "media-previous", "media-play-pause", "media-next", "media-stop", "media-volume-down", "media-volume-up", "media-volume-mute"
    };
    True(definitions.Where(item => item.AllowMcp).Select(item => item.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(expectedAllowed.OrderBy(id => id, StringComparer.Ordinal), StringComparer.Ordinal), "MCP許可Presetが仕様と一致しません。");
}

static void TestMcpCoordinator()
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path);
    try
    {
        var app = AppService.Create(path); app.Initialize();
        var first = new FileItem { Name = "Paint", Target = "C:\\Tools\\Paint.exe", Description = "透過画像を編集する", Order = 0 };
        var second = new UrlItem { Name = "Docs", Target = "https://example.com/docs", Order = 1 };
        var tab = new LauncherTab { Name = "Tools", Description = "道具", Children = new ObservableCollection<LauncherNode> { first, second } };
        var data = Data(tab); data.Mcp.Enabled = true; app.ReplaceData(data);
        var coordinator = new McpCoordinator(app);

        var listed = McpCall(coordinator, "session-a", "list_tabs", new { include_hidden = false }); True(listed.Success);
        var tabRef = listed.Data!.Value.GetProperty("items")[0].GetProperty("ref").GetString()!;
        var browsed = McpCall(coordinator, "session-a", "browse_items", new { parent_ref = tabRef, limit = 1 }); True(browsed.Success);
        var itemRef = browsed.Data!.Value.GetProperty("items")[0].GetProperty("ref").GetString()!;
        var cursor = browsed.Data.Value.GetProperty("next_cursor").GetString()!;

        var detail = McpCall(coordinator, "session-a", "get_item", new { @ref = itemRef, include_target = false }); True(detail.Success); True(!detail.Data!.Value.TryGetProperty("target", out _));
        var targetDetail = McpCall(coordinator, "session-a", "get_item", new { @ref = itemRef, include_target = true }); Equal("file", targetDetail.Data!.Value.GetProperty("target").GetProperty("kind").GetString());
        var forged = McpCall(coordinator, "session-b", "get_item", new { @ref = itemRef }); True(!forged.Success); Equal("invalid_ref", forged.Error);
        var searched = McpCall(coordinator, "session-a", "search_items", new { query = "透過画像", limit = 30 }); True(searched.Success); Equal("Paint", searched.Data!.Value.GetProperty("items")[0].GetProperty("name").GetString());

        var atomicFailure = McpCall(coordinator, "session-a", "update_descriptions", new { updates = new object[] { new { @ref = itemRef, description = "変更後" }, new { @ref = "forged", description = "失敗" } } });
        True(!atomicFailure.Success); Equal("透過画像を編集する", ((FileItem)app.Data.Tabs[0].Children[0]).Description);
        var updated = McpCall(coordinator, "session-a", "update_descriptions", new { updates = new[] { new { @ref = itemRef, description = "  変更後  " } } }); True(updated.Success); Equal("変更後", ((FileItem)app.Data.Tabs[0].Children[0]).Description);
        var staleCursor = McpCall(coordinator, "session-a", "browse_items", new { parent_ref = tabRef, limit = 1, cursor }); True(!staleCursor.Success); Equal("invalid_cursor", staleCursor.Error);

        var disabledData = app.Store.Clone(app.Data); disabledData.Mcp.Enabled = false; app.ReplaceData(disabledData);
        var disabled = McpCall(coordinator, "session-a", "list_tabs", new { include_hidden = false }); True(disabled.Success); Equal("disabled", disabled.Data!.Value.GetProperty("status").GetString());
    }
    finally { Directory.Delete(path, true); }
}

static void TestGeminiSchemaCompatibility()
{
    var schema = JsonNode.Parse("{\"type\":[\"array\",\"null\"],\"items\":{\"type\":[\"string\",\"null\"]},\"default\":null}")!;
    var normalized = GeminiSchemaCompatibility.NormalizeNullableArray(schema).AsObject();
    Equal("array", normalized["type"]!.GetValue<string>());
    Equal("string", normalized["items"]!["type"]!.GetValue<string>());
    True(normalized["default"] is JsonArray { Count: 0 });
}

static void TestSignedUpdatePackage()
{
    var root = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N"));
    var version = "0.5.2"; var zipPath = Path.Combine(root, "OpenGepa-0.5.2-win-x64.zip");
    Directory.CreateDirectory(root);
    try
    {
        CreateUpdateZip(zipPath, version, null);
        var manifest = new UpdateManifest("OpenGepa", "ruminar/OpenGepa", version, "win-x64", Path.GetFileName(zipPath), new FileInfo(zipPath).Length, UpdatePackage.HashFile(zipPath));
        var manifestBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(manifest, UpdatePackage.Json);
        using var rsa = RSA.Create(2048);
        var profile = new UpdateProfile("ruminar/OpenGepa", "OpenGepa", new() { ["test"] = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()) });
        var signatures = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new[] { new UpdateSignature("test", Convert.ToBase64String(rsa.SignData(manifestBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))) }, UpdatePackage.Json);
        var verified = UpdatePackage.ReadManifest(manifestBytes, signatures, profile, version);
        var extracted = Path.Combine(root, "extracted");
        using (var stream = File.OpenRead(zipPath)) { UpdatePackage.VerifyZip(stream, verified); UpdatePackage.Extract(stream, extracted, version); }
        True(File.Exists(Path.Combine(extracted, "app", "versions", version, "opengepa.default.json")));

        var unsafeZip = Path.Combine(root, "unsafe.zip"); CreateUpdateZip(unsafeZip, version, "opengepa.json");
        using var unsafeStream = File.OpenRead(unsafeZip);
        Throws<InvalidDataException>(() => UpdatePackage.Extract(unsafeStream, Path.Combine(root, "unsafe"), version));
    }
    finally { Directory.Delete(root, true); }
}

static void CreateUpdateZip(string path, string version, string? extraFile)
{
    var prefix = $"app/versions/{version}/";
    using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var name in new[] { "OpenGepa.exe", "OpenGepa.Mcp.exe", "README.md", "RELEASE_NOTES.md", prefix + "OpenGepa.exe", prefix + "OpenGepa.dll", prefix + "OpenGepa.deps.json", prefix + "OpenGepa.runtimeconfig.json", prefix + "OpenGepa.Mcp.exe", prefix + "OpenGepa.Mcp.dll", prefix + "OpenGepa.Mcp.deps.json", prefix + "OpenGepa.Mcp.runtimeconfig.json", prefix + "opengepa.default.json", prefix + ".package-files.json" })
        WriteZipEntry(archive, name, "test");
    if (extraFile is not null) WriteZipEntry(archive, prefix + extraFile, "user data");
}

static IpcResponse McpCall(McpCoordinator coordinator, string session, string operation, object payload)
{
    var request = new IpcRequest { SessionId = session, Operation = operation, Payload = System.Text.Json.JsonSerializer.SerializeToElement(payload, Wire.Options) };
    return coordinator.HandleAsync(request).GetAwaiter().GetResult();
}

static void WritePng(string path, System.Drawing.Color color)
{
    using var image = new System.Drawing.Bitmap(2, 2); using var graphics = System.Drawing.Graphics.FromImage(image); graphics.Clear(color); image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
}

static void WriteZipEntry(System.IO.Compression.ZipArchive archive, string name, string content)
{
    using var writer = new StreamWriter(archive.CreateEntry(name).Open()); writer.Write(content);
}

static void PumpDispatcher()
{
    var frame = new System.Windows.Threading.DispatcherFrame();
    System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => frame.Continue = false, System.Windows.Threading.DispatcherPriority.Background);
    System.Windows.Threading.Dispatcher.PushFrame(frame);
}

static OpenGepaData Data(LauncherTab tab) => new() { SelectedTabId = tab.Id, Tabs = new ObservableCollection<LauncherTab> { tab } };

static void WithStore(Action<AppPaths, DataStore> action)
{
    var path = Path.Combine(Path.GetTempPath(), "OpenGepa.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    try { var paths = new AppPaths(path); paths.EnsureWritable(); action(paths, new DataStore(paths, new DataValidator())); }
    finally { Directory.Delete(path, true); }
}

static void True(bool value, string? message = null) { if (!value) throw new InvalidOperationException(message ?? "Expected true."); }
static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}, got {actual}."); }
static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
