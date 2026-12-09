namespace SetupPack.Core.Abstractions;

public enum ServiceStartMode
{
    Boot = 0,
    System = 1,
    Automatic = 2,
    Manual = 3,
    Disabled = 4,
    AutomaticDelayed = 5,
}

public interface IServiceController
{
    bool Exists(string serviceName);

    ServiceStartMode GetStartMode(string serviceName);

    void SetStartMode(string serviceName, ServiceStartMode mode);
}
