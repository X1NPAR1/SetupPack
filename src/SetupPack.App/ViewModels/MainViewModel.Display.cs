using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SetupPack.Detection;
using SetupPack.Tweaks;

namespace SetupPack.App.ViewModels;

/// <summary>One monitor's HDR switch; flipping it calls Windows right away, like the Settings app.</summary>
public partial class HdrDisplayViewModel(HdrDisplay display, Action<HdrDisplayViewModel, bool> toggled) : ObservableObject
{
    public HdrDisplay Display { get; set; } = display;

    public string Name => Display.Name;

    public bool Supported => Display.Supported;

    public string Info => Loc.T(Display.Supported ? "Hdr.Supported" : "Hdr.NotSupported");

    [ObservableProperty]
    private bool _enabled = display.Enabled;

    public bool Silent { get; set; }

    partial void OnEnabledChanged(bool value)
    {
        if (!Silent)
        {
            toggled(this, value);
        }
    }
}

/// <summary>HDR per monitor and VRR (journaled tweak) on the FPS page.</summary>
public partial class MainViewModel
{
    public ObservableCollection<HdrDisplayViewModel> HdrDisplays { get; } = [];

    [ObservableProperty]
    private bool _vrrOn = SystemTweaks.VrrEnabled();

    [ObservableProperty]
    private string _displayFeatureStatus = string.Empty;

    private bool _vrrLoading;

    private void LoadDisplayFeatures()
    {
        HdrDisplays.Clear();
        foreach (var d in HdrControl.List())
        {
            HdrDisplays.Add(new HdrDisplayViewModel(d, ToggleHdr));
        }

        _vrrLoading = true;
        VrrOn = SystemTweaks.VrrEnabled();
        _vrrLoading = false;
    }

    private void ToggleHdr(HdrDisplayViewModel vm, bool on)
    {
        var ok = HdrControl.Set(vm.Display, on);

        // read back what Windows actually did
        var now = HdrControl.List().FirstOrDefault(x => x.Name == vm.Name && x.TargetId == vm.Display.TargetId);
        vm.Silent = true;
        vm.Enabled = now?.Enabled ?? !on;
        vm.Silent = false;
        if (now is not null)
        {
            vm.Display = now;
        }

        DisplayFeatureStatus = ok && now?.Enabled == on ? "✓ " + Loc.F(on ? "Hdr.On" : "Hdr.Off", vm.Name) : "✗ " + Loc.T("Hdr.Failed");
        Log.Info($"HDR {vm.Name} -> {on}: {(ok ? "ok" : "refused")}");
    }

    partial void OnVrrOnChanged(bool value)
    {
        if (!_vrrLoading)
        {
            Bg.Fire(SetVrrAsync(value), "SetVrrAsync()");
        }
    }

    private async Task SetVrrAsync(bool on)
    {
        if (on)
        {
            var ok = await ApplyOneAsync(SystemTweaks.Vrr(SystemTweaks.CurrentDxSettings()));
            DisplayFeatureStatus = ok ? "✓ " + Loc.T("Vrr.On") : "✗ " + Loc.T("Ah.Failed");
        }
        else
        {
            await AppHost.CreateEngine().RevertAsync(AllTweaks, SystemTweaks.VrrId);
            LoadBackups();
            if (SystemTweaks.VrrEnabled())
            {
                // it was on before SetupPack: switch it off explicitly (journaled, so still revertible)
                await ApplyOneAsync(SystemTweaks.Vrr(SystemTweaks.CurrentDxSettings(), enable: false));
            }

            DisplayFeatureStatus = "✓ " + Loc.T("Vrr.Off");
        }

        _vrrLoading = true;
        VrrOn = SystemTweaks.VrrEnabled();
        _vrrLoading = false;
    }
}
