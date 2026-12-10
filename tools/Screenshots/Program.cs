// Output files (repository root given as the first argument, default "."):
//   docs/manual/images/overview.png             Overview (also docs/assets/hero.png for the README)
//   docs/manual/images/connections.png          Connections: PROD after a connection test (5.2.3, rights, audit comment)
//   docs/manual/images/permissions.png          Tools & permissions: product tree, placeholder, hidden release, overrides
//   docs/manual/images/log.png                  Activity log
//   docs/manual/images/log-job.png              Activity log, write job of dtrack_copy_analysis (1 done, 1 skipped)
//   docs/manual/images/clients.png              Clients
//   docs/manual/images/tray.png                 Tray menu beside the read approval window
//   docs/manual/images/approval-read.png        Approval window of a read (Findings set to Ask on Atlas / Beta)
//   docs/manual/images/approval-copy.png        Approval window of dtrack_copy_analysis (Alpha 3.1 → Alpha 3.2, Alpha 3.0 skipped)
//   docs/manual/images/wizard-1-connection.png  Setup wizard, step Connection: connection test passed (QA)
//   docs/manual/images/wizard-2-products.png    Setup wizard, step Products: discovery table, (Nova) placeholder, Lab Secret unticked
//   docs/manual/images/wizard-3-product.png     Setup wizard, step Product 1 of 1 · Atlas: mode per tool group, Triage write = Ask
//   docs/manual/images/wizard-4-summary.png     Setup wizard, step Summary
//   docs/assets/hero.png                        README: copy of overview.png
//   docs/assets/feature-discovery.png           README: copy of wizard-2-products.png
//   docs/assets/feature-permissions.png         README: Tools & permissions with the read approval window in front
//   docs/assets/feature-triage.png              README: copy of approval-copy.png
//   docs/assets/feature-clients.png             README: copy of clients.png
//   docs/assets/feature-log.png                 README: copy of log.png
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DTrackMcp.Core.Connections;
using DTrackMcp.Manager;
using DTrackMcp.Manager.Core.ViewModels;
using DTrackMcp.Manager.Tray;
using DTrackMcp.Tests;

namespace DTrackMcp.Screenshots;

/// <summary>
/// Renders the real Manager views with placeholder data (see <see cref="Fixture"/>) to PNG files:
/// docs/manual/images/*.png for the manual and docs/assets/*.png for the README (list at the top of this file).
/// Usage: Screenshots.exe [repository root]. Exit code 1 when a view fails to render, 2 when the root is wrong.
/// </summary>
public static class Program
{
    /// <summary>Pixels per DIP: 2 gives sharp images on high-density screens; the docs show them at half size.</summary>
    private const double Scale = 2.0;

    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
        if (!Directory.Exists(Path.Combine(root, "src", "DTrackMcp.Manager")) || !Directory.Exists(Path.Combine(root, "docs")))
        {
            Console.Error.WriteLine($"{root} is not the repository root (src/DTrackMcp.Manager or docs missing).");
            return 2;
        }

        var manual = Path.Combine(root, "docs", "manual", "images");
        var assets = Path.Combine(root, "docs", "assets");
        Directory.CreateDirectory(manual);
        Directory.CreateDirectory(assets);

