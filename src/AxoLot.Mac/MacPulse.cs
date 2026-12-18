using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AxoLot.Core;
using SQLitePCL;

namespace AxoLot.Mac;

/// <summary>AxoPulse sous macOS : interfaces publiques du noyau et registre IOKit, sans mot de passe ni extension du système.</summary>
public static class MacPulse
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private static readonly Lazy<bool> Sqlite = new(() =>
    {
        // SQLite fourni et mis à jour par macOS.
        NativeLibrary.SetDllImportResolver(typeof(SQLite3Provider_sqlite3).Assembly, (name, _, _) => name == "sqlite3" ? NativeLibrary.Load("/usr/lib/libsqlite3.dylib") : 0);
        raw.SetProvider(new SQLite3Provider_sqlite3());
        return true;
    });

    /// <summary>~/Library/Application Support/AxoLot</summary>
    internal static string UserData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "AxoLot");

    public static PulsePlatform Platform { get; } = new(UserData, UseSqlite, MacSensors.Facts, ReadAsync, Full: null);

    internal static void UseSqlite() => _ = Sqlite.Value;

    private static async IAsyncEnumerable<SensorFrame> ReadAsync([EnumeratorCancellation] CancellationToken cancel)
    {
        var sensors = new MacSensors();
        using var timer = new PeriodicTimer(Interval);
        do yield return await Task.Run(sensors.Read, CancellationToken.None);
        while (await timer.WaitForNextTickAsync(cancel));
    }
}
