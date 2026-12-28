using FalconBMS.Launcher.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Parses DX button assignments from a stock Setup.v100 XML file into existing
/// DeviceAircraftBindingProfile containers. This service only parses buttons;
/// axes and POV hats are handled by separate parsers.
/// </summary>
public sealed class DeviceStockXmlButtonParserService
{
    private const string DoNothingCallback = "SimDoNothing";

    public void ApplyButtons(
        DeviceBindingProfile profile,
        ICollection<string>? excludedAircraft = null)
    {
        if (profile.Source != DeviceBindingSource.StockXml)
            return;

        if (string.IsNullOrWhiteSpace(profile.StockXmlPath) || !File.Exists(profile.StockXmlPath))
            return;

        string actionId = DebugDiagnosticsService.CreateActionId("XMLDX");

        DebugDiagnosticsService.Info(
            $"Stock XML DX parse begin | Device=\"{profile.ProductName}\" | File=\"{Path.GetFileName(profile.StockXmlPath)}\" | ActionId={actionId}");

        try
        {
            XDocument document = XDocument.Load(profile.StockXmlPath);

            XElement? rootDx = document.Root?.Element("dx");
            if (rootDx is not null && excludedAircraft?.Contains("F-16") != true)
            {
                DeviceAircraftBindingProfile? f16Profile = profile.AircraftProfiles.FirstOrDefault(aircraft =>
                    string.Equals(aircraft.AircraftProfile, "F-16", StringComparison.OrdinalIgnoreCase));

                if (f16Profile is not null)
                {
                    // Legacy stock XML root DX assignments are the F-16/default set.
                    // Do not copy root DX assignments into F-15ABCD unless the XML
                    // explicitly contains a profileF15ABCD section.
                    ApplyDxSection(profile, f16Profile, rootDx, "root", actionId);
                }
            }

            // One section per registered aircraft. Root <dx> still means F-16 (handled above)
            foreach (SupportedAircraft aircraft in SupportedAircraftService.GetAircraft())
            {
                // Do not import XML buttons for an aircraft supplied by STOCK JSON.
                if (excludedAircraft?.Contains(aircraft.AircraftProfile) == true)
                    continue;

                ApplyAircraftSpecificDxSection(
                    profile,
                    document,
                    aircraft.XmlProfileElementName,
                    aircraft.AircraftProfile,
                    actionId);
            }

            int totalButtons = profile.AircraftProfiles.Sum(aircraft => aircraft.ButtonBindings.Count);

            DebugDiagnosticsService.Info(
                $"Stock XML DX parse complete | Device=\"{profile.ProductName}\" | AircraftProfiles={profile.AircraftProfiles.Count} | TotalButtonBindings={totalButtons} | ActionId={actionId}");
        }
        catch (Exception ex)
        {
            DebugDiagnosticsService.Exception(
                ex,
                $"Stock XML DX parse failed | Device=\"{profile.ProductName}\" | File=\"{Path.GetFileName(profile.StockXmlPath)}\" | ActionId={actionId}");
        }
    }

    private void ApplyAircraftSpecificDxSection(
        DeviceBindingProfile profile,
        XDocument document,
        string xmlProfileElementName,
        string aircraftProfileName,
        string actionId)
    {
        XElement? profileElement = document.Root?.Element(xmlProfileElementName);
        XElement? dxElement = profileElement?.Element("dx");

        if (dxElement is null)
            return;

        DeviceAircraftBindingProfile? aircraftProfile = profile.AircraftProfiles.FirstOrDefault(aircraft =>
            string.Equals(aircraft.AircraftProfile, aircraftProfileName, StringComparison.OrdinalIgnoreCase));

        if (aircraftProfile is null)
        {
            DebugDiagnosticsService.Warn(
                $"Stock XML DX profile skipped: aircraft profile missing | Device=\"{profile.ProductName}\" | XmlProfile={xmlProfileElementName} | Aircraft={aircraftProfileName} | ActionId={actionId}");
            return;
        }

        // Aircraft-specific sections override the baseline/root assignments.
        aircraftProfile.ButtonBindings.Clear();

        ApplyDxSection(profile, aircraftProfile, dxElement, xmlProfileElementName, actionId);
    }

    private void ApplyDxSection(
        DeviceBindingProfile deviceProfile,
        DeviceAircraftBindingProfile aircraftProfile,
        XElement dxRoot,
        string sourceSection,
        string actionId)
    {
        var buttonElements = dxRoot.Elements("DxAssgn").ToList();

        int added = 0;

        for (int buttonIndex = 0; buttonIndex < buttonElements.Count; buttonIndex++)
        {
            XElement buttonElement = buttonElements[buttonIndex];
            XElement? assignRoot = buttonElement.Element("assign");

            if (assignRoot is null)
                continue;

            var assignmentElements = assignRoot.Elements("Assgn").ToList();

            for (int assignmentIndex = 0; assignmentIndex < assignmentElements.Count; assignmentIndex++)
            {
                XElement assignmentElement = assignmentElements[assignmentIndex];

                string callbackName = ReadString(assignmentElement, "Callback");
                if (string.IsNullOrWhiteSpace(callbackName) ||
                    string.Equals(callbackName, DoNothingCallback, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                aircraftProfile.ButtonBindings.Add(new DeviceButtonBinding
                {
                    ButtonIndex = buttonIndex,
                    AssignmentIndex = assignmentIndex,
                    CallbackName = callbackName,
                    Invoke = ReadString(assignmentElement, "Invoke", "Default"),
                    SoundId = ReadInt(assignmentElement, "SoundID")
                });

                added++;

                DebugDiagnosticsService.Info(
                    $"Stock XML DX mapped | Device=\"{deviceProfile.ProductName}\" | Aircraft={aircraftProfile.AircraftProfile} | Source={sourceSection} | DX={buttonIndex + 1} | Slot={assignmentIndex} | Callback={callbackName} | Invoke={ReadString(assignmentElement, "Invoke", "Default")} | SoundID={ReadInt(assignmentElement, "SoundID")} | ActionId={actionId}");
            }
        }

        DebugDiagnosticsService.Info(
            $"Stock XML DX section parsed | Device=\"{deviceProfile.ProductName}\" | Aircraft={aircraftProfile.AircraftProfile} | Source={sourceSection} | ButtonsInXml={buttonElements.Count} | ButtonBindingsAdded={added} | ActionId={actionId}");
    }

    private static string ReadString(XElement parent, string elementName, string fallback = "")
    {
        return parent.Element(elementName)?.Value?.Trim() ?? fallback;
    }

    private static int ReadInt(XElement parent, string elementName)
    {
        string value = ReadString(parent, elementName);

        return int.TryParse(value, out int result)
            ? result
            : 0;
    }
}