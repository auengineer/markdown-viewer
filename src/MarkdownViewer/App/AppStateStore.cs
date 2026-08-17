using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarkdownViewer.App;

/// <summary>
/// Loads and saves <see cref="AppState"/>.
///
/// Torn-off windows are separate processes that all write this one file, so every
/// mutation is a read-modify-write under a named mutex. Windows re-read on demand
/// (when the File menu opens) rather than subscribing to change notifications, which
/// keeps cross-process consistency free of any IPC.
/// </summary>
internal static class AppStateStore
{
    private const string MutexName = @"Local\MarkdownViewer.State.v1";
    private const int MaxRecent = 15;

    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);

    public static AppState Load()
    {
        using var guard = Lock();
        return Read();
    }

    /// <summary>Applies <paramref name="mutate"/> to the newest state on disk and saves it.</summary>
    public static void Update(Action<AppState> mutate)
    {
        using var guard = Lock();
        var state = Read();
        mutate(state);
        if (state.Recent.Count > MaxRecent)
        {
            state.Recent.RemoveRange(MaxRecent, state.Recent.Count - MaxRecent);
        }

        Write(state);
    }

    public static void AddRecent(string path) => Update(state => PromoteToFront(state.Recent, path));

    /// <summary>Adds or removes <paramref name="path"/> from favorites; returns the new state.</summary>
    public static bool ToggleFavorite(string path)
    {
        var full = Normalize(path);
        var isFavorite = false;
        Update(state =>
        {
            var removed = state.Favorites.RemoveAll(p => PathsEqual(p, full)) > 0;
            if (!removed)
            {
                state.Favorites.Insert(0, full);
            }

            isFavorite = !removed;
        });
        return isFavorite;
    }

    public static bool IsFavorite(AppState state, string path)
    {
        var full = Normalize(path);
        return state.Favorites.Any(p => PathsEqual(p, full));
    }

    private static void PromoteToFront(List<string> list, string path)
    {
        var full = Normalize(path);
        list.RemoveAll(p => PathsEqual(p, full));
        list.Insert(0, full);
    }

    /// <summary>
    /// Recent and favorite entries are never purged for being missing — a file on a
    /// disconnected network share is unavailable, not gone. Menus grey them out instead.
    /// </summary>
    public static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (ArgumentException)
        {
            return path;
        }
        catch (NotSupportedException)
        {
            return path;
        }
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static AppState Read()
    {
        try
        {
            if (!File.Exists(AppPaths.StateFile))
            {
                return new AppState();
            }

            using var stream = File.OpenRead(AppPaths.StateFile);
            return JsonSerializer.Deserialize(stream, AppStateJson.Default.AppState) ?? new AppState();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt or locked state file must never stop the app from opening a document.
            return new AppState();
        }
    }

    private static void Write(AppState state)
    {
        try
        {
            // Write beside the target then swap, so a crash mid-write cannot truncate
            // the existing state.
            var temp = AppPaths.StateFile + ".tmp";
            using (var stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, state, AppStateJson.Default.AppState);
            }

            File.Move(temp, AppPaths.StateFile, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing a recent-files entry is not worth interrupting the user for.
        }
    }

    private static MutexGuard Lock()
    {
        var mutex = new Mutex(initiallyOwned: false, MutexName);
        try
        {
            mutex.WaitOne(LockTimeout);
        }
        catch (AbandonedMutexException)
        {
            // The previous holder died; ownership has transferred to us.
        }

        return new MutexGuard(mutex);
    }

    private sealed class MutexGuard(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Wait timed out, so we never owned it. Nothing to release.
            }

            mutex.Dispose();
        }
    }
}

/// <summary>Source-generated so startup does not pay for serialization reflection.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppState))]
internal sealed partial class AppStateJson : JsonSerializerContext;
