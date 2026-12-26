using System;
using System.Collections.Generic;
using System.Linq;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// An aircraft explicitly supported by the Launcher and BMS. Filenames,
/// XML profile names and dedicated control subsections are hardcoded.
/// </summary>
public sealed class SupportedAircraft
{
    public string AircraftProfile { get; }
    public string FullKeyFileName { get; }
    public string AutoKeyFileName { get; }

    /// <summary>BMS Setup.v100 XML element name that holds this aircraft's DX/POV assignments</summary>
    public string XmlProfileElementName { get; }

    /// <summary>Optional dedicated subsection filters in the Controls tab.</summary>
    public string? StickSectionName { get; }
    public string? ThrottleSectionName { get; }

    /// <summary>Early beta keyboard JSON as a fallback (F-16 only)</summary>
    public string? LegacyKeyboardJsonFileName { get; }

    public string KeyboardJsonFileName =>
        $"KeyboardBindings_{AircraftProfile}.json";

    public SupportedAircraft(
        string aircraftProfile,
        string fullKeyFileName,
        string autoKeyFileName,
        string xmlProfileElementName,
        string? stickSectionName = null,
        string? throttleSectionName = null,
        string? legacyKeyboardJsonFileName = null)
    {
        AircraftProfile = aircraftProfile;
        FullKeyFileName = fullKeyFileName;
        AutoKeyFileName = autoKeyFileName;
        XmlProfileElementName = xmlProfileElementName;
        StickSectionName = stickSectionName;
        ThrottleSectionName = throttleSectionName;
        LegacyKeyboardJsonFileName = legacyKeyboardJsonFileName;
    }
}

/// <summary>
/// Central registry of aircraft supported by the Launcher.
///
/// TO ADD AN AIRCRAFT: add one entry below. Registry order is also the display
/// and output order, so keep F-16 first.
///
/// Only registered FULL KEY files are recognized. The Controls tab shows an
/// aircraft only when its FULL KEY catalog loaded successfully.
///
/// Stick and Throttle subsection names must match the parsed FULL KEY section
/// names exactly, including their subsection numbers. Use 'null' to omit a filter.
///
/// NOT covered by the registry: axis grouping. An aircraft with no case in
/// AxisDefinitionService.BuildPlacementMap gets the F-16 axis layout. If the
/// new aircraft needs different grouping, add a case there too.
/// </summary>
public static class SupportedAircraftService
{
    private static readonly IReadOnlyList<SupportedAircraft> Aircraft =
        new List<SupportedAircraft>
        {
            new(
                aircraftProfile: "F-16", // Aircraft display name in Controls profile dropdown
                fullKeyFileName: "BMS - Full.key", // FULL KEY filename in User\Config
                autoKeyFileName: "BMS - Auto.key", // AUTO KEY filename generated in User\Config
                xmlProfileElementName: "profileDefaultF16", // Aircraft name in BMS Setup XML
                stickSectionName: "5.11 FLIGHT STICK", // Stick subcategory
                throttleSectionName: "2.19 THROTTLE QUADRANT SYSTEM", // Throttle subcategory
                legacyKeyboardJsonFileName: "KeyboardBindings.json"), // Fallback for early beta build

            new(
                aircraftProfile: "F-15ABCD",
                fullKeyFileName: "BMS - Full-F15ABCD.key",
                autoKeyFileName: "BMS - Auto-F15ABCD.key",
                xmlProfileElementName: "profileF15ABCD",
                stickSectionName: "3.18 CONTROL STICK",
                throttleSectionName: "2.12 THROTTLE")
        };

    public static IReadOnlyList<SupportedAircraft> GetAircraft()
    {
        return Aircraft;
    }

    public static SupportedAircraft? FindByFullKeyFileName(string fileName)
    {
        return Aircraft.FirstOrDefault(aircraft =>
            string.Equals(
                aircraft.FullKeyFileName,
                fileName,
                StringComparison.OrdinalIgnoreCase));
    }

    public static SupportedAircraft? FindByAircraftProfile(string? aircraftProfile)
    {
        return Aircraft.FirstOrDefault(aircraft =>
            string.Equals(
                aircraft.AircraftProfile,
                aircraftProfile,
                StringComparison.OrdinalIgnoreCase));
    }
}