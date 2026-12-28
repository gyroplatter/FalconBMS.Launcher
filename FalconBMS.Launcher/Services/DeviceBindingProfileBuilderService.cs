using FalconBMS.Launcher.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Builds in-memory device binding profile shells from discovered devices and
/// stock XML match results. This service does not parse XML or JSON yet; it only
/// establishes one profile per discovered device so every device has a model.
/// </summary>
public sealed class DeviceBindingProfileBuilderService
{

    private readonly DeviceStockXmlAxisParserService _stockXmlAxisParser = new();
    private readonly DeviceStockXmlButtonParserService _stockXmlButtonParser = new();
    private readonly DeviceStockXmlPovParserService _stockXmlPovParser = new();

    public IReadOnlyList<DeviceBindingProfile> Build(IReadOnlyList<StockDeviceSetupMatch> matches)
    {
        var profiles = new List<DeviceBindingProfile>();

        foreach (StockDeviceSetupMatch match in matches)
        {
            DeviceBindingProfile profile = CreateProfile(match);

            Dictionary<string, DeviceAircraftBindingProfile> stockJsonProfiles =
                LoadStockJsonAircraftProfiles(match);

            ApplySharedStockAxes(profile, match, stockJsonProfiles);

            if (profile.Source == DeviceBindingSource.StockXml)
            {
                // XML supplies buttons and POVs only for aircraft
                // that do not have a a STOCK JSON.
                if (stockJsonProfiles.Count < profile.AircraftProfiles.Count)
                {
                    _stockXmlButtonParser.ApplyButtons(
                        profile,
                        stockJsonProfiles.Keys);

                    _stockXmlPovParser.ApplyPovs(
                        profile,
                        stockJsonProfiles.Keys);
                }
            }

            for (int index = 0; index < profile.AircraftProfiles.Count; index++)
            {
                string aircraftProfile =
                    profile.AircraftProfiles[index].AircraftProfile;

                if (stockJsonProfiles.TryGetValue(
                        aircraftProfile,
                        out DeviceAircraftBindingProfile? jsonProfile))
                {
                    profile.AircraftProfiles[index] = jsonProfile;
                }
            }

            // Update the source after XML parsing has completed.
            if (stockJsonProfiles.Count > 0)
            {
                profile.Source = match.HasStockXml
                    ? DeviceBindingSource.MixedStock
                    : DeviceBindingSource.StockJson;
            }

            profiles.Add(profile);

            int assignedAxes = profile.AxisBindings.Count(axis => axis.PhysicalAxisIndex.HasValue);
            int buttonBindings = profile.AircraftProfiles.Sum(a => a.ButtonBindings.Count);
            int povBindings = profile.AircraftProfiles.Sum(a => a.PovBindings.Count);

            DebugDiagnosticsService.Info(
                $"Device binding profile built | Device=\"{profile.ProductName}\" | PIDVID={profile.PidVid} | DurableKey={profile.DurableDeviceKey} | DuplicateSeq={FormatNullable(profile.DuplicatePidVidSequenceNumber)} | Source={profile.Source} | StockXml=\"{Path.GetFileName(profile.StockXmlPath ?? "")}\" | CapsRead={profile.CapabilitiesReadSuccessfully} | Axes={profile.AxisCount} | Buttons={profile.ButtonCount} | POVs={profile.PovCount} | AxisBindings={profile.AxisBindings.Count} | AssignedAxes={assignedAxes} ... | ButtonBindings={buttonBindings} | PovBindings={povBindings} | AircraftProfiles=...{profile.AircraftProfiles.Count}");
        }

        DebugDiagnosticsService.Info(
            $"Device binding profiles built | Count={profiles.Count}");

        return profiles;
    }

    /// <summary>
    /// Select one STOCK axis source while axes remain shared across all aircraft profiles.
    /// </summary>
    private void ApplySharedStockAxes(
        DeviceBindingProfile profile,
        StockDeviceSetupMatch match,
        Dictionary<string, DeviceAircraftBindingProfile> stockJsonProfiles)
    {
        // F-16 STOCK JSON is the preferred shared axis source.
        if (stockJsonProfiles.ContainsKey("F-16"))
        {
            DeviceJsonReaderService.ReadStockAxes(
                profile,
                match.StockJsonPaths["F-16"]);

            return;
        }

        // Fall back to the legacy STOCK XML.
        if (match.HasStockXml)
        {
            _stockXmlAxisParser.ApplyAxes(profile);
            return;
        }

        // Without F-16 JSON or XML, use another aircraft's STOCK JSON.
        foreach (string aircraftProfile in stockJsonProfiles.Keys)
        {
            DeviceJsonReaderService.ReadStockAxes(
                profile,
                match.StockJsonPaths[aircraftProfile]);

            return;
        }

        // No STOCK source exists. Keep the unassigned axes.
    }

