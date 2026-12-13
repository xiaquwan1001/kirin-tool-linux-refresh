// Licensed under the repository's Business Source License 1.1. See LICENSE.
namespace Kirin_Tool.Services;

public static class ChipCapabilities
{
    public const string Kirin9000 = "hisi9000";

    /// <summary>What the CPU dropdown reports while nothing is selected (the default state).</summary>
    public const string Unselected = "none";
    public const string UnsupportedNotice = "Unsupported for kirin 9000";
    public const string SelectCpuNotice = "Please select a CPU model first.";
    public const string UnknownChipNotice = "Unknown chipset: no capability is granted";

    /// <summary>
    /// Debt D-17 / audit H45: the matrix used to be "anything that is not kirin9000 may do
    /// everything", so a typo (or a chip the loader table does not know) silently unlocked every
    /// write path. The allow-list is now explicit and shares its single source of truth with the
    /// BootROM loader table (<see cref="FirmwareUnlocker.CpuAddresses"/>) - a chip with no loader
    /// entry cannot have a working write path anyway.
    /// </summary>
    public static bool IsKnownChip(string? chip)
    {
        if (string.IsNullOrWhiteSpace(chip)) return false;
        string name = chip!.Trim();
        if (string.Equals(name, Kirin9000, System.StringComparison.OrdinalIgnoreCase)) return true;
        foreach (string known in FirmwareUnlocker.CpuAddresses.Keys)
        {
            if (string.Equals(name, known, System.StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    /// <summary>True when the dropdown has no CPU selected ("none"), which is not an unknown chip.</summary>
    public static bool IsUnselected(string? chip) =>
        string.Equals(chip?.Trim(), Unselected, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The only two actions that do not consult a loader entry: flashing a fastboot XML
    /// (MainWindow.HandleFlashXml) and rebooting both never look at
    /// <see cref="FirmwareUnlocker.CpuAddresses"/>. They keep working on an unselected CPU;
    /// every other operation still needs a known chip.
    /// </summary>
    private static bool IsUnselectedAllowed(string operation) =>
        operation is "flash-xml" or "reboot";

    public static bool Allows(string chip, string operation)
    {
        // "none" is the unselected default, not a typo: the loader-independent actions keep
        // working there (upstream review of PR #5), while every write path stays closed.
        if (IsUnselected(chip)) return IsUnselectedAllowed(operation);

        // Unknown chip: nothing is granted (previously: everything was).
        if (!IsKnownChip(chip)) return false;

        return chip != Kirin9000 ||
            operation is "read-info" or "read-sn" or "read-psid" or "reboot-usb-update";
    }

    /// <summary>The notice text a surface should show for the given chip (null when the chip is known).</summary>
    public static string? NoticeFor(string? chip) =>
        IsKnownChip(chip) || IsUnselected(chip) ? null : UnknownChipNotice;
}

public record RescueImageTarget(string Image, string Target);
public static class RescuePartitionPlan
{
    public static IReadOnlyList<RescueImageTarget> ForChip(string chip) => chip == ChipCapabilities.Kirin9000
        ? [new("ERECOVERY", "rescue_recovery"), new("ERECOVERY_RAMDISK", "rescue_recovery_ramdisk"), new("ERECOVERY_VENDOR", "rescue_recovery_vendor")]
        : [new("ERECOVERY_KERNEL", "rescue_recovery_kernel"), new("ERECOVERY_RAMDISK", "rescue_recovery_ramdisk"), new("ERECOVERY_VENDOR", "rescue_recovery_vendor")];
}
