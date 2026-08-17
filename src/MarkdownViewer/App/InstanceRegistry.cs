using System.Diagnostics;

namespace MarkdownViewer.App;

/// <summary>
/// Tracks which windows are open and which was used most recently.
///
/// Each window owns an empty marker file named after its process id; the file's last
/// write time is its last activation. That keeps the whole registry in the filesystem
/// with no locking and no IPC — a launcher just lists a directory and sorts by timestamp
/// to find the window the user was last looking at.
/// </summary>
internal static class InstanceRegistry
{
    /// <summary>Activation is throttled: it fires on every focus change and only ordering matters.</summary>
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(1);

    private static DateTime lastTouch = DateTime.MinValue;

    public static void Register()
    {
        lastTouch = DateTime.UtcNow;
        Write(Environment.ProcessId);
        PruneDead();
    }

    /// <summary>
    /// Deletes markers whose process is no longer running.
    ///
    /// Worth doing up front rather than lazily: a hand-off tries windows in
    /// most-recently-used order and stops at the first that answers, so a marker left by
    /// a crashed window is never reached and never cleaned up. They then accumulate, and
    /// each one ordered ahead of a live window costs a full connect timeout before the
    /// file opens.
    /// </summary>
    public static void PruneDead()
    {
        try
        {
            var live = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName("MarkdownViewer"))
            {
                live.Add(process.Id);
                process.Dispose();
            }

            foreach (var marker in new DirectoryInfo(AppPaths.InstancesDirectory).GetFiles())
            {
                if (int.TryParse(marker.Name, out var pid) && !live.Contains(pid))
                {
                    try
                    {
                        marker.Delete();
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
        }
    }

    public static void Touch()
    {
        var now = DateTime.UtcNow;
        if (now - lastTouch < TouchInterval)
        {
            return;
        }

        lastTouch = now;
        Write(Environment.ProcessId);
    }

    public static void Unregister()
    {
        try
        {
            File.Delete(MarkerFor(Environment.ProcessId));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover marker is harmless: the next launcher finds nothing listening on
            // its pipe and prunes it.
        }
    }

    /// <summary>Process ids of other live windows, most recently activated first.</summary>
    public static IReadOnlyList<int> OtherInstances()
    {
        try
        {
            return new DirectoryInfo(AppPaths.InstancesDirectory)
                .GetFiles()
                .Where(file => int.TryParse(file.Name, out var pid) && pid != Environment.ProcessId)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Select(file => int.Parse(file.Name))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Drops a marker whose process is gone. Process ids get recycled, so the name is
    /// checked too — otherwise an unrelated process inheriting the id would keep a dead
    /// marker alive forever.
    /// </summary>
    public static void PruneIfDead(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.ProcessName.Equals("MarkdownViewer", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // No such process.
        }

        try
        {
            File.Delete(MarkerFor(pid));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Write(int pid)
    {
        try
        {
            var marker = MarkerFor(pid);
            if (File.Exists(marker))
            {
                File.SetLastWriteTimeUtc(marker, DateTime.UtcNow);
            }
            else
            {
                File.Create(marker).Dispose();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing our place in the ordering is not worth interrupting the user for;
            // the worst case is a file opening in a different window than expected.
        }
    }

    private static string MarkerFor(int pid) =>
        Path.Combine(AppPaths.InstancesDirectory, pid.ToString());
}
