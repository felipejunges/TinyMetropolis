using System;
using System.IO;

namespace TinyMetropolis;

/// <summary>
/// Keeps a second copy of the game from running (two copies would overwrite each other's saves).
/// Holds an exclusive lock on ~/TinyMetropolis/app.lock for the whole run: on Linux .NET maps
/// FileShare.None to an OS lock (flock), which the OS releases when the process ends, even after
/// a crash, so a leftover lock file never blocks the game.
/// </summary>
public static class SingleInstance
{
    private static readonly string LockPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TinyMetropolis", "app.lock");

    // Kept open (never disposed) until the process exits: closing it would release the lock.
    private static FileStream? _lock;

    /// <summary>True when another copy of the game already holds the lock.</summary>
    public static bool AnotherIsRunning { get; private set; }

    /// <summary>Takes the lock. Returns false when another copy of the game is running.</summary>
    public static bool TryAcquire()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LockPath)!);
            _lock = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            AnotherIsRunning = true; // the file is locked by the running copy
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // can't create the lock file at all: don't keep the player out of the game
        }
    }
}
