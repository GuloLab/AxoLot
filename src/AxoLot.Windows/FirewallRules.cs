using AxoLot.Core;

namespace AxoLot.Windows;

public enum FirewallIssue { Open, Unsigned, Missing, None }

/// <param name="Public">Vaut aussi sur un réseau public : gare, hôtel, café.</param>
public sealed record FirewallRule(string Name, string? Program, string Ports, bool Public, FirewallIssue Issue);

/// <summary>Programmes que le pare-feu de Windows laisse recevoir des connexions. Lecture seule : AxoLot ne touche jamais au pare-feu.</summary>
public static class FirewallRules
{
    public const string Source = "https://learn.microsoft.com/windows/win32/api/netfw/nn-netfw-inetfwpolicy2";

    private const int Inbound = 1, Allow = 1, PublicNetwork = 4, Tcp = 6, Udp = 17;

    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + '\\';

    public static List<FirewallRule> Read() => ToolHandler.Manage(() =>
    {
        using var policy = ComObject.Create("HNetCfg.FwPolicy2");
        var found = new List<FirewallRule>();
        foreach (var rule in policy.Child("Rules").Items())
        {
            if (rule["Enabled"] is not true || rule["Direction"] is not Inbound || rule["Action"] is not Allow) continue;
            // Le groupe des règles livrées avec Windows ou le Store est une référence à un fichier.
            string? group = rule["Grouping"] as string, service = rule["serviceName"] as string, file = rule["ApplicationName"] as string;
            if (group?.StartsWith('@') == true || !string.IsNullOrEmpty(service) || string.Equals(file, "System", StringComparison.OrdinalIgnoreCase)) continue;
            // Sans programme mais avec un propriétaire : limitée par Windows à une application du Store, déjà isolée.
            if (string.IsNullOrEmpty(file) && !string.IsNullOrEmpty(rule["LocalUserOwner"] as string)) continue;
            var program = string.IsNullOrEmpty(file) ? null : Environment.ExpandEnvironmentVariables(file);
            if (program?.StartsWith(Windows, StringComparison.OrdinalIgnoreCase) == true) continue;
            string ports = rule["Protocol"] is Tcp or Udp ? rule["LocalPorts"] as string ?? "*" : "*", remote = rule["RemoteAddresses"] as string ?? "*";
            found.Add(new((string)rule["Name"]!, program, ports == "*" ? "" : ports, ((int)rule["Profiles"]! & PublicNetwork) != 0, Judge(program, ports, remote)));
        }
        // TCP et UDP font deux règles de même nom, et certains programmes en laissent une par ancienne version : une seule ligne suffit.
        return found.GroupBy(r => (r.Name, r.Issue == FirewallIssue.Missing ? null : r.Program, r.Public, r.Issue))
            .Select(g => g.First() with { Ports = string.Join(", ", g.Select(r => r.Ports).Where(p => p.Length > 0).Distinct()) })
            .OrderBy(r => r.Issue).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    internal static FirewallIssue Judge(string? program, string ports, string remote)
    {
        if (program is null) return ports == "*" && remote == "*" ? FirewallIssue.Open : FirewallIssue.None;
        if (RegistryOrphans.IsGone(program)) return FirewallIssue.Missing;
        return File.Exists(program) && Signature.Check(program) is SignatureState.Missing or SignatureState.Invalid ? FirewallIssue.Unsigned : FirewallIssue.None;
    }
}
