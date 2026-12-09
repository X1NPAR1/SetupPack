using SetupPack.Core.Abstractions;

namespace SetupPack.Detection;

public sealed record OsInfo(
    string Name,
    int Major,
    string Edition,
    string EditionId,
    string DisplayVersion,
    int Build,
    int Ubr,
    string Architecture,
    bool IsServer,
    bool HasGroupPolicyEditor,
    bool SupportsHyperV)
{
    public string FullBuild => $"{Build}.{Ubr}";

    public bool IsWindows11 => Major == 11;

    /// <summary>
    /// Builds OS info from raw registry values. The registry ProductName still says
    /// "Windows 10" on Windows 11, so the major version comes from the build number (≥ 22000 ⇒ 11).
    /// </summary>
    public static OsInfo FromRaw(string productName, string editionId, string displayVersion, int build, int ubr, string architecture)
    {
        var isServer = productName.Contains("Server", StringComparison.OrdinalIgnoreCase);
        var major = !isServer && build >= 22000 ? 11 : 10;
        var edition = EditionName(editionId);
        var name = isServer ? productName : $"Windows {major} {edition}";
        var pro = editionId.StartsWith("Professional", StringComparison.OrdinalIgnoreCase)
            || editionId.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase)
            || editionId.StartsWith("Education", StringComparison.OrdinalIgnoreCase)
            || editionId.StartsWith("ServerStandard", StringComparison.OrdinalIgnoreCase)
            || editionId.StartsWith("ServerDatacenter", StringComparison.OrdinalIgnoreCase)
            || editionId.StartsWith("IoTEnterprise", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(displayVersion))
        {
            displayVersion = VersionNameFromBuild(build);
        }

        return new OsInfo(name, major, edition, editionId, displayVersion, build, ubr, architecture, isServer, pro, pro);
    }

    public static string EditionName(string editionId) => editionId switch
    {
        "Core" => "Home",
        "CoreN" => "Home N",
        "CoreSingleLanguage" => "Home Single Language",
        "CoreCountrySpecific" => "Home China",
        "Professional" => "Pro",
        "ProfessionalN" => "Pro N",
        "ProfessionalWorkstation" => "Pro for Workstations",
        "ProfessionalEducation" => "Pro Education",
        "Education" => "Education",
        "EducationN" => "Education N",
        "Enterprise" => "Enterprise",
        "EnterpriseN" => "Enterprise N",
        "EnterpriseS" => "Enterprise LTSC",
        "EnterpriseSN" => "Enterprise LTSC N",
        "IoTEnterprise" => "IoT Enterprise",
        "IoTEnterpriseS" => "IoT Enterprise LTSC",
        "Cloud" or "CloudEdition" => "SE",
        _ => editionId,
    };

    public static string VersionNameFromBuild(int build) => build switch
    {
        >= 26200 => "25H2",
        >= 26100 => "24H2",
        >= 22631 => "23H2",
        >= 22621 => "22H2",
        >= 22000 => "21H2",
        >= 19045 => "22H2",
        >= 19044 => "21H2",
        >= 19043 => "21H1",
        >= 19042 => "20H2",
        >= 19041 => "2004",
        _ => "?",
    };

    public static OsInfo Detect(IRegistry registry)
    {
        const string Key = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string S(string n) => registry.Read(Key, n).Value?.ToString() ?? string.Empty;
        var build = NativeVersion.TryGetBuild(out var nativeBuild) ? nativeBuild : int.TryParse(S("CurrentBuild"), out var b) ? b : 0;
        var ubrValue = registry.Read(Key, "UBR").Value;
        var ubr = ubrValue is int u ? u : 0;
        var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
        return FromRaw(S("ProductName"), S("EditionID"), S("DisplayVersion"), build, ubr, arch);
    }
}
