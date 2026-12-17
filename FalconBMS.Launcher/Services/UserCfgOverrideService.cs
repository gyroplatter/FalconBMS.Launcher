using FalconBMS.Launcher.Models;
using FalconBMS.Launcher.Services.Legacy;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Writes launcher-managed overrides into Falcon BMS User.cfg.
/// </summary>
public sealed class UserCfgOverrideService
{
    private const string OverrideComment = "// LAUNCHER OVERRIDE";
    private const string OverrideMarker = "// LAUNCHER OVERRIDES BEGIN HERE - DO NOT EDIT OR ADD BELOW THIS LINE";
    private const string VrOverrideComment = "// SETUP OVERRIDE";
    private const string VrOverrideMarker = "// VR OVERRIDES BEGIN HERE - EDITS MUST BE MADE IN 'Falcon BMS VR.cfg' - DO NOT EDIT THIS DIRECTLY";

    private const string UserHeaderBlock =
        "///////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////\r\n" +
        "// Add custom configuration overrides here. These settings will take precedence over Falcon BMS.cfg.\r\n" +
        "// Do not edit Falcon BMS.cfg directly, use this file for all user-specific changes.\r\n" +
        "///////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////";


    public void SaveOverrides(
        string baseDir,
        IReadOnlyList<DeviceBindingProfile> deviceProfiles,
        bool exportRttTextures,
        bool vrEnabled,
        bool bypassControlOverrides)
    {
        DebugDiagnosticsService.Info("Ammending Falcon BMS User.cfg..");

        string configDir = Path.Combine(baseDir, "User", "Config");
        Directory.CreateDirectory(configDir);

        string userCfgPath = Path.Combine(configDir, "Falcon BMS User.cfg");
        string vrCfgPath = Path.Combine(configDir, "Falcon BMS VR.cfg");

        List<string> preservedLines =
            LoadTextAboveLauncherOverrides(userCfgPath);

        List<string> existingControlOverrides = new();

        if (bypassControlOverrides)
            existingControlOverrides = LoadExistingControlOverrides(userCfgPath);

        List<string> vrOverrideLines =
            LoadVrOverrideLines(
                vrCfgPath,
                vrEnabled);

        using var sw = new StreamWriter(
            userCfgPath,
            append: false,
            new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false));

        sw.NewLine = "\r\n";

        // Preserve each existing line in its original order.
        // WriteLine normalizes the line endings to CRLF.
        foreach (string line in preservedLines)
            sw.WriteLine(line);

        sw.WriteLine(OverrideMarker);

        // For -nocontrols, existing control overrides are not changed.
        // For normal run, generate them from the current device profiles.
        if (bypassControlOverrides)
        {
            foreach (string line in existingControlOverrides)
                sw.WriteLine(line);
        }
        else
        {
            WriteControlOverrides(sw, deviceProfiles);
        }

        // RTT and VR settings are always managed by the Launcher

        sw.WriteLine(
            $"set g_bExportRTTTextures {(exportRttTextures ? 1 : 0)} {OverrideComment}");

