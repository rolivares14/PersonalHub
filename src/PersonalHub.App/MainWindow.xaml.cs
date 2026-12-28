using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using PersonalHub.App.Views;
using PersonalHub.Core;
using PersonalHub.Core.Finance;
using PersonalHub.Core.Navigation;
using PersonalHub.Core.Projects;
using PersonalHub.Core.Reminders;
using PersonalHub.Core.Search;
using PersonalHub.Core.Settings;
using PersonalHub.Core.Vault;
using PersonalHub.Data;
using Windows.System;

namespace PersonalHub.App;

/// <summary>A page, and what was selected on it.</summary>
public readonly record struct Stop(string Key, object? Place);

/// <summary>The app shell: title bar, sidebar, and the frame that hosts each page.</summary>
public sealed partial class MainWindow : Window
{
    private const int SuggestedRecords = 6;
    private const int StepsBack = 100;

    private static readonly Dictionary<string, Type> Pages = new()
    {
        [NavigationCatalog.DashboardKey] = typeof(DashboardPage),
        [NavigationCatalog.ProjectsKey] = typeof(ProjectsPage),
        [NavigationCatalog.JournalKey] = typeof(JournalPage),
        [NavigationCatalog.VaultKey] = typeof(VaultPage),
        [NavigationCatalog.FinanceKey] = typeof(FinancePage),
        [NavigationCatalog.FitnessKey] = typeof(FitnessPage),
        [NavigationCatalog.SearchKey] = typeof(SearchPage),
        [NavigationCatalog.RemindersKey] = typeof(RemindersPage),
        [NavigationCatalog.ReportsKey] = typeof(ReportsPage),
        [NavigationCatalog.CalendarKey] = typeof(CalendarPage),
        [NavigationCatalog.SettingsKey] = typeof(SettingsPage),
    };

    private readonly JsonSettingsStore _store;
    private readonly HubStore _real;
    private readonly ReminderNotifier _notifier;
    private RecordSearch? _search;
    private IReadOnlyList<Reminder> _due = [];

    /// <summary>Where the user has been, latest last, and where they are.</summary>
    private readonly List<Stop> _visited = [];
    private Stop _here;

    /// <summary>What to do once a new page has loaded. Null when no page is loading.</summary>
    private Action? _whenLoaded;
    private bool _isNoting;

