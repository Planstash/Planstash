using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Models;
using Planstash.Desktop;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.DependencyInjection;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;
using Planstash.Desktop.Views;

namespace Planstash.Tests;

[CollectionDefinition(nameof(MainWindowLayoutTests), DisableParallelization = true)]
public sealed class NotParallel;

[Collection(nameof(MainWindowLayoutTests))]
public sealed class MainWindowLayoutTests(MainWindowLayoutTests.Ui ui) : IClassFixture<MainWindowLayoutTests.Ui>, IDisposable
{
    public sealed class Ui : IDisposable
    {
        public HeadlessUnitTestSession Session { get; } = HeadlessUnitTestSession.StartNew(typeof(MainWindowLayoutTests));

        public void Dispose() => Session.Dispose();
    }

    private const string Agent = "mcp:codex";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-layout-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private ServiceProvider Services() => new ServiceCollection()
        .AddPlanstashDesktop(Path.Combine(_temp, "db", "planstash.db"), installer: new McpBinaryInstaller("", Path.Combine(_temp, "planstash")))
        .AddSingleton<ISettingsStore>(new JsonSettingsStore(Path.Combine(_temp, "settings.json")) { UpdateInterval = UpdateInterval.Off })
        .BuildServiceProvider();

    private (string Busy, string Long) Seed(ServiceProvider services)
    {
        var root = Path.Combine(_temp, "code");
        Directory.CreateDirectory(Path.Combine(root, "shop-api", ".git"));
        Directory.CreateDirectory(Path.Combine(root, "shop-api", "plans"));
        File.WriteAllText(Path.Combine(root, "shop-api", "plans", "payment-endpoints-of-the-public-api.md"),
            "---\nverify: dotnet test\n---\n# Payments\n\nSee `src/Payments/Handler.cs` and `src/Payments/Old.cs`.\n");
        services.GetRequiredService<IScanService>().Scan(root);
        var plans = services.GetRequiredService<IPlanService>();
        var busy = plans.AllPlans().Single().Id;
        var other = plans.SavePlan("Long", string.Join("\n\n", Enumerable.Range(0, 200).Select(i => $"Line {i}"))).Id;
        services.GetRequiredService<IRelationService>().AddDependency(busy, other);
        var claim = services.GetRequiredService<IClaimService>().Claim(busy, new ClaimRequest("payments, Codex", "main"), Agent);
        services.GetRequiredService<IQuestionService>().Ask(busy,
            "Should refunds be allowed after 30 days, or does the shop policy end at 14 days?", claim.ClaimToken, Agent);
        return (busy, other);
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
    }

