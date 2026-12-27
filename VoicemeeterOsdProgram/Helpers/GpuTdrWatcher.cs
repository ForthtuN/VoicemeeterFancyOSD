using System;
using System.Diagnostics.Eventing.Reader;
using System.Linq;

namespace VoicemeeterOsdProgram.Helpers;

internal static class GpuTdrWatcher
{
    private const string NvidiaProvider = "nvlddmkm";
    private static EventLogWatcher m_watcher;

    public static event Action<int, string, bool> DriverEventObserved;

    public static void Init()
    {
        if (m_watcher != null) return;

        try
        {
            const string queryText =
                "*[System[Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153)]]";
            EventLogQuery query = new("System", PathType.LogName, queryText);
            m_watcher = new EventLogWatcher(query, null, false);
            m_watcher.EventRecordWritten += OnEventRecordWritten;
            m_watcher.Enabled = true;
            RuntimeStateTrace.Write("GPU TDR watcher enabled provider=nvlddmkm ids=13,14,153");
        }
        catch (Exception ex)
        {
            RuntimeStateTrace.Write($"GPU TDR watcher unavailable: {ex.GetType().Name}: {ex.Message}");
            Dispose();
        }
    }

    public static void Dispose()
    {
        var watcher = m_watcher;
        m_watcher = null;
        if (watcher == null) return;

        try
        {
            watcher.Enabled = false;
            watcher.EventRecordWritten -= OnEventRecordWritten;
            watcher.Dispose();
        }
        catch
        {
            // Diagnostics must never affect shutdown.
        }
    }

    private static void OnEventRecordWritten(object sender, EventRecordWrittenEventArgs e)
    {
        if (e.EventException != null)
        {
            RuntimeStateTrace.Write($"GPU TDR watcher error: {e.EventException.GetType().Name}: {e.EventException.Message}");
            return;
        }

        using EventRecord record = e.EventRecord;
        if (record == null || !GpuTdrEventClassifier.IsRelevantEvent(record.Id)) return;

        string data;
        try
        {
            data = string.Join(" | ", record.Properties
                .Select(p => p.Value?.ToString())
                .Where(v => !string.IsNullOrWhiteSpace(v)));
        }
        catch
        {
            data = string.Empty;
        }

        if (data.Length > 1024)
        {
            data = data[..1024];
        }

        bool recoveryCompleted = GpuTdrEventClassifier.IsRecoveryCompleted(record.Id, data);
        string eventTime = record.TimeCreated.HasValue
            ? record.TimeCreated.Value.ToString("O")
            : "unknown";
        RuntimeStateTrace.Write(
            $"GPU event observed provider={NvidiaProvider} id={record.Id} eventTime={eventTime} recoveryCompleted={recoveryCompleted} data={data}");

        try
        {
            DriverEventObserved?.Invoke(record.Id, data, recoveryCompleted);
        }
        catch (Exception ex)
        {
            RuntimeStateTrace.Write($"GPU event callback failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
