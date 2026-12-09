using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using PatientVision.App.ViewModels;
using PatientVision.Core.Domain;
using PatientVision.Core.Network;

namespace PatientVision.App.Services;

/// <summary>
/// Persistent preferences: a flat JSON object of string values at <see cref="AppPaths.PrefsFile"/>
/// (%LOCALAPPDATA%\PatientVision\prefs.json). Several monitor instances may run side by side, so every
/// write re-reads the file under a cross-process lock and replaces it atomically; reads use the copy
/// taken at construction or at the last write (<see cref="Reload"/> refreshes it). Numbers are stored with
/// the invariant culture. A missing or corrupt file reads as empty and never throws.
/// The Android port stores the same keys in SharedPreferences.
/// </summary>
public sealed class AppPrefs
{
    private const string MutexName = @"Local\PatientVision.Prefs";

    private readonly object _gate = new();
    private Dictionary<string, string> _values;

    public AppPrefs(string? filePath = null)
    {
        FilePath = filePath ?? AppPaths.PrefsFile;
        _values = ReadLocked(FilePath);
    }

    /// <summary>Shared instance over the default file, for callers without one of their own.</summary>
    public static AppPrefs Default => DefaultInstance.Value;

    private static readonly Lazy<AppPrefs> DefaultInstance = new(() => new AppPrefs());

    public string FilePath { get; }

    /// <summary>Re-reads the file (another instance may have written it).</summary>
    public void Reload()
    {
        var fresh = ReadLocked(FilePath);
        lock (_gate) _values = fresh;
    }

    public bool Contains(string key)
    {
        lock (_gate) return _values.ContainsKey(key);
    }

    public string? GetString(string key)
    {
        lock (_gate) return _values.TryGetValue(key, out var v) ? v : null;
    }

    public string GetString(string key, string fallback) => GetString(key) ?? fallback;

    public double GetDouble(string key, double fallback) => GetDoubleOrNull(key) ?? fallback;

