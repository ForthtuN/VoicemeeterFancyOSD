using AtgDev.Utils.ProcessExtensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace VoicemeeterOsdProgram;

public static class AppLifeManager
{
    private static Dispatcher m_dispatcher;
    private static Channel<string[]> m_argsChannel = Channel.CreateUnbounded<string[]>(new() {
        SingleReader = true,
        SingleWriter = true
    });

    public static string[] appArgs = Array.Empty<string>();

    public static void Start(string[] args, Action action)
    {
        // Acquire and release on the same long-lived STA thread that runs WPF.
        using var mutex = new Mutex(false, Program.UniqueName);
        if (!Helpers.SingleInstanceGate.TryAcquire(mutex))
        {
            if (args.Length == 0) args = [ArgsHandler.Args.OpenSettings];
            SendArgsToFirstInstance(args);
            Environment.Exit(0);
            return;
        }
        try
        {
            appArgs = args;
            m_dispatcher = Dispatcher.CurrentDispatcher;
            action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    public static void CloseDuplicates()
    {
        foreach (var executable in new[] { "VoicemeeterFancyOsd.exe", "VoicemeeterFancyOsdHost.exe" })
        {
            var expected = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, executable));
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
            {
                using (p)
                {
                    if (p.Id == Environment.ProcessId) continue;
                    try
                    {
                        // Never send WM_CLOSE to a same-named process in another installation.
                        var actual = p.MainModule?.FileName;
                        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) continue;
                        p.RequestKill();
                        p.WaitForExit(1000);
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            }
        }
    }

    public static void StartArgsPipeServer()
    {
        _ = ProcessArgsLoop();
        _ = PipeServerLoop();
    }

    private static async Task ProcessArgsLoop()
    {
        await foreach (var a in m_argsChannel.Reader.ReadAllAsync())
        {
            await m_dispatcher.Invoke(async () => await ArgsHandler.HandleAsync(a));
        }
    }

    private static void SendArgsToFirstInstance(string[] args)
    {
        if (args.Length == 0) return;

        using NamedPipeClientStream client = new(".", Program.UniqueName, PipeDirection.Out); // "." is for Local Computer
        try
        {
            client.Connect(1000);
            using StreamWriter writer = new(client);
            foreach (var arg in args)
            {
                writer.WriteLine(arg);
            }
        }
        catch { }
    }

    private static async Task PipeServerLoop(CancellationToken ct = default)
    {
        await using NamedPipeServerStream server = new(Program.UniqueName, PipeDirection.In,
            1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        while (!ct.IsCancellationRequested)
        {
            try { await server.WaitForConnectionAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }

            try
            {
                // A connected client must finish sending promptly; do not time out idle listening.
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                using StreamReader reader = new(server, leaveOpen: true);
                List<string> args = new();
                string arg;
                while (!string.IsNullOrEmpty(arg = await reader.ReadLineAsync(timeout.Token)))
                {
                    args.Add(arg);
                }
                m_argsChannel.Writer.TryWrite([..args]);
            }
            catch { }
            finally { server.Disconnect(); }
        }
    }
}