    /// <summary>
    /// Loads button and POV mappings from the STOCK JSON files
    /// matched for this device.
    /// </summary>
    private static Dictionary<string, DeviceAircraftBindingProfile>
        LoadStockJsonAircraftProfiles(
            StockDeviceSetupMatch match,
            string? aircraftProfileName = null)
    {
        var aircraftProfiles =
            new Dictionary<string, DeviceAircraftBindingProfile>(
                StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, string> stockJson in match.StockJsonPaths)
        {
            if (aircraftProfileName is not null &&
                !string.Equals(
                    stockJson.Key,
                    aircraftProfileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                DeviceAircraftBindingProfile aircraftProfile =
                    DeviceJsonReaderService.ReadStockAircraftProfile(
                        stockJson.Value,
                        stockJson.Key);

                aircraftProfiles.Add(
                    stockJson.Key,
                    aircraftProfile);

                DebugDiagnosticsService.Info(
                    $"Stock JSON aircraft bindings loaded | Device=\"{match.Device.ProductName}\" | Aircraft={stockJson.Key} | File=\"{stockJson.Value}\" | ButtonBindings={aircraftProfile.ButtonBindings.Count} | PovBindings={aircraftProfile.PovBindings.Count}");
            }
            catch (Exception ex)
            {
                DebugDiagnosticsService.Exception(
                    ex,
                    $"Failed loading STOCK JSON. Path=\"{stockJson.Value}\"");
            }
        }

        return aircraftProfiles;
    }

    /// <summary>
    /// Loads STOCK button and POV bindings for a single aircraft.
    /// STOCK JSON takes precedence over STOCK XML.
    /// </summary>
    internal DeviceAircraftBindingProfile BuildStockAircraftProfile(
        StockDeviceSetupMatch match,
        string aircraftProfileName)
    {
        var stockJsonProfiles =
            LoadStockJsonAircraftProfiles(match, aircraftProfileName);

        if (stockJsonProfiles.TryGetValue(
                aircraftProfileName,
                out DeviceAircraftBindingProfile? jsonProfile))
        {
            return jsonProfile;
        }

        DeviceBindingProfile profile = CreateProfile(match);

        string[] excludedAircraft = profile.AircraftProfiles
            .Where(aircraft =>
                !string.Equals(
                    aircraft.AircraftProfile,
                    aircraftProfileName,
                    StringComparison.OrdinalIgnoreCase))
            .Select(aircraft => aircraft.AircraftProfile)
            .ToArray();

        _stockXmlButtonParser.ApplyButtons(profile, excludedAircraft);
        _stockXmlPovParser.ApplyPovs(profile, excludedAircraft);

        return profile.AircraftProfiles.Single(aircraft =>
            string.Equals(
                aircraft.AircraftProfile,
                aircraftProfileName,
                StringComparison.OrdinalIgnoreCase));
    }

    private DeviceBindingProfile CreateProfile(StockDeviceSetupMatch match)
    {
        InputDeviceInfo device = match.Device;

        var profile = new DeviceBindingProfile
        {
            DiscoveryIndex = device.DiscoveryIndex,
            InstanceGuid = device.InstanceGuid,
            LastSeenInstanceGuid = device.InstanceGuid,
            IsConnected = true,
            ProductGuid = device.ProductGuid,
            InstanceName = device.InstanceName,
            ProductName = device.ProductName,
            VendorIdHex = device.VendorIdHex,
            ProductIdHex = device.ProductIdHex,
            DuplicatePidVidSequenceNumber = device.DuplicatePidVidSequenceNumber,
            AxisCount = device.Capabilities.AxisCount,
            ButtonCount = device.Capabilities.ButtonCount,
            PovCount = device.Capabilities.PovCount,
            CapabilitiesReadSuccessfully = device.Capabilities.WasReadSuccessfully,
            Source = match.HasStockXml
                ? DeviceBindingSource.StockXml
                : DeviceBindingSource.Empty,
            StockXmlPath = match.StockXmlPath
        };

        foreach (DeviceAxisDefinition definition in AxisDefinitionService.GetDefinitions())
        {
            profile.AxisBindings.Add(new DeviceAxisBinding
            {
                LogicalAxisName = definition.LogicalAxisName,
                PhysicalAxisIndex = null
            });
        }

        foreach (SupportedAircraft aircraft in SupportedAircraftService.GetAircraft())
        {
            profile.AircraftProfiles.Add(new DeviceAircraftBindingProfile
            {
                AircraftProfile = aircraft.AircraftProfile
            });
        }

        return profile;
    }

    private static string FormatNullable(int? value)
    {
        return value.HasValue ? value.Value.ToString() : "";
    }
}