    public double? GetDoubleOrNull(string key) =>
        double.TryParse(GetString(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;

    public int GetInt(string key, int fallback) =>
        int.TryParse(GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;

    public bool GetBool(string key, bool fallback) => GetString(key) switch
    {
        "true" or "1" => true,
        "false" or "0" => false,
        _ => fallback,
    };

    public void SetString(string key, string? value) => Write(b => b.SetString(key, value));

    public void SetDouble(string key, double? value) => Write(b => b.SetDouble(key, value));

    public void SetInt(string key, int value) => Write(b => b.SetInt(key, value));

    public void SetBool(string key, bool value) => Write(b => b.SetBool(key, value));

    public void Remove(string key) => Write(b => b.SetString(key, null));

    /// <summary>Applies several changes with one re-read and one file write.</summary>
    public void Write(Action<Batch> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var batch = new Batch();
        edit(batch);
        if (batch.Changes.Count == 0) return;

        lock (_gate)
        {
            using var mutex = AcquireMutex(out var owned);
            try
            {
                var readable = TryReadFile(FilePath, out var merged);
                if (!readable) merged = new Dictionary<string, string>(_values, StringComparer.Ordinal);
                foreach (var (key, value) in batch.Changes)
                {
                    if (value is null) merged.Remove(key);
                    else merged[key] = value;
                }
                _values = merged;
                // The file could not be read (locked by another process): keep the change in memory only
                // rather than replacing the file with this instance's partial view.
                if (readable) TryWriteFile(FilePath, merged);
            }
            finally
            {
                if (owned) mutex?.ReleaseMutex();
            }
        }
    }

    /// <summary>Pending changes of one <see cref="Write"/>; a null value removes the key.</summary>
    public sealed class Batch
    {
        internal Dictionary<string, string?> Changes { get; } = new(StringComparer.Ordinal);

        public void SetString(string key, string? value) => Changes[key] = value;

        public void SetDouble(string key, double? value) =>
            Changes[key] = value is { } d && double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : null;

        public void SetInt(string key, int value) => Changes[key] = value.ToString(CultureInfo.InvariantCulture);

        public void SetBool(string key, bool value) => Changes[key] = value ? "true" : "false";
    }

    // ---- network settings -------------------------------------------------------------------------

    public const string DefaultBindAddress = "0.0.0.0";

    /// <summary>Listening ports of the TCP server (default 5001, 5002, 8080).</summary>
    public IReadOnlyList<int> ListenPorts
    {
        get => TryParsePorts(GetString(PrefKeys.NetPorts), out var ports) ? ports : MonitorServerOptions.DefaultPorts;
        set => SetString(PrefKeys.NetPorts, FormatPorts(value));
    }

    /// <summary>Local address the server binds to; "0.0.0.0" = all IPv4 interfaces.</summary>
    public string BindAddress
    {
        get => GetString(PrefKeys.NetBind, DefaultBindAddress);
        set => SetString(PrefKeys.NetBind, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>Relay mode: upstream server host ("" = relay off).</summary>
    public string UpstreamHost
    {
        get => GetString(PrefKeys.NetUpstreamHost, string.Empty);
        set => SetString(PrefKeys.NetUpstreamHost, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public int UpstreamPort
    {
        get => GetInt(PrefKeys.NetUpstreamPort, 0);
        set => SetInt(PrefKeys.NetUpstreamPort, value);
    }

    /// <summary>Relay mode: local port whose clients are forwarded upstream (0 = relay off).</summary>
    public int RelayPort
    {
        get => GetInt(PrefKeys.NetRelayPort, 0);
        set => SetInt(PrefKeys.NetRelayPort, value);
    }

    public bool AutoStartServer
    {
        get => GetBool(PrefKeys.NetAutoStart, true);
        set => SetBool(PrefKeys.NetAutoStart, value);
    }

    /// <summary>Server options from the stored network settings; <paramref name="portOverride"/> (--port) wins.</summary>
    public MonitorServerOptions BuildServerOptions(IReadOnlyList<int>? portOverride = null)
    {
        var bind = IPAddress.TryParse(BindAddress, out var ip) ? ip : IPAddress.Any;
        var relayPort = RelayPort;
        return new MonitorServerOptions
        {
            Ports = portOverride is { Count: > 0 } ? portOverride : ListenPorts,
            BindAddress = bind,
            UpstreamHost = string.IsNullOrWhiteSpace(UpstreamHost) ? null : UpstreamHost,
            UpstreamPort = UpstreamPort,
            RelayPort = relayPort > 0 ? relayPort : null,
        };
    }

    /// <summary>Parses "5001, 5002 8080" (comma, semicolon or space separated, 1..65535, duplicates dropped).</summary>
    public static bool TryParsePorts(string? text, out IReadOnlyList<int> ports)
    {
        ports = Array.Empty<int>();
        if (string.IsNullOrWhiteSpace(text)) return false;
        var list = new List<int>();
        foreach (var token in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var p) || p is < 1 or > 65535) return false;
            if (!list.Contains(p)) list.Add(p);
        }
        if (list.Count == 0) return false;
        ports = list;
        return true;
    }

    public static string FormatPorts(IEnumerable<int> ports) =>
        string.Join(", ", ports.Select(p => p.ToString(CultureInfo.InvariantCulture)));

    // ---- monitor state ----------------------------------------------------------------------------

    /// <summary>
    /// Restores patient data, alarm limits, display and sound settings and the language from the stored
    /// prefs into <paramref name="state"/>. Missing keys keep the concept defaults. Does not touch
    /// <see cref="Core.Localization.Strings.Current"/>: the host sets it from the result (or --lang).
    /// </summary>
    public static void LoadInto(MonitorState state, AppPrefs? prefs = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var p = prefs ?? Default;

        var pt = state.Patient;
        pt.Name = PatientValidation.NonBlankOr(p.GetString(PrefKeys.PatientName), pt.Name);
        pt.Bed = PatientValidation.NonBlankOr(p.GetString(PrefKeys.PatientBed), pt.Bed);
        pt.Unit = PatientValidation.NonBlankOr(p.GetString(PrefKeys.PatientUnit), pt.Unit);
        pt.Mrn = p.GetString(PrefKeys.PatientMrn, pt.Mrn);
        if (Enum.TryParse<PatientCategory>(p.GetString(PrefKeys.PatientCategory), true, out var cat)) pt.Category = cat;
        if (p.Contains(PrefKeys.PatientAge)) pt.AgeYears = p.GetDoubleOrNull(PrefKeys.PatientAge);
        if (p.Contains(PrefKeys.PatientWeight)) pt.WeightKg = p.GetDoubleOrNull(PrefKeys.PatientWeight);
        if (p.Contains(PrefKeys.PatientHeight)) pt.HeightCm = p.GetDoubleOrNull(PrefKeys.PatientHeight);
        if (p.Contains(PrefKeys.PatientGender))
        {
            var g = p.GetInt(PrefKeys.PatientGender, -1);
            pt.Gender = g is 0 or 1 ? g : null;
        }

        foreach (var def in AlarmLimitCatalog.All)
        {
            var limit = def.Get(state.Limits);
            var low = p.GetDoubleOrNull(PrefKeys.LimitLow(def.Id));
            var high = p.GetDoubleOrNull(PrefKeys.LimitHigh(def.Id));
            if (low is { } l) limit.Low = Math.Clamp(l, def.Min, def.Max);
            if (high is { } h) limit.High = Math.Clamp(h, def.Min, def.Max);
            if (limit.Low > limit.High) (limit.Low, limit.High) = (limit.High, limit.Low);
            limit.Enabled = p.GetBool(PrefKeys.LimitOn(def.Id), limit.Enabled);
        }

        var s = state.Settings;
        s.CardiacSweepPxPerSec = PositiveOr(p.GetDoubleOrNull(PrefKeys.SweepCardiac), s.CardiacSweepPxPerSec);
        s.RespSweepPxPerSec = PositiveOr(p.GetDoubleOrNull(PrefKeys.SweepResp), s.RespSweepPxPerSec);
        s.EcgGain = PositiveOr(p.GetDoubleOrNull(PrefKeys.EcgGain), s.EcgGain);
        s.Use24HourClock = p.GetBool(PrefKeys.Clock24, s.Use24HourClock);
        s.AlarmVolume = Math.Clamp(p.GetInt(PrefKeys.AlarmVolume, s.AlarmVolume), 0, 10);
        s.QrsVolume = Math.Clamp(p.GetInt(PrefKeys.QrsVolume, s.QrsVolume), 0, 10);
        s.QrsToneEnabled = p.GetBool(PrefKeys.QrsTone, s.QrsToneEnabled);
        s.LanguageTag = p.GetString(PrefKeys.Language, s.LanguageTag);

        if (EcgLeads.FromToken(p.GetString(PrefKeys.EcgTopLead)) is { } top) state.Ecg.TopLead = EcgLeads.ToToken(top);
        if (EcgLeads.FromToken(p.GetString(PrefKeys.EcgBottomLead)) is { } bottom) state.Ecg.BottomLead = EcgLeads.ToToken(bottom);
        state.Revision++;
    }

    /// <summary>Stores everything <see cref="LoadInto"/> restores, in one file write.</summary>
    public static void SaveFrom(MonitorState state, AppPrefs? prefs = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        (prefs ?? Default).Write(b => Fill(b, state));
    }

    /// <summary>The persisted keys and values <see cref="SaveFrom"/> would write for this state.</summary>
    public static IReadOnlyDictionary<string, string?> Snapshot(MonitorState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var b = new Batch();
        Fill(b, state);
        return new Dictionary<string, string?>(b.Changes, StringComparer.Ordinal);
    }

    /// <summary>
    /// Writes only the keys whose value differs from <paramref name="before"/> (a <see cref="Snapshot"/> taken
    /// before the user's changes were applied). Values pushed by a controller, a --lang override or another
    /// instance's saved settings are therefore never persisted by accident.
    /// </summary>
    public static void SaveChanged(IReadOnlyDictionary<string, string?> before, MonitorState state, AppPrefs? prefs = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        var after = Snapshot(state);
        (prefs ?? Default).Write(b =>
        {
            foreach (var (key, value) in after)
                if (!before.TryGetValue(key, out var old) || !string.Equals(old, value, StringComparison.Ordinal))
                    b.SetString(key, value);
        });
    }

    private static void Fill(Batch b, MonitorState state)
    {
        var pt = state.Patient;
        b.SetString(PrefKeys.PatientName, pt.Name);
        b.SetString(PrefKeys.PatientBed, pt.Bed);
        b.SetString(PrefKeys.PatientUnit, pt.Unit);
        b.SetString(PrefKeys.PatientMrn, pt.Mrn);
        b.SetString(PrefKeys.PatientCategory, pt.Category.ToString());
        b.SetDouble(PrefKeys.PatientAge, pt.AgeYears);
        b.SetDouble(PrefKeys.PatientWeight, pt.WeightKg);
        b.SetDouble(PrefKeys.PatientHeight, pt.HeightCm);
        if (pt.Gender is { } g) b.SetInt(PrefKeys.PatientGender, g);
        else b.SetString(PrefKeys.PatientGender, null);

        foreach (var def in AlarmLimitCatalog.All)
        {
            var limit = def.Get(state.Limits);
            b.SetDouble(PrefKeys.LimitLow(def.Id), limit.Low);
            b.SetDouble(PrefKeys.LimitHigh(def.Id), limit.High);
            b.SetBool(PrefKeys.LimitOn(def.Id), limit.Enabled);
        }

        var s = state.Settings;
        b.SetDouble(PrefKeys.SweepCardiac, s.CardiacSweepPxPerSec);
        b.SetDouble(PrefKeys.SweepResp, s.RespSweepPxPerSec);
        b.SetDouble(PrefKeys.EcgGain, s.EcgGain);
        b.SetString(PrefKeys.EcgTopLead, state.Ecg.TopLead);
        b.SetString(PrefKeys.EcgBottomLead, state.Ecg.BottomLead);
        b.SetBool(PrefKeys.Clock24, s.Use24HourClock);
        b.SetInt(PrefKeys.AlarmVolume, s.AlarmVolume);
        b.SetInt(PrefKeys.QrsVolume, s.QrsVolume);
        b.SetBool(PrefKeys.QrsTone, s.QrsToneEnabled);
        b.SetString(PrefKeys.Language, s.LanguageTag);
    }

    private static double PositiveOr(double? value, double fallback) => value is > 0 ? value.Value : fallback;

    // ---- file I/O ---------------------------------------------------------------------------------

    private static Mutex? AcquireMutex(out bool owned)
    {
        owned = false;
        try
        {
            var mutex = new Mutex(false, MutexName);
            try
            {
                owned = mutex.WaitOne(TimeSpan.FromSeconds(2));
            }
            catch (AbandonedMutexException)
            {
                owned = true; // the previous owner died mid-write; the file is replaced atomically anyway
            }
            return mutex;
        }
        catch
        {
            return null; // no named objects (sandbox): fall back to the in-process lock only
        }
    }

    private static Dictionary<string, string> ReadLocked(string path)
    {
        using var mutex = AcquireMutex(out var owned);
        try
        {
            TryReadFile(path, out var values);
            return values;
        }
        finally
        {
            if (owned) mutex?.ReleaseMutex();
        }
    }

    /// <summary>
    /// Reads prefs.json. A missing or corrupt file reads as empty (true: the next write replaces it); a file
    /// that stays locked or inaccessible after a few retries returns false so callers do not overwrite it.
    /// </summary>
    private static bool TryReadFile(string path, out Dictionary<string, string> result)
    {
        result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return true;
                byte[] bytes;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var ms = new MemoryStream())
                {
                    fs.CopyTo(ms);
                    bytes = ms.ToArray();
                }
                using var doc = JsonDocument.Parse(bytes,
                    new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return true;
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    result[prop.Name] = prop.Value.ValueKind switch
                    {
                        JsonValueKind.String => prop.Value.GetString() ?? string.Empty,
                        JsonValueKind.True => "true",
                        JsonValueKind.False => "false",
                        _ => prop.Value.GetRawText(),
                    };
                }
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 4) { result.Clear(); return false; }
                Thread.Sleep(25);
            }
            catch
            {
                // Corrupt prefs behave as empty; the next write replaces the file.
                result.Clear();
                return true;
            }
        }
    }

    private static void TryWriteFile(string path, Dictionary<string, string> values)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var sorted = new SortedDictionary<string, string>(values, StringComparer.Ordinal);
            var json = JsonSerializer.Serialize(sorted, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
            var tmp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    File.Move(tmp, path, overwrite: true);
                    break;
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(25); // another instance is reading it right now
                }
                catch
                {
                    try { File.Delete(tmp); } catch { /* best effort */ }
                    throw;
                }
            }
        }
        catch
        {
            // Preferences are a convenience: a read-only or locked profile must not break the monitor.
        }
    }
}

