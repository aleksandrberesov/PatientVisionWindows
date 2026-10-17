using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using PatientVision.Core.Localization;
using PatientVision.Core.Network;
using Windows.ApplicationModel.DataTransfer;

namespace PatientVision.App.Views;

/// <summary>
/// Content of the server traffic log window (<see cref="TrafficLogWindow"/>): a live, filterable view of a
/// <see cref="TcpTrafficLog"/> - every line received from / sent to the monitor's clients plus connection
/// events — with a server status header, a toolbar, a virtualized list and a details pane. Port of
/// CardioSimulator's ServerTrafficView with the client connect controls replaced by the server status.
///
/// <para>Real-time path: the log raises <see cref="TcpTrafficLog.EntryAdded"/> on socket threads; the handler only
/// enqueues and schedules at most one pending <c>DispatcherQueue.TryEnqueue</c> drain, which appends the whole
/// batch on the UI thread. <see cref="TcpTrafficLog.Cleared"/> travels through the same queue as a null marker,
/// so a clear lands exactly between the entries recorded before and after it.</para>
/// </summary>
public sealed partial class TrafficLogView : UserControl
{
    private enum TrafficFilter { All, Sent, Received, Events, Errors }

    /// <summary>Above this many rows appended (or trimmed) at once the visible list is rebuilt with one reset
    /// instead of one change notification per row.</summary>
    private const int BulkRowThreshold = 64;

    private readonly TcpTrafficLog _log;
    private readonly Func<string> _status;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _statusTimer;

    // Socket thread -> UI thread hand-off. A null item is a "log cleared" marker.
    private readonly ConcurrentQueue<TcpTrafficEntry?> _inbox = new();
    private int _drainScheduled;

    private readonly List<TrafficLogRow> _allRows = new();
    private ObservableCollection<TrafficLogRow> _visible = new();
    private readonly Queue<TcpTrafficEntry> _pausedEntries = new();

    /// <summary>Highest sequence already taken in: dedupes the overlap of the initial snapshot and live deliveries.</summary>
    private long _lastSequence;

    private TrafficFilter _filter = TrafficFilter.All;
    private string _query = string.Empty;
    private bool _paused;
    private bool _initialized;
    private bool _suppressFilterEvents;
    private volatile bool _detached;

    /// <summary>The payload text shown in the details pane - what "Copy message" copies.</summary>
    private string _detailsBody = string.Empty;

    public TrafficLogView(TcpTrafficLog log, Func<string> status)
    {
        _log = log;
        _status = status;
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        InitializeComponent();
        FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(MonitorDialogTheme.FontSource);

        LogList.ItemsSource = _visible;
        _suppressFilterEvents = true;
        FilterBox.SelectedIndex = 0;
        _suppressFilterEvents = false;

        ApplyStrings();
        UpdateStatus();
        ShowDetails(null);

        // Subscribe BEFORE taking the snapshot so nothing recorded in between is missed (dedupe by sequence).
        _log.EntryAdded += OnEntryAdded;
        _log.Cleared += OnLogCleared;
        LoadSnapshot(_log.Snapshot());
        UpdateStats();

        Strings.Changed += OnStringsChanged;

        _statusTimer = _dispatcher.CreateTimer();
        _statusTimer.Interval = TimeSpan.FromSeconds(1);
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();

        Loaded += OnFirstLoaded;
        _initialized = true;
    }

    /// <summary>Unsubscribes every handler and drops queued entries. Idempotent; called when the window closes.</summary>
    public void Detach()
    {
        if (_detached) return;
        _detached = true;
        _log.EntryAdded -= OnEntryAdded;
        _log.Cleared -= OnLogCleared;
        Strings.Changed -= OnStringsChanged;
        Loaded -= OnFirstLoaded;
        _statusTimer.Stop();
        while (_inbox.TryDequeue(out _))
        {
        }
    }

