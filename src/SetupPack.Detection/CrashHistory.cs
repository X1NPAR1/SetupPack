using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SetupPack.Detection;

public enum CrashKind
{
    /// <summary>Blue screen (bug check) with a stop code.</summary>
    BlueScreen,

    /// <summary>The PC turned off without shutting down: freeze + reset, power cut or a held power button.</summary>
    UnexpectedShutdown,
}

public sealed record StopCodeInfo(string Name, string WhatTr, string WhatEn, string CauseTr, string CauseEn);

public sealed record CrashEvent(DateTime Time, CrashKind Kind, uint Code, string Parameters, string? DumpPath, bool PowerButton)
{
    public string CodeHex => $"0x{Code:X8}";

    public StopCodeInfo Info => Kind == CrashKind.UnexpectedShutdown && Code == 0
        ? CrashHistory.Unexpected(PowerButton)
        : CrashHistory.Describe(Code);
}

/// <summary>
/// When and why the PC crashed: blue screens from the "BugCheck" event (WER-SystemErrorReporting 1001) and minidumps,
/// and unexpected shutdowns from Kernel-Power 41. Each stop code is explained in plain Turkish/English with its usual cause.
/// </summary>
public static partial class CrashHistory
{
    private static readonly Dictionary<uint, StopCodeInfo> Codes = new()
    {
        [0x0A] = new("IRQL_NOT_LESS_OR_EQUAL", "Bir sürücü belleğe yanlış zamanda erişti.", "A driver accessed memory at the wrong time.", "Hatalı/eskimiş sürücü (çoğunlukla ağ, ses veya ekran kartı), bazen RAM.", "Faulty or outdated driver (often network, audio or graphics), sometimes RAM."),
        [0x1A] = new("MEMORY_MANAGEMENT", "Bellek yönetiminde ciddi hata.", "Serious memory management error.", "RAM arızası veya kararsız XMP/hız aşırtma; Windows Bellek Tanılama çalıştırın.", "Faulty RAM or unstable XMP/overclock; run Windows Memory Diagnostic."),
        [0x1E] = new("KMODE_EXCEPTION_NOT_HANDLED", "Çekirdek modunda yakalanmayan hata.", "Unhandled kernel-mode exception.", "Hatalı sürücü veya uyumsuz yazılım (antivirüs, hile koruması).", "Faulty driver or incompatible software (antivirus, anti-cheat)."),
        [0x3B] = new("SYSTEM_SERVICE_EXCEPTION", "Sistem hizmeti çalışırken hata.", "Error while running a system service.", "Ekran kartı sürücüsü, antivirüs veya bozuk sistem dosyaları.", "Graphics driver, antivirus or corrupt system files."),
        [0x50] = new("PAGE_FAULT_IN_NONPAGED_AREA", "Var olmayan belleğe erişildi.", "Access to memory that does not exist.", "RAM, hatalı sürücü veya bozuk disk.", "RAM, a faulty driver or a failing disk."),
        [0x7E] = new("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Sistem iş parçacığında yakalanmayan hata.", "Unhandled system thread exception.", "Sürücü hatası (çoğunlukla ekran kartı).", "Driver bug (often graphics)."),
        [0x7F] = new("UNEXPECTED_KERNEL_MODE_TRAP", "İşlemci beklenmedik bir tuzak yakaladı.", "The CPU raised an unexpected trap.", "Donanım: aşırı ısınma, RAM veya hız aşırtma.", "Hardware: overheating, RAM or overclocking."),
        [0x9F] = new("DRIVER_POWER_STATE_FAILURE", "Bir sürücü uyku/uyanma geçişinde takıldı.", "A driver hung during sleep/wake.", "Ağ/USB/ekran kartı sürücüsü; sürücüleri güncelleyin, hızlı başlatmayı kapatın.", "Network/USB/graphics driver; update drivers, turn off Fast Startup."),
        [0xC2] = new("BAD_POOL_CALLER", "Bir sürücü belleği hatalı kullandı.", "A driver misused memory.", "Hatalı sürücü veya antivirüs.", "Faulty driver or antivirus."),
        [0xD1] = new("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "Bir sürücü geçersiz adrese erişti.", "A driver accessed an invalid address.", "Ağ (Wi-Fi/Ethernet) veya ses sürücüsü sık nedendir.", "Network (Wi-Fi/Ethernet) or audio drivers are common causes."),
        [0xEF] = new("CRITICAL_PROCESS_DIED", "Kritik bir Windows işlemi kapandı.", "A critical Windows process stopped.", "Bozuk sistem dosyaları veya disk; sfc ve DISM onarımı.", "Corrupt system files or disk; repair with sfc and DISM."),
        [0x101] = new("CLOCK_WATCHDOG_TIMEOUT", "Bir işlemci çekirdeği yanıt vermedi.", "A CPU core stopped responding.", "İşlemci hız aşırtma/düşük voltaj, BIOS güncellemesi gerekebilir.", "CPU overclock/undervolt; a BIOS update may be needed."),
        [0x116] = new("VIDEO_TDR_FAILURE", "Ekran kartı sürücüsü yanıt vermedi ve kurtarılamadı.", "The graphics driver stopped responding and could not recover.", "Ekran kartı sürücüsü, aşırı ısınma veya GPU hız aşırtma.", "Graphics driver, overheating or GPU overclock."),
        [0x117] = new("VIDEO_TDR_TIMEOUT_DETECTED", "Ekran kartı zaman aşımına uğradı.", "The graphics card timed out.", "Ekran kartı sürücüsü veya güç kaynağı yetersizliği.", "Graphics driver or insufficient power supply."),
        [0x119] = new("VIDEO_SCHEDULER_INTERNAL_ERROR", "Ekran kartı zamanlayıcısında hata.", "Graphics scheduler error.", "Ekran kartı sürücüsü; temiz kurulum önerilir.", "Graphics driver; a clean install is recommended."),
        [0x124] = new("WHEA_UNCORRECTABLE_ERROR", "Donanım düzeltilemeyen bir hata bildirdi.", "Hardware reported an uncorrectable error.", "Donanım: işlemci/RAM hız aşırtma, aşırı ısınma, güç kaynağı.", "Hardware: CPU/RAM overclock, overheating, power supply."),
        [0x133] = new("DPC_WATCHDOG_VIOLATION", "Bir sürücü çok uzun süre işlemciyi tuttu.", "A driver held the CPU for too long.", "SSD/SATA (storahci) veya ağ sürücüsü; SSD yazılımını güncelleyin.", "SSD/SATA (storahci) or network driver; update SSD firmware."),
        [0x139] = new("KERNEL_SECURITY_CHECK_FAILURE", "Çekirdek veri bütünlüğü bozuldu.", "Kernel data corruption detected.", "Uyumsuz sürücü, RAM veya bozuk sistem dosyaları.", "Incompatible driver, RAM or corrupt system files."),
        [0x13A] = new("KERNEL_MODE_HEAP_CORRUPTION", "Çekirdek bellek yığını bozuldu.", "Kernel heap corruption.", "Ekran kartı veya ses sürücüsü sık nedendir.", "Graphics or audio drivers are common causes."),
        [0x154] = new("UNEXPECTED_STORE_EXCEPTION", "Bellek sıkıştırma deposunda hata.", "Memory store exception.", "Disk (SSD) sağlığı veya RAM.", "Disk (SSD) health or RAM."),
        [0x1E0] = new("HYPERVISOR_ERROR", "Hiper yönetici hatası.", "Hypervisor error.", "Sanallaştırma (Hyper-V, VBS) ve işlemci hız aşırtma.", "Virtualisation (Hyper-V, VBS) and CPU overclock."),
        [0xC000021A] = new("STATUS_SYSTEM_PROCESS_TERMINATED", "Oturum açma süreci beklenmedik şekilde kapandı.", "The logon process ended unexpectedly.", "Bozuk sistem dosyaları veya hatalı güncelleme; sfc/DISM.", "Corrupt system files or a bad update; sfc/DISM."),
    };

    public static StopCodeInfo Describe(uint code) => Codes.TryGetValue(code, out var i)
        ? i
        : new StopCodeInfo($"0x{code:X}", "Bilinmeyen durdurma kodu.", "Unknown stop code.", "Kod için Microsoft'un hata denetimi listesine bakın; sürücüleri güncelleyin.", "Look the code up in Microsoft's bug check list; update drivers.");

    public static StopCodeInfo Unexpected(bool powerButton) => powerButton
        ? new("Kernel-Power 41", "Bilgisayar güç tuşuna basılı tutularak kapatıldı.", "The PC was turned off by holding the power button.", "Donma sonrası zorla kapatma; tekrarlıyorsa sıcaklık ve sürücüleri kontrol edin.", "Forced off after a freeze; if it repeats, check temperatures and drivers.")
        : new("Kernel-Power 41", "Bilgisayar kapanmadan kapandı ya da yeniden başladı (mavi ekran yok).", "The PC lost power or restarted without shutting down (no blue screen).", "Elektrik kesintisi, güç kaynağı (PSU), aşırı ısınma veya donma sonrası reset.", "Power cut, power supply (PSU), overheating or a reset after a freeze.");

    /// <summary>All crashes in the last <paramref name="days"/> days, newest first.</summary>
    public static List<CrashEvent> Read(int days = 365)
    {
        var since = DateTime.Now.AddDays(-days);
        var list = new List<CrashEvent>();
        list.AddRange(Query("*[System[Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] and (EventID=1001)]]", since, e =>
        {
            var text = e.Properties.Count > 0 ? e.Properties[0].Value?.ToString() ?? string.Empty : string.Empty;
            return ParseBugCheck(text) is { } bc ? new CrashEvent(e.TimeCreated ?? DateTime.MinValue, CrashKind.BlueScreen, bc.Code, bc.Params, DumpFrom(e), false) : null;
        }));
        list.AddRange(Query("*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41)]]", since, e =>
        {
            var code = e.Properties.Count > 0 ? Convert.ToUInt32(e.Properties[0].Value, CultureInfo.InvariantCulture) : 0u;
            var button = e.Properties.Count > 6 && Convert.ToUInt64(e.Properties[6].Value, CultureInfo.InvariantCulture) != 0;
            return new CrashEvent(e.TimeCreated ?? DateTime.MinValue, CrashKind.UnexpectedShutdown, code, string.Empty, null, button);
        }));

        // a blue screen also logs Kernel-Power 41 with the same stop code at the next boot: keep only the blue screen
        var bsods = list.Where(c => c.Kind == CrashKind.BlueScreen).ToList();
        list.RemoveAll(c => c.Kind == CrashKind.UnexpectedShutdown && c.Code != 0 && bsods.Any(b => b.Code == c.Code && Math.Abs((b.Time - c.Time).TotalMinutes) < 30));
        return list.OrderByDescending(c => c.Time).ToList();
    }

    /// <summary>"The bugcheck was: 0x0000001a (0x..., 0x..., 0x..., 0x...)" (text is the same in every Windows language).</summary>
    public static (uint Code, string Params)? ParseBugCheck(string text)
    {
        var m = BugCheckRegex().Match(text);
        return m.Success ? (Convert.ToUInt32(m.Groups[1].Value, 16), m.Groups[2].Value) : null;
    }

    private static string? DumpFrom(EventRecord e) =>
        e.Properties.Count > 1 && e.Properties[1].Value?.ToString() is { Length: > 0 } p && File.Exists(p) ? p : null;

    private static IEnumerable<CrashEvent> Query(string xpath, DateTime since, Func<EventRecord, CrashEvent?> map)
    {
        var result = new List<CrashEvent>();
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true });
            for (var e = reader.ReadEvent(); e is not null; e = reader.ReadEvent())
            {
                using (e)
                {
                    if (e.TimeCreated < since)
                    {
                        break;
                    }

                    if (map(e) is { } c)
                    {
                        result.Add(c);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or InvalidCastException or FormatException or OverflowException)
        {
        }

        return result;
    }

    [GeneratedRegex(@"0x([0-9a-fA-F]{8})\s*\(([^)]*)\)")]
    private static partial Regex BugCheckRegex();
}
