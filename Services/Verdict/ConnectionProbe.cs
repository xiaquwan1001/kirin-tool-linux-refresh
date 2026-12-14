using Kirin_Tool.Models;

namespace Kirin_Tool.Services.Verdict;

/// <summary>
/// 「有设备可写吗」这一问的判据（debt D-25: audit S25）。
///
/// <c>FastbootClient.IsDeviceConnected</c> used to answer with a <c>bool</c> that was <c>false</c>
/// for three different facts: no device, the binary exited non-zero, and the probe threw. Everything
/// downstream printed "no device in fastboot mode" and exited 2 — a broken fastboot, a timeout or a
/// refused mount therefore looked like "the phone is not plugged in".
///
/// This classifier keeps them apart and returns the status token the CLI prints:
/// <list type="bullet">
/// <item><c>ok</c> — <c>fastboot devices</c> ran and the answer is the bool (a device, or none);</item>
/// <item><c>probe-unsupported</c> — the client does not implement <c>devices</c>;</item>
/// <item><c>probe-timeout</c> — the probe did not finish;</item>
/// <item><c>probe-failed</c> — the probe ran and failed / could not start (the reason is carried).</item>
/// </list>
/// Pure: no process is started here, so a test can assert every branch with a synthetic
/// <see cref="ProcessResult"/> or exception.
/// </summary>
public static class ConnectionProbe
{
    public const string StatusOk = "ok";
    public const string StatusNotConnected = "not-connected";
    public const string StatusUnsupported = "probe-unsupported";
    public const string StatusTimeout = "probe-timeout";
    public const string StatusFailed = "probe-failed";

    /// <summary>
    /// Classify one <c>fastboot devices</c> attempt. <paramref name="error"/> is the exception the
    /// probe caught (null when the process ran). <paramref name="pinnedSerial"/> keeps the K7/B-class
    /// rule: when a target SN is configured only that device counts.
    /// </summary>
    public static ReadOutcome<bool> Classify(ProcessResult? result, Exception? error, string? pinnedSerial)
    {
        if (error != null) return ReadOutcomes.FromException<bool>(error, "fastboot devices");
        if (result == null) return ReadOutcome<bool>.Failed("fastboot devices produced no result");

        string stdout = string.IsNullOrEmpty(result.StandardOutput) ? result.Output ?? string.Empty : result.StandardOutput;
        string summary = Summary(stdout, result.ErrorOutput);
        if (ReadOutcomes.LooksUnsupported(result.ErrorOutput) || ReadOutcomes.LooksUnsupported(stdout))
            return ReadOutcome<bool>.Unsupported("fastboot devices is not supported here (" + summary + ")");
        if (!result.IsSuccess)
            return ReadOutcome<bool>.Failed("fastboot devices exited " + result.ExitCode + " (" + summary + ")");

        return ReadOutcome<bool>.Ok(ParseDevices(stdout, pinnedSerial));
    }

    /// <summary>
    /// True when the <c>fastboot devices</c> table lists a device in fastboot mode (optionally only
    /// <paramref name="pinnedSerial"/>). Pure, so the parsing itself is assertable.
    ///
    /// The column *after* the serial is not compared to a literal, because the wording there is the
    /// client's, not the protocol's. Google platform-tools print <c>serial&lt;TAB&gt;fastboot</c>; the
    /// client this tool ships (AOSP android-tools + the vendor patch, see
    /// <c>fastboot-modern/build.sh</c>) prints the USB interface description it read from sysfs, e.g.
    /// <c>serial&lt;TAB&gt; CDC Abstract Control Model (ACM)</c> (<c>usb_linux.cpp</c> fills
    /// <c>info-&gt;interface</c> from <c>.../&lt;iface&gt;:1.0/interface</c>). Requiring the literal
    /// "fastboot" made <c>IsDeviceConnected</c> permanently false against the bundled client — the
    /// 2026-12-12 regression where <c>info</c> said "not-connected" and the GUI said "Device Not
    /// Found" while <c>fastboot devices</c> listed the phone. Any non-empty status/interface text
    /// after the serial therefore counts.
    ///
    /// The strictness moves to the serial side, where it must stay: the adb-compatible table carries
    /// the serial before the tab and *replaces it with a prose sentence* when the node exists but is
    /// not writable ("no permissions (missing udev rules…); see [url]"). A node we cannot write to is
    /// not a device we can drive, so that row must not count: the serial field is required to be a
    /// single bare token (no whitespace), which those sentinels cannot satisfy. A line with no tab at
    /// all is only the space-padded long listing (<c>serial&lt;padding&gt;fastboot usb:1-1</c>); there,
    /// an interface description is indistinguishable from a prose sentence, so only the literal
    /// "fastboot" status is accepted.
    /// </summary>
    public static bool ParseDevices(string? stream, string? pinnedSerial)
    {
        if (string.IsNullOrWhiteSpace(stream)) return false;
        return stream!
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => ListedSerial(line))
            .Any(serial => serial != null &&
                (pinnedSerial == null || string.Equals(serial, pinnedSerial, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The serial of one <c>fastboot devices</c> row, or null when the row is not a device.</summary>
    private static string? ListedSerial(string line)
    {
        int tab = line.IndexOf('\t');
        if (tab >= 0)
        {
            string serial = line.Substring(0, tab).Trim();
            string status = line.Substring(tab + 1).Trim();
            if (serial.Length == 0 || status.Length == 0) return null;
            // The prose replacement for an unwritable node always contains a space; a real serial never does.
            if (serial.Any(char.IsWhiteSpace)) return null;
            return serial;
        }

        string[] columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return columns.Length >= 2 && string.Equals(columns[1], "fastboot", StringComparison.OrdinalIgnoreCase)
            ? columns[0]
            : null;
    }

    /// <summary>The status token <c>info</c>/<c>doctor</c> print for a non-Ok probe kind.</summary>
    public static string StatusToken(ReadOutcomeKind kind) => kind switch
    {
        ReadOutcomeKind.Ok => StatusOk,
        ReadOutcomeKind.Unsupported => StatusUnsupported,
        ReadOutcomeKind.Timeout => StatusTimeout,
        _ => StatusFailed,
    };

    private static string Summary(string? stdout, string? stderr)
    {
        foreach (string? stream in new[] { stderr, stdout })
        {
            if (string.IsNullOrWhiteSpace(stream)) continue;
            string? line = stream!
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(text => text.Trim())
                .FirstOrDefault(text => text.Length > 0);
            if (line != null) return line;
        }

        return "no output";
    }
}
