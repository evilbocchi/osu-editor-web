namespace ManagedBass;

/// <summary>
/// Describes an output device. Unlike the original this holds managed strings, as there is no native side to point into.
/// </summary>
public struct DeviceInfo
{
    public string Name { get; init; }
    public string Driver { get; init; }
    public bool IsDefault { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsInitialized { get; init; }
    public bool IsLoopback => false;
    public DeviceType Type => default;
}