/// <summary>Keys of prefs.json (shared with the Android port's SharedPreferences).</summary>
public static class PrefKeys
{
    public const string PatientName = "patient.name";
    public const string PatientBed = "patient.bed";
    public const string PatientUnit = "patient.unit";
    public const string PatientMrn = "patient.mrn";
    public const string PatientCategory = "patient.category";
    public const string PatientAge = "patient.age_years";
    public const string PatientWeight = "patient.weight_kg";
    public const string PatientHeight = "patient.height_cm";
    public const string PatientGender = "patient.gender";

    public const string SweepCardiac = "display.sweep_cardiac_px_s";
    public const string SweepResp = "display.sweep_resp_px_s";
    public const string EcgGain = "display.ecg_gain";
    public const string EcgTopLead = "display.ecg_top_lead";
    public const string EcgBottomLead = "display.ecg_bottom_lead";
    public const string Clock24 = "display.clock_24h";
    public const string Language = "display.language";

    public const string AlarmVolume = "sound.alarm_volume";
    public const string QrsVolume = "sound.qrs_volume";
    public const string QrsTone = "sound.qrs_tone";

    public const string NetPorts = "net.ports";
    public const string NetBind = "net.bind";
    public const string NetUpstreamHost = "net.upstream_host";
    public const string NetUpstreamPort = "net.upstream_port";
    public const string NetRelayPort = "net.relay_port";
    public const string NetAutoStart = "net.auto_start";

    public static string LimitLow(string id) => "limit." + id + ".low";

    public static string LimitHigh(string id) => "limit." + id + ".high";

    public static string LimitOn(string id) => "limit." + id + ".on";
}