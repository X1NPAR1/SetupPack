namespace SetupPack.Core.Abstractions;

/// <summary>Primary display refresh rate, behind an interface so the display tweak can be unit tested.</summary>
public interface IDisplay
{
    int CurrentHz { get; }

    /// <summary>Highest refresh rate supported at the current resolution.</summary>
    int MaxHz { get; }

    bool SetHz(int hz);
}
