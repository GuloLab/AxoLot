namespace AxoLot.Core;

/// <summary>Ce qu'un programme occupe, tous ses processus réunis.</summary>
/// <param name="Name">Nom donné par le fichier, sinon celui du processus.</param>
/// <param name="Processor">Part de tout le processeur, en pour cent.</param>
/// <param name="Memory">Octets de mémoire que le programme ne partage avec aucun autre.</param>
/// <param name="Transfer">Octets lus et écrits par seconde, disque et réseau confondus : Windows ne les sépare pas ici.</param>
public sealed record ProgramLoad(string Name, string Process, int Count, double Processor, long Memory, double Transfer);

/// <param name="Read">Lecture seule, sans droits admin. Null à la première lecture : une activité se mesure entre deux.</param>
/// <param name="Manager">Outil du système pour fermer un programme. AxoLot ne le fait pas lui-même.</param>
public sealed record ProgramWatch(Func<IReadOnlyList<ProgramLoad>?> Read, string Manager);