        if (vrOverrideLines.Count > 0)
        {
            sw.WriteLine();
            sw.WriteLine(VrOverrideMarker);

            foreach (string line in vrOverrideLines)
                sw.WriteLine($"{line} {VrOverrideComment}");
        }
    }


    /// <summary>
    /// Reads existing Launcher overrides for -nocontrols.
    /// RTT and VR settings are excluded because they are regenerated.
    /// </summary>
    private static List<string> LoadExistingControlOverrides(
        string userCfgPath)
    {
        List<string> lines = new();

        if (!File.Exists(userCfgPath))
            return lines;

        bool inLauncherOverrides = false;

        foreach (string line in File.ReadLines(userCfgPath, Encoding.UTF8))
        {
            // Skip everything above the Launcher override section
            if (!inLauncherOverrides)
            {
                if (line.IndexOf(OverrideMarker, StringComparison.Ordinal) >= 0)
                    inLauncherOverrides = true;

                continue;
            }

            string trimmed = line.Trim();

            // VR settings are regenerated separately
            if (trimmed.Equals(VrOverrideMarker, StringComparison.Ordinal))
                break;

            if (trimmed.Length == 0)
                continue;

            // RTT is always updated from the Launcher setting
            if (NormalizeCfgLine(line).StartsWith(
                    "set g_bExportRTTTextures ",
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Keep the original line without changing its values or spacing
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// Generates control overrides from the current device profiles.
    /// Skipped entirely when using -nocontrols.
    /// </summary>
    private static void WriteControlOverrides(
        StreamWriter sw,
        IReadOnlyList<DeviceBindingProfile> deviceProfiles)
    {
        int deviceCount = deviceProfiles.Count;
        int pinkyMagnitude = deviceCount * 128;

        int rollSlot =
            FindDeviceSlotForLogicalAxis(
                deviceProfiles,
                "Roll");

        int throttleSlot =
            FindDeviceSlotForLogicalAxis(
                deviceProfiles,
                "Throttle");

        if (rollSlot < 0 || rollSlot >= deviceCount)
            rollSlot = 0;

        bool sameDeviceOrNoThrottle =
            throttleSlot < 0 ||
            throttleSlot >= deviceCount ||
            throttleSlot == rollSlot;

        int pov1DeviceId = rollSlot + 2;

        int pov2DeviceId =
            sameDeviceOrNoThrottle
                ? rollSlot + 2
                : throttleSlot + 2;

        int pov2Id =
            sameDeviceOrNoThrottle
                ? 1
                : 0;

        sw.WriteLine(
            $"set g_nButtonsPerDevice 128 {OverrideComment}");

        sw.WriteLine(
            $"set g_nHotasPinkyShiftMagnitude {pinkyMagnitude} {OverrideComment}");

        sw.WriteLine(
            $"set g_nNumOfPOVs 2 {OverrideComment}");

        sw.WriteLine(
            $"set g_nPOV1DeviceID {pov1DeviceId} {OverrideComment}");

        sw.WriteLine(
            $"set g_nPOV1ID 0 {OverrideComment}");

        sw.WriteLine(
            $"set g_nPOV2DeviceID {pov2DeviceId} {OverrideComment}");

        sw.WriteLine(
            $"set g_nPOV2ID {pov2Id} {OverrideComment}");

        LegacyAxisCurveUserCfgWriterService.WriteOverrides(
            sw,
            deviceProfiles,
            OverrideComment);
    }

    private static int FindDeviceSlotForLogicalAxis(
        IReadOnlyList<DeviceBindingProfile> deviceProfiles,
        string logicalAxisName)
    {
        for (int i = 0; i < deviceProfiles.Count; i++)
        {
            bool hasAxis =
                deviceProfiles[i].AxisBindings.Any(axis =>
                    string.Equals(
                        axis.LogicalAxisName,
                        logicalAxisName,
                        StringComparison.OrdinalIgnoreCase) &&
                    axis.PhysicalAxisIndex.HasValue);

            if (hasAxis)
                return i;
        }

        return -1;
    }

    private static List<string> LoadTextAboveLauncherOverrides(
        string userCfgPath)
    {
        // Only newly created files receive the updated instructional header.
        if (!File.Exists(userCfgPath))
        {
            List<string> headerLines = new(
                UserHeaderBlock.Split(
                    new[] { "\r\n" },
                    StringSplitOptions.None));

            headerLines.Add(string.Empty);
            headerLines.Add(string.Empty);

            return headerLines;
        }

        List<string> preservedLines = new();

        using StreamReader reader =
            new(
                userCfgPath,
                Encoding.UTF8);

        while (true)
        {
            string? line = reader.ReadLine();

            if (line is null)
                break;

            // Everything below the Launcher marker is handled separately.
            if (line.IndexOf(
                    OverrideMarker,
                    StringComparison.Ordinal) >= 0)
            {
                break;
            }

            // Keep every user-authored line, including duplicate settings,
            // the existing header, comments and blank lines.
            // Apply the same set-line normalization used by the v2 Launcher.
            preservedLines.Add(
                NormalizeCfgLine(line));
        }

        return preservedLines;
    }

    private static List<string> LoadVrOverrideLines(
        string vrCfgPath,
        bool vrEnabled)
    {
        List<string> lines = new();

        if (!vrEnabled || !File.Exists(vrCfgPath))
            return lines;

        using StreamReader reader =
            new(
                vrCfgPath,
                Encoding.UTF8);

        while (true)
        {
            string? line = reader.ReadLine();

            if (line is null)
                break;

            string trimmed = line.Trim();

            if (trimmed.Length == 0)
                continue;

            lines.Add(
                NormalizeCfgLine(line));
        }

        return lines;
    }

    private static string NormalizeCfgLine(
        string line)
    {
        string trimmed = line.Trim();

        if (!trimmed.StartsWith(
                "set",
                StringComparison.Ordinal))
        {
            return line;
        }

        line = trimmed;

        while (line.Contains("  "))
            line = line.Replace("  ", " ");

        while (line.Contains("\x201C") ||
               line.Contains("\x201D"))
        {
            line = line
                .Replace("\x201C", "\x0022")
                .Replace("\x201D", "\x0022");
        }

        return line;
    }
}