    private static Rect Area(Control control, Visual window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private Task<bool> Show(Func<MainWindow, MainViewModel, (string Busy, string Long), Task> check) =>
        ui.Session.Dispatch(async () =>
        {
            await using var services = Services();
            var ids = Seed(services);
            var window = services.GetRequiredService<MainWindow>();
            var model = services.GetRequiredService<MainViewModel>();
            window.Show();
            await Settle();
            await check(window, model, ids);
            window.Close();
            return true;
        }, CancellationToken.None);

    [Fact]
    public Task TheDetailFitsTheSmallestWindow() => Show(async (window, model, ids) =>
    {
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        foreach (var culture in new[] { "en", "tr", "de", "ru" })
        {
            model.Language = model.Languages.Single(l => l.Name == culture);
            model.Reveal(ids.Busy);
            await Settle();

            Assert.False(model.ShowLog);
            var closed = Area(window.FindControl<ScrollViewer>("DetailScroll")!, window).Height;
            model.ShowLog = true;
            await Settle();

            var header = Area(window.FindControl<Border>("DetailHeader")!, window);
            var scroll = Area(window.FindControl<ScrollViewer>("DetailScroll")!, window);
            var tabs = Area(window.FindControl<TabControl>("LogTabs")!, window);
            var source = window.FindControl<SelectableTextBlock>("PlanSourceText")!.Bounds;
            Assert.True(source is { Height: < 30, Width: > 200 }, $"{culture}: path {source}");
            Assert.True(header.Bottom <= scroll.Top && scroll.Bottom <= tabs.Top, $"{culture}: {header} {scroll} {tabs}");
            Assert.True(scroll.Height > 120, $"{culture}: text area {scroll}");
            Assert.True(closed > scroll.Height + 100, $"{culture}: closed {closed}, open {scroll.Height}");
            var toggle = Area(window.FindControl<ToggleButton>("LogToggle")!, window);
            foreach (var tab in LogTabs(window))
                Assert.False(Area(tab, window).Intersects(toggle), $"{culture}: {Area(tab, window)} {toggle}");
            model.ShowLog = false;
            foreach (var control in window.GetVisualDescendants().OfType<Control>()
                         .Where(c => c is Button or TextBox && c.IsEffectivelyVisible && Area(c, window).Left >= header.Left))
            {
                var area = Area(control, window);
                Assert.True(area.Right <= window.ClientSize.Width + 0.5, $"{culture}: {control.GetType().Name} {control.Name} {area}");
            }
        }
    });

    private static List<TabItem> LogTabs(MainWindow window) =>
        window.FindControl<TabControl>("LogTabs")!.GetVisualDescendants().OfType<TabItem>().Where(t => t.IsEffectivelyVisible).ToList();

    private static async Task Click(MainWindow window, Control control, MouseButton button = MouseButton.Left)
    {
        var point = Area(control, window).Center;
        window.MouseDown(point, button);
        window.MouseUp(point, button);
        await Settle();
    }

    [Fact]
    public Task ATabHeaderOpensTheLogAndTheOpenOneClosesIt() => Show(async (window, model, ids) =>
    {
        model.Reveal(ids.Busy);
        await Settle();
        Assert.Equal(5, LogTabs(window).Count);

        await Click(window, LogTabs(window)[4]);
        Assert.Equal((true, 4), (model.ShowLog, model.LogTab));
        await Click(window, LogTabs(window)[1]);
        Assert.Equal((true, 1), (model.ShowLog, model.LogTab));
        await Click(window, LogTabs(window)[1]);
        Assert.False(model.ShowLog);

        model.LogTab = 4;
        model.Reveal(ids.Long);
        await Settle();
        Assert.Equal((4, 0), (LogTabs(window).Count, model.LogTab));
    });

    [Fact]
    public Task AnotherPlanStartsAtItsTop() => Show(async (window, model, ids) =>
    {
        var scroll = window.FindControl<ScrollViewer>("DetailScroll")!;
        model.Reveal(ids.Long);
        await Settle();
        scroll.Offset = new Vector(0, 500);
        await Settle();

        model.Reload();
        await Settle();
        Assert.Equal(500, scroll.Offset.Y);

        Assert.True(model.CreatePlan("Another", string.Join("\n\n", Enumerable.Range(0, 200)), null));
        await Settle();
        Assert.Equal(0, scroll.Offset.Y);
    });

    private static readonly RawInputModifiers Command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static async Task Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        await Settle();
    }

    [Fact]
    public Task ShortcutsReachThePlanFromTheKeyboard() => Show(async (window, model, ids) =>
    {
        var search = window.FindControl<TextBox>("SearchBox")!;
        var list = window.FindControl<ListBox>("PlanList")!;
        await Press(window, Key.F, Command);
        Assert.True(search.IsFocused);

        model.Search = "Long";
        await Press(window, Key.Down);
        Assert.Equal(ids.Long, model.Selected?.Id);
        Assert.True(list.IsKeyboardFocusWithin);

        await Press(window, Key.D3, Command);
        Assert.Equal(PlanStatus.Closed, model.Selected?.StatusValue);

        await Press(window, Key.C, Command | RawInputModifiers.Shift);
        Assert.Equal($"planstash://plan/{ids.Long}", await window.Clipboard!.TryGetTextAsync());

        await Press(window, Key.E, Command);
        var edit = Assert.IsType<EditPlanWindow>(Assert.Single(window.OwnedWindows));
        edit.Close();
        await Settle();

        await Press(window, Key.F, Command);
        await Press(window, Key.Escape);
        Assert.Equal("", model.Search);
        Assert.Equal(2, model.Rows.Count);
    });

