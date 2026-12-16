using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace USBAnywhere.Services;

public sealed record UsbQuirkProfile(
    string Id,
    string MatchType,
    string Pattern,
    bool ForceLowLatency = false,
    bool NoPrebindReset = false,
    string? PostAttachHook = null,
    bool InterfaceClaimRetry = false,
    bool SkipEp0ClearHalt = false,
    string Notes = "");

public sealed record UsbQuirkMatch(
    string? MatchedQuirkId,
    bool ForceLowLatency,
    bool NoPrebindReset,
    string? PostAttachHook,
    bool InterfaceClaimRetry,
    bool SkipEp0ClearHalt,
    string? Notes)
{
    public static readonly UsbQuirkMatch None = new(
        MatchedQuirkId: null,
        ForceLowLatency: false,
        NoPrebindReset: false,
        PostAttachHook: null,
        InterfaceClaimRetry: false,
        SkipEp0ClearHalt: false,
        Notes: null);
}

/// <summary>
/// Declarative USB compatibility & quirk engine shared across client/server layers.
/// Precedence: userOverrides(vid_pid -> vid -> keyword) -> builtIn(vid_pid -> vid -> keyword).
/// </summary>
public static class UsbQuirkDatabase
{
    public const int MaxUserOverrides = 256;

    private static readonly IReadOnlyList<UsbQuirkProfile> BuiltInVidPidProfiles =
    [
        new("logitech-unifying", "vid_pid", "046d:c52b", ForceLowLatency: true, PostAttachHook: "logitech-unifying-hid", InterfaceClaimRetry: true, Notes: "Logitech Unifying DJ->HID switch"),
        new("logitech-unifying", "vid_pid", "046d:c532", ForceLowLatency: true, PostAttachHook: "logitech-unifying-hid", InterfaceClaimRetry: true, Notes: "Logitech Unifying DJ->HID switch"),
        new("logitech-bolt", "vid_pid", "046d:c548", ForceLowLatency: true, InterfaceClaimRetry: true, Notes: "Logitech Bolt receiver"),
        new("sony-dualsense-ds4", "vid_pid", "054c:0ce6", ForceLowLatency: true, SkipEp0ClearHalt: true, Notes: "Sony DualSense"),
        new("sony-dualsense-ds4", "vid_pid", "054c:0df2", ForceLowLatency: true, SkipEp0ClearHalt: true, Notes: "Sony DualSense Edge"),
        new("sony-dualsense-ds4", "vid_pid", "054c:09cc", ForceLowLatency: true, SkipEp0ClearHalt: true, Notes: "Sony DualShock 4 v2"),
        new("sony-dualsense-ds4", "vid_pid", "054c:05c4", ForceLowLatency: true, SkipEp0ClearHalt: true, Notes: "Sony DualShock 4 v1"),
        new("xbox-wireless-adapter", "vid_pid", "045e:02fe", ForceLowLatency: true, Notes: "Xbox Wireless Adapter"),
        new("xbox-wireless-adapter", "vid_pid", "045e:02e6", ForceLowLatency: true, Notes: "Xbox Wireless Adapter"),
        new("vive-facial-tracker", "vid_pid", "0bb4:0321", ForceLowLatency: true, InterfaceClaimRetry: true, Notes: "HTC Vive Facial Tracker UVC"),
        new("qinheng-ch34x-serial", "vid_pid", "1a86:7523", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CH340/CH341 laser/CNC serial"),
        new("qinheng-ch34x-serial", "vid_pid", "1a86:55d4", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CH9102 serial"),
        new("qinheng-ch34x-serial", "vid_pid", "1a86:5523", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CH341 serial"),
        new("silabs-cp210x-serial", "vid_pid", "10c4:ea60", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CP2102/CP2104 serial"),
        new("silabs-cp210x-serial", "vid_pid", "10c4:ea70", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CP2105 dual serial"),
        new("silabs-cp210x-serial", "vid_pid", "10c4:ea71", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "CP2108 quad serial"),
        new("ftdi-serial", "vid_pid", "0403:6001", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "FTDI FT232R"),
        new("ftdi-serial", "vid_pid", "0403:6010", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "FTDI FT2232H"),
        new("ftdi-serial", "vid_pid", "0403:6014", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "FTDI FT232H"),
        new("ftdi-serial", "vid_pid", "0403:6015", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "FTDI FT-X"),
        new("prolific-pl2303-serial", "vid_pid", "067b:2303", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "Prolific PL2303"),
        new("prolific-pl2303-serial", "vid_pid", "067b:23a3", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "Prolific PL2303GC"),
        new("stm32-cdc-acm", "vid_pid", "0483:5740", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "STM32 Virtual COM Port"),
    ];

    private static readonly IReadOnlyList<UsbQuirkProfile> BuiltInVidProfiles =
    [
        new("interactive-vid-054c", "vid", "054c", ForceLowLatency: true, Notes: "Sony"),
        new("interactive-vid-045e", "vid", "045e", ForceLowLatency: true, Notes: "Microsoft"),
        new("interactive-vid-057e", "vid", "057e", ForceLowLatency: true, Notes: "Nintendo"),
        new("interactive-vid-3537", "vid", "3537", ForceLowLatency: true, Notes: "GameSir"),
        new("interactive-vid-046d", "vid", "046d", ForceLowLatency: true, Notes: "Logitech"),
        new("interactive-vid-1532", "vid", "1532", ForceLowLatency: true, Notes: "Razer"),
        new("interactive-vid-2dc8", "vid", "2dc8", ForceLowLatency: true, Notes: "8BitDo"),
        new("interactive-vid-044f", "vid", "044f", ForceLowLatency: true, Notes: "Thrustmaster"),
        new("interactive-vid-0eb7", "vid", "0eb7", ForceLowLatency: true, Notes: "Fanatec"),
        new("interactive-vid-1038", "vid", "1038", ForceLowLatency: true, Notes: "SteelSeries"),
        new("interactive-vid-1b1c", "vid", "1b1c", ForceLowLatency: true, Notes: "Corsair"),
        new("interactive-vid-0fd9", "vid", "0fd9", ForceLowLatency: true, Notes: "Elgato"),
        new("simracing-vid-346e", "vid", "346e", ForceLowLatency: true, InterfaceClaimRetry: true, Notes: "MOZA Racing"),
        new("interactive-vid-3416", "vid", "3416", ForceLowLatency: true, Notes: "Cammus"),
        new("interactive-vid-231d", "vid", "231d", ForceLowLatency: true, Notes: "VKB"),
        new("interactive-vid-3344", "vid", "3344", ForceLowLatency: true, Notes: "Virpil"),
        new("interactive-vid-4098", "vid", "4098", ForceLowLatency: true, Notes: "Winwing"),
        new("interactive-vid-06a3", "vid", "06a3", ForceLowLatency: true, Notes: "Saitek"),
        new("interactive-vid-294b", "vid", "294b", ForceLowLatency: true, Notes: "Honeycomb"),
        new("valve-steam-28de", "vid", "28de", ForceLowLatency: true, InterfaceClaimRetry: true, Notes: "Valve / Steam Controller"),
        new("pimax-vr-34a4", "vid", "34a4", ForceLowLatency: true, Notes: "Pimax VR"),
        new("arduino-2341", "vid", "2341", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "Arduino / GRBL"),
        new("arduino-2a03", "vid", "2a03", NoPrebindReset: true, SkipEp0ClearHalt: true, Notes: "Arduino.org / GRBL"),
    ];

    private static readonly string[] InteractiveKeywords =
    [
        "hid", "controller", "gamepad", "dualsense", "dualshock", "wireless controller",
        "xbox", "gamesir", "8bitdo", "joystick", "wheel", "pedal", "throttle", "rudder",
        "hotas", "yoke", "flight", "racing", "moza", "cammus", "virpil", "winwing", "vkb",
        "steam controller", "pimax",
        "mouse", "keyboard", "receiver", "lightspeed", "dongle", "audio", "headset",
        "microphone", "dac", "sound", "speaker", "webcam", "camera", "input"
    ];

    private static readonly string[] SerialLaserKeywords =
    [
        "ch340", "ch341", "cp210", "ft232", "ftdi", "pl2303", "grbl", "ruida", "lightburn", "marlin", "klipper"
    ];

    public static UsbQuirkMatch Resolve(
        string? hardwareId,
        string? description = null,
        IReadOnlyList<UsbQuirkProfile>? userOverrides = null)
    {
        var (vidPid, vid) = NormalizeHardwareId(hardwareId);
        var desc = string.IsNullOrWhiteSpace(description) ? null : description.Trim().ToLowerInvariant();

        var matches = new List<UsbQuirkProfile>();
        if (userOverrides is { Count: > 0 })
        {
            CollectMatchingProfiles(userOverrides, "vid_pid", vidPid, vid, desc, matches);
            CollectMatchingProfiles(userOverrides, "vid", vidPid, vid, desc, matches);
            CollectMatchingProfiles(userOverrides, "keyword", vidPid, vid, desc, matches);
        }

        CollectMatchingProfiles(BuiltInVidPidProfiles, "vid_pid", vidPid, vid, desc, matches);
        CollectMatchingProfiles(BuiltInVidProfiles, "vid", vidPid, vid, desc, matches);

        if (desc != null)
        {
            foreach (var kw in InteractiveKeywords)
            {
                if (desc.Contains(kw, StringComparison.Ordinal))
                {
                    matches.Add(new UsbQuirkProfile($"kw-{kw}", "keyword", kw, ForceLowLatency: true));
                    break;
                }
            }

            foreach (var kw in SerialLaserKeywords)
            {
                if (desc.Contains(kw, StringComparison.Ordinal))
                {
                    matches.Add(new UsbQuirkProfile($"kw-serial-{kw}", "keyword", kw, NoPrebindReset: true));
                    break;
                }
            }
        }

        if (matches.Count == 0)
        {
            return UsbQuirkMatch.None;
        }

        string? matchedId = matches[0].Id;
        bool forceLowLatency = false;
        bool noPrebindReset = false;
        string? postAttachHook = null;
        bool interfaceClaimRetry = false;
        bool skipEp0ClearHalt = false;
        string? notes = null;

        foreach (var m in matches)
        {
            forceLowLatency |= m.ForceLowLatency;
            noPrebindReset |= m.NoPrebindReset;
            interfaceClaimRetry |= m.InterfaceClaimRetry;
            skipEp0ClearHalt |= m.SkipEp0ClearHalt;
            postAttachHook ??= string.IsNullOrWhiteSpace(m.PostAttachHook) ? null : m.PostAttachHook;
            notes ??= string.IsNullOrWhiteSpace(m.Notes) ? null : m.Notes;
        }

        return new UsbQuirkMatch(
            MatchedQuirkId: matchedId,
            ForceLowLatency: forceLowLatency,
            NoPrebindReset: noPrebindReset,
            PostAttachHook: postAttachHook,
            InterfaceClaimRetry: interfaceClaimRetry,
            SkipEp0ClearHalt: skipEp0ClearHalt,
            Notes: notes);
    }

    public static IReadOnlyList<UsbQuirkProfile> LoadUserOverrides(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return Array.Empty<UsbQuirkProfile>();
        }

        try
        {
            var json = File.ReadAllText(filePath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<UsbQuirkProfile>();
            }

            var list = new List<UsbQuirkProfile>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (list.Count >= MaxUserOverrides) break;
                if (el.ValueKind != JsonValueKind.Object) continue;

                var id = ReadString(el, "id");
                var matchType = ReadString(el, "match_type").ToLowerInvariant();
                var pattern = ReadString(el, "pattern").ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(matchType) || string.IsNullOrWhiteSpace(pattern))
                {
                    continue;
                }

                list.Add(new UsbQuirkProfile(
                    Id: id,
                    MatchType: matchType,
                    Pattern: pattern,
                    ForceLowLatency: ReadBool(el, "force_low_latency"),
                    NoPrebindReset: ReadBool(el, "no_prebind_reset"),
                    PostAttachHook: ReadNullableString(el, "post_attach_hook"),
                    InterfaceClaimRetry: ReadBool(el, "interface_claim_retry"),
                    SkipEp0ClearHalt: ReadBool(el, "skip_ep0_clear_halt"),
                    Notes: ReadString(el, "notes")));
            }
            return list;
        }
        catch
        {
            return Array.Empty<UsbQuirkProfile>();
        }
    }

    private static void CollectMatchingProfiles(
        IEnumerable<UsbQuirkProfile> profiles,
        string targetMatchType,
        string? vidPid,
        string? vid,
        string? desc,
        List<UsbQuirkProfile> dest)
    {
        foreach (var p in profiles)
        {
            if (!string.Equals(p.MatchType, targetMatchType, StringComparison.OrdinalIgnoreCase)) continue;
            var pat = p.Pattern.Trim().ToLowerInvariant();
            if (pat.Length == 0) continue;

            bool isMatch = targetMatchType switch
            {
                "vid_pid" => vidPid != null && string.Equals(vidPid, pat, StringComparison.Ordinal),
                "vid" => vid != null && string.Equals(vid, pat, StringComparison.Ordinal),
                "keyword" => desc != null && desc.Contains(pat, StringComparison.Ordinal),
                _ => false
            };

            if (isMatch)
            {
                dest.Add(p);
            }
        }
    }

    private static (string? VidPid, string? Vid) NormalizeHardwareId(string? hardwareId)
    {
        if (string.IsNullOrWhiteSpace(hardwareId))
        {
            return (null, null);
        }

        var raw = hardwareId.Trim().ToLowerInvariant();
        var colonIdx = raw.IndexOf(':');
        if (colonIdx > 0)
        {
            var vid = raw[..colonIdx].Trim();
            var pid = raw[(colonIdx + 1)..].Trim();
            if (vid.Length == 4 && pid.Length == 4)
            {
                return ($"{vid}:{pid}", vid);
            }
            if (vid.Length == 4)
            {
                return (null, vid);
            }
        }
        else if (raw.Length == 4)
        {
            return (null, raw);
        }

        return (null, null);
    }

    private static string ReadString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty).Trim() : string.Empty;

    private static string? ReadNullableString(JsonElement el, string prop)
    {
        var s = ReadString(el, prop);
        return s.Length == 0 ? null : s;
    }

    private static bool ReadBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) && v.GetBoolean();
}
