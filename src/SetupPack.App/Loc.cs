using System.ComponentModel;
using SetupPack.Core.Models;

namespace SetupPack.App;

/// <summary>Tiny TR/EN string table. XAML binds with {Binding [Key], Source={x:Static app:Loc.I}}.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();

    private static readonly Dictionary<string, (string Tr, string En)> S = new()
    {
        ["Nav.Dashboard"] = ("Gösterge Paneli", "Dashboard"),
        ["Nav.System"] = ("Sistem Bilgisi", "System Info"),
        ["Nav.Apps"] = ("Eksikler & Uygulamalar", "Missing & Apps"),
        ["Nav.Drivers"] = ("Sürücüler", "Drivers"),
        ["Drv.Gpu"] = ("Ekran kartı sürücüsü", "Graphics driver"),
        ["Drv.Devices"] = ("Aygıt durumu", "Device status"),
        ["Drv.Updates"] = ("Windows Update sürücü güncellemeleri", "Windows Update driver updates"),
        ["Drv.UpdatesDesc"] = ("Microsoft tarafından imzalanmış (WHQL) resmi sürücüler. Üçüncü taraf sürücü paketi kullanılmaz.", "Official Microsoft-signed (WHQL) drivers. No third-party driver packs."),
        ["Drv.Scan"] = ("Yeniden tara", "Rescan"),
        ["Drv.Install"] = ("Seçili sürücüleri kur", "Install selected drivers"),
        ["Drv.Version"] = ("Sürücü", "Driver"),
        ["Apps.Location"] = ("Kurulum konumu", "Install location"),
        ["Apps.Change"] = ("Değiştir…", "Change…"),
        ["Apps.Default"] = ("Varsayılan", "Default"),
        ["Apps.LocationNote"] = ("Her uygulama bu klasörde kendi alt klasörüne kurulur. Runtime'lar ve Store uygulamaları sistem diskine kurulur.", "Each app goes into its own sub-folder here. Runtimes and Store apps always install to the system drive."),
        ["Apps.Popular"] = ("Popüler uygulamalar", "Popular apps"),
        ["Apps.SelectAll"] = ("Tümünü seç", "Select all"),
        ["Apps.Clear"] = ("Temizle", "Clear"),
        ["Apps.Download"] = ("İndirme", "Download"),
        ["Apps.Disk"] = ("Gerekli alan", "Disk space needed"),
        ["Apps.Free"] = ("Sistem diski boş", "System drive free"),
        ["Apps.NoSpace"] = ("⚠ Sistem diskinde yeterli boş alan yok!", "⚠ Not enough free space on the system drive!"),
        ["Nav.Optimize"] = ("Optimizasyon", "Optimization"),
        ["Nav.Performance"] = ("Performans & FPS", "Performance & FPS"),
        ["Nav.Backup"] = ("Yedekler & Geri Al", "Backups & Undo"),
        ["Nav.Results"] = ("Sonuç Raporu", "Results"),
        ["Nav.Settings"] = ("Ayarlar", "Settings"),
        ["Tagline"] = ("Kur · Hazırla · Hızlandır", "Install · Prepare · Boost"),
        ["Dash.Title"] = ("Bilgisayarınız hazır mı?", "Is your PC ready?"),
        ["Dash.Health"] = ("Sistem sağlığı", "System health"),
        ["Dash.Missing"] = ("Eksik bileşen", "Missing components"),
        ["Dash.Tweaks"] = ("Önerilen ayar", "Recommended tweaks"),
        ["Dash.Warnings"] = ("Uyarılar", "Warnings"),
        ["Dash.OneClick"] = ("Tek Tıkla Hazırla", "One-Click Setup"),
        ["Dash.OneClickDesc"] = ("Geri yükleme noktası alır, eksik runtime'ları kurar, seçili profili uygular ve sonuç raporu oluşturur.", "Creates a restore point, installs missing runtimes, applies the selected profile and builds a report."),
        ["Dash.NoWarnings"] = ("Sorun bulunamadı. 👍", "No issues found. 👍"),
        ["Dash.LastSession"] = ("Son oyun oturumu", "Last game session"),
        ["Dash.NoSession"] = ("Henüz oyun oturumu yok. İzleme açıkken bir oyun başlatın.", "No game sessions yet. Start a game while monitoring is on."),
        ["Sys.Os"] = ("İşletim sistemi", "Operating system"),
        ["Sys.Cpu"] = ("İşlemci", "Processor"),
        ["Sys.Gpu"] = ("Ekran kartı", "Graphics"),
        ["Sys.Ram"] = ("Bellek", "Memory"),
        ["Sys.Disks"] = ("Diskler", "Disks"),
        ["Sys.Displays"] = ("Monitörler", "Displays"),
        ["Sys.Board"] = ("Anakart / BIOS", "Motherboard / BIOS"),
        ["Sys.State"] = ("Mevcut durum", "Current state"),
        ["Sys.Export"] = ("Raporu dışa aktar", "Export report"),
        ["Apps.Missing"] = ("Eksik bileşenler", "Missing components"),
        ["Apps.MissingDesc"] = ("Oyun ve programların çalışması için gereken runtime'lar. Eksik olanlar otomatik seçildi.", "Runtimes games and apps need. Missing ones are pre-selected."),
        ["Apps.Bundles"] = ("Hazır paketler", "Bundles"),
        ["Apps.Catalog"] = ("Uygulama kataloğu", "App catalog"),
        ["Apps.Search"] = ("Ara…", "Search…"),
        ["Apps.Install"] = ("Seçilenleri Kur", "Install selected"),
        ["Apps.Selected"] = ("seçili", "selected"),
        ["Apps.Installed"] = ("Kurulu", "Installed"),
        ["Apps.Missing1"] = ("Eksik", "Missing"),
        ["Opt.Profiles"] = ("Profil seçin", "Choose a profile"),
        ["Opt.Tweaks"] = ("Ayarlar", "Tweaks"),
        ["Opt.Expert"] = ("Uzman modu (yüksek riskli ayarlar)", "Expert mode (high-risk tweaks)"),
        ["Opt.Preview"] = ("Önizle", "Preview"),
        ["Opt.Apply"] = ("Uygula", "Apply"),
        ["Opt.PreviewTitle"] = ("Değişecek ayarlar", "Changes to be made"),
        ["Opt.Current"] = ("Mevcut", "Current"),
        ["Opt.New"] = ("Yeni", "New"),
        ["Opt.Applied"] = ("Zaten uygulanmış", "Already applied"),
        ["Opt.Incompatible"] = ("Uyumsuz", "Incompatible"),
        ["Perf.Monitor"] = ("Arka plan FPS izleme", "Background FPS monitoring"),
        ["Perf.MonitorDesc"] = ("PresentMon (Intel, ETW) ile çalışır: oyuna enjeksiyon yok, anti-cheat güvenli. Tüm veriler yereldir.", "Runs on PresentMon (Intel, ETW): no injection, anti-cheat safe. All data stays local."),
        ["Perf.Start"] = ("İzlemeyi başlat", "Start monitoring"),
        ["Perf.Stop"] = ("İzlemeyi durdur", "Stop monitoring"),
        ["Perf.Sessions"] = ("Oturumlar", "Sessions"),
        ["Perf.Findings"] = ("FPS'i düşüren nedenler", "What lowers your FPS"),
        ["Perf.Avg"] = ("Ortalama", "Average"),
        ["Perf.Low1"] = ("%1 low", "1% low"),
        ["Perf.Low01"] = ("%0.1 low", "0.1% low"),
        ["Perf.Stutters"] = ("Takılma", "Stutters"),
        ["Bak.Restore"] = ("Geri yükleme noktaları", "Restore points"),
        ["Bak.Create"] = ("Geri yükleme noktası oluştur", "Create restore point"),
        ["Bak.Journal"] = ("Değişiklik geçmişi", "Change history"),
        ["Bak.RevertAll"] = ("Tümünü Geri Al", "Revert all"),
        ["Bak.RevertSel"] = ("Seçileni geri al", "Revert selected"),
        ["Bak.Drivers"] = ("Sürücüleri yedekle", "Back up drivers"),
        ["Bak.AppList"] = ("Uygulama listesini dışa aktar", "Export app list"),
        ["Res.Title"] = ("İşlem tamamlandı", "All done"),
        ["Res.Open"] = ("HTML raporu aç", "Open HTML report"),
        ["Res.Reboot"] = ("Bazı değişiklikler için yeniden başlatma gerekli.", "Some changes need a restart."),
        ["Res.RebootNow"] = ("Şimdi yeniden başlat", "Restart now"),
        ["Res.Empty"] = ("Henüz bir işlem yapılmadı. Gösterge panelinden 'Tek Tıkla Hazırla'yı başlatın.", "Nothing has run yet. Start 'One-Click Setup' from the dashboard."),
        ["Set.Language"] = ("Dil", "Language"),
        ["Set.Theme"] = ("Tema", "Theme"),
        ["Set.Retention"] = ("Oturum verisi saklama (gün)", "Session data retention (days)"),
        ["Set.Privacy"] = ("Gizlilik: SetupPack hiçbir veriyi internete göndermez. İndirmeler yalnızca resmi kaynaklardan (winget manifest SHA256 doğrulamalı) yapılır.", "Privacy: SetupPack sends no data anywhere. Downloads come only from official sources (winget manifest SHA256-verified)."),
        ["Set.About"] = ("Hakkında", "About"),
        ["Bar.Ready"] = ("Hazır", "Ready"),
        ["Bar.Remaining"] = ("Kalan", "Remaining"),
        ["Bar.Speed"] = ("Hız", "Speed"),
        ["Bar.Cancel"] = ("İptal", "Cancel"),
        ["Step.Restore"] = ("Geri yükleme noktası oluşturuluyor", "Creating restore point"),
        ["Step.Backup"] = ("Registry yedeği alınıyor", "Backing up registry"),
        ["Step.Install"] = ("Uygulamalar kuruluyor", "Installing apps"),
        ["Step.Tweaks"] = ("Optimizasyonlar uygulanıyor", "Applying optimizations"),
        ["Step.Report"] = ("Rapor hazırlanıyor", "Building report"),
        ["Admin.Needed"] = ("Sistem değişiklikleri için SetupPack yönetici olarak çalışmalı.", "SetupPack must run as administrator to change the system."),
        ["Admin.Restart"] = ("Yönetici olarak yeniden başlat", "Restart as administrator"),
        ["Risk.Low"] = ("Düşük risk", "Low risk"),
        ["Risk.Medium"] = ("Orta risk", "Medium risk"),
        ["Risk.High"] = ("Yüksek risk", "High risk"),
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language => Localized.Language;

    public string this[string key] => S.TryGetValue(key, out var v) ? (Localized.Language == "en" ? v.En : v.Tr) : key;

    public static string T(string key) => I[key];

    public void SetLanguage(string lang)
    {
        Localized.Language = lang;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }
}