    private void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        ScrollToEndIfAuto();
    }

    // ---- real-time feed ----------------------------------------------------------------------------

    private void OnEntryAdded(TcpTrafficEntry entry)
    {
        if (_detached) return;
        _inbox.Enqueue(entry);
        ScheduleDrain();
    }

    private void OnLogCleared()
    {
        if (_detached) return;
        _inbox.Enqueue(null);
        ScheduleDrain();
    }

    private void ScheduleDrain()
    {
        if (Interlocked.CompareExchange(ref _drainScheduled, 1, 0) != 0) return;
        if (!_dispatcher.TryEnqueue(DrainInbox)) Interlocked.Exchange(ref _drainScheduled, 0);
    }

    private void DrainInbox()
    {
        Interlocked.Exchange(ref _drainScheduled, 0);
        if (_detached) return;

        List<TrafficLogRow>? batch = null;
        var changed = false;
        while (_inbox.TryDequeue(out var entry))
        {
            changed = true;
            if (entry is null)
            {
                batch?.Clear();
                ResetRows();
                continue;
            }
            if (entry.Sequence <= _lastSequence) continue;
            _lastSequence = entry.Sequence;

            if (_paused)
            {
                _pausedEntries.Enqueue(entry);
                while (_pausedEntries.Count > _log.Capacity) _pausedEntries.Dequeue();
                continue;
            }
            (batch ??= new List<TrafficLogRow>()).Add(new TrafficLogRow(entry));
        }

        if (!changed) return;
        if (batch is { Count: > 0 }) AppendRows(batch);
        UpdateStats();
        UpdatePendingLabel();
        UpdateEmptyState();
    }

    private void LoadSnapshot(IReadOnlyList<TcpTrafficEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Sequence <= _lastSequence) continue;
            _allRows.Add(new TrafficLogRow(entry));
            _lastSequence = entry.Sequence;
        }
        TrimToCapacity();
        RebuildVisible(selectSequence: null);
    }

    private void AppendRows(IReadOnlyList<TrafficLogRow> rows)
    {
        var first = Math.Max(0, rows.Count - _log.Capacity);
        var count = rows.Count - first;
        if (count <= 0) return;

        if (count > BulkRowThreshold || _allRows.Count + count - _log.Capacity > BulkRowThreshold)
        {
            var selected = SelectedSequence;
            for (var i = first; i < rows.Count; i++) _allRows.Add(rows[i]);
            TrimToCapacity();
            RebuildVisible(selected);
            ScrollToEndIfAuto();
            return;
        }

        var addedVisible = false;
        for (var i = first; i < rows.Count; i++)
        {
            var row = rows[i];
            _allRows.Add(row);
            if (!Matches(row)) continue;
            _visible.Add(row);
            addedVisible = true;
        }
        if (TrimToCapacity())
        {
            RebuildVisible(SelectedSequence);
            return;
        }
        UpdateEmptyState();
        if (addedVisible) ScrollToEndIfAuto();
    }

    /// <summary>Drops the oldest rows beyond the log's capacity; returns true when the visible list must be rebuilt.</summary>
    private bool TrimToCapacity()
    {
        var excess = _allRows.Count - _log.Capacity;
        if (excess <= 0) return false;
        if (excess > BulkRowThreshold)
        {
            _allRows.RemoveRange(0, excess);
            return true;
        }
        for (var i = 0; i < excess; i++)
        {
            if (_visible.Count > 0 && ReferenceEquals(_visible[0], _allRows[i])) _visible.RemoveAt(0);
        }
        _allRows.RemoveRange(0, excess);
        return false;
    }

    private void ResetRows()
    {
        _allRows.Clear();
        _pausedEntries.Clear();
        _visible.Clear();
        UpdateEmptyState();
        ShowDetails(null);
    }

    private void RebuildVisible(long? selectSequence)
    {
        var matches = new List<TrafficLogRow>(_allRows.Count);
        TrafficLogRow? reselect = null;
        foreach (var row in _allRows)
        {
            if (!Matches(row)) continue;
            matches.Add(row);
            if (row.Sequence == selectSequence) reselect = row;
        }

        _visible = new ObservableCollection<TrafficLogRow>(matches);
        LogList.ItemsSource = _visible;
        UpdateEmptyState();

        if (reselect is not null)
        {
            LogList.SelectedItem = reselect;
            LogList.ScrollIntoView(reselect);
        }
        else
        {
            ShowDetails(null);
            ScrollToEndIfAuto();
        }
    }

    private bool Matches(TrafficLogRow row)
    {
        var entry = row.Entry;
        var passes = _filter switch
        {
            TrafficFilter.Sent => entry.Direction == TcpTrafficDirection.Outgoing,
            TrafficFilter.Received => entry.Direction == TcpTrafficDirection.Incoming,
            TrafficFilter.Events => entry.Direction == TcpTrafficDirection.Event,
            TrafficFilter.Errors => entry.IsError,
            _ => true,
        };
        return passes && row.MatchesSearch(_query);
    }

    private void ScrollToEndIfAuto()
    {
        if (AutoScrollCheck.IsChecked != true || _paused || _visible.Count == 0) return;
        LogList.ScrollIntoView(_visible[^1]);
    }

    private long? SelectedSequence => (LogList.SelectedItem as TrafficLogRow)?.Sequence;

    // ---- toolbar -----------------------------------------------------------------------------------

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFilterEvents || !_initialized) return;
        var filter = FilterBox.SelectedIndex switch
        {
            1 => TrafficFilter.Sent,
            2 => TrafficFilter.Received,
            3 => TrafficFilter.Events,
            4 => TrafficFilter.Errors,
            _ => TrafficFilter.All,
        };
        if (filter == _filter) return;
        _filter = filter;
        ResetCopyFeedback();
        RebuildVisible(SelectedSequence);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_initialized) return;
        var query = (SearchBox.Text ?? string.Empty).Trim();
        if (query == _query) return;
        _query = query;
        ResetCopyFeedback();
        RebuildVisible(SelectedSequence);
    }

    private void OnAutoScrollClick(object sender, RoutedEventArgs e)
    {
        ResetCopyFeedback();
        ScrollToEndIfAuto();
    }

    private void OnPauseClick(object sender, RoutedEventArgs e)
    {
        ResetCopyFeedback();
        _paused = PauseCheck.IsChecked == true;
        if (!_paused && _pausedEntries.Count > 0)
        {
            var rows = new List<TrafficLogRow>(_pausedEntries.Count);
            foreach (var entry in _pausedEntries) rows.Add(new TrafficLogRow(entry));
            _pausedEntries.Clear();
            AppendRows(rows);
        }
        UpdatePendingLabel();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        ResetCopyFeedback();
        _log.Clear();
    }

    private void OnCopyAllClick(object sender, RoutedEventArgs e)
    {
        ResetCopyFeedback();
        if (_visible.Count == 0) return;

        var sb = new StringBuilder();
        sb.Append(ColTimeText.Text).Append('\t')
          .Append(ColDirectionText.Text).Append('\t')
          .Append(ColTypeText.Text).Append('\t')
          .Append(ColMessageText.Text).Append('\t')
          .Append(ColSizeText.Text).Append('\t')
          .Append("id").Append("\r\n"); // the wire field name, not localized
        foreach (var row in _visible)
        {
            sb.Append(row.TimeText).Append('\t')
              .Append(row.DirectionGlyph).Append('\t')
              .Append(row.TypeText).Append('\t')
              .Append(row.Summary).Append('\t')
              .Append(row.SizeText).Append('\t')
              .Append(FlattenCell(row.Entry.CorrelationId)).Append("\r\n");
        }
        if (TrySetClipboard(sb.ToString())) CopiedText.Text = Strings.S("log_copied", "Copied");
    }

    private void OnCopyMessageClick(object sender, RoutedEventArgs e)
    {
        ResetCopyFeedback();
        if (_detailsBody.Length == 0) return;
        if (TrySetClipboard(_detailsBody)) MessageCopiedText.Text = Strings.S("log_copied", "Copied");
    }

    private void ResetCopyFeedback()
    {
        CopiedText.Text = string.Empty;
        MessageCopiedText.Text = string.Empty;
    }

    /// <summary>An id echoed by a client is untrusted text: keep it on one tab-separated cell.</summary>
    private static string FlattenCell(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static bool TrySetClipboard(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch
        {
            return false; // clipboard held open by another process
        }
        try
        {
            Clipboard.Flush();
        }
        catch
        {
            // best effort: keeps the text after the app exits
        }
        return true;
    }

    private void UpdatePendingLabel()
    {
        PendingText.Visibility = _paused ? Visibility.Visible : Visibility.Collapsed;
        if (_paused) PendingText.Text = Strings.F("log_paused_pending", "Paused — {0} new", _pausedEntries.Count);
    }

    private void UpdateStats()
    {
        var stats = _log.Stats;
        StatsText.Text = Strings.F("log_stats", "Sent: {0} ({1})  ·  Received: {2} ({3})  ·  Errors: {4}",
            stats.SentMessages, TcpTrafficLog.FormatBytes(stats.SentBytes),
            stats.ReceivedMessages, TcpTrafficLog.FormatBytes(stats.ReceivedBytes),
            stats.Errors);
    }

    /// <summary>"No messages yet" only when nothing is held at all; "nothing matches" when the filter hides every row.</summary>
    private void UpdateEmptyState()
    {
        string? text = null;
        if (_visible.Count == 0)
        {
            if (_allRows.Count > 0) text = Strings.S("log_empty_filtered", "No messages match the current filter or search");
            else if (_pausedEntries.Count == 0) text = Strings.S("log_empty", "No messages yet. Connect a controller (NeoCryBaby, CardioSimulator) to the monitor to see the exchange.");
        }
        EmptyText.Text = text ?? string.Empty;
        EmptyText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateStatus()
    {
        if (_detached) return;
        string text;
        try
        {
            text = _status();
        }
        catch (Exception ex)
        {
            text = ex.Message;
        }
        StatusText.Text = text;
        ToolTipService.SetToolTip(StatusText, text);
    }

    // ---- details pane ------------------------------------------------------------------------------

    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ShowDetails(LogList.SelectedItem as TrafficLogRow);

    private void ShowDetails(TrafficLogRow? row)
    {
        MessageCopiedText.Text = string.Empty;
        if (row is null)
        {
            _detailsBody = string.Empty;
            DetailsMetaText.Text = Strings.S("log_details_placeholder", "Select a message to see its full content");
            TruncatedText.Visibility = Visibility.Collapsed;
            PayloadBox.Text = string.Empty;
            CopyMessageButton.IsEnabled = false;
            return;
        }

        var entry = row.Entry;
        DetailsMetaText.Text = FormatMeta(row);
        _detailsBody = FormatPayload(entry);
        PayloadBox.Text = _detailsBody;
        CopyMessageButton.IsEnabled = _detailsBody.Length > 0;

        if (entry.PayloadTruncated)
        {
            TruncatedText.Text = Strings.F("log_truncated", "Showing the first {0} characters of {1}",
                entry.Payload?.Length ?? 0, TcpTrafficLog.FormatBytes(entry.ByteCount));
            TruncatedText.Visibility = Visibility.Visible;
        }
        else
        {
            TruncatedText.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>#42 · 2026-09-15 14:03:12.345 · Client → monitor · vitals · 96 B · id=…</summary>
    private static string FormatMeta(TrafficLogRow row)
    {
        var entry = row.Entry;
        var parts = new List<string>(6)
        {
            "#" + entry.Sequence.ToString(CultureInfo.InvariantCulture),
            entry.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            TrafficLogRow.DirectionLabel(entry.Direction),
        };
        parts.Add(entry.Direction == TcpTrafficDirection.Event && row.TypeText != entry.Kind
            ? $"{row.TypeText} ({entry.Kind})"
            : row.TypeText);
        if (entry.Direction != TcpTrafficDirection.Event) parts.Add(row.SizeText);
        if (!string.IsNullOrEmpty(entry.CorrelationId)) parts.Add("id=" + entry.CorrelationId);
        return string.Join("  ·  ", parts);
    }

    /// <summary>Indented JSON when the preview is complete and parses, otherwise the raw text; non-ASCII kept readable.</summary>
    private static string FormatPayload(TcpTrafficEntry entry)
    {
        var payload = entry.Payload ?? string.Empty;
        if (entry.PayloadTruncated || entry.Direction == TcpTrafficDirection.Event) return payload;

        var trimmed = payload.AsSpan().TrimStart();
        if (trimmed.Length < 2 || (trimmed[0] != '{' && trimmed[0] != '[')) return payload;

        try
        {
            using var doc = JsonDocument.Parse(payload);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
                   {
                       Indented = true,
                       Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // display only, never sent anywhere
                   }))
            {
                doc.RootElement.WriteTo(writer);
            }
            return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        }
        catch
        {
            return payload;
        }
    }

    // ---- localization ------------------------------------------------------------------------------

    private void OnStringsChanged()
    {
        if (_detached) return;
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(OnStringsChanged);
            return;
        }
        ApplyStrings();
        UpdateStatus();
        UpdateStats();
        UpdatePendingLabel();

        // Rows capture localized cells: re-create them and re-show the list, keeping the selection.
        var selected = SelectedSequence;
        for (var i = 0; i < _allRows.Count; i++) _allRows[i] = new TrafficLogRow(_allRows[i].Entry);
        RebuildVisible(selected);
    }

    private void ApplyStrings()
    {
        FilterAllItem.Content = Strings.S("log_filter_all", "All");
        FilterSentItem.Content = Strings.S("log_filter_sent", "Sent");
        FilterReceivedItem.Content = Strings.S("log_filter_received", "Received");
        FilterEventsItem.Content = Strings.S("log_filter_events", "Events");
        FilterErrorsItem.Content = Strings.S("log_filter_errors", "Errors");
        // The closed ComboBox displays a copy of the selected item's content: re-select to refresh it.
        var index = FilterBox.SelectedIndex < 0 ? 0 : FilterBox.SelectedIndex;
        _suppressFilterEvents = true;
        FilterBox.SelectedIndex = -1;
        FilterBox.SelectedIndex = index;
        _suppressFilterEvents = false;

        SearchBox.PlaceholderText = Strings.S("log_search_placeholder", "Search messages");
        AutomationProperties.SetName(FilterBox, Strings.S("log_filter_label", "Show"));
        AutomationProperties.SetName(SearchBox, Strings.S("log_search_placeholder", "Search messages"));
        AutoScrollCheck.Content = Strings.S("log_autoscroll", "Auto-scroll");
        PauseCheck.Content = Strings.S("log_pause", "Pause");
        CopyAllButton.Content = Strings.S("log_copy_all", "Copy list");
        ClearButton.Content = Strings.S("log_clear", "Clear");
        CopyMessageButton.Content = Strings.S("log_copy_message", "Copy message");

        ColTimeText.Text = Strings.S("log_col_time", "Time");
        ColDirectionText.Text = Strings.S("log_col_direction", "Dir.");
        ColTypeText.Text = Strings.S("log_col_type", "Type");
        ColMessageText.Text = Strings.S("log_col_message", "Message");
        ColSizeText.Text = Strings.S("log_col_size", "Size");
        AutomationProperties.SetName(PayloadBox, ColMessageText.Text);

        UpdateEmptyState();
        if (LogList.SelectedItem is null) DetailsMetaText.Text = Strings.S("log_details_placeholder", "Select a message to see its full content");
        ResetCopyFeedback();
    }
}