        // A pipe of its own, so a running Manager on the same machine is never touched.
        Environment.SetEnvironmentVariable("DTRACKMCP_PIPE", "DTrackMcp-Screenshots-" + Guid.NewGuid().ToString("N"));

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.Light };
        foreach (var dictionary in new[] { "Colors.Light.xaml", "Theme.xaml" })
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/DTrackMcp.Manager;component/Themes/{dictionary}", UriKind.Absolute),
            });
        }

        var exit = 0;
        app.Startup += async (_, _) =>
        {
            try
            {
                await RunAsync(manual, assets);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exit = 1;
            }
            finally
            {
                app.Shutdown(exit);
            }
        };
        app.Run();
        return exit;
    }

    private static async Task RunAsync(string manual, string assets)
    {
        await using var fx = await Fixture.CreateAsync(Dispatcher.CurrentDispatcher);
        var vm = new MainViewModel(fx.Context);
        // The views come from the real MainWindow, but are shown in a borderless host of a fixed size: the runner's screen is
        // small, and Windows shrinks a normal window to the screen.
        var window = new MainWindow { DataContext = vm, AllowClose = true };
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        var host = new Border
        {
            Child = content,
            Width = 1344,
            Height = 820,
            DataContext = vm,
            Background = window.Background,
            UseLayoutRounding = true,
        };
        TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
        TextElement.SetFontFamily(host, window.FontFamily);
        TextElement.SetForeground(host, window.Foreground);
        foreach (var key in window.Resources.Keys)
        {
            host.Resources[key] = window.Resources[key];
        }

        using var source = new HwndSource(new HwndSourceParameters("DTrackMcp screenshots", 1344, 820)
        {
            PositionX = -20000,
            PositionY = -20000,
            WindowStyle = unchecked((int)0x90000000), // WS_POPUP | WS_VISIBLE
            ExtendedWindowStyle = 0x00000080, // WS_EX_TOOLWINDOW: not in the taskbar
        })
        {
            RootVisual = host,
        };

        async Task Shot(Func<Task>? prepare, params string[] files)
        {
            if (prepare is not null)
            {
                await prepare();
            }

            await SettleAsync();
            HidePaths(host, fx.Profile);
            var png = Render(host, null);
            foreach (var file in files)
            {
                Save(png, file);
            }
        }

        Task Page(string key, string? arg, Func<Task>? prepare, params string[] files)
        {
            vm.Navigate(key, arg);
            return Shot(prepare, files);
        }

        string Manual(string name) => Path.Combine(manual, name);
        string Asset(string name) => Path.Combine(assets, name);

        await Page("overview", null, null, Manual("overview.png"), Asset("hero.png"));

        // Connections: PROD after a successful connection test (version, key expiry, portfolio access, rights).
        await Page("connections", fx.ProdId, async () =>
        {
            await vm.Connections.TestCommand.ExecuteAsync();
            await WaitAsync(() => vm.Connections.TestLevel == StatusLevel.Ok && vm.Connections.Rights.Count > 0, "connection test result");
        }, Manual("connections.png"));

        // Tools & permissions: PROD with Atlas, Alpha, Beta and the placeholder parent of Gamma 2.0 opened.
        async Task OpenTree()
        {
            await WaitAsync(() => vm.Permissions.Rows.Count > 0 && vm.Permissions.Find("Atlas") is not null, "permission tree");
            foreach (var project in new[] { FakeDTrack.Atlas, FakeDTrack.Alpha, FakeDTrack.Beta, FakeDTrack.Nova })
            {
                if (vm.Permissions.Find(project) is { HasChildren: true } row)
                {
                    row.IsExpanded = true;
                }
            }
        }

        await Page("tools", fx.ProdId, OpenTree, Manual("permissions.png"));

        await Page("log", null, null, Manual("log.png"), Asset("feature-log.png"));
        await Page("log", null, async () =>
        {
            vm.Log.Refresh();
            vm.Log.ResultFilter = LogViewModel.WriteJobs;
            vm.Log.SelectedRow = vm.Log.Rows.First(r => r.JobId == "j-3f7a9c21");
            await SettleAsync();
            // A host event may refresh the list and drop the selection.
            vm.Log.SelectedRow ??= vm.Log.Rows.First(r => r.JobId == "j-3f7a9c21");
        }, Manual("log-job.png"));
        await Page("clients", null, null, Manual("clients.png"), Asset("feature-clients.png"));

        // Approval windows: the pending read from the pipe (Findings Ask on Atlas / Beta) and a copy on TEST.
        var request = fx.Context.Host.PendingApprovals.First();
        var readApproval = Approval(new ApprovalViewModel(request, fx.Context.SafePermissions(), fx.ProdId));
        await SettleAsync();
        var readToast = (FrameworkElement)readApproval.Content;
        HidePaths(readToast, fx.Profile);
        Save(Render(readToast, null), Manual("approval-read.png"));

        var copyApproval = Approval(new ApprovalViewModel(fx.CopyRequest(), fx.Context.SafePermissions(), fx.TestId));
        await SettleAsync();
        var copyToast = (FrameworkElement)copyApproval.Content;
        HidePaths(copyToast, fx.Profile);
        var copyPng = Render(copyToast, null);
        Save(copyPng, Manual("approval-copy.png"));
        Save(copyPng, Asset("feature-triage.png"));

        // Tools & permissions with the read approval window in front: the README picture for "you decide".
        await Page("tools", fx.ProdId, OpenTree);
        Save(Render(host, (readToast, new Point(host.ActualWidth - readToast.ActualWidth - 24, host.ActualHeight - readToast.ActualHeight - 24))),
            Asset("feature-permissions.png"));

        // Tray menu and the read approval side by side.
        vm.RefreshTray();
        var menu = new TrayMenuWindow { DataContext = vm, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
        menu.Show();
        await SettleAsync();
        Save(SideBySide((FrameworkElement)menu.Content, readToast), Manual("tray.png"));

        copyApproval.Close();
        readApproval.Close();
        menu.Close();

        // Setup wizard last: it adds the connection QA (answers like PROD, so Nova is a placeholder row).
        var wizard = vm.Wizard;
        await Page("wizard", null, async () =>
        {
            await SettleAsync();
            wizard.Url = Fixture.QaUrl;
            wizard.Name = "QA";
            wizard.Expires = DateTime.Today.AddDays(180);
            if (Find<PasswordBox>(host) is { } keyBox)
            {
                keyBox.Password = Fixture.ApiKey;
            }

            wizard.ApiKey = Fixture.ApiKey;
            await wizard.TestCommand.ExecuteAsync();
            await WaitAsync(() => wizard.TestPassed, "wizard connection test");
        }, Manual("wizard-1-connection.png"));

        await Shot(async () =>
        {
            wizard.NextCommand.Execute(null);
            await WaitAsync(() => wizard.IsProductsStep && wizard.Rows.Count > 0, "wizard products");
            if (wizard.Rows.FirstOrDefault(r => r.Key == FakeDTrack.Secret) is { } secret)
            {
                secret.IsSelected = false;
            }
        }, Manual("wizard-2-products.png"), Asset("feature-discovery.png"));

        await Shot(async () =>
        {
            wizard.NextCommand.Execute(null);
            await WaitAsync(() => wizard.IsProductStep, "wizard product");
            if (wizard.CurrentSetup?.Groups.FirstOrDefault(g => g.Group == DTrackMcp.Core.ToolGroup.TriageWrite) is { } write)
            {
                write.IsAsk = true;
            }
        }, Manual("wizard-3-product.png"));

        await Shot(async () =>
        {
            wizard.SkipRestCommand.Execute(null);
            await WaitAsync(() => wizard.IsSummaryStep, "wizard summary");
        }, Manual("wizard-4-summary.png"));

        window.Close();
    }

    private static ApprovalWindow Approval(ApprovalViewModel vm)
    {
        var w = new ApprovalWindow(vm) { ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000 };
        w.Show();
        return w;
    }

    private static T? Find<T>(DependencyObject node)
        where T : DependencyObject
    {
        if (node is T match)
        {
            return match;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(node, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Replaces the temporary profile folder (e.g. C:\Users\runneradmin\AppData\Local\Temp\...) in every text with
    /// the placeholder <see cref="Fixture.DisplayProfile"/>, plain and JSON-escaped, and the Windows user name (e.g. in the
    /// audit comment example "Set by … via Claude Code") with <see cref="Fixture.DisplayUser"/>.
    /// </summary>
    private static void HidePaths(DependencyObject root, string profile)
    {
        var pairs = new[]
        {
            (profile, Fixture.DisplayProfile),
            (profile.Replace(@"\", @"\\"), Fixture.DisplayProfile.Replace(@"\", @"\\")),
            (DTrackMcp.Manager.Core.Clients.ClientSetupService.ToWslPath(profile), DTrackMcp.Manager.Core.Clients.ClientSetupService.ToWslPath(Fixture.DisplayProfile)),
            ("Set by " + Environment.UserName + " via", "Set by " + Fixture.DisplayUser + " via"),
        };

        string Fix(string text) => pairs.Aggregate(text, (t, p) => t.Replace(p.Item1, p.Item2, StringComparison.OrdinalIgnoreCase));

        void Walk(DependencyObject node)
        {
            if (node is TextBox box && Fix(box.Text) is var boxText && boxText != box.Text)
            {
                box.Text = boxText;
            }
            else if (node is TextBlock block && Fix(block.Text) is var blockText && blockText != block.Text)
            {
                block.Text = blockText;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                Walk(VisualTreeHelper.GetChild(node, i));
            }
        }

        Walk(root);
        if (root is UIElement element)
        {
            element.UpdateLayout();
        }
    }

    /// <summary>Lets bindings, async commands and layout finish.</summary>
    private static async Task SettleAsync()
    {
        for (var i = 0; i < 8; i++)
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Task.Delay(60);
        }
    }

    private static async Task WaitAsync(Func<bool> condition, string what)
    {
        for (var i = 0; i < 100; i++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Screenshot fixture: {what} did not appear.");
    }

    private static BitmapSource Render(FrameworkElement element, (FrameworkElement Visual, Point At)? overlay)
    {
        element.UpdateLayout();
        var size = new Size(element.ActualWidth, element.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Background(element), null, new Rect(size));
            dc.DrawRectangle(new VisualBrush(element), null, new Rect(size));
            if (overlay is { } o)
            {
                var r = new Rect(o.At, new Size(o.Visual.ActualWidth, o.Visual.ActualHeight));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), null, new Rect(r.X + 2, r.Y + 4, r.Width, r.Height));
                dc.DrawRectangle(Background(o.Visual), null, r);
                dc.DrawRectangle(new VisualBrush(o.Visual), null, r);
            }
        }

        return Bitmap(visual, size);
    }

    private static BitmapSource SideBySide(FrameworkElement left, FrameworkElement right)
    {
        left.UpdateLayout();
        right.UpdateLayout();
        const double gap = 32;
        const double pad = 24;
        var size = new Size(pad + left.ActualWidth + gap + right.ActualWidth + pad,
            pad + Math.Max(left.ActualHeight, right.ActualHeight) + pad);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.Resources["WindowBg"], null, new Rect(size));
            var l = new Rect(pad, pad, left.ActualWidth, left.ActualHeight);
            var r = new Rect(pad + left.ActualWidth + gap, pad, right.ActualWidth, right.ActualHeight);
            foreach (var (v, rect) in new[] { (left, l), (right, r) })
            {
                dc.DrawRectangle(Background(v), new Pen(new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), 1), rect);
                dc.DrawRectangle(new VisualBrush(v), null, rect);
            }
        }

        return Bitmap(visual, size);
    }

    private static Brush Background(FrameworkElement element) =>
        (element as Control)?.Background ?? (element as Panel)?.Background ?? (element as Border)?.Background
        ?? (Window.GetWindow(element)?.Background) ?? Brushes.White;

    private static BitmapSource Bitmap(Visual visual, Size size)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * Scale), (int)Math.Ceiling(size.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    private static void Save(BitmapSource png, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(png));
        using var file = File.Create(path);
        encoder.Save(file);
        Console.WriteLine($"{path} ({png.PixelWidth}x{png.PixelHeight})");
    }
}
