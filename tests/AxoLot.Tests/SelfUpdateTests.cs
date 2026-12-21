using System.Net;
using AxoLot.Core;
using AxoLot.Windows;
using Xunit;

namespace AxoLot.Tests;

/// <summary>Mise à jour d'AxoLot, sans réseau : réponses factices de GitHub.</summary>
public sealed class SelfUpdateTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private readonly string _root = Directory.CreateTempSubdirectory("axolot").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    private sealed class Fake(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Calls++;
            return Task.FromResult(answer());
        }
    }

    private static Fake Answer(string body) => new(() => new(HttpStatusCode.OK) { Content = new StringContent(body) });

    [Fact]
    public async Task Nothing_is_asked_until_the_user_turns_it_on_then_once_a_day()
    {
        var check = new UpdateCheck(Path.Combine(_root, "neuf"));
        var github = Answer("""[{"tag_name":"windows-1.11.0"}]""");
        Assert.Null(await check.AtOpeningAsync("1.10.0", Monday, github));
        Assert.Equal((false, 0), (check.On, github.Calls));

        check.On = true;
        Assert.Equal("1.11.0", await check.AtOpeningAsync("1.10.0", Monday, github));
        Assert.Equal("1.11.0", await check.AtOpeningAsync("1.10.0", Monday, github)); // le bandeau revient, sans nouvelle demande
        Assert.Null(await check.AtOpeningAsync("1.11.0", Monday, github)); // mise à jour faite entre-temps
        Assert.Equal(1, github.Calls);
        Assert.Equal("1.11.0", await check.AtOpeningAsync("1.10.0", Monday.AddDays(1), github));
        Assert.Equal(2, github.Calls);

        check.On = true; // déjà active : la date est gardée
        Assert.Equal("1.11.0", await check.AtOpeningAsync("1.10.0", Monday.AddDays(1), github));
        Assert.Equal(2, github.Calls);
    }

    [Fact]
    public async Task Without_connection_nothing_shows_and_turning_it_off_meanwhile_holds()
    {
        var check = new UpdateCheck(_root) { On = true };
        var down = new Fake(() => throw new HttpRequestException("x"));
        Assert.Null(await check.AtOpeningAsync("1.10.0", Monday, down));
        Assert.Null(await check.AtOpeningAsync("1.10.0", Monday, down));
        Assert.Equal(2, down.Calls); // nouvel essai à chaque ouverture

        var off = new Fake(() => { check.On = false; return new(HttpStatusCode.OK) { Content = new StringContent("""[{"tag_name":"windows-9.0.0"}]""") }; });
        Assert.Null(await check.AtOpeningAsync("1.10.0", Monday, off));
        Assert.False(check.On);
    }

    private static string Published(string name = "AxoLot-1.11.0-installation.exe", string size = "3", string digest = "sha256:" + Abc) =>
        $$"""[{"tag_name":"linux-1.11.0","assets":[]},{"tag_name":"windows-1.11.0","assets":[{"name":"{{name}}","size":{{size}},"digest":"{{digest}}","browser_download_url":"https://exemple.invalid/x.exe"}]}]""";

    private const string Abc = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"; // empreinte de « abc »

    [Fact]
    public void The_address_is_never_taken_from_the_answer()
    {
        var installer = Releases.InstallerOf(Published(), "1.11.0", "AxoLot-1.11.0-installation.exe")!;
        Assert.Equal(new("https://github.com/GuloLab/AxoLot/releases/download/windows-1.11.0/AxoLot-1.11.0-installation.exe", 3, Abc), installer);
        foreach (var (json, version) in new[]
        {
            (Published(), "1.12.0"), (Published(), "1.11.0/../x"), (Published(name: "autre.exe"), "1.11.0"), (Published(size: "0"), "1.11.0"),
            (Published(size: "99999999999"), "1.11.0"), (Published(digest: ""), "1.11.0"), (Published(digest: "md5:00"), "1.11.0"),
        })
            Assert.Null(Releases.InstallerOf(json, version, $"AxoLot-{version}-installation.exe"));
    }

    [Theory]
    [InlineData("abc", true)]
    [InlineData("abd", false)]
    [InlineData("ab", false)]
    [InlineData("abcd", false)]
    public async Task Only_the_published_file_is_accepted(string received, bool accepted)
    {
        var installer = new Installer("https://github.com/x", 3, Abc);
        var percents = new List<int>();
        using var target = new MemoryStream();
        async Task Get()
        {
            await Releases.DownloadAsync(installer, target, percents.Add, Answer(received));
            target.Position = 0;
            Releases.Check(installer, target);
        }
        if (accepted) await Get();
        else await Assert.ThrowsAsync<SafetyException>(Get);
        Assert.True(target.Length <= 3 && (!accepted || percents[^1] == 100));
    }

    [Fact]
    public void A_used_installer_is_removed_unless_it_still_runs()
    {
        var file = Path.Combine(Directory.CreateDirectory(SelfUpdate.Folder(_root)).FullName, "AxoLot-installation.exe");
        File.WriteAllText(file, "");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) SelfUpdate.CleanUp(_root);
        Assert.True(File.Exists(file));
        SelfUpdate.CleanUp(_root);
        SelfUpdate.CleanUp(_root);
        Assert.False(Directory.Exists(SelfUpdate.Folder(_root)));
    }

    [Fact]
    public void Only_a_newer_version_of_an_installed_AxoLot_is_accepted()
    {
        string? installed = "1.10.0";
        var handler = new SelfUpdateHandler(_root, () => installed);
        ActionRequest To(string version, string? argument = null) => new(ActionKind.UpdateAxoLot, version, argument, "", Risk.Medium, "");
        Assert.Equal("1.10.0", handler.Capture(To("1.11.0")).Before);
        foreach (var request in new[] { To("1.10.0"), To("1.9.0"), To("1.11"), To(@"..\x"), To("1.11.0", "/x") }) Assert.Throws<SafetyException>(() => handler.Capture(request));

        // À la réouverture, l'historique conclut d'après la version en place.
        var entry = new JournalEntry("a", "s", default, To("1.11.0"), Reversibility.None, "1.10.0", null, 0, ActionState.Prepared, null);
        foreach (var (version, state) in new[] { ("1.10.0", ActualState.Before), ("1.11.0", ActualState.After), ("1.12.0", ActualState.After), ("1.9.0", ActualState.Unknown), (null, ActualState.Unknown) })
        {
            installed = version;
            Assert.Equal(state, handler.Inspect(entry));
        }
        Assert.Throws<SafetyException>(() => handler.Capture(To("1.11.0"))); // version portable
    }
}
