using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AxoLot.Core;
using SQLitePCL;

namespace AxoLot.Linux;

/// <summary>AxoPulse sous Linux : tout se lit dans /proc et /sys, sans pilote ni droits root.</summary>
public static class LinuxPulse
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private static readonly Lazy<bool> Sqlite = new(() =>
    {
        // SQLite fourni et mis à jour par la distribution. Son nom sans version n'existe qu'avec les paquets de développement.
        NativeLibrary.SetDllImportResolver(typeof(SQLite3Provider_sqlite3).Assembly, (name, _, _) => name == "sqlite3" ? NativeLibrary.Load("libsqlite3.so.0") : 0);
        raw.SetProvider(new SQLite3Provider_sqlite3());
        return true;
    });

    /// <summary>~/.local/share/AxoLot, ou le dossier choisi par XDG_DATA_HOME.</summary>
    internal static string UserData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "AxoLot");

    public static PulsePlatform Platform { get; } = new(UserData, UseSqlite, () => new LinuxSensors().Facts(), ReadAsync, Full: null);

    internal static void UseSqlite() => _ = Sqlite.Value;

    internal static async IAsyncEnumerable<SensorFrame> ReadAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        var sensors = new LinuxSensors();
        using var timer = new PeriodicTimer(Interval);
        do yield return await Task.Run(sensors.Read, CancellationToken.None);
        while (await timer.WaitForNextTickAsync(cancel));
    }
}
