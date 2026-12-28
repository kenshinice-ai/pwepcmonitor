namespace Pwe.PcMonitor.Services;

/// <summary>What Windows says about the battery. Present without a percentage means it could not tell.</summary>
internal readonly record struct BatteryStatus(bool Present, int? Percent, bool Charging, bool OnAc)
{
    private const byte ChargingFlag = 8;
    private const byte NoBattery = 128;
    private const byte Unknown = 255;

    /// <summary>The three bytes of SYSTEM_POWER_STATUS. 255 stands for "unknown" in each of them.</summary>
    public static BatteryStatus Read(byte acLine, byte flag, byte percent)
    {
        var onAc = acLine == 1;
        if (flag != Unknown && (flag & NoBattery) != 0) return new(false, null, false, onAc);
        return new(true, percent <= 100 ? percent : null, flag != Unknown && (flag & ChargingFlag) != 0, onAc);
    }
}
