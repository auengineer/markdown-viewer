using System.ComponentModel;
using System.IO.Pipes;
using System.Text;
using MarkdownViewer.Interop;

namespace MarkdownViewer.App;

/// <summary>
/// Hands file paths from a freshly launched process to a window that is already open.
///
/// One pipe per process, named after its id, so every window can receive directly — a
/// single well-known pipe would pin every future open to whichever window happened to
/// start first, rather than the one the user was last using.
///
/// <see cref="PipeOptions.CurrentUserOnly"/> restricts the pipe's ACL to the account that
/// created it and makes the client verify the server's owner, so another account on the
/// machine cannot drive this channel.
/// </summary>
internal static class InstanceChannel
{
    private const int ConnectTimeoutMilliseconds = 500;

    public static string PipeName(int pid) => $"MarkdownViewer.open.{pid}";

    /// <summary>
    /// Offers <paramref name="paths"/> to each live window, most recently used first.
    /// Returns true once one accepts, in which case the caller should exit without
    /// showing a window of its own.
    /// </summary>
    public static bool TryHandOff(IReadOnlyList<string> paths)
    {
        // Clear out crashed windows first: their markers would otherwise be tried in
        // most-recently-used order and cost a connect timeout each before the real window
        // is reached.
        InstanceRegistry.PruneDead();

        foreach (var pid in InstanceRegistry.OtherInstances())
        {
            if (TrySendTo(pid, paths))
            {
                return true;
            }

            // Nothing answered. Either the window is gone or it is wedged; either way its
            // marker should not keep attracting opens.
            InstanceRegistry.PruneIfDead(pid);
        }

        return false;
    }

    private static bool TrySendTo(int pid, IReadOnlyList<string> paths)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".", PipeName(pid), PipeDirection.Out, PipeOptions.CurrentUserOnly);

            client.Connect(ConnectTimeoutMilliseconds);

            // This process currently holds the foreground right, having just been launched
            // by the shell. Passing it along is what lets the target raise itself, instead
            // of the file opening in a window that stays buried.
            Win32.GrantForegroundTo(pid);

            using var writer = new StreamWriter(client, new UTF8Encoding(false));
            foreach (var path in paths)
            {
                writer.WriteLine(path);
            }

            writer.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException
            or UnauthorizedAccessException or Win32Exception or ObjectDisposedException)
        {
            return false;
        }
    }
}

/// <summary>Listens for paths sent by later launches of the application.</summary>
internal sealed class InstanceServer(ISynchronizeInvoke synchronizer) : IDisposable
{
    private readonly CancellationTokenSource cancellation = new();

    /// <summary>Raised on the UI thread with paths that exist and are safe to open.</summary>
    public event EventHandler<string[]>? OpenRequested;

    public void Start() => _ = ListenAsync(cancellation.Token);

    private async Task ListenAsync(CancellationToken token)
    {
        var name = InstanceChannel.PipeName(Environment.ProcessId);

        while (!token.IsCancellationRequested)
        {
            try
            {
                // A fresh stream per connection: the pipe allows a single instance at a
                // time, which also serialises concurrent launches.
                using var server = new NamedPipeServerStream(
                    name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await server.WaitForConnectionAsync(token).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8);
                var payload = await reader.ReadToEndAsync(token).ConfigureAwait(false);

                var paths = Sanitise(payload);
                if (paths.Length > 0)
                {
                    try
                    {
                        synchronizer.BeginInvoke(
                            new Action(() => OpenRequested?.Invoke(this, paths)), null);
                    }
                    catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
                    {
                        // The window closed between accepting the connection and
                        // marshalling the request. Nothing left to open it.
                        return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A malformed or abandoned connection must not take the listener down.
            }
        }
    }

    /// <summary>
    /// Input arriving over IPC is not trusted to be a sensible command line. Anything
    /// that is not an existing, fully qualified file is dropped silently — a dialog here
    /// would just be a way to make the application nag its own user.
    /// </summary>
    private static string[] Sanitise(string payload) => payload
        .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(IsOpenable)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static bool IsOpenable(string path)
    {
        try
        {
            return Path.IsPathFullyQualified(path) && File.Exists(path);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        cancellation.Cancel();
        cancellation.Dispose();
    }
}