    [Fact]
    public Task UnsavedTextIsDiscardedOnlyWhenConfirmed() => Show(async (window, model, ids) =>
    {
        model.Reveal(ids.Long);
        var text = model.Markdown;
        await Press(window, Key.E, Command);
        var edit = Assert.IsType<EditPlanWindow>(Assert.Single(window.OwnedWindows));
        ((PlanEditViewModel)edit.DataContext!).Text = "changed";

        await Press(edit, Key.Escape);
        var question = Assert.Single(edit.OwnedWindows);
        await Press(question, Key.Escape);
        Assert.True(edit.IsVisible);
        Assert.Empty(edit.OwnedWindows);

        await Press(edit, Key.S, Command);
        Assert.False(edit.IsVisible);
        Assert.NotEqual(text, model.Markdown);
        Assert.Equal("changed", model.Markdown);
    });

    [Fact]
    public Task DeletingFromTheListAsksFirst() => Show(async (window, model, ids) =>
    {
        var (key, modifiers) = OperatingSystem.IsMacOS() ? (Key.Back, Command) : (Key.Delete, RawInputModifiers.None);
        var list = window.FindControl<ListBox>("PlanList")!;
        model.Reveal(ids.Long);
        await Settle();

        window.FindControl<TextBox>("NoteBox")!.Focus();
        await Press(window, key, modifiers);
        Assert.Empty(window.OwnedWindows);

        list.ContainerFromItem(model.Selected!)!.Focus();
        await Press(window, key, modifiers);
        await Press(Assert.Single(window.OwnedWindows), Key.Escape);
        Assert.Equal(2, model.Rows.Count);

        await Press(window, key, modifiers);
        var dialog = Assert.Single(window.OwnedWindows);
        dialog.GetVisualDescendants().OfType<Button>().Last().RaiseEvent(new(Button.ClickEvent));
        await Settle();
        Assert.Equal(ids.Busy, Assert.Single(model.Rows).Id);

        list.ContainerFromItem(model.Rows[0])!.Focus();
        model.Selected = model.Rows[0];
        await Press(window, key, modifiers);
        Assert.Empty(window.OwnedWindows);
    });

    [Fact]
    public Task TheContextMenuFitsWhatIsSelected() => Show(async (window, model, ids) =>
    {
        var list = window.FindControl<ListBox>("PlanList")!;
        var menu = list.ContextMenu!;
        MenuItem Item(string name) => menu.Items.OfType<MenuItem>().Single(i => i.Name == name);
        Control Row(string id) => list.ContainerFromItem(model.Rows.Single(r => r.Id == id))!;

        await Click(window, Row(ids.Long), MouseButton.Right);
        Assert.Equal(ids.Long, model.Selected?.Id);
        Assert.True(Item("EditItem").IsVisible && Item("EditItem").IsEnabled && Item("DeleteItem").IsEnabled);
        Assert.False(Item("OpenItem").IsVisible);
        var statuses = Item("StatusItem").Items.OfType<MenuItem>().ToList();
        Assert.Equal(PlanStatus.Settable, statuses.Select(i => i.Tag));
        Assert.Equal(PlanStatus.Open, Assert.Single(statuses, i => i.IsChecked).Tag);
        Assert.All(statuses, i => Assert.False(string.IsNullOrEmpty(i.Header as string)));
        menu.Close();

        list.SelectAll();
        await Click(window, Row(ids.Long), MouseButton.Right);
        Assert.Equal(2, list.SelectedItems!.Count);
        Assert.False(Item("EditItem").IsEnabled || Item("SplitItem").IsEnabled || Item("DeleteItem").IsEnabled);
        statuses[3].RaiseEvent(new(MenuItem.ClickEvent));
        await Settle();
        Assert.All(model.Rows, r => Assert.Equal(PlanStatus.Cancelled, r.StatusValue));
        menu.Close();

        list.UnselectAll();
        var area = Area(list, window);
        window.MouseDown(area.BottomLeft + new Point(20, -10), MouseButton.Right);
        window.MouseUp(area.BottomLeft + new Point(20, -10), MouseButton.Right);
        await Settle();
        Assert.False(menu.IsOpen);
    });
}