    public MainWindow(JsonSettingsStore store, HubStore data, ReminderNotifier notifier, PhoneListener phone)
    {
        Phone = phone;
        _notifier = notifier;
        _store = store;
        _real = data;
        Settings = store.Load();
        Data = Settings.ShowSampleData ? OpenSample() : _real;
        InitializeComponent();
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed), handledEventsToo: true);

        // Some mice send this key for their back button. Its name is not allowed in XAML.
        var backKey = new KeyboardAccelerator { Key = VirtualKey.GoBack };
        backKey.Invoked += OnBackShortcut;
        Root.KeyboardAccelerators.Add(backKey);

        var clock = DispatcherQueue.CreateTimer();
        clock.Interval = TimeSpan.FromSeconds(20);
        clock.Tick += (_, _) => ShowDueReminders();
        clock.Start();
        Closed += (_, _) =>
        {
            clock.Stop();
            Phone.Dispose();
            DataClosing?.Invoke(this, EventArgs.Empty);
            Data.Dispose();
        };

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        Root.SizeChanged += (_, e) =>
        {
            // On narrow windows the logo alone identifies the app, which leaves room for the search box.
            var isNarrow = e.NewSize.Width < 760;
            AppTitleBar.Title = isNarrow ? "" : "PersonalHub";
            SearchBox.Width = isNarrow ? 180 : Math.Min(e.NewSize.Width * 0.35, 520);
        };
        AppWindow.SetIcon("Assets/AppIcon.ico");
        SetInitialSize();
        ApplyTheme();
        BuildSidebar();
        Navigate(NavigationCatalog.DashboardKey);
        ShowDueReminders();
        PlanNotifications(isStart: true);
        ReadNewFiles();
        Phone.Updated += (_, _) => DispatcherQueue.TryEnqueue(ShowPhoneUpdate);
        Phone.Resume();
    }

    /// <summary>Takes in steps, weight and workouts from the phone over Wi-Fi. They always go to the user's own records.</summary>
    public PhoneListener Phone { get; }

    private void ShowPhoneUpdate()
    {
        PlanNotifications();
        ShowDueReminders();
        (ContentFrame.Content as IRefreshPage)?.Refresh();
    }

    /// <summary>Raised before the current records go away, so that anything not saved yet can be.</summary>
    public event EventHandler? DataClosing;

    public AppSettings Settings { get; private set; }

    /// <summary>The user's own records, or the made-up ones while sample data is on.</summary>
    public HubStore Data { get; private set; }

    /// <summary>What was last typed on the Search page.</summary>
    public string LastSearch { get; set; } = "";

    /// <summary>The day last chosen on the Calendar page, or null for today.</summary>
    public DateOnly? LastDay { get; set; }

    private static HubStore OpenSample() => HubStore.OpenSample(DateOnly.FromDateTime(DateTime.Now));

    /// <summary>Applies the theme now, then saves it. Throws if the settings file cannot be written.</summary>
    public void SetTheme(AppThemePreference theme)
    {
        Settings = Settings with { Theme = theme };
        ApplyTheme();
        _store.Save(Settings);
    }

    public void SetSampleData(bool show)
    {
        if (show != Data.IsSample)
        {
            DataClosing?.Invoke(this, EventArgs.Empty);
            if (Data.IsSample) Data.Dispose();
            Data = show ? OpenSample() : _real;
            ShowDueReminders();
        }

        Settings = Settings with { ShowSampleData = show };
        _store.Save(Settings);
    }

    /// <summary>Makes a change to the records. If it fails, says why and returns false.</summary>
    public bool Try(Action change)
    {
        try
        {
            change();
            ShowDueReminders();
            PlanNotifications();
            return true;
        }
        catch (Exception ex) when (IsStorageProblem(ex))
        {
            _ = TellAsync("That could not be saved", (ex.InnerException ?? ex).Message);
            return false;
        }
    }

    public static bool IsStorageProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or DbException || ex.InnerException is DbException;

    public async Task TellAsync(string title, string message)
    {
        var dialog = new ContentDialog { Title = title, Content = Wrapped(message), CloseButtonText = "OK" };
        Prepare(dialog);
        await dialog.ShowAsync();
    }

    public async Task<bool> ConfirmAsync(string title, string message, string action = "Delete")
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = Wrapped(message),
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        Prepare(dialog);
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>Pop-ups sit outside the page, so they have to be told the window and the theme.</summary>
    public void Prepare(ContentDialog dialog)
    {
        dialog.XamlRoot = Root.XamlRoot;
        dialog.RequestedTheme = Root.ActualTheme;
    }

    public async Task<string?> PickFolderAsync() => (await new FolderPicker(AppWindow.Id).PickSingleFolderAsync())?.Path;

    public async Task<IReadOnlyList<string>> PickFilesAsync()
    {
        var picker = new FileOpenPicker(AppWindow.Id);
        picker.FileTypeFilter.Add("*");
        return (await picker.PickMultipleFilesAsync()).Select(f => f.Path).ToList();
    }

    /// <summary>Asks where to save a file of one kind, with an ending such as ".txt".</summary>
    public async Task<string?> PickNewFileAsync(string name, string kind, string ending)
    {
        var picker = new FileSavePicker(AppWindow.Id) { SuggestedFileName = name, DefaultFileExtension = ending };
        picker.FileTypeChoices.Add(kind, [ending]);
        return (await picker.PickSaveFileAsync())?.Path;
    }

    /// <summary>Opens an attached file in the app that Windows uses for it.</summary>
    public async Task OpenElsewhereAsync(Attachment attachment)
    {
        var path = Data.FileOf(attachment);
        if (!File.Exists(path))
        {
            await TellAsync("There is no file to open", Data.IsSample ? "This sample file is only a name." : $"{path} is missing.");
            return;
        }

        try
        {
            using var opened = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            await TellAsync("The file could not be opened", ex.Message);
        }
    }

    /// <summary>Makes newly attached files searchable. The user's own files can be large, so they are read in the background.</summary>
    public void ReadNewFiles()
    {
        var data = Data;
        if (data.IsSample) data.ReadNewFiles();
        else _ = Task.Run(data.ReadNewFiles);
    }

    private static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    /// <summary>Puts the reminders that are due behind the bell, with their number on it.</summary>
    private void ShowDueReminders()
    {
        var now = DateTime.Now;
        var due = Data.Reminders().Where(r => r.IsDue(now)).OrderBy(r => r.Date).ThenBy(r => r.Time).ToList();
        if (due.SequenceEqual(_due)) return;
        _due = due;
        DueList.ItemsSource = due;
        DueText.Text = due.Count == 0 ? "Nothing due right now" : "Due now";
        DueBadge.Value = due.Count;
        DueBadge.Visibility = Display.VisibleIf(due.Count > 0);
        AutomationProperties.SetName(Bell, due.Count == 0 ? "Reminders due" : $"Reminders due: {due.Count}");
    }

    /// <summary>Why reminders will not show as Windows notifications, or null when they will.</summary>
    public string? NotificationProblem { get; private set; }

    public bool AreNotificationsOff => _notifier.IsTurnedOff();

    /// <summary>Always follows the user's own reminders and targets, never the sample ones.</summary>
    private void PlanNotifications(bool isStart = false)
    {
        if (Data.IsSample && !isStart) return;
        try
        {
            if (isStart) _notifier.Register();
            _notifier.Plan(_real);
            NotificationProblem = null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        {
            NotificationProblem = ex.Message;
        }
    }

    /// <summary>For a clicked notification. Leaves an open form alone, so nothing typed is lost.</summary>
    public void ShowFromNotification(string page)
    {
        if (!IsDialogOpen) Navigate(page);
    }

    private void OnDueClicked(object sender, ItemClickEventArgs e)
    {
        BellFlyout.Hide();
        Open((Reminder)e.ClickedItem);
    }

    /// <summary>A search over the records as they are now.</summary>
    public RecordSearch NewSearch() => new(Data.Projects(), Data.Vault(), Data.Finance(), Data.Reminders(), Data.FileTexts());

    /// <summary>Goes to the page a record belongs to and opens it there.</summary>
    public void Open(IRecord record)
    {
        Navigate(record switch
        {
            VaultDocument or Attachment => NavigationCatalog.VaultKey,
            Reminder => NavigationCatalog.RemindersKey,
            JournalEntry { ProjectId: null } => NavigationCatalog.JournalKey,
            Account or Transaction or Bill or Budget or SavingsGoal or Holding or Paycheck => NavigationCatalog.FinanceKey,
            _ => NavigationCatalog.ProjectsKey,
        });
        if (ContentFrame.Content is not IRecordPage target) return;
        if (_whenLoaded is null) target.Open(record);
        else _whenLoaded = () => target.Open(record);
    }

    public void Navigate(string key)
    {
        if (!Pages.ContainsKey(key) || _here.Key == key) return;
        if (_here.Key is not null) Remember(_whenLoaded is null ? Now : _here);
        ShowPage(new(key, null));
    }

    /// <summary>For pages to call after a selection, so that going back can undo it.</summary>
    public void NotePlace()
    {
        if (_isNoting || _whenLoaded is not null) return;

        // Refreshing a list clears its selection for a moment, so this looks once that is over.
        _isNoting = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _isNoting = false;
            if (_whenLoaded is not null || Now == _here) return;
            Remember(_here);
            _here = Now;
        });
    }

    private Stop Now => new(_here.Key, (ContentFrame.Content as IPlacePage)?.Place);

    private void Remember(Stop place)
    {
        _visited.Add(place);
        if (_visited.Count > StepsBack) _visited.RemoveAt(0);
    }

    private void ShowPage(Stop target)
    {
        _here = target;
        _whenLoaded = () => GoToPlace(target.Place);
        ContentFrame.Navigate(Pages[target.Key], this);
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == target.Key);
        var page = (Page)ContentFrame.Content;

        // A new page goes back to its first tab while it loads, so selecting something waits until that is over.
        page.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(ContentFrame.Content, page) || _whenLoaded is not { } action) return;
            action();
            _whenLoaded = null;
            _here = Now;
        });
    }

    private void GoToPlace(object? place)
    {
        if (place is not null) (ContentFrame.Content as IPlacePage)?.GoTo(place);
    }

    /// <summary>Returns to the previous selection or page. Steps that would change nothing, such as to something deleted, are skipped.</summary>
    private void GoBack()
    {
        while (_visited.Count > 0)
        {
            var target = _visited[^1];
            _visited.RemoveAt(_visited.Count - 1);
            if (target.Key != _here.Key)
            {
                ShowPage(target);
                return;
            }

            if (_whenLoaded is not null) continue;
            var before = Now;
            GoToPlace(target.Place);
            _here = Now;
            if (_here != before) return;
        }
    }

    private void BuildSidebar()
    {
        foreach (var group in NavigationCatalog.All.GroupBy(d => d.Group))
        {
            if (group.Key == NavigationGroup.Workspace)
            {
                Nav.MenuItems.Add(new NavigationViewItemSeparator());
                Nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Workspace" });
            }

            foreach (var destination in group)
            {
                var item = new NavigationViewItem
                {
                    Content = destination.Title,
                    Tag = destination.Key,
                    Icon = new FontIcon { Glyph = destination.Glyph },
                    CornerRadius = new CornerRadius(20),
                };
                AutomationProperties.SetAutomationId(item, "Nav_" + destination.Key);
                Nav.MenuItems.Add(item);
            }
        }
    }

    private void ApplyTheme()
    {
        (Root.RequestedTheme, AppWindow.TitleBar.PreferredTheme) = Settings.Theme switch
        {
            AppThemePreference.Light => (ElementTheme.Light, TitleBarTheme.Light),
            AppThemePreference.System => (ElementTheme.Default, TitleBarTheme.UseDefaultAppMode),
            _ => (ElementTheme.Dark, TitleBarTheme.Dark),
        };
    }

    private void SetInitialSize()
    {
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var width = Math.Min((int)(1440 * scale), workArea.Width);
        var height = Math.Min((int)(900 * scale), workArea.Height);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            workArea.X + ((workArea.Width - width) / 2), workArea.Y + ((workArea.Height - height) / 2), width, height));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(640 * scale);
            presenter.PreferredMinimumHeight = (int)(480 * scale);
        }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string key })
        {
            Navigate(key);
        }
    }

    private void OnPaneToggle(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(Root).Properties.PointerUpdateKind != PointerUpdateKind.XButton1Pressed) return;
        if (!IsDialogOpen) GoBack();
        e.Handled = true;
    }

    private void OnBackShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!IsDialogOpen) GoBack();
        args.Handled = true;
    }

    private void OnSearchShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (IsDialogOpen) return;
        SearchBox.Text = "";
        SearchBox.Focus(FocusState.Keyboard);
        OnSearchFocused(SearchBox, args: null); // GotFocus does not fire when the box already has focus.
    }

    private void OnSearchFocused(object sender, RoutedEventArgs? args)
    {
        _search = NewSearch();
        ShowSuggestions();
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ShowSuggestions();
        }
    }

    /// <summary>Matching pages first, then a few records, then a way to see every match.</summary>
    private void ShowSuggestions()
    {
        var query = SearchBox.Text.Trim();
        var suggestions = PagesMatching(query).Select(d => new SearchSuggestion(d.Title, "", d.Glyph, d)).ToList();
        if (query.Length > 0)
        {
            var records = (_search ??= NewSearch()).Find(query).SelectMany(g => g)
                .OrderByDescending(r => r.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .Take(SuggestedRecords);
            suggestions.AddRange(records.Select(r => new SearchSuggestion(r.Title, r.Group, r.Glyph, r.Record)));
            suggestions.Add(new($"See all results for \"{query}\"", "", "\uE721", query));
        }

        SearchBox.ItemsSource = suggestions;
        SearchBox.IsSuggestionListOpen = true;
    }

    private static IEnumerable<NavigationDestination> PagesMatching(string query) => NavigationCatalog.Search(query)
        .Where(d => d.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Enter without choosing goes to a page whose name starts that way, or else shows every match.</summary>
    private void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var query = args.QueryText.Trim();
        var target = (args.ChosenSuggestion as SearchSuggestion)?.Target
            ?? PagesMatching(query).FirstOrDefault(d => query.Length > 0 && d.Title.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
            ?? (object)query;
        if (target is "")
        {
            return;
        }

        sender.Text = "";
        sender.IsSuggestionListOpen = false;
        ContentFrame.Focus(FocusState.Programmatic);
        switch (target)
        {
            case NavigationDestination page:
                Navigate(page.Key);
                break;
            case IRecord record:
                Open(record);
                break;
            case string words:
                LastSearch = words;
                if (_here.Key == NavigationCatalog.SearchKey) _here = Now; // Typing on that page is not noted.
                Navigate(NavigationCatalog.SearchKey);
                (ContentFrame.Content as SearchPage)?.Show(words);
                NotePlace();
                break;
        }
    }

    private bool IsDialogOpen => VisualTreeHelper.GetOpenPopupsForXamlRoot(Root.XamlRoot).Any(p => p.Child is ContentDialog);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
