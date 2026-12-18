/*
 * AxoLotAdmin : seul programme que Windows lance avec les droits admin pour AxoLot.
 *
 * .NET charge une bibliothèque nommée par certaines variables d'environnement (CORECLR_PROFILER,
 * DOTNET_GCPath...) avant la première ligne d'AxoLot. Ce lanceur n'est pas du .NET : il construit
 * un environnement neuf, dont chaque valeur vient de Windows, puis lance le processus admin d'AxoLot.
 * Rien de l'environnement de l'utilisateur n'est transmis.
 *
 * Appel : AxoLotAdmin.exe <AxoLot|AxoCare|AxoPulse> <--elevated|--sensors> <canal> <pid> <sid> <fr|en>
 * Code de sortie : numéro du processus lancé, ou une valeur négative en cas de refus.
 */
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shlobj.h>
#include <wchar.h>

enum { REFUSED = -1, FAILED = -2 };

static const wchar_t *const Apps[] = { L"AxoLot", L"AxoCare", L"AxoPulse" };

/* Lettres, chiffres et tiret : ni espace, ni guillemet, donc rien qui change le découpage des arguments. */
static int Plain(const wchar_t *text, size_t max)
{
    size_t n = wcslen(text);
    if (n == 0 || n > max) return 0;
    for (size_t i = 0; i < n; i++)
        if (!((text[i] >= L'a' && text[i] <= L'z') || (text[i] >= L'A' && text[i] <= L'Z') || (text[i] >= L'0' && text[i] <= L'9') || text[i] == L'-'))
            return 0;
    return 1;
}

static int Append(wchar_t *block, size_t size, size_t *used, const wchar_t *name, const wchar_t *value)
{
    size_t need = wcslen(name) + 1 + wcslen(value) + 1;
    if (*used + need + 1 > size) return 0;
    swprintf(block + *used, size - *used, L"%s=%s", name, value);
    *used += need;
    return 1;
}

static int Known(wchar_t *block, size_t size, size_t *used, const wchar_t *name, REFKNOWNFOLDERID id)
{
    PWSTR path = NULL;
    int ok = SUCCEEDED(SHGetKnownFolderPath(id, KF_FLAG_DONT_VERIFY, NULL, &path)) && Append(block, size, used, name, path);
    CoTaskMemFree(path);
    return ok;
}

int wmain(int argc, wchar_t **argv)
{
    /* Bibliothèques chargées plus tard : seulement depuis System32, jamais depuis le dossier courant ou PATH. */
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    SetDllDirectoryW(L"");

    if (argc != 7) return REFUSED;
    int app = -1;
    for (int i = 0; i < 3; i++)
        if (wcscmp(argv[1], Apps[i]) == 0) app = i;
    if (app < 0 || (wcscmp(argv[2], L"--elevated") != 0 && wcscmp(argv[2], L"--sensors") != 0)
        || !Plain(argv[3], 32) || !Plain(argv[4], 10) || !Plain(argv[5], 184)
        || (wcscmp(argv[6], L"fr") != 0 && wcscmp(argv[6], L"en") != 0))
        return REFUSED;

    /* L'application est à côté du lanceur, sous un nom de la liste. */
    wchar_t exe[MAX_PATH];
    DWORD length = GetModuleFileNameW(NULL, exe, MAX_PATH);
    if (length == 0 || length >= MAX_PATH) return FAILED;
    wchar_t *slash = wcsrchr(exe, L'\\');
    if (slash == NULL || swprintf(slash + 1, MAX_PATH - (slash + 1 - exe), L"%s.exe", Apps[app]) < 0) return FAILED;

    wchar_t windows[MAX_PATH], system[MAX_PATH], value[4 * MAX_PATH];
    UINT w = GetWindowsDirectoryW(windows, MAX_PATH), s = GetSystemDirectoryW(system, MAX_PATH);
    if (w == 0 || w >= MAX_PATH || s == 0 || s >= MAX_PATH) return FAILED;

    /* Environnement neuf, trié par nom comme Windows le demande. */
    static wchar_t block[16384];
    size_t used = 0;
    SYSTEM_INFO info;
    GetNativeSystemInfo(&info);
    wchar_t processors[16];
    swprintf(processors, 16, L"%lu", info.dwNumberOfProcessors);
    swprintf(value, 4 * MAX_PATH, L"%s\\cmd.exe", system);
    int ok = Known(block, 16384, &used, L"ALLUSERSPROFILE", &FOLDERID_ProgramData)
        && Known(block, 16384, &used, L"CommonProgramFiles", &FOLDERID_ProgramFilesCommon)
        && Append(block, 16384, &used, L"ComSpec", value)
        && Append(block, 16384, &used, L"NUMBER_OF_PROCESSORS", processors)
        && Append(block, 16384, &used, L"OS", L"Windows_NT");
    swprintf(value, 4 * MAX_PATH, L"%s;%s;%s\\Wbem;%s\\WindowsPowerShell\\v1.0", system, windows, system, system);
    ok = ok && Append(block, 16384, &used, L"Path", value)
        && Append(block, 16384, &used, L"PATHEXT", L".COM;.EXE;.BAT;.CMD")
        && Append(block, 16384, &used, L"PROCESSOR_ARCHITECTURE", info.wProcessorArchitecture == PROCESSOR_ARCHITECTURE_ARM64 ? L"ARM64" : L"AMD64")
        && Known(block, 16384, &used, L"ProgramData", &FOLDERID_ProgramData)
        && Known(block, 16384, &used, L"ProgramFiles", &FOLDERID_ProgramFiles)
        && Known(block, 16384, &used, L"ProgramFiles(x86)", &FOLDERID_ProgramFilesX86);
    wchar_t drive[3] = { windows[0], L':', 0 };
    ok = ok && Append(block, 16384, &used, L"SystemDrive", drive)
        && Append(block, 16384, &used, L"SystemRoot", windows)
        && Append(block, 16384, &used, L"windir", windows);
    if (!ok) return FAILED;
    block[used] = 0; /* fin du bloc : deux zéros de suite */

    /* Ligne de commande : chemin entre guillemets, puis les arguments déjà contrôlés, sans le nom d'application. */
    static wchar_t line[2 * MAX_PATH + 512];
    if (swprintf(line, sizeof line / sizeof line[0], L"\"%s\" %s %s %s %s %s", exe, argv[2], argv[3], argv[4], argv[5], argv[6]) < 0) return FAILED;

    STARTUPINFOW startup = { sizeof startup };
    PROCESS_INFORMATION process;
    if (!CreateProcessW(exe, line, NULL, NULL, FALSE, CREATE_UNICODE_ENVIRONMENT | CREATE_NO_WINDOW, block, system, &startup, &process))
        return FAILED;
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return (int)process.dwProcessId;
}
