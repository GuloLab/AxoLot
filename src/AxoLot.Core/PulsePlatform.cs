namespace AxoLot.Core;

/// <summary>Carte d'identité du PC. Un champ absent est null.</summary>
public sealed record SystemFacts(string? Model, string? Processor, int Threads, long Memory, string System, string? Bios);

/// <summary>Ce qu'AxoPulse demande au système. Windows et Linux ont chacun la leur, choisie par le programme.</summary>
/// <param name="UseSqlite">Branche la bibliothèque SQLite du système.</param>
/// <param name="Read">Relevés sans droits particuliers.</param>
/// <param name="Full">Relevés demandant un pilote, ou null si le système donne déjà tout ce qu'il peut.</param>
/// <param name="Power">Réglages d'alimentation, ou null si ni l'audit ni leur réglage n'existent sur ce système.</param>
public sealed record PulsePlatform(string UserData, Action UseSqlite, Func<SystemFacts> Facts,
    Func<CancellationToken, IAsyncEnumerable<SensorFrame>> Read, FullReadings? Full, ProgramWatch? Programs = null, PowerControl? Power = null);

/// <param name="Install">Installe le pilote par le moteur de sécurité.</param>
public sealed record FullReadings(Func<CancellationToken, IAsyncEnumerable<SensorFrame>> Read, Func<bool> DriverInstalled, Func<JournalEntry> Install);
