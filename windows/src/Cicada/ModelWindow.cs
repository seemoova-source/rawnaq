using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Cicada.Strings;

namespace Cicada.App;

/// <summary>
/// The one screen a fresh install sees while the models that ship with the app are fetched, checked,
/// joined and unpacked. Nothing here needs a key or a payment. Closing it stops the download; what
/// arrived stays on disk and the next launch carries on from there.
/// </summary>
sealed class ModelWindow : Window
{
    readonly TextBlock headline = new() { FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Palette.Ink, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock what = new() { FontSize = 13, Foreground = Palette.Secondary, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly TextBlock size = new() { FontSize = 12, Foreground = Palette.Tertiary, Margin = new Thickness(0, 6, 0, 0) };
    readonly ProgressBar bar = new()
    {
        Height = 6, Minimum = 0, Maximum = 1, Margin = new Thickness(0, 14, 0, 0),
        Foreground = Palette.AccentFill, Background = Palette.Subtle, BorderThickness = new Thickness(0),
    };
    readonly CancellationTokenSource cancel = new();
    bool working;

    /// <summary>True when the engine is ready to start after this screen closed.</summary>
    public bool Ok { get; private set; }

    /// <summary>Shows the screen and says whether the engine is ready when it closes.</summary>
    public static bool Prepare()
    {
        var window = new ModelWindow();
        window.ShowDialog();
        return window.Ok;
    }

    public ModelWindow()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true; SizeToContent = SizeToContent.Height; Width = 452 + 32;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Palette.Font; Title = L("تجهيز الموديل");
        headline.Text = L("تجهيز الموديل على هذا الجهاز");
        what.Text = L("التطبيق ينزّل ملفات الموديل مرة واحدة، ويتحقق منها، ويجمعها. مش محتاج مفتاح ولا دفع.");
        size.Text = "";
        var later = new Button
        {
            Content = L("لاحقاً"), Margin = new Thickness(0, 18, 0, 0), Padding = new Thickness(18, 7, 18, 7),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Palette.SurfaceAlt, Foreground = Palette.Body,
            BorderBrush = Palette.Line, BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
        };
        later.Click += (_, _) => { cancel.Cancel(); Close(); };
        var panel = new StackPanel();
        panel.Children.Add(headline);
        panel.Children.Add(what);
        panel.Children.Add(bar);
        panel.Children.Add(size);
        panel.Children.Add(later);
        Content = new Border
        {
            Margin = new Thickness(16), Background = Palette.Surface, BorderBrush = Palette.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(24),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 8, Opacity = 0.25 },
            Child = panel,
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { cancel.Cancel(); Close(); } };
        Loaded += async (_, _) => await RunAsync();
        Closed += (_, _) => { if (working) cancel.Cancel(); };
    }

    async Task RunAsync()
    {
        working = true;
        var progress = new Progress<ModelSetup.Step>(step => Dispatcher.BeginInvoke(() => Show(step)));
        var ok = ModelSetup.Ready || await Task.Run(() => ModelSetup.EnsureAsync(progress, cancel.Token));
        if (ok)
        {
            // The model loads into memory for half a minute after the port opens, and answers 503
            // until it is in: wait here, on this screen, instead of letting the first request fail.
            Dispatcher.Invoke(() =>
            {
                headline.Text = L("تجهيز الموديل على هذا الجهاز");
                what.Text = L("بنحمّل الموديل في الذاكرة…");
                bar.IsIndeterminate = true;
            });
            var engine = LocalEngine.Current;
            ok = engine is not null && (engine.Running || engine.StartText()) &&
                 await engine!.TextReady(TimeSpan.FromMinutes(4), cancel.Token);
        }
        working = false;
        Ok = ok;
        if (ok) { Log.Debug("models: the engine is ready"); Close(); }
        else
        {
            Dispatcher.Invoke(() =>
            {
                headline.Text = L("ما قدرناش نجهّز الموديل");
                what.Text = L("التنزيل وقف. اللي وصل محفوظ، وهيكمّل من مكانه لما تفتح التطبيق تاني.") + (ModelSetup.LastError is { } why ? "\n" + why : "") + "\n" + "ممكن تنزّل الملفات بإيدك وتحطها جنب Rawnaq.exe، في المجلد: " + AppContext.BaseDirectory;
                size.Text = "";
                bar.IsIndeterminate = false;
                bar.Value = 0;
            });
        }
    }

    void Show(ModelSetup.Step step)
    {
        bar.Value = step.Fraction;
        what.Text = step.What;
        size.Text = $"{step.Done / 1_048_576} / {step.Total / 1_048_576} م.ب  ·  {(step.Fraction * 100):0}%";
    }
}
