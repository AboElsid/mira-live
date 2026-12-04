using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using Mira.Desktop.Audio;
using Mira.Desktop.Transcription;

namespace Mira.Desktop;

public partial class MainWindow : Window, INotifyPropertyChanged
{
    private CancellationTokenSource? _active;
    private DateTimeOffset? _sessionStartedAt;
    private bool _closeAfterStop;
    private bool _following = true;
    private bool _scrollQueued;
    private bool _initializing = true;
    private bool _compact;
    private Rect _normalBounds;
    private bool _normalTopmost;
    private string _draft = "";
    private string _searchQuery = "";
    private double _font = 25;
    private float _level;
    private float _smoothLevel;
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly SpeechSettings _speechSettings;

    public ObservableCollection<HistoryEntry> History { get; } = [];
    public ICollectionView HistoryView { get; }
    public double CaptionFont { get => _font; private set { _font = value; Changed(); } }
    public event PropertyChangedEventHandler? PropertyChanged;

    public MainWindow() : this(SpeechSettings.Load()) { }

    internal MainWindow(SpeechSettings settings)
    {
        _speechSettings = settings;
        HistoryView = CollectionViewSource.GetDefaultView(History);
        HistoryView.Filter = FilterHistoryItem;

        InitializeComponent();
        DataContext = this;
        ApplySavedPreferences();
        _initializing = false;

        _meterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        _meterTimer.Tick += OnMeterTick;
        _meterTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastBanner.Visibility = Visibility.Collapsed; };

