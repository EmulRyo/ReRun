using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using ReRun.Models;
using ReRun.Services;

namespace ReRun.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly StateStore _store;
    private readonly AppState _state;
    private readonly Closer _closer = new();
    private readonly Restorer _restorer = new(() => new SystemRunningState(), new SystemLauncher());
    private readonly DispatcherTimer _timer;
    private readonly ObservableCollection<ScanItem> _items = [];
    private bool _suppressSelectionSave;
    private int _tick;

    private MemorySnapshot _memory;
    private long _lastFreed;
    private long _sessionFreed;
    private bool _isBusy;
    private string _status = "Ready.";
    private string _searchText = "";
    private ItemKind _selectedCategory = ItemKind.Application;

    public MainViewModel() : this(new StateStore()) { }

    public MainViewModel(StateStore store)
    {
        _store = store;
        _state = store.Load();

        foreach (var c in _state.ClosedItems)
            ClosedItems.Add(c);

        ItemsView = CollectionViewSource.GetDefaultView(_items);
        ItemsView.Filter = FilterItem;
        ItemsView.SortDescriptions.Add(new SortDescription(nameof(ScanItem.MemoryBytes), ListSortDirection.Descending));

        ScanCommand = new RelayCommand(async () => await ScanAsync(), () => !IsBusy);
        FreeCommand = new RelayCommand(async () => await FreeAsync(), () => !IsBusy && _items.Any(i => i.IsSelected));
        SelectAllCommand = new RelayCommand(() => SetVisibleSelection(true));
        SelectNoneCommand = new RelayCommand(() => SetVisibleSelection(false));
        ShowCategoryCommand = new RelayCommand(p => { if (p is ItemKind k) SelectedCategory = k; });
        RestoreSelectedCommand = new RelayCommand(async () => await RestoreAsync(ClosedItems.Where(c => c.IsSelected).ToList()),
            () => !IsBusy && ClosedItems.Any(c => c.IsSelected));
        RestoreAllCommand = new RelayCommand(async () => await RestoreAsync(ClosedItems.ToList()),
            () => !IsBusy && ClosedItems.Count > 0);
        ForgetSelectedCommand = new RelayCommand(ForgetSelected, () => !IsBusy && ClosedItems.Any(c => c.IsSelected));

        _memory = MemoryInfo.Get();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await OnTimerAsync();
        _timer.Start();
    }

    // ---------- Bindable state ----------

    public ICollectionView ItemsView { get; }
    public ObservableCollection<ClosedItem> ClosedItems { get; } = [];
    public ObservableCollection<string> ActivityLog { get; } = [];

    public ICommand ScanCommand { get; }
    public ICommand FreeCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand ShowCategoryCommand { get; }
    public ICommand RestoreSelectedCommand { get; }
    public ICommand RestoreAllCommand { get; }
    public ICommand ForgetSelectedCommand { get; }

    public string TotalRamText => ByteFormatter.Format(_memory.TotalBytes);
    public string AvailableRamText => ByteFormatter.Format(_memory.AvailableBytes);
    public string UsedRamText => $"{ByteFormatter.Format(_memory.UsedBytes)} in use ({_memory.LoadPercent}%)";
    public double UsedPercent => _memory.LoadPercent;
    public string LastFreedText => ByteFormatter.Format(_lastFreed);
    public string SessionFreedText => $"This session: {ByteFormatter.Format(_sessionFreed)} · All time: {ByteFormatter.Format(_state.LifetimeFreedBytes)}";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetField(ref _searchText, value))
                ItemsView.Refresh();
        }
    }

    public ItemKind SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetField(ref _selectedCategory, value))
            {
                ItemsView.Refresh();
                OnPropertyChanged(nameof(IsAppsTab));
                OnPropertyChanged(nameof(IsBackgroundTab));
                OnPropertyChanged(nameof(IsServicesTab));
            }
        }
    }

    public bool IsAppsTab { get => SelectedCategory == ItemKind.Application; set { if (value) SelectedCategory = ItemKind.Application; } }
    public bool IsBackgroundTab { get => SelectedCategory == ItemKind.BackgroundProcess; set { if (value) SelectedCategory = ItemKind.BackgroundProcess; } }
    public bool IsServicesTab { get => SelectedCategory == ItemKind.Service; set { if (value) SelectedCategory = ItemKind.Service; } }

    public string AppsHeader => Header("Applications", ItemKind.Application);
    public string BackgroundHeader => Header("Background", ItemKind.BackgroundProcess);
    public string ServicesHeader => Header("Services", ItemKind.Service);

    public string SelectionSummary
    {
        get
        {
            var selected = _items.Where(i => i.IsSelected).ToList();
            if (selected.Count == 0) return "Nothing selected";
            return $"{selected.Count} selected · ~{ByteFormatter.Format(selected.Sum(i => i.MemoryBytes))}";
        }
    }

    public int GracefulTimeoutSeconds
    {
        get => _state.GracefulTimeoutSeconds;
        set
        {
            int v = Math.Clamp(value, 0, 120);
            if (_state.GracefulTimeoutSeconds == v) return;
            _state.GracefulTimeoutSeconds = v;
            OnPropertyChanged();
            SaveState();
        }
    }

    public bool HasClosedItems => ClosedItems.Count > 0;

    // ---------- Actions ----------

    public async Task ScanAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = "Scanning...";
        try
        {
            var found = await Task.Run(() =>
            {
                var snapshot = ProcessSnapshot.Take();
                var list = ProcessScanner.Scan(snapshot);
                list.AddRange(ServiceScanner.Scan(snapshot));
                return list;
            });

            foreach (var old in _items)
                old.PropertyChanged -= OnItemPropertyChanged;
            _items.Clear();

            _suppressSelectionSave = true;
            foreach (var item in found)
            {
                item.IsSelected = _state.SelectedKeys.Contains(item.Key);
                item.PropertyChanged += OnItemPropertyChanged;
                _items.Add(item);
            }
            _suppressSelectionSave = false;

            RefreshCounts();
            int apps = found.Count(i => i.Kind == ItemKind.Application);
            int bg = found.Count(i => i.Kind == ItemKind.BackgroundProcess);
            int svc = found.Count(i => i.Kind == ItemKind.Service);
            Status = $"Found {apps} apps, {bg} background processes and {svc} services.";
        }
        catch (Exception ex)
        {
            Status = "Scan failed: " + ex.Message;
            Log(Status);
        }
        finally
        {
            _suppressSelectionSave = false;
            IsBusy = false;
        }
        await RefreshRunningStatesAsync();
    }

    private async Task FreeAsync()
    {
        var selected = _items.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0 || IsBusy) return;

        IsBusy = true;
        var progress = new Progress<string>(s => Status = s);
        // Progress<T> posts back to the UI thread, so each item shows up in Activity as soon as it is done.
        var itemDone = new Progress<CloseResult>(OnItemClosed);
        try
        {
            Log($"Freeing {selected.Count} item(s)...");
            long before = MemoryInfo.Get().AvailableBytes;
            var results = await _closer.FreeAsync(selected, TimeSpan.FromSeconds(GracefulTimeoutSeconds), progress, itemDone);

            Status = "Waiting for memory to settle...";
            await Task.Delay(1500);
            long after = MemoryInfo.Get().AvailableBytes;
            long freed = Math.Max(0, after - before);

            _lastFreed = freed;
            _sessionFreed += freed;
            _state.LifetimeFreedBytes += freed;
            SaveState();
            UpdateMemory();

            int ok = results.Count(r => r.Success);
            int failed = results.Count - ok;
            Status = $"Closed {ok} item(s){(failed > 0 ? $", {failed} failed" : "")}. Freed {ByteFormatter.Format(freed)}.";
            Log(Status);
        }
        catch (Exception ex)
        {
            Status = "Free failed: " + ex.Message;
            Log(Status);
        }
        finally
        {
            IsBusy = false;
        }
        await ScanAsync();
    }

    private void OnItemClosed(CloseResult r)
    {
        Log(r.Message);
        foreach (var closed in r.Closed)
            RememberClosed(closed);

        // Drop it from the list right away; the rescan at the end rebuilds the list anyway.
        if (r.Success && _items.Remove(r.Item))
        {
            r.Item.PropertyChanged -= OnItemPropertyChanged;
            RefreshCounts();
        }
    }

    private async Task RestoreAsync(List<ClosedItem> items)
    {
        if (items.Count == 0 || IsBusy) return;
        IsBusy = true;
        var progress = new Progress<string>(s => Status = s);
        int launched = 0;
        try
        {
            var results = await Task.Run(() => _restorer.Restore(items, progress));
            foreach (var r in results)
            {
                Log(r.Message);
                if (r.Outcome != RestoreOutcome.Failed)
                    ClosedItems.Remove(r.Item);
            }
            _state.ClosedItems = ClosedItems.ToList();
            SaveState();
            OnPropertyChanged(nameof(HasClosedItems));

            launched = results.Count(r => r.Outcome == RestoreOutcome.Launched);
            int running = results.Count(r => r.Outcome == RestoreOutcome.AlreadyRunning);
            int failed = results.Count(r => r.Outcome == RestoreOutcome.Failed);
            Status = $"Restored {launched}, skipped {running} already running" + (failed > 0 ? $", {failed} failed." : ".");
            Log(Status);
        }
        catch (Exception ex)
        {
            Status = "Restore failed: " + ex.Message;
            Log(Status);
        }
        finally
        {
            IsBusy = false;
        }

        // Rescan so the relaunched apps, processes and services show up in the list again.
        // Freshly launched apps need a moment to start and open their main window,
        // otherwise they would be classified as background processes or missed entirely.
        if (launched > 0)
        {
            Status = "Waiting for restored items to start...";
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
        await ScanAsync();
    }

    private void ForgetSelected()
    {
        foreach (var c in ClosedItems.Where(c => c.IsSelected).ToList())
            ClosedItems.Remove(c);
        _state.ClosedItems = ClosedItems.ToList();
        SaveState();
        OnPropertyChanged(nameof(HasClosedItems));
    }

    private void RememberClosed(ClosedItem item)
    {
        var existing = ClosedItems.FirstOrDefault(c => string.Equals(c.Key, item.Key, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            ClosedItems.Remove(existing);
        ClosedItems.Add(item);
        _state.ClosedItems = ClosedItems.ToList();
        OnPropertyChanged(nameof(HasClosedItems));
    }

    private void SetVisibleSelection(bool selected)
    {
        _suppressSelectionSave = true;
        foreach (ScanItem item in ItemsView)
        {
            item.IsSelected = selected;
            UpdateSavedSelection(item);
        }
        _suppressSelectionSave = false;
        SaveState();
        RefreshCounts();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ScanItem.IsSelected) || sender is not ScanItem item || _suppressSelectionSave)
            return;
        UpdateSavedSelection(item);
        SaveState();
        RefreshCounts();
    }

    private void UpdateSavedSelection(ScanItem item)
    {
        if (item.IsSelected) _state.SelectedKeys.Add(item.Key);
        else _state.SelectedKeys.Remove(item.Key);
    }

    private async Task OnTimerAsync()
    {
        UpdateMemory();
        if (++_tick % 2 == 0 && !IsBusy)
            await RefreshRunningStatesAsync();
    }

    private async Task RefreshRunningStatesAsync()
    {
        if (ClosedItems.Count == 0) return;
        var items = ClosedItems.ToList();
        var running = await Task.Run(() =>
        {
            var state = new SystemRunningState();
            return items.Select(state.IsRunning).ToList();
        });
        for (int i = 0; i < items.Count; i++)
            items[i].IsRunning = running[i];
    }

    private void UpdateMemory()
    {
        _memory = MemoryInfo.Get();
        OnPropertyChanged(nameof(TotalRamText));
        OnPropertyChanged(nameof(AvailableRamText));
        OnPropertyChanged(nameof(UsedRamText));
        OnPropertyChanged(nameof(UsedPercent));
        OnPropertyChanged(nameof(LastFreedText));
        OnPropertyChanged(nameof(SessionFreedText));
    }

    private void RefreshCounts()
    {
        OnPropertyChanged(nameof(AppsHeader));
        OnPropertyChanged(nameof(BackgroundHeader));
        OnPropertyChanged(nameof(ServicesHeader));
        OnPropertyChanged(nameof(SelectionSummary));
        CommandManager.InvalidateRequerySuggested();
    }

    private string Header(string label, ItemKind kind)
    {
        int total = _items.Count(i => i.Kind == kind);
        int sel = _items.Count(i => i.Kind == kind && i.IsSelected);
        return sel > 0 ? $"{label}  {sel}/{total}" : $"{label}  {total}";
    }

    private bool FilterItem(object o)
    {
        if (o is not ScanItem item || item.Kind != SelectedCategory)
            return false;
        if (string.IsNullOrWhiteSpace(SearchText))
            return true;
        return item.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase)
            || item.Description.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void Log(string message)
    {
        ActivityLog.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");
        while (ActivityLog.Count > 200)
            ActivityLog.RemoveAt(ActivityLog.Count - 1);
    }

    public void SaveState()
    {
        try
        {
            _store.Save(_state);
        }
        catch (Exception ex)
        {
            Log("Could not save state: " + ex.Message);
        }
    }

    public void Shutdown()
    {
        _timer.Stop();
        SaveState();
    }
}