        Closed += (_, _) => { _meterTimer.Stop(); _toastTimer.Stop(); };
    }

    private bool FilterHistoryItem(object item)
    {
        if (string.IsNullOrWhiteSpace(_searchQuery)) return true;
        return item is HistoryEntry entry && entry.Text.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase);
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        float raw = Volatile.Read(ref _level);
        _smoothLevel = _smoothLevel * 0.55f + raw * 0.45f;
        AudioLevel.Value = _smoothLevel;

        if (_active is not null)
        {
            double boost = Math.Clamp(_smoothLevel, 0, 1);
            Bar1.Height = 8 + boost * 14;
            Bar2.Height = 14 + boost * 18;
            Bar3.Height = 18 + boost * 14;
            Bar4.Height = 14 + boost * 16;
            Bar5.Height = 8 + boost * 13;

            if (_sessionStartedAt is { } started)
            {
                var elapsed = DateTimeOffset.Now - started;
                SessionTimerText.Text = elapsed.TotalHours >= 1
                    ? $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}"
                    : $"{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            }
        }
        else if (Math.Abs(Bar3.Height - 26) > 0.5)
        {
            Bar1.Height = 10; Bar2.Height = 18; Bar3.Height = 26; Bar4.Height = 18; Bar5.Height = 10;
        }
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void ApplySavedPreferences()
    {
        CaptionFont = Math.Clamp(_speechSettings.FontSize, 17, 43);
        SourceChoice.SelectedIndex = (int)_speechSettings.Source;
        EngineChoice.SelectedIndex = (int)_speechSettings.Engine;
        int langIndex = Array.FindIndex(SpeechSettings.SupportedLanguages,
            x => x.Equals(_speechSettings.NormalizedLanguage, StringComparison.OrdinalIgnoreCase));
        LanguageChoice.SelectedIndex = langIndex >= 0 ? langIndex : 0;
        Pinned.IsChecked = _speechSettings.Pinned;
        Topmost = _speechSettings.Pinned;
        App.ApplyTheme(_speechSettings.DarkMode);
        ThemeButton.Content = _speechSettings.DarkMode ? "الوضع النهاري" : "الوضع الليلي";
        UpdateEngineUi();
        CaptureHint.Text = StartHint();
    }

    private void SavePreferences()
    {
        if (_initializing) return;
        _speechSettings.Source = SelectedSource;
        _speechSettings.Engine = Engine;
        _speechSettings.Language = SelectedLanguage;
        _speechSettings.FontSize = CaptionFont;
        _speechSettings.Pinned = Pinned.IsChecked == true;
        _speechSettings.Save();
    }

    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private InputKind SelectedSource => SourceChoice.SelectedIndex switch
    {
        1 => InputKind.SystemAudio,
        2 => InputKind.Microphone,
        _ => InputKind.Discord,
    };

    private SpeechEngine Engine => (SpeechEngine)Math.Clamp(EngineChoice.SelectedIndex, 0, 2);

    private string SelectedLanguage =>
        (LanguageChoice.SelectedItem as ComboBoxItem)?.Tag as string ?? "ar-EG";

    private string StartHint() => SelectedSource switch
    {
        InputKind.Discord => "افتحي مكالمة في تطبيق ديسكورد على الكمبيوتر.",
        InputKind.SystemAudio => "ميرا هتكتب أي صوت طالع من الجهاز (يوتيوب، مكالمات، ألعاب…).",
        _ => "ميرا هتكتب الصوت اللي داخل من الميكروفون الافتراضي في ويندوز.",
    };

    private void SetStateText(string text, bool recording = false)
    {
        StateLabel.Text = text;
        CompactStateLabel.Text = $"ميرا · {text}";
        var dotBrush = (Brush)FindResource(recording ? "Danger" : "Green");
        StateDot.Fill = dotBrush;
        CompactDot.Fill = dotBrush;
    }

    private void SetActiveButtonStyle(bool active)
    {
        var style = (Style)FindResource(active ? "DangerButton" : "Primary");
        StartButton.Style = style;
        CompactStartButton.Style = style;
        StartButton.Content = active ? "إيقاف الكتابة" : "ابدأي الكتابة";
        CompactStartButton.Content = active ? "إيقاف" : "ابدأي";
    }

    private void SourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _active is not null) return;
        CaptureHint.Text = StartHint();
        SavePreferences();
    }

    private void EngineChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _active is not null) return;
        UpdateEngineUi();
        SetStateText("جاهزة");
        CaptureHint.Text = StartHint();
        SavePreferences();
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _active is not null) return;
        SavePreferences();
    }

    private void SearchTextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = SearchBox.Text.Trim();
        HistoryView.Refresh();
    }

    private void UpdateEngineUi()
    {
        EngineSettingsButton.Visibility = Engine == SpeechEngine.Azure ? Visibility.Visible : Visibility.Collapsed;
        LanguagePanel.Visibility = Engine == SpeechEngine.Local ? Visibility.Collapsed : Visibility.Visible;
        (EngineTitle.Text, EngineDetails.Text) = Engine switch
        {
            SpeechEngine.Chrome => ("الكتابة مع جوجل", "Chrome / Edge بيبعت صوت المصدر المختار لجوجل أثناء الكتابة مجانًا."),
            SpeechEngine.Azure => ("الكتابة مع Microsoft", "أثناء الجلسة، صوت المصدر المختار بيتبعت لـ Microsoft عبر الإنترنت."),
            _ => ("الكتابة على الجهاز", "ميرا بتحوّل الصوت لنص من غير إنترنت."),
        };
    }

    private void EditEngineSettings(object sender, RoutedEventArgs e)
    {
        if (_active is not null || Engine != SpeechEngine.Azure) return;
        var setup = new SpeechSetupWindow(_speechSettings) { Owner = this };
        if (setup.ShowDialog() == true) ShowToast("✓ تم حفظ الإعدادات");
    }

    private void ToggleThemeClicked(object sender, RoutedEventArgs e)
    {
        _speechSettings.DarkMode = !_speechSettings.DarkMode;
        App.ApplyTheme(_speechSettings.DarkMode);
        ThemeButton.Content = _speechSettings.DarkMode ? "الوضع النهاري" : "الوضع الليلي";
        SetStateText(StateLabel.Text, _active is not null);
        SavePreferences();
    }

    private void ToggleCompactClicked(object sender, RoutedEventArgs e) => SetCompactMode(!_compact);

    internal void SetCompactMode(bool compact)
    {
        if (_compact == compact) return;
        _compact = compact;

        if (compact)
        {
            _normalBounds = new Rect(Left, Top, Width, Height);
            _normalTopmost = Topmost;

            FullHeader.Visibility = Visibility.Collapsed;
            CompactHeader.Visibility = Visibility.Visible;
            SidebarScroll.Visibility = Visibility.Collapsed;
            SidebarColumn.Width = new GridLength(0);
            GapColumn.Width = new GridLength(0);
            TranscriptHeader.Visibility = Visibility.Collapsed;
            TranscriptFooter.Visibility = Visibility.Collapsed;
            RootGrid.Margin = new Thickness(10, 8, 10, 10);
            TranscriptCard.Padding = new Thickness(10);
            TranscriptCard.CornerRadius = new CornerRadius(14);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 36, ResizeBorderThickness = new Thickness(5), GlassFrameThickness = new Thickness(1), UseAeroCaptionButtons = false });
            MinWidth = 360;
            MinHeight = 115;
            Width = Math.Min(720, SystemParameters.WorkArea.Width - 40);
            Height = 180;
            Topmost = true;
            QueueScrollToLatest();
        }
        else
        {
            FullHeader.Visibility = Visibility.Visible;
            CompactHeader.Visibility = Visibility.Collapsed;
            SidebarScroll.Visibility = Visibility.Visible;
            SidebarColumn.Width = new GridLength(272);
            GapColumn.Width = new GridLength(18);
            TranscriptHeader.Visibility = Visibility.Visible;
            TranscriptFooter.Visibility = Visibility.Visible;
            RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(30, 20, 30, 26) : new Thickness(24, 14, 24, 20);
            TranscriptCard.Padding = new Thickness(22);
            TranscriptCard.CornerRadius = new CornerRadius(22);

            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 58, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(1), UseAeroCaptionButtons = false });
            MinWidth = 720;
            MinHeight = 560;
            if (_normalBounds.Width >= 720 && _normalBounds.Height >= 560)
            {
                Width = _normalBounds.Width;
                Height = _normalBounds.Height;
                Left = _normalBounds.Left;
                Top = _normalBounds.Top;
            }
            Topmost = _normalTopmost;
            QueueScrollToLatest();
        }
    }

    private void MinimizeClicked(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeClicked(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseClicked(object sender, RoutedEventArgs e) => Close();

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (_compact) return;
        bool max = WindowState == WindowState.Maximized;
        MaximizeButton.Content = max ? "❐" : "▢";
        RootGrid.Margin = max ? new Thickness(30, 20, 30, 26) : new Thickness(24, 14, 24, 20);
    }

    private void CompactHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && _compact)
            try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F9 || (e.Key == Key.M && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
        {
            StartClicked(sender, e);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.D) { ToggleThemeClicked(sender, e); e.Handled = true; }
            else if (e.Key == Key.M) { ToggleCompactClicked(sender, e); e.Handled = true; }
            else if (e.Key == Key.F && !_compact) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
            else if (e.Key is Key.OemPlus or Key.Add) { LargerClicked(sender, e); e.Handled = true; }
            else if (e.Key is Key.OemMinus or Key.Subtract) { SmallerClicked(sender, e); e.Handled = true; }
        }
    }

    private async void StartClicked(object sender, RoutedEventArgs e)
    {
        if (_active is not null)
        {
            StopListening();
            return;
        }

        SpeechEngine engine = Engine;
        _speechSettings.Language = SelectedLanguage;
        AudioInput input;
        try
        {
            _speechSettings.Validate(engine);
            input = SelectedSource switch
            {
                InputKind.Discord => AudioInput.Discord(),
                InputKind.SystemAudio => AudioInput.System(),
                _ => new AudioInput(InputKind.Microphone),
            };
        }
        catch (Exception error)
        {
            SetStateText("المصدر مش جاهز");
            CaptureHint.Text = MessageFor(error);
            return;
        }

        using var session = new CancellationTokenSource();
        _active = session;
        SourceChoice.IsEnabled = false;
        EngineChoice.IsEnabled = EngineSettingsButton.IsEnabled = LanguageChoice.IsEnabled = false;
        SetActiveButtonStyle(true);
        SetStateText("بتجهّز");
        SessionTimerText.Text = "00:00";
        SessionTimerText.Visibility = Visibility.Visible;
        CaptureHint.Text = engine == SpeechEngine.Local ? "جارٍ تجهيز الكتابة المحلية…" : "جارٍ تجهيز الاتصال بخدمة الكتابة…";
        DateTimeOffset origin = DateTimeOffset.Now;
        string? failure = null;

        try
        {
            await CaptionSession.RunAsync(input, engine, _speechSettings,
                () => QueueFor(session, () =>
                {
                    if (session.IsCancellationRequested) return;
                    origin = DateTimeOffset.Now;
                    _sessionStartedAt = origin;
                    SetStateText("بتكتب دلوقتي", recording: true);
                    CaptureHint.Text = input.Kind switch
                    {
                        InputKind.Discord => "مستنية الكلام من ديسكورد…",
                        InputKind.SystemAudio => "مستنية الصوت من الجهاز…",
                        _ => "مستنية الكلام من الميكروفون…",
                    };
                }),
                value => Volatile.Write(ref _level, value),
                update => QueueFor(session, () => ApplyCaption(update, origin)), session.Token);
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception error) { failure = MessageFor(error); }
        finally
        {
            _active = null;
            _sessionStartedAt = null;
            Volatile.Write(ref _level, 0);
            SessionTimerText.Visibility = Visibility.Collapsed;
            SourceChoice.IsEnabled = true;
            EngineChoice.IsEnabled = EngineSettingsButton.IsEnabled = LanguageChoice.IsEnabled = true;
            StartButton.IsEnabled = CompactStartButton.IsEnabled = true;
            SetActiveButtonStyle(false);
            SetStateText(failure is null ? "جاهزة" : "الكتابة وقفت");
            CaptureHint.Text = failure ?? StartHint();
            if (_closeAfterStop) Close();
        }
    }

    private void StopListening()
    {
        if (_active is null || _active.IsCancellationRequested) return;
        _active.Cancel();
        StartButton.IsEnabled = CompactStartButton.IsEnabled = false;
        SetStateText("بتوقّف الكتابة");
        CaptureHint.Text = "جارٍ تثبيت آخر كلمات…";
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        SavePreferences();
        if (_active is null) return;
        e.Cancel = true;
        _closeAfterStop = true;
        StopListening();
    }

    private void QueueFor(CancellationTokenSource session, Action action) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (ReferenceEquals(_active, session)) action();
    }));

    internal void ApplyCaption(CaptionUpdate update, DateTimeOffset origin)
    {
        foreach (var line in update.Completed)
            History.Add(new HistoryEntry(line.Text, (origin + line.Offset).ToString("HH:mm"), line.Offset));

        _draft = update.Draft;
        DraftText.Text = _draft;
        DraftBubble.Visibility = _draft.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateTranscriptTools();
        QueueScrollToLatest();
    }

    private void UpdateTranscriptTools()
    {
        bool hasText = History.Count != 0 || _draft.Length != 0;
        EmptyState.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        CopyButton.IsEnabled = SaveButton.IsEnabled = ClearButton.IsEnabled = hasText;
        LatestButton.Visibility = hasText && !_following ? Visibility.Visible : Visibility.Hidden;
        LineCountBadge.Visibility = History.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LineCountText.Text = History.Count == 1 ? "سطر واحد" : $"{History.Count} سطور";
    }

    private void OnTranscriptScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            QueueScrollToLatest();
        }
        else if (e.VerticalChange != 0)
        {
            _following = TranscriptScroll.ScrollableHeight - e.VerticalOffset < 12;
        }
        if (TranscriptScroll.ScrollableHeight == 0) _following = true;
        UpdateTranscriptTools();
    }

    private void QueueScrollToLatest()
    {
        if (!_following || _scrollQueued) return;
        _scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _scrollQueued = false;
            if (_following) TranscriptScroll.ScrollToEnd();
        }));
    }

    private void LatestClicked(object sender, RoutedEventArgs e)
    {
        _following = true;
        TranscriptScroll.ScrollToEnd();
        UpdateTranscriptTools();
    }

    private void TogglePinned(object sender, RoutedEventArgs e)
    {
        if (!_compact) Topmost = Pinned.IsChecked == true;
        else _normalTopmost = Pinned.IsChecked == true;
        SavePreferences();
    }

    private void SmallerClicked(object sender, RoutedEventArgs e)
    {
        CaptionFont = Math.Max(17, CaptionFont - 2);
        SavePreferences();
    }

    private void LargerClicked(object sender, RoutedEventArgs e)
    {
        CaptionFont = Math.Min(43, CaptionFont + 2);
        SavePreferences();
    }

    private string Transcript() => string.Join(Environment.NewLine + Environment.NewLine,
        History.Select(x => x.Text).Append(_draft).Where(x => x.Length != 0));

    private string TimestampedTranscript()
    {
        var lines = History.Select(x => $"[{x.TimeLabel}] {x.Text}").ToList();
        if (_draft.Length != 0) lines.Add(_draft);
        return string.Join(Environment.NewLine, lines);
    }

    private string SrtTranscript()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < History.Count; i++)
        {
            var start = History[i].Offset;
            var end = i + 1 < History.Count && History[i + 1].Offset > start
                ? History[i + 1].Offset
                : start + TimeSpan.FromSeconds(4);
            sb.AppendLine((i + 1).ToString());
            sb.AppendLine($"{FormatSrt(start)} --> {FormatSrt(end)}");
            sb.AppendLine(History[i].Text);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string FormatSrt(TimeSpan t) =>
        $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}";

    private void CopyClicked(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Transcript()); ShowToast("✓ تم نسخ النص للحافظة"); }
        catch (ExternalException) { ShowToast("الحافظة مش متاحة حاليًا"); }
    }

    private void CopyLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: HistoryEntry entry })
        {
            try { Clipboard.SetText(entry.Text); ShowToast("✓ تم نسخ السطر"); }
            catch (ExternalException) { ShowToast("الحافظة مش متاحة حاليًا"); }
        }
    }

    private void SaveClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "نص عادي UTF-8 (*.txt)|*.txt|نص بالتوقيت (*.txt)|*.txt|ملف ترجمة (*.srt)|*.srt",
            DefaultExt = ".txt",
            FileName = $"ميرا-{DateTime.Today:yyyy-MM-dd}.txt",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string content = dialog.FilterIndex switch
            {
                2 => TimestampedTranscript(),
                3 => SrtTranscript(),
                _ => Transcript(),
            };
            File.WriteAllText(dialog.FileName, content, Encoding.UTF8);
            ShowToast("✓ تم حفظ الملف بنجاح");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowToast("ويندوز ما قدرش يحفظ الملف هنا");
        }
    }

    private void ClearClicked(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "تمسحي النص المعروض حاليًا؟", "ميرا", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No, MessageBoxOptions.RtlReading) != MessageBoxResult.Yes) return;
        History.Clear();
        SearchBox.Clear();
        ApplyCaption(new CaptionUpdate([], ""), DateTimeOffset.Now);
        _following = true;
    }

    private static string MessageFor(Exception error) => error switch
    {
        UnauthorizedAccessException => "ويندوز رفض الوصول للصوت. راجعي إذن الميكروفون لو هو المصدر المختار.",
        DllNotFoundException or BadImageFormatException => "ملفات محرك الكتابة مش كاملة. فكّي ضغط كل ملفات ميرا في نفس المجلد.",
        COMException => "ويندوز ما قدرش يفتح مصدر الصوت. اتأكدي إن ديسكورد شغّال أو الجهاز فيه صوت مفعّل.",
        ArgumentException => "مصدر الصوت اتقفل. افتحيه وابدأي الكتابة تاني.",
        TimeoutException => "مصدر الصوت ما ردّش. جرّبي تبدأي تاني.",
        InvalidOperationException => error.Message,
        _ => "حصلت مشكلة أثناء الكتابة. جرّبي تبدأي جلسة جديدة.",
    };

    public sealed record HistoryEntry(string Text, string TimeLabel, TimeSpan Offset = default);
